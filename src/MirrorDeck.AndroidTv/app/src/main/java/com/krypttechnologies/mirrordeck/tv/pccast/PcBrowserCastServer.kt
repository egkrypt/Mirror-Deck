package com.krypttechnologies.mirrordeck.tv.pccast

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.media.AudioPcmTap
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.DataInputStream
import java.io.OutputStream
import java.net.ServerSocket
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.security.SecureRandom
import java.util.concurrent.atomic.AtomicBoolean
import javax.net.ServerSocketFactory
import kotlin.concurrent.thread

interface PcCastMediaSink : Closeable {
    fun onStreamMeta(width: Int, height: Int) {}
    fun onVideoFrame(codec: VideoCodecKind, isConfig: Boolean, isKeyFrame: Boolean, ptsUs: Long, data: ByteArray)
    fun onAudioPcm48k(pcm16Le: ByteArray, ptsUs: Long) {}
    override fun close() {}
}

class DecoderPcCastSink(
    private val videoDecoder: HardwareVideoDecoder,
    private val pcmTap: AudioPcmTap? = null
) : PcCastMediaSink {
    private val gate = Any()
    private var track: AudioTrack? = null
    private var activeCodec = VideoCodecKind.H264
    private var activeWidth = 1920
    private var activeHeight = 1080

    init {
        videoDecoder.start()
    }

    override fun onStreamMeta(width: Int, height: Int) {
        if (width in 16..4096 && height in 16..4096) {
            activeWidth = width
            activeHeight = height
            videoDecoder.setStreamFormat(activeCodec, activeWidth, activeHeight)
        }
    }

    override fun onVideoFrame(
        codec: VideoCodecKind,
        isConfig: Boolean,
        isKeyFrame: Boolean,
        ptsUs: Long,
        data: ByteArray
    ) {
        if (codec != activeCodec) {
            activeCodec = codec
            videoDecoder.setStreamFormat(codec, activeWidth, activeHeight)
        }
        videoDecoder.submitPacket(codec, data, ptsUs, explicitConfig = isConfig, explicitKeyFrame = isKeyFrame)
    }

    override fun onAudioPcm48k(pcm16Le: ByteArray, ptsUs: Long) {
        if (pcm16Le.isEmpty()) return
        pcmTap?.onPcm16(pcm16Le, 48_000, 2, ptsUs)
        synchronized(gate) {
            ensureTrackLocked()?.write(pcm16Le, 0, pcm16Le.size)
        }
    }

    private fun ensureTrackLocked(): AudioTrack? {
        track?.let { return it }
        val minBuf = AudioTrack.getMinBufferSize(48_000, AudioFormat.CHANNEL_OUT_STEREO, AudioFormat.ENCODING_PCM_16BIT)
        val attrs = AudioAttributes.Builder()
            .setUsage(AudioAttributes.USAGE_MEDIA)
            .setContentType(AudioAttributes.CONTENT_TYPE_MOVIE)
            .build()
        val fmt = AudioFormat.Builder()
            .setSampleRate(48_000)
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .setChannelMask(AudioFormat.CHANNEL_OUT_STEREO)
            .build()
        val builder = AudioTrack.Builder()
            .setAudioAttributes(attrs)
            .setAudioFormat(fmt)
            .setBufferSizeInBytes(maxOf(minBuf, 48_000 * 4 / 10))
            .setTransferMode(AudioTrack.MODE_STREAM)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            builder.setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
        }
        return runCatching { builder.build().apply { play() } }.getOrNull()?.also { track = it }
    }

    override fun close() {
        // The shared decoder belongs to the receiver service. Disconnecting a browser
        // must leave it available to AirPlay.
        synchronized(gate) {
            track?.let {
                runCatching { it.pause() }
                runCatching { it.flush() }
                runCatching { it.release() }
            }
            track = null
        }
    }
}

class PcBrowserCastServer(
    private val indexHtmlProvider: () -> String,
    private val sinkProvider: () -> PcCastMediaSink,
    private val accessEvaluator: (deviceId: String, deviceName: String) -> Boolean = { _, _ -> true },
    private val pinLimiter: PinAttemptLimiter = PinAttemptLimiter(),
    private val requirePinProvider: () -> Boolean = { true },
    private val onSessionConnected: (deviceId: String, deviceName: String) -> Unit = { _, _ -> },
    private val onSessionDisconnected: (deviceId: String) -> Unit = {}
) : Closeable {
    private val clients = com.krypttechnologies.mirrordeck.tv.network.LanClients()
    private val running = AtomicBoolean(false)
    private var serverSocket: ServerSocket? = null
    private var acceptThread: Thread? = null

    @Volatile
    var activePin: String = generateFourDigitPin()
        private set

    val boundPort: Int
        get() = serverSocket?.localPort ?: 0

    fun regeneratePin(): String = generateFourDigitPin().also { activePin = it }

    internal fun setPinForTest(pin: String) {
        activePin = pin
    }

    fun start(
        bindHost: String,
        port: Int = DEFAULT_PORT,
        socketFactory: ServerSocketFactory = LocalTlsIdentity.plainTestSocketFactory()
    ): Int {
        check(!running.getAndSet(true)) { "PcBrowserCastServer already running" }
        val srv = LocalTlsIdentity.bindServerSocket(socketFactory, bindHost, port)
        serverSocket = srv
        acceptThread = thread(isDaemon = true, name = "MirrorDeck-PcCastAccept") {
            while (running.get()) {
                val client = runCatching { srv.accept() }.getOrNull() ?: break
                clients.serve(client, "MirrorDeck-PcCastClient", { running.get() && serverSocket === srv }, ::handleClient)
            }
        }
        return srv.localPort
    }

    private fun handleClient(socket: Socket) {
        val remoteIp = socket.inetAddress?.hostAddress ?: "unknown"
        try {
            socket.soTimeout = 15_000
            val inp = DataInputStream(BufferedInputStream(socket.getInputStream()))
            val out = socket.getOutputStream()

            val headers = readHttpRequestHeaders(inp) ?: return
            val firstLine = headers.firstLine.split(' ')
            if (firstLine.size < 2) {
                writeHttpResponse(out, 400, "text/plain", "Bad Request".toByteArray())
                return
            }
            val method = firstLine[0].uppercase()
            val path = firstLine[1].substringBefore('?')

            val upgrade = headers.map["upgrade"]
            if (path == "/ws" && upgrade.equals("websocket", ignoreCase = true)) {
                val wsKey = headers.map["sec-websocket-key"]
                if (wsKey.isNullOrBlank()) {
                    writeHttpResponse(out, 400, "text/plain", "Missing Sec-WebSocket-Key".toByteArray())
                    return
                }
                val accept = WebSocketFrameCodec.computeAcceptKey(wsKey)
                val resp = buildString {
                    append("HTTP/1.1 101 Switching Protocols\r\n")
                    append("Upgrade: websocket\r\n")
                    append("Connection: Upgrade\r\n")
                    append("Sec-WebSocket-Accept: $accept\r\n")
                    append("\r\n")
                }
                out.write(resp.toByteArray(StandardCharsets.US_ASCII))
                out.flush()
                handleWebSocketSession(inp, out, remoteIp)
            } else if (method == "GET" && (path == "/" || path == "/index.html")) {
                val html = indexHtmlProvider().toByteArray(StandardCharsets.UTF_8)
                writeHttpResponse(out, 200, "text/html; charset=utf-8", html)
            } else if (method == "GET" && path == "/api/cast-info") {
                val reqPin = requirePinProvider()
                val jsonBody = """{"requirePin":$reqPin}""".toByteArray(StandardCharsets.UTF_8)
                writeHttpResponse(out, 200, "application/json; charset=utf-8", jsonBody)
            } else {
                writeHttpResponse(out, 404, "text/plain", "Not Found".toByteArray())
            }
        } catch (_: Exception) {
            // client disconnected
        } finally {
            runCatching { socket.close() }
        }
    }

    private fun handleWebSocketSession(inp: DataInputStream, out: OutputStream, clientIp: String) {
        if (pinLimiter.checkLockedSeconds(clientIp) > 0L) {
            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_TEXT, """{"ok":false,"error":"rate_limited"}""".toByteArray())
            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_CLOSE, ByteArray(0))
            return
        }

        val authFrame = WebSocketFrameCodec.readFrame(inp)
        if (authFrame.opcode != WebSocketFrameCodec.OPCODE_TEXT) {
            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_CLOSE, ByteArray(0))
            return
        }
        val handshake = PcCastProtocol.parseAuthJson(authFrame.text())
        val pinRequired = requirePinProvider()
        if (pinRequired) {
            val pinMatches = handshake != null && MessageDigest.isEqual(
                handshake.pin.trim().toByteArray(StandardCharsets.UTF_8),
                activePin.toByteArray(StandardCharsets.UTF_8)
            )
            val lockSec = pinLimiter.recordAttempt(clientIp, pinMatches)
            if (!pinMatches) {
                val err = if (lockSec > 0L) "rate_limited" else "invalid_pin"
                WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_TEXT, """{"ok":false,"error":"$err"}""".toByteArray())
                WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_CLOSE, ByteArray(0))
                return
            }
        }

        val devId = handshake?.deviceId?.takeIf { it.isNotBlank() } ?: "pc-$clientIp"
        val devName = handshake?.deviceName?.takeIf { it.isNotBlank() } ?: "Browser Cast"
        if (!accessEvaluator(devId, devName)) {
            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_TEXT, """{"ok":false,"error":"denied"}""".toByteArray())
            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_CLOSE, ByteArray(0))
            return
        }

        WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_TEXT, """{"ok":true}""".toByteArray())
        val sink = sinkProvider()
        onSessionConnected(devId, devName)
        try {
            while (running.get()) {
                val frame = WebSocketFrameCodec.readFrame(inp)
                when (frame.opcode) {
                    WebSocketFrameCodec.OPCODE_CLOSE -> break
                    WebSocketFrameCodec.OPCODE_PING -> WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_PONG, frame.payload)
                    WebSocketFrameCodec.OPCODE_TEXT -> {
                        val sdp = LanSdpFilter.filterLanHostCandidatesOnly(frame.text())
                        if (sdp.isNotBlank()) {
                            // Keep-alive / optional SDP echo with filtered LAN-only candidates
                            WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_TEXT, sdp.toByteArray(StandardCharsets.UTF_8))
                        }
                    }
                    WebSocketFrameCodec.OPCODE_BINARY -> {
                        val pkt = PcCastProtocol.decodeFrame(frame.payload)
                        dispatchMediaFrame(sink, pkt)
                    }
                }
            }
        } finally {
            runCatching { sink.close() }
            onSessionDisconnected(devId)
        }
    }

    override fun close() {
        running.set(false)
        runCatching { serverSocket?.close() }
        clients.closeAll()
        serverSocket = null
        acceptThread = null
    }

    internal data class ParsedHeaders(val firstLine: String, val map: Map<String, String>)

    companion object {
        const val DEFAULT_PORT = 8765
        private const val MAX_HEADER_BYTES = 16 * 1024

        fun generateFourDigitPin(): String = "%04d".format(java.util.Locale.ROOT, SecureRandom().nextInt(10_000))

        internal fun dispatchMediaFrame(sink: PcCastMediaSink, pkt: PcCastProtocol.MediaFrame) {
            when (pkt.type) {
                PcCastProtocol.TYPE_H264 ->
                    sink.onVideoFrame(VideoCodecKind.H264, pkt.isConfig, pkt.isKeyFrame, pkt.ptsUs, pkt.payload)
                PcCastProtocol.TYPE_HEVC ->
                    sink.onVideoFrame(VideoCodecKind.HEVC, pkt.isConfig, pkt.isKeyFrame, pkt.ptsUs, pkt.payload)
                PcCastProtocol.TYPE_PCM16_48K ->
                    sink.onAudioPcm48k(pkt.payload, pkt.ptsUs)
                PcCastProtocol.TYPE_META -> {
                    val dims = PcCastProtocol.decodeMetaPayload(pkt.payload)
                    if (dims != null) sink.onStreamMeta(dims.first, dims.second)
                }
            }
        }

        private fun readHttpRequestHeaders(inp: DataInputStream): ParsedHeaders? {
            val buf = ByteArrayOutputStream()
            var endMatch = 0
            while (buf.size() < MAX_HEADER_BYTES) {
                val b = inp.read()
                if (b < 0) return null
                buf.write(b)
                endMatch = when {
                    b == '\r'.code && (endMatch == 0 || endMatch == 2) -> endMatch + 1
                    b == '\n'.code && (endMatch == 1 || endMatch == 3) -> endMatch + 1
                    b == '\r'.code -> 1
                    else -> 0
                }
                if (endMatch == 4) break
            }
            if (endMatch != 4) return null
            val lines = String(buf.toByteArray(), StandardCharsets.US_ASCII).split("\r\n")
            val first = lines.firstOrNull { it.isNotBlank() } ?: return null
            val map = LinkedHashMap<String, String>()
            for (line in lines.drop(1)) {
                val idx = line.indexOf(':')
                if (idx > 0) {
                    map[line.substring(0, idx).trim().lowercase()] = line.substring(idx + 1).trim()
                }
            }
            return ParsedHeaders(first, map)
        }

        private fun writeHttpResponse(out: OutputStream, status: Int, contentType: String, body: ByteArray) {
            val statusText = when (status) {
                200 -> "OK"
                400 -> "Bad Request"
                404 -> "Not Found"
                else -> "Error"
            }
            val hdr = buildString {
                append("HTTP/1.1 $status $statusText\r\n")
                append("Content-Type: $contentType\r\n")
                append("Content-Length: ${body.size}\r\n")
                append("Cache-Control: no-store\r\n")
                append("Connection: close\r\n")
                append("\r\n")
            }
            out.write(hdr.toByteArray(StandardCharsets.US_ASCII))
            out.write(body)
            out.flush()
        }
    }
}
