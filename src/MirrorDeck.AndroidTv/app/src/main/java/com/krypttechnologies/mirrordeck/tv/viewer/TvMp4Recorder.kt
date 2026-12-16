package com.krypttechnologies.mirrordeck.tv.viewer

import android.content.ContentValues
import android.content.Context
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaFormat
import android.media.MediaMuxer
import android.net.Uri
import android.os.Build
import android.os.Environment
import android.os.ParcelFileDescriptor
import android.os.StatFs
import android.provider.MediaStore
import com.krypttechnologies.mirrordeck.tv.core.MediaPaths
import com.krypttechnologies.mirrordeck.tv.media.AudioPcmTap
import com.krypttechnologies.mirrordeck.tv.media.EncodedVideoTap
import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import java.nio.ByteBuffer
import java.util.concurrent.atomic.AtomicBoolean

object StorageSpaceGuard {
    const val MIN_FREE_BYTES: Long = 200L * 1024L * 1024L

    fun hasEnoughSpace(availableBytes: Long): Boolean = availableBytes >= MIN_FREE_BYTES

    fun queryDataAvailableBytes(): Long = runCatching {
        StatFs(Environment.getDataDirectory().absolutePath).availableBytes
    }.getOrDefault(0L)
}

/**
 * Guarantees strictly monotonic non-decreasing microsecond timestamps for MediaMuxer tracks.
 */
class MonotonicPtsFilter {
    private val lastByTrack = HashMap<Int, Long>()

    @Synchronized
    fun normalize(trackIndex: Int, rawPtsUs: Long): Long {
        val safeRaw = rawPtsUs.coerceAtLeast(0L)
        val prev = lastByTrack[trackIndex]
        val next = if (prev == null || safeRaw > prev) safeRaw else prev + 1L
        lastByTrack[trackIndex] = next
        return next
    }

    @Synchronized
    fun reset() {
        lastByTrack.clear()
    }
}

sealed class RecordingStopReason {
    data class Completed(val fileName: String) : RecordingStopReason()
    data class LowStorageAborted(val fileName: String) : RecordingStopReason()
    data class Failed(val reason: String) : RecordingStopReason()
}

class TvMp4Recorder(
    private val context: Context,
    private val deviceName: String?,
    private val onAutoStopped: (RecordingStopReason) -> Unit = {}
) : EncodedVideoTap, AudioPcmTap {

    private val gate = Any()
    private val running = AtomicBoolean(false)
    private val ptsFilter = MonotonicPtsFilter()

    private var mediaUri: Uri? = null
    private var fileName: String = ""
    private var pfd: ParcelFileDescriptor? = null
    private var muxer: MediaMuxer? = null
    private var muxerStarted = false
    private var videoTrackIdx = -1
    private var audioTrackIdx = -1
    private var cachedVideoCsd: ByteArray? = null
    private var videoWidth = 1920
    private var videoHeight = 1080
    private var startEpochMs = 0L
    private var sampleCounter = 0

    private var aacEncoder: MediaCodec? = null
    private var aacSampleRate = 44100
    private var aacChannels = 2

    fun updateVideoDimensions(width: Int, height: Int) {
        if (width in 16..4096 && height in 16..4096) {
            videoWidth = width
            videoHeight = height
        }
    }

    fun start(): Boolean {
        synchronized(gate) {
            if (running.get()) return true
            if (!StorageSpaceGuard.hasEnoughSpace(StorageSpaceGuard.queryDataAvailableBytes())) {
                return false
            }

            fileName = MediaPaths.buildCaptureFileName(deviceName, "mp4")
            val values = ContentValues().apply {
                put(MediaStore.Video.Media.DISPLAY_NAME, fileName)
                put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    put(MediaStore.Video.Media.RELATIVE_PATH, "${Environment.DIRECTORY_MOVIES}/Mirror Deck")
                    put(MediaStore.Video.Media.IS_PENDING, 1)
                }
            }
            val resolver = context.contentResolver
            val uri = resolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, values) ?: return false
            val fdObj = runCatching { resolver.openFileDescriptor(uri, "rw") }.getOrNull()
            if (fdObj == null) {
                runCatching { resolver.delete(uri, null, null) }
                return false
            }
            val m = runCatching { MediaMuxer(fdObj.fileDescriptor, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4) }.getOrNull()
            if (m == null) {
                runCatching { fdObj.close() }
                runCatching { resolver.delete(uri, null, null) }
                return false
            }

            mediaUri = uri
            pfd = fdObj
            muxer = m
            muxerStarted = false
            videoTrackIdx = -1
            audioTrackIdx = -1
            ptsFilter.reset()
            startEpochMs = System.currentTimeMillis()
            sampleCounter = 0
            running.set(true)
            return true
        }
    }

    fun currentDurationSeconds(): Int =
        if (!running.get()) 0 else ((System.currentTimeMillis() - startEpochMs) / 1000L).toInt().coerceAtLeast(0)

    override fun onSample(
        codec: VideoCodecKind,
        data: ByteArray,
        ptsUs: Long,
        isConfig: Boolean,
        isKeyFrame: Boolean
    ) {
        if (!running.get() || data.isEmpty()) return
        if (++sampleCounter % 120 == 0 && !StorageSpaceGuard.hasEnoughSpace(StorageSpaceGuard.queryDataAvailableBytes())) {
            val savedName = stopInternal()
            onAutoStopped(RecordingStopReason.LowStorageAborted(savedName))
            return
        }

        synchronized(gate) {
            val m = muxer ?: return
            if (isConfig) {
                cachedVideoCsd = data.copyOf()
                return
            }
            if (videoTrackIdx < 0) {
                if (!isKeyFrame || cachedVideoCsd == null) return
                val fmt = MediaFormat.createVideoFormat(codec.mimeType, videoWidth, videoHeight).apply {
                    setByteBuffer("csd-0", ByteBuffer.wrap(cachedVideoCsd!!))
                }
                videoTrackIdx = m.addTrack(fmt)
                if (audioTrackIdx >= 0 || aacEncoder == null) {
                    m.start()
                    muxerStarted = true
                }
            }
            if (!muxerStarted) {
                m.start()
                muxerStarted = true
            }
            val safePts = ptsFilter.normalize(videoTrackIdx, ptsUs)
            val info = MediaCodec.BufferInfo().apply {
                offset = 0
                size = data.size
                presentationTimeUs = safePts
                flags = if (isKeyFrame) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0
            }
            runCatching { m.writeSampleData(videoTrackIdx, ByteBuffer.wrap(data), info) }
        }
    }

    override fun onPcm16(pcmLe: ByteArray, sampleRate: Int, channels: Int, ptsUs: Long) {
        if (!running.get() || pcmLe.isEmpty()) return
        synchronized(gate) {
            if (!muxerStarted && videoTrackIdx < 0) return
            val enc = ensureAacEncoderLocked(sampleRate, channels) ?: return
            val inIdx = runCatching { enc.dequeueInputBuffer(2_000L) }.getOrDefault(-1)
            if (inIdx >= 0) {
                val buf = enc.getInputBuffer(inIdx)
                if (buf != null) {
                    val toWrite = minOf(buf.capacity(), pcmLe.size)
                    buf.clear()
                    buf.put(pcmLe, 0, toWrite)
                    runCatching { enc.queueInputBuffer(inIdx, 0, toWrite, ptsUs, 0) }
                }
            }
            val info = MediaCodec.BufferInfo()
            while (true) {
                val outIdx = runCatching { enc.dequeueOutputBuffer(info, 0L) }.getOrDefault(-1)
                if (outIdx == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                    val m = muxer ?: break
                    if (audioTrackIdx < 0 && !muxerStarted) {
                        audioTrackIdx = m.addTrack(enc.outputFormat)
                    }
                } else if (outIdx >= 0) {
                    val outBuf = enc.getOutputBuffer(outIdx)
                    val m = muxer
                    if (outBuf != null && info.size > 0 && (info.flags and MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0 &&
                        muxerStarted && audioTrackIdx >= 0 && m != null
                    ) {
                        info.presentationTimeUs = ptsFilter.normalize(audioTrackIdx, info.presentationTimeUs)
                        runCatching { m.writeSampleData(audioTrackIdx, outBuf, info) }
                    }
                    runCatching { enc.releaseOutputBuffer(outIdx, false) }
                } else {
                    break
                }
            }
        }
    }

    fun stop(): RecordingStopReason {
        val savedName = stopInternal()
        return if (savedName.isNotEmpty()) {
            RecordingStopReason.Completed(savedName)
        } else {
            RecordingStopReason.Failed("Recording was not active.")
        }
    }

    private fun stopInternal(): String {
        synchronized(gate) {
            if (!running.getAndSet(false)) return ""
            aacEncoder?.let {
                runCatching { it.stop() }
                runCatching { it.release() }
            }
            aacEncoder = null

            val uri = mediaUri
            val started = muxerStarted
            muxer?.let {
                if (started) runCatching { it.stop() }
                runCatching { it.release() }
            }
            muxer = null
            muxerStarted = false

            runCatching { pfd?.close() }
            pfd = null

            val resolver = context.contentResolver
            if (uri != null) {
                if (!started) {
                    runCatching { resolver.delete(uri, null, null) }
                } else if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                    val doneVals = ContentValues().apply { put(MediaStore.Video.Media.IS_PENDING, 0) }
                    runCatching { resolver.update(uri, doneVals, null, null) }
                }
            }
            mediaUri = null
            cachedVideoCsd = null
            return if (started) fileName else ""
        }
    }

    private fun ensureAacEncoderLocked(sampleRate: Int, channels: Int): MediaCodec? {
        aacEncoder?.let { return it }
        aacSampleRate = sampleRate.coerceIn(8000, 48000)
        aacChannels = channels.coerceIn(1, 2)
        val fmt = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, aacSampleRate, aacChannels).apply {
            setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC)
            setInteger(MediaFormat.KEY_BIT_RATE, 128_000)
            setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 32 * 1024)
        }
        val mc = runCatching { MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC) }.getOrNull() ?: return null
        return try {
            mc.configure(fmt, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE)
            mc.start()
            aacEncoder = mc
            mc
        } catch (_: Exception) {
            runCatching { mc.release() }
            null
        }
    }
}
