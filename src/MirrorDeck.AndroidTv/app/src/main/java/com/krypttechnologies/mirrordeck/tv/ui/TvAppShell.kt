package com.krypttechnologies.mirrordeck.tv.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.tv.material3.Button
import androidx.tv.material3.ButtonDefaults
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.MaterialTheme
import androidx.tv.material3.Surface
import androidx.tv.material3.SurfaceDefaults
import androidx.tv.material3.Text
import com.krypttechnologies.mirrordeck.tv.BuildConfig
import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.ReceiverLifecycleState
import com.krypttechnologies.mirrordeck.tv.core.AirPlayPinMode
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.core.LayoutDocument
import com.krypttechnologies.mirrordeck.tv.core.QrCodeGenerator
import com.krypttechnologies.mirrordeck.tv.core.QualityPreset
import com.krypttechnologies.mirrordeck.tv.core.ThemeColorMath
import com.krypttechnologies.mirrordeck.tv.core.ThemeDocument
import com.krypttechnologies.mirrordeck.tv.scrcpy.VrEyeMode

interface TvShellActions {
    fun onNavigate(dest: TvDestination)
    fun onUpdateSettings(next: AppSettings)
    fun onSelectTheme(theme: ThemeDocument)
    fun onSelectLayout(layout: LayoutDocument)
    fun onResetCustomization()
    fun onApprovalDecision(allow: Boolean, remember: Boolean)
    fun onToggleAudioOnly(enabled: Boolean)
    fun onGenerateAdbQr()
    fun onDismissAdbQr()
    fun onStartAdbPair(host: String, port: Int, pin: String)
    fun onSelectVrProfile(profileId: String)
    fun onSelectVrEye(eye: VrEyeMode)
    fun onToggleAndroidShowMore()
    fun onOpenWhatsNew(show: Boolean)
    fun onOpenFeaturesDrawer(show: Boolean)
    fun onOpenAdbPinDialog(show: Boolean)
    fun onOpenFullscreenViewer(open: Boolean)
    fun onCheckForUpdatesNow()
    fun onRemoveTrusted(deviceId: String)
    fun onClearHistory()
    fun onStartReceiver()
    fun onStopReceiver()
    fun onToggleDexVirtualDesktop() {}
    fun onConnectAdbDevice(host: String, port: Int, isVr: Boolean, deviceName: String?) {}
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun TvAppShell(
    state: TvUiState,
    customThemes: List<ThemeDocument>,
    customLayouts: List<LayoutDocument>,
    actions: TvShellActions,
    fullscreenContent: @Composable (TvThemeTokens) -> Unit = {},
    gridContent: @Composable (TvThemeTokens) -> Unit = { tokens ->
        TvSectionCard("Multi-Device Video Grid", tokens) {
            Text(
                "Preset: ${state.activeLayout.multiDeviceGrid}. Layout preview only. Live tiles are unavailable in this beta.",
                color = tokens.textMuted,
                fontSize = 15.sp
            )
        }
    },
    fixConnectionContent: @Composable (TvThemeTokens) -> Unit = { tokens ->
        TvSectionCard("TV Fix Connection", tokens) {
            Text(
                "Active transport: ${state.lanState.transport.name} · Discovery: ${state.settings.discoveryBackend.name}",
                color = tokens.text,
                fontSize = 15.sp
            )
            Spacer(Modifier.height(8.dp))
            TvFocusButton(
                label = "Switch Discovery Backend",
                tokens = tokens
            ) {
                val next = if (state.settings.discoveryBackend == DiscoveryBackend.AUTO_NSD) {
                    DiscoveryBackend.MDNSD_FALLBACK
                } else {
                    DiscoveryBackend.AUTO_NSD
                }
                actions.onUpdateSettings(state.settings.copy(discoveryBackend = next))
            }
        }
    }
) {
    val tokens = remember(state.activeTheme) { TvThemeTokens.from(state.activeTheme) }
    val placement = remember(state.activeLayout) { TvShellNavigator.sidebarPlacement(state.activeLayout) }
    val overlay = TvShellNavigator.highestPriorityOverlay(state)

    MaterialTheme(colorScheme = tokens.toTvColorScheme()) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(tokens.background)
        ) {
            if (overlay == TvOverlayPriority.FULLSCREEN_VIEWER) {
                fullscreenContent(tokens)
                return@Box
            }
            Row(
                modifier = Modifier
                    .fillMaxSize()
                    .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL),
                horizontalArrangement = Arrangement.spacedBy(18.dp)
            ) {
                if (placement == SidebarPlacement.LEFT) {
                    TvNavRail(state, tokens, actions)
                }

                Column(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxHeight()
                ) {
                    TvTopHeader(state, tokens, placement == SidebarPlacement.HIDDEN, actions)
                    Spacer(Modifier.height(14.dp))
                    Box(
                        modifier = Modifier
                            .weight(1f)
                            .fillMaxWidth()
                    ) {
                        when (state.destination) {
                            TvDestination.HOME -> TvHomeContent(state, tokens, actions)
                            TvDestination.ANDROID_VR -> TvAndroidVrContent(state, tokens, actions)
                            TvDestination.MULTI_GRID -> gridContent(tokens)
                            TvDestination.CUSTOMIZE -> TvCustomizeContent(state, customThemes, customLayouts, tokens, actions)
                            TvDestination.FIX_CONNECTION -> fixConnectionContent(tokens)
                            TvDestination.SETTINGS_ABOUT -> TvSettingsAboutContent(state, tokens, actions)
                        }
                    }
                }

                if (placement == SidebarPlacement.RIGHT) {
                    TvNavRail(state, tokens, actions)
                }
            }

            when (overlay) {
                TvOverlayPriority.APPROVAL_MODAL -> {
                    val req = state.pendingApproval!!
                    TvModalScrim(tokens, { actions.onApprovalDecision(false, false) }) {
                        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                            Text("Incoming AirPlay Connection", color = tokens.text, fontSize = 24.sp, fontWeight = FontWeight.Bold)
                            Text("${req.name} (${req.model}) wants to mirror to your TV.", color = tokens.textMuted, fontSize = 16.sp)
                            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                                TvFocusButton("Allow Once", tokens) { actions.onApprovalDecision(allow = true, remember = false) }
                                TvFocusButton("Always Allow", tokens) { actions.onApprovalDecision(allow = true, remember = true) }
                                TvFocusButton("Deny", tokens) { actions.onApprovalDecision(allow = false, remember = false) }
                                TvFocusButton("Block Device", tokens, isDanger = true) { actions.onApprovalDecision(allow = false, remember = true) }
                            }
                        }
                    }
                }

                TvOverlayPriority.PIN_OVERLAY -> {
                    TvModalScrim(tokens, { actions.onStopReceiver() }) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("Enter AirPlay Passcode on Sender", color = tokens.textMuted, fontSize = 18.sp)
                            Text(state.displayedPin.orEmpty(), color = tokens.accent, fontSize = 54.sp, fontWeight = FontWeight.Bold)
                            TvFocusButton("Cancel and stop receiver", tokens) { actions.onStopReceiver() }
                        }
                    }
                }

                TvOverlayPriority.ADB_CODE_PAIR_DIALOG -> {
                    TvModalScrim(tokens, { actions.onOpenAdbPinDialog(false) }) {
                        AdbPinPairModal(state, tokens, actions)
                    }
                }

                TvOverlayPriority.WHATS_NEW -> {
                    TvModalScrim(tokens, { actions.onOpenWhatsNew(false) }) {
                        Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                            Text("What's New in Mirror Deck ${BuildConfig.VERSION_NAME}", color = tokens.text, fontSize = 22.sp, fontWeight = FontWeight.Bold)
                            Text("• Fixed AirPlay & WebCast black screen (SPS/PPS splitter + GOP replay + TextureView).", color = tokens.textMuted, fontSize = 15.sp)
                            Text("• Viewer controls moved off TV screen into Companion Web Remote (Fit Remote mode, optional PIN).", color = tokens.textMuted, fontSize = 15.sp)
                            Text("• Added zero-Dev-Options WebCast audio/fallback & local video/camera casting.", color = tokens.textMuted, fontSize = 15.sp)
                            Text("• Wired Android Wireless, Samsung DeX virtual desktop (1920x1080) & 11 VR headset profiles end-to-end.", color = tokens.textMuted, fontSize = 15.sp)
                            TvFocusButton("Close", tokens) { actions.onOpenWhatsNew(false) }
                        }
                    }
                }

                TvOverlayPriority.FEATURES_DRAWER -> {
                    TvModalScrim(tokens, { actions.onOpenFeaturesDrawer(false) }) {
                        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Text("Mirror Deck 1.2.0-beta.3 TV Features", color = tokens.text, fontSize = 22.sp, fontWeight = FontWeight.Bold)
                            Text("AirPlay 4K60 & Audio-Only · Browser/DeX/VR WebCast (Zero Dev Options) · Android Wireless / DeX Virtual Desktop / 11 VR Profiles", color = tokens.textMuted, fontSize = 14.sp)
                            Text("Companion Remote (http://<TV-IP>:8766): Fit UI TV Remote, Scale/Zoom/Rotate/VR Eye Crop, PixelCopy PNG, MediaMuxer MP4 & Clean Feed", color = tokens.textMuted, fontSize = 14.sp)
                            TvFocusButton("Close", tokens) { actions.onOpenFeaturesDrawer(false) }
                        }
                    }
                }

                TvOverlayPriority.FULLSCREEN_VIEWER -> Unit
                TvOverlayPriority.NONE -> Unit
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvNavRail(state: TvUiState, tokens: TvThemeTokens, actions: TvShellActions) {
    Column(
        modifier = Modifier
            .width(210.dp)
            .fillMaxHeight()
            .background(tokens.surface, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .border(tokens.borderWidthDp.dp, tokens.border, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        Text("Mirror Deck", color = tokens.text, fontSize = 20.sp, fontWeight = FontWeight.Bold)
        Text(BuildConfig.VERSION_NAME, color = tokens.textMuted, fontSize = 12.sp)
        Spacer(Modifier.height(6.dp))
        for (dest in TvDestination.entries) {
            val active = dest == state.destination
            TvFocusButton(
                label = dest.navLabel,
                tokens = tokens,
                selected = active,
                modifier = Modifier.fillMaxWidth()
            ) { actions.onNavigate(dest) }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvTopHeader(
    state: TvUiState,
    tokens: TvThemeTokens,
    showCompactNav: Boolean,
    actions: TvShellActions
) {
    val (statusLabel, statusColor) = when (val st = state.receiverState) {
        ReceiverLifecycleState.Off -> "Off" to tokens.textMuted
        ReceiverLifecycleState.Starting -> "Starting…" to tokens.warning
        is ReceiverLifecycleState.Ready -> "Ready · ${st.name}" to tokens.success
        is ReceiverLifecycleState.Connected -> "Connected · ${st.deviceName}" to tokens.accent
        is ReceiverLifecycleState.Error -> "Error · ${st.reason}" to tokens.danger
    }

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .background(tokens.headerBackground, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .border(tokens.borderWidthDp.dp, tokens.border, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .padding(horizontal = 18.dp, vertical = 12.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Column {
            Text(state.destination.title, color = tokens.headerText, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
            if (state.statusNotice.isNotBlank()) {
                Text(state.statusNotice, color = tokens.warning, fontSize = 13.sp)
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
            if (showCompactNav) {
                TvFocusButton("Menu", tokens) {
                    actions.onNavigate(TvShellNavigator.stepDestination(state.destination, 1))
                }
            }
            Surface(
                shape = RoundedCornerShape(999.dp),
                colors = SurfaceDefaults.colors(containerColor = tokens.surfaceAlt)
            ) {
                Text(
                    text = statusLabel,
                    color = statusColor,
                    fontSize = 13.sp,
                    fontWeight = FontWeight.Medium,
                    modifier = Modifier.padding(horizontal = 14.dp, vertical = 6.dp)
                )
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvHomeContent(state: TvUiState, tokens: TvThemeTokens, actions: TvShellActions) {
    val sections = remember(state.activeLayout) { TvShellNavigator.visibleHomeSections(state.activeLayout) }
    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        if ("receivers" in sections || sections.isEmpty()) {
            TvSectionCard("TV Receivers & PC Cast", tokens) {
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
                    TvFocusButton(
                        label = if (state.settings.airPlayEnabled) "AirPlay: ON" else "AirPlay: OFF",
                        tokens = tokens,
                        selected = state.settings.airPlayEnabled
                    ) { actions.onUpdateSettings(state.settings.copy(airPlayEnabled = !state.settings.airPlayEnabled)) }

                    TvFocusButton(
                        label = if (state.settings.airPlayAudioOnlyEnabled) "Audio-Only: ON" else "Audio-Only: OFF",
                        tokens = tokens,
                        selected = state.settings.airPlayAudioOnlyEnabled
                    ) { actions.onToggleAudioOnly(!state.settings.airPlayAudioOnlyEnabled) }

                    TvFocusButton(
                        label = if (state.settings.pcWebRtcEnabled) "PC Browser Cast: ON" else "PC Browser Cast: OFF",
                        tokens = tokens,
                        selected = state.settings.pcWebRtcEnabled
                    ) { actions.onUpdateSettings(state.settings.copy(pcWebRtcEnabled = !state.settings.pcWebRtcEnabled)) }

                    TvFocusButton(
                        label = if (state.settings.companionEnabled) "Companion: ON" else "Companion: OFF",
                        tokens = tokens,
                        selected = state.settings.companionEnabled
                    ) { actions.onUpdateSettings(state.settings.copy(companionEnabled = !state.settings.companionEnabled)) }
                }
                Spacer(Modifier.height(10.dp))
                Text(
                    text = if (state.lanState.connected) {
                        "LAN (${state.lanState.transport.name}): ${state.lanState.ipv4} · TV Name: ${state.settings.receiverName}"
                    } else {
                        "Waiting for Ethernet or Wi-Fi LAN connection..."
                    },
                    color = tokens.textMuted,
                    fontSize = 14.sp
                )
            }
        }

        if (state.pcCastBanner.active || state.companionBanner.active) {
            TvSectionCard("Browser & Companion Quick Connect", tokens) {
                Row(horizontalArrangement = Arrangement.spacedBy(18.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (state.companionBanner.active) {
                        val qr = remember(state.companionBanner.url) {
                            runCatching { QrCodeGenerator.encode(state.companionBanner.url) }.getOrNull()
                        }
                        if (qr != null) QrCodeCard(qr, Modifier.size(120.dp))
                        Column {
                            Text("Companion Remote (Controls TV, Fit/Zoom, DeX & Media)", color = tokens.textMuted, fontSize = 14.sp)
                            Text("Open: ${state.companionBanner.url}", color = tokens.text, fontSize = 16.sp, fontWeight = FontWeight.Medium)
                            val pinText = if (state.settings.companionRequirePin && state.companionBanner.pin.isNotBlank()) {
                                "PIN: ${state.companionBanner.pin}"
                            } else {
                                "PIN: Off (Open on Local Wi-Fi)"
                            }
                            Text(pinText, color = tokens.accent, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                    if (state.pcCastBanner.active) {
                        Column {
                            Text("Instant LAN WebCast (No Dev Options)", color = tokens.textMuted, fontSize = 14.sp)
                            Text(state.pcCastBanner.url, color = tokens.text, fontSize = 15.sp, fontWeight = FontWeight.Medium)
                            val castPinText = if (state.settings.pcCastRequirePin && state.pcCastBanner.pin.isNotBlank()) {
                                "PIN: ${state.pcCastBanner.pin}"
                            } else {
                                "PIN: Off (PC / DeX / VR Browser)"
                            }
                            Text(castPinText, color = tokens.success, fontSize = 17.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }
        }

        if (state.nowPlaying.active) {
            TvSectionCard("Now Playing (AirPlay Audio)", tokens) {
                Text(state.nowPlaying.title.ifBlank { "AirPlay Audio Stream" }, color = tokens.text, fontSize = 18.sp, fontWeight = FontWeight.Bold)
                Text(
                    listOf(state.nowPlaying.artist, state.nowPlaying.album).filter { it.isNotBlank() }.joinToString(" · "),
                    color = tokens.textMuted,
                    fontSize = 14.sp
                )
            }
        }

        if ("quickActions" in sections || sections.isEmpty()) {
            TvSectionCard("Quick Actions", tokens) {
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    TvFocusButton("Start / Refresh", tokens) { actions.onStartReceiver() }
                    TvFocusButton("Stop All", tokens, isDanger = true) { actions.onStopReceiver() }
                    TvFocusButton("Open Viewer", tokens) { actions.onOpenFullscreenViewer(true) }
                    TvFocusButton("Multi-Grid", tokens) { actions.onNavigate(TvDestination.MULTI_GRID) }
                    TvFocusButton("Fix Connection", tokens) { actions.onNavigate(TvDestination.FIX_CONNECTION) }
                }
            }
        }

        if ("recentDevices" in sections) {
            TvSectionCard("Recent Devices", tokens) {
                if (state.history.isEmpty()) {
                    Text("No recorded sessions yet.", color = tokens.textMuted, fontSize = 14.sp)
                } else {
                    state.history.take(5).forEach { entry ->
                        Text("• ${entry.deviceName ?: "Device"} (${entry.method})", color = tokens.textMuted, fontSize = 14.sp)
                    }
                }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvAndroidVrContent(state: TvUiState, tokens: TvThemeTokens, actions: TvShellActions) {
    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        TvSectionCard("1. Instant Cast (No Developer Options Needed)", tokens) {
            if (state.pcCastBanner.active) {
                val qr = remember(state.pcCastBanner.url) {
                    runCatching { QrCodeGenerator.encode(state.pcCastBanner.url) }.getOrNull()
                }
                Row(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (qr != null) QrCodeCard(qr, Modifier.size(110.dp))
                    Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                        Text("Open ${state.pcCastBanner.url} in Chrome/Edge, Samsung DeX browser, or Meta Quest Browser.", color = tokens.text, fontSize = 15.sp)
                        Text(
                            if (state.settings.pcCastRequirePin && state.pcCastBanner.pin.isNotBlank()) "PIN: ${state.pcCastBanner.pin}"
                            else "Zero-PIN LAN WebCast ready · Supports screen share + audio + local video files",
                            color = tokens.success,
                            fontSize = 13.sp
                        )
                    }
                }
            } else {
                Text("Turn ON 'PC Browser Cast' on Home to cast from Samsung DeX / PC / VR browsers without Developer Options.", color = tokens.textMuted, fontSize = 14.sp)
            }
            Spacer(Modifier.height(6.dp))
            Text(
                "Tip: On Meta Quest, you can also use Quest Quick Settings → Cast → Built-in TV Chromecast. Android 14 prevents third-party apps from acting as a Wi-Fi Direct Miracast Smart View sink without system signatures.",
                color = tokens.textMuted,
                fontSize = 12.sp
            )
        }

        TvSectionCard("2. Android, Samsung DeX & VR Wireless (ADB / scrcpy)", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp), verticalAlignment = Alignment.CenterVertically) {
                TvFocusButton(
                    label = if (state.adbQrSession == null) "Pair via QR Code" else "Hide Pairing QR",
                    tokens = tokens
                ) {
                    if (state.adbQrSession == null) actions.onGenerateAdbQr() else actions.onDismissAdbQr()
                }
                TvFocusButton("Pair with 6-Digit Code", tokens) { actions.onOpenAdbPinDialog(true) }
                TvFocusButton(
                    label = if (state.dexVirtualDesktop) "DeX / Virtual Desktop: ON" else "DeX / Virtual Desktop: OFF",
                    tokens = tokens,
                    selected = state.dexVirtualDesktop
                ) { actions.onToggleDexVirtualDesktop() }
            }
            state.adbQrSession?.let { session ->
                Spacer(Modifier.height(12.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(16.dp), verticalAlignment = Alignment.CenterVertically) {
                    QrCodeCard(session.qrMatrix, Modifier.size(150.dp))
                    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                        Text("Scan in Android Developer Options → Wireless Debugging → Pair with QR code", color = tokens.text, fontSize = 15.sp)
                        Text("Service: ${session.serviceName}", color = tokens.textMuted, fontSize = 13.sp)
                    }
                }
            }
            if (state.discoveredAdb.isNotEmpty()) {
                Spacer(Modifier.height(10.dp))
                Text("Discovered LAN Targets (${state.discoveredAdb.size}) — Select to Mirror:", color = tokens.text, fontSize = 14.sp)
                Spacer(Modifier.height(6.dp))
                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    state.discoveredAdb.take(6).forEach { svc ->
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                            TvFocusButton("Mirror Phone/DeX: ${svc.serviceName}", tokens) {
                                actions.onConnectAdbDevice(svc.host, svc.port, isVr = false, deviceName = svc.serviceName)
                            }
                            TvFocusButton("Mirror VR", tokens) {
                                actions.onConnectAdbDevice(svc.host, svc.port, isVr = true, deviceName = svc.serviceName)
                            }
                        }
                    }
                }
            } else {
                Spacer(Modifier.height(8.dp))
                Text("No Wireless Debugging targets found yet — or connect from the Companion Web Remote by IP.", color = tokens.textMuted, fontSize = 13.sp)
            }
        }

        TvSectionCard("VR Deck Profiles (${state.vrProfiles.size} Headsets)", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (eye in VrEyeMode.entries) {
                    TvFocusButton("Eye: ${eye.name}", tokens, selected = state.vrEyeMode == eye) {
                        actions.onSelectVrEye(eye)
                    }
                }
            }
            Spacer(Modifier.height(10.dp))
            Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                state.vrProfiles.chunked(4).forEach { rowProfiles ->
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        rowProfiles.forEach { p ->
                            TvFocusButton(p.label, tokens, selected = state.selectedVrProfileId == p.id) {
                                actions.onSelectVrProfile(p.id)
                            }
                        }
                    }
                }
            }
        }

        TvSectionCard("Android Cast Options", tokens) {
            TvFocusButton(
                label = if (state.androidShowMore) "Hide Advanced Options" else "Show More Options",
                tokens = tokens
            ) { actions.onToggleAndroidShowMore() }
            if (state.androidShowMore) {
                Spacer(Modifier.height(10.dp))
                Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                    TvFocusButton(
                        "Turn Screen Off: ${state.settings.androidTurnScreenOff}",
                        tokens,
                        selected = state.settings.androidTurnScreenOff
                    ) { actions.onUpdateSettings(state.settings.copy(androidTurnScreenOff = !state.settings.androidTurnScreenOff)) }

                    TvFocusButton(
                        "Stay Awake: ${state.settings.androidStayAwake}",
                        tokens,
                        selected = state.settings.androidStayAwake
                    ) { actions.onUpdateSettings(state.settings.copy(androidStayAwake = !state.settings.androidStayAwake)) }

                    TvFocusButton(
                        "Clipboard Sync: ${state.settings.androidClipboardSync}",
                        tokens,
                        selected = state.settings.androidClipboardSync
                    ) { actions.onUpdateSettings(state.settings.copy(androidClipboardSync = !state.settings.androidClipboardSync)) }

                    TvFocusButton(
                        "KeyMap (Fair-Play Warning): ${state.settings.keyMappingEnabled}",
                        tokens,
                        selected = state.settings.keyMappingEnabled
                    ) { actions.onUpdateSettings(state.settings.copy(keyMappingEnabled = !state.settings.keyMappingEnabled)) }
                }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvCustomizeContent(
    state: TvUiState,
    customThemes: List<ThemeDocument>,
    customLayouts: List<LayoutDocument>,
    tokens: TvThemeTokens,
    actions: TvShellActions
) {
    val allThemes = CustomizePresets.builtInThemes + customThemes
    val allLayouts = CustomizePresets.builtInLayouts + customLayouts
    val warnings = remember(state.activeTheme) { ThemeColorMath.computeContrastWarnings(state.activeTheme) }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        TvSectionCard("Themes (Live Switch — Receivers Stay Active)", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                allThemes.forEach { t ->
                    TvFocusButton(t.name, tokens, selected = t.id == state.activeTheme.id) {
                        actions.onSelectTheme(t)
                    }
                }
            }
            Spacer(Modifier.height(8.dp))
            Text(
                text = if (warnings.isEmpty()) "WCAG AA Contrast: Pass" else warnings.joinToString(" "),
                color = if (warnings.isEmpty()) tokens.success else tokens.warning,
                fontSize = 13.sp
            )
        }

        TvSectionCard("Layouts", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                allLayouts.forEach { l ->
                    TvFocusButton(l.name, tokens, selected = l.id == state.activeLayout.id) {
                        actions.onSelectLayout(l)
                    }
                }
            }
        }

        TvSectionCard("Companion Import & Reset", tokens) {
            Text(
                "Upload custom Theme JSON or Layout JSON exported from Desktop 1.2 via the Companion Web UI (http://<TV-IP>:8766).",
                color = tokens.textMuted,
                fontSize = 14.sp
            )
            Spacer(Modifier.height(8.dp))
            TvFocusButton("Reset to Default Theme & Layout", tokens) { actions.onResetCustomization() }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun TvSettingsAboutContent(state: TvUiState, tokens: TvThemeTokens, actions: TvShellActions) {
    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        TvSectionCard("Video & Audio Quality", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (preset in QualityPreset.entries) {
                    TvFocusButton(preset.name, tokens, selected = state.settings.preset == preset) {
                        actions.onUpdateSettings(state.settings.applyPreset(preset))
                    }
                }
            }
            Spacer(Modifier.height(8.dp))
            Text(
                "Current Cap: ${state.settings.maxWidth}x${state.settings.maxHeight}@${state.settings.maxFps} · H.265: ${state.settings.allowH265} · Audio Buffer: ${state.settings.airPlayAudioBufferMs} ms",
                color = tokens.textMuted,
                fontSize = 14.sp
            )
        }

        TvSectionCard("Access Control & Privacy", tokens) {
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                for (pinMode in AirPlayPinMode.entries) {
                    TvFocusButton(pinMode.name, tokens, selected = state.settings.accessPolicy.pinMode == pinMode) {
                        actions.onUpdateSettings(
                            state.settings.copy(accessPolicy = state.settings.accessPolicy.copy(pinMode = pinMode))
                        )
                    }
                }
            }
            Spacer(Modifier.height(8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                TvFocusButton("Companion PIN: ${if (state.settings.companionRequirePin) "ON" else "OFF"}", tokens, selected = state.settings.companionRequirePin) {
                    actions.onUpdateSettings(state.settings.copy(companionRequirePin = !state.settings.companionRequirePin))
                }
                TvFocusButton("WebCast PIN: ${if (state.settings.pcCastRequirePin) "ON" else "OFF"}", tokens, selected = state.settings.pcCastRequirePin) {
                    actions.onUpdateSettings(state.settings.copy(pcCastRequirePin = !state.settings.pcCastRequirePin))
                }
                TvFocusButton("Keep Awake: ${state.settings.keepAwake}", tokens, selected = state.settings.keepAwake) {
                    actions.onUpdateSettings(state.settings.copy(keepAwake = !state.settings.keepAwake))
                }
            }
            Spacer(Modifier.height(8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                TvFocusButton("Boot Autostart: ${state.settings.startOnBoot}", tokens, selected = state.settings.startOnBoot) {
                    actions.onUpdateSettings(state.settings.copy(startOnBoot = !state.settings.startOnBoot))
                }
                TvFocusButton("Updates Opt-In: ${state.settings.autoCheckUpdates}", tokens, selected = state.settings.autoCheckUpdates) {
                    actions.onUpdateSettings(state.settings.copy(autoCheckUpdates = !state.settings.autoCheckUpdates, updateCheckPrompted = true))
                }
                TvFocusButton("Chroma: ${state.settings.cleanFeedChroma.name}", tokens) {
                    val values = CleanFeedChroma.entries
                    val next = values[(state.settings.cleanFeedChroma.ordinal + 1) % values.size]
                    actions.onUpdateSettings(state.settings.copy(cleanFeedChroma = next))
                }
            }
        }

        TvSectionCard("About Mirror Deck TV", tokens) {
            Text(
                "Version ${BuildConfig.VERSION_NAME} (code ${BuildConfig.VERSION_CODE}) · Native ABI: ${NativeBridge.abi()} · GPL-3.0",
                color = tokens.textMuted,
                fontSize = 14.sp
            )
            Spacer(Modifier.height(8.dp))
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                TvFocusButton("Check Updates (Opt-In)", tokens) { actions.onCheckForUpdatesNow() }
                TvFocusButton("What's New", tokens) { actions.onOpenWhatsNew(true) }
                TvFocusButton("Features Drawer", tokens) { actions.onOpenFeaturesDrawer(true) }
                TvFocusButton("Clear History", tokens) { actions.onClearHistory() }
            }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
private fun AdbPinPairModal(state: TvUiState, tokens: TvThemeTokens, actions: TvShellActions) {
    var selectedIdx by remember { mutableStateOf(0) }
    var digits by remember { mutableStateOf("") }
    val candidates = state.discoveredAdb

    Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Text("Pair Android Device via 6-Digit Code", color = tokens.text, fontSize = 20.sp, fontWeight = FontWeight.Bold)
        if (candidates.isEmpty()) {
            Text("Enable Developer Options → Wireless Debugging → Pair device with pairing code on your phone.", color = tokens.textMuted, fontSize = 14.sp)
        } else {
            val target = candidates[selectedIdx.coerceIn(0, candidates.lastIndex)]
            Text("Target: ${target.serviceName} (port ${target.port})", color = tokens.accent, fontSize = 15.sp)
            if (candidates.size > 1) {
                TvFocusButton("Next Target", tokens) { selectedIdx = (selectedIdx + 1) % candidates.size }
            }
        }
        Text("Code: ${digits.padEnd(6, '•')}", color = tokens.text, fontSize = 28.sp, fontWeight = FontWeight.Bold)
        Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
            for (d in 0..9) {
                TvFocusButton(d.toString(), tokens) {
                    if (digits.length < 6) digits += d.toString()
                }
            }
        }
        Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            TvFocusButton("Backspace", tokens) { if (digits.isNotEmpty()) digits = digits.dropLast(1) }
            TvFocusButton("Pair Now", tokens, selected = digits.length == 6) {
                val target = candidates.getOrNull(selectedIdx)
                if (target != null && digits.length == 6) {
                    actions.onStartAdbPair(target.host, target.port, digits)
                    actions.onOpenAdbPinDialog(false)
                }
            }
            TvFocusButton("Cancel", tokens) { actions.onOpenAdbPinDialog(false) }
        }
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
internal fun TvSectionCard(
    title: String,
    tokens: TvThemeTokens,
    content: @Composable () -> Unit
) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .background(tokens.surface, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .border(tokens.borderWidthDp.dp, tokens.border, RoundedCornerShape(tokens.cornerRadiusDp.dp))
            .padding(16.dp)
    ) {
        Text(title, color = tokens.text, fontSize = 17.sp, fontWeight = FontWeight.SemiBold)
        Spacer(Modifier.height(10.dp))
        content()
    }
}

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
internal fun TvFocusButton(
    label: String,
    tokens: TvThemeTokens,
    modifier: Modifier = Modifier,
    selected: Boolean = false,
    isDanger: Boolean = false,
    onClick: () -> Unit
) {
    var focused by remember { mutableStateOf(false) }
    val bg = when {
        isDanger -> tokens.danger.copy(alpha = 0.25f)
        selected -> tokens.selected
        else -> tokens.surfaceAlt
    }
    val borderColor = when {
        focused -> tokens.accent
        selected -> tokens.accent.copy(alpha = 0.7f)
        else -> tokens.border
    }
    val borderWidth = if (focused) TvSafeArea.FOCUS_BORDER_WIDTH else tokens.borderWidthDp.dp

    Button(
        onClick = onClick,
        modifier = modifier.onFocusChanged { focused = it.isFocused },
        shape = ButtonDefaults.shape(shape = RoundedCornerShape(8.dp)),
        colors = ButtonDefaults.colors(
            containerColor = bg,
            contentColor = tokens.text,
            focusedContainerColor = tokens.accent.copy(alpha = 0.22f),
            focusedContentColor = tokens.text
        ),
        border = ButtonDefaults.border(
            border = androidx.tv.material3.Border(BorderStroke(borderWidth, borderColor)),
            focusedBorder = androidx.tv.material3.Border(BorderStroke(TvSafeArea.FOCUS_BORDER_WIDTH, tokens.accent))
        )
    ) {
        Text(label, fontSize = 14.sp, maxLines = 1)
    }
}

@Composable
private fun TvModalScrim(
    tokens: TvThemeTokens,
    dismiss: () -> Unit,
    content: @Composable () -> Unit
) {
    androidx.compose.ui.window.Dialog(
        onDismissRequest = dismiss,
        properties = androidx.compose.ui.window.DialogProperties(
            usePlatformDefaultWidth = false, dismissOnClickOutside = false
        )
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(tokens.scrim)
                .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL),
            contentAlignment = Alignment.Center
        ) {
            Box(
                modifier = Modifier
                    .width(680.dp)
                    .background(tokens.surface, RoundedCornerShape(16.dp))
                    .border(2.dp, tokens.accent, RoundedCornerShape(16.dp))
                    .padding(24.dp)
            ) {
                content()
            }
        }
    }
}
