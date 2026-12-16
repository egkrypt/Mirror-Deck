package com.krypttechnologies.mirrordeck.tv.scrcpy

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.MediaCodec
import android.media.MediaFormat
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.media.AudioPcmTap
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets

data class OpusCsdBlocks(
    val header: ByteArray,
    val preSkipNs: Long = 0L,
    val seekPreRollNs: Long = 80_000_000L
)

object ScrcpyOpusConfigParser {
    private val HDR_TAG = "AOPUSHDR".toByteArray(StandardCharsets.US_ASCII)
    private val DLY_TAG = "AOPUSDLY".toByteArray(StandardCharsets.US_ASCII)
    private val PRL_TAG = "AOPUSPRL".toByteArray(StandardCharsets.US_ASCII)
    private val OPUS_HEAD = "OpusHead".toByteArray(StandardCharsets.US_ASCII)

    fun parse(configPacket: ByteArray): OpusCsdBlocks? {
        if (configPacket.size >= 8 && configPacket.copyOfRange(0, 8).contentEquals(OPUS_HEAD)) {
            return OpusCsdBlocks(header = configPacket)
        }
        var offset = 0
        var header: ByteArray? = null
        var preSkip = 0L
        var seekPreRoll = 80_000_000L
        val bb = ByteBuffer.wrap(configPacket).order(ByteOrder.LITTLE_ENDIAN)
        while (offset + 16 <= configPacket.size) {
            val tag = configPacket.copyOfRange(offset, offset + 8)
            val len = bb.getLong(offset + 8).toInt()
            offset += 16
            if (len < 0 || offset + len > configPacket.size) break
            when {
                tag.contentEquals(HDR_TAG) -> header = configPacket.copyOfRange(offset, offset + len)
                tag.contentEquals(DLY_TAG) && len == 8 -> preSkip = bb.getLong(offset)
                tag.contentEquals(PRL_TAG) && len == 8 -> seekPreRoll = bb.getLong(offset)
            }
            offset += len
        }
        return header?.let { OpusCsdBlocks(it, preSkip, seekPreRoll) }
    }
}

class ScrcpyAudioDecoder(
    private val sampleRate: Int = 48_000,
    private val channels: Int = 2
) {
    private val gate = Any()
    private var codecKind: ScrcpyAudioCodec? = null
    private var codec: MediaCodec? = null
    private var track: AudioTrack? = null
    private var userGain: Float = 1.0f
    private var muted: Boolean = false
    private var pcmTap: AudioPcmTap? = null

    fun setUserVolume(gain: Float, isMuted: Boolean) {
        synchronized(gate) {
            userGain = gain.coerceIn(0f, 1f)
            muted = isMuted
            val v = if (muted) 0f else userGain
            runCatching { track?.setVolume(v) }
        }
    }

    fun setPcmTap(tap: AudioPcmTap?) {
        pcmTap = tap
    }

    fun start(selectedCodec: ScrcpyAudioCodec) {
        synchronized(gate) {
            stopLocked()
            codecKind = selectedCodec
            ensureAudioTrackLocked()
        }
    }

    fun pushPacket(isConfig: Boolean, data: ByteArray, ptsUs: Long) {
        if (data.isEmpty()) return
        synchronized(gate) {
            val kind = codecKind ?: return
            if (kind == ScrcpyAudioCodec.RAW) {
                if (!isConfig) {
                    pcmTap?.onPcm16(data, sampleRate, channels, ptsUs)
                    ensureAudioTrackLocked()?.write(data, 0, data.size)
                }
                return
            }

            if (isConfig && codec == null) {
                configureCodecLocked(kind, data)
                return
            }

            val mc = codec ?: return
            val inIdx = runCatching { mc.dequeueInputBuffer(5_000L) }.getOrDefault(-1)
            if (inIdx >= 0) {
                val buf = mc.getInputBuffer(inIdx)
                if (buf != null && data.size <= buf.capacity()) {
                    buf.clear()
                    buf.put(data)
                    val flags = if (isConfig) MediaCodec.BUFFER_FLAG_CODEC_CONFIG else 0
                    runCatching { mc.queueInputBuffer(inIdx, 0, data.size, ptsUs, flags) }
                } else {
                    runCatching { mc.queueInputBuffer(inIdx, 0, 0, ptsUs, 0) }
                }
            }

            val info = MediaCodec.BufferInfo()
            while (true) {
                val outIdx = runCatching { mc.dequeueOutputBuffer(info, 0L) }.getOrDefault(-1)
                if (outIdx < 0) break
                val outBuf = mc.getOutputBuffer(outIdx)
                if (outBuf != null && info.size > 0) {
                    outBuf.position(info.offset)
                    outBuf.limit(info.offset + info.size)
                    val pcm = ByteArray(info.size)
                    outBuf.get(pcm)
                    pcmTap?.onPcm16(pcm, sampleRate, channels, info.presentationTimeUs)
                    ensureAudioTrackLocked()?.write(pcm, 0, pcm.size)
                }
                runCatching { mc.releaseOutputBuffer(outIdx, false) }
            }
        }
    }

    fun stop() {
        synchronized(gate) {
            stopLocked()
        }
    }

    private fun configureCodecLocked(kind: ScrcpyAudioCodec, csdPacket: ByteArray) {
        val mime = if (kind == ScrcpyAudioCodec.OPUS) MediaFormat.MIMETYPE_AUDIO_OPUS else MediaFormat.MIMETYPE_AUDIO_AAC
        val fmt = MediaFormat.createAudioFormat(mime, sampleRate, channels)
        if (kind == ScrcpyAudioCodec.OPUS) {
            val blocks = ScrcpyOpusConfigParser.parse(csdPacket)
            if (blocks != null) {
                fmt.setByteBuffer("csd-0", ByteBuffer.wrap(blocks.header))
                fmt.setByteBuffer(
                    "csd-1",
                    ByteBuffer.allocate(8).order(ByteOrder.nativeOrder()).putLong(blocks.preSkipNs).apply { flip() }
                )
                fmt.setByteBuffer(
                    "csd-2",
                    ByteBuffer.allocate(8).order(ByteOrder.nativeOrder()).putLong(blocks.seekPreRollNs).apply { flip() }
                )
            } else {
                fmt.setByteBuffer("csd-0", ByteBuffer.wrap(csdPacket))
            }
        } else {
            fmt.setByteBuffer("csd-0", ByteBuffer.wrap(csdPacket))
        }

        val mc = runCatching { MediaCodec.createDecoderByType(mime) }.getOrNull() ?: return
        try {
            mc.configure(fmt, null, null, 0)
            mc.start()
            codec = mc
        } catch (_: Exception) {
            runCatching { mc.release() }
        }
    }

    private fun ensureAudioTrackLocked(): AudioTrack? {
        track?.let { return it }
        val minBuf = AudioTrack.getMinBufferSize(sampleRate, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
        val attrs = AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_MEDIA)
            .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE)
            .build()
        val af = AudioFormat.Builder()
            .setSampleRate(sampleRate)
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
            .build()
        val builder = AudioTrack.Builder()
            .setAudioAttributes(attrs)
            .setAudioFormat(af)
            .setBufferSizeInBytes(maxOf(minBuf, sampleRate * channels * 2 / 10))
            .setTransferMode(AudioTrack.MODE_STREAM)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder.setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
        }
        val created = runCatching { builder.build() }.getOrNull() ?: return null
        created.play()
        created.setVolume(if (muted) 0f else userGain)
        track = created
        return created
    }

    private fun stopLocked() {
        codec?.let {
            runCatching { it.stop() }
            runCatching { it.release() }
        }
        codec = null
        track?.let {
            runCatching { it.pause() }
            runCatching { it.flush() }
            runCatching { it.release() }
        }
        track = null
        codecKind = null
    }
}
