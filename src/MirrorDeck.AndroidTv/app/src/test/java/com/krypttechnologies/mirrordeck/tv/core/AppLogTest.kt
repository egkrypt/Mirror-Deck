package com.krypttechnologies.mirrordeck.tv.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertFalse
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.File
import java.nio.charset.StandardCharsets

class AppLogTest {

    @Test
    fun `scrubs PII IPv4 IPv6 MAC ESN hashes paths emails and newline injection`() {
        val dirty = "connect 192.168.1.42 fe80::1ff:fe23:4567:890a AA:BB:CC:11:22:33 " +
            "deadbeef0123456789abcdef0123456789abcdef C:\\Users\\Alice\\secret.txt " +
            "/data/user/0/com.example/files/key alice@example.com " +
            "NFANDROID2-TEST-REDACTED-1234 pin=4829 password=hunter2\r\nFAKE [ERR] line"

        val clean = AppLog.sanitize(dirty)
        assertFalse(clean.contains("192.168.1.42"))
        assertFalse(clean.contains("fe80::1ff"))
        assertFalse(clean.contains("AA:BB:CC:11:22:33"))
        assertFalse(clean.contains("deadbeef01234567"))
        assertFalse(clean.contains("Alice"))
        assertFalse(clean.contains("com.example"))
        assertFalse(clean.contains("alice@example.com"))
        assertFalse(clean.contains("NFANDROID2-TEST-REDACTED-1234"))
        assertFalse(clean.contains("4829"))
        assertFalse(clean.contains("hunter2"))
        assertFalse(clean.contains('\n'))
        assertFalse(clean.contains('\r'))
    }

    @Test
    fun `rotates bounded archives and handles I O collisions without throwing`(@TempDir dir: File) {
        val log = AppLog(dir, maxBytes = 256L, maxArchives = 2)
        repeat(25) { idx ->
            assertTrue(
                log.info(
                    "airplay",
                    "session_tick",
                    "state" to "Connected",
                    "count" to idx,
                    "deviceName" to "Sensitive Phone Name"
                )
            )
        }
        assertTrue(log.logFile.isFile)
        assertTrue(File(log.logsDirectory, "mirrordeck.log.1").isFile)
        val combined = listOf(log.logFile, File(log.logsDirectory, "mirrordeck.log.1"))
            .filter { it.isFile }
            .joinToString("\n") { it.readText(StandardCharsets.UTF_8) }
        assertTrue(combined.contains("deviceName=[redacted]"))
        assertFalse(combined.contains("Sensitive Phone Name"))

        // Directory collision instead of logs dir should fail gracefully without throwing
        val blockedDir = File(dir, "blocked")
        blockedDir.mkdirs()
        File(blockedDir, "logs").writeText("collision", StandardCharsets.UTF_8)
        val broken = AppLog(blockedDir)
        assertFalse(broken.error("app", "fail"))
        assertEquals(1, broken.writeFailures)
    }
}
