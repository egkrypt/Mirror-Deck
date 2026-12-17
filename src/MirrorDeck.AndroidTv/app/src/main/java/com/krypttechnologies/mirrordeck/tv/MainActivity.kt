package com.krypttechnologies.mirrordeck.tv

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.runtime.LaunchedEffect
import androidx.lifecycle.lifecycleScope
import com.krypttechnologies.mirrordeck.tv.adb.AdbServiceKind
import com.krypttechnologies.mirrordeck.tv.adb.AdbKeyManager
import com.krypttechnologies.mirrordeck.tv.adb.AdbMdnsDiscovery
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairing
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairingResult
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CustomizeStore
import com.krypttechnologies.mirrordeck.tv.core.HotkeyRegistry
import com.krypttechnologies.mirrordeck.tv.core.LayoutDocument
import com.krypttechnologies.mirrordeck.tv.core.SettingsStore
import com.krypttechnologies.mirrordeck.tv.core.ThemeDocument
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import com.krypttechnologies.mirrordeck.tv.core.VrProfileCatalog
import com.krypttechnologies.mirrordeck.tv.grid.MultiDeviceGridController
import com.krypttechnologies.mirrordeck.tv.media.DisplayCapabilityProbe
import com.krypttechnologies.mirrordeck.tv.media.KeepAwakeController
import com.krypttechnologies.mirrordeck.tv.network.NetworkMonitor
import com.krypttechnologies.mirrordeck.tv.scrcpy.VrEyeMode
import com.krypttechnologies.mirrordeck.tv.ui.FixConnectionScreen
import com.krypttechnologies.mirrordeck.tv.ui.FullscreenViewerScreen
import com.krypttechnologies.mirrordeck.tv.ui.MultiDeviceGridScreen
import com.krypttechnologies.mirrordeck.tv.updates.GitHubUpdateChecker
import com.krypttechnologies.mirrordeck.tv.updates.UpdateCheckResult
import com.krypttechnologies.mirrordeck.tv.ui.TvAppShell
import com.krypttechnologies.mirrordeck.tv.ui.TvDestination
import com.krypttechnologies.mirrordeck.tv.ui.TvShellActions
import com.krypttechnologies.mirrordeck.tv.ui.TvShellNavigator
import com.krypttechnologies.mirrordeck.tv.ui.TvUiState
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

class MainActivity : ComponentActivity() {
    private lateinit var networkMonitor: NetworkMonitor
    private lateinit var adbDiscovery: AdbMdnsDiscovery

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val settingsStore = SettingsStore(filesDir)
        val trustStore = TrustStore(filesDir)
        val customizeStore = CustomizeStore(filesDir)
        val historyStore = AndroidSessionHistory(filesDir)
        val vrProfiles = VrProfileCatalog.loadFromAssets(assets)
        val gridController = MultiDeviceGridController().apply {
            val decoders = DisplayCapabilityProbe.probeDecoders()
            setMaxHardwareInstances(decoders.maxVideoInstances)
        }
        networkMonitor = NetworkMonitor(this).also { it.start() }
        adbDiscovery = AdbMdnsDiscovery(this).also { it.start() }

        val initialSettings = settingsStore.load()
        val initialTheme = customizeStore.resolveActiveTheme(initialSettings.activeThemeId).theme
        val initialLayout = customizeStore.resolveActiveLayout(initialSettings.activeLayoutId).layout

        if (initialSettings.airPlayEnabled || initialSettings.airPlayAudioOnlyEnabled ||
            initialSettings.pcWebRtcEnabled || initialSettings.companionEnabled
        ) {
            ReceiverController.startService(this)
        }

        setContent {
            val rxState by ReceiverController.state.collectAsState()
            val lanState by networkMonitor.state.collectAsState()
            val pcBanner by ReceiverController.pcCastBanner.collectAsState()
            val compBanner by ReceiverController.companionBanner.collectAsState()
            val approval by ReceiverController.pendingApproval.collectAsState()
            val pin by ReceiverController.displayedPin.collectAsState()
            val nowPlaying by ReceiverController.nowPlaying.collectAsState()
            val videoStats by ReceiverController.videoStats.collectAsState()
            val fullscreenOpen by ReceiverController.fullscreenOpen.collectAsState()
            val serviceDest by ReceiverController.activeDestination.collectAsState()
            val localAdb by adbDiscovery.services.collectAsState()
            val serviceAdb by ReceiverController.discoveredAdb.collectAsState()
            val discoveredAdb = if (serviceAdb.isNotEmpty()) serviceAdb else localAdb

            var uiState by remember {
                mutableStateOf(
                    TvUiState(
                        settings = initialSettings,
                        activeTheme = initialTheme,
                        activeLayout = initialLayout,
                        vrProfiles = vrProfiles,
                        selectedVrProfileId = vrProfiles.firstOrNull()?.id ?: "quest-3",
                        history = historyStore.read(),
                        trustedDevices = trustStore.getAll()
                    )
                )
            }

            LaunchedEffect(serviceDest) {
                uiState = uiState.copy(destination = serviceDest)
            }
            LaunchedEffect(approval) {
                if (approval != null) {
                    kotlinx.coroutines.delay(30_000)
                    if (ReceiverController.pendingApproval.value === approval) ReceiverController.updateApproval(null)
                }
            }
            val merged = uiState.copy(
                receiverState = rxState,
                lanState = lanState,
                pcCastBanner = pcBanner,
                companionBanner = compBanner,
                pendingApproval = approval,
                displayedPin = pin,
                nowPlaying = nowPlaying,
                discoveredAdb = discoveredAdb,
                fullscreenViewerOpen = fullscreenOpen
            )
            KeepAwakeController.updateWindowFlag(
                this@MainActivity,
                hasActiveSession = rxState is ReceiverLifecycleState.Connected,
                keepAwakeSetting = merged.settings.keepAwake
            )

            val actions = remember {
                object : TvShellActions {
                    override fun onNavigate(dest: TvDestination) {
                        ReceiverController.setDestination(dest)
                        uiState = TvShellNavigator.selectDestination(uiState, dest)
                    }

                    override fun onUpdateSettings(next: AppSettings) {
                        val normalized = next.normalized()
                        settingsStore.save(normalized)
                        uiState = uiState.copy(settings = normalized)
                        ReceiverController.syncSettings(this@MainActivity)
                    }

                    override fun onSelectTheme(theme: ThemeDocument) {
                        val nextSettings = uiState.settings.copy(activeThemeId = theme.id)
                        settingsStore.save(nextSettings)
                        uiState = TvShellNavigator.applyThemeLive(uiState, theme)
                    }

                    override fun onSelectLayout(layout: LayoutDocument) {
                        val nextSettings = uiState.settings.copy(activeLayoutId = layout.id)
                        settingsStore.save(nextSettings)
                        uiState = TvShellNavigator.applyLayoutLive(uiState, layout)
                    }

                    override fun onResetCustomization() {
                        val defTheme = customizeStore.resolveActiveTheme("default").theme
                        val defLayout = customizeStore.resolveActiveLayout("default").layout
                        val next = uiState.settings.copy(activeThemeId = defTheme.id, activeLayoutId = defLayout.id)
                        settingsStore.save(next)
                        uiState = uiState.copy(settings = next, activeTheme = defTheme, activeLayout = defLayout)
                    }

                    override fun onApprovalDecision(allow: Boolean, remember: Boolean) {
                        ReceiverController.approveCurrent(allow, remember, trustStore)
                        uiState = uiState.copy(trustedDevices = trustStore.getAll())
                    }

                    override fun onToggleAudioOnly(enabled: Boolean) {
                        onUpdateSettings(uiState.settings.copy(airPlayAudioOnlyEnabled = enabled))
                    }

                    override fun onGenerateAdbQr() {
                        uiState = uiState.copy(adbQrSession = AdbPairing.generateQrSession())
                    }

                    override fun onDismissAdbQr() {
                        uiState = uiState.copy(adbQrSession = null)
                    }

                    override fun onStartAdbPair(host: String, port: Int, pinCode: String) {
                        lifecycleScope.launch(Dispatchers.IO) {
                            val res = AdbPairing.pairOverNetwork(host, port, pinCode, AdbKeyManager(trustStore))
                            val msg = when (res) {
                                is AdbPairingResult.Success -> "Paired with ${res.peerGuidOrInfo}"
                                is AdbPairingResult.Failed -> res.reason
                            }
                            uiState = uiState.copy(statusNotice = msg)
                        }
                    }

                    override fun onSelectVrProfile(profileId: String) {
                        uiState = uiState.copy(selectedVrProfileId = profileId)
                    }

                    override fun onSelectVrEye(eye: VrEyeMode) {
                        uiState = uiState.copy(vrEyeMode = eye)
                    }

                    override fun onToggleAndroidShowMore() {
                        uiState = uiState.copy(androidShowMore = !uiState.androidShowMore)
                    }

                    override fun onOpenWhatsNew(show: Boolean) {
                        uiState = uiState.copy(showWhatsNew = show)
                    }

                    override fun onOpenFeaturesDrawer(show: Boolean) {
                        uiState = uiState.copy(showFeaturesDrawer = show)
                    }

                    override fun onOpenAdbPinDialog(show: Boolean) {
                        uiState = uiState.copy(showAdbPinDialog = show)
                    }

                    override fun onOpenFullscreenViewer(open: Boolean) {
                        ReceiverController.setFullscreenOpen(open)
                        uiState = uiState.copy(fullscreenViewerOpen = open)
                    }

                    override fun onToggleDexVirtualDesktop() {
                        uiState = uiState.copy(dexVirtualDesktop = !uiState.dexVirtualDesktop)
                    }

                    override fun onConnectAdbDevice(host: String, port: Int, isVr: Boolean, deviceName: String?) {
                        lifecycleScope.launch(Dispatchers.IO) {
                            val res = ReceiverController.connectAndroidOrVr(
                                host = host,
                                port = port,
                                isVr = isVr,
                                vrProfileId = uiState.selectedVrProfileId,
                                vrEyeMode = uiState.vrEyeMode.name,
                                displayMode = if (uiState.dexVirtualDesktop) "dex_virtual" else "default",
                                deviceName = deviceName
                            )
                            uiState = uiState.copy(statusNotice = res.message)
                        }
                    }

                    override fun onCheckForUpdatesNow() {
                        lifecycleScope.launch(Dispatchers.IO) {
                            val res = GitHubUpdateChecker.check(
                                currentVersion = BuildConfig.VERSION_NAME,
                                optInEnabled = uiState.settings.autoCheckUpdates,
                                manualConsentClick = true
                            )
                            val msg = when (res) {
                                UpdateCheckResult.Disabled -> "Update check disabled."
                                is UpdateCheckResult.UpToDate -> "Up to date (${res.currentVersion})."
                                is UpdateCheckResult.UpdateAvailable -> "Update available: ${res.tagName}"
                                is UpdateCheckResult.Error -> "Update check error: ${res.reason}"
                            }
                            uiState = uiState.copy(statusNotice = msg)
                        }
                    }

                    override fun onRemoveTrusted(deviceId: String) {
                        trustStore.remove(deviceId)
                        uiState = uiState.copy(trustedDevices = trustStore.getAll())
                    }

                    override fun onClearHistory() {
                        historyStore.clear()
                        uiState = uiState.copy(history = emptyList())
                    }

                    override fun onStartReceiver() {
                        ReceiverController.startService(this@MainActivity)
                    }

                    override fun onStopReceiver() {
                        ReceiverController.stopService(this@MainActivity)
                    }
                }
            }

            val hotkeyRegistry = remember(merged.settings.hotkeys) { HotkeyRegistry(merged.settings.hotkeys) }
            val activeDeviceName = when (val st = rxState) {
                is ReceiverLifecycleState.Connected -> st.deviceName
                else -> merged.settings.receiverName
            }

            TvAppShell(
                state = merged,
                customThemes = customizeStore.listCustomThemes(),
                customLayouts = customizeStore.listCustomLayouts(),
                actions = actions,
                fullscreenContent = { tokens ->
                    FullscreenViewerScreen(
                        deviceName = activeDeviceName,
                        companionUrl = compBanner.url,
                        videoDecoder = ReceiverController.videoDecoder,
                        stats = videoStats,
                        tokens = tokens,
                        initialChroma = merged.settings.cleanFeedChroma,
                        hotkeyRegistry = hotkeyRegistry,
                        onMuteChanged = { muted -> ReceiverController.audioEngine.setUserVolume(1f, muted) },
                        onDisconnect = {
                            ReceiverController.disconnectAndroidOrVr()
                            NativeBridge.disconnectAirPlayClient()
                            actions.onOpenFullscreenViewer(false)
                        },
                        onCloseViewer = { actions.onOpenFullscreenViewer(false) }
                    )
                },
                gridContent = { tokens ->
                    MultiDeviceGridScreen(
                        controller = gridController,
                        tokens = tokens,
                        onExpandTile = { actions.onOpenFullscreenViewer(true) }
                    )
                },
                fixConnectionContent = { tokens ->
                    FixConnectionScreen(
                        settings = merged.settings,
                        networkMonitor = networkMonitor,
                        tokens = tokens,
                        onUpdateSettings = actions::onUpdateSettings
                    )
                }
            )
        }
    }

    override fun onDestroy() {
        runCatching { adbDiscovery.stop() }
        runCatching { networkMonitor.stop() }
        super.onDestroy()
    }
}
