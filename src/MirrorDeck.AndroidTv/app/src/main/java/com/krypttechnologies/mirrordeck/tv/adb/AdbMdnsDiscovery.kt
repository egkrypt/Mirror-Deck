package com.krypttechnologies.mirrordeck.tv.adb

import android.content.Context
import android.net.nsd.NsdManager
import android.net.nsd.NsdServiceInfo
import android.os.Build
import com.krypttechnologies.mirrordeck.tv.network.NetworkClassifier
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.net.Inet4Address
import java.util.concurrent.Executors

enum class AdbServiceKind(val nsdType: String) {
    PAIRING("_adb-tls-pairing._tcp."),
    CONNECT("_adb-tls-connect._tcp.")
}

data class DiscoveredAdbService(
    val serviceName: String,
    val host: String,
    val port: Int,
    val kind: AdbServiceKind
)

class AdbMdnsDiscovery(context: Context) {
    private val nsdManager = context.applicationContext.getSystemService(NsdManager::class.java)
    private val executor = Executors.newSingleThreadExecutor()
    private val gate = Any()
    private val discovered = LinkedHashMap<String, DiscoveredAdbService>()
    private var pairingListener: NsdManager.DiscoveryListener? = null
    private var connectListener: NsdManager.DiscoveryListener? = null

    private val _services = MutableStateFlow<List<DiscoveredAdbService>>(emptyList())
    val services: StateFlow<List<DiscoveredAdbService>> = _services.asStateFlow()

    fun start() {
        val mgr = nsdManager ?: return
        synchronized(gate) {
            if (pairingListener == null) {
                pairingListener = createDiscoveryListener(mgr, AdbServiceKind.PAIRING).also {
                    runCatching { mgr.discoverServices(AdbServiceKind.PAIRING.nsdType, NsdManager.PROTOCOL_DNS_SD, it) }
                }
            }
            if (connectListener == null) {
                connectListener = createDiscoveryListener(mgr, AdbServiceKind.CONNECT).also {
                    runCatching { mgr.discoverServices(AdbServiceKind.CONNECT.nsdType, NsdManager.PROTOCOL_DNS_SD, it) }
                }
            }
        }
    }

    fun stop() {
        val mgr = nsdManager ?: return
        synchronized(gate) {
            pairingListener?.let { runCatching { mgr.stopServiceDiscovery(it) } }
            connectListener?.let { runCatching { mgr.stopServiceDiscovery(it) } }
            pairingListener = null
            connectListener = null
            discovered.clear()
            _services.value = emptyList()
        }
    }

    private fun createDiscoveryListener(mgr: NsdManager, kind: AdbServiceKind): NsdManager.DiscoveryListener =
        object : NsdManager.DiscoveryListener {
            override fun onDiscoveryStarted(serviceType: String) {}
            override fun onDiscoveryStopped(serviceType: String) {}
            override fun onStartDiscoveryFailed(serviceType: String, errorCode: Int) {}
            override fun onStopDiscoveryFailed(serviceType: String, errorCode: Int) {}

            override fun onServiceFound(serviceInfo: NsdServiceInfo) {
                resolveService(mgr, serviceInfo, kind)
            }

            override fun onServiceLost(serviceInfo: NsdServiceInfo) {
                synchronized(gate) {
                    discovered.remove(keyOf(kind, serviceInfo.serviceName))
                    _services.value = discovered.values.toList()
                }
            }
        }

    private fun resolveService(mgr: NsdManager, info: NsdServiceInfo, kind: AdbServiceKind) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE) {
            runCatching {
                mgr.registerServiceInfoCallback(
                    info,
                    executor,
                    object : NsdManager.ServiceInfoCallback {
                        override fun onServiceInfoCallbackRegistrationFailed(errorCode: Int) {}
                        override fun onServiceUpdated(updated: NsdServiceInfo) {
                            val ipv4 = updated.hostAddresses
                                .filterIsInstance<Inet4Address>()
                                .mapNotNull { it.hostAddress }
                                .firstOrNull { NetworkClassifier.isPrivateRfc1918Ipv4(it) }
                            val port = updated.port
                            if (ipv4 != null && port in 1..65535) {
                                addOrUpdate(updated.serviceName, ipv4, port, kind)
                            }
                            runCatching { mgr.unregisterServiceInfoCallback(this) }
                        }

                        override fun onServiceLost() {}
                        override fun onServiceInfoCallbackUnregistered() {}
                    }
                )
            }
        } else {
            @Suppress("DEPRECATION")
            runCatching {
                mgr.resolveService(
                    info,
                    object : NsdManager.ResolveListener {
                        override fun onResolveFailed(serviceInfo: NsdServiceInfo, errorCode: Int) {}
                        override fun onServiceResolved(resolved: NsdServiceInfo) {
                            val ipv4 = (resolved.host as? Inet4Address)?.hostAddress
                            val port = resolved.port
                            if (ipv4 != null && NetworkClassifier.isPrivateRfc1918Ipv4(ipv4) && port in 1..65535) {
                                addOrUpdate(resolved.serviceName, ipv4, port, kind)
                            }
                        }
                    }
                )
            }
        }
    }

    private fun addOrUpdate(name: String, host: String, port: Int, kind: AdbServiceKind) {
        synchronized(gate) {
            discovered[keyOf(kind, name)] = DiscoveredAdbService(
                serviceName = name,
                host = host,
                port = port,
                kind = kind
            )
            _services.value = discovered.values.toList()
        }
    }

    private fun keyOf(kind: AdbServiceKind, name: String): String = "${kind.name}|$name"
}
