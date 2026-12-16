package com.krypttechnologies.mirrordeck.tv.network

import com.krypttechnologies.mirrordeck.tv.BootReceiver
import com.krypttechnologies.mirrordeck.tv.airplay.DiscoveryNaming
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test

class NetworkAndDiscoveryTest {

    @Test
    fun `receiver fails closed on lost or invalid networks`() {
        val ready = LanState(true, LanTransport.WIFI, "192.168.1.23", true)
        assertTrue(ready.canReceive())
        assertTrue(ready.copy(transport = LanTransport.ETHERNET).canReceive())
        assertFalse(LanState().canReceive())
        assertFalse(ready.copy(connected = false).canReceive())
        assertFalse(ready.copy(ipv4 = "").canReceive())
        assertFalse(ready.copy(ipv4 = "203.0.113.5").canReceive())
        assertFalse(ready.copy(transport = LanTransport.NONE).canReceive())
    }

    @Test
    fun `classifies private RFC1918 IPv4 addresses and prefers Ethernet over Wi-Fi`() {
        assertTrue(NetworkClassifier.isPrivateRfc1918Ipv4("10.0.0.15"))
        assertTrue(NetworkClassifier.isPrivateRfc1918Ipv4("172.16.4.20"))
        assertTrue(NetworkClassifier.isPrivateRfc1918Ipv4("172.31.255.1"))
        assertTrue(NetworkClassifier.isPrivateRfc1918Ipv4("192.168.1.42"))

        assertFalse(NetworkClassifier.isPrivateRfc1918Ipv4("172.32.0.1"))
        assertFalse(NetworkClassifier.isPrivateRfc1918Ipv4("169.254.10.1"))
        assertFalse(NetworkClassifier.isPrivateRfc1918Ipv4("127.0.0.1"))
        assertFalse(NetworkClassifier.isPrivateRfc1918Ipv4("8.8.8.8"))

        val preferred = NetworkClassifier.selectPreferredLan(
            listOf(
                LanCandidate(LanTransport.WIFI, "192.168.1.25", "wlan0", 1L),
                LanCandidate(LanTransport.ETHERNET, "192.168.1.10", "eth0", 2L),
                LanCandidate(LanTransport.ETHERNET, "169.254.1.5", "eth1", 3L)
            )
        )
        assertEquals(LanTransport.ETHERNET, preferred?.transport)
        assertEquals("192.168.1.10", preferred?.ipv4)

        assertNull(
            NetworkClassifier.selectPreferredLan(
                listOf(LanCandidate(LanTransport.WIFI, "8.8.8.8", "wlan0", 1L))
            )
        )
    }

    @Test
    fun `formats RAOP service name and enforces boot autostart default off`() {
        assertEquals("024D44102030@Living Room TV", DiscoveryNaming.buildRaopServiceName("02:4d:44:10:20:30", "Living Room TV"))

        val defaults = AppSettings()
        assertFalse(BootReceiver.shouldAutoStartOnBoot(defaults))
        assertTrue(BootReceiver.shouldAutoStartOnBoot(defaults.copy(startOnBoot = true, airPlayEnabled = true)))
        assertFalse(BootReceiver.shouldAutoStartOnBoot(defaults.copy(startOnBoot = true, airPlayEnabled = false, airPlayAudioOnlyEnabled = false)))
    }
}
