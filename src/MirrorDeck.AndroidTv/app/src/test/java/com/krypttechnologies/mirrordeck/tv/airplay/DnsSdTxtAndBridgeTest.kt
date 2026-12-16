package com.krypttechnologies.mirrordeck.tv.airplay

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import java.io.ByteArrayOutputStream
import java.nio.charset.StandardCharsets

class DnsSdTxtAndBridgeTest {

    @Test
    fun `parses valid AirPlay and RAOP length-prefixed DNS-SD TXT records`() {
        val raw = encodeTxt(
            "deviceid=02:4D:44:10:20:30",
            "features=0x5A7FFEE6,0x0",
            "model=AppleTV3,2",
            "pk=",
            "flagOnly"
        )
        val map = DnsSdTxtParser.parse(raw)
        assertEquals("02:4D:44:10:20:30", map["deviceid"])
        assertEquals("0x5A7FFEE6,0x0", map["features"])
        assertEquals("AppleTV3,2", map["model"])
        assertEquals("", map["pk"])
        assertEquals("", map["flagOnly"])
    }

    @Test
    fun `rejects truncated or empty-key DNS-SD TXT buffers cleanly`() {
        val truncated = byteArrayOf(10, 'a'.code.toByte(), '='.code.toByte(), '1'.code.toByte())
        assertTrue(DnsSdTxtParser.parse(truncated).isEmpty())

        val emptyKey = encodeTxt("=bad")
        assertTrue(DnsSdTxtParser.parse(emptyKey).isEmpty())
    }

    @Test
    fun `clamps AirPlay native video configuration within safe hardware limits`() {
        val cfg = AirPlayNativeConfig(maxWidth = 9999, maxHeight = 100, maxFps = 120)
        assertEquals(3840, cfg.maxWidth)
        assertEquals(480, cfg.maxHeight)
        assertEquals(60, cfg.maxFps)
    }

    private fun encodeTxt(vararg entries: String): ByteArray {
        val out = ByteArrayOutputStream()
        for (entry in entries) {
            val bytes = entry.toByteArray(StandardCharsets.UTF_8)
            out.write(bytes.size)
            out.write(bytes)
        }
        return out.toByteArray()
    }
}
