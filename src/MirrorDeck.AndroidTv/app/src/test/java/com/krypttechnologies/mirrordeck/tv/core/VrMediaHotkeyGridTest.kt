package com.krypttechnologies.mirrordeck.tv.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.File
import java.time.ZoneOffset

class VrMediaHotkeyGridTest {

    @Test
    fun `loads all 11 real VR headset profiles and detects aliases and valid crops`() {
        val candidates = listOf(
            File("../MirrorDeck.Core/Profiles"),
            File("../../MirrorDeck.Core/Profiles"),
            File("src/MirrorDeck.Core/Profiles")
        )
        val dir = candidates.firstOrNull { it.isDirectory }
            ?: error("Could not locate MirrorDeck.Core/Profiles from ${File(".").absolutePath}")

        val profiles = VrProfileCatalog.loadFromDirectory(dir)
        assertEquals(11, profiles.size)
        val q3 = VrProfileCatalog.detect(profiles, "eureka")
        assertNotNull(q3)
        assertEquals("quest-3", q3!!.id)

        assertTrue(VrProfileCatalog.isValidCrop("1024:1024:100:200"))
        assertFalse(VrProfileCatalog.isValidCrop("10:10:0:0"))
        assertFalse(VrProfileCatalog.isValidCrop("invalid"))
    }

    @Test
    fun `MediaPaths sanitizes filenames across platforms and handles collisions`(@TempDir dir: File) {
        assertEquals("Living_Room_TV", MediaPaths.sanitizeFileComponent("Living:Room/TV?*<>"))
        assertEquals("Device", MediaPaths.sanitizeFileComponent("...///"))
        val name = MediaPaths.buildCaptureFileName("Phone:1", "png", timestampEpochMs = 0L, zoneId = ZoneOffset.UTC)
        assertEquals("Phone_1_1970-01-01_00-00-00.png", name)

        val first = MediaPaths.uniqueFile(dir, "iPad", "mp4", timestampEpochMs = 1_000L, zoneId = ZoneOffset.UTC)
        first.writeText("one")
        val second = MediaPaths.uniqueFile(dir, "iPad", "mp4", timestampEpochMs = 1_000L, zoneId = ZoneOffset.UTC)
        assertEquals("iPad_1970-01-01_00-00-01-1.mp4", second.name)
    }

    @Test
    fun `HotkeyRegistry detects conflicts rejects reserved chords and guards control mode`() {
        val registry = HotkeyRegistry()
        assertEquals(RebindResult.Reserved, registry.rebind(TvHotkeyAction.SCREENSHOT, KeyChord("F4", alt = true)))
        assertEquals(RebindResult.Reserved, registry.rebind(TvHotkeyAction.SCREENSHOT, KeyChord("Home")))
        val conflict = registry.rebind(TvHotkeyAction.SCREENSHOT, KeyChord("M", ctrl = true))
        assertTrue(conflict is RebindResult.Conflict)

        assertTrue(registry.rebind(TvHotkeyAction.TOGGLE_OVERLAY, KeyChord("X")) is RebindResult.Success)
        assertNull(registry.resolve(KeyChord("X"), controlModeActive = true))
        assertEquals(TvHotkeyAction.TOGGLE_OVERLAY, registry.resolve(KeyChord("X"), controlModeActive = false))
    }

    @Test
    fun `GridLayoutMath computes non-overlapping tiles across all presets`() {
        val auto2 = GridLayoutMath.computeTiles("auto", 2, 0.0, 0.0, 1920.0, 1080.0)
        assertEquals(2, auto2.size)
        assertTrue(auto2[0].x + auto2[0].width <= auto2[1].x)

        val focus3 = GridLayoutMath.computeTiles("focusStrip", 3, 48.0, 27.0, 1824.0, 1026.0)
        assertEquals(3, focus3.size)
        assertTrue(focus3[0].isFocus)
        assertFalse(focus3[1].isFocus)
        assertTrue(focus3[0].width > focus3[1].width)
    }
}
