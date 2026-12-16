package com.krypttechnologies.mirrordeck.tv.media

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.MediaCodec
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.NativeBridge
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.util.concurrent.ArrayBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.math.pow
import kotlin.math.roundToInt

data class NowPlayingState(
    val title: String = "",
    val artist: String = "",
    val album: String = "",
    val coverArtJpeg: ByteArray? = null,
    val active: Boolean = false
) {
    override fun equals(other: Any?): Boolean {
        if (this === other) return true
        if (other !is NowPlayingState) return false
        return title == other.title && artist == other.artist && album == other.album &&
            active == other.active && coverArtJpeg.contentEquals(other.coverArtJpeg)
    }

    override fun hashCode(): Int =
        listOf(title, artist, album, active).hashCode() * 31 + (coverArtJpeg?.contentHashCode() ?: 0)
}

object AirPlayAudioMath {
    val K_ALAC_MAGIC_COOKIE: ByteArray = byteArrayOf(
        0x00, 0x00, 0x00, 0x24, 'a'.code.toByte(), 'l'.code.toByte(), 'a'.code.toByte(), 'c'.code.toByte(),
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x60,
        0x00, 0x10, 0x28, 0x0a, 0x0e, 0x02, 0x00, 0xff.toByte(),
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0xac.toByte(), 0x44
    )

    val K_AAC_LC_CSD: ByteArray = byteArrayOf(0x12, 0x10)
    val K_AAC_ELD_CSD: ByteArray = byteArrayOf(0xf8.toByte(), 0xe8.toByte(), 0x50, 0x00)

    fun dbToLinearGain(volumeDb: Float): Float {
        if (volumeDb <= -140.0f) return 0.0f
        val clamped = volumeDb.coerceIn(-30.0f, 0.0f)
        return 10.0f.pow(clamped / 20.0f)
    }

    fun computeBufferBytes(sampleRate: Int, channels: Int, targetMs: Int): Int {
        val safeMs = targetMs.coerceIn(80, 500)
        val bytesPerMs = (sampleRate * channels * 2) / 1000
        return (bytesPerMs * safeMs).coerceAtLeast(3528)
    }
}

object DmapMetadataParser {
    fun parse(raw: ByteArray?): NowPlayingState {
        if (raw == null || raw.size < 8) return NowPlayingState()
        var title = ""
        var artist = ""
        var album = ""
        var offset = 0
        while (offset + 8 <= raw.size) {
            val tag = String(raw, offset, 4, StandardCharsets.US_ASCII)
            val len = ByteBuffer.wrap(raw, offset + 4, 4).order(ByteOrder.BIG_ENDIAN).int
            offset += 8
            if (len < 0 || offset + len > raw.size) break
            if (tag == "mlit") {
                val nested = parse(raw.copyOfRange(offset, offset + len))
                if (nested.title.isNotEmpty()) title = nested.title
                if (nested.artist.isNotEmpty()) artist = nested.artist
                if (nested.album.isNotEmpty()) album = nested.album
            } else {
                val value = String(raw, offset, len, StandardCharsets.UTF_8).trim()
                when (tag) {
                    "minm" -> title = value
                    "asar" -> artist = value
                    "asal" -> album = value
                }
            }
            offset += len
        }
        val active = title.isNotEmpty() || artist.isNotEmpty() || album.isNotEmpty()
        return NowPlayingState(title = title, artist = artist, album = album, active = active)
    }
}

fun interface AudioPcmTap {
    fun onPcm16(pcmLe: ByteArray, sampleRate: Int, channels: Int, ptsUs: Long)
}

class AirPlayAudioEngine {
    private data class QueuedAudio(val ct: Int, val data: ByteArray, val ptsUs: Long)

    private val queue = ArrayBlockingQueue<QueuedAudio>(128)
    private val stateGate = Any()
    @Volatile
    private var running = false
    private var workerThread: Thread? = null

    private var audioTrack: AudioTrack? = null
    private var aacCodec: MediaCodec? = null
    private var alacHandle: Long = 0L
    private var activeCt: Int = 0
    private var clientGain: Float = 1.0f
    private var userGain: Float = 1.0f
    private var muted: Boolean = false
    private var targetBufferMs: Int = 220
    private var pcmTap: AudioPcmTap? = null

    private val _nowPlaying = MutableStateFlow(NowPlayingState())
    val nowPlaying: StateFlow<NowPlayingState> = _nowPlaying.asStateFlow()

    fun setTargetBufferMs(ms: Int) {
        val next = ms.coerceIn(80, 500)
        synchronized(stateGate) {
            if (next != targetBufferMs) {
                targetBufferMs = next
                releaseAudioTrackLocked()
            }
        }
    }

    fun setClientVolumeDb(db: Float) {
        synchronized(stateGate) {
            clientGain = AirPlayAudioMath.dbToLinearGain(db)
            applyGainLocked()
        }
    }

    fun setUserVolume(volume: Float, isMuted: Boolean) {
        synchronized(stateGate) {
            userGain = volume.coerceIn(0f, 1f)
            muted = isMuted
            applyGainLocked()
        }
    }

    fun setPcmTap(tap: AudioPcmTap?) {
        pcmTap = tap
    }

    fun updateMetadata(rawDmap: ByteArray) {
        val parsed = DmapMetadataParser.parse(rawDmap)
        _nowPlaying.value = _nowPlaying.value.copy(
            title = parsed.title.ifEmpty { _nowPlaying.value.title },
            artist = parsed.artist.ifEmpty { _nowPlaying.value.artist },
            album = parsed.album.ifEmpty { _nowPlaying.value.album },
            active = parsed.active || _nowPlaying.value.active
        )
    }

    fun updateCoverArt(jpegBytes: ByteArray) {
        _nowPlaying.value = _nowPlaying.value.copy(coverArtJpeg = jpegBytes.copyOf(), active = true)
    }

    fun start() {
        if (running) return
        running = true
        queue.clear()
        workerThread = Thread(::workerLoop, "MirrorDeck-AudioDecode").apply { start() }
    }

    fun stop() {
        running = false
        queue.clear()
        workerThread?.join(1000)
        workerThread = null
        synchronized(stateGate) {
            closeDecoderLocked()
            releaseAudioTrackLocked()
        }
        _nowPlaying.value = NowPlayingState()
    }

    fun flush() {
        queue.clear()
        synchronized(stateGate) {
            runCatching { audioTrack?.pause(); audioTrack?.flush(); audioTrack?.play() }
            runCatching { aacCodec?.flush() }
        }
    }

    fun pushPacket(ct: Int, data: ByteArray, ptsUs: Long) {
        if (!running || data.isEmpty()) return
        if (!queue.offer(QueuedAudio(ct, data, ptsUs))) {
            queue.poll()
            queue.offer(QueuedAudio(ct, data, ptsUs))
        }
    }

    private fun workerLoop() {
        while (running) {
            val pkt = runCatching { queue.poll(50, TimeUnit.MILLISECONDS) }.getOrNull() ?: continue
            val pcm: ByteArray? = synchronized(stateGate) {
                if (!ensureDecoderLocked(pkt.ct)) return@synchronized null
                when (pkt.ct) {
                    1 -> pkt.data
                    2 -> NativeBridge.alacDecode(alacHandle, pkt.data)
                    4, 8 -> decodeAacLocked(pkt.data, pkt.ptsUs)
                    else -> null
                }
            }
            if (pcm != null && pcm.isNotEmpty()) {
                pcmTap?.onPcm16(pcm, 44100, 2, pkt.ptsUs)
                val track = synchronized(stateGate) { ensureAudioTrackLocked() }
                track?.write(pcm, 0, pcm.size)
            }
        }
    }

    private fun ensureDecoderLocked(ct: Int): Boolean {
        if (activeCt == ct) return true
        closeDecoderLocked()
        when (ct) {
            1 -> activeCt = 1
            2 -> {
                alacHandle = NativeBridge.alacCreate(AirPlayAudioMath.K_ALAC_MAGIC_COOKIE)
                if (alacHandle == 0L) return false
                activeCt = 2
            }

            4, 8 -> {
                val csd = if (ct == 8) AirPlayAudioMath.K_AAC_ELD_CSD else AirPlayAudioMath.K_AAC_LC_CSD
                val fmt = MediaFormat.createAudioFormat("audio/mp4a-latm", 44100, 2).apply {
                    setByteBuffer("csd-0", ByteBuffer.wrap(csd))
                    if (ct == 8) {
                        setInteger(MediaFormat.KEY_AAC_PROFILE, 39) // AAC-ELD
                    }
                }
                val codecName = findPreferredAacDecoder()
                val mc = runCatching {
                    if (codecName != null) MediaCodec.createByCodecName(codecName)
                    else MediaCodec.createDecoderByType("audio/mp4a-latm")
                }.getOrNull() ?: return false
                try {
                    mc.configure(fmt, null, null, 0)
                    mc.start()
                    aacCodec = mc
                    activeCt = ct
                } catch (_: Exception) {
                    runCatching { mc.release() }
                    return false
                }
            }

            else -> return false
        }
        return true
    }

    private fun decodeAacLocked(packet: ByteArray, ptsUs: Long): ByteArray? {
        val mc = aacCodec ?: return null
        val inIdx = runCatching { mc.dequeueInputBuffer(4_000L) }.getOrDefault(-1)
        if (inIdx >= 0) {
            val inBuf = mc.getInputBuffer(inIdx)
            if (inBuf != null && packet.size <= inBuf.capacity()) {
                inBuf.clear()
                inBuf.put(packet)
                runCatching { mc.queueInputBuffer(inIdx, 0, packet.size, ptsUs, 0) }
            } else {
                runCatching { mc.queueInputBuffer(inIdx, 0, 0, ptsUs, 0) }
            }
        }
        val info = MediaCodec.BufferInfo()
        val outIdx = runCatching { mc.dequeueOutputBuffer(info, 4_000L) }.getOrDefault(-1)
        if (outIdx < 0) return null
        val outBuf = mc.getOutputBuffer(outIdx)
        val result = if (outBuf != null && info.size > 0) {
            outBuf.position(info.offset)
            outBuf.limit(info.offset + info.size)
            ByteArray(info.size).also { outBuf.get(it) }
        } else {
            null
        }
        runCatching { mc.releaseOutputBuffer(outIdx, false) }
        return result
    }

    private fun findPreferredAacDecoder(): String? {
        val list = MediaCodecList(MediaCodecList.ALL_CODECS).codecInfos
        return list.firstOrNull { !it.isEncoder && it.name.equals("c2.android.aac.decoder", ignoreCase = true) }?.name
            ?: list.firstOrNull { !it.isEncoder && it.name.equals("OMX.google.aac.decoder", ignoreCase = true) }?.name
    }

    private fun ensureAudioTrackLocked(): AudioTrack? {
        audioTrack?.let { return it }
        val minBuf = AudioTrack.getMinBufferSize(44100, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
        val desired = maxOf(minBuf, AirPlayAudioMath.computeBufferBytes(44100, 2, targetBufferMs))
        val attrs = AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_MEDIA)
            .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
            .build()
        val format = AudioFormat.Builder()
            .setSampleRate(44100)
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
            .build()
        val builder = AudioTrack.Builder()
            .setAudioAttributes(attrs)
            .setAudioFormat(format)
            .setBufferSizeInBytes(desired)
            .setTransferMode(AudioTrack.MODE_STREAM)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder.setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
        }
        val track = runCatching { builder.build() }.getOrNull() ?: return null
        track.play()
        audioTrack = track
        applyGainLocked()
        return track
    }

    private fun applyGainLocked() {
        val gain = if (muted) 0.0f else (clientGain * userGain).coerceIn(0.0f, 1.0f)
        runCatching { audioTrack?.setVolume(gain) }
    }

    private fun closeDecoderLocked() {
        aacCodec?.let {
            runCatching { it.stop() }
            runCatching { it.release() }
        }
        aacCodec = null
        if (alacHandle != 0L) {
            NativeBridge.alacDestroy(alacHandle)
            alacHandle = 0L
        }
        activeCt = 0
    }

    private fun releaseAudioTrackLocked() {
        audioTrack?.let {
            runCatching { it.pause() }
            runCatching { it.flush() }
            runCatching { it.release() }
        }
        audioTrack = null
    }
}
