package com.krypttechnologies.mirrordeck.tv.network

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit

class LanClientsTest {
    @Test
    fun `stop closes open connections and overload cannot spawn more workers`() {
        val registry = LanClients(limit = 1)
        val started = CountDownLatch(1)
        val ended = CountDownLatch(1)
        ServerSocket(0, 2, InetAddress.getLoopbackAddress()).use { server ->
            Socket(server.inetAddress, server.localPort).use { first ->
                first.soTimeout = 2000
                registry.serve(server.accept(), "first", { true }) {
                    started.countDown()
                    try { it.getInputStream().read() } finally { ended.countDown() }
                }
                assertTrue(started.await(2, TimeUnit.SECONDS))
                Socket(server.inetAddress, server.localPort).use { second ->
                    second.soTimeout = 2000
                    registry.serve(server.accept(), "second", { true }) { it.getOutputStream().write(1) }
                    assertEquals(-1, second.getInputStream().read())
                }
                registry.closeAll()
                assertEquals(-1, first.getInputStream().read())
                assertTrue(ended.await(2, TimeUnit.SECONDS))
            }
        }
    }
}
