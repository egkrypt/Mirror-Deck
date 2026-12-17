package com.krypttechnologies.mirrordeck.tv

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import android.util.Base64
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import com.krypttechnologies.mirrordeck.tv.adb.AdbClient
import com.krypttechnologies.mirrordeck.tv.adb.AdbKeyManager
import com.krypttechnologies.mirrordeck.tv.adb.AdbMdnsDiscovery
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairing
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairingResult
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionEntry
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.adb.DiscoveredAdbService
import com.krypttechnologies.mirrordeck.tv.adb.TcpAdbTransport
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayDiscoveryPublisher
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeCallbacks
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeConfig
import com.krypttechnologies.mirrordeck.tv.airplay.DiscoveryStatus
import com.krypttechnologies.mirrordeck.tv.airplay.KeyStorageBridge
import com.krypttechnologies.mirrordeck.tv.companion.CompanionAdbTargetDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionApprovalDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionAuth
import com.krypttechnologies.mirrordeck.tv.companion.CompanionAuthInfoDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionDiagItemDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionDiagnosticsDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionHttpServer
import com.krypttechnologies.mirrordeck.tv.companion.CompanionResult
import com.krypttechnologies.mirrordeck.tv.companion.CompanionStatusDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionVideoStatsDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionViewerDto
import com.krypttechnologies.mirrordeck.tv.companion.CompanionVrProfileDto
import com.krypttechnologies.mirrordeck.tv.companion.DefaultCompanionHostBridge
import com.krypttechnologies.mirrordeck.tv.core.AccessDecision
import com.krypttechnologies.mirrordeck.tv.core.AccessPolicy
import com.krypttechnologies.mirrordeck.tv.core.AirPlayPinMode
import com.krypttechnologies.mirrordeck.tv.core.AppLog
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.CustomizeStore
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.core.ReceiverMode
import com.krypttechnologies.mirrordeck.tv.core.ScaleMode
import com.krypttechnologies.mirrordeck.tv.core.SessionKind
import com.krypttechnologies.mirrordeck.tv.core.SessionManager
import com.krypttechnologies.mirrordeck.tv.core.SettingsStore
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import com.krypttechnologies.mirrordeck.tv.core.VrHeadsetProfile
import com.krypttechnologies.mirrordeck.tv.core.VrProfileCatalog
import com.krypttechnologies.mirrordeck.tv.diagnostics.AndroidDiagnosticsProbe
import com.krypttechnologies.mirrordeck.tv.diagnostics.TvConnectionDiagnostics
import com.krypttechnologies.mirrordeck.tv.media.AirPlayAudioEngine
import com.krypttechnologies.mirrordeck.tv.media.DisplayCapabilityProbe
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import com.krypttechnologies.mirrordeck.tv.media.NowPlayingState
import com.krypttechnologies.mirrordeck.tv.media.VideoCodecKind
import com.krypttechnologies.mirrordeck.tv.media.VideoDecoderStats
import com.krypttechnologies.mirrordeck.tv.network.LanState
import com.krypttechnologies.mirrordeck.tv.network.NetworkMonitor
import com.krypttechnologies.mirrordeck.tv.pccast.DecoderPcCastSink
import com.krypttechnologies.mirrordeck.tv.pccast.DirectLanStreamServer
import com.krypttechnologies.mirrordeck.tv.pccast.LocalTlsIdentity
import com.krypttechnologies.mirrordeck.tv.pccast.PcBrowserCastServer
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyClientSession
import com.krypttechnologies.mirrordeck.tv.scrcpy.ScrcpyLaunchConfig
import com.krypttechnologies.mirrordeck.tv.scrcpy.VrEyeMode
import com.krypttechnologies.mirrordeck.tv.ui.TvDestination
import com.krypttechnologies.mirrordeck.tv.viewer.ViewerTransformState
import com.krypttechnologies.mirrordeck.tv.viewer.VrCropMode
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.asCoroutineDispatcher
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

sealed class ReceiverLifecycleState {
    data object Off : ReceiverLifecycleState()
    data object Starting : ReceiverLifecycleState()
    data class Ready(val name: String, val lanIpv4: String, val port: Int, val audioOnly: Boolean) : ReceiverLifecycleState()
    data class Connected(val deviceName: String, val audioOnly: Boolean) : ReceiverLifecycleState()
    data class Error(val reason: String) : ReceiverLifecycleState()
}

data class PendingApprovalRequest(
    val deviceId: String,
    val model: String,
    val name: String
)

data class EndpointBannerState(
    val active: Boolean = false,
    val url: String = "",
    val pin: String = "",
    val fingerprintSha256: String = ""
)

interface ViewerToolCallbacks {
    fun onScreenshot()
    fun onToggleRecord()
    fun onMuteChanged(muted: Boolean)
    fun onDisconnect()
    fun onCloseViewer()
}

interface ReceiverServiceBridge {
    fun applyRemoteAction(action: String, value: String?): CompanionResult
    fun connectAdbScrcpy(
        host: String,
        port: Int,
        isVr: Boolean,
        vrProfileId: String,
        vrEyeMode: String,
        displayMode: String,
        deviceName: String?
    ): CompanionResult
    fun disconnectAdbScrcpy(): CompanionResult
    fun runDiagnostics(): CompanionDiagnosticsDto
    fun syncSettingsFromActivity(next: AppSettings)
}

object ReceiverController {
    private val _state = MutableStateFlow<ReceiverLifecycleState>(ReceiverLifecycleState.Off)
    val state: StateFlow<ReceiverLifecycleState> = _state.asStateFlow()

    private val _pendingApproval = MutableStateFlow<PendingApprovalRequest?>(null)
    val pendingApproval: StateFlow<PendingApprovalRequest?> = _pendingApproval.asStateFlow()

    private val _displayedPin = MutableStateFlow<String?>(null)
    val displayedPin: StateFlow<String?> = _displayedPin.asStateFlow()

    private val _pcCastBanner = MutableStateFlow(EndpointBannerState())
    val pcCastBanner: StateFlow<EndpointBannerState> = _pcCastBanner.asStateFlow()

    private val _companionBanner = MutableStateFlow(EndpointBannerState())
    val companionBanner: StateFlow<EndpointBannerState> = _companionBanner.asStateFlow()

    private val _viewerState = MutableStateFlow(ViewerTransformState())
    val viewerState: StateFlow<ViewerTransformState> = _viewerState.asStateFlow()

    private val _fullscreenOpen = MutableStateFlow(false)
    val fullscreenOpen: StateFlow<Boolean> = _fullscreenOpen.asStateFlow()

    private val _activeDestination = MutableStateFlow(TvDestination.HOME)
    val activeDestination: StateFlow<TvDestination> = _activeDestination.asStateFlow()

    private val _discoveredAdb = MutableStateFlow<List<DiscoveredAdbService>>(emptyList())
    val discoveredAdb: StateFlow<List<DiscoveredAdbService>> = _discoveredAdb.asStateFlow()

    private val _vrProfiles = MutableStateFlow<List<VrHeadsetProfile>>(emptyList())
    val vrProfiles: StateFlow<List<VrHeadsetProfile>> = _vrProfiles.asStateFlow()

    val videoDecoder = HardwareVideoDecoder()
    val audioEngine = AirPlayAudioEngine()

    val videoStats: StateFlow<VideoDecoderStats> get() = videoDecoder.stats
    val nowPlaying: StateFlow<NowPlayingState> get() = audioEngine.nowPlaying

    @Volatile
    private var toolCallbacks: ViewerToolCallbacks? = null

    @Volatile
    internal var serviceBridge: ReceiverServiceBridge? = null

    internal fun registerViewerToolCallbacks(cb: ViewerToolCallbacks?) {
        toolCallbacks = cb
    }

    internal fun updateState(next: ReceiverLifecycleState) {
        _state.value = next
    }

    internal fun updateApproval(req: PendingApprovalRequest?) {
        _pendingApproval.value = req
    }

    internal fun updatePin(pin: String?) {
        _displayedPin.value = pin
    }

    internal fun updatePcCastBanner(next: EndpointBannerState) {
        _pcCastBanner.value = next
    }

    internal fun updateCompanionBanner(next: EndpointBannerState) {
        _companionBanner.value = next
    }

    internal fun updateDiscoveredAdb(items: List<DiscoveredAdbService>) {
        _discoveredAdb.value = items
    }

    internal fun updateVrProfiles(profiles: List<VrHeadsetProfile>) {
        _vrProfiles.value = profiles
    }

    fun setDestination(dest: TvDestination) {
        _activeDestination.value = dest
    }

    fun setFullscreenOpen(open: Boolean) {
        _fullscreenOpen.value = open
    }

    fun setCleanFeedChroma(chroma: CleanFeedChroma) {
        _viewerState.value = _viewerState.value.copy(cleanFeedChroma = chroma)
    }

    fun updateViewerState(transform: (ViewerTransformState) -> ViewerTransformState) {
        _viewerState.value = transform(_viewerState.value)
    }

    fun applyViewerCommand(command: String, value: String? = null): CompanionResult {
        val now = System.currentTimeMillis()
        when (command.trim()) {
            "rotateLeft" -> updateViewerState { it.rotateLeft().withToast("Rotation ${(it.rotation + 270) % 360}°", now) }
            "rotateRight" -> updateViewerState { it.rotateRight().withToast("Rotation ${(it.rotation + 90) % 360}°", now) }
            "rotateReset" -> updateViewerState { it.copy(rotation = 0).withToast("Rotation 0°", now) }
            "zoomIn" -> updateViewerState { val n = it.zoomIn(); n.withToast("Zoom ${n.zoomPercent}%", now) }
            "zoomOut" -> updateViewerState { val n = it.zoomOut(); n.withToast("Zoom ${n.zoomPercent}%", now) }
            "zoomReset" -> updateViewerState { it.zoomReset().withToast("Zoom 100%", now) }
            "setZoom" -> {
                val pct = value?.toIntOrNull()?.coerceIn(50, 400)
                    ?: return CompanionResult(false, "Zoom must be 50..400.")
                updateViewerState { it.copy(zoomPercent = pct).withToast("Zoom $pct%", now) }
            }
            "cycleScale" -> updateViewerState { val n = it.cycleScale(); n.withToast("Scale ${n.scaleMode.name}", now) }
            "setScaleMode" -> {
                val mode = value?.let { v -> ScaleMode.entries.firstOrNull { it.name.equals(v, ignoreCase = true) } }
                    ?: return CompanionResult(false, "Invalid scale mode.")
                updateViewerState { it.copy(scaleMode = mode).withToast("Scale ${mode.name}", now) }
            }
            "toggleMute" -> {
                val nextMute = !_viewerState.value.muted
                updateViewerState { it.copy(muted = nextMute).withToast(if (nextMute) "Audio Muted" else "Audio Unmuted", now) }
                audioEngine.setUserVolume(1f, nextMute)
                toolCallbacks?.onMuteChanged(nextMute)
            }
            "setCleanFeed" -> {
                val on = value.equals("true", ignoreCase = true) || value == "1"
                updateViewerState { it.copy(cleanFeed = on) }
            }
            "toggleCleanFeed" -> updateViewerState { it.copy(cleanFeed = !it.cleanFeed) }
            "setChroma" -> {
                val chroma = value?.let { v -> CleanFeedChroma.entries.firstOrNull { it.name.equals(v, ignoreCase = true) } }
                    ?: return CompanionResult(false, "Invalid chroma color.")
                updateViewerState { it.copy(cleanFeedChroma = chroma, cleanFeed = true) }
            }
            "toggleStats" -> updateViewerState { it.copy(showStats = !it.showStats) }
            "setVrCrop" -> {
                val crop = value?.let { v -> VrCropMode.entries.firstOrNull { it.name.equals(v, ignoreCase = true) } }
                    ?: return CompanionResult(false, "Invalid VR crop mode (NONE, LEFT, RIGHT).")
                updateViewerState { it.copy(vrCropMode = crop).withToast("VR View: ${crop.name}", now) }
            }
            "screenshot" -> {
                if (!_fullscreenOpen.value) return CompanionResult(false, "Open the TV viewer first to capture a screenshot.")
                toolCallbacks?.onScreenshot() ?: return CompanionResult(false, "Viewer surface is not active.")
            }
            "toggleRecord" -> {
                if (!_fullscreenOpen.value) return CompanionResult(false, "Open the TV viewer first to record MP4.")
                toolCallbacks?.onToggleRecord() ?: return CompanionResult(false, "Viewer surface is not active.")
            }
            "openViewer" -> _fullscreenOpen.value = true
            "closeViewer" -> _fullscreenOpen.value = false
            "disconnect" -> {
                serviceBridge?.disconnectAdbScrcpy()
                NativeBridge.disconnectAirPlayClient()
                _fullscreenOpen.value = false
                toolCallbacks?.onDisconnect()
            }
            else -> return CompanionResult(false, "Unknown viewer command: $command")
        }
        return CompanionResult(true, "Applied $command")
    }

    fun approveCurrent(allow: Boolean, remember: Boolean, trustStore: TrustStore? = null) {
        val current = _pendingApproval.value ?: return
        _pendingApproval.value = null
        NativeBridge.respondConnection(current.deviceId, allow, remember)
        if (!allow && remember) {
            trustStore?.setBlocked(current.deviceId, current.name, ReceiverMode.AIRPLAY, true)
        }
    }

    fun applyRemoteAction(action: String, value: String? = null): CompanionResult =
        serviceBridge?.applyRemoteAction(action, value)
            ?: CompanionResult(false, "Receiver service is not active yet.")

    fun connectAndroidOrVr(
        host: String,
        port: Int = 5555,
        isVr: Boolean = false,
        vrProfileId: String = "quest-3",
        vrEyeMode: String = "LEFT",
        displayMode: String = "default",
        deviceName: String? = null
    ): CompanionResult =
        serviceBridge?.connectAdbScrcpy(host, port, isVr, vrProfileId, vrEyeMode, displayMode, deviceName)
            ?: CompanionResult(false, "Receiver service is not active yet.")

    fun disconnectAndroidOrVr(): CompanionResult =
        serviceBridge?.disconnectAdbScrcpy() ?: CompanionResult(false, "No active Android or VR session.")

    fun startService(context: Context) {
        val intent = Intent(context, ReceiverForegroundService::class.java).apply {
            action = ReceiverForegroundService.ACTION_START_AIRPLAY
        }
        ContextCompat.startForegroundService(context, intent)
    }

    fun restartService(context: Context) {
        val intent = Intent(context, ReceiverForegroundService::class.java).apply {
            action = ReceiverForegroundService.ACTION_RESTART_AIRPLAY
        }
        ContextCompat.startForegroundService(context, intent)
    }

    fun syncSettings(context: Context) {
        val intent = Intent(context, ReceiverForegroundService::class.java).apply {
            action = ReceiverForegroundService.ACTION_SYNC_SETTINGS
        }
        ContextCompat.startForegroundService(context, intent)
    }

    fun stopService(context: Context) {
        val intent = Intent(context, ReceiverForegroundService::class.java).apply {
            action = ReceiverForegroundService.ACTION_STOP_AIRPLAY
        }
        context.startService(intent)
    }
}

class BootReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        if (intent?.action != Intent.ACTION_BOOT_COMPLETED) return
        val settings = SettingsStore(context.filesDir).load()
        if (shouldAutoStartOnBoot(settings)) {
            ReceiverController.startService(context)
        }
    }

    companion object {
        fun shouldAutoStartOnBoot(settings: AppSettings): Boolean =
            settings.startOnBoot && (settings.airPlayEnabled || settings.airPlayAudioOnlyEnabled)
    }
}

class ReceiverForegroundService : Service() {
    private val serviceScope = CoroutineScope(SupervisorJob() + receiverWorker)
    private lateinit var networkMonitor: NetworkMonitor
    private lateinit var discoveryPublisher: AirPlayDiscoveryPublisher
    private lateinit var settingsStore: SettingsStore
    private lateinit var trustStore: TrustStore
    private lateinit var customizeStore: CustomizeStore
    private lateinit var sessionHistory: AndroidSessionHistory
    private lateinit var appLog: AppLog
    private lateinit var adbDiscovery: AdbMdnsDiscovery
    private val sessionManager = SessionManager()
    private val companionAuth = CompanionAuth(requirePin = false)
    private var pcCastServer: PcBrowserCastServer? = null
    private var directLanServer: DirectLanStreamServer? = null
    private var companionServer: CompanionHttpServer? = null
    private var activeAdbClient: AdbClient? = null
    private var activeScrcpySession: ScrcpyClientSession? = null
    private var wakeLock: PowerManager.WakeLock? = null
    private var lastNetwork: LanState? = null
    private var lastAirPlaySig: String? = null
    private var lastCompanionRequirePin: Boolean? = null
    @Volatile private var accepting = false

    override fun onCreate() {
        super.onCreate()
        networkMonitor = NetworkMonitor(this)
        discoveryPublisher = AirPlayDiscoveryPublisher(this)
        adbDiscovery = AdbMdnsDiscovery(this)
        settingsStore = SettingsStore(filesDir)
        trustStore = TrustStore(filesDir)
        customizeStore = CustomizeStore(filesDir)
        sessionHistory = AndroidSessionHistory(filesDir)
        appLog = AppLog(filesDir)
        ReceiverController.updateVrProfiles(VrProfileCatalog.loadFromAssets(assets))

        ReceiverController.serviceBridge = object : ReceiverServiceBridge {
            override fun applyRemoteAction(action: String, value: String?): CompanionResult =
                handleRemoteActionInternal(action, value)

            override fun connectAdbScrcpy(
                host: String,
                port: Int,
                isVr: Boolean,
                vrProfileId: String,
                vrEyeMode: String,
                displayMode: String,
                deviceName: String?
            ): CompanionResult = connectAndroidOrVrInternal(host, port, isVr, vrProfileId, vrEyeMode, displayMode, deviceName)

            override fun disconnectAdbScrcpy(): CompanionResult {
                stopScrcpyInternal()
                return CompanionResult(true, "Disconnected Android/VR session.")
            }

            override fun runDiagnostics(): CompanionDiagnosticsDto {
                val probe = AndroidDiagnosticsProbe(this@ReceiverForegroundService, networkMonitor)
                val settings = settingsStore.load()
                val items = runBlocking { TvConnectionDiagnostics.runAllChecks(probe, settings) }
                val report = TvConnectionDiagnostics.buildRedactedReport(items, BuildConfig.VERSION_NAME, NativeBridge.abi())
                return CompanionDiagnosticsDto(
                    report = report,
                    checks = items.map {
                        CompanionDiagItemDto(
                            id = it.id,
                            title = it.title,
                            severity = it.severity.name,
                            summary = it.summary,
                            actionHint = it.actionHint
                        )
                    }
                )
            }

            override fun syncSettingsFromActivity(next: AppSettings) {
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
            }
        }

        serviceScope.launch { installKeyStorage() }
        networkMonitor.start()
        adbDiscovery.start()
        serviceScope.launch {
            adbDiscovery.services.collect { list ->
                ReceiverController.updateDiscoveredAdb(list)
            }
        }
        serviceScope.launch {
            networkMonitor.state.collect { lan ->
                if (accepting && lan != lastNetwork) reconcile(forceAirPlayRestart = true)
            }
        }
    }

    private fun installKeyStorage() {
        NativeBridge.setKeyStorageBridge(object : KeyStorageBridge {
            override fun loadEd25519Key(keyId: String): ByteArray? {
                val b64 = trustStore.getSecret("ed25519:$keyId") ?: return null
                return runCatching { Base64.decode(b64, Base64.NO_WRAP) }.getOrNull()
            }

            override fun saveEd25519Key(keyId: String, rawPrivateKey32: ByteArray): Boolean {
                val b64 = Base64.encodeToString(rawPrivateKey32, Base64.NO_WRAP)
                trustStore.setSecret("ed25519:$keyId", b64)
                return true
            }
        })

    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        ensureNotificationChannel()
        promoteForeground("Starting Mirror Deck receiver...")

        when (intent?.action) {
            ACTION_STOP_AIRPLAY -> {
                accepting = false
                stopSelf(startId)
                return START_NOT_STICKY
            }

            ACTION_SYNC_SETTINGS -> {
                accepting = true
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
            }

            ACTION_START_AIRPLAY, ACTION_RESTART_AIRPLAY, null -> {
                accepting = true
                serviceScope.launch { reconcile(forceAirPlayRestart = intent?.action == ACTION_RESTART_AIRPLAY) }
            }
        }
        return START_STICKY
    }

    override fun onDestroy() {
        accepting = false
        ReceiverController.serviceBridge = null
        runCatching { adbDiscovery.stop() }
        networkMonitor.stop()
        serviceScope.launch {
            try {
                stopScrcpyInternal()
                stopAirPlayInternal()
                NativeBridge.setKeyStorageBridge(null)
            } finally {
                serviceScope.cancel()
            }
        }
        super.onDestroy()
    }

    private fun airPlayConfigSignature(lan: LanState, s: AppSettings): String =
        "${lan.ipv4}|${s.receiverName}|${s.airPlayEnabled}|${s.airPlayAudioOnlyEnabled}|" +
            "${s.discoveryBackend}|${s.accessPolicy.pinMode}|${s.accessPolicy.askEveryTime}|" +
            "${s.maxWidth}|${s.maxHeight}|${s.maxFps}|${s.allowH265}|${s.lowLatency}|${s.airPlayAudioBufferMs}"

    private fun reconcile(forceAirPlayRestart: Boolean = false) {
        if (!accepting) return
        val lan = networkMonitor.refreshNow()
        val settings = settingsStore.load()
        try {
            val ipChanged = lan.ipv4 != lastNetwork?.ipv4
            if (ipChanged || !lan.canReceive()) {
                stopLanServers()
            }
            val desiredSig = airPlayConfigSignature(lan, settings)
            val airPlayNeedsRestart = forceAirPlayRestart || ipChanged || desiredSig != lastAirPlaySig
            lastNetwork = lan

            if (!lan.canReceive()) {
                stopScrcpyInternal()
                stopAirPlayInternalOnly()
                lastAirPlaySig = null
                val reason = "Connect to a private Wi-Fi or Ethernet network."
                ReceiverController.updateState(ReceiverLifecycleState.Error(reason))
                promoteForeground(reason)
                return
            }

            if (airPlayNeedsRestart) {
                stopAirPlayInternalOnly()
                if (!accepting) return
                startAirPlayInternal(lan, settings)
                lastAirPlaySig = desiredSig
            }
            if (accepting && networkMonitor.state.value.ipv4 == lan.ipv4) {
                syncLanServers(lan, settings)
            }
        } catch (e: Exception) {
            stopAirPlayInternal()
            lastAirPlaySig = null
            appLog.warn("receiver", "startup_failed", "type" to e.javaClass.simpleName)
            ReceiverController.updateState(ReceiverLifecycleState.Error("Unable to start. Open Fix connection and retry."))
            promoteForeground("Receiver stopped")
        }
    }

    private fun startAirPlayInternal(lan: LanState, settings: AppSettings = settingsStore.load()) {
        ReceiverController.updateState(ReceiverLifecycleState.Starting)
        val allowMirror = settings.airPlayEnabled && !settings.airPlayAudioOnlyEnabled
        val allowAudio = settings.airPlayAudioOnlyEnabled || settings.airPlayEnabled
        if (!allowMirror && !allowAudio) {
            stopAirPlayInternalOnly()
            return
        }

        val pinInt = when {
            settings.accessPolicy.askEveryTime -> 2
            settings.accessPolicy.pinMode == AirPlayPinMode.OFF -> 0
            settings.accessPolicy.pinMode == AirPlayPinMode.FIRST_TIME -> 1
            settings.accessPolicy.pinMode == AirPlayPinMode.EVERY_TIME -> 2
            else -> 3
        }
        val fixedPw = trustStore.getSecret("airplay_fixed_password").orEmpty()
        val displayProfile = DisplayCapabilityProbe.buildAdvertisedProfile(this, settings)
        ReceiverController.videoDecoder.setLowLatency(settings.lowLatency)
        ReceiverController.audioEngine.setTargetBufferMs(settings.airPlayAudioBufferMs)
        ReceiverController.videoDecoder.start()
        ReceiverController.audioEngine.start()

        val cfg = AirPlayNativeConfig(
            deviceName = settings.receiverName,
            explicitIpv4 = lan.ipv4,
            fixedPassword = fixedPw,
            maxWidth = displayProfile.width,
            maxHeight = displayProfile.height,
            maxFps = displayProfile.fps,
            allowH265 = displayProfile.allowH265,
            allowMirroring = allowMirror,
            allowAudioOnly = allowAudio,
            pinMode = pinInt,
            askEveryTime = settings.accessPolicy.askEveryTime,
            enableInternalMdnsd = settings.discoveryBackend == DiscoveryBackend.MDNSD_FALLBACK
        )

        val trustedKeys = trustStore.getAll()
            .filter { it.mode == ReceiverMode.AIRPLAY && !it.blocked && it.publicKey.isNotEmpty() }
            .map { it.publicKey }
        NativeBridge.setTrustedKeys(trustedKeys)

        val callbacks = buildCallbacks(settings.airPlayAudioOnlyEnabled)
        val startResult = NativeBridge.startAirPlay(cfg, callbacks)
        if (!startResult.ok) {
            stopAirPlayInternalOnly()
            val msg = startResult.errorMessage.ifBlank { "Native AirPlay receiver failed to start." }
            appLog.error("airplay", "start_failed", "reason" to msg)
            ReceiverController.updateState(ReceiverLifecycleState.Error(msg))
            promoteForeground("Receiver error: $msg")
            return
        }

        val discStatus = discoveryPublisher.start(
            backend = settings.discoveryBackend,
            displayName = settings.receiverName,
            hwAddrHex = startResult.hwAddrHex,
            port = startResult.raopPort,
            airplayTxt = startResult.airplayTxtBytes,
            raopTxt = startResult.raopTxtBytes,
            activeNetwork = lan.activeNetwork
        )
        if (!accepting || networkMonitor.state.value != lan) {
            stopAirPlayInternalOnly()
            return
        }
        if (discStatus is DiscoveryStatus.Error) {
            stopAirPlayInternalOnly()
            appLog.warn("discovery", "nsd_failed", "reason" to discStatus.reason)
            ReceiverController.updateState(ReceiverLifecycleState.Error(discStatus.reason))
            promoteForeground("Discovery failed")
            return
        }

        val ready = ReceiverLifecycleState.Ready(
            name = settings.receiverName,
            lanIpv4 = lan.ipv4,
            port = startResult.raopPort,
            audioOnly = settings.airPlayAudioOnlyEnabled
        )
        ReceiverController.updateState(ready)
        promoteForeground("Ready as ${settings.receiverName}")
        appLog.info("airplay", "ready", "mode" to if (settings.airPlayAudioOnlyEnabled) "audio" else "mirror")
    }

    private fun stopAirPlayInternal() {
        stopLanServers()
        stopAirPlayInternalOnly()
    }

    private fun stopAirPlayInternalOnly() {
        discoveryPublisher.stop()
        NativeBridge.stopAirPlay()
        ReceiverController.videoDecoder.stop()
        ReceiverController.audioEngine.stop()
        sessionManager.endAll()
        releaseWakeLock()
        ReceiverController.updateApproval(null)
        ReceiverController.updatePin(null)
        ReceiverController.updateState(ReceiverLifecycleState.Off)
    }

    private fun syncLanServers(lan: LanState, settings: AppSettings) {
        if (!lan.canReceive()) {
            stopLanServers()
            return
        }

        if (settings.pcWebRtcEnabled || settings.pcLanStreamEnabled) {
            ReceiverController.videoDecoder.start()
        }

        // 1. PC Browser WebCodecs HTTPS/WSS Cast Server
        if (settings.pcWebRtcEnabled) {
            if (pcCastServer == null) {
                val tlsId = checkNotNull(LocalTlsIdentity.loadOrCreate(trustStore, settings.receiverName)) {
                    "Unable to prepare PC casting TLS"
                }
                val srv = PcBrowserCastServer(
                    indexHtmlProvider = {
                        runCatching { assets.open("pccast/index.html").bufferedReader().use { it.readText() } }
                            .getOrDefault("<h1>Mirror Deck PC Cast unavailable</h1>")
                    },
                    sinkProvider = { DecoderPcCastSink(ReceiverController.videoDecoder) },
                    accessEvaluator = { devId, _ -> !trustStore.isBlocked(devId, ReceiverMode.PC_WEBRTC) },
                    requirePinProvider = { settingsStore.load().pcCastRequirePin },
                    onSessionConnected = { devId, devName ->
                        if (settingsStore.load().keepAwake) acquireWakeLock()
                        ReceiverController.videoDecoder.clearStreamState()
                        ReceiverController.videoDecoder.start()
                        sessionManager.tryStart(devId, SessionKind.PC_WEBRTC, devName)?.markConnected()
                        ReceiverController.updateState(ReceiverLifecycleState.Connected(devName, audioOnly = false))
                        ReceiverController.setFullscreenOpen(true)
                        promoteForeground("Browser Cast: $devName")
                    },
                    onSessionDisconnected = { _ ->
                        ReceiverController.videoDecoder.clearStreamState()
                        sessionManager.endAll()
                        releaseWakeLock()
                        ReceiverController.setFullscreenOpen(false)
                        val cur = settingsStore.load()
                        ReceiverController.updateState(
                            ReceiverLifecycleState.Ready(cur.receiverName, lan.ipv4, 7000, cur.airPlayAudioOnlyEnabled)
                        )
                        promoteForeground("Ready as ${cur.receiverName}")
                    }
                )
                val sockFactory = tlsId.buildSslServerSocketFactory()
                runCatching { srv.start(lan.ipv4, PcBrowserCastServer.DEFAULT_PORT, sockFactory) }
                    .onSuccess { port ->
                        pcCastServer = srv
                        val cur = settingsStore.load()
                        ReceiverController.updatePcCastBanner(
                            EndpointBannerState(
                                active = true,
                                url = "https://${lan.ipv4}:$port",
                                pin = if (cur.pcCastRequirePin) srv.activePin else "",
                                fingerprintSha256 = tlsId.sha256Fingerprint
                            )
                        )
                    }
                    .onFailure {
                        srv.close()
                        appLog.warn("pccast", "start_failed", "reason" to (it.message ?: "bind_error"))
                    }
            } else {
                val curBanner = ReceiverController.pcCastBanner.value
                ReceiverController.updatePcCastBanner(
                    curBanner.copy(
                        active = true,
                        pin = if (settings.pcCastRequirePin) pcCastServer!!.activePin else ""
                    )
                )
            }
        } else if (pcCastServer != null) {
            pcCastServer?.close()
            pcCastServer = null
            ReceiverController.updatePcCastBanner(EndpointBannerState())
        }

        // 2. Direct LAN Stream Receiver (_mirrordeck-tv._tcp)
        val browser = pcCastServer
        if (settings.pcLanStreamEnabled && browser != null && directLanServer == null) {
            val tlsId = checkNotNull(LocalTlsIdentity.loadOrCreate(trustStore, settings.receiverName)) {
                "Unable to prepare PC casting TLS"
            }
            val srv = DirectLanStreamServer(
                context = this,
                sinkProvider = { DecoderPcCastSink(ReceiverController.videoDecoder) },
                expectedPinProvider = { browser.activePin },
                accessEvaluator = { devId, _ -> !trustStore.isBlocked(devId, ReceiverMode.PC_LAN) },
                requirePinProvider = { settingsStore.load().pcCastRequirePin },
                onSessionConnected = { devId, devName ->
                    if (settingsStore.load().keepAwake) acquireWakeLock()
                    ReceiverController.videoDecoder.clearStreamState()
                    ReceiverController.videoDecoder.start()
                    sessionManager.tryStart(devId, SessionKind.PC_LAN_STREAM, devName)?.markConnected()
                    ReceiverController.updateState(ReceiverLifecycleState.Connected(devName, audioOnly = false))
                    ReceiverController.setFullscreenOpen(true)
                    promoteForeground("LAN Cast: $devName")
                },
                onSessionDisconnected = { _ ->
                    ReceiverController.videoDecoder.clearStreamState()
                    sessionManager.endAll()
                    releaseWakeLock()
                    ReceiverController.setFullscreenOpen(false)
                    val cur = settingsStore.load()
                    ReceiverController.updateState(
                        ReceiverLifecycleState.Ready(cur.receiverName, lan.ipv4, 7000, cur.airPlayAudioOnlyEnabled)
                    )
                    promoteForeground("Ready as ${cur.receiverName}")
                }
            )
            val sockFactory = tlsId.buildSslServerSocketFactory()
            runCatching { srv.start(lan.ipv4, DirectLanStreamServer.DEFAULT_PORT, settings.receiverName, lan.activeNetwork, sockFactory) }
                .onSuccess { directLanServer = srv }
                .onFailure { srv.close() }
        } else if ((!settings.pcLanStreamEnabled || browser == null) && directLanServer != null) {
            directLanServer?.close()
            directLanServer = null
        }

        // 3. Companion Web Bridge (_mirrordeck-companion._tcp) — keep server & tokens alive across settings edits
        if (settings.companionEnabled) {
            val prevReq = lastCompanionRequirePin
            companionAuth.requirePin = settings.companionRequirePin
            if (settings.companionRequirePin && prevReq == false) {
                companionAuth.regeneratePin()
            }
            lastCompanionRequirePin = settings.companionRequirePin

            if (companionServer == null) {
                if (settings.companionRequirePin) companionAuth.regeneratePin()
                val bridge = DefaultCompanionHostBridge(
                    dataDir = filesDir,
                    settingsStore = settingsStore,
                    trustStore = trustStore,
                    customizeStore = customizeStore,
                    history = sessionHistory,
                    sessionManager = sessionManager,
                    statusProvider = { buildCompanionStatus() },
                    onSettingsApplied = { updated ->
                        lastCompanionRequirePin = updated.companionRequirePin
                        companionAuth.requirePin = updated.companionRequirePin
                        serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                    },
                    adbPairHandler = { host, port, code ->
                        val km = AdbKeyManager(trustStore)
                        when (val res = AdbPairing.pairOverNetwork(host, port, code, km)) {
                            is AdbPairingResult.Success -> CompanionResult(true, "Paired with ${res.peerGuidOrInfo}")
                            is AdbPairingResult.Failed -> CompanionResult(false, res.reason)
                        }
                    },
                    adbClipboardHandler = { text ->
                        val sc = activeScrcpySession
                        when {
                            sc != null && sc.pushClipboard(text, paste = false) -> CompanionResult(true, "Clipboard synced.")
                            activeAdbClient?.setClipboard(text) == true -> CompanionResult(true, "Clipboard updated via ADB.")
                            else -> CompanionResult(false, "Connect an Android/VR device first.")
                        }
                    },
                    adbPushHandler = { fileName, bytes ->
                        val cli = activeAdbClient ?: return@DefaultCompanionHostBridge CompanionResult(false, "Connect an Android/VR device first.")
                        runCatching {
                            val remote = cli.pushToDownloads(fileName, bytes.inputStream())
                            CompanionResult(true, "Saved to $remote")
                        }.getOrElse { CompanionResult(false, it.message ?: "File transfer failed.") }
                    },
                    authInfoProvider = { buildAuthInfo() },
                    viewerCommandHandler = { cmd, valStr -> ReceiverController.applyViewerCommand(cmd, valStr) },
                    remoteActionHandler = { act, valStr -> handleRemoteActionInternal(act, valStr) },
                    adbConnectHandler = { h, p, isVr, vrId, eye, dispMode, devName ->
                        connectAndroidOrVrInternal(h, p, isVr, vrId, eye, dispMode, devName)
                    },
                    adbDisconnectHandler = {
                        stopScrcpyInternal()
                        CompanionResult(true, "Disconnected Android/VR session.")
                    },
                    diagnosticsRunner = {
                        ReceiverController.serviceBridge?.runDiagnostics()
                            ?: CompanionDiagnosticsDto("Diagnostics unavailable")
                    }
                )
                val srv = CompanionHttpServer(
                    context = this,
                    auth = companionAuth,
                    bridge = bridge,
                    indexHtmlProvider = {
                        runCatching { assets.open("companion/index.html").bufferedReader().use { it.readText() } }
                            .getOrDefault("<h1>Mirror Deck Companion unavailable</h1>")
                    }
                )
                runCatching { srv.start(lan.ipv4, CompanionHttpServer.DEFAULT_PORT, settings.receiverName, lan.activeNetwork) }
                    .onSuccess { port ->
                        companionServer = srv
                        ReceiverController.updateCompanionBanner(
                            EndpointBannerState(
                                active = true,
                                url = "http://${lan.ipv4}:$port",
                                pin = if (settings.companionRequirePin) companionAuth.currentPin else ""
                            )
                        )
                    }
                    .onFailure {
                        srv.close()
                        appLog.warn("companion", "start_failed", "reason" to (it.message ?: "bind_error"))
                    }
            } else {
                ReceiverController.updateCompanionBanner(
                    EndpointBannerState(
                        active = true,
                        url = "http://${lan.ipv4}:${companionServer!!.boundPort}",
                        pin = if (settings.companionRequirePin) companionAuth.currentPin else ""
                    )
                )
            }
        } else if (companionServer != null) {
            companionServer?.close()
            companionServer = null
            companionAuth.revokeAll()
            lastCompanionRequirePin = null
            ReceiverController.updateCompanionBanner(EndpointBannerState())
        }
    }

    private fun buildAuthInfo(): CompanionAuthInfoDto {
        val s = settingsStore.load()
        val lan = networkMonitor.state.value
        val pcBanner = ReceiverController.pcCastBanner.value
        return CompanionAuthInfoDto(
            requirePin = s.companionRequirePin,
            receiverName = s.receiverName,
            version = BuildConfig.VERSION_NAME,
            lanIpv4 = lan.ipv4,
            pcCastUrl = pcBanner.url.takeIf { pcBanner.active && it.isNotBlank() },
            pcCastRequirePin = s.pcCastRequirePin
        )
    }

    private fun buildCompanionStatus(): CompanionStatusDto {
        val s = settingsStore.load()
        val lan = networkMonitor.state.value
        val rx = ReceiverController.state.value
        val stats = ReceiverController.videoStats.value
        val vw = ReceiverController.viewerState.value
        val pcBanner = ReceiverController.pcCastBanner.value
        val activeName = when (rx) {
            is ReceiverLifecycleState.Connected -> rx.deviceName
            is ReceiverLifecycleState.Ready -> rx.name
            else -> s.receiverName
        }
        return CompanionStatusDto(
            version = BuildConfig.VERSION_NAME,
            abi = NativeBridge.abi(),
            receiverState = rx::class.simpleName ?: "Off",
            lanIpv4 = lan.ipv4,
            activeSessionCount = sessionManager.count,
            pcCastPin = if (s.pcCastRequirePin) pcCastServer?.activePin else null,
            activeDeviceName = activeName,
            fullscreenOpen = ReceiverController.fullscreenOpen.value,
            companionRequirePin = s.companionRequirePin,
            pcCastUrl = pcBanner.url.takeIf { pcBanner.active && it.isNotBlank() },
            pcCastRequirePin = s.pcCastRequirePin,
            activeDestination = ReceiverController.activeDestination.value.name,
            displayedPin = ReceiverController.displayedPin.value,
            pendingApproval = ReceiverController.pendingApproval.value?.let {
                CompanionApprovalDto(it.deviceId, it.model, it.name)
            },
            videoStats = CompanionVideoStatsDto(
                codec = stats.codec.name,
                width = stats.width,
                height = stats.height,
                fps = stats.fps,
                framesReceived = stats.framesReceived,
                framesDecoded = stats.framesDecoded,
                droppedPackets = stats.droppedPackets,
                hardwareAccelerated = stats.hardwareAccelerated,
                codecName = stats.codecName,
                lastError = stats.lastError
            ),
            viewer = CompanionViewerDto(
                rotation = vw.rotation,
                zoomPercent = vw.zoomPercent,
                scaleMode = vw.scaleMode.name,
                vrCropMode = vw.vrCropMode.name,
                muted = vw.muted,
                cleanFeed = vw.cleanFeed,
                cleanFeedChroma = vw.cleanFeedChroma.name,
                showStats = vw.showStats,
                recordingActive = vw.recordingActive,
                recordingDurationSec = vw.recordingDurationSec
            ),
            discoveredAdb = ReceiverController.discoveredAdb.value.map {
                CompanionAdbTargetDto(it.serviceName, it.host, it.port, it.kind.name)
            },
            vrProfiles = ReceiverController.vrProfiles.value.map {
                CompanionVrProfileDto(it.id, it.label)
            }
        )
    }

    private fun handleRemoteActionInternal(action: String, value: String?): CompanionResult {
        val current = settingsStore.load()
        when (action.trim()) {
            "navigate" -> {
                val dest = value?.let { v -> TvDestination.entries.firstOrNull { it.name.equals(v, ignoreCase = true) } }
                    ?: return CompanionResult(false, "Unknown destination: $value")
                ReceiverController.setDestination(dest)
                return CompanionResult(true, "Navigated to ${dest.navLabel}")
            }
            "approve" -> { ReceiverController.approveCurrent(allow = true, remember = false, trustStore = trustStore); return CompanionResult(true, "Allowed once") }
            "alwaysAllow" -> { ReceiverController.approveCurrent(allow = true, remember = true, trustStore = trustStore); return CompanionResult(true, "Always allowed") }
            "deny" -> { ReceiverController.approveCurrent(allow = false, remember = false, trustStore = trustStore); return CompanionResult(true, "Denied") }
            "block" -> { ReceiverController.approveCurrent(allow = false, remember = true, trustStore = trustStore); return CompanionResult(true, "Blocked device") }
            "toggleAirPlay" -> {
                val next = current.copy(airPlayEnabled = !current.airPlayEnabled).normalized()
                settingsStore.save(next)
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                return CompanionResult(true, "AirPlay ${if (next.airPlayEnabled) "ON" else "OFF"}")
            }
            "toggleAudioOnly" -> {
                val next = current.copy(airPlayAudioOnlyEnabled = !current.airPlayAudioOnlyEnabled).normalized()
                settingsStore.save(next)
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                return CompanionResult(true, "Audio-Only ${if (next.airPlayAudioOnlyEnabled) "ON" else "OFF"}")
            }
            "togglePcCast" -> {
                val next = current.copy(pcWebRtcEnabled = !current.pcWebRtcEnabled).normalized()
                settingsStore.save(next)
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                return CompanionResult(true, "Browser WebCast ${if (next.pcWebRtcEnabled) "ON" else "OFF"}")
            }
            "toggleCompanionPin" -> {
                val next = current.copy(companionRequirePin = !current.companionRequirePin).normalized()
                settingsStore.save(next)
                companionAuth.requirePin = next.companionRequirePin
                if (next.companionRequirePin) companionAuth.regeneratePin()
                lastCompanionRequirePin = next.companionRequirePin
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                return CompanionResult(true, "Companion PIN ${if (next.companionRequirePin) "Required" else "Optional"}")
            }
            "togglePcCastPin" -> {
                val next = current.copy(pcCastRequirePin = !current.pcCastRequirePin).normalized()
                settingsStore.save(next)
                serviceScope.launch { reconcile(forceAirPlayRestart = false) }
                return CompanionResult(true, "WebCast PIN ${if (next.pcCastRequirePin) "Required" else "Optional"}")
            }
            "startReceiver" -> {
                serviceScope.launch { reconcile(forceAirPlayRestart = true) }
                return CompanionResult(true, "Refreshing receivers")
            }
            "stopReceiver" -> {
                stopScrcpyInternal()
                NativeBridge.disconnectAirPlayClient()
                ReceiverController.setFullscreenOpen(false)
                return CompanionResult(true, "Disconnected active streams")
            }
            else -> return CompanionResult(false, "Unknown remote action: $action")
        }
    }

    private fun connectAndroidOrVrInternal(
        host: String,
        port: Int,
        isVr: Boolean,
        vrProfileId: String,
        vrEyeMode: String,
        displayMode: String,
        deviceName: String?
    ): CompanionResult {
        return try {
            stopScrcpyInternal()
            NativeBridge.disconnectAirPlayClient()
            ReceiverController.videoDecoder.clearStreamState()
            ReceiverController.videoDecoder.start()

            val settings = settingsStore.load()
            val profiles = ReceiverController.vrProfiles.value.ifEmpty {
                VrProfileCatalog.loadFromAssets(assets).also { ReceiverController.updateVrProfiles(it) }
            }
            val selectedProfile = profiles.firstOrNull { it.id == vrProfileId }
            val parsedEye = VrEyeMode.entries.firstOrNull { it.name.equals(vrEyeMode, ignoreCase = true) } ?: VrEyeMode.LEFT
            val isDex = displayMode.equals("dex_virtual", ignoreCase = true)

            val adb = AdbClient(TcpAdbTransport(host, port), AdbKeyManager(trustStore))
            val peer = adb.connect(timeoutMs = 12_000L)
            activeAdbClient = adb

            val label = deviceName?.takeIf { it.isNotBlank() } ?: peer.model.ifBlank { if (isVr) "VR Headset" else "Android Device" }
            val baseCfg = ScrcpyLaunchConfig.fromSettings(
                settings = settings,
                deviceId = "$host:$port",
                displayName = label,
                headset = isVr,
                vrProfile = selectedProfile
            )
            val finalCfg = baseCfg.copy(
                vrEyeMode = parsedEye,
                newDisplay = if (isDex) "1920x1080/240" else baseCfg.newDisplay,
                control = !isVr
            )

            val session = ScrcpyClientSession(
                adbClient = adb,
                config = finalCfg,
                videoDecoder = ReceiverController.videoDecoder
            )
            activeScrcpySession = session
            session.start(assets)

            val methodTag = when {
                isVr -> "vr"
                isDex -> "dex-virtual"
                else -> "android-wireless"
            }
            sessionHistory.add(methodTag, label)
            sessionManager.tryStart("$host:$port", if (isVr) SessionKind.VR_HEADSET else SessionKind.ANDROID_WIFI, label)?.markConnected()

            val cropMode = when {
                isVr && parsedEye == VrEyeMode.LEFT -> VrCropMode.LEFT
                isVr && parsedEye == VrEyeMode.RIGHT -> VrCropMode.RIGHT
                else -> VrCropMode.NONE
            }
            ReceiverController.updateViewerState { it.copy(vrCropMode = cropMode) }
            if (settings.keepAwake) acquireWakeLock()
            ReceiverController.updateState(ReceiverLifecycleState.Connected(label, audioOnly = false))
            ReceiverController.setFullscreenOpen(true)
            promoteForeground("Mirroring: $label")
            CompanionResult(true, "Connected to $label")
        } catch (e: Exception) {
            stopScrcpyInternal()
            val msg = e.message ?: e.javaClass.simpleName
            appLog.warn("adb", "scrcpy_connect_failed", "reason" to msg)
            CompanionResult(false, "Connect failed: $msg")
        }
    }

    private fun stopScrcpyInternal() {
        runCatching { activeScrcpySession?.close() }
        activeScrcpySession = null
        runCatching { activeAdbClient?.close() }
        activeAdbClient = null
        ReceiverController.updateViewerState { it.copy(vrCropMode = VrCropMode.NONE) }
    }

    private fun stopLanServers() {
        runCatching { pcCastServer?.close() }
        pcCastServer = null
        ReceiverController.updatePcCastBanner(EndpointBannerState())

        runCatching { directLanServer?.close() }
        directLanServer = null

        runCatching { companionServer?.close() }
        companionAuth.revokeAll()
        companionServer = null
        ReceiverController.updateCompanionBanner(EndpointBannerState())
    }

    private fun buildCallbacks(audioOnly: Boolean): AirPlayNativeCallbacks = object : AirPlayNativeCallbacks {
        override fun onVideoPacket(isH265: Boolean, nalCount: Int, data: ByteArray, ntpLocal: Long, ntpRemote: Long) {
            val ptsUs = if (ntpLocal > 0L) ntpLocal / 1000L else System.nanoTime() / 1000L
            ReceiverController.videoDecoder.submitPacket(isH265, data, ptsUs)
        }

        override fun onVideoCodecAndSize(codec: Int, srcWidth: Int, srcHeight: Int, displayWidth: Int, displayHeight: Int): Int {
            val kind = if (codec == 2) VideoCodecKind.HEVC else VideoCodecKind.H264
            ReceiverController.videoDecoder.setStreamFormat(kind, srcWidth, srcHeight)
            return 0
        }

        override fun onVideoPause() {}
        override fun onVideoResume() {}
        override fun onVideoFlush() = ReceiverController.videoDecoder.flush()
        override fun onAudioPacket(ct: Int, data: ByteArray, ntpLocal: Long, ntpRemote: Long, rtpTime: Long, seqNum: Int) {
            val ptsUs = if (ntpLocal > 0L) ntpLocal / 1000L else System.nanoTime() / 1000L
            ReceiverController.audioEngine.pushPacket(ct, data, ptsUs)
        }

        override fun onAudioFlush() = ReceiverController.audioEngine.flush()
        override fun onAudioVolumeDb(volumeDb: Float) = ReceiverController.audioEngine.setClientVolumeDb(volumeDb)
        override fun onAudioMetadata(data: ByteArray) = ReceiverController.audioEngine.updateMetadata(data)
        override fun onAudioCoverArt(data: ByteArray) = ReceiverController.audioEngine.updateCoverArt(data)

        override fun onClientRequest(deviceId: String, model: String, name: String) {
            val s = settingsStore.load()
            val decision = AccessPolicy.evaluate(
                isBlocked = trustStore.isBlocked(deviceId, ReceiverMode.AIRPLAY),
                isTrusted = trustStore.isTrusted(deviceId, ReceiverMode.AIRPLAY),
                allowListOnly = s.accessPolicy.allowListOnly,
                askEveryTime = s.accessPolicy.askEveryTime
            )
            when (decision) {
                AccessDecision.DENY_BLOCKED, AccessDecision.DENY_NOT_ALLOWED -> {
                    NativeBridge.respondConnection(deviceId, allow = false, remember = false)
                }

                AccessDecision.ALLOW -> {
                    NativeBridge.respondConnection(deviceId, allow = true, remember = false)
                }

                AccessDecision.PROMPT -> {
                    if (!s.accessPolicy.requireApproval) {
                        NativeBridge.respondConnection(deviceId, allow = true, remember = true)
                    } else {
                        ReceiverController.updateApproval(PendingApprovalRequest(deviceId, model, name))
                    }
                }
            }
        }

        override fun onDisplayPin(pin: String) {
            ReceiverController.updatePin(pin)
        }

        override fun onRegisterClient(deviceId: String, publicKey: String, name: String) {
            trustStore.trustDevice(deviceId, publicKey, name, ReceiverMode.AIRPLAY)
        }

        override fun onSessionStarted(deviceId: String, name: String) {
            ReceiverController.updatePin(null)
            ReceiverController.updateApproval(null)
            if (!audioOnly) {
                ReceiverController.videoDecoder.clearStreamState()
                ReceiverController.videoDecoder.start()
            }
            if (settingsStore.load().keepAwake) acquireWakeLock()
            val kind = if (audioOnly) SessionKind.AIRPLAY_AUDIO else SessionKind.AIRPLAY
            sessionManager.tryStart(deviceId, kind, name)?.markConnected()
            ReceiverController.updateState(ReceiverLifecycleState.Connected(name, audioOnly))
            if (!audioOnly) {
                ReceiverController.setFullscreenOpen(true)
            }
            promoteForeground("Connected: $name")
        }

        override fun onSessionEnded(deviceId: String, reason: Int) {
            if (!accepting) return
            ReceiverController.updateApproval(null)
            ReceiverController.updatePin(null)
            ReceiverController.videoDecoder.clearStreamState()
            ReceiverController.setFullscreenOpen(false)
            sessionManager.endAll()
            releaseWakeLock()
            val s = settingsStore.load()
            val lan = networkMonitor.state.value
            ReceiverController.updateState(
                ReceiverLifecycleState.Ready(s.receiverName, lan.ipv4, 7000, audioOnly)
            )
            promoteForeground("Ready as ${s.receiverName}")
        }

        override fun onNativeLog(level: Int, message: String) {
            appLog.writeSafe(if (level <= 3) "ERR" else "INF", "uxplay", message)
        }
    }

    private fun acquireWakeLock() {
        if (wakeLock == null) {
            val pm = getSystemService(PowerManager::class.java)
            wakeLock = pm?.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "MirrorDeck:AirPlaySession")
                ?.apply { setReferenceCounted(false) }
        }
        runCatching { if (wakeLock?.isHeld == false) wakeLock?.acquire(4 * 60 * 60 * 1000L) }
    }

    private fun releaseWakeLock() {
        runCatching { if (wakeLock?.isHeld == true) wakeLock?.release() }
    }

    private fun promoteForeground(statusText: String) {
        val stopIntent = Intent(this, ReceiverForegroundService::class.java).apply {
            action = ACTION_STOP_AIRPLAY
        }
        val stopPending = PendingIntent.getService(
            this, 1, stopIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notification = NotificationCompat.Builder(this, CHANNEL_ID)
            .setSmallIcon(R.drawable.ic_launcher_foreground)
            .setContentTitle(getString(R.string.app_name))
            .setContentText(statusText)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(0, "Stop", stopPending)
            .setCategory(NotificationCompat.CATEGORY_SERVICE)
            .build()

        val serviceType = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK
        } else {
            0
        }
        ServiceCompat.startForeground(this, NOTIFICATION_ID, notification, serviceType)
    }

    private fun ensureNotificationChannel() {
        val manager = getSystemService(NotificationManager::class.java) ?: return
        if (manager.getNotificationChannel(CHANNEL_ID) == null) {
            val channel = NotificationChannel(
                CHANNEL_ID,
                getString(R.string.service_channel_name),
                NotificationManager.IMPORTANCE_LOW
            ).apply { setShowBadge(false) }
            manager.createNotificationChannel(channel)
        }
    }

    companion object {
        // A new service must wait for its predecessor to release the process-wide JNI receiver.
        private val receiverWorker = java.util.concurrent.Executors.newSingleThreadExecutor { job ->
            Thread(job, "MirrorDeck-Receiver").apply { isDaemon = true }
        }.asCoroutineDispatcher()
        const val ACTION_START_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.START_AIRPLAY"
        const val ACTION_RESTART_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.RESTART_AIRPLAY"
        const val ACTION_SYNC_SETTINGS = "com.krypttechnologies.mirrordeck.tv.SYNC_SETTINGS"
        const val ACTION_STOP_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.STOP_AIRPLAY"
        private const val CHANNEL_ID = "mirrordeck_receiver"
        private const val NOTIFICATION_ID = 1001
    }
}
