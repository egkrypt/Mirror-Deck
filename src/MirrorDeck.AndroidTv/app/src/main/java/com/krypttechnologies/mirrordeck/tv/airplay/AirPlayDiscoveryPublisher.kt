package com.krypttechnologies.mirrordeck.tv.airplay

import android.content.Context
import android.net.Network
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.net.wifi.WifiManager
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.core.DiscoveryBackend
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.nio.charset.StandardCharsets
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

sealed class DiscoveryStatus {
    data object Off : DiscoveryStatus()
    data object Starting : DiscoveryStatus()
    data class Ready(val backend: DiscoveryBackend, val advertisedName: String, val port: Int) : DiscoveryStatus()
    data class Error(val reason: String) : DiscoveryStatus()
}

object DiscoveryNaming {
    fun buildRaopServiceName(hwAddrHex: String, displayName: String): String {
        val cleanMac = hwAddrHex.uppercase().replace(":", "").take(12).ifEmpty { "024D44102030" }
        val cleanName = displayName.trim().ifEmpty { "Mirror Deck TV" }.take(63)
        return "$cleanMac@$cleanName"
    }

    fun convertTxtForNsd(rawTxt: ByteArray): Map<String, String> = DnsSdTxtParser.parse(rawTxt)
}

class AirPlayDiscoveryPublisher(context: Context) {
    private val appContext = context.applicationContext
    private val nsdManager = appContext.getSystemService(NsdManager::class.java)
    private val wifiManager = appContext.getSystemService(WifiManager::class.java)
    private val gate = Any()

    private val activeListeners = mutableListOf<NsdManager.RegistrationListener>()
    private var multicastLock: WifiManager.MulticastLock? = null

    private val _status = MutableStateFlow<DiscoveryStatus>(DiscoveryStatus.Off)
    val status: StateFlow<DiscoveryStatus> = _status.asStateFlow()

    fun start(
        backend: DiscoveryBackend,
        displayName: String,
        hwAddrHex: String,
        port: Int,
        airplayTxt: ByteArray,
        raopTxt: ByteArray,
        activeNetwork: Network?
    ): DiscoveryStatus {
        stop()
        _status.value = DiscoveryStatus.Starting

        if (backend == DiscoveryBackend.MDNSD_FALLBACK) {
            acquireMulticastLock()
            val ready = DiscoveryStatus.Ready(DiscoveryBackend.MDNSD_FALLBACK, displayName, port)
            _status.value = ready
            return ready
        }

        val mgr = nsdManager
        if (mgr == null) {
            val err = DiscoveryStatus.Error("Android NsdManager is unavailable on this device.")
            _status.value = err
            return err
        }

        val airplayAttrs = DiscoveryNaming.convertTxtForNsd(airplayTxt)
        val raopAttrs = DiscoveryNaming.convertTxtForNsd(raopTxt)
        val raopName = DiscoveryNaming.buildRaopServiceName(hwAddrHex, displayName)

        val deadline = System.nanoTime() + TimeUnit.SECONDS.toNanos(10)
        val apOk = registerServiceBlocking(deadline, mgr, displayName, "_airplay._tcp.", port, airplayAttrs, activeNetwork)
        val raopOk = if (apOk) {
            registerServiceBlocking(deadline, mgr, raopName, "_raop._tcp.", port, raopAttrs, activeNetwork)
        } else {
            false
        }

        if (!apOk || !raopOk) {
            stop()
            val err = DiscoveryStatus.Error("NSD registration timed out or was rejected (try Built-in mDNS fallback).")
            _status.value = err
            return err
        }

        val ready = DiscoveryStatus.Ready(DiscoveryBackend.AUTO_NSD, displayName, port)
        _status.value = ready
        return ready
    }

    fun stop() {
        synchronized(gate) {
            val mgr = nsdManager
            for (listener in activeListeners) {
                runCatching { mgr?.unregisterService(listener) }
            }
            activeListeners.clear()
            releaseMulticastLockLocked()
            _status.value = DiscoveryStatus.Off
        }
    }

    private fun registerServiceBlocking(
        deadline: Long,
        mgr: NsdManager,
        serviceName: String,
        serviceType: String,
        port: Int,
        attributes: Map<String, String>,
        activeNetwork: Network?
    ): Boolean {
        val info = NsdServiceInfo().apply {
            this.serviceName = serviceName
            this.serviceType = serviceType
            this.port = port
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU && activeNetwork != null) {
                runCatching { setNetwork(activeNetwork) }
            }
            for ((k, v) in attributes) {
                setAttribute(k, v)
            }
        }

        val latch = CountDownLatch(1)
        var succeeded = false
        val listener = object : NsdManager.RegistrationListener {
            override fun onServiceRegistered(registeredInfo: NsdServiceInfo) {
                succeeded = true
                latch.countDown()
            }

            override fun onRegistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {
                succeeded = false
                latch.countDown()
            }

            override fun onServiceUnregistered(serviceInfo: NsdServiceInfo) {}
            override fun onUnregistrationFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
        }

        synchronized(gate) {
            activeListeners.add(listener)
        }
        return runCatching {
            mgr.registerService(info, NsdManager.PROTOCOL_DNS_SD, listener)
            latch.await((deadline - System.nanoTime()).coerceAtLeast(0), TimeUnit.NANOSECONDS) && succeeded
        }.getOrDefault(false)
    }

    private fun acquireMulticastLock() {
        synchronized(gate) {
            if (multicastLock == null) {
                multicastLock = wifiManager?.createMulticastLock("mirrordeck:mdns")?.apply {
                    setReferenceCounted(false)
                }
            }
            runCatching {
                if (multicastLock?.isHeld == false) multicastLock?.acquire()
            }
        }
    }

    private fun releaseMulticastLockLocked() {
        runCatching {
            if (multicastLock?.isHeld == true) multicastLock?.release()
        }
    }
}
