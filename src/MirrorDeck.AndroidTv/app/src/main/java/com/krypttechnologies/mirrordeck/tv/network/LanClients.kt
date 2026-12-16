package com.krypttechnologies.mirrordeck.tv.network

import java.net.Socket
import kotlin.concurrent.thread

/** Bound the number of client workers and close accepted sockets along with the listener. */
internal class LanClients(private val limit: Int = 8) {
    private val clients = mutableSetOf<Socket>()

    fun serve(client: Socket, name: String, listening: () -> Boolean, handle: (Socket) -> Unit) {
        val peer = client.inetAddress
        val allowed = NetworkClassifier.isPrivateRfc1918Ipv4(peer?.hostAddress) ||
            (peer?.isLoopbackAddress == true && client.localAddress.isLoopbackAddress)
        synchronized(clients) {
            if (!allowed || !listening() || clients.size >= limit) {
                client.close()
                return
            }
            clients.add(client)
        }
        thread(isDaemon = true, name = name) {
            try {
                client.use { if (listening()) handle(it) }
            } catch (_: java.io.IOException) {
                // Normal socket shutdown, including disconnects during TLS negotiation.
            } finally {
                synchronized(clients) { clients.remove(client) }
            }
        }
    }

    fun closeAll() {
        val active = synchronized(clients) { clients.toList().also { clients.clear() } }
        active.forEach { runCatching { it.close() } }
    }
}
