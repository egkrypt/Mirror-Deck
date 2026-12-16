package com.krypttechnologies.mirrordeck.tv.adb

import java.io.BufferedInputStream
import java.io.Closeable
import java.io.DataInputStream
import java.io.EOFException
import java.io.InputStream
import java.io.OutputStream
import java.net.InetSocketAddress
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket

object AdbConstants {
    const val CMD_SYNC = 0x434E5953 // "SYNC"
    const val CMD_CNXN = 0x4E584E43 // "CNXN"
    const val CMD_OPEN = 0x4E45504F // "OPEN"
    const val CMD_OKAY = 0x59414B4F // "OKAY"
    const val CMD_CLSE = 0x45534C43 // "CLSE"
    const val CMD_WRTE = 0x45545257 // "WRTE"
    const val CMD_AUTH = 0x48545541 // "AUTH"
    const val CMD_STLS = 0x534C5453 // "STLS"

    const val AUTH_TOKEN = 1
    const val AUTH_SIGNATURE = 2
    const val AUTH_RSAPUBLICKEY = 3

    const val A_VERSION = 0x01000001
    const val STLS_VERSION = 0x01000000
    const val MAX_PAYLOAD = 256 * 1024
    const val HEADER_BYTES = 24

    fun computeChecksum(payload: ByteArray): Int {
        var sum = 0L
        for (b in payload) {
            sum += (b.toInt() and 0xFF)
        }
        return (sum and 0xFFFFFFFFL).toInt()
    }
}

data class AdbMessage(
    val command: Int,
    val arg0: Int,
    val arg1: Int,
    val payload: ByteArray = EMPTY_BYTES
) {
    fun encode(): ByteArray {
        require(payload.size <= AdbConstants.MAX_PAYLOAD) {
            "ADB payload size ${payload.size} exceeds max ${AdbConstants.MAX_PAYLOAD}"
        }
        val buf = ByteBuffer.allocate(AdbConstants.HEADER_BYTES + payload.size)
            .order(ByteOrder.LITTLE_ENDIAN)
        buf.putInt(command)
        buf.putInt(arg0)
        buf.putInt(arg1)
        buf.putInt(payload.size)
        buf.putInt(AdbConstants.computeChecksum(payload))
        buf.putInt(command xor -1)
        if (payload.isNotEmpty()) {
            buf.put(payload)
        }
        return buf.array()
    }

    override fun equals(other: Any?): Boolean {
        if (this === other) return true
        if (other !is AdbMessage) return false
        return command == other.command && arg0 == other.arg0 && arg1 == other.arg1 &&
            payload.contentEquals(other.payload)
    }

    override fun hashCode(): Int {
        var result = command
        result = 31 * result + arg0
        result = 31 * result + arg1
        result = 31 * result + payload.contentHashCode()
        return result
    }

    companion object {
        val EMPTY_BYTES = ByteArray(0)

        fun textPayload(text: String, nullTerminated: Boolean = true): ByteArray {
            val raw = text.toByteArray(StandardCharsets.UTF_8)
            return if (!nullTerminated) raw else ByteArray(raw.size + 1).also {
                System.arraycopy(raw, 0, it, 0, raw.size)
            }
        }

        fun readFrom(input: InputStream, validateChecksum: Boolean = true): AdbMessage {
            val dis = input as? DataInputStream ?: DataInputStream(input)
            val headerBytes = ByteArray(AdbConstants.HEADER_BYTES)
            dis.readFully(headerBytes)
            val hdr = ByteBuffer.wrap(headerBytes).order(ByteOrder.LITTLE_ENDIAN)
            val cmd = hdr.int
            val arg0 = hdr.int
            val arg1 = hdr.int
            val dataLen = hdr.int
            val checksum = hdr.int
            val magic = hdr.int
            if (magic != (cmd xor -1)) {
                throw IllegalStateException("Invalid ADB magic header: cmd=0x${cmd.toString(16)} magic=0x${magic.toString(16)}")
            }
            if (dataLen < 0 || dataLen > AdbConstants.MAX_PAYLOAD) {
                throw IllegalStateException("Invalid ADB payload length: $dataLen")
            }
            val payload = if (dataLen > 0) {
                ByteArray(dataLen).also { dis.readFully(it) }
            } else {
                EMPTY_BYTES
            }
            if (validateChecksum && dataLen > 0) {
                val actual = AdbConstants.computeChecksum(payload)
                if (actual != checksum) {
                    throw IllegalStateException("ADB payload checksum mismatch")
                }
            }
            return AdbMessage(cmd, arg0, arg1, payload)
        }
    }
}

interface AdbTransport : Closeable {
    val transportLabel: String
    val supportsTlsUpgrade: Boolean get() = false
    fun readMessage(): AdbMessage
    fun writeMessage(message: AdbMessage)
    fun upgradeToTls(sslContext: SSLContext) {
        throw UnsupportedOperationException("TLS upgrade not supported by $transportLabel")
    }
}

class TcpAdbTransport(
    private val host: String,
    private val port: Int,
    connectTimeoutMs: Int = 8_000,
    readTimeoutMs: Int = 15_000
) : AdbTransport {
    private val rawSocket = Socket()
    private var activeSocket: Socket = rawSocket
    private var input: DataInputStream
    private var output: OutputStream
    private val writeGate = Any()
    private val readGate = Any()

    init {
        rawSocket.tcpNoDelay = true
        rawSocket.connect(InetSocketAddress(host, port), connectTimeoutMs)
        rawSocket.soTimeout = readTimeoutMs
        input = DataInputStream(BufferedInputStream(rawSocket.getInputStream()))
        output = rawSocket.getOutputStream()
    }

    override val transportLabel: String = "wifi"
    override val supportsTlsUpgrade: Boolean = true

    override fun readMessage(): AdbMessage = synchronized(readGate) {
        try {
            AdbMessage.readFrom(input)
        } catch (e: EOFException) {
            throw e
        }
    }

    override fun writeMessage(message: AdbMessage) = synchronized(writeGate) {
        output.write(message.encode())
        output.flush()
    }

    override fun upgradeToTls(sslContext: SSLContext) {
        synchronized(readGate) {
            synchronized(writeGate) {
                val sslSocket = sslContext.socketFactory.createSocket(
                    rawSocket,
                    host,
                    port,
                    true
                ) as SSLSocket
                sslSocket.useClientMode = true
                sslSocket.enabledProtocols = arrayOf("TLSv1.3")
                sslSocket.startHandshake()
                activeSocket = sslSocket
                input = DataInputStream(BufferedInputStream(sslSocket.inputStream))
                output = sslSocket.outputStream
            }
        }
    }

    override fun close() {
        runCatching { activeSocket.close() }
        if (activeSocket !== rawSocket) {
            runCatching { rawSocket.close() }
        }
    }
}
