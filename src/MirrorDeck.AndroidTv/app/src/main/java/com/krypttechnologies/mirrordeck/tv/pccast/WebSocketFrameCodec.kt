package com.krypttechnologies.mirrordeck.tv.pccast

import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.util.Base64

data class WebSocketFrame(
    val opcode: Int,
    val payload: ByteArray,
    val fin: Boolean = true
) {
    fun text(): String = String(payload, StandardCharsets.UTF_8)

    override fun equals(other: Any?): Boolean {
        if (this === other) return true
        if (other !is WebSocketFrame) return false
        return opcode == other.opcode && fin == other.fin && payload.contentEquals(other.payload)
    }

    override fun hashCode(): Int = (opcode * 31 + fin.hashCode()) * 31 + payload.contentHashCode()
}

object WebSocketFrameCodec {
    const val OPCODE_CONT = 0x0
    const val OPCODE_TEXT = 0x1
    const val OPCODE_BINARY = 0x2
    const val OPCODE_CLOSE = 0x8
    const val OPCODE_PING = 0x9
    const val OPCODE_PONG = 0xA

    private const val WS_MAGIC_GUID = "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"
    private const val MAX_FRAME_BYTES = 8 * 1024 * 1024

    fun computeAcceptKey(secWebSocketKey: String): String {
        val digest = MessageDigest.getInstance("SHA-1")
            .digest((secWebSocketKey.trim() + WS_MAGIC_GUID).toByteArray(StandardCharsets.US_ASCII))
        return Base64.getEncoder().encodeToString(digest)
    }

    fun readFrame(input: InputStream): WebSocketFrame {
        val dis = input as? DataInputStream ?: DataInputStream(input)
        val b0 = dis.read()
        if (b0 < 0) throw EOFException("WebSocket stream closed")
        val b1 = dis.read()
        if (b1 < 0) throw EOFException("WebSocket truncated header")

        val fin = (b0 and 0x80) != 0
        val opcode = b0 and 0x0F
        val masked = (b1 and 0x80) != 0
        var len = (b1 and 0x7F).toLong()

        if (len == 126L) {
            len = dis.readUnsignedShort().toLong()
        } else if (len == 127L) {
            len = dis.readLong()
        }

        if (len < 0 || len > MAX_FRAME_BYTES) {
            throw IOException("WebSocket frame length out of bounds: $len")
        }

        val maskKey = if (masked) ByteArray(4).also { dis.readFully(it) } else null
        val payload = ByteArray(len.toInt())
        if (payload.isNotEmpty()) {
            dis.readFully(payload)
            if (maskKey != null) {
                for (i in payload.indices) {
                    payload[i] = (payload[i].toInt() xor maskKey[i and 3].toInt()).toByte()
                }
            }
        }
        return WebSocketFrame(opcode = opcode, payload = payload, fin = fin)
    }

    fun writeFrame(
        output: OutputStream,
        opcode: Int,
        payload: ByteArray,
        mask: Boolean = false
    ) {
        val len = payload.size
        output.write(0x80 or (opcode and 0x0F))
        val maskBit = if (mask) 0x80 else 0
        when {
            len <= 125 -> output.write(maskBit or len)
            len <= 65535 -> {
                output.write(maskBit or 126)
                output.write((len ushr 8) and 0xFF)
                output.write(len and 0xFF)
            }
            else -> {
                output.write(maskBit or 127)
                output.write(ByteBuffer.allocate(8).putLong(len.toLong()).array())
            }
        }
        if (mask) {
            val maskKey = byteArrayOf(0x37, 0xFA.toByte(), 0x21, 0x3D)
            output.write(maskKey)
            val masked = payload.copyOf()
            for (i in masked.indices) {
                masked[i] = (masked[i].toInt() xor maskKey[i and 3].toInt()).toByte()
            }
            output.write(masked)
        } else {
            output.write(payload)
        }
        output.flush()
    }
}
