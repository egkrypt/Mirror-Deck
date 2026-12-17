package com.krypttechnologies.mirrordeck.tv.companion

import android.content.Context
import android.net.Network
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.ReceiverMode
import com.krypttechnologies.mirrordeck.tv.pccast.LocalTlsIdentity
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.BufferedInputStream
import java.io.ByteArrayOutputStream
import java.io.Closeable
import java.io.DataInputStream
import java.io.OutputStream
import java.net.ServerSocket
import java.net.Socket
import java.net.URLDecoder
import java.nio.charset.StandardCharsets
import java.util.Base64
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.concurrent.thread

@Serializable
private data class PairRequest(val pin: String = "")

@Serializable
private data class PairResponse(val token: String)

@Serializable
private data class SettingsPutRequest(val settings: AppSettings, val fixedPassword: String? = null)

@Serializable
private data class TrustBlockRequest(
    val deviceId: String,
    val name: String = "Device",
    val mode: ReceiverMode = ReceiverMode.AIRPLAY,
    val blocked: Boolean = true
)

@Serializable
private data class AdbPairRequest(val host: String, val port: Int, val code: String)

@Serializable
private data class AdbClipboardRequest(val text: String)

@Serializable
private data class AdbPushRequest(val fileName: String, val contentBase64: String)

@Serializable
private data class ViewerCommandRequest(val command: String, val value: String? = null)

@Serializable
private data class RemoteActionRequest(val action: String, val value: String? = null)

@Serializable
private data class AdbConnectRequest(
    val host: String,
    val port: Int = 5555,
    val isVr: Boolean = false,
    val vrProfileId: String = "quest-3",
    val vrEyeMode: String = "LEFT",
    val displayMode: String = "default",
    val deviceName: String? = null
)

@Serializable
private data class ErrorEnvelope(val ok: Boolean = false, val errors: List<String>)

class CompanionHttpServer(
    private val context: Context?,
    private val auth: CompanionAuth,
    private val bridge: CompanionHostBridge,
    private val indexHtmlProvider: () -> String
) : Closeable {
    private val clients = com.krypttechnologies.mirrordeck.tv.network.LanClients()
    private val running = AtomicBoolean(false)
    private var serverSocket: ServerSocket? = null
    private var nsdManager: NsdManager? = null
    private var regListener: NsdManager.RegistrationListener? = null

    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    val boundPort: Int
        get() = serverSocket?.localPort ?: 0

    fun start(
        bindHost: String,
        port: Int = DEFAULT_PORT,
        serviceName: String = "Mirror Deck Companion",
        activeNetwork: Network? = null
    ): Int {
        check(!running.getAndSet(true)) { "CompanionHttpServer already running" }
        val srv = LocalTlsIdentity.bindServerSocket(LocalTlsIdentity.plainTestSocketFactory(), bindHost, port)
        serverSocket = srv
        registerMdns(serviceName, srv.localPort, activeNetwork)
        thread(isDaemon = true, name = "MirrorDeck-CompanionAccept") {
            while (running.get()) {
                val client = runCatching { srv.accept() }.getOrNull() ?: break
                clients.serve(client, "MirrorDeck-CompanionClient", { running.get() && serverSocket === srv }, ::handleConnection)
            }
        }
        return srv.localPort
    }

    private fun handleConnection(socket: Socket) {
        val clientIp = socket.inetAddress?.hostAddress ?: "unknown"
        try {
            socket.soTimeout = 10_000
            val inp = DataInputStream(BufferedInputStream(socket.getInputStream()))
            val out = socket.getOutputStream()
            val req = readHttpRequest(inp, out) ?: return

            val method = req.method
            val path = req.path

            if (method == "GET" && (path == "/" || path == "/index.html")) {
                writeResponse(out, 200, "text/html; charset=utf-8", indexHtmlProvider().toByteArray(StandardCharsets.UTF_8))
                return
            }

            if (method == "GET" && path == "/api/v1/auth-info") {
                writeJson(out, 200, json.encodeToString(bridge.getAuthInfo()))
                return
            }

            if (method == "POST" && path == "/api/v1/pair") {
                val body = runCatching {
                    json.decodeFromString(PairRequest.serializer(), String(req.body, StandardCharsets.UTF_8))
                }.getOrNull()
                if (body == null) {
                    writeJsonError(out, 400, listOf("Invalid pair request JSON."))
                    return
                }
                when (val res = auth.exchangePin(clientIp, body.pin)) {
                    is CompanionAuthResult.Success ->
                        writeJson(out, 200, json.encodeToString(PairResponse(res.token)))
                    is CompanionAuthResult.InvalidPin ->
                        writeJsonError(out, 401, listOf("Invalid PIN."))
                    is CompanionAuthResult.RateLimited ->
                        writeJsonError(
                            out,
                            429,
                            listOf("Too many failed PIN attempts. Retry in ${res.retryAfterSeconds}s."),
                            extraHeaders = mapOf("Retry-After" to res.retryAfterSeconds.toString())
                        )
                }
                return
            }

            if (path.startsWith("/api/")) {
                if (!auth.isAuthorized(req.headers["authorization"])) {
                    writeJsonError(out, 401, listOf("Missing or invalid bearer token."))
                    return
                }
                routeAuthenticatedApi(req, out)
                return
            }

            writeJsonError(out, 404, listOf("Not found"))
        } catch (_: Exception) {
            // client closed
        } finally {
            runCatching { socket.close() }
        }
    }

    private fun routeAuthenticatedApi(req: HttpRequestData, out: OutputStream) {
        val method = req.method
        val path = req.path
        val bodyStr = String(req.body, StandardCharsets.UTF_8)

        when {
            method == "GET" && path == "/api/v1/status" ->
                writeJson(out, 200, json.encodeToString(bridge.getStatus()))

            method == "GET" && path == "/api/v1/settings" ->
                writeJson(out, 200, json.encodeToString(bridge.getSettings()))

            method == "PUT" && path == "/api/v1/settings" -> {
                val parsed = runCatching { json.decodeFromString(SettingsPutRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null) {
                    writeJsonError(out, 400, listOf("Invalid settings JSON."))
                } else {
                    writeJson(out, 200, json.encodeToString(bridge.updateSettings(parsed.settings, parsed.fixedPassword)))
                }
            }

            method == "GET" && path == "/api/v1/trust" ->
                writeJson(out, 200, json.encodeToString(bridge.listTrust()))

            method == "POST" && path == "/api/v1/trust/block" -> {
                val parsed = runCatching { json.decodeFromString(TrustBlockRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null || parsed.deviceId.isBlank()) {
                    writeJsonError(out, 400, listOf("Invalid trust block payload."))
                } else {
                    val ok = bridge.setBlocked(parsed.deviceId, parsed.name, parsed.mode, parsed.blocked)
                    writeJson(out, if (ok) 200 else 400, json.encodeToString(CompanionResult(ok)))
                }
            }

            method == "DELETE" && path.startsWith("/api/v1/trust/") -> {
                val parts = path.removePrefix("/api/v1/trust/").split('/', limit = 2)
                val mode = parts.getOrNull(0)?.let { m -> runCatching { ReceiverMode.valueOf(m) }.getOrNull() }
                val devId = parts.getOrNull(1)?.let { URLDecoder.decode(it, StandardCharsets.UTF_8.name()) }
                if (mode == null || devId.isNullOrBlank()) {
                    writeJsonError(out, 400, listOf("Invalid trust delete path."))
                } else {
                    val ok = bridge.removeTrust(mode, devId)
                    writeJson(out, if (ok) 200 else 404, json.encodeToString(CompanionResult(ok)))
                }
            }

            method == "GET" && path == "/api/v1/history" ->
                writeJson(out, 200, json.encodeToString(bridge.getHistory()))

            method == "GET" && path == "/api/v1/themes" ->
                writeJson(out, 200, json.encodeToString(bridge.listThemes()))

            method == "GET" && path.startsWith("/api/v1/themes/") -> {
                val id = path.removePrefix("/api/v1/themes/")
                val doc = bridge.getTheme(id)
                if (doc == null) writeJsonError(out, 404, listOf("Theme not found"))
                else writeJson(out, 200, doc.serialize())
            }

            method == "POST" && path == "/api/v1/themes" -> {
                val (doc, errors) = bridge.importTheme(bodyStr)
                if (doc == null) writeJsonError(out, 400, errors)
                else writeJson(out, 200, doc.serialize())
            }

            method == "DELETE" && path.startsWith("/api/v1/themes/") -> {
                val id = path.removePrefix("/api/v1/themes/")
                val ok = bridge.deleteTheme(id)
                writeJson(out, if (ok) 200 else 400, json.encodeToString(CompanionResult(ok)))
            }

            method == "GET" && path == "/api/v1/layouts" ->
                writeJson(out, 200, json.encodeToString(bridge.listLayouts()))

            method == "GET" && path.startsWith("/api/v1/layouts/") -> {
                val id = path.removePrefix("/api/v1/layouts/")
                val doc = bridge.getLayout(id)
                if (doc == null) writeJsonError(out, 404, listOf("Layout not found"))
                else writeJson(out, 200, doc.serialize())
            }

            method == "POST" && path == "/api/v1/layouts" -> {
                val (doc, errors) = bridge.importLayout(bodyStr)
                if (doc == null) writeJsonError(out, 400, errors)
                else writeJson(out, 200, doc.serialize())
            }

            method == "DELETE" && path.startsWith("/api/v1/layouts/") -> {
                val id = path.removePrefix("/api/v1/layouts/")
                val ok = bridge.deleteLayout(id)
                writeJson(out, if (ok) 200 else 400, json.encodeToString(CompanionResult(ok)))
            }

            method == "GET" && path == "/api/v1/keymaps" ->
                writeJson(out, 200, json.encodeToString(bridge.listKeymaps()))

            method == "POST" && path == "/api/v1/keymaps" -> {
                val (doc, errors) = bridge.importKeymap(bodyStr)
                if (doc == null) writeJsonError(out, 400, errors)
                else writeJson(out, 200, doc.serialize())
            }

            method == "GET" && path == "/api/v1/media" ->
                writeJson(out, 200, json.encodeToString(bridge.listMedia()))

            method == "GET" && path == "/api/v1/media/download" -> {
                val kind = req.query["kind"].orEmpty()
                val name = req.query["name"].orEmpty()
                val (code, bytes) = bridge.readMediaFile(kind, name)
                if (code != 200 || bytes == null) {
                    writeJsonError(out, code, listOf("Media file unavailable ($code)."))
                } else {
                    val contentType = when {
                        name.endsWith(".png", true) -> "image/png"
                        name.endsWith(".mp4", true) -> "video/mp4"
                        else -> "application/octet-stream"
                    }
                    writeResponse(out, 200, contentType, bytes)
                }
            }

            method == "POST" && path == "/api/v1/viewer/command" -> {
                val parsed = runCatching { json.decodeFromString(ViewerCommandRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null || parsed.command.isBlank()) {
                    writeJsonError(out, 400, listOf("Viewer command required."))
                } else {
                    val res = bridge.handleViewerCommand(parsed.command.trim(), parsed.value)
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            method == "POST" && path == "/api/v1/remote/action" -> {
                val parsed = runCatching { json.decodeFromString(RemoteActionRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null || parsed.action.isBlank()) {
                    writeJsonError(out, 400, listOf("Remote action required."))
                } else {
                    val res = bridge.handleRemoteAction(parsed.action.trim(), parsed.value)
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            method == "POST" && path == "/api/v1/adb/connect" -> {
                val parsed = runCatching { json.decodeFromString(AdbConnectRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null || parsed.host.isBlank()) {
                    writeJsonError(out, 400, listOf("Valid ADB LAN host required."))
                } else {
                    val res = bridge.triggerAdbConnect(
                        host = parsed.host,
                        port = parsed.port,
                        isVr = parsed.isVr,
                        vrProfileId = parsed.vrProfileId,
                        vrEyeMode = parsed.vrEyeMode,
                        displayMode = parsed.displayMode,
                        deviceName = parsed.deviceName
                    )
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            method == "POST" && path == "/api/v1/adb/disconnect" -> {
                val res = bridge.triggerAdbDisconnect()
                writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
            }

            method == "GET" && path == "/api/v1/diagnostics" ->
                writeJson(out, 200, json.encodeToString(bridge.runDiagnostics()))

            method == "POST" && path == "/api/v1/adb/pair" -> {
                val parsed = runCatching { json.decodeFromString(AdbPairRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null) {
                    writeJsonError(out, 400, listOf("Invalid ADB pair payload."))
                } else {
                    val res = bridge.triggerAdbPair(parsed.host, parsed.port, parsed.code)
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            method == "POST" && path == "/api/v1/adb/clipboard" -> {
                val parsed = runCatching { json.decodeFromString(AdbClipboardRequest.serializer(), bodyStr) }.getOrNull()
                if (parsed == null || parsed.text.isBlank()) {
                    writeJsonError(out, 400, listOf("Clipboard text required."))
                } else {
                    val res = bridge.triggerAdbClipboard(parsed.text)
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            method == "POST" && path == "/api/v1/adb/push" -> {
                val parsed = runCatching { json.decodeFromString(AdbPushRequest.serializer(), bodyStr) }.getOrNull()
                val rawBytes = parsed?.let { runCatching { Base64.getDecoder().decode(it.contentBase64) }.getOrNull() }
                if (parsed == null || parsed.fileName.isBlank() || rawBytes == null) {
                    writeJsonError(out, 400, listOf("Invalid ADB push payload."))
                } else {
                    val res = bridge.triggerAdbPush(parsed.fileName, rawBytes)
                    writeJson(out, if (res.ok) 200 else 400, json.encodeToString(res))
                }
            }

            else -> writeJsonError(out, 404, listOf("Unknown API endpoint"))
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

    private data class HttpRequestData(
        val method: String,
        val path: String,
        val query: Map<String, String>,
        val headers: Map<String, String>,
        val body: ByteArray
    )

    private fun readHttpRequest(inp: DataInputStream, out: OutputStream): HttpRequestData? {
        val hdrBuf = ByteArrayOutputStream()
        var endMatch = 0
        while (hdrBuf.size() < MAX_HEADER_BYTES) {
            val b = inp.read()
            if (b < 0) return null
            hdrBuf.write(b)
            endMatch = when {
                b == '\r'.code && (endMatch == 0 || endMatch == 2) -> endMatch + 1
                b == '\n'.code && (endMatch == 1 || endMatch == 3) -> endMatch + 1
                b == '\r'.code -> 1
                else -> 0
            }
            if (endMatch == 4) break
        }
        if (endMatch != 4) {
            writeJsonError(out, 431, listOf("HTTP headers too large."))
            return null
        }
        val lines = String(hdrBuf.toByteArray(), StandardCharsets.US_ASCII).split("\r\n")
        val firstParts = lines.firstOrNull { it.isNotBlank() }?.split(' ') ?: return null
        if (firstParts.size < 2) return null
        val method = firstParts[0].uppercase()
        val rawTarget = firstParts[1]
        val path = rawTarget.substringBefore('?')
        val queryStr = rawTarget.substringAfter('?', "")
        val query = LinkedHashMap<String, String>()
        if (queryStr.isNotEmpty()) {
            for (pair in queryStr.split('&')) {
                val kv = pair.split('=', limit = 2)
                if (kv.isNotEmpty() && kv[0].isNotEmpty()) {
                    query[kv[0]] = kv.getOrElse(1) { "" }
                }
            }
        }
        val headers = LinkedHashMap<String, String>()
        for (line in lines.drop(1)) {
            val idx = line.indexOf(':')
            if (idx > 0) {
                headers[line.substring(0, idx).trim().lowercase()] = line.substring(idx + 1).trim()
            }
        }
        val contentLength = headers["content-length"]?.toIntOrNull() ?: 0
        if (contentLength < 0 || contentLength > MAX_BODY_BYTES) {
            writeJsonError(out, 413, listOf("Request body exceeds $MAX_BODY_BYTES byte limit."))
            return null
        }
        val body = if (contentLength > 0) ByteArray(contentLength).also { inp.readFully(it) } else ByteArray(0)
        return HttpRequestData(method, path, query, headers, body)
    }

    private fun writeJsonError(
        out: OutputStream,
        status: Int,
        errors: List<String>,
        extraHeaders: Map<String, String> = emptyMap()
    ) {
        writeJson(out, status, json.encodeToString(ErrorEnvelope(false, errors)), extraHeaders)
    }

    private fun writeJson(
        out: OutputStream,
        status: Int,
        payloadJson: String,
        extraHeaders: Map<String, String> = emptyMap()
    ) {
        writeResponse(out, status, "application/json; charset=utf-8", payloadJson.toByteArray(StandardCharsets.UTF_8), extraHeaders)
    }

    private fun writeResponse(
        out: OutputStream,
        status: Int,
        contentType: String,
        body: ByteArray,
        extraHeaders: Map<String, String> = emptyMap()
    ) {
        val reason = when (status) {
            200 -> "OK"
            400 -> "Bad Request"
            401 -> "Unauthorized"
            403 -> "Forbidden"
            404 -> "Not Found"
            413 -> "Payload Too Large"
            429 -> "Too Many Requests"
            else -> "Error"
        }
        val hdr = buildString {
            append("HTTP/1.1 $status $reason\r\n")
            append("Content-Type: $contentType\r\n")
            append("Content-Length: ${body.size}\r\n")
            append("Cache-Control: no-store\r\n")
            append("X-Content-Type-Options: nosniff\r\n")
            for ((k, v) in extraHeaders) append("$k: $v\r\n")
            append("Connection: close\r\n\r\n")
        }
        out.write(hdr.toByteArray(StandardCharsets.US_ASCII))
        out.write(body)
        out.flush()
    }

    companion object {
        const val DEFAULT_PORT = 8766
        const val SERVICE_TYPE = "_mirrordeck-companion._tcp."
        private const val MAX_HEADER_BYTES = 16 * 1024
        private const val MAX_BODY_BYTES = 512 * 1024
    }
}
