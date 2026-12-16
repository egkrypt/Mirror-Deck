package com.krypttechnologies.mirrordeck.tv.adb

import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.core.QrCodeGenerator
import com.krypttechnologies.mirrordeck.tv.network.NetworkClassifier
import java.io.Closeable
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.security.SecureRandom

data class PairingQrSession(
    val serviceName: String,
    val password: String,
    val payload: String,
    val qrMatrix: QrCodeGenerator.QrMatrix
)

interface AdbPairingChannel : Closeable {
    fun exportKeyingMaterial(label: String, length: Int): ByteArray?
    fun writeFully(data: ByteArray): Boolean
    fun readExact(length: Int): ByteArray?
}

class NativeOpenSslPairingChannel(
    private val handle: Long
) : AdbPairingChannel {
    override fun exportKeyingMaterial(label: String, length: Int): ByteArray? =
        NativeBridge.tlsExportKeyingMaterial(handle, label, length)

    override fun writeFully(data: ByteArray): Boolean =
        NativeBridge.tlsWrite(handle, data, 0, data.size) == data.size

    override fun readExact(length: Int): ByteArray? =
        NativeBridge.tlsReadExact(handle, length)

    override fun close() {
        NativeBridge.tlsClose(handle)
    }

    companion object {
        fun connect(host: String, port: Int, certPem: String, keyPem: String, timeoutMs: Int = 10_000): NativeOpenSslPairingChannel? {
            val h = NativeBridge.tlsClientConnect(host, port, certPem, keyPem, timeoutMs)
            return if (h != 0L) NativeOpenSslPairingChannel(h) else null
        }
    }
}

sealed class AdbPairingResult {
    data class Success(val peerGuidOrInfo: String) : AdbPairingResult()
    data class Failed(val reason: String) : AdbPairingResult()
}

object AdbPairing {
    private const val PASSWORD_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"
    private const val EXPORTED_KEY_LABEL = "adb-label"
    private const val EXPORTED_KEY_SIZE = 64
    private const val HEADER_VERSION: Byte = 1
    private const val HEADER_SIZE = 6
    const val TYPE_SPAKE2_MSG: Byte = 0
    const val TYPE_PEER_INFO: Byte = 1
    const val PEER_INFO_SIZE = 8192
    private const val PEER_TYPE_ADB_RSA_PUB_KEY: Byte = 0

    private val random = SecureRandom()

    fun generateQrSession(): PairingQrSession {
        val idBytes = ByteArray(4).also { random.nextBytes(it) }
        val serviceName = "studio-" + idBytes.joinToString("") { "%02x".format(it) }

        val pwBytes = ByteArray(12).also { random.nextBytes(it) }
        val password = buildString(12) {
            for (b in pwBytes) {
                append(PASSWORD_ALPHABET[(b.toInt() and 0xFF) % PASSWORD_ALPHABET.length])
            }
        }
        val payload = buildQrPayload(serviceName, password)
        val matrix = QrCodeGenerator.encode(payload)
        return PairingQrSession(serviceName, password, payload, matrix)
    }

    fun buildQrPayload(serviceName: String, password: String): String {
        require(serviceName.isNotBlank() && ';' !in serviceName && serviceName.none { Character.isISOControl(it) }) {
            "Invalid pairing service name"
        }
        require(password.isNotBlank() && ';' !in password && password.none { Character.isISOControl(it) }) {
            "Invalid pairing password"
        }
        return "WIFI:T:ADB;S:$serviceName;P:$password;;"
    }

    fun parseMdnsPairingEndpoint(mdnsOutput: String?, serviceName: String): Pair<String, Int>? {
        if (mdnsOutput.isNullOrBlank() || serviceName.isBlank()) return null
        val ipPortRegex = Regex("""\b(\d{1,3}(?:\.\d{1,3}){3}):(\d{1,5})\b""")
        for (line in mdnsOutput.lineSequence()) {
            if (!line.contains("_adb-tls-pairing._tcp", ignoreCase = true)) continue
            if (!line.contains(serviceName, ignoreCase = false)) continue
            val m = ipPortRegex.find(line) ?: continue
            val ip = m.groupValues[1]
            val port = m.groupValues[2].toIntOrNull() ?: continue
            if (port !in 1..65535 || !NetworkClassifier.isPrivateRfc1918Ipv4(ip)) continue
            return ip to port
        }
        return null
    }

    fun encodePacket(type: Byte, payload: ByteArray): ByteArray {
        val buf = ByteBuffer.allocate(HEADER_SIZE + payload.size).order(ByteOrder.BIG_ENDIAN)
        buf.put(HEADER_VERSION)
        buf.put(type)
        buf.putInt(payload.size)
        buf.put(payload)
        return buf.array()
    }

    fun readPacket(channel: AdbPairingChannel, expectedType: Byte): ByteArray? {
        val hdrBytes = channel.readExact(HEADER_SIZE) ?: return null
        val hdr = ByteBuffer.wrap(hdrBytes).order(ByteOrder.BIG_ENDIAN)
        val version = hdr.get()
        val type = hdr.get()
        val payloadLen = hdr.int
        if (version != HEADER_VERSION || type != expectedType) return null
        if (payloadLen <= 0 || payloadLen > PEER_INFO_SIZE * 2) return null
        return channel.readExact(payloadLen)
    }

    fun encodePeerInfoRsaKey(adbPublicKey: ByteArray): ByteArray {
        require(adbPublicKey.size < PEER_INFO_SIZE) { "ADB public key too large for PeerInfo" }
        val out = ByteArray(PEER_INFO_SIZE)
        out[0] = PEER_TYPE_ADB_RSA_PUB_KEY
        System.arraycopy(adbPublicKey, 0, out, 1, adbPublicKey.size)
        return out
    }

    fun pairWithChannel(
        channel: AdbPairingChannel,
        pairingPassword: String,
        adbPublicKeyBytes: ByteArray
    ): AdbPairingResult {
        return try {
            if (pairingPassword.isBlank()) return AdbPairingResult.Failed("Pairing code cannot be empty.")
            val exportedKey = channel.exportKeyingMaterial(EXPORTED_KEY_LABEL, EXPORTED_KEY_SIZE)
                ?: return AdbPairingResult.Failed("TLS keying material export failed.")

            val pwBytes = pairingPassword.toByteArray(StandardCharsets.UTF_8)
            val combinedPassword = ByteArray(pwBytes.size + exportedKey.size).apply {
                System.arraycopy(pwBytes, 0, this, 0, pwBytes.size)
                System.arraycopy(exportedKey, 0, this, pwBytes.size, exportedKey.size)
            }

            val spake = AdbSpake2Session(AdbSpake2Session.Role.CLIENT, combinedPassword)
            if (!channel.writeFully(encodePacket(TYPE_SPAKE2_MSG, spake.myMessage))) {
                return AdbPairingResult.Failed("Failed to send SPAKE2 challenge.")
            }

            val peerSpake = readPacket(channel, TYPE_SPAKE2_MSG)
                ?: return AdbPairingResult.Failed("Failed to read peer SPAKE2 message.")
            if (!spake.processPeerMessage(peerSpake)) {
                return AdbPairingResult.Failed("Invalid peer SPAKE2 curve point.")
            }

            val ourPeerInfo = encodePeerInfoRsaKey(adbPublicKeyBytes)
            val encryptedPeerInfo = spake.encrypt(ourPeerInfo)
                ?: return AdbPairingResult.Failed("Failed to encrypt ADB PeerInfo.")
            if (!channel.writeFully(encodePacket(TYPE_PEER_INFO, encryptedPeerInfo))) {
                return AdbPairingResult.Failed("Failed to send encrypted PeerInfo.")
            }

            val encryptedTheirInfo = readPacket(channel, TYPE_PEER_INFO)
                ?: return AdbPairingResult.Failed("Pairing rejected by device (wrong PIN or cancelled).")
            val decryptedTheirInfo = spake.decrypt(encryptedTheirInfo)
                ?: return AdbPairingResult.Failed("Wrong pairing code or tampered pairing session.")
            if (decryptedTheirInfo.size != PEER_INFO_SIZE) {
                return AdbPairingResult.Failed("Unexpected PeerInfo size (${decryptedTheirInfo.size}).")
            }

            val infoStr = String(decryptedTheirInfo, 1, 256.coerceAtMost(decryptedTheirInfo.size - 1), StandardCharsets.UTF_8)
                .substringBefore('\u0000')
                .trim()
            AdbPairingResult.Success(infoStr)
        } finally {
            runCatching { channel.close() }
        }
    }

    fun pairOverNetwork(
        host: String,
        port: Int,
        pairingPassword: String,
        keyManager: AdbKeyManager
    ): AdbPairingResult {
        if (!NetworkClassifier.isPrivateRfc1918Ipv4(host) && host != "127.0.0.1") {
            return AdbPairingResult.Failed("Refusing ADB pairing to non-LAN host.")
        }
        val tlsIdentity = keyManager.getOrCreateTlsIdentity()
            ?: return AdbPairingResult.Failed("Native OpenSSL TLS identity unavailable.")
        val channel = NativeOpenSslPairingChannel.connect(host, port, tlsIdentity.certPem, tlsIdentity.keyPem)
            ?: return AdbPairingResult.Failed("Could not connect over TLSv1.3 to pairing port.")
        return pairWithChannel(channel, pairingPassword, keyManager.getAdbPublicKeyBytes())
    }
}
