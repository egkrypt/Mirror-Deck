package com.krypttechnologies.mirrordeck.tv.ui

import com.krypttechnologies.mirrordeck.tv.EndpointBannerState
import com.krypttechnologies.mirrordeck.tv.PendingApprovalRequest
import com.krypttechnologies.mirrordeck.tv.ReceiverLifecycleState
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionEntry
import com.krypttechnologies.mirrordeck.tv.adb.DiscoveredAdbService
import com.krypttechnologies.mirrordeck.tv.adb.PairingQrSession
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.core.LayoutDocument
import com.krypttechnologies.mirrordeck.tv.core.ThemeDocument
import com.krypttechnologies.mirrordeck.tv.core.TrustedDevice
import com.krypttechnologies.mirrordeck.tv.core.VrHeadsetProfile
import com.krypttechnologies.mirrordeck.tv.media.NowPlayingState
import com.krypttechnologies.mirrordeck.tv.network.LanState
import com.krypttechnologies.mirrordeck.tv.scrcpy.VrEyeMode

enum class TvDestination(val title: String, val navLabel: String) {
    HOME("Home · Receivers & PC", "Home"),
    ANDROID_VR("Android Devices & VR Deck", "Android & VR"),
    MULTI_GRID("Multi-Device Live Grid", "Multi-Grid"),
    CUSTOMIZE("Customize Themes & Layouts", "Customize"),
    FIX_CONNECTION("TV Fix Connection", "Fix Connection"),
    SETTINGS_ABOUT("Settings & About", "Settings")
}

enum class TvOverlayPriority {
    APPROVAL_MODAL,
    PIN_OVERLAY,
    ADB_CODE_PAIR_DIALOG,
    WHATS_NEW,
    FEATURES_DRAWER,
    FULLSCREEN_VIEWER,
    NONE
}

enum class SidebarPlacement {
    LEFT,
    RIGHT,
    HIDDEN
}

data class TvUiState(
    val destination: TvDestination = TvDestination.HOME,
    val settings: AppSettings = AppSettings(),
    val activeTheme: ThemeDocument = CustomizePresets.builtInThemes.first(),
    val activeLayout: LayoutDocument = CustomizePresets.builtInLayouts.first(),
    val receiverState: ReceiverLifecycleState = ReceiverLifecycleState.Off,
    val lanState: LanState = LanState(),
    val pcCastBanner: EndpointBannerState = EndpointBannerState(),
    val companionBanner: EndpointBannerState = EndpointBannerState(),
    val pendingApproval: PendingApprovalRequest? = null,
    val displayedPin: String? = null,
    val nowPlaying: NowPlayingState = NowPlayingState(),
    val discoveredAdb: List<DiscoveredAdbService> = emptyList(),
    val adbQrSession: PairingQrSession? = null,
    val vrProfiles: List<VrHeadsetProfile> = emptyList(),
    val selectedVrProfileId: String = "quest-3",
    val vrEyeMode: VrEyeMode = VrEyeMode.LEFT,
    val dexVirtualDesktop: Boolean = false,
    val androidShowMore: Boolean = false,
    val history: List<AndroidSessionEntry> = emptyList(),
    val trustedDevices: List<TrustedDevice> = emptyList(),
    val showWhatsNew: Boolean = false,
    val showFeaturesDrawer: Boolean = false,
    val showAdbPinDialog: Boolean = false,
    val fullscreenViewerOpen: Boolean = false,
    val statusNotice: String = ""
)

object TvShellNavigator {
    fun selectDestination(state: TvUiState, dest: TvDestination): TvUiState =
        state.copy(destination = dest)

    fun stepDestination(current: TvDestination, delta: Int): TvDestination {
        val entries = TvDestination.entries
        val idx = Math.floorMod(current.ordinal + delta, entries.size)
        return entries[idx]
    }

    fun applyThemeLive(state: TvUiState, theme: ThemeDocument): TvUiState =
        state.copy(
            activeTheme = theme,
            settings = state.settings.copy(activeThemeId = theme.id)
        )

    fun applyLayoutLive(state: TvUiState, layout: LayoutDocument): TvUiState =
        state.copy(
            activeLayout = layout,
            settings = state.settings.copy(activeLayoutId = layout.id)
        )

    fun highestPriorityOverlay(state: TvUiState): TvOverlayPriority = when {
        state.pendingApproval != null -> TvOverlayPriority.APPROVAL_MODAL
        !state.displayedPin.isNullOrBlank() -> TvOverlayPriority.PIN_OVERLAY
        state.showAdbPinDialog -> TvOverlayPriority.ADB_CODE_PAIR_DIALOG
        state.showWhatsNew -> TvOverlayPriority.WHATS_NEW
        state.showFeaturesDrawer -> TvOverlayPriority.FEATURES_DRAWER
        state.fullscreenViewerOpen -> TvOverlayPriority.FULLSCREEN_VIEWER
        else -> TvOverlayPriority.NONE
    }

    fun sidebarPlacement(layout: LayoutDocument): SidebarPlacement =
        when (layout.sidebar.position.trim().lowercase()) {
            "right" -> SidebarPlacement.RIGHT
            "hidden" -> SidebarPlacement.HIDDEN
            else -> SidebarPlacement.LEFT
        }

    fun visibleHomeSections(layout: LayoutDocument): List<String> =
        layout.sections.filter { it.visible }.map { it.id }
}
