package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.adb.AdbClient
import com.krypttechnologies.mirrordeck.tv.adb.AdbConstants
import com.krypttechnologies.mirrordeck.tv.adb.AdbKeyManager
import com.krypttechnologies.mirrordeck.tv.adb.AdbMessage
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairing
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairingChannel
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairingResult
import com.krypttechnologies.mirrordeck.tv.adb.AdbSpake2Math
import com.krypttechnologies.mirrordeck.tv.adb.AdbSpake2Session
import com.krypttechnologies.mirrordeck.tv.adb.AndroidClipboardHelper
import com.krypttechnologies.mirrordeck.tv.adb.AndroidFileTransfer
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.adb.AndroidTargetCandidate
import com.krypttechnologies.mirrordeck.tv.adb.AutoReconnectTracker
import com.krypttechnologies.mirrordeck.tv.adb.TcpAdbTransport
import com.krypttechnologies.mirrordeck.tv.core.QrCodeGenerator
import com.krypttechnologies.mirrordeck.tv.core.SoftwareAesGcmCipher
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertInstanceOf
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertThrows
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.DataInputStream
import java.io.File
import java.net.InetAddress
import java.net.ServerSocket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.security.Signature
import java.util.Base64
import java.util.concurrent.BlockingQueue
import java.util.concurrent.LinkedBlockingQueue
import kotlin.concurrent.thread

class AdbClientAndQrTest {

    @Test
    fun `QrCodeGenerator produces valid Version 4-M 33x33 matrix for WIFI ADB payload`() {
        val session = AdbPairing.generateQrSession()
        assertTrue(session.serviceName.startsWith("studio-"))
        assertEquals(12, session.password.length)
        assertTrue(session.payload.startsWith("WIFI:T:ADB;S:studio-"))
        assertTrue(session.payload.endsWith(";;"))

        val m = session.qrMatrix
        assertEquals(33, m.size)
        // Top-left 7x7 finder center (3,3) is dark, ring around center (1,1) is light, border (0,0) is dark
        assertTrue(m[0, 0])
        assertFalse(m[1, 1])
        assertTrue(m[3, 3])
        // Top-right & bottom-left finder centers
        assertTrue(m[3, 29])
        assertTrue(m[29, 3])
        // Version 4 alignment pattern center at (26, 26)
        assertTrue(m[26, 26])
        assertFalse(m[25, 25])
        assertTrue(m[24, 24])
        // Fixed dark module at (25, 8)
        assertTrue(m[25, 8])

        assertThrows(IllegalArgumentException::class.java) {
            QrCodeGenerator.encode("x".repeat(63))
        }
    }

    @Test
    fun `AdbMessage encodes and decodes 24-byte header checksum and magic`() {
        val payload = "host::features=shell_v2".toByteArray(StandardCharsets.UTF_8)
        val msg = AdbMessage(AdbConstants.CMD_CNXN, AdbConstants.A_VERSION, AdbConstants.MAX_PAYLOAD, payload)
        val wire = msg.encode()
        assertEquals(24 + payload.size, wire.size)

        val decoded = AdbMessage.readFrom(ByteArrayInputStream(wire))
        assertEquals(msg, decoded)

        val corrupted = wire.copyOf()
        corrupted[20] = (corrupted[20].toInt() xor 0xFF).toByte()
        assertThrows(IllegalStateException::class.java) {
            AdbMessage.readFrom(ByteArrayInputStream(corrupted))
        }
    }

    @Test
    fun `AdbKeyManager persists RSA keypair in TrustStore and signs 20-byte ADB challenge`(@TempDir dir: File) {
        val trust = TrustStore(dir, SoftwareAesGcmCipher())
        val km1 = AdbKeyManager(trust)
        val pubBytes1 = km1.getAdbPublicKeyBytes()
        val pubText1 = String(pubBytes1, 0, pubBytes1.size - 1, StandardCharsets.US_ASCII)
        assertTrue(pubText1.endsWith(" mirrordeck@androidtv"))
        val rawStruct = Base64.getDecoder().decode(pubText1.substringBefore(' '))
        assertEquals(524, rawStruct.size)
        val hdrWords = ByteBuffer.wrap(rawStruct, 0, 4).order(ByteOrder.LITTLE_ENDIAN).int
        assertEquals(64, hdrWords)

        val km2 = AdbKeyManager(trust)
        assertArrayEquals(pubBytes1, km2.getAdbPublicKeyBytes())

        val rawMsg = "mirrordeck-adb-auth-challenge".toByteArray(StandardCharsets.UTF_8)
        val token = java.security.MessageDigest.getInstance("SHA-1").digest(rawMsg)
        val sigBytes = km2.signAuthToken(token)
        assertEquals(256, sigBytes.size)
        val verifier = Signature.getInstance("SHA1withRSA").apply {
            initVerify(km2.getOrCreateRsaKeyPair().public)
            update(rawMsg)
        }
        assertTrue(verifier.verify(sigBytes))

        val cipher = javax.crypto.Cipher.getInstance("RSA/ECB/PKCS1Padding").apply {
            init(javax.crypto.Cipher.DECRYPT_MODE, km2.getOrCreateRsaKeyPair().public)
        }
        val digestInfo = cipher.doFinal(sigBytes)
        assertEquals(35, digestInfo.size)
        assertArrayEquals(token, digestInfo.copyOfRange(15, 35))
    }

    @Test
    fun `AdbSpake2 and AdbPairing complete mutual handshake and reject wrong PIN`(@TempDir dir: File) {
        assertTrue(AdbSpake2Math.B.isOnCurve())
        assertTrue(AdbSpake2Math.POINT_M.isOnCurve())
        assertTrue(AdbSpake2Math.POINT_N.isOnCurve())
        val checkIdentity = AdbSpake2Math.B.scalarMul(AdbSpake2Math.L).encode()
        assertArrayEquals(AdbSpake2Math.Point.IDENTITY.encode(), checkIdentity)

        val trust = TrustStore(dir, SoftwareAesGcmCipher())
        val km = AdbKeyManager(trust)
        val pubKey = km.getAdbPublicKeyBytes()

        val exportedSecret = ByteArray(64) { (0x40 + it).toByte() }

        fun runSimulatedPairing(clientPin: String, serverPin: String): AdbPairingResult {
            val clientToServer: BlockingQueue<ByteArray> = LinkedBlockingQueue()
            val serverToClient: BlockingQueue<ByteArray> = LinkedBlockingQueue()

            val serverThread = thread(start = true) {
                val combined = serverPin.toByteArray(StandardCharsets.UTF_8) + exportedSecret
                val serverSpake = AdbSpake2Session(AdbSpake2Session.Role.SERVER, combined)

                val cPacket = readFramed(clientToServer) ?: return@thread
                assertEquals(AdbPairing.TYPE_SPAKE2_MSG, cPacket.first)
                if (!serverSpake.processPeerMessage(cPacket.second)) return@thread

                serverToClient.offer(AdbPairing.encodePacket(AdbPairing.TYPE_SPAKE2_MSG, serverSpake.myMessage))

                val cPeerPacket = readFramed(clientToServer) ?: return@thread
                assertEquals(AdbPairing.TYPE_PEER_INFO, cPeerPacket.first)
                val decrypted = serverSpake.decrypt(cPeerPacket.second) ?: return@thread
                assertEquals(AdbPairing.PEER_INFO_SIZE, decrypted.size)

                val serverPeerInfo = ByteArray(AdbPairing.PEER_INFO_SIZE)
                val guid = "ADB-SERVER-TEST-GUID".toByteArray(StandardCharsets.UTF_8)
                serverPeerInfo[0] = 0
                System.arraycopy(guid, 0, serverPeerInfo, 1, guid.size)
                val enc = serverSpake.encrypt(serverPeerInfo) ?: return@thread
                serverToClient.offer(AdbPairing.encodePacket(AdbPairing.TYPE_PEER_INFO, enc))
            }

            val channel = object : AdbPairingChannel {
                private val rxBuf = ByteArrayOutputStream()
                private var rxOffset = 0

                override fun exportKeyingMaterial(label: String, length: Int): ByteArray =
                    exportedSecret.copyOf(length)

                override fun writeFully(data: ByteArray): Boolean {
                    clientToServer.offer(data)
                    return true
                }

                override fun readExact(length: Int): ByteArray? {
                    while (rxBuf.size() - rxOffset < length) {
                        val next = serverToClient.poll(3, java.util.concurrent.TimeUnit.SECONDS) ?: return null
                        rxBuf.write(next)
                    }
                    val all = rxBuf.toByteArray()
                    val slice = all.copyOfRange(rxOffset, rxOffset + length)
                    rxOffset += length
                    return slice
                }

                override fun close() {}
            }

            val res = AdbPairing.pairWithChannel(channel, clientPin, pubKey)
            serverThread.join(3000)
            return res
        }

        val ok = runSimulatedPairing("482910", "482910")
        val success = assertInstanceOf(AdbPairingResult.Success::class.java, ok)
        assertEquals("ADB-SERVER-TEST-GUID", success.peerGuidOrInfo)

        val bad = runSimulatedPairing("000000", "482910")
        assertInstanceOf(AdbPairingResult.Failed::class.java, bad)
    }

    @Test
    fun `AdbClient connects to mock TCP daemon runs shell battery sync and openStream`(@TempDir dir: File) {
        val trust = TrustStore(dir, SoftwareAesGcmCipher())
        val km = AdbKeyManager(trust)
        val server = ServerSocket(0, 1, InetAddress.getByName("127.0.0.1"))
        val pushedBytes = ByteArrayOutputStream()
        var pushedPath = ""

        val mockDaemon = thread(start = true) {
            server.use { srv ->
                val sock = srv.accept()
                sock.use { s ->
                    val inp = DataInputStream(s.getInputStream())
                    val out = s.getOutputStream()

                    val cnxn = AdbMessage.readFrom(inp)
                    assertEquals(AdbConstants.CMD_CNXN, cnxn.command)

                    val token = ByteArray(20) { 0x2A }
                    out.write(AdbMessage(AdbConstants.CMD_AUTH, AdbConstants.AUTH_TOKEN, 0, token).encode())
                    out.flush()

                    val sigMsg = AdbMessage.readFrom(inp)
                    assertEquals(AdbConstants.CMD_AUTH, sigMsg.command)
                    assertEquals(AdbConstants.AUTH_SIGNATURE, sigMsg.arg0)

                    val banner = "device::ro.product.model=Quest 3;ro.product.device=eureka;\u0000"
                        .toByteArray(StandardCharsets.UTF_8)
                    out.write(AdbMessage(AdbConstants.CMD_CNXN, AdbConstants.A_VERSION, 65536, banner).encode())
                    out.flush()

                    while (true) {
                        val open = runCatching { AdbMessage.readFrom(inp) }.getOrNull() ?: break
                        if (open.command != AdbConstants.CMD_OPEN) continue
                        val localId = open.arg0
                        val dest = String(open.payload, StandardCharsets.UTF_8).trimEnd('\u0000')
                        val remoteId = localId + 100
                        out.write(AdbMessage(AdbConstants.CMD_OKAY, remoteId, localId).encode())
                        out.flush()

                        when {
                            dest == "shell:getprop ro.product.model" -> {
                                out.write(AdbMessage(AdbConstants.CMD_WRTE, remoteId, localId, "Quest 3\n".toByteArray()).encode())
                                out.flush()
                                AdbMessage.readFrom(inp) // drain OKAY
                                out.write(AdbMessage(AdbConstants.CMD_CLSE, remoteId, localId).encode())
                                out.flush()
                            }
                            dest == "shell:dumpsys battery" -> {
                                val bat = "Current Battery Service state:\n  level: 84\n  scale: 100\n"
                                out.write(AdbMessage(AdbConstants.CMD_WRTE, remoteId, localId, bat.toByteArray()).encode())
                                out.flush()
                                AdbMessage.readFrom(inp)
                                out.write(AdbMessage(AdbConstants.CMD_CLSE, remoteId, localId).encode())
                                out.flush()
                            }
                            dest == "sync:" -> {
                                val syncStreamBuf = ByteArrayOutputStream()
                                var done = false
                                while (!done) {
                                    val pkt = AdbMessage.readFrom(inp)
                                    if (pkt.command == AdbConstants.CMD_WRTE) {
                                        syncStreamBuf.write(pkt.payload)
                                        out.write(AdbMessage(AdbConstants.CMD_OKAY, remoteId, localId).encode())
                                        out.flush()
                                        val bytes = syncStreamBuf.toByteArray()
                                        if (String(bytes, StandardCharsets.US_ASCII).contains("DONE")) {
                                            done = true
                                        }
                                    }
                                }
                                val raw = syncStreamBuf.toByteArray()
                                val sendLen = ByteBuffer.wrap(raw, 4, 4).order(ByteOrder.LITTLE_ENDIAN).int
                                pushedPath = String(raw, 8, sendLen, StandardCharsets.UTF_8).substringBefore(',')
                                val dataHdr = 8 + sendLen
                                val chunkLen = ByteBuffer.wrap(raw, dataHdr + 4, 4).order(ByteOrder.LITTLE_ENDIAN).int
                                pushedBytes.write(raw, dataHdr + 8, chunkLen)

                                val okayResp = ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN)
                                    .put("OKAY".toByteArray(StandardCharsets.US_ASCII))
                                    .putInt(0)
                                    .array()
                                out.write(AdbMessage(AdbConstants.CMD_WRTE, remoteId, localId, okayResp).encode())
                                out.flush()
                                AdbMessage.readFrom(inp) // OKAY
                                out.write(AdbMessage(AdbConstants.CMD_CLSE, remoteId, localId).encode())
                                out.flush()
                            }
                            dest.startsWith("localabstract:scrcpy_") -> {
                                out.write(AdbMessage(AdbConstants.CMD_WRTE, remoteId, localId, byteArrayOf(0x00)).encode())
                                out.flush()
                                AdbMessage.readFrom(inp)
                                out.write(AdbMessage(AdbConstants.CMD_CLSE, remoteId, localId).encode())
                                out.flush()
                            }
                        }
                    }
                }
            }
        }

        TcpAdbTransport("127.0.0.1", server.localPort).use { transport ->
            AdbClient(transport, km).use { client ->
                val info = client.connect()
                assertEquals("Quest 3", info.model)
                assertEquals("Quest 3", client.getDeviceModel())
                assertEquals(84, client.getBatteryLevel())

                val filePayload = "hello-android-tv".toByteArray(StandardCharsets.UTF_8)
                val destPath = client.pushToDownloads("bad:name?.txt", ByteArrayInputStream(filePayload))
                assertEquals("/sdcard/Download/bad_name_.txt", destPath)
                assertEquals("/sdcard/Download/bad_name_.txt", pushedPath)
                assertArrayEquals(filePayload, pushedBytes.toByteArray())

                client.openStream("localabstract:scrcpy_12345678").use { stream ->
                    assertEquals(0, stream.inputStream().read())
                }
            }
        }
        mockDaemon.join(3000)
    }

    @Test
    fun `Android extras history autoReconnect and sanitization helpers behave reliably`(@TempDir dir: File) {
        assertEquals("/sdcard/Download/test_app_1.0_.apk", AndroidFileTransfer.remoteDownloadPath("../test:app?1.0*.apk"))
        assertEquals("'it'\\''s ok'", AndroidClipboardHelper.buildSingleQuotedShellArg("it's ok"))
        assertEquals("192.168.1.45" to 37219, AdbPairing.parseMdnsPairingEndpoint("studio-a1b2 _adb-tls-pairing._tcp 192.168.1.45:37219", "studio-a1b2"))

        val history = AndroidSessionHistory(dir)
        repeat(55) { idx -> history.add("android", "Phone $idx") }
        val entries = history.read()
        assertEquals(50, entries.size)
        assertEquals("Phone 54", entries.first().deviceName)

        val tracker = AutoReconnectTracker()
        val dev = AndroidTargetCandidate("adb-phone-1", "192.168.1.20:5555", "Pixel")
        assertEquals(listOf(dev), tracker.selectCandidates(listOf(dev), setOf("adb-phone-1"), emptySet(), emptySet()))
        assertTrue(tracker.selectCandidates(listOf(dev), setOf("adb-phone-1"), emptySet(), emptySet()).isEmpty())
        assertTrue(tracker.selectCandidates(emptyList(), setOf("adb-phone-1"), emptySet(), emptySet()).isEmpty())
        assertEquals(listOf(dev), tracker.selectCandidates(listOf(dev), setOf("adb-phone-1"), emptySet(), emptySet()))
    }

    private fun readFramed(queue: BlockingQueue<ByteArray>): Pair<Byte, ByteArray>? {
        val stream = ByteArrayOutputStream()
        while (stream.size() < 6) {
            val chunk = queue.poll(3, java.util.concurrent.TimeUnit.SECONDS) ?: return null
            stream.write(chunk)
        }
        val all = stream.toByteArray()
        val hdr = ByteBuffer.wrap(all, 0, 6).order(ByteOrder.BIG_ENDIAN)
        hdr.get() // version
        val type = hdr.get()
        val len = hdr.int
        while (stream.size() < 6 + len) {
            val chunk = queue.poll(3, java.util.concurrent.TimeUnit.SECONDS) ?: return null
            stream.write(chunk)
        }
        return type to stream.toByteArray().copyOfRange(6, 6 + len)
    }
}
