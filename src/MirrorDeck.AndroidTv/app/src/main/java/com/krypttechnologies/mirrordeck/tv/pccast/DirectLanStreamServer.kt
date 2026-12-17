package com.krypttechnologies.mirrordeck.tv.pccast

import android.content.Context
import android.net.Network
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import java.io.BufferedInputStream
import java.io.Closeable
import java.io.DataInputStream
import java.net.ServerSocket
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.util.concurrent.atomic.AtomicBoolean
import javax.net.ServerSocketFactory
import kotlin.concurrent.thread

/**
 * Direct low-latency LAN stream receiver (`_mirrordeck-tv._tcp`) accepting PIN/ACL authenticated
 * `MDECK1` TLS TCP streams from desktop/script senders on port 8764.
 */
class DirectLanStreamServer(
    private val context: Context?,
    private val sinkProvider: () -> PcCastMediaSink,
    private val expectedPinProvider: () -> String,
    private val accessEvaluator: (deviceId: String, deviceName: String) -> Boolean = { _, _ -> true },
    private val pinLimiter: PinAttemptLimiter = PinAttemptLimiter(),
    private val requirePinProvider: () -> Boolean = { true },
    private val onSessionConnected: (deviceId: String, deviceName: String) -> Unit = { _, _ -> },
    private val onSessionDisconnected: (deviceId: String) -> Unit = {}
) : Closeable {
    private val clients = com.krypttechnologies.mirrordeck.tv.network.LanClients()
    private val running = AtomicBoolean(false)
    private var serverSocket: ServerSocket? = null
    private var nsdManager: NsdManager? = null
    private var regListener: NsdManager.RegistrationListener? = null

    val boundPort: Int
        get() = serverSocket?.localPort ?: 0

    fun start(
        bindHost: String,
        port: Int = DEFAULT_PORT,
        serviceName: String = "Mirror Deck TV",
        activeNetwork: Network? = null,
        socketFactory: ServerSocketFactory = LocalTlsIdentity.plainTestSocketFactory()
    ): Int {
        check(!running.getAndSet(true)) { "DirectLanStreamServer already running" }
        val srv = LocalTlsIdentity.bindServerSocket(socketFactory, bindHost, port)
        serverSocket = srv
        registerMdns(serviceName, srv.localPort, activeNetwork)
        thread(isDaemon = true, name = "MirrorDeck-DirectLanAccept") {
            while (running.get()) {
                val client = runCatching { srv.accept() }.getOrNull() ?: break
                clients.serve(client, "MirrorDeck-DirectLanClient", { running.get() && serverSocket === srv }, ::handleClient)
            }
        }
        return srv.localPort
    }

    private fun handleClient(socket: Socket) {
        val clientIp = socket.inetAddress?.hostAddress ?: "unknown"
        try {
            socket.soTimeout = 15_000
            val inp = DataInputStream(BufferedInputStream(socket.getInputStream()))
            val out = socket.getOutputStream()

            val magic = ByteArray(PcCastProtocol.MAGIC.size)
            inp.readFully(magic)
            if (!magic.contentEquals(PcCastProtocol.MAGIC)) {
                out.write("ERR_MAGIC\n".toByteArray(StandardCharsets.US_ASCII))
                return
            }

            val authLen = inp.readUnsignedShort()
            if (authLen <= 0 || authLen > 16 * 1024) {
                out.write("ERR_AUTH_LEN\n".toByteArray(StandardCharsets.US_ASCII))
                return
            }
            val authBytes = ByteArray(authLen).also { inp.readFully(it) }
            val auth = PcCastProtocol.parseAuthJson(String(authBytes, StandardCharsets.UTF_8))

            if (pinLimiter.checkLockedSeconds(clientIp) > 0L) {
                out.write("ERR_RATE_LIMIT\n".toByteArray(StandardCharsets.US_ASCII))
                return
            }
            if (requirePinProvider()) {
                val expectedPin = expectedPinProvider()
                val matched = auth != null && MessageDigest.isEqual(
                    auth.pin.trim().toByteArray(StandardCharsets.UTF_8),
                    expectedPin.toByteArray(StandardCharsets.UTF_8)
                )
                pinLimiter.recordAttempt(clientIp, matched)
                if (!matched) {
                    out.write("ERR_PIN\n".toByteArray(StandardCharsets.US_ASCII))
                    return
                }
            }
            val devId = auth?.deviceId?.takeIf { it.isNotBlank() } ?: "lan-$clientIp"
            val devName = auth?.deviceName?.takeIf { it.isNotBlank() } ?: "LAN Sender"
            if (!accessEvaluator(devId, devName)) {
                out.write("ERR_DENIED\n".toByteArray(StandardCharsets.US_ASCII))
                return
            }

            out.write("OKAY\n".toByteArray(StandardCharsets.US_ASCII))
            out.flush()

            val sink = sinkProvider()
            onSessionConnected(devId, devName)
            try {
                while (running.get()) {
                    val frame = PcCastProtocol.readStreamFrame(inp)
                    PcBrowserCastServer.dispatchMediaFrame(sink, frame)
                }
            } finally {
                runCatching { sink.close() }
                onSessionDisconnected(devId)
            }
        } catch (_: Exception) {
            // client closed
        } finally {
            runCatching { socket.close() }
        }
    }

    private fun registerMdns(serviceName: String, port: Int, activeNetwork: Network?) {
        val ctx = context ?: return
        val mgr = ctx.applicationContext.getSystemService(NsdManager::class.java) ?: return
        nsdManager = mgr
        val info = NsdServiceInfo().apply {
            this.serviceName = serviceName
            this.serviceType = SERVICE_TYPE
            this.port = port
            setAttribute("ver", "1.2.0-beta.3")
            setAttribute("proto", "MDECK1")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && activeNetwork != null) {
                network = activeNetwork
            }
        }
        val listener = object : NsdManager.RegistrationListener {
            override fun onRegistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
            override fun onUnregistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
            override fun onServiceRegistered(serviceInfo: NsdServiceInfo) {}
            override fun onServiceUnregistered(serviceInfo: NsdServiceInfo) {}
        }
        regListener = listener
        runCatching { mgr.registerService(info, NsdManager.PROTOCOL_DNS_SD, listener) }
    }

    override fun close() {
        running.set(false)
        regListener?.let { l -> runCatching { nsdManager?.unregisterService(l) } }
        regListener = null
        runCatching { serverSocket?.close() }
        clients.closeAll()
        serverSocket = null
    }

    companion object {
        const val DEFAULT_PORT = 8764
        const val SERVICE_TYPE = "_mirrordeck-tv._tcp."

        fun buildAuthPacket(pin: String, deviceId: String, deviceName: String): ByteArray {
            val json = """{"pin":"$pin","deviceId":"$deviceId","deviceName":"$deviceName"}"""
                .toByteArray(StandardCharsets.UTF_8)
            return ByteBuffer.allocate(PcCastProtocol.MAGIC.size + 2 + json.size)
                .order(ByteOrder.BIG_ENDIAN)
                .put(PcCastProtocol.MAGIC)
                .putShort(json.size.toShort())
                .put(json)
                .array()
        }
    }
}
