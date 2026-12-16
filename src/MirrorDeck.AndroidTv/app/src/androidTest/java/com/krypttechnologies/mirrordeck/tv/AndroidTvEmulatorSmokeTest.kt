package com.krypttechnologies.mirrordeck.tv

import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.VrProfileCatalog
import com.krypttechnologies.mirrordeck.tv.diagnostics.AndroidDiagnosticsProbe
import com.krypttechnologies.mirrordeck.tv.diagnostics.TvConnectionDiagnostics
import com.krypttechnologies.mirrordeck.tv.media.AirPlayAudioMath
import com.krypttechnologies.mirrordeck.tv.network.NetworkMonitor
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyValidators
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

@RunWith(AndroidJUnit4::class)
class AndroidTvEmulatorSmokeTest {

    @Test
    fun nativeLibrariesOpenSslAlacAndVrAssetsLoadCleanly() {
        val ctx = InstrumentationRegistry.getInstrumentation().targetContext
        assertTrue("NativeBridge failed to load", NativeBridge.isLoaded())
        assertEquals("1.2.0-beta.2", NativeBridge.version())
        assertTrue(NativeBridge.abi() in setOf("x86", "x86_64", "arm64-v8a", "armeabi-v7a"))

        // Verify Apple ALAC native decode lifecycle
        val alacHandle = NativeBridge.alacCreate(AirPlayAudioMath.K_ALAC_MAGIC_COOKIE)
        assertNotEquals(0L, alacHandle)
        NativeBridge.alacDestroy(alacHandle)

        // Verify OpenSSL 3.6.5 X.509 self-signed cert generation
        val cert = NativeBridge.generateSelfSignedCert("MirrorDeck-Emulator-Smoke", 7)
        assertNotNull(cert)
        assertEquals(3, cert!!.size)
        assertTrue(cert[0].contains("BEGIN CERTIFICATE"))
        assertTrue(cert[1].contains("BEGIN PRIVATE KEY"))
        assertTrue(cert[2].contains(":"))

        // Verify bundled VR profiles & SHA-256 verified scrcpy-server asset
        val profiles = VrProfileCatalog.loadFromAssets(ctx.assets)
        assertEquals(11, profiles.size)

        ctx.assets.open("scrcpy-server").use { stream ->
            assertTrue(ScrcpyValidators.verifyAssetSha256(stream))
        }
    }

    @Test
    fun foregroundServiceAndDiagnosticsRunOnApi34WithoutException() {
        val ctx = InstrumentationRegistry.getInstrumentation().targetContext
        val netMonitor = NetworkMonitor(ctx).apply { start() }
        try {
            ReceiverController.startService(ctx)
            Thread.sleep(1_500L)
            val probe = AndroidDiagnosticsProbe(ctx, netMonitor)
            val checks = runBlocking { TvConnectionDiagnostics.runAllChecks(probe, AppSettings()) }
            assertEquals(8, checks.size)
            val report = TvConnectionDiagnostics.buildRedactedReport(checks, NativeBridge.version(), NativeBridge.abi())
            assertTrue(report.contains("Mirror Deck Android TV Diagnostics Report"))
        } finally {
            ReceiverController.stopService(ctx)
            netMonitor.stop()
        }
    }
}
