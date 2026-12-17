package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.companion.CompanionAuth
import com.krypttechnologies.mirrordeck.tv.companion.CompanionHttpServer
import com.krypttechnologies.mirrordeck.tv.companion.CompanionResult
import com.krypttechnologies.mirrordeck.tv.companion.CompanionStatusDto
import com.krypttechnologies.mirrordeck.tv.companion.DefaultCompanionHostBridge
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.core.CustomizeStore
import com.krypttechnologies.mirrordeck.tv.core.SessionManager
import com.krypttechnologies.mirrordeck.tv.core.SettingsStore
import com.krypttechnologies.mirrordeck.tv.core.SoftwareAesGcmCipher
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import com.krypttechnologies.mirrordeck.tv.pccast.PinAttemptLimiter
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.jupiter.api.Assertions.assertArrayEquals
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.nio.charset.StandardCharsets

class CompanionApiTest {

    private data class HttpResult(val status: Int, val bodyBytes: ByteArray) {
        val body: String get() = String(bodyBytes, StandardCharsets.UTF_8)
    }

    @Test
    fun `CompanionHttpServer enforces bearer auth PIN lockout schema validation path guards and ADB LAN checks`(@TempDir dir: File) {
        val settingsStore = SettingsStore(dir)
        val trustStore = TrustStore(dir, SoftwareAesGcmCipher())
        val customizeStore = CustomizeStore(dir)
        val history = AndroidSessionHistory(dir)
        val sessions = SessionManager()
        val shotsDir = File(dir, "media/screenshots").apply { mkdirs() }
        val recsDir = File(dir, "media/recordings").apply { mkdirs() }
        val samplePng = byteArrayOf(0x89.toByte(), 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
        File(shotsDir, "LivingRoom_Shot.png").writeBytes(samplePng)
        File(dir, "secret.txt").writeText("top-secret")

        var pairedHost = ""
        val bridge = DefaultCompanionHostBridge(
            dataDir = dir,
            settingsStore = settingsStore,
            trustStore = trustStore,
            customizeStore = customizeStore,
            history = history,
            sessionManager = sessions,
            statusProvider = {
                CompanionStatusDto(
                    version = "1.2.0-beta.2",
                    abi = "arm64-v8a",
                    receiverState = "Ready",
                    lanIpv4 = "127.0.0.1",
                    activeSessionCount = 0
                )
            },
            screenshotsDir = shotsDir,
            recordingsDir = recsDir,
            adbPairHandler = { host, port, code ->
                pairedHost = "$host:$port:$code"
                CompanionResult(true, "Paired")
            }
        )

        val auth = CompanionAuth(initialPin = "654321", limiter = PinAttemptLimiter(maxFailures = 5))
        val server = CompanionHttpServer(
            context = null,
            auth = auth,
            bridge = bridge,
            indexHtmlProvider = { "<html>Mirror Deck Companion</html>" }
        )
        val port = server.start("127.0.0.1", 0)

        server.use {
            val base = "http://127.0.0.1:$port"

            // 1. HTML dashboard available, API blocked without bearer token
            val home = http(base, "GET", "/")
            assertEquals(200, home.status)
            assertTrue("Mirror Deck Companion" in home.body)

            val unauth = http(base, "GET", "/api/v1/status")
            assertEquals(401, unauth.status)

            // 2. Five bad PIN attempts trigger 429 lockout
            repeat(4) {
                val bad = http(base, "POST", "/api/v1/pair", """{"pin":"000000"}""")
                assertEquals(401, bad.status)
            }
            val fifth = http(base, "POST", "/api/v1/pair", """{"pin":"000000"}""")
            assertEquals(429, fifth.status)
            val lockedValid = http(base, "POST", "/api/v1/pair", """{"pin":"654321"}""")
            assertEquals(429, lockedValid.status)

            // Pair cleanly from a fresh CompanionAuth (no shared lockout across fresh limiters)
        }

        // Fresh instance to test full authenticated API endpoints
        val auth2 = CompanionAuth(initialPin = "112233", limiter = PinAttemptLimiter(maxFailures = 5))
        val server2 = CompanionHttpServer(null, auth2, bridge) { "<html>Companion</html>" }
        val port2 = server2.start("127.0.0.1", 0)
        server2.use {
            val base = "http://127.0.0.1:$port2"
            val pairOk = http(base, "POST", "/api/v1/pair", """{"pin":"112233"}""")
            assertEquals(200, pairOk.status)
            val token = Json.parseToJsonElement(pairOk.body).jsonObject["token"]!!.jsonPrimitive.content
            assertTrue(token.length >= 32)

            // Settings PUT updates receiverName + stores fixedPassword securely without echoing plaintext
            val initialCfg = settingsStore.load().copy(receiverName = "Haier Living Room TV")
            val putBody = """{"settings":${Json.encodeToString(com.krypttechnologies.mirrordeck.tv.core.AppSettings.serializer(), initialCfg)},"fixedPassword":"tv-secret-pass"}"""
            val putRes = http(base, "PUT", "/api/v1/settings", putBody, token)
            assertEquals(200, putRes.status)
            assertFalse("tv-secret-pass" in putRes.body)
            val envObj = Json.parseToJsonElement(putRes.body).jsonObject
            assertEquals(true, envObj["hasFixedPassword"]!!.jsonPrimitive.booleanOrNull)

            // Theme import rejects remote URLs / traversal and accepts valid desktop theme
            val badTheme = CustomizePresets.builtInThemes.first().copy(
                id = "custom-bad",
                name = "Bad",
                backgroundImage = "https://evil.example/bg.png"
            )
            assertEquals(400, http(base, "POST", "/api/v1/themes", badTheme.serialize(), token).status)

            val goodTheme = CustomizePresets.builtInThemes.first().copy(id = "haier-amber", name = "Haier Amber")
            assertEquals(200, http(base, "POST", "/api/v1/themes", goodTheme.serialize(), token).status)

            val badLayout = CustomizePresets.builtInLayouts.first().copy(id = "default") // built-in id protected
            assertEquals(400, http(base, "POST", "/api/v1/layouts", badLayout.serialize(), token).status)
            val goodLayout = CustomizePresets.builtInLayouts.first().copy(id = "tv-cinema", name = "TV Cinema")
            assertEquals(200, http(base, "POST", "/api/v1/layouts", goodLayout.serialize(), token).status)

            // Media listing + safe download vs traversal rejection
            val mediaList = http(base, "GET", "/api/v1/media", token = token)
            assertEquals(200, mediaList.status)
            assertTrue("LivingRoom_Shot.png" in mediaList.body)

            val dlOk = http(base, "GET", "/api/v1/media/download?kind=screenshots&name=LivingRoom_Shot.png", token = token)
            assertEquals(200, dlOk.status)
            assertArrayEquals(samplePng, dlOk.bodyBytes)

            assertEquals(403, http(base, "GET", "/api/v1/media/download?kind=screenshots&name=../secret.txt", token = token).status)
            assertEquals(403, http(base, "GET", "/api/v1/media/download?kind=screenshots&name=%2e%2e%2fsecret.txt", token = token).status)
            assertEquals(400, http(base, "GET", "/api/v1/media/download?kind=etc&name=LivingRoom_Shot.png", token = token).status)

            // ADB pair validates RFC 1918 LAN IPv4 + port + 6-digit PIN
            assertEquals(400, http(base, "POST", "/api/v1/adb/pair", """{"host":"8.8.8.8","port":37211,"code":"123456"}""", token).status)
            assertEquals(200, http(base, "POST", "/api/v1/adb/pair", """{"host":"192.168.1.44","port":37211,"code":"123456"}""", token).status)
            assertEquals("192.168.1.44:37211:123456", pairedHost)
        }

        // Open-LAN mode (requirePin = false): /api/v1/auth-info and viewer/remote controls work with no Bearer token
        var lastViewerCmd = ""
        var lastRemoteAct = ""
        val openBridge = DefaultCompanionHostBridge(
            dataDir = dir,
            settingsStore = settingsStore,
            trustStore = trustStore,
            customizeStore = customizeStore,
            history = history,
            sessionManager = sessions,
            statusProvider = {
                CompanionStatusDto(
                    version = "1.2.0-beta.3",
                    abi = "arm64-v8a",
                    receiverState = "Ready",
                    lanIpv4 = "192.168.1.10",
                    activeSessionCount = 0,
                    companionRequirePin = false
                )
            },
            viewerCommandHandler = { cmd, v ->
                lastViewerCmd = "$cmd:${v.orEmpty()}"
                CompanionResult(true, "Applied $cmd")
            },
            remoteActionHandler = { act, v ->
                lastRemoteAct = "$act:${v.orEmpty()}"
                CompanionResult(true, "Executed $act")
            }
        )
        val openAuth = CompanionAuth(requirePin = false)
        val openServer = CompanionHttpServer(null, openAuth, openBridge) { "<html>Open Companion</html>" }
        val openPort = openServer.start("127.0.0.1", 0)
        openServer.use {
            val base = "http://127.0.0.1:$openPort"
            val authInfo = http(base, "GET", "/api/v1/auth-info")
            assertEquals(200, authInfo.status)
            assertEquals(false, Json.parseToJsonElement(authInfo.body).jsonObject["requirePin"]!!.jsonPrimitive.booleanOrNull)

            assertEquals(200, http(base, "GET", "/api/v1/status").status)
            assertEquals(200, http(base, "POST", "/api/v1/viewer/command", """{"command":"setScaleMode","value":"FILL"}""").status)
            assertEquals("setScaleMode:FILL", lastViewerCmd)
            assertEquals(200, http(base, "POST", "/api/v1/remote/action", """{"action":"navigate","value":"ANDROID_VR"}""").status)
            assertEquals("navigate:ANDROID_VR", lastRemoteAct)
        }
    }

    private fun http(
        base: String,
        method: String,
        path: String,
        body: String? = null,
        token: String? = null
    ): HttpResult {
        val conn = (URL("$base$path").openConnection() as HttpURLConnection).apply {
            requestMethod = method
            connectTimeout = 5000
            readTimeout = 5000
            if (token != null) setRequestProperty("Authorization", "Bearer $token")
            if (body != null) {
                doOutput = true
                setRequestProperty("Content-Type", "application/json")
                outputStream.use { it.write(body.toByteArray(StandardCharsets.UTF_8)) }
            }
        }
        val code = conn.responseCode
        val stream = if (code < 400) conn.inputStream else conn.errorStream
        val bytes = stream?.use { it.readBytes() } ?: ByteArray(0)
        return HttpResult(code, bytes)
    }
}
