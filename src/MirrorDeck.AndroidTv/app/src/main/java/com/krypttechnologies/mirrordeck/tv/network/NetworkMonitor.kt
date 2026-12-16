package com.krypttechnologies.mirrordeck.tv.network

import android.content.Context
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.NetworkRequest
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.net.Inet4Address

enum class LanTransport(val priority: Int) {
    ETHERNET(2),
    WIFI(1),
    NONE(0)
}

data class LanCandidate(
    val transport: LanTransport,
    val ipv4: String,
    val interfaceName: String = "",
    val networkHandle: Long = 0L
)

data class LanState(
    val connected: Boolean = false,
    val transport: LanTransport = LanTransport.NONE,
    val ipv4: String = "",
    val isPrivateRfc1918: Boolean = false,
    val vpnActive: Boolean = false,
    val activeNetwork: Network? = null
) {
    fun canReceive(): Boolean = connected && isPrivateRfc1918 &&
        transport != LanTransport.NONE && NetworkClassifier.isPrivateRfc1918Ipv4(ipv4)
}

object NetworkClassifier {
    fun isPrivateRfc1918Ipv4(ip: String?): Boolean {
        if (ip.isNullOrBlank()) return false
        val parts = ip.trim().split('.')
        if (parts.size != 4) return false
        val octets = parts.map { it.toIntOrNull() ?: return false }
        if (octets.any { it !in 0..255 }) return false
        val a = octets[0]
        val b = octets[1]
        return a == 10 ||
            (a == 172 && b in 16..31) ||
            (a == 192 && b == 168)
    }

    fun selectPreferredLan(candidates: List<LanCandidate>): LanCandidate? {
        if (candidates.isEmpty()) return null
        return candidates
            .filter { it.transport != LanTransport.NONE && isPrivateRfc1918Ipv4(it.ipv4) }
            .maxWithOrNull(compareBy<LanCandidate>({ it.transport.priority }, { it.interfaceName }))
    }
}

class NetworkMonitor(context: Context) {
    private val connectivityManager =
        context.applicationContext.getSystemService(ConnectivityManager::class.java)
    private val gate = Any()
    private val networks = LinkedHashMap<Long, Pair<Network, NetworkCapabilities>>()
    private var registered = false

    private val _state = MutableStateFlow(LanState())
    val state: StateFlow<LanState> = _state.asStateFlow()

    private val callback = object : ConnectivityManager.NetworkCallback() {
        override fun onAvailable(network: Network) {
            updateNetwork(network, connectivityManager?.getNetworkCapabilities(network))
        }

        override fun onCapabilitiesChanged(network: Network, networkCapabilities: NetworkCapabilities) {
            updateNetwork(network, networkCapabilities)
        }

        override fun onLinkPropertiesChanged(network: Network, linkProperties: android.net.LinkProperties) {
            updateNetwork(network, connectivityManager?.getNetworkCapabilities(network))
        }

        override fun onLost(network: Network) {
            synchronized(gate) {
                networks.remove(network.networkHandle)
                recomputeLocked()
            }
        }
    }

    fun start() {
        synchronized(gate) {
            if (registered || connectivityManager == null) return
            val request = NetworkRequest.Builder()
                .addTransportType(NetworkCapabilities.TRANSPORT_ETHERNET)
                .addTransportType(NetworkCapabilities.TRANSPORT_WIFI)
                .addTransportType(NetworkCapabilities.TRANSPORT_VPN)
                .build()
            runCatching {
                connectivityManager.registerNetworkCallback(request, callback)
                registered = true
                connectivityManager.activeNetwork?.let { net ->
                    connectivityManager.getNetworkCapabilities(net)?.let { caps ->
                        networks[net.networkHandle] = net to caps
                    }
                }
                recomputeLocked()
            }
        }
    }

    fun stop() {
        synchronized(gate) {
            if (!registered || connectivityManager == null) return
            runCatching { connectivityManager.unregisterNetworkCallback(callback) }
            networks.clear()
            registered = false
            _state.value = LanState()
        }
    }

    fun refreshNow(): LanState {
        synchronized(gate) {
            recomputeLocked()
            return _state.value
        }
    }

    private fun updateNetwork(network: Network, caps: NetworkCapabilities?) {
        if (caps == null) return
        synchronized(gate) {
            networks[network.networkHandle] = network to caps
            recomputeLocked()
        }
    }

    private fun recomputeLocked() {
        val cm = connectivityManager ?: return
        var vpnActive = false
        val candidates = mutableListOf<LanCandidate>()
        val handleToNetwork = LinkedHashMap<Long, Network>()

        for ((handle, pair) in networks) {
            val (net, caps) = pair
            if (caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) {
                vpnActive = true
                continue
            }
            val transport = when {
                caps.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET) -> LanTransport.ETHERNET
                caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) -> LanTransport.WIFI
                else -> LanTransport.NONE
            }
            if (transport == LanTransport.NONE) continue
            val linkProps = cm.getLinkProperties(net) ?: continue
            val ipv4 = linkProps.linkAddresses
                .asSequence()
                .map { it.address }
                .filterIsInstance<Inet4Address>()
                .mapNotNull { it.hostAddress }
                .firstOrNull { NetworkClassifier.isPrivateRfc1918Ipv4(it) }
                ?: continue

            handleToNetwork[handle] = net
            candidates.add(
                LanCandidate(
                    transport = transport,
                    ipv4 = ipv4,
                    interfaceName = linkProps.interfaceName ?: "",
                    networkHandle = handle
                )
            )
        }

        val best = NetworkClassifier.selectPreferredLan(candidates)
        _state.value = if (best != null) {
            LanState(
                connected = true,
                transport = best.transport,
                ipv4 = best.ipv4,
                isPrivateRfc1918 = true,
                vpnActive = vpnActive,
                activeNetwork = handleToNetwork[best.networkHandle]
            )
        } else {
            LanState(
                connected = false,
                transport = LanTransport.NONE,
                ipv4 = "",
                isPrivateRfc1918 = false,
                vpnActive = vpnActive,
                activeNetwork = null
            )
        }
    }
}
