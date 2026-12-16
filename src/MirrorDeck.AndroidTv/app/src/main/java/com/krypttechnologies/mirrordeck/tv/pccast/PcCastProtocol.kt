package com.krypttechnologies.mirrordeck.tv.pccast

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.io.DataInputStream
import java.io.IOException
import java.io.InputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

object PcCastProtocol {
    val MAGIC: ByteArray = "MDECK1".toByteArray(Charsets.US_ASCII)

    const val TYPE_H264: Int = 1
    const val TYPE_HEVC: Int = 2
    const val TYPE_PCM16_48K: Int = 3
    const val TYPE_AAC: Int = 4
    const val TYPE_META: Int = 5
    const val TYPE_PING: Int = 6

    const val FLAG_CONFIG: Int = 0x01
    const val FLAG_KEY_FRAME: Int = 0x02

    private const val MAX_PAYLOAD_BYTES = 4 * 1024 * 1024
    private val JSON = Json { ignoreUnknownKeys = true }

    @Serializable
    data class AuthHandshake(
        val pin: String = "",
        val deviceId: String = "",
        val deviceName: String = "PC"
    )

    data class MediaFrame(
        val type: Int,
        val flags: Int,
        val ptsUs: Long,
        val payload: ByteArray
    ) {
        val isConfig: Boolean get() = (flags and FLAG_CONFIG) != 0
        val isKeyFrame: Boolean get() = (flags and FLAG_KEY_FRAME) != 0

        override fun equals(other: Any?): Boolean {
            if (this === other) return true
            if (other !is MediaFrame) return false
            return type == other.type && flags == other.flags && ptsUs == other.ptsUs &&
                payload.contentEquals(other.payload)
        }

        override fun hashCode(): Int {
            var res = type
            res = 31 * res + flags
            res = 31 * res + ptsUs.hashCode()
            res = 31 * res + payload.contentHashCode()
            return res
        }
    }

    fun encodeFrame(type: Int, flags: Int, ptsUs: Long, payload: ByteArray): ByteArray {
        require(payload.size <= MAX_PAYLOAD_BYTES) { "Frame too large: ${payload.size}" }
        return ByteBuffer.allocate(14 + payload.size).order(ByteOrder.BIG_ENDIAN).apply {
            put(type.toByte())
            put(flags.toByte())
            putLong(ptsUs)
            putInt(payload.size)
            put(payload)
        }.array()
    }

    fun decodeFrame(bytes: ByteArray): MediaFrame {
        if (bytes.size < 14) throw IOException("Truncated MDECK1 frame header (${bytes.size} bytes)")
        val bb = ByteBuffer.wrap(bytes).order(ByteOrder.BIG_ENDIAN)
        val type = bb.get().toInt() and 0xFF
        val flags = bb.get().toInt() and 0xFF
        val ptsUs = bb.long
        val len = bb.int
        if (len < 0 || len > MAX_PAYLOAD_BYTES || 14 + len != bytes.size) {
            throw IOException("Invalid MDECK1 frame length: $len (total ${bytes.size})")
        }
        val payload = ByteArray(len)
        bb.get(payload)
        return MediaFrame(type, flags, ptsUs, payload)
    }

    fun readStreamFrame(input: InputStream): MediaFrame {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        val hdr = ByteArray(14)
        dis.readFully(hdr)
        val bb = ByteBuffer.wrap(hdr).order(ByteOrder.BIG_ENDIAN)
        val type = bb.get().toInt() and 0xFF
        val flags = bb.get().toInt() and 0xFF
        val ptsUs = bb.long
        val len = bb.int
        if (len < 0 || len > MAX_PAYLOAD_BYTES) {
            throw IOException("Invalid MDECK1 stream frame length: $len")
        }
        val payload = ByteArray(len).also { dis.readFully(it) }
        return MediaFrame(type, flags, ptsUs, payload)
    }

    fun encodeMetaPayload(width: Int, height: Int): ByteArray =
        ByteBuffer.allocate(8).order(ByteOrder.BIG_ENDIAN).putInt(width).putInt(height).array()

    fun decodeMetaPayload(payload: ByteArray): Pair<Int, Int>? {
        if (payload.size < 8) return null
        val bb = ByteBuffer.wrap(payload).order(ByteOrder.BIG_ENDIAN)
        return bb.int to bb.int
    }

    fun parseAuthJson(raw: String): AuthHandshake? =
        runCatching { JSON.decodeFromString(AuthHandshake.serializer(), raw) }.getOrNull()
}

class PinAttemptLimiter(
    private val maxFailures: Int = 5,
    private val baseLockoutMs: Long = 60_000L,
    private val maxLockoutMs: Long = 300_000L
) {
    private val gate = Any()
    private val stateByClient = HashMap<String, ClientState>()

    private data class ClientState(
        var failures: Int = 0,
        var lockedUntilMs: Long = 0L,
        var lockouts: Int = 0
    )

    fun checkLockedSeconds(clientKey: String, nowMs: Long = System.currentTimeMillis()): Long = synchronized(gate) {
        val st = stateByClient[clientKey] ?: return 0L
        val rem = st.lockedUntilMs - nowMs
        if (rem <= 0L) 0L else ((rem + 999L) / 1000L)
    }

    fun recordAttempt(clientKey: String, matched: Boolean, nowMs: Long = System.currentTimeMillis()): Long = synchronized(gate) {
        if (matched) {
            stateByClient.remove(clientKey)
            return 0L
        }
        val st = stateByClient.getOrPut(clientKey) { ClientState() }
        if (st.lockedUntilMs > nowMs) {
            return ((st.lockedUntilMs - nowMs + 999L) / 1000L)
        }
        st.failures++
        if (st.failures >= maxFailures) {
            st.failures = 0
            val backoff = minOf(maxLockoutMs, baseLockoutMs shl st.lockouts.coerceAtMost(4))
            st.lockouts++
            st.lockedUntilMs = nowMs + backoff
            return (backoff + 999L) / 1000L
        }
        return 0L
    }
}
