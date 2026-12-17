package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import com.krypttechnologies.mirrordeck.tv.pccast.DirectLanStreamServer
import com.krypttechnologies.mirrordeck.tv.pccast.LanSdpFilter
import com.krypttechnologies.mirrordeck.tv.pccast.PcBrowserCastServer
import com.krypttechnologies.mirrordeck.tv.pccast.PcCastMediaSink
import com.krypttechnologies.mirrordeck.tv.pccast.PcCastProtocol
import com.krypttechnologies.mirrordeck.tv.pccast.PinAttemptLimiter
import com.krypttechnologies.mirrordeck.tv.pccast.WebSocketFrameCodec
import com.krypttechnologies.mirrordeck.tv.uvc.ExternalCaptureState
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.BufferedInputStream
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.IOException
import java.net.Socket
import java.nio.charset.StandardCharsets
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

class PcCastAndProtocolTest {

    @Test
    fun `WebSocketFrameCodec satisfies RFC 6455 accept vector and masked frame round-trip`() {
        assertEquals(
            "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=",
            WebSocketFrameCodec.computeAcceptKey("dGhlIHNhbXBsZSBub25jZQ==")
        )

        val payload = "hello-mirror-deck-ws".toByteArray(StandardCharsets.UTF_8)
        val wire = ByteArrayOutputStream()
        WebSocketFrameCodec.writeFrame(wire, WebSocketFrameCodec.OPCODE_BINARY, payload, mask = true)
        val decoded = WebSocketFrameCodec.readFrame(ByteArrayInputStream(wire.toByteArray()))
        assertEquals(WebSocketFrameCodec.OPCODE_BINARY, decoded.opcode)
        assertArrayEquals(payload, decoded.payload)
    }

    @Test
    fun `LanSdpFilter strips reflexive relay and public candidates keeping only RFC 1918 host candidates`() {
        val rawSdp = listOf(
            "v=0",
            "m=video 9 UDP/TLS/RTP/SAVPF 96",
            "a=candidate:1 1 udp 2122260223 192.168.1.42 54321 typ host",
            "a=candidate:2 1 udp 1686052607 203.0.113.99 61234 typ srflx raddr 192.168.1.42 rport 54321",
            "a=candidate:3 1 udp 41885439 198.51.100.77 3478 typ relay raddr 203.0.113.99 rport 61234",
            "a=candidate:4 1 udp 2122260223 8.8.8.8 55555 typ host",
            "a=candidate:5 1 udp 2122260223 10.0.0.12 50000 typ host"
        ).joinToString("\r\n")

        val filtered = LanSdpFilter.filterLanHostCandidatesOnly(rawSdp)
        assertTrue("192.168.1.42 54321 typ host" in filtered)
        assertTrue("10.0.0.12 50000 typ host" in filtered)
        assertFalse("typ srflx" in filtered)
        assertFalse("typ relay" in filtered)
        assertFalse("8.8.8.8" in filtered)
    }

    @Test
    fun `PcCastProtocol encodes decodes MDECK1 media frames and enforces bounds`() {
        val idr = byteArrayOf(0x00, 0x00, 0x00, 0x01, 0x65, 0x88.toByte())
        val raw = PcCastProtocol.encodeFrame(
            type = PcCastProtocol.TYPE_H264,
            flags = PcCastProtocol.FLAG_CONFIG or PcCastProtocol.FLAG_KEY_FRAME,
            ptsUs = 42_000L,
            payload = idr
        )
        val decoded = PcCastProtocol.decodeFrame(raw)
        assertEquals(PcCastProtocol.TYPE_H264, decoded.type)
        assertTrue(decoded.isConfig)
        assertTrue(decoded.isKeyFrame)
        assertEquals(42_000L, decoded.ptsUs)
        assertArrayEquals(idr, decoded.payload)

        assertThrows(IOException::class.java) {
            PcCastProtocol.decodeFrame(byteArrayOf(1, 2, 3))
        }
    }

    @Test
    fun `PcBrowserCastServer and DirectLanStreamServer gate on PIN and deliver video frames cleanly`() {
        val latch = CountDownLatch(1)
        var receivedMeta: Pair<Int, Int>? = null
        var receivedCodec: VideoCodecKind? = null
        var receivedPayload: ByteArray? = null

        val testSinkFactory = {
            object : PcCastMediaSink {
                override fun onStreamMeta(width: Int, height: Int) {
                    receivedMeta = width to height
                }

                override fun onVideoFrame(
                    codec: VideoCodecKind,
                    isConfig: Boolean,
                    isKeyFrame: Boolean,
                    ptsUs: Long,
                    data: ByteArray
                ) {
                    receivedCodec = codec
                    receivedPayload = data
                    latch.countDown()
                }
            }
        }

        val server = PcBrowserCastServer(
            indexHtmlProvider = { "<html>Mirror Deck PC Cast</html>" },
            sinkProvider = testSinkFactory,
            pinLimiter = PinAttemptLimiter(maxFailures = 5)
        )
        server.setPinForTest("4829")
        val port = server.start("127.0.0.1", 0)

        server.use {
            // 1. GET / serves browser HTML
            Socket("127.0.0.1", port).use { s ->
                val out = s.getOutputStream()
                out.write("GET / HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n".toByteArray())
                out.flush()
                val resp = String(s.getInputStream().readBytes(), StandardCharsets.UTF_8)
                assertTrue("200 OK" in resp)
                assertTrue("Mirror Deck PC Cast" in resp)
            }

            // 2. Wrong PIN on WebSocket gets rejected cleanly
            Socket("127.0.0.1", port).use { s ->
                val inp = DataInputStream(BufferedInputStream(s.getInputStream()))
                val out = s.getOutputStream()
                upgradeWs(inp, out, port)
                WebSocketFrameCodec.writeFrame(
                    out,
                    WebSocketFrameCodec.OPCODE_TEXT,
                    """{"pin":"0000","deviceId":"pc1","deviceName":"Win11"}""".toByteArray(),
                    mask = true
                )
                val authResp = WebSocketFrameCodec.readFrame(inp).text()
                assertTrue("\"ok\":false" in authResp)
            }

            // 3. Valid PIN upgrades and delivers META + H.264 frame
            Socket("127.0.0.1", port).use { s ->
                val inp = DataInputStream(BufferedInputStream(s.getInputStream()))
                val out = s.getOutputStream()
                upgradeWs(inp, out, port)
                WebSocketFrameCodec.writeFrame(
                    out,
                    WebSocketFrameCodec.OPCODE_TEXT,
                    """{"pin":"4829","deviceId":"pc1","deviceName":"Win11"}""".toByteArray(),
                    mask = true
                )
                val authResp = WebSocketFrameCodec.readFrame(inp).text()
                assertTrue("\"ok\":true" in authResp)

                val metaFrame = PcCastProtocol.encodeFrame(
                    PcCastProtocol.TYPE_META,
                    0,
                    0L,
                    PcCastProtocol.encodeMetaPayload(1920, 1080)
                )
                WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_BINARY, metaFrame, mask = true)

                val idr = byteArrayOf(0, 0, 0, 1, 0x65, 0x42)
                val videoFrame = PcCastProtocol.encodeFrame(
                    PcCastProtocol.TYPE_H264,
                    PcCastProtocol.FLAG_KEY_FRAME,
                    1_000_000L,
                    idr
                )
                WebSocketFrameCodec.writeFrame(out, WebSocketFrameCodec.OPCODE_BINARY, videoFrame, mask = true)
                assertTrue(latch.await(3, TimeUnit.SECONDS))
                assertEquals(1920 to 1080, receivedMeta)
                assertEquals(VideoCodecKind.H264, receivedCodec)
                assertArrayEquals(idr, receivedPayload)
            }
        }

        // 4. DirectLanStreamServer test
        val directLatch = CountDownLatch(1)
        var directHevc = false
        val direct = DirectLanStreamServer(
            context = null,
            sinkProvider = {
                object : PcCastMediaSink {
                    override fun onVideoFrame(
                        codec: VideoCodecKind,
                        isConfig: Boolean,
                        isKeyFrame: Boolean,
                        ptsUs: Long,
                        data: ByteArray
                    ) {
                        directHevc = codec == VideoCodecKind.HEVC
                        directLatch.countDown()
                    }
                }
            },
            expectedPinProvider = { "7731" }
        )
        val dPort = direct.start("127.0.0.1", 0)
        direct.use {
            Socket("127.0.0.1", dPort).use { s ->
                val out = s.getOutputStream()
                val inp = DataInputStream(BufferedInputStream(s.getInputStream()))
                out.write(DirectLanStreamServer.buildAuthPacket("7731", "obs1", "OBS-PC"))
                out.flush()
                val ack = inp.readLineCompatible()
                assertEquals("OKAY", ack)

                out.write(
                    PcCastProtocol.encodeFrame(
                        PcCastProtocol.TYPE_HEVC,
                        PcCastProtocol.FLAG_KEY_FRAME,
                        2_000L,
                        byteArrayOf(0, 0, 0, 1, 0x26, 0x01)
                    )
                )
                out.flush()
                assertTrue(directLatch.await(3, TimeUnit.SECONDS))
                assertTrue(directHevc)
            }
        }
        assertTrue(ExternalCaptureState.EXPERIMENTAL_NOTICE.contains("Experimental"))

        // 5. Optional PIN WebCast (/api/cast-info + zero-PIN WS session)
        val openLatch = CountDownLatch(1)
        val openCast = PcBrowserCastServer(
            indexHtmlProvider = { "<html>Open Cast</html>" },
            sinkProvider = {
                object : PcCastMediaSink {
                    override fun onVideoFrame(codec: VideoCodecKind, isConfig: Boolean, isKeyFrame: Boolean, ptsUs: Long, data: ByteArray) {}
                }
            },
            requirePinProvider = { false },
            onSessionConnected = { _, _ -> openLatch.countDown() }
        )
        val openPort = openCast.start("127.0.0.1", 0)
        openCast.use {
            val infoConn = (java.net.URL("http://127.0.0.1:$openPort/api/cast-info").openConnection() as java.net.HttpURLConnection)
            assertEquals(200, infoConn.responseCode)
            val infoBody = infoConn.inputStream.use { it.readBytes().toString(StandardCharsets.UTF_8) }
            assertTrue("\"requirePin\":false" in infoBody)

            Socket("127.0.0.1", openPort).use { s ->
                val inp = DataInputStream(BufferedInputStream(s.getInputStream()))
                val out = s.getOutputStream()
                upgradeWs(inp, out, openPort)
                WebSocketFrameCodec.writeFrame(
                    out,
                    WebSocketFrameCodec.OPCODE_TEXT,
                    """{"pin":"","deviceId":"dex1","deviceName":"Samsung DeX"}""".toByteArray(),
                    mask = true
                )
                val authResp = WebSocketFrameCodec.readFrame(inp).text()
                assertTrue("\"ok\":true" in authResp)
                assertTrue(openLatch.await(3, TimeUnit.SECONDS))
            }
        }
    }

    private fun upgradeWs(inp: DataInputStream, out: java.io.OutputStream, port: Int) {
        val req = buildString {
            append("GET /ws HTTP/1.1\r\n")
            append("Host: 127.0.0.1:$port\r\n")
            append("Upgrade: websocket\r\n")
            append("Connection: Upgrade\r\n")
            append("Sec-WebSocket-Key: dGhlIHNhbXBsZSBub25jZQ==\r\n")
            append("Sec-WebSocket-Version: 13\r\n\r\n")
        }
        out.write(req.toByteArray(StandardCharsets.US_ASCII))
        out.flush()
        val lines = mutableListOf<String>()
        while (true) {
            val l = inp.readLineCompatible()
            if (l.isEmpty()) break
            lines.add(l)
        }
        assertTrue(lines.first().startsWith("HTTP/1.1 101"))
    }

    private fun DataInputStream.readLineCompatible(): String {
        val sb = StringBuilder()
        while (true) {
            val b = read()
            if (b < 0 || b == '\n'.code) break
            if (b != '\r'.code) sb.append(b.toChar())
        }
        return sb.toString()
    }
}
