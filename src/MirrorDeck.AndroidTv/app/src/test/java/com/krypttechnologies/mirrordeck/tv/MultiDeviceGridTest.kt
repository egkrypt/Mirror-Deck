package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.core.SessionKind
import com.krypttechnologies.mirrordeck.tv.grid.GridAudioFocusMode
import com.krypttechnologies.mirrordeck.tv.grid.GridCodecAdmissionGuard
import com.krypttechnologies.mirrordeck.tv.grid.MultiDeviceGridController
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class MultiDeviceGridTest {

    @Test
    fun `GridCodecAdmissionGuard scales resolution caps enforces 4-tile limit and notices SW fallback`() {
        val t1 = GridCodecAdmissionGuard.evaluate(currentTileCount = 0, maxHardwareInstances = 2)
        assertTrue(t1.allowed)
        assertTrue(t1.hardwareAccelerated)
        assertEquals(1920 to 60, t1.recommendedWidth to t1.recommendedFps)
        assertNull(t1.notice)

        val t2 = GridCodecAdmissionGuard.evaluate(currentTileCount = 1, maxHardwareInstances = 2)
        assertTrue(t2.allowed)
        assertTrue(t2.hardwareAccelerated)
        assertEquals(1920 to 30, t2.recommendedWidth to t2.recommendedFps)

        val t3 = GridCodecAdmissionGuard.evaluate(currentTileCount = 2, maxHardwareInstances = 2)
        assertTrue(t3.allowed)
        assertFalse(t3.hardwareAccelerated)
        assertEquals(1280 to 30, t3.recommendedWidth to t3.recommendedFps)
        assertNotNull(t3.notice)

        val t5 = GridCodecAdmissionGuard.evaluate(currentTileCount = 4, maxHardwareInstances = 8)
        assertFalse(t5.allowed)
    }

    @Test
    fun `MultiDeviceGridController manages solo audio mix presets rotation and clean tile removal`() {
        val controller = MultiDeviceGridController(maxHardwareInstances = 2)
        val muteLog1 = mutableListOf<Boolean>()
        val muteLog2 = mutableListOf<Boolean>()

        controller.addTile(
            runId = "run-1",
            deviceId = "iphone-1",
            name = "iPhone",
            kind = SessionKind.AIRPLAY,
            videoDecoder = HardwareVideoDecoder(),
            onMuteChanged = { muteLog1.add(it) }
        )
        controller.addTile(
            runId = "run-2",
            deviceId = "pixel-1",
            name = "Pixel 8",
            kind = SessionKind.ANDROID_WIFI,
            videoDecoder = HardwareVideoDecoder(),
            onMuteChanged = { muteLog2.add(it) }
        )

        var snap = controller.state.value
        assertEquals(2, snap.tiles.size)
        assertEquals("run-1", snap.focusedRunId)
        assertFalse(snap.tiles[0].muted) // focused tile unmuted
        assertTrue(snap.tiles[1].muted)  // background tile muted under SOLO_FOCUSED_TILE

        // Switch focus to run-2
        controller.focusTile("run-2")
        snap = controller.state.value
        assertEquals("run-2", snap.focusedRunId)
        assertTrue(snap.tiles[0].muted)
        assertFalse(snap.tiles[1].muted)

        // Mix All unmutes every tile
        controller.setAudioFocusMode(GridAudioFocusMode.MIX_ALL_ACTIVE)
        assertTrue(controller.state.value.tiles.none { it.muted })

        // Layout presets & rects
        controller.setPreset("focusStrip")
        val rects = controller.computeTileRects(1920.0, 1080.0, gap = 10.0)
        assertEquals(2, rects.size)
        assertTrue(rects[0].isFocus)
        assertTrue(rects[0].width > rects[1].width)

        // Rotate tile wraps 0->90
        controller.rotateTile("run-2")
        assertEquals(90, controller.state.value.tiles.first { it.runId == "run-2" }.rotation)

        // Removing focused tile reassigns focus cleanly
        assertTrue(controller.removeTile("run-2"))
        assertEquals(1, controller.state.value.tiles.size)
        assertEquals("run-1", controller.state.value.focusedRunId)
        controller.clearAll()
        assertTrue(controller.state.value.tiles.isEmpty())
    }
}
