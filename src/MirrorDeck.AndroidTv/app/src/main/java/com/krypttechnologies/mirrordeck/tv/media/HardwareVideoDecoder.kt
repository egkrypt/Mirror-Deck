package com.krypttechnologies.mirrordeck.tv.media

import android.media.MediaCodec
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.view.Surface
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.nio.ByteBuffer
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

enum class VideoCodecKind(val mimeType: String) {
    H264("video/avc"),
    HEVC("video/hevc"),
    AV1("video/av01")
}

data class VideoStreamFormat(
    val codec: VideoCodecKind,
    val width: Int,
    val height: Int
)

data class VideoDecoderStats(
    val codec: VideoCodecKind = VideoCodecKind.H264,
    val width: Int = 0,
    val height: Int = 0,
    val fps: Int = 0,
    val framesDecoded: Long = 0,
    val droppedPackets: Long = 0,
    val hardwareAccelerated: Boolean = true
)

class EncodedVideoPacket(
    val codec: VideoCodecKind,
    val data: ByteArray,
    val ptsUs: Long,
    val isConfig: Boolean,
    val isKeyFrame: Boolean
)

object AnnexBNalInspector {
    fun isConfigOrKeyFrame(codec: VideoCodecKind, data: ByteArray): Pair<Boolean, Boolean> {
        var i = 0
        var hasConfig = false
        var hasKey = false
        while (i + 4 < data.size) {
            if (data[i].toInt() == 0 && data[i + 1].toInt() == 0) {
                val startLen = when {
                    data[i + 2].toInt() == 1 -> 3
                    i + 4 < data.size && data[i + 2].toInt() == 0 && data[i + 3].toInt() == 1 -> 4
                    else -> 0
                }
                if (startLen > 0) {
                    val hdr = data[i + startLen].toInt() and 0xFF
                    when (codec) {
                        VideoCodecKind.H264 -> {
                            val nalType = hdr and 0x1F
                            if (nalType == 7 || nalType == 8) hasConfig = true
                            if (nalType == 5) hasKey = true
                        }
                        VideoCodecKind.HEVC -> {
                            val nalType = (hdr ushr 1) and 0x3F
                            if (nalType == 32 || nalType == 33 || nalType == 34) hasConfig = true
                            if (nalType in 16..21) hasKey = true
                        }
                        VideoCodecKind.AV1 -> {
                            // AV1 OBU headers do not use Annex-B NALUs; config/keyframe flags come from stream metadata
                        }
                    }
                    i += startLen
                    continue
                }
            }
            i++
        }
        return hasConfig to hasKey
    }
}

class BoundedVideoQueue(private val capacity: Int = 64) {
    private val lock = ReentrantLock()
    private val notEmpty = lock.newCondition()
    private val items = ArrayDeque<EncodedVideoPacket>(capacity)
    var droppedCount: Long = 0
        private set

    fun enqueue(packet: EncodedVideoPacket) {
        lock.withLock {
            if (items.size >= capacity) {
                val dropIdx = items.indexOfFirst { !it.isConfig && !it.isKeyFrame }
                if (dropIdx >= 0) {
                    items.removeAt(dropIdx)
                    droppedCount++
                } else {
                    items.removeFirst()
                    droppedCount++
                }
            }
            items.addLast(packet)
            notEmpty.signal()
        }
    }

    fun takeBlocking(timeoutMs: Long): EncodedVideoPacket? = lock.withLock {
        if (items.isEmpty()) {
            notEmpty.await(timeoutMs, java.util.concurrent.TimeUnit.MILLISECONDS)
        }
        if (items.isEmpty()) null else items.removeFirst()
    }

    fun clear() = lock.withLock {
        items.clear()
    }

    fun size(): Int = lock.withLock { items.size }
}

fun interface EncodedVideoTap {
    fun onSample(codec: VideoCodecKind, data: ByteArray, ptsUs: Long, isConfig: Boolean, isKeyFrame: Boolean)
}

class HardwareVideoDecoder {
    private val queue = BoundedVideoQueue(capacity = 90)
    private val surfaceGate = Any()
    private var surface: Surface? = null
    private var codec: MediaCodec? = null
    private var configuredFormat: VideoStreamFormat? = null
    private var cachedCsd: ByteArray? = null
    private var usingHardware = true
    private var lowLatency = true
    private var tap: EncodedVideoTap? = null

    @Volatile
    private var running = false
    private var workerThread: Thread? = null
    private var pendingFormat: VideoStreamFormat = VideoStreamFormat(VideoCodecKind.H264, 1920, 1080)

    private val _stats = MutableStateFlow(VideoDecoderStats())
    val stats: StateFlow<VideoDecoderStats> = _stats.asStateFlow()

    fun setLowLatency(enabled: Boolean) {
        lowLatency = enabled
    }

    fun setSampleTap(sampleTap: EncodedVideoTap?) {
        tap = sampleTap
    }

    fun attachSurface(newSurface: Surface?) {
        synchronized(surfaceGate) {
            if (surface === newSurface) return
            releaseCodecLocked()
            surface = newSurface
            if (newSurface != null && running) {
                reconfigureCodecLocked(pendingFormat)
            }
        }
    }

    fun setStreamFormat(kind: VideoCodecKind, width: Int, height: Int) {
        val safeW = width.coerceIn(16, 4096)
        val safeH = height.coerceIn(16, 4096)
        val next = VideoStreamFormat(kind, safeW, safeH)
        synchronized(surfaceGate) {
            if (next != pendingFormat) {
                cachedCsd = null
                pendingFormat = next
                if (running && surface != null) {
                    reconfigureCodecLocked(next)
                }
            }
        }
    }

    fun start() {
        if (running) return
        running = true
        queue.clear()
        workerThread = Thread(::workerLoop, "MirrorDeck-VideoDecode").apply {
            priority = Thread.MAX_PRIORITY - 1
            start()
        }
    }

    fun stop() {
        running = false
        queue.clear()
        workerThread?.join(1000)
        workerThread = null
        synchronized(surfaceGate) {
            releaseCodecLocked()
            cachedCsd = null
        }
        _stats.value = VideoDecoderStats()
    }

    fun flush() {
        queue.clear()
        synchronized(surfaceGate) {
            runCatching { codec?.flush() }
        }
    }

    fun submitPacket(isH265: Boolean, annexBData: ByteArray, ptsUs: Long) {
        submitPacket(
            codec = if (isH265) VideoCodecKind.HEVC else VideoCodecKind.H264,
            data = annexBData,
            ptsUs = ptsUs
        )
    }

    fun submitPacket(
        codec: VideoCodecKind,
        data: ByteArray,
        ptsUs: Long,
        explicitConfig: Boolean? = null,
        explicitKeyFrame: Boolean? = null
    ) {
        if (!running || data.isEmpty()) return
        val (inferredCfg, inferredKey) = if (codec == VideoCodecKind.AV1 || data.size < 4) {
            false to false
        } else {
            AnnexBNalInspector.isConfigOrKeyFrame(codec, data)
        }
        val isCfg = explicitConfig ?: inferredCfg
        val isKey = explicitKeyFrame ?: inferredKey
        if (isCfg) {
            synchronized(surfaceGate) {
                cachedCsd = data.copyOf()
            }
        }
        tap?.onSample(codec, data, ptsUs, isCfg, isKey)
        queue.enqueue(EncodedVideoPacket(codec, data, ptsUs, isCfg, isKey))
    }

    private fun workerLoop() {
        var windowStartMs = System.currentTimeMillis()
        var windowFrames = 0
        var totalDecoded = 0L
        val info = MediaCodec.BufferInfo()

        while (running) {
            val pkt = queue.takeBlocking(50)
            if (!running) break

            if (pkt != null) {
                var activeCodec: MediaCodec?
                synchronized(surfaceGate) {
                    if (codec == null && surface != null) {
                        val target = pendingFormat.copy(codec = pkt.codec)
                        reconfigureCodecLocked(target)
                    } else if (configuredFormat != null && configuredFormat!!.codec != pkt.codec && surface != null) {
                        reconfigureCodecLocked(pendingFormat.copy(codec = pkt.codec))
                    }
                    activeCodec = codec
                }
                if (activeCodec != null) {
                    feedInputPacket(activeCodec!!, pkt)
                }
            }

            val drainTarget = synchronized(surfaceGate) { codec } ?: continue
            var safety = 0
            while (running && safety++ < 8) {
                val outIdx = runCatching { drainTarget.dequeueOutputBuffer(info, 0L) }.getOrDefault(-1)
                if (outIdx >= 0) {
                    val render = info.size > 0
                    runCatching { drainTarget.releaseOutputBuffer(outIdx, render) }
                    if (render) {
                        totalDecoded++
                        windowFrames++
                    }
                } else if (outIdx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                    val outFmt = runCatching { drainTarget.outputFormat }.getOrNull()
                    if (outFmt != null) {
                        val w = outFmt.getInteger(MediaFormat.KEY_WIDTH)
                        val h = outFmt.getInteger(MediaFormat.KEY_HEIGHT)
                        _stats.value = _stats.value.copy(width = w, height = h)
                    }
                } else {
                    break
                }
            }

            val now = System.currentTimeMillis()
            if (now - windowStartMs >= 1000L) {
                val fmt = synchronized(surfaceGate) { configuredFormat ?: pendingFormat }
                _stats.value = VideoDecoderStats(
                    codec = fmt.codec,
                    width = fmt.width,
                    height = fmt.height,
                    fps = windowFrames,
                    framesDecoded = totalDecoded,
                    droppedPackets = queue.droppedCount,
                    hardwareAccelerated = usingHardware
                )
                windowStartMs = now
                windowFrames = 0
            }
        }
    }

    private fun feedInputPacket(mc: MediaCodec, pkt: EncodedVideoPacket) {
        val inIdx = runCatching { mc.dequeueInputBuffer(8_000L) }.getOrDefault(-1)
        if (inIdx < 0) return
        val buf: ByteBuffer = runCatching { mc.getInputBuffer(inIdx) }.getOrNull() ?: return
        buf.clear()
        if (pkt.data.size > buf.capacity()) {
            mc.queueInputBuffer(inIdx, 0, 0, pkt.ptsUs, 0)
            return
        }
        buf.put(pkt.data)
        var flags = 0
        if (pkt.isConfig) flags = flags or MediaCodec.BUFFER_FLAG_CODEC_CONFIG
        if (pkt.isKeyFrame) flags = flags or MediaCodec.BUFFER_FLAG_KEY_FRAME
        runCatching { mc.queueInputBuffer(inIdx, 0, pkt.data.size, pkt.ptsUs, flags) }
    }

    private fun reconfigureCodecLocked(fmt: VideoStreamFormat) {
        releaseCodecLocked()
        val surf = surface ?: return
        val mediaFormat = MediaFormat.createVideoFormat(fmt.codec.mimeType, fmt.width, fmt.height).apply {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && lowLatency) {
                setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 2 * 1024 * 1024)
            cachedCsd?.let { csd ->
                setByteBuffer("csd-0", ByteBuffer.wrap(csd))
            }
        }

        var created: MediaCodec? = null
        var isHw = true
        try {
            created = MediaCodec.createDecoderByType(fmt.codec.mimeType)
            created.configure(mediaFormat, surf, null, 0)
            created.start()
        } catch (_: Exception) {
            runCatching { created?.release() }
            created = null
            val swName = findSoftwareDecoder(fmt.codec.mimeType)
            if (swName != null) {
                isHw = false
                try {
                    created = MediaCodec.createByCodecName(swName)
                    created.configure(mediaFormat, surf, null, 0)
                    created.start()
                } catch (_: Exception) {
                    runCatching { created?.release() }
                    created = null
                }
            }
        }
        codec = created
        usingHardware = isHw
        configuredFormat = fmt
    }

    private fun findSoftwareDecoder(mime: String): String? {
        val list = MediaCodecList(MediaCodecList.ALL_CODECS).codecInfos
        return list.firstOrNull { info ->
            !info.isEncoder &&
                info.supportedTypes.any { it.equals(mime, ignoreCase = true) } &&
                !DisplayCapabilityMath.isHardwareCodec(info)
        }?.name
    }

    private fun releaseCodecLocked() {
        codec?.let {
            runCatching { it.stop() }
            runCatching { it.release() }
        }
        codec = null
        configuredFormat = null
    }
}
