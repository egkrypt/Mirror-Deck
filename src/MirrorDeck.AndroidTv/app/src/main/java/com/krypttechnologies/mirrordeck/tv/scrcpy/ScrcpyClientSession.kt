package com.krypttechnologies.mirrordeck.tv.scrcpy

import android.content.res.AssetManager
import com.krypttechnologies.mirrordeck.tv.adb.AdbClient
import com.krypttechnologies.mirrordeck.tv.adb.AdbStream
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.io.Closeable
import java.io.IOException
import java.security.SecureRandom
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.concurrent.thread

data class ScrcpySessionStatus(
    val running: Boolean = false,
    val remoteDeviceName: String = "",
    val width: Int = 0,
    val height: Int = 0,
    val batteryPercent: Int? = null,
    val latestClipboard: String? = null,
    val error: String? = null
)

class ScrcpyClientSession(
    private val adbClient: AdbClient,
    private val config: ScrcpyLaunchConfig,
    val videoDecoder: HardwareVideoDecoder = HardwareVideoDecoder(),
    val audioDecoder: ScrcpyAudioDecoder = ScrcpyAudioDecoder()
) : Closeable {
    private val running = AtomicBoolean(false)
    private val controlWriteGate = Any()
    private var serverShellStream: AdbStream? = null
    private var videoStream: AdbStream? = null
    private var audioStream: AdbStream? = null
    private var controlStream: AdbStream? = null
    private var clipboardSeq = 1L

    private val _status = MutableStateFlow(ScrcpySessionStatus())
    val status: StateFlow<ScrcpySessionStatus> = _status.asStateFlow()

    fun start(assets: AssetManager) {
        check(!running.getAndSet(true)) { "ScrcpyClientSession already running" }
        try {
            assets.open("scrcpy-server").use { checkStream ->
                if (!ScrcpyValidators.verifyAssetSha256(checkStream)) {
                    throw IOException("Bundled scrcpy-server SHA-256 verification failed.")
                }
            }
            assets.open("scrcpy-server").use { pushStream ->
                adbClient.syncPush(ScrcpyValidators.REMOTE_SERVER_PATH, pushStream)
            }

            val scid = (SecureRandom().nextInt() and 0x7FFFFFFF).toString(16).padStart(8, '0')
            val args = config.buildServerArgs(scid).joinToString(" ")
            val cmd = "CLASSPATH=${ScrcpyValidators.REMOTE_SERVER_PATH} app_process / com.genymobile.scrcpy.Server ${ScrcpyValidators.SCRCPY_SERVER_VERSION} $args"
            serverShellStream = adbClient.openStream("shell:$cmd")

            val socketName = "localabstract:scrcpy_$scid"
            val vs = openWithRetry(socketName)
            videoStream = vs

            val wantsAudio = config.audioEnabled && config.audioMode != AndroidAudioMode.MUTED
            val aus = if (wantsAudio) runCatching { adbClient.openStream(socketName) }.getOrNull() else null
            audioStream = aus

            val wantsControl = config.effectiveControlEnabled()
            val cs = if (wantsControl) runCatching { adbClient.openStream(socketName) }.getOrNull() else null
            controlStream = cs

            val remoteName = ScrcpyProtocol.readDummyAndDeviceName(vs.inputStream())
            _status.value = _status.value.copy(running = true, remoteDeviceName = remoteName, error = null)

            videoDecoder.start()
            thread(isDaemon = true, name = "MirrorDeck-ScrcpyVideo") {
                pumpVideo(vs)
            }

            if (aus != null) {
                thread(isDaemon = true, name = "MirrorDeck-ScrcpyAudio") {
                    pumpAudio(aus)
                }
            }

            if (cs != null) {
                thread(isDaemon = true, name = "MirrorDeck-ScrcpyControlRx") {
                    pumpDeviceMessages(cs)
                }
                if (config.turnScreenOff) {
                    sendControl(ScrcpyProtocol.buildSetDisplayPower(false))
                }
                if (!config.startApp.isNullOrBlank()) {
                    sendControl(ScrcpyProtocol.buildStartApp(config.startApp))
                }
            }

            if (config.headset) {
                thread(isDaemon = true, name = "MirrorDeck-VrBattery") {
                    pollBatteryLoop()
                }
            }
        } catch (e: Exception) {
            _status.value = _status.value.copy(running = false, error = e.message ?: "scrcpy failed")
            close()
            throw e
        }
    }

    fun sendControl(packet: ByteArray): Boolean {
        val stream = controlStream ?: return false
        if (!running.get() || !config.effectiveControlEnabled()) return false
        return runCatching {
            synchronized(controlWriteGate) {
                stream.writeBytes(packet)
            }
            true
        }.getOrDefault(false)
    }

    fun fetchClipboard(): Boolean = sendControl(ScrcpyProtocol.buildGetClipboard(0))

    fun pushClipboard(text: String, paste: Boolean = false): Boolean {
        if (sendControl(ScrcpyProtocol.buildSetClipboard(clipboardSeq++, text, paste))) {
            return true
        }
        return adbClient.setClipboard(text)
    }

    fun setRemoteDisplayPower(on: Boolean): Boolean =
        sendControl(ScrcpyProtocol.buildSetDisplayPower(on))

    private fun openWithRetry(dest: String): AdbStream {
        var lastErr: Exception? = null
        repeat(25) {
            if (!running.get()) throw IOException("Session cancelled")
            try {
                return adbClient.openStream(dest, timeoutMs = 2_000L)
            } catch (e: Exception) {
                lastErr = e
                Thread.sleep(100L)
            }
        }
        throw lastErr ?: IOException("Timed out connecting to $dest")
    }

    private fun pumpVideo(stream: AdbStream) {
        val inp = stream.inputStream()
        try {
            val header = ScrcpyProtocol.readVideoCodecHeader(inp)
            if (header !is ScrcpyCodecHeader.Video) return
            val codecKind = header.codec
            while (running.get()) {
                when (val pkt = ScrcpyProtocol.readNextFrame(inp)) {
                    is ScrcpyFramePacket.SessionMeta -> {
                        videoDecoder.setStreamFormat(codecKind, pkt.width, pkt.height)
                        _status.value = _status.value.copy(width = pkt.width, height = pkt.height)
                    }
                    is ScrcpyFramePacket.Media -> {
                        videoDecoder.submitPacket(
                            codec = codecKind,
                            data = pkt.payload,
                            ptsUs = pkt.ptsUs,
                            explicitConfig = pkt.isConfig,
                            explicitKeyFrame = pkt.isKeyFrame
                        )
                    }
                }
            }
        } catch (_: Exception) {
            if (running.get()) {
                _status.value = _status.value.copy(running = false)
            }
        } finally {
            close()
        }
    }

    private fun pumpAudio(stream: AdbStream) {
        val inp = stream.inputStream()
        try {
            val header = ScrcpyProtocol.readAudioCodecHeader(inp)
            if (header !is ScrcpyCodecHeader.Audio) return
            audioDecoder.start(header.codec)
            while (running.get()) {
                when (val pkt = ScrcpyProtocol.readNextFrame(inp)) {
                    is ScrcpyFramePacket.Media -> audioDecoder.pushPacket(pkt.isConfig, pkt.payload, pkt.ptsUs)
                    is ScrcpyFramePacket.SessionMeta -> Unit
                }
            }
        } catch (_: Exception) {
            // audio closed cleanly
        }
    }

    private fun pumpDeviceMessages(stream: AdbStream) {
        val inp = stream.inputStream()
        try {
            while (running.get()) {
                when (val msg = ScrcpyProtocol.readDeviceMessage(inp)) {
                    is ScrcpyDeviceMessage.Clipboard -> _status.value = _status.value.copy(latestClipboard = msg.text)
                    is ScrcpyDeviceMessage.AckClipboard -> Unit
                }
            }
        } catch (_: Exception) {
            // control closed
        }
    }

    private fun pollBatteryLoop() {
        while (running.get()) {
            val level = adbClient.getBatteryLevel()
            if (level != null) {
                _status.value = _status.value.copy(batteryPercent = level)
            }
            for (step in 0 until 60) {
                if (!running.get()) return
                Thread.sleep(500L)
            }
        }
    }

    override fun close() {
        if (!running.getAndSet(false)) return
        runCatching { videoStream?.close() }
        runCatching { audioStream?.close() }
        runCatching { controlStream?.close() }
        runCatching { serverShellStream?.close() }
        videoStream = null
        audioStream = null
        controlStream = null
        serverShellStream = null
        videoDecoder.stop()
        audioDecoder.stop()
        _status.value = _status.value.copy(running = false)
    }
}
