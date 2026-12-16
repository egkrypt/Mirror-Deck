package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.diagnostics.DiagnosticSeverity
import com.krypttechnologies.mirrordeck.tv.diagnostics.DiagnosticsProbe
import com.krypttechnologies.mirrordeck.tv.diagnostics.TvConnectionDiagnostics
import com.krypttechnologies.mirrordeck.tv.media.DecoderInventory
import com.krypttechnologies.mirrordeck.tv.network.LanState
import com.krypttechnologies.mirrordeck.tv.network.LanTransport
import com.krypttechnologies.mirrordeck.tv.updates.GitHubUpdateChecker
import com.krypttechnologies.mirrordeck.tv.updates.SemVer
import com.krypttechnologies.mirrordeck.tv.updates.UpdateCheckResult
import kotlinx.coroutines.test.runTest
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertInstanceOf
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class DiagnosticsAndUpdatesTest {

    @Test
    fun `TvConnectionDiagnostics runs all 8 checks and completely redacts PII ESNs and secrets`() = runTest {
        val mockProbe = object : DiagnosticsProbe {
            override suspend fun lanState() = LanState(
                connected = true,
                transport = LanTransport.ETHERNET,
                ipv4 = "192.168.1.55",
                isPrivateRfc1918 = true,
                vpnActive = true
            )

            override suspend fun isMulticastLockSupported() = true
            override suspend fun isReceiverReady() = true
            override suspend fun canBindPortOrOwned(port: Int, ipv4: String) = port != 8765
            override suspend fun probeDecoders() = DecoderInventory(
                hasHardwareAvc = true,
                hasHardwareHevc = true,
                hasHardwareAv1 = false,
                hasAospAacDecoder = true,
                maxVideoInstances = 4
            )

            override suspend fun isIgnoringBatteryOptimizations() = false
            override suspend fun activeAbi() = "armeabi-v7a"
            override suspend fun appVersion() = "1.2.0-beta.2"
        }

        val items = TvConnectionDiagnostics.runAllChecks(
            probe = mockProbe,
            settings = AppSettings(discoveryBackend = DiscoveryBackend.AUTO_NSD)
        )
        assertEquals(8, items.size)
        assertEquals(DiagnosticSeverity.PASS, items.first { it.id == "lan_interface" }.severity)
        assertEquals(DiagnosticSeverity.WARN, items.first { it.id == "vpn_guard" }.severity)
        assertEquals(DiagnosticSeverity.WARN, items.first { it.id == "receiver_ports" }.severity)
        assertEquals(DiagnosticSeverity.WARN, items.first { it.id == "battery_opt" }.severity)

        val polluted = items + com.krypttechnologies.mirrordeck.tv.diagnostics.DiagnosticCheckItem(
            id = "leak_probe",
            title = "IP 192.168.1.55 MAC AA:BB:CC:DD:EE:FF",
            severity = DiagnosticSeverity.WARN,
            summary = "ESN NFANDROID2-PRV-PRIVATE-TEST-1234 pin=4829 password=supersecret /data/user/0/secret"
        )
        val redacted = TvConnectionDiagnostics.buildRedactedReport(polluted, "1.2.0-beta.2", "armeabi-v7a")
        assertFalse("192.168.1.55" in redacted)
        assertFalse("AA:BB:CC:DD:EE:FF" in redacted)
        assertFalse("NFANDROID2" in redacted)
        assertFalse("4829" in redacted)
        assertFalse("supersecret" in redacted)
        assertTrue("[ip]" in redacted)
        assertTrue("[mac]" in redacted)
        assertTrue("[esn]" in redacted)
    }

    @Test
    fun `GitHubUpdateChecker makes zero network calls unless opted in and compares SemVer accurately`() {
        assertTrue(SemVer.parse("v1.2.0-beta.2")!! < SemVer.parse("v1.2.0-beta.3")!!)
        assertTrue(SemVer.parse("v1.2.0-beta.3")!! < SemVer.parse("v1.2.0")!!)
        assertEquals(0, SemVer.parse("1.2.0-beta.2")!!.compareTo(SemVer.parse("v1.2.0-beta.2")!!))

        var fetchCount = 0
        val disabled = GitHubUpdateChecker.check(
            currentVersion = "1.2.0-beta.2",
            optInEnabled = false,
            manualConsentClick = false,
            httpGet = {
                fetchCount++
                "[]"
            }
        )
        assertEquals(UpdateCheckResult.Disabled, disabled)
        assertEquals(0, fetchCount)

        val shaHex = "a".repeat(64)
        val mockJson = """
            [
              {
                "tag_name": "v1.2.0-beta.3",
                "html_url": "https://github.com/egkrypt/Mirror-Deck/releases/tag/v1.2.0-beta.3",
                "draft": false,
                "prerelease": true,
                "body": "SHA256: $shaHex",
                "assets": [
                  {
                    "name": "MirrorDeck-1.2.0-beta.3-android-tv-universal.apk",
                    "browser_download_url": "https://github.com/egkrypt/Mirror-Deck/releases/download/v1.2.0-beta.3/MirrorDeck-1.2.0-beta.3-android-tv-universal.apk"
                  }
                ]
              }
            ]
        """.trimIndent()

        val avail = GitHubUpdateChecker.check(
            currentVersion = "1.2.0-beta.2",
            optInEnabled = true,
            manualConsentClick = false,
            httpGet = {
                fetchCount++
                mockJson
            }
        )
        assertEquals(1, fetchCount)
        val parsed = assertInstanceOf(UpdateCheckResult.UpdateAvailable::class.java, avail)
        assertEquals("v1.2.0-beta.3", parsed.tagName)
        assertEquals(shaHex, parsed.apkSha256)
    }
}
