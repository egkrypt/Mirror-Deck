package com.krypttechnologies.mirrordeck.tv.adb

import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.io.OutputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.util.concurrent.BlockingQueue
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.CountDownLatch
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

data class AdbPeerInfo(
    val model: String,
    val banner: String,
    val maxPayload: Int,
    val usedTls: Boolean
)

object AndroidFileTransfer {
    const val REMOTE_DOWNLOADS_DIR = "/sdcard/Download/"
    private const val INVALID_CONTROL_SET = "/\\:*?\"<>|;$`"

    fun sanitizeRemoteFileName(fileName: String?): String {
        if (fileName.isNullOrBlank()) return "file"
        val cleaned = StringBuilder(fileName.length)
        for (c in fileName.trim()) {
            if (Character.isISOControl(c) || c in INVALID_CONTROL_SET) {
                cleaned.append('_')
            } else {
                cleaned.append(c)
            }
        }
        val result = cleaned.toString().trim('.', ' ').trimStart('_')
        return result.ifBlank { "file" }
    }

    fun remoteDownloadPath(fileName: String?): String =
        REMOTE_DOWNLOADS_DIR + sanitizeRemoteFileName(fileName)
}

object AndroidClipboardHelper {
    const val MAX_PUSH_LENGTH = 4096

    fun buildSingleQuotedShellArg(text: String?): String? {
        if (text.isNullOrEmpty()) return null
        val sb = StringBuilder(minOf(text.length, MAX_PUSH_LENGTH) + 4)
        sb.append('\'')
        var count = 0
        for (c in text) {
            if (count >= MAX_PUSH_LENGTH) break
            if (c == '\r' || (Character.isISOControl(c) && c != '\n' && c != '\t')) continue
            if (c == '\'') sb.append("'\\''") else sb.append(c)
            count++
        }
        sb.append('\'')
        return if (count == 0) null else sb.toString()
    }
}

class AdbStream internal constructor(
    val localId: Int,
    private val maxPayload: Int,
    private val sendMessage: (AdbMessage) -> Unit,
    private val onUnregister: (Int) -> Unit
) : Closeable {
    private val openLatch = CountDownLatch(1)
    private val writeReadyLatch = ArrayBlockingQueueLock()
    private val readChunks: BlockingQueue<ByteArray> = LinkedBlockingQueue()
    private var currentChunk: ByteArray = ByteArray(0)
    private var currentPos: Int = 0
    private val closed = AtomicBoolean(false)
    @Volatile
    var remoteId: Int = 0
        private set
    @Volatile
    private var openRejected = false

    internal fun awaitOpen(timeoutMs: Long): Boolean {
        val ok = openLatch.await(timeoutMs, TimeUnit.MILLISECONDS)
        return ok && !openRejected && remoteId != 0
    }

    internal fun onOkay(peerRemoteId: Int) {
        if (remoteId == 0) {
            remoteId = peerRemoteId
            openRejected = false
            openLatch.countDown()
        }
        writeReadyLatch.signalOkay()
    }

    internal fun onWrite(data: ByteArray) {
        if (closed.get()) return
        if (data.isNotEmpty()) {
            readChunks.offer(data)
        }
        sendMessage(AdbMessage(AdbConstants.CMD_OKAY, localId, remoteId))
    }

    internal fun onClose() {
        val wasFirst = !closed.getAndSet(true)
        if (remoteId == 0) {
            openRejected = true
            openLatch.countDown()
        }
        writeReadyLatch.signalClosed()
        readChunks.offer(EOF_SENTINEL)
        if (wasFirst) {
            onUnregister(localId)
        }
    }

    fun inputStream(): InputStream = object : InputStream() {
        override fun read(): Int {
            val b = ByteArray(1)
            val n = read(b, 0, 1)
            return if (n < 0) -1 else b[0].toInt() and 0xFF
        }

        override fun read(b: ByteArray, off: Int, len: Int): Int {
            if (len == 0) return 0
            while (currentPos >= currentChunk.size) {
                val next = readChunks.take()
                if (next === EOF_SENTINEL) {
                    readChunks.offer(EOF_SENTINEL)
                    return -1
                }
                currentChunk = next
                currentPos = 0
            }
            val copy = minOf(len, currentChunk.size - currentPos)
            System.arraycopy(currentChunk, currentPos, b, off, copy)
            currentPos += copy
            return copy
        }

        override fun close() = this@AdbStream.close()
    }

    fun outputStream(): OutputStream = object : OutputStream() {
        override fun write(b: Int) {
            write(byteArrayOf(b.toByte()), 0, 1)
        }

        override fun write(b: ByteArray, off: Int, len: Int) {
            if (closed.get()) throw IOException("ADB stream closed")
            var cursor = off
            var remaining = len
            while (remaining > 0) {
                val chunkSize = minOf(maxPayload, remaining)
                val slice = b.copyOfRange(cursor, cursor + chunkSize)
                if (!writeReadyLatch.awaitReady(15_000L)) {
                    throw IOException("ADB stream closed or write ACK timed out")
                }
                sendMessage(AdbMessage(AdbConstants.CMD_WRTE, localId, remoteId, slice))
                cursor += chunkSize
                remaining -= chunkSize
            }
        }

        override fun close() = this@AdbStream.close()
    }

    fun writeBytes(data: ByteArray) {
        val os = outputStream()
        os.write(data)
    }

    override fun close() {
        if (!closed.getAndSet(true)) {
            if (remoteId != 0) {
                runCatching { sendMessage(AdbMessage(AdbConstants.CMD_CLSE, localId, remoteId)) }
            }
            writeReadyLatch.signalClosed()
            readChunks.offer(EOF_SENTINEL)
            onUnregister(localId)
        }
    }

    private class ArrayBlockingQueueLock {
        private val lock = Object()
        private var ready = true
        private var closed = false

        fun awaitReady(timeoutMs: Long): Boolean {
            synchronized(lock) {
                val deadline = System.currentTimeMillis() + timeoutMs
                while (!ready && !closed) {
                    val wait = deadline - System.currentTimeMillis()
                    if (wait <= 0L) return false
                    lock.wait(wait)
                }
                if (closed) return false
                ready = false
                return true
            }
        }

        fun signalOkay() {
            synchronized(lock) {
                ready = true
                lock.notifyAll()
            }
        }

        fun signalClosed() {
            synchronized(lock) {
                closed = true
                lock.notifyAll()
            }
        }
    }

    companion object {
        private val EOF_SENTINEL = ByteArray(0)
    }
}

class AdbClient(
    private val transport: AdbTransport,
    private val keyManager: AdbKeyManager
) : Closeable {
    private val nextLocalId = AtomicInteger(1)
    private val streams = ConcurrentHashMap<Int, AdbStream>()
    private val writeGate = Any()
    private val connected = AtomicBoolean(false)
    private var readerThread: Thread? = null
    @Volatile
    var peerInfo: AdbPeerInfo? = null
        private set

    fun connect(timeoutMs: Long = 15_000L): AdbPeerInfo {
        check(!connected.get()) { "ADB client already connected" }
        val bannerPayload = AdbMessage.textPayload("host::features=shell_v2,cmd,stat_v2,sendrecv_v2", true)
        sendRaw(AdbMessage(AdbConstants.CMD_CNXN, AdbConstants.A_VERSION, AdbConstants.MAX_PAYLOAD, bannerPayload))

        var sentSignature = false
        var sentPubKey = false
        var usedTls = false
        val deadline = System.currentTimeMillis() + timeoutMs

        while (System.currentTimeMillis() < deadline) {
            val msg = transport.readMessage()
            when (msg.command) {
                AdbConstants.CMD_STLS -> {
                    val sslCtx = keyManager.buildStlsClientSslContext()
                        ?: throw IOException("TLS identity unavailable for ADB STLS upgrade")
                    sendRaw(AdbMessage(AdbConstants.CMD_STLS, AdbConstants.STLS_VERSION, 0))
                    transport.upgradeToTls(sslCtx)
                    usedTls = true
                }

                AdbConstants.CMD_AUTH -> {
                    if (msg.arg0 == AdbConstants.AUTH_TOKEN) {
                        if (!sentSignature) {
                            sentSignature = true
                            val sig = keyManager.signAuthToken(msg.payload)
                            sendRaw(AdbMessage(AdbConstants.CMD_AUTH, AdbConstants.AUTH_SIGNATURE, 0, sig))
                        } else if (!sentPubKey) {
                            sentPubKey = true
                            val pub = keyManager.getAdbPublicKeyBytes()
                            sendRaw(AdbMessage(AdbConstants.CMD_AUTH, AdbConstants.AUTH_RSAPUBLICKEY, 0, pub))
                        } else {
                            throw IOException("ADB authentication rejected by peer device")
                        }
                    }
                }

                AdbConstants.CMD_CNXN -> {
                    val rawBanner = String(msg.payload, StandardCharsets.UTF_8).trim('\u0000', ' ')
                    val maxPay = if (msg.arg1 > 0) minOf(msg.arg1, AdbConstants.MAX_PAYLOAD) else AdbConstants.MAX_PAYLOAD
                    val info = AdbPeerInfo(
                        model = extractModelFromBanner(rawBanner),
                        banner = rawBanner,
                        maxPayload = maxPay,
                        usedTls = usedTls
                    )
                    peerInfo = info
                    connected.set(true)
                    startReaderLoop()
                    return info
                }
            }
        }
        throw IOException("Timed out waiting for ADB CNXN / user authorization")
    }

    fun openStream(destination: String, timeoutMs: Long = 10_000L): AdbStream {
        check(connected.get()) { "ADB client is not connected" }
        val localId = nextLocalId.getAndIncrement()
        val maxPay = peerInfo?.maxPayload ?: AdbConstants.MAX_PAYLOAD
        val stream = AdbStream(
            localId = localId,
            maxPayload = maxPay,
            sendMessage = ::sendRaw,
            onUnregister = { streams.remove(it) }
        )
        streams[localId] = stream
        sendRaw(AdbMessage(AdbConstants.CMD_OPEN, localId, 0, AdbMessage.textPayload(destination, true)))
        if (!stream.awaitOpen(timeoutMs)) {
            streams.remove(localId)
            stream.close()
            throw IOException("Failed to open ADB stream: $destination")
        }
        return stream
    }

    fun shell(command: String, timeoutMs: Long = 10_000L): String {
        val stream = openStream("shell:$command", timeoutMs)
        stream.use { s ->
            val out = ByteArrayOutputStream()
            s.inputStream().copyTo(out)
            return out.toString(StandardCharsets.UTF_8.name())
        }
    }

    fun syncPush(
        remotePath: String,
        data: InputStream,
        unixMode: Int = 0b110_100_100, // 0644
        mtimeEpochSec: Int = (System.currentTimeMillis() / 1000L).toInt()
    ) {
        val stream = openStream("sync:")
        stream.use { s ->
            val os = s.outputStream()
            val inp = s.inputStream()

            val sendSpec = "$remotePath,$unixMode".toByteArray(StandardCharsets.UTF_8)
            os.write(syncHeader("SEND", sendSpec.size))
            os.write(sendSpec)

            val buf = ByteArray(64 * 1024)
            while (true) {
                val n = data.read(buf)
                if (n <= 0) break
                os.write(syncHeader("DATA", n))
                os.write(buf, 0, n)
            }
            os.write(syncHeader("DONE", mtimeEpochSec))
            os.flush()

            val resp = readSyncStatus(inp)
            if (resp.first != "OKAY") {
                throw IOException("ADB sync push failed: ${resp.first} ${resp.second}")
            }
        }
    }

    fun getDeviceModel(): String {
        val fromProp = runCatching { shell("getprop ro.product.model").trim() }.getOrDefault("")
        return fromProp.ifBlank { peerInfo?.model?.ifBlank { "Android Device" } ?: "Android Device" }
    }

    fun getBatteryLevel(): Int? {
        val raw = runCatching { shell("dumpsys battery") }.getOrNull() ?: return null
        return parseBatteryLevel(raw)
    }

    fun getClipboard(): String? {
        val out = runCatching { shell("cmd clipboard get-primary") }.getOrNull() ?: return null
        val trimmed = out.trim()
        return if (trimmed.isEmpty() || trimmed.startsWith("Unknown command", ignoreCase = true)) null else trimmed
    }

    fun setClipboard(text: String): Boolean {
        val arg = AndroidClipboardHelper.buildSingleQuotedShellArg(text) ?: return false
        val out = runCatching { shell("cmd clipboard set-primary $arg") }.getOrNull() ?: return false
        return !out.contains("Unknown command", ignoreCase = true) && !out.contains("Exception", ignoreCase = true)
    }

    fun pushToDownloads(fileName: String, input: InputStream): String {
        val remotePath = AndroidFileTransfer.remoteDownloadPath(fileName)
        syncPush(remotePath, input)
        return remotePath
    }

    fun installApk(apkInput: InputStream): String {
        val remoteTmp = "/data/local/tmp/mirrordeck_install.apk"
        syncPush(remoteTmp, apkInput)
        return try {
            val out = shell("pm install -r -t $remoteTmp", timeoutMs = 60_000L)
            if (!out.contains("Success", ignoreCase = true)) {
                throw IOException("pm install failed: ${out.trim()}")
            }
            out.trim()
        } finally {
            runCatching { shell("rm -f $remoteTmp") }
        }
    }

    private fun startReaderLoop() {
        readerThread = Thread({
            try {
                while (connected.get()) {
                    val msg = transport.readMessage()
                    val stream = streams[msg.arg1]
                    when (msg.command) {
                        AdbConstants.CMD_OKAY -> stream?.onOkay(msg.arg0)
                        AdbConstants.CMD_WRTE -> stream?.onWrite(msg.payload)
                        AdbConstants.CMD_CLSE -> stream?.onClose()
                    }
                }
            } catch (_: EOFException) {
                // peer closed connection
            } catch (_: Exception) {
                // transport closed
            } finally {
                connected.set(false)
                for (stream in streams.values.toList()) {
                    stream.onClose()
                }
                streams.clear()
            }
        }, "MirrorDeck-AdbReader").apply {
            isDaemon = true
            start()
        }
    }

    private fun sendRaw(msg: AdbMessage) {
        synchronized(writeGate) {
            transport.writeMessage(msg)
        }
    }

    override fun close() {
        connected.set(false)
        for (stream in streams.values.toList()) {
            stream.close()
        }
        streams.clear()
        runCatching { transport.close() }
    }

    companion object {
        fun extractModelFromBanner(banner: String): String {
            for (part in banner.split(';')) {
                val kv = part.split('=', limit = 2)
                if (kv.size == 2 && (kv[0].endsWith("model") || kv[0] == "ro.product.model")) {
                    val v = kv[1].trim()
                    if (v.isNotEmpty()) return v
                }
            }
            val head = banner.substringAfter(':', "").substringBefore(';').trim()
            return head.ifEmpty { "Android Device" }
        }

        fun parseBatteryLevel(dumpsysOutput: String?): Int? {
            if (dumpsysOutput.isNullOrBlank()) return null
            val m = Regex("""^\s*level:\s*(\d{1,3})\b""", RegexOption.MULTILINE).find(dumpsysOutput) ?: return null
            return m.groupValues[1].toIntOrNull()?.coerceIn(0, 100)
        }

        private fun syncHeader(tag: String, value: Int): ByteArray {
            require(tag.length == 4)
            return ByteBuffer.allocate(8).order(ByteOrder.LITTLE_ENDIAN)
                .put(tag.toByteArray(StandardCharsets.US_ASCII))
                .putInt(value)
                .array()
        }

        private fun readSyncStatus(input: InputStream): Pair<String, String> {
            val buf = ByteArray(8)
            var off = 0
            while (off < 8) {
                val n = input.read(buf, off, 8 - off)
                if (n < 0) return "FAIL" to "EOF"
                off += n
            }
            val id = String(buf, 0, 4, StandardCharsets.US_ASCII)
            val len = ByteBuffer.wrap(buf, 4, 4).order(ByteOrder.LITTLE_ENDIAN).int
            if (len <= 0 || len > 4096) return id to ""
            val msgBytes = ByteArray(len)
            var msgOff = 0
            while (msgOff < len) {
                val n = input.read(msgBytes, msgOff, len - msgOff)
                if (n < 0) break
                msgOff += n
            }
            return id to String(msgBytes, 0, msgOff, StandardCharsets.UTF_8)
        }
    }
}
