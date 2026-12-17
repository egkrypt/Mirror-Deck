package com.krypttechnologies.mirrordeck.tv.media

import android.media.MediaCodec
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.view.Surface
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.io.ByteArrayOutputStream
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
    val framesReceived: Long = 0,
    val framesDecoded: Long = 0,
    val droppedPackets: Long = 0,
    val hardwareAccelerated: Boolean = true,
    val codecName: String = "",
    val lastError: String? = null
)

class EncodedVideoPacket(
    val codec: VideoCodecKind,
    val data: ByteArray,
    val ptsUs: Long,
    val isConfig: Boolean,
    val isKeyFrame: Boolean
)

data class SplitAnnexBPacket(
    val vps: ByteArray?,
    val sps: ByteArray?,
    val pps: ByteArray?,
    val frameData: ByteArray?,
    val isKeyFrame: Boolean
) {
    val hasConfig: Boolean get() = vps != null || sps != null || pps != null
}

object AnnexBNalSplitter {
    private val START_CODE_4 = byteArrayOf(0, 0, 0, 1)

    fun split(codec: VideoCodecKind, rawData: ByteArray, explicitKeyFrame: Boolean? = null): SplitAnnexBPacket {
        if (codec == VideoCodecKind.AV1 || rawData.isEmpty()) {
            return SplitAnnexBPacket(null, null, null, if (rawData.isEmpty()) null else rawData, explicitKeyFrame ?: false)
        }
        val annexB = ensureAnnexB(rawData)
        val nals = extractNalUnits(annexB)
        if (nals.isEmpty()) {
            return SplitAnnexBPacket(null, null, null, annexB, explicitKeyFrame ?: false)
        }

        var vps: ByteArray? = null
        var sps: ByteArray? = null
        var pps: ByteArray? = null
        var hasKey = explicitKeyFrame ?: false
        val frameOut = ByteArrayOutputStream()

        for (nal in nals) {
            if (nal.isEmpty()) continue
            val hdr = nal[0].toInt() and 0xFF
            when (codec) {
                VideoCodecKind.H264 -> {
                    when (hdr and 0x1F) {
                        7 -> sps = wrapStartCode(nal)
                        8 -> pps = wrapStartCode(nal)
                        5 -> {
                            hasKey = true
                            frameOut.write(START_CODE_4)
                            frameOut.write(nal)
                        }
                        else -> {
                            frameOut.write(START_CODE_4)
                            frameOut.write(nal)
                        }
                    }
                }
                VideoCodecKind.HEVC -> {
                    when ((hdr ushr 1) and 0x3F) {
                        32 -> vps = wrapStartCode(nal)
                        33 -> sps = wrapStartCode(nal)
                        34 -> pps = wrapStartCode(nal)
                        in 16..21 -> {
                            hasKey = true
                            frameOut.write(START_CODE_4)
                            frameOut.write(nal)
                        }
                        else -> {
                            frameOut.write(START_CODE_4)
                            frameOut.write(nal)
                        }
                    }
                }
                VideoCodecKind.AV1 -> {
                    frameOut.write(nal)
                }
            }
        }

        val frameBytes = frameOut.toByteArray().takeIf { it.isNotEmpty() }
        return SplitAnnexBPacket(
            vps = vps,
            sps = sps,
            pps = pps,
            frameData = frameBytes,
            isKeyFrame = hasKey
        )
    }

    /** Convert 4-byte length-prefixed AVCC/HVCC to Annex-B when start codes are absent. */
    fun ensureAnnexB(data: ByteArray): ByteArray {
        if (data.size < 4) return data
        if (data[0].toInt() == 0 && data[1].toInt() == 0 &&
            (data[2].toInt() == 1 || (data[2].toInt() == 0 && data[3].toInt() == 1))
        ) {
            return data
        }
        var offset = 0
        val out = ByteArrayOutputStream(data.size + 16)
        while (offset + 4 <= data.size) {
            val len = ((data[offset].toInt() and 0xFF) shl 24) or
                ((data[offset + 1].toInt() and 0xFF) shl 16) or
                ((data[offset + 2].toInt() and 0xFF) shl 8) or
                (data[offset + 3].toInt() and 0xFF)
            offset += 4
            if (len <= 0 || offset + len > data.size) {
                return data
            }
            out.write(START_CODE_4)
            out.write(data, offset, len)
            offset += len
        }
        return if (offset == data.size && out.size() > 0) out.toByteArray() else data
    }

    private fun wrapStartCode(nal: ByteArray): ByteArray {
        val out = ByteArray(4 + nal.size)
        out[0] = 0; out[1] = 0; out[2] = 0; out[3] = 1
        System.arraycopy(nal, 0, out, 4, nal.size)
        return out
    }

    private fun extractNalUnits(annexB: ByteArray): List<ByteArray> {
        val starts = ArrayList<Int>(4)
        val lengths = ArrayList<Int>(4)
        var i = 0
        while (i + 3 <= annexB.size) {
            if (annexB[i].toInt() == 0 && annexB[i + 1].toInt() == 0) {
                val scLen = when {
                    i + 2 < annexB.size && annexB[i + 2].toInt() == 1 -> 3
                    i + 3 < annexB.size && annexB[i + 2].toInt() == 0 && annexB[i + 3].toInt() == 1 -> 4
                    else -> 0
                }
                if (scLen > 0) {
                    starts.add(i)
                    lengths.add(scLen)
                    i += scLen
                    continue
                }
            }
            i++
        }
        if (starts.isEmpty()) return emptyList()
        val units = ArrayList<ByteArray>(starts.size)
        for (idx in starts.indices) {
            val payloadStart = starts[idx] + lengths[idx]
            val payloadEnd = if (idx + 1 < starts.size) starts[idx + 1] else annexB.size
            if (payloadEnd > payloadStart) {
                units.add(annexB.copyOfRange(payloadStart, payloadEnd))
            }
        }
        return units
    }
}

object AnnexBNalInspector {
    fun isConfigOrKeyFrame(codec: VideoCodecKind, data: ByteArray): Pair<Boolean, Boolean> {
        val split = AnnexBNalSplitter.split(codec, data)
        return split.hasConfig to split.isKeyFrame
    }
}

/** Retains parameter sets + most recent IDR GOP so late Surface attachment renders immediately. */
class GopReplayBuffer(private val maxGopFrames: Int = 90) {
    private val lock = ReentrantLock()
    private var codec: VideoCodecKind = VideoCodecKind.H264
    private var vps: ByteArray? = null
    private var sps: ByteArray? = null
    private var pps: ByteArray? = null
    private val gop = ArrayList<EncodedVideoPacket>(32)

    fun reset(newCodec: VideoCodecKind? = null) = lock.withLock {
        if (newCodec != null) codec = newCodec
        vps = null
        sps = null
        pps = null
        gop.clear()
    }

    fun record(kind: VideoCodecKind, split: SplitAnnexBPacket, ptsUs: Long) = lock.withLock {
        if (kind != codec) {
            codec = kind
            vps = null
            sps = null
            pps = null
            gop.clear()
        }
        split.vps?.let { vps = it }
        split.sps?.let { sps = it }
        split.pps?.let { pps = it }
        val frame = split.frameData ?: return@withLock
        if (split.isKeyFrame) {
            gop.clear()
        }
        if (gop.isNotEmpty() || split.isKeyFrame || kind == VideoCodecKind.AV1) {
            if (gop.size >= maxGopFrames) {
                if (gop.size > 1) gop.removeAt(1) else gop.clear()
            }
            gop.add(EncodedVideoPacket(kind, frame, ptsUs, isConfig = false, isKeyFrame = split.isKeyFrame))
        }
    }

    fun currentSps(): ByteArray? = lock.withLock { sps?.copyOf() }
    fun currentPps(): ByteArray? = lock.withLock { pps?.copyOf() }
    fun currentVps(): ByteArray? = lock.withLock { vps?.copyOf() }

    fun combinedCsdZero(kind: VideoCodecKind): ByteArray? = lock.withLock {
        if (kind != codec) return@withLock null
        when (kind) {
            VideoCodecKind.H264 -> sps?.copyOf()
            VideoCodecKind.HEVC -> {
                val out = ByteArrayOutputStream()
                vps?.let { out.write(it) }
                sps?.let { out.write(it) }
                pps?.let { out.write(it) }
                out.toByteArray().takeIf { it.isNotEmpty() }
            }
            VideoCodecKind.AV1 -> null
        }
    }

    fun snapshotFrames(): List<EncodedVideoPacket> = lock.withLock {
        gop.map { EncodedVideoPacket(it.codec, it.data.copyOf(), it.ptsUs, it.isConfig, it.isKeyFrame) }
    }
}

class BoundedVideoQueue(private val capacity: Int = 90) {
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

    fun replaceWithReplayAndLatest(replay: List<EncodedVideoPacket>) {
        lock.withLock {
            val tail = items.toList()
            items.clear()
            for (pkt in replay) {
                if (items.size < capacity) items.addLast(pkt)
            }
            val lastReplayPts = replay.lastOrNull()?.ptsUs ?: -1L
            for (pkt in tail) {
                if (pkt.ptsUs > lastReplayPts && items.size < capacity) {
                    items.addLast(pkt)
                }
            }
            if (items.isNotEmpty()) notEmpty.signal()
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
    private val gopBuffer = GopReplayBuffer(maxGopFrames = 90)
    private val surfaceGate = Any()
    private var surface: Surface? = null
    private var codec: MediaCodec? = null
    private var configuredFormat: VideoStreamFormat? = null
    private var usingHardware = true
    private var activeCodecName = ""
    private var lastErrorMessage: String? = null
    private var lowLatency = true
    private var tap: EncodedVideoTap? = null

    @Volatile
    private var running = false
    @Volatile
    private var framesReceived = 0L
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

    fun clearStreamState() {
        framesReceived = 0L
        lastErrorMessage = null
        queue.clear()
        gopBuffer.reset(pendingFormat.codec)
        synchronized(surfaceGate) {
            releaseCodecLocked()
        }
        _stats.value = VideoDecoderStats()
    }

    fun attachSurface(newSurface: Surface?) {
        synchronized(surfaceGate) {
            if (surface === newSurface) return
            releaseCodecLocked()
            surface = newSurface
            if (newSurface != null && running) {
                reconfigureCodecLocked(pendingFormat)
                val replay = gopBuffer.snapshotFrames()
                if (replay.isNotEmpty()) {
                    queue.replaceWithReplayAndLatest(replay)
                }
            }
        }
    }

    fun setStreamFormat(kind: VideoCodecKind, width: Int, height: Int) {
        val safeW = width.coerceIn(16, 4096)
        val safeH = height.coerceIn(16, 4096)
        val next = VideoStreamFormat(kind, safeW, safeH)
        synchronized(surfaceGate) {
            if (next.codec != pendingFormat.codec) {
                gopBuffer.reset(next.codec)
            }
            if (next != pendingFormat) {
                pendingFormat = next
                if (running && surface != null) {
                    reconfigureCodecLocked(next)
                    val replay = gopBuffer.snapshotFrames()
                    if (replay.isNotEmpty()) {
                        queue.replaceWithReplayAndLatest(replay)
                    }
                }
            }
        }
    }

    fun start() {
        if (running) return
        running = true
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
        }
        gopBuffer.reset()
        framesReceived = 0L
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
        framesReceived++
        val split = AnnexBNalSplitter.split(codec, data, explicitKeyFrame)
        gopBuffer.record(codec, split, ptsUs)

        // Always enqueue pure parameter sets before the slice so mid-stream resolution/rotation changes reconfigure cleanly
        if (split.hasConfig) {
            val csd = gopBuffer.combinedCsdZero(codec)
            val pps = if (codec == VideoCodecKind.H264) gopBuffer.currentPps() else null
            val configBytes = buildCombinedConfigBytes(csd, pps)
            if (configBytes != null) {
                tap?.onSample(codec, configBytes, ptsUs, isConfig = true, isKeyFrame = false)
                queue.enqueue(EncodedVideoPacket(codec, configBytes, ptsUs, isConfig = true, isKeyFrame = false))
            }
        }

        val frameBytes = split.frameData
        if (frameBytes != null && explicitConfig != true) {
            tap?.onSample(codec, frameBytes, ptsUs, isConfig = false, isKeyFrame = split.isKeyFrame)
            queue.enqueue(
                EncodedVideoPacket(
                    codec = codec,
                    data = frameBytes,
                    ptsUs = ptsUs,
                    isConfig = false,
                    isKeyFrame = split.isKeyFrame
                )
            )
        } else if (!split.hasConfig && explicitConfig == true) {
            tap?.onSample(codec, data, ptsUs, isConfig = true, isKeyFrame = false)
            queue.enqueue(EncodedVideoPacket(codec, data, ptsUs, isConfig = true, isKeyFrame = false))
        }
    }

    private fun buildCombinedConfigBytes(csd0: ByteArray?, pps: ByteArray?): ByteArray? {
        if (csd0 == null && pps == null) return null
        val out = ByteArrayOutputStream()
        csd0?.let { out.write(it) }
        pps?.let { out.write(it) }
        return out.toByteArray()
    }

    private fun workerLoop() {
        var windowStartMs = System.currentTimeMillis()
        var windowFrames = 0
        var totalDecoded = 0L
        val info = MediaCodec.BufferInfo()

        while (running) {
            val hasSurface = synchronized(surfaceGate) { surface != null }
            if (!hasSurface) {
                // Keep queued GOP frames intact until UI TextureView surface is attached.
                Thread.sleep(15)
                publishPeriodicStats(windowStartMs, windowFrames, totalDecoded)?.let {
                    windowStartMs = it
                    windowFrames = 0
                }
                continue
            }

            val pkt = queue.takeBlocking(35)
            if (!running) break

            if (pkt != null) {
                var activeCodec: MediaCodec?
                synchronized(surfaceGate) {
                    if (codec == null && surface != null) {
                        reconfigureCodecLocked(pendingFormat.copy(codec = pkt.codec))
                    } else if (configuredFormat != null && configuredFormat!!.codec != pkt.codec && surface != null) {
                        reconfigureCodecLocked(pendingFormat.copy(codec = pkt.codec))
                    }
                    activeCodec = codec
                }
                if (activeCodec != null) {
                    feedInputPacket(activeCodec!!, pkt)
                }
            }

            val drainTarget = synchronized(surfaceGate) { codec }
            if (drainTarget != null) {
                var safety = 0
                while (running && safety++ < 12) {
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
                            val (w, h) = extractDisplayDimensions(outFmt)
                            if (w > 0 && h > 0) {
                                _stats.value = _stats.value.copy(width = w, height = h)
                            }
                        }
                    } else {
                        break
                    }
                }
            }

            publishPeriodicStats(windowStartMs, windowFrames, totalDecoded)?.let {
                windowStartMs = it
                windowFrames = 0
            }
        }
    }

    private fun publishPeriodicStats(windowStartMs: Long, windowFrames: Int, totalDecoded: Long): Long? {
        val now = System.currentTimeMillis()
        if (now - windowStartMs < 500L) return null
        val elapsedSec = ((now - windowStartMs).coerceAtLeast(1L)) / 1000.0
        val fpsEstimate = if (windowFrames > 0) kotlin.math.round(windowFrames / elapsedSec).toInt() else 0
        val fmt = synchronized(surfaceGate) { configuredFormat ?: pendingFormat }
        _stats.value = VideoDecoderStats(
            codec = fmt.codec,
            width = _stats.value.width.takeIf { it > 0 } ?: fmt.width,
            height = _stats.value.height.takeIf { it > 0 } ?: fmt.height,
            fps = fpsEstimate,
            framesReceived = framesReceived,
            framesDecoded = totalDecoded,
            droppedPackets = queue.droppedCount,
            hardwareAccelerated = usingHardware,
            codecName = activeCodecName,
            lastError = lastErrorMessage
        )
        return now
    }

    private fun extractDisplayDimensions(outFmt: MediaFormat): Pair<Int, Int> {
        val hasCrop = outFmt.containsKey("crop-right") && outFmt.containsKey("crop-left") &&
            outFmt.containsKey("crop-bottom") && outFmt.containsKey("crop-top")
        if (hasCrop) {
            val cw = outFmt.getInteger("crop-right") - outFmt.getInteger("crop-left") + 1
            val ch = outFmt.getInteger("crop-bottom") - outFmt.getInteger("crop-top") + 1
            if (cw > 0 && ch > 0) return cw to ch
        }
        val w = if (outFmt.containsKey(MediaFormat.KEY_WIDTH)) outFmt.getInteger(MediaFormat.KEY_WIDTH) else 0
        val h = if (outFmt.containsKey(MediaFormat.KEY_HEIGHT)) outFmt.getInteger(MediaFormat.KEY_HEIGHT) else 0
        return w to h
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
        if (pkt.isConfig) {
            flags = MediaCodec.BUFFER_FLAG_CODEC_CONFIG
        } else if (pkt.isKeyFrame) {
            flags = MediaCodec.BUFFER_FLAG_KEY_FRAME
        }
        runCatching { mc.queueInputBuffer(inIdx, 0, pkt.data.size, pkt.ptsUs, flags) }
    }

    private fun buildMediaFormat(fmt: VideoStreamFormat, includeLowLatency: Boolean): MediaFormat {
        return MediaFormat.createVideoFormat(fmt.codec.mimeType, fmt.width, fmt.height).apply {
            if (includeLowLatency && Build.VERSION.SDK_INT >= Build.VERSION_CODES.R && lowLatency) {
                setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
            }
            if (includeLowLatency) {
                setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 2 * 1024 * 1024)
            }
            if (fmt.codec == VideoCodecKind.H264) {
                gopBuffer.currentSps()?.let { setByteBuffer("csd-0", ByteBuffer.wrap(it)) }
                gopBuffer.currentPps()?.let { setByteBuffer("csd-1", ByteBuffer.wrap(it)) }
            } else {
                gopBuffer.combinedCsdZero(fmt.codec)?.let { setByteBuffer("csd-0", ByteBuffer.wrap(it)) }
            }
        }
    }

    private fun reconfigureCodecLocked(fmt: VideoStreamFormat) {
        releaseCodecLocked()
        val surf = surface ?: return

        var created: MediaCodec? = null
        var isHw = true
        var lastErr: String? = null

        // Tier 1: Hardware decoder with low-latency hint
        try {
            val c = MediaCodec.createDecoderByType(fmt.codec.mimeType)
            c.configure(buildMediaFormat(fmt, includeLowLatency = true), surf, null, 0)
            c.start()
            created = c
        } catch (e: Exception) {
            lastErr = e.message ?: e.javaClass.simpleName
            runCatching { created?.release() }
            created = null
        }

        // Tier 2: Hardware decoder without optional low-latency / max-input-size keys
        if (created == null) {
            try {
                val c = MediaCodec.createDecoderByType(fmt.codec.mimeType)
                c.configure(buildMediaFormat(fmt, includeLowLatency = false), surf, null, 0)
                c.start()
                created = c
                lastErr = null
            } catch (e: Exception) {
                lastErr = e.message ?: e.javaClass.simpleName
                runCatching { created?.release() }
                created = null
            }
        }

        // Tier 3: Software decoder fallback
        if (created == null) {
            val swName = findSoftwareDecoder(fmt.codec.mimeType)
            if (swName != null) {
                isHw = false
                try {
                    val c = MediaCodec.createByCodecName(swName)
                    c.configure(buildMediaFormat(fmt, includeLowLatency = false), surf, null, 0)
                    c.start()
                    created = c
                    lastErr = null
                } catch (e: Exception) {
                    lastErr = e.message ?: e.javaClass.simpleName
                    runCatching { created?.release() }
                    created = null
                }
            }
        }

        codec = created
        usingHardware = created?.let { runCatching { DisplayCapabilityMath.isHardwareCodec(it.codecInfo) }.getOrDefault(isHw) } ?: isHw
        activeCodecName = created?.name.orEmpty()
        lastErrorMessage = if (created != null) null else lastErr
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
        activeCodecName = ""
    }
}
