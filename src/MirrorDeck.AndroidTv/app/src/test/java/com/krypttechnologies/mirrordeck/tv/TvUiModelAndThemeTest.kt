package com.krypttechnologies.mirrordeck.tv

import androidx.compose.ui.unit.dp
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.ui.SidebarPlacement
import com.krypttechnologies.mirrordeck.tv.ui.TvDestination
import com.krypttechnologies.mirrordeck.tv.ui.TvOverlayPriority
import com.krypttechnologies.mirrordeck.tv.ui.TvSafeArea
import com.krypttechnologies.mirrordeck.tv.ui.TvShellNavigator
import com.krypttechnologies.mirrordeck.tv.ui.TvThemeTokens
import com.krypttechnologies.mirrordeck.tv.ui.TvUiState
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class TvUiModelAndThemeTest {

    @Test
    fun `TvThemeTokens converts all 5 built-in themes cleanly with 5 percent TV overscan margins`() {
        assertEquals(48.dp, TvSafeArea.OVERSCAN_HORIZONTAL)
        assertEquals(27.dp, TvSafeArea.OVERSCAN_VERTICAL)
        assertEquals(5, CustomizePresets.builtInThemes.size)

        val mapped = CustomizePresets.builtInThemes.map { TvThemeTokens.from(it) }
        assertFalse(mapped[0].isLight) // Default
        assertTrue(mapped[1].isLight)  // Light
        assertFalse(mapped[2].isLight) // OLED Black
        assertFalse(mapped[3].isLight) // High Contrast
        assertFalse(mapped[4].isLight) // Midnight Blue
        assertEquals("Midnight Blue", mapped[4].name)
    }

    @Test
    fun `TvShellNavigator handles 6 destinations layouts overlay priority and live theme switch without receiver reset`() {
        assertEquals(6, TvDestination.entries.size)
        assertEquals(TvDestination.ANDROID_VR, TvShellNavigator.stepDestination(TvDestination.HOME, 1))
        assertEquals(TvDestination.SETTINGS_ABOUT, TvShellNavigator.stepDestination(TvDestination.HOME, -1))

        val streamer = CustomizePresets.builtInLayouts.first { it.id == "streamer" }
        val presenter = CustomizePresets.builtInLayouts.first { it.id == "presenter" }
        assertEquals(SidebarPlacement.RIGHT, TvShellNavigator.sidebarPlacement(streamer))
        assertEquals(SidebarPlacement.HIDDEN, TvShellNavigator.sidebarPlacement(presenter))
        assertFalse("quickActions" in TvShellNavigator.visibleHomeSections(presenter))

        val connected = ReceiverLifecycleState.Connected("Living Room iPhone", audioOnly = false)
        var state = TvUiState(receiverState = connected)
        val oled = CustomizePresets.builtInThemes.first { it.id == "oled-black" }
        state = TvShellNavigator.applyThemeLive(state, oled)
        state = TvShellNavigator.applyLayoutLive(state, streamer)
        assertEquals("oled-black", state.activeTheme.id)
        assertEquals("streamer", state.activeLayout.id)
        assertEquals(connected, state.receiverState)

        // Overlay priority check
        assertEquals(TvOverlayPriority.NONE, TvShellNavigator.highestPriorityOverlay(state))
        val withFeatures = state.copy(showFeaturesDrawer = true, fullscreenViewerOpen = true)
        assertEquals(TvOverlayPriority.FEATURES_DRAWER, TvShellNavigator.highestPriorityOverlay(withFeatures))
        val withPin = withFeatures.copy(displayedPin = "4829")
        assertEquals(TvOverlayPriority.PIN_OVERLAY, TvShellNavigator.highestPriorityOverlay(withPin))
        val withApproval = withPin.copy(pendingApproval = PendingApprovalRequest("dev1", "iPhone16,1", "Phone"))
        assertEquals(TvOverlayPriority.APPROVAL_MODAL, TvShellNavigator.highestPriorityOverlay(withApproval))
    }
}
