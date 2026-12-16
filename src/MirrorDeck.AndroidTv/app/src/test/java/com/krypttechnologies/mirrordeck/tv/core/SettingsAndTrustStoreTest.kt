package com.krypttechnologies.mirrordeck.tv.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.File
import java.nio.charset.StandardCharsets

class SettingsAndTrustStoreTest {

    @Test
    fun `settings preserve unknown JSON properties and protect newer schema files`(@TempDir dir: File) {
        val file = File(dir, "settings.json")
        file.writeText(
            """
            {
              "schemaVersion": 1,
              "receiverName": "Living Room TV",
              "futureExperimentalFlag": "keep-me"
            }
            """.trimIndent(),
            StandardCharsets.UTF_8
        )

        val store = SettingsStore(dir)
        val loaded = store.loadWithStatus()
        assertFalse(loaded.fromNewerSchema)
        assertEquals("Living Room TV", loaded.settings.receiverName)
        assertEquals(2, loaded.settings.schemaVersion)
        assertFalse(loaded.settings.autoCheckUpdates)
        assertFalse(loaded.settings.startOnBoot)

        val updated = loaded.settings.applyPreset(QualityPreset.ULTRA)
            .saveDeviceView(ReceiverMode.AIRPLAY, "DEV-1", DeviceViewPrefs(rotation = 90, fill = 2, zoom = 175))
        assertTrue(store.save(updated))

        val savedText = file.readText(StandardCharsets.UTF_8)
        assertTrue(savedText.contains("\"futureExperimentalFlag\": \"keep-me\""))

        val reloaded = SettingsStore(dir).load()
        assertEquals(QualityPreset.ULTRA, reloaded.preset)
        assertEquals(40, reloaded.videoMbps)
        assertEquals(DeviceViewPrefs(90, 2, 175), reloaded.getDeviceView(ReceiverMode.AIRPLAY, "DEV-1"))
        assertEquals(DeviceViewPrefs(), reloaded.getDeviceView(ReceiverMode.ANDROID, "DEV-1"))

        val cleared = reloaded.forgetDevice(ReceiverMode.AIRPLAY, "DEV-1")
        assertEquals(DeviceViewPrefs(), cleared.getDeviceView(ReceiverMode.AIRPLAY, "DEV-1"))

        // Higher schema version must stay byte-for-byte untouched
        val futureJson = "{\"schemaVersion\": 100, \"receiverName\": \"Future TV\", \"customToken\": 99}\n"
        file.writeText(futureJson, StandardCharsets.UTF_8)
        val futureStore = SettingsStore(dir)
        val futureLoad = futureStore.loadWithStatus()
        assertTrue(futureLoad.fromNewerSchema)
        assertFalse(futureStore.save(AppSettings(receiverName = "Overwrite Attempt")))
        assertEquals(futureJson, file.readText(StandardCharsets.UTF_8))
    }

    @Test
    fun `display name normalization and access policy behave consistently`() {
        assertEquals("Mirror Deck TV", AppSettings.normalizeDisplayName("  \u0000\u0007  "))
        assertEquals(63, AppSettings.normalizeDisplayName("A".repeat(80)).length)

        assertEquals(AccessDecision.DENY_BLOCKED, AccessPolicy.evaluate(isBlocked = true, isTrusted = true, allowListOnly = false, askEveryTime = false))
        assertEquals(AccessDecision.DENY_NOT_ALLOWED, AccessPolicy.evaluate(isBlocked = false, isTrusted = false, allowListOnly = true, askEveryTime = false))
        assertEquals(AccessDecision.ALLOW, AccessPolicy.evaluate(isBlocked = false, isTrusted = true, allowListOnly = true, askEveryTime = false))
        assertEquals(AccessDecision.PROMPT, AccessPolicy.evaluate(isBlocked = false, isTrusted = true, allowListOnly = true, askEveryTime = true))
    }

    @Test
    fun `encrypted trust store persists devices blocking and secrets without plaintext leakage`(@TempDir dir: File) {
        val cipher = SoftwareAesGcmCipher()
        val store = TrustStore(dir, cipher)
        store.trustDevice("iphone-1", "ed25519-pub-abc", "Phone One", ReceiverMode.AIRPLAY)
        store.setSecret("airplay_password", "top-secret-99")

        val encBytes = File(dir, "trust.enc").readBytes().toString(StandardCharsets.ISO_8859_1)
        assertFalse(encBytes.contains("top-secret-99"))
        assertFalse(encBytes.contains("Phone One"))

        val reopened = TrustStore(dir, cipher)
        assertTrue(reopened.isTrusted("iphone-1", ReceiverMode.AIRPLAY))
        assertEquals("top-secret-99", reopened.getSecret("airplay_password"))
        assertTrue(reopened.setBlocked("iphone-1", "Phone One", ReceiverMode.AIRPLAY, true))
        assertTrue(reopened.isBlocked("iphone-1", ReceiverMode.AIRPLAY))
        assertFalse(reopened.isTrusted("iphone-1", ReceiverMode.AIRPLAY))
        assertTrue(reopened.rename("iphone-1", "Renamed Phone", ReceiverMode.AIRPLAY))
        assertEquals("Renamed Phone", reopened.getAll().first().name)
        assertTrue(reopened.remove("iphone-1", ReceiverMode.AIRPLAY))
        assertTrue(reopened.getAll().isEmpty())
        reopened.setSecret("airplay_password", null)
        assertNull(reopened.getSecret("airplay_password"))
    }
}
