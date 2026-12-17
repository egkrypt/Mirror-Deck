package com.krypttechnologies.mirrordeck.tv

import android.view.KeyEvent
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.HotkeyRegistry
import com.krypttechnologies.mirrordeck.tv.core.ScaleMode
import com.krypttechnologies.mirrordeck.tv.core.TvHotkeyAction
import com.krypttechnologies.mirrordeck.tv.viewer.AndroidKeyEventMapper
import com.krypttechnologies.mirrordeck.tv.viewer.MonotonicPtsFilter
import com.krypttechnologies.mirrordeck.tv.viewer.StorageSpaceGuard
import com.krypttechnologies.mirrordeck.tv.viewer.TvMp4Recorder
import com.krypttechnologies.mirrordeck.tv.viewer.ViewerTransformState
import com.krypttechnologies.mirrordeck.tv.viewer.VrCropMode
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class ViewerToolsAndRecordingTest {
    @Test
    fun `fit fill rotation and actual size use measured geometry`() {
        val state = ViewerTransformState()
        assertEquals(0.5f to 1f, state.scales(200, 100, 80, 80))
        assertEquals(1f to 2f, state.cycleScale().scales(200, 100, 80, 80))
        assertEquals(0.5f to 2f, state.rotateRight().scales(200, 100, 100, 200))
        assertEquals(0.4f to 0.8f, state.copy(scaleMode = com.krypttechnologies.mirrordeck.tv.core.ScaleMode.ONE_TO_ONE).scales(200, 100, 80, 80))

        // Side-by-side VR eye crop zooms to single eye width and translates horizontally
        val sbsLeft = ViewerTransformState(vrCropMode = VrCropMode.LEFT).transformGeometry(1920, 1080, 3840, 1080)
        assertEquals(2.0f, sbsLeft.scaleX, 0.001f)
        assertEquals(1.0f, sbsLeft.scaleY, 0.001f)
        assertTrue(sbsLeft.translationX > 0f)
        val sbsRight = ViewerTransformState(vrCropMode = VrCropMode.RIGHT).transformGeometry(1920, 1080, 3840, 1080)
        assertTrue(sbsRight.translationX < 0f)
    }


    @Test
    fun `MonotonicPtsFilter guarantees strictly increasing MediaMuxer sample timestamps per track`() {
        val filter = MonotonicPtsFilter()
        assertEquals(1_000L, filter.normalize(0, 1_000L))
        assertEquals(1_001L, filter.normalize(0, 1_000L)) // duplicate clamped up
        assertEquals(1_002L, filter.normalize(0, 500L))   // backward jump clamped up
        assertEquals(5_000L, filter.normalize(0, 5_000L))
        // Separate audio track has independent timeline
        assertEquals(200L, filter.normalize(1, 200L))
        filter.reset()
        assertEquals(0L, filter.normalize(0, -50L))
    }

    @Test
    fun `StorageSpaceGuard enforces 200 MiB minimum free space floor`() {
        val exactFloor = 200L * 1024L * 1024L
        assertEquals(exactFloor, StorageSpaceGuard.MIN_FREE_BYTES)
        assertFalse(StorageSpaceGuard.hasEnoughSpace(exactFloor - 1L))
        assertTrue(StorageSpaceGuard.hasEnoughSpace(exactFloor))
        assertTrue(StorageSpaceGuard.hasEnoughSpace(1_000_000_000L))
    }

    @Test
    fun `ViewerTransformState Clean Feed HUD auto-hide and Android hotkey dispatch work cleanly`() {
        var st = ViewerTransformState(cleanFeedChroma = CleanFeedChroma.CHROMA_GREEN)
        assertEquals(0, st.rotation)
        st = st.rotateRight()
        assertEquals(90, st.rotation)
        st = st.rotateLeft().rotateLeft()
        assertEquals(270, st.rotation)
        st = st.rotateRight()
        assertEquals(0, st.rotation)

        // Zoom clamped 50..400
        repeat(20) { st = st.zoomIn(25) }
        assertEquals(400, st.zoomPercent)
        repeat(25) { st = st.zoomOut(25) }
        assertEquals(50, st.zoomPercent)
        st = st.zoomReset()
        assertEquals(100, st.zoomPercent)

        // Scale mode cycling
        assertEquals(ScaleMode.FIT, st.scaleMode)
        st = st.cycleScale()
        assertEquals(ScaleMode.FILL, st.scaleMode)

        // 4s auto-hide and Clean Feed suppression
        st = st.showHud(10_000L)
        assertTrue(st.isHudShownAt(13_999L))
        assertFalse(st.isHudShownAt(14_000L))

        st = st.withToast("Saved PNG", 10_000L)
        assertEquals("Saved PNG", st.activeToastAt(12_000L))
        assertNull(st.activeToastAt(13_500L))

        val clean = st.copy(cleanFeed = true).showHud(10_000L)
        assertFalse(clean.isHudShownAt(10_100L))
        assertNull(clean.activeToastAt(10_100L))
        assertEquals("#00FF00", clean.cleanFeedBackgroundHex())

        // Shortcut dispatch with control-mode passthrough
        val registry = HotkeyRegistry()
        assertEquals(
            TvHotkeyAction.SCREENSHOT,
            AndroidKeyEventMapper.dispatch(registry, KeyEvent.KEYCODE_S, isCtrl = true, isAlt = false, isShift = false, controlModeActive = true)
        )
        assertEquals(
            TvHotkeyAction.TOGGLE_RECORDING,
            AndroidKeyEventMapper.dispatch(registry, KeyEvent.KEYCODE_R, isCtrl = true, isAlt = false, isShift = true, controlModeActive = true)
        )
    }
}
