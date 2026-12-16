package com.krypttechnologies.mirrordeck.tv.diagnostics

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.net.wifi.WifiManager
import android.os.PowerManager
import android.provider.Settings
import com.krypttechnologies.mirrordeck.tv.BuildConfig
import com.krypttechnologies.mirrordeck.tv.NativeBridge
import com.krypttechnologies.mirrordeck.tv.ReceiverController
import com.krypttechnologies.mirrordeck.tv.ReceiverLifecycleState
import com.krypttechnologies.mirrordeck.tv.core.AppLog
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import com.krypttechnologies.mirrordeck.tv.media.DecoderInventory
import com.krypttechnologies.mirrordeck.tv.media.DisplayCapabilityProbe
import com.krypttechnologies.mirrordeck.tv.network.LanState
import com.krypttechnologies.mirrordeck.tv.network.LanTransport
import com.krypttechnologies.mirrordeck.tv.network.NetworkMonitor
import kotlinx.coroutines.withTimeoutOrNull
import java.net.InetAddress
import java.net.ServerSocket

enum class DiagnosticSeverity {
    PASS,
    WARN,
    FAIL
}

data class DiagnosticCheckItem(
    val id: String,
    val title: String,
    val severity: DiagnosticSeverity,
    val summary: String,
    val actionHint: String? = null
)

interface DiagnosticsProbe {
    suspend fun lanState(): LanState
    suspend fun isMulticastLockSupported(): Boolean
    suspend fun isReceiverReady(): Boolean
    suspend fun canBindPortOrOwned(port: Int, ipv4: String): Boolean
    suspend fun probeDecoders(): DecoderInventory
    suspend fun isIgnoringBatteryOptimizations(): Boolean
    suspend fun activeAbi(): String
    suspend fun appVersion(): String
}

class AndroidDiagnosticsProbe(
    private val context: Context,
    private val networkMonitor: NetworkMonitor
) : DiagnosticsProbe {
    override suspend fun lanState(): LanState = networkMonitor.refreshNow()

    override suspend fun isMulticastLockSupported(): Boolean {
        val wifi = context.applicationContext.getSystemService(WifiManager::class.java) ?: return false
        return runCatching {
            val lock = wifi.createMulticastLock("MirrorDeckDiag")
            lock.setReferenceCounted(false)
            lock.acquire()
            val held = lock.isHeld
            lock.release()
            held
        }.getOrDefault(false)
    }

    override suspend fun isReceiverReady(): Boolean {
        val st = ReceiverController.state.value
        return st is ReceiverLifecycleState.Ready || st is ReceiverLifecycleState.Connected
    }

    override suspend fun canBindPortOrOwned(port: Int, ipv4: String): Boolean {
        val rx = ReceiverController.state.value
        if (port == 7000 && (rx is ReceiverLifecycleState.Ready || rx is ReceiverLifecycleState.Connected)) return true
        if (port == 8765 && ReceiverController.pcCastBanner.value.active) return true
        if (port == 8766 && ReceiverController.companionBanner.value.active) return true
        if (ipv4.isBlank()) return false
        return runCatching {
            ServerSocket(port, 1, InetAddress.getByName(ipv4)).use { true }
        }.getOrDefault(false)
    }

    override suspend fun probeDecoders(): DecoderInventory = DisplayCapabilityProbe.probeDecoders()

    override suspend fun isIgnoringBatteryOptimizations(): Boolean {
        val pm = context.getSystemService(PowerManager::class.java) ?: return false
        return runCatching { pm.isIgnoringBatteryOptimizations(context.packageName) }.getOrDefault(false)
    }

    override suspend fun activeAbi(): String = NativeBridge.abi()
    override suspend fun appVersion(): String = BuildConfig.VERSION_NAME
}

object TvConnectionDiagnostics {
    const val DEFAULT_TIMEOUT_MS = 8_000L

    suspend fun runAllChecks(
        probe: DiagnosticsProbe,
        settings: AppSettings,
        timeoutPerCheckMs: Long = DEFAULT_TIMEOUT_MS
    ): List<DiagnosticCheckItem> {
        val items = mutableListOf<DiagnosticCheckItem>()

        val lan = withTimeoutOrNull(timeoutPerCheckMs) { probe.lanState() } ?: LanState()
        items += if (!lan.connected || !lan.isPrivateRfc1918) {
            DiagnosticCheckItem(
                id = "lan_interface",
                title = "Active LAN Interface",
                severity = DiagnosticSeverity.FAIL,
                summary = "No private RFC 1918 Ethernet or Wi-Fi LAN connection detected.",
                actionHint = "Connect TV Ethernet cable or 5 GHz Wi-Fi on the same router as sender devices."
            )
        } else if (lan.transport == LanTransport.ETHERNET) {
            DiagnosticCheckItem(
                id = "lan_interface",
                title = "Active LAN Interface",
                severity = DiagnosticSeverity.PASS,
                summary = "Ethernet RFC 1918 LAN active (lowest latency for 4K60)."
            )
        } else {
            DiagnosticCheckItem(
                id = "lan_interface",
                title = "Active LAN Interface",
                severity = DiagnosticSeverity.PASS,
                summary = "Wi-Fi RFC 1918 LAN active."
            )
        }

        items += if (lan.vpnActive) {
            DiagnosticCheckItem(
                id = "vpn_guard",
                title = "VPN / Tunnel Guard",
                severity = DiagnosticSeverity.WARN,
                summary = "Active VPN transport detected; some TV VPNs block local LAN AirPlay/ADB traffic.",
                actionHint = "Pause VPN or allow LAN bypass for Mirror Deck."
            )
        } else {
            DiagnosticCheckItem(
                id = "vpn_guard",
                title = "VPN / Tunnel Guard",
                severity = DiagnosticSeverity.PASS,
                summary = "No conflicting VPN tunnel active."
            )
        }

        val mcastOk = withTimeoutOrNull(timeoutPerCheckMs) { probe.isMulticastLockSupported() } ?: false
        val rxReady = withTimeoutOrNull(timeoutPerCheckMs) { probe.isReceiverReady() } ?: false
        items += when {
            rxReady && (mcastOk || lan.transport == LanTransport.ETHERNET) -> DiagnosticCheckItem(
                id = "mdns_discovery",
                title = "mDNS / AirPlay Discovery",
                severity = DiagnosticSeverity.PASS,
                summary = "Discovery active (${settings.discoveryBackend.name}, multicastLock=$mcastOk)."
            )
            settings.discoveryBackend == DiscoveryBackend.AUTO_NSD -> DiagnosticCheckItem(
                id = "mdns_discovery",
                title = "mDNS / AirPlay Discovery",
                severity = DiagnosticSeverity.WARN,
                summary = "Android NSD is selected; if iPhone does not list the TV, switch to Built-in mDNS fallback.",
                actionHint = "Switch Discovery Backend to MDNSD_FALLBACK"
            )
            else -> DiagnosticCheckItem(
                id = "mdns_discovery",
                title = "mDNS / AirPlay Discovery",
                severity = DiagnosticSeverity.WARN,
                summary = "Built-in mDNS selected; receiver is not currently advertising.",
                actionHint = "Start receiver from Home."
            )
        }

        val ports = listOf(7000, 8764, 8765, 8766)
        val blockedPorts = withTimeoutOrNull(timeoutPerCheckMs) {
            ports.filter { p -> !probe.canBindPortOrOwned(p, lan.ipv4) }
        } ?: ports
        items += if (!lan.connected) {
            DiagnosticCheckItem(
                id = "receiver_ports",
                title = "Receiver Port Availability",
                severity = DiagnosticSeverity.WARN,
                summary = "Skipped port probe until LAN interface is active."
            )
        } else if (blockedPorts.isEmpty()) {
            DiagnosticCheckItem(
                id = "receiver_ports",
                title = "Receiver Port Availability",
                severity = DiagnosticSeverity.PASS,
                summary = "All receiver ports available (7000, 8764, 8765, 8766)."
            )
        } else {
            DiagnosticCheckItem(
                id = "receiver_ports",
                title = "Receiver Port Availability",
                severity = DiagnosticSeverity.WARN,
                summary = "Ports unavailable or occupied: ${blockedPorts.joinToString(", ")}."
            )
        }

        val decoders = withTimeoutOrNull(timeoutPerCheckMs) { probe.probeDecoders() } ?: DecoderInventory()
        items += if (decoders.hasHardwareAvc && decoders.hasAospAacDecoder) {
            DiagnosticCheckItem(
                id = "hardware_codecs",
                title = "Hardware Video & AAC-ELD Decoders",
                severity = DiagnosticSeverity.PASS,
                summary = "HW H.264=${decoders.hasHardwareAvc}, HEVC=${decoders.hasHardwareHevc}, AV1=${decoders.hasHardwareAv1}, c2.android.aac=true, maxInstances=${decoders.maxVideoInstances}."
            )
        } else {
            DiagnosticCheckItem(
                id = "hardware_codecs",
                title = "Hardware Video & AAC-ELD Decoders",
                severity = DiagnosticSeverity.WARN,
                summary = "H.264 HW=${decoders.hasHardwareAvc}, HEVC HW=${decoders.hasHardwareHevc}, c2.android.aac=${decoders.hasAospAacDecoder}, maxInstances=${decoders.maxVideoInstances}."
            )
        }

        val batteryExempt = withTimeoutOrNull(timeoutPerCheckMs) { probe.isIgnoringBatteryOptimizations() } ?: false
        items += if (batteryExempt) {
            DiagnosticCheckItem(
                id = "battery_opt",
                title = "Android 14 Battery Optimization",
                severity = DiagnosticSeverity.PASS,
                summary = "Mirror Deck is exempt from Android 14 background sleep restrictions."
            )
        } else {
            DiagnosticCheckItem(
                id = "battery_opt",
                title = "Android 14 Battery Optimization",
                severity = DiagnosticSeverity.WARN,
                summary = "TV firmware may throttle background receivers while idle or sleeping.",
                actionHint = "Open TV App Battery Settings and set Mirror Deck to Unrestricted."
            )
        }

        items += DiagnosticCheckItem(
            id = "ap_isolation",
            title = "Client / AP Isolation Guidance",
            severity = DiagnosticSeverity.PASS,
            summary = "Ensure router AP/Guest isolation is disabled so sender devices can reach TV LAN ports directly."
        )

        val abi = withTimeoutOrNull(timeoutPerCheckMs) { probe.activeAbi() } ?: "unknown"
        val ver = withTimeoutOrNull(timeoutPerCheckMs) { probe.appVersion() } ?: BuildConfig.VERSION_NAME
        items += DiagnosticCheckItem(
            id = "abi_version",
            title = "App Version & Native ABI",
            severity = DiagnosticSeverity.PASS,
            summary = "Mirror Deck TV $ver · Native ABI: $abi"
        )

        return items
    }

    fun buildRedactedReport(
        items: List<DiagnosticCheckItem>,
        version: String,
        abi: String
    ): String {
        val raw = buildString {
            appendLine("Mirror Deck Android TV Diagnostics Report")
            appendLine("Version: ${AppLog.sanitize(version)} | ABI: ${AppLog.sanitize(abi)}")
            appendLine("---")
            for (item in items) {
                appendLine("[${item.severity.name}] ${AppLog.sanitize(item.title)}: ${AppLog.sanitize(item.summary)}")
            }
        }
        return raw.lineSequence()
            .map { line -> if (line.isBlank()) "" else AppLog.sanitize(line) }
            .joinToString("\n")
            .trim()
    }

    fun buildBatteryOptimizationIntent(context: Context): Intent {
        val settingsIntent = Intent(Settings.ACTION_IGNORE_BATTERY_OPTIMIZATION_SETTINGS)
        return if (settingsIntent.resolveActivity(context.packageManager) != null) {
            settingsIntent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        } else {
            Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS).apply {
                data = Uri.fromParts("package", context.packageName, null)
                addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
            }
        }
    }
}
