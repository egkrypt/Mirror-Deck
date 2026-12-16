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
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayDiscoveryPublisher
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeCallbacks
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeConfig
import com.krypttechnologies.mirrordeck.tv.airplay.DiscoveryStatus
import com.krypttechnologies.mirrordeck.tv.airplay.KeyStorageBridge
import com.krypttechnologies.mirrordeck.tv.core.AccessDecision
import com.krypttechnologies.mirrordeck.tv.core.AccessPolicy
import com.krypttechnologies.mirrordeck.tv.core.AirPlayPinMode
import com.krypttechnologies.mirrordeck.tv.core.AppLog
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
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
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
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

object ReceiverController {
    private val _state = MutableStateFlow<ReceiverLifecycleState>(ReceiverLifecycleState.Off)
    val state: StateFlow<ReceiverLifecycleState> = _state.asStateFlow()

    private val _pendingApproval = MutableStateFlow<PendingApprovalRequest?>(null)
    val pendingApproval: StateFlow<PendingApprovalRequest?> = _pendingApproval.asStateFlow()

    private val _displayedPin = MutableStateFlow<String?>(null)
    val displayedPin: StateFlow<String?> = _displayedPin.asStateFlow()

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
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private lateinit var networkMonitor: NetworkMonitor
    private lateinit var discoveryPublisher: AirPlayDiscoveryPublisher
    private lateinit var settingsStore: SettingsStore
    private lateinit var trustStore: TrustStore
    private lateinit var appLog: AppLog
    private val sessionManager = SessionManager()
    private var wakeLock: PowerManager.WakeLock? = null
    private var lastStartedIp: String = ""

    override fun onCreate() {
        super.onCreate()
        networkMonitor = NetworkMonitor(this)
        discoveryPublisher = AirPlayDiscoveryPublisher(this)
        settingsStore = SettingsStore(filesDir)
        trustStore = TrustStore(filesDir)
        appLog = AppLog(filesDir)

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

        networkMonitor.start()
        serviceScope.launch {
            networkMonitor.state.collect { lan ->
                if (lan.connected && lan.ipv4 != lastStartedIp && NativeBridge.isAirPlayRunning()) {
                    appLog.info("network", "lan_ip_changed", "action" to "restarting_airplay")
                    startAirPlayInternal(lan)
                }
            }
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        ensureNotificationChannel()
        promoteForeground("Starting Mirror Deck receiver...")

        when (intent?.action) {
            ACTION_STOP_AIRPLAY -> {
                stopAirPlayInternal()
                stopSelf()
                return START_NOT_STICKY
            }

            ACTION_START_AIRPLAY, ACTION_RESTART_AIRPLAY, null -> {
                serviceScope.launch {
                    val lan = networkMonitor.refreshNow()
                    startAirPlayInternal(lan)
                }
            }
        }
        return START_STICKY
    }

    override fun onDestroy() {
        stopAirPlayInternal()
        networkMonitor.stop()
        NativeBridge.setKeyStorageBridge(null)
        serviceScope.cancel()
        super.onDestroy()
    }

    private fun startAirPlayInternal(lan: LanState) {
        ReceiverController.updateState(ReceiverLifecycleState.Starting)
        val settings = settingsStore.load()
        val allowMirror = settings.airPlayEnabled && !settings.airPlayAudioOnlyEnabled
        val allowAudio = settings.airPlayAudioOnlyEnabled || settings.airPlayEnabled
        if (!allowMirror && !allowAudio) {
            stopAirPlayInternal()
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
            val msg = startResult.errorMessage.ifBlank { "Native AirPlay receiver failed to start." }
            appLog.error("airplay", "start_failed", "reason" to msg)
            ReceiverController.updateState(ReceiverLifecycleState.Error(msg))
            promoteForeground("Receiver error: $msg")
            return
        }

        lastStartedIp = lan.ipv4
        val discStatus = discoveryPublisher.start(
            backend = settings.discoveryBackend,
            displayName = settings.receiverName,
            hwAddrHex = startResult.hwAddrHex,
            port = startResult.raopPort,
            airplayTxt = startResult.airplayTxtBytes,
            raopTxt = startResult.raopTxtBytes,
            activeNetwork = lan.activeNetwork
        )
        if (discStatus is DiscoveryStatus.Error) {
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
        const val ACTION_START_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.START_AIRPLAY"
        const val ACTION_RESTART_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.RESTART_AIRPLAY"
        const val ACTION_STOP_AIRPLAY = "com.krypttechnologies.mirrordeck.tv.STOP_AIRPLAY"
        private const val CHANNEL_ID = "mirrordeck_receiver"
        private const val NOTIFICATION_ID = 1001
    }
}
