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
import com.krypttechnologies.mirrordeck.tv.adb.AdbKeyManager
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairing
import com.krypttechnologies.mirrordeck.tv.adb.AdbPairingResult
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayDiscoveryPublisher
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeCallbacks
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeConfig
import com.krypttechnologies.mirrordeck.tv.airplay.DiscoveryStatus
import com.krypttechnologies.mirrordeck.tv.airplay.KeyStorageBridge
import com.krypttechnologies.mirrordeck.tv.companion.CompanionAuth
import com.krypttechnologies.mirrordeck.tv.companion.CompanionHttpServer
import com.krypttechnologies.mirrordeck.tv.companion.CompanionResult
import com.krypttechnologies.mirrordeck.tv.companion.CompanionStatusDto
import com.krypttechnologies.mirrordeck.tv.companion.DefaultCompanionHostBridge
import com.krypttechnologies.mirrordeck.tv.core.AccessDecision
import com.krypttechnologies.mirrordeck.tv.core.AccessPolicy
import com.krypttechnologies.mirrordeck.tv.core.AirPlayPinMode
import com.krypttechnologies.mirrordeck.tv.core.AppLog
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CustomizeStore
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.core.ReceiverMode
import com.krypttechnologies.mirrordeck.tv.core.SessionKind
import com.krypttechnologies.mirrordeck.tv.core.SessionManager
import com.krypttechnologies.mirrordeck.tv.core.SettingsStore
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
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

    val videoDecoder = HardwareVideoDecoder()
    val audioEngine = AirPlayAudioEngine()

    val videoStats: StateFlow<VideoDecoderStats> get() = videoDecoder.stats
    val nowPlaying: StateFlow<NowPlayingState> get() = audioEngine.nowPlaying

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

    fun approveCurrent(allow: Boolean, remember: Boolean, trustStore: TrustStore? = null) {
        val current = _pendingApproval.value ?: return
        _pendingApproval.value = null
        NativeBridge.respondConnection(current.deviceId, allow, remember)
        if (!allow && remember) {
            trustStore?.setBlocked(current.deviceId, current.name, ReceiverMode.AIRPLAY, true)
        }
    }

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
    private val sessionManager = SessionManager()
    private val companionAuth = CompanionAuth()
    private var pcCastServer: PcBrowserCastServer? = null
    private var directLanServer: DirectLanStreamServer? = null
    private var companionServer: CompanionHttpServer? = null
    private var wakeLock: PowerManager.WakeLock? = null
    private var lastNetwork: LanState? = null
    @Volatile private var accepting = false

    override fun onCreate() {
        super.onCreate()
        networkMonitor = NetworkMonitor(this)
        discoveryPublisher = AirPlayDiscoveryPublisher(this)
        settingsStore = SettingsStore(filesDir)
        trustStore = TrustStore(filesDir)
        customizeStore = CustomizeStore(filesDir)
        sessionHistory = AndroidSessionHistory(filesDir)
        appLog = AppLog(filesDir)

        serviceScope.launch { installKeyStorage() }
        networkMonitor.start()
        serviceScope.launch {
            networkMonitor.state.collect { lan ->
                if (accepting && lan != lastNetwork) reconcile()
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

            ACTION_START_AIRPLAY, ACTION_RESTART_AIRPLAY, null -> {
                accepting = true
                serviceScope.launch { reconcile() }
            }
        }
        return START_STICKY
    }

    override fun onDestroy() {
        accepting = false
        networkMonitor.stop()
        serviceScope.launch {
            try {
                stopAirPlayInternal()
                NativeBridge.setKeyStorageBridge(null)
            } finally {
                serviceScope.cancel()
            }
        }
        super.onDestroy()
    }

    private fun reconcile() {
        if (!accepting) return
        val lan = networkMonitor.refreshNow()
        try {
            if (lan != lastNetwork) stopLanServers()
            lastNetwork = lan
            stopAirPlayInternalOnly()
            if (!accepting) return
            if (!lan.canReceive()) {
                val reason = "Connect to a private Wi-Fi or Ethernet network."
                ReceiverController.updateState(ReceiverLifecycleState.Error(reason))
                promoteForeground(reason)
                return
            }
            val settings = settingsStore.load()
            startAirPlayInternal(lan, settings)
            if (accepting && networkMonitor.state.value == lan) syncLanServers(lan, settings)
        } catch (e: Exception) {
            stopAirPlayInternal()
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

        if (settings.pcWebRtcEnabled || settings.pcLanStreamEnabled) ReceiverController.videoDecoder.start()

        // 1. PC Browser WebCodecs HTTPS/WSS Cast Server
        if (settings.pcWebRtcEnabled && pcCastServer == null) {
            val tlsId = checkNotNull(LocalTlsIdentity.loadOrCreate(trustStore, settings.receiverName)) {
                "Unable to prepare PC casting TLS"
            }
            val srv = PcBrowserCastServer(
                indexHtmlProvider = {
                    runCatching { assets.open("pccast/index.html").bufferedReader().use { it.readText() } }
                        .getOrDefault("<h1>Mirror Deck PC Cast unavailable</h1>")
                },
                sinkProvider = { DecoderPcCastSink(ReceiverController.videoDecoder) },
                accessEvaluator = { devId, _ -> !trustStore.isBlocked(devId, ReceiverMode.PC_WEBRTC) }
            )
            val sockFactory = tlsId.buildSslServerSocketFactory()
            runCatching { srv.start(lan.ipv4, PcBrowserCastServer.DEFAULT_PORT, sockFactory) }
                .onSuccess { port ->
                    pcCastServer = srv
                    ReceiverController.updatePcCastBanner(
                        EndpointBannerState(
                            active = true,
                            url = "https://${lan.ipv4}:$port",
                            pin = srv.activePin,
                            fingerprintSha256 = tlsId.sha256Fingerprint
                        )
                    )
                }
                .onFailure {
                    srv.close()
                    appLog.warn("pccast", "start_failed", "reason" to (it.message ?: "bind_error"))
                }
        } else if (!settings.pcWebRtcEnabled && pcCastServer != null) {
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
                accessEvaluator = { devId, _ -> !trustStore.isBlocked(devId, ReceiverMode.PC_LAN) }
            )
            val sockFactory = tlsId.buildSslServerSocketFactory()
            runCatching { srv.start(lan.ipv4, DirectLanStreamServer.DEFAULT_PORT, settings.receiverName, lan.activeNetwork, sockFactory) }
                .onSuccess { directLanServer = srv }
                .onFailure { srv.close() }
        } else if ((!settings.pcLanStreamEnabled || browser == null) && directLanServer != null) {
            directLanServer?.close()
            directLanServer = null
        }

        // 3. Companion Web Bridge (_mirrordeck-companion._tcp)
        if (settings.companionEnabled && companionServer == null) {
            val bridge = DefaultCompanionHostBridge(
                dataDir = filesDir,
                settingsStore = settingsStore,
                trustStore = trustStore,
                customizeStore = customizeStore,
                history = sessionHistory,
                sessionManager = sessionManager,
                statusProvider = {
                    CompanionStatusDto(
                        version = BuildConfig.VERSION_NAME,
                        abi = NativeBridge.abi(),
                        receiverState = ReceiverController.state.value::class.simpleName ?: "Off",
                        lanIpv4 = networkMonitor.state.value.ipv4,
                        activeSessionCount = sessionManager.count,
                        pcCastPin = pcCastServer?.activePin
                    )
                },
                onSettingsApplied = { serviceScope.launch { reconcile() } },
                adbPairHandler = { host, port, code ->
                    val km = AdbKeyManager(trustStore)
                    when (val res = AdbPairing.pairOverNetwork(host, port, code, km)) {
                        is AdbPairingResult.Success -> CompanionResult(true, "Paired with ${res.peerGuidOrInfo}")
                        is AdbPairingResult.Failed -> CompanionResult(false, res.reason)
                    }
                }
            )
            companionAuth.regeneratePin()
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
                            pin = companionAuth.currentPin
                        )
                    )
                }
                .onFailure {
                    srv.close()
                    appLog.warn("companion", "start_failed", "reason" to (it.message ?: "bind_error"))
                }
        } else if (!settings.companionEnabled && companionServer != null) {
            companionServer?.close()
            companionServer = null
            companionAuth.revokeAll()
            ReceiverController.updateCompanionBanner(EndpointBannerState())
        }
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
            if (settingsStore.load().keepAwake) acquireWakeLock()
            val kind = if (audioOnly) SessionKind.AIRPLAY_AUDIO else SessionKind.AIRPLAY
            sessionManager.tryStart(deviceId, kind, name)?.markConnected()
            ReceiverController.updateState(ReceiverLifecycleState.Connected(name, audioOnly))
            promoteForeground("Connected: $name")
        }

        override fun onSessionEnded(deviceId: String, reason: Int) {
            if (!accepting) return
            ReceiverController.updateApproval(null)
            ReceiverController.updatePin(null)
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
        const val ACTION_STOP_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.STOP_AIRPLAY"
        private const val CHANNEL_ID = "mirrordeck_receiver"
        private const val NOTIFICATION_ID = 1001
    }
}
