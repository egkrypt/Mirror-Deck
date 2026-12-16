package com.krypttechnologies.mirrordeck.tv.core

import java.io.File
import java.io.FileOutputStream
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.time.Instant
import java.time.ZoneOffset
import java.time.format.DateTimeFormatter
import java.util.concurrent.atomic.AtomicInteger

class AppLog(
    private val dataDirectory: File,
    maxBytes: Long = 1_048_576L,
    maxArchives: Int = 3
) {
    private val maxBytes = maxBytes.coerceAtLeast(256L)
    private val maxArchives = maxArchives.coerceIn(1, 10)
    private val gate = Any()
    private val writeFailuresCount = AtomicInteger(0)

    val logsDirectory: File get() = File(dataDirectory, "logs")
    val logFile: File get() = File(logsDirectory, "mirrordeck.log")
    val writeFailures: Int get() = writeFailuresCount.get()

    fun info(category: String, action: String, vararg fields: Pair<String, Any?>): Boolean =
        writeStructured("INF", category, action, fields)

    fun warn(category: String, action: String, vararg fields: Pair<String, Any?>): Boolean =
        writeStructured("WRN", category, action, fields)

    fun error(category: String, action: String, vararg fields: Pair<String, Any?>): Boolean =
        writeStructured("ERR", category, action, fields)

    fun writeSafe(level: String, category: String, message: String): Boolean {
        val safeLevel = if (level == "WRN" || level == "ERR") level else "INF"
        val safeCat = sanitizeToken(category, "app")
        val safeMsg = sanitize(message)
        return appendLine("${timestamp()} [$safeLevel] [$safeCat] $safeMsg")
    }

    private fun writeStructured(
        level: String,
        category: String,
        action: String,
        fields: Array<out Pair<String, Any?>>
    ): Boolean {
        val sb = StringBuilder()
        sb.append("${timestamp()} [$level] [${sanitizeToken(category, "app")}] ${sanitize(action)}")
        for ((key, value) in fields) {
            if (key.isBlank()) continue
            val safeKey = sanitizeToken(key, "field")
            var safeVal = if (key.lowercase() in SAFE_FIELD_KEYS) {
                sanitize(value?.toString() ?: "")
            } else {
                "[redacted]"
            }
            if (' ' in safeVal) {
                safeVal = "\"${safeVal.replace('"', '\'')}\""
            }
            sb.append(' ').append(safeKey).append('=').append(safeVal)
        }
        return appendLine(sb.toString())
    }

    private fun appendLine(line: String): Boolean = synchronized(gate) {
        try {
            if (!logsDirectory.exists() && !logsDirectory.mkdirs()) {
                writeFailuresCount.incrementAndGet()
                return false
            }
            if (!logsDirectory.isDirectory) {
                writeFailuresCount.incrementAndGet()
                return false
            }
            rotateIfNeededLocked()
            FileOutputStream(logFile, true).use { fos ->
                fos.write((line + "\n").toByteArray(StandardCharsets.UTF_8))
            }
            true
        } catch (_: Exception) {
            writeFailuresCount.incrementAndGet()
            false
        }
    }

    private fun rotateIfNeededLocked() {
        if (!logFile.isFile || logFile.length() < maxBytes) return
        val oldest = File(logsDirectory, "mirrordeck.log.$maxArchives")
        if (oldest.exists()) oldest.delete()
        for (i in maxArchives - 1 downTo 1) {
            val src = File(logsDirectory, "mirrordeck.log.$i")
            val dst = File(logsDirectory, "mirrordeck.log.${i + 1}")
            if (src.exists()) {
                Files.move(src.toPath(), dst.toPath(), StandardCopyOption.REPLACE_EXISTING)
            }
        }
        Files.move(
            logFile.toPath(),
            File(logsDirectory, "mirrordeck.log.1").toPath(),
            StandardCopyOption.REPLACE_EXISTING
        )
    }

    companion object {
        private const val MAX_MESSAGE_LENGTH = 512

        private val TIMESTAMP_FMT: DateTimeFormatter =
            DateTimeFormatter.ofPattern("yyyy-MM-dd HH:mm:ss.SSS").withZone(ZoneOffset.UTC)

        private val SAFE_FIELD_KEYS = setOf(
            "mode", "state", "code", "exit", "width", "height", "fps", "gpu", "bufferms",
            "forcesw", "version", "count", "durationms", "result", "reason", "preset",
            "theme", "action", "kind", "os", "arch", "session", "active", "success", "abi"
        )

        private val MAC_REGEX = Regex("""\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b""")
        private val IPV4_REGEX = Regex("""\b(?:\d{1,3}\.){3}\d{1,3}\b""")
        private val IPV6_COMPRESSED_REGEX =
            Regex("""(?<![0-9A-Fa-f:])(?:[0-9A-Fa-f]{0,4}:){1,6}:(?:[0-9A-Fa-f]{1,4}(?::[0-9A-Fa-f]{1,4}){0,5})?""")
        private val IPV6_FULL_REGEX = Regex("""\b(?:[0-9A-Fa-f]{1,4}:){3,7}[0-9A-Fa-f]{1,4}\b""")
        private val HEX_TOKEN_REGEX = Regex("""\b[0-9A-Fa-f]{32,}\b""")
        private val USER_PATH_REGEX =
            Regex("""(?:[A-Za-z]:\\Users\\|/home/|/Users/|/data/(?:user/\d+|data)/)[^\\/\s"']+""", RegexOption.IGNORE_CASE)
        private val EMAIL_REGEX = Regex("""\b[^\s@]+@[^\s@]+\.[^\s@]+\b""")
        private val ESN_REGEX = Regex("""\bNFANDROID[^\s"']+""", RegexOption.IGNORE_CASE)
        private val SECRET_KV_REGEX =
            Regex("""\b(pin|password|passcode|token|secret)\s*[:=]\s*\S+""", RegexOption.IGNORE_CASE)

        private fun timestamp(): String = TIMESTAMP_FMT.format(Instant.now())

        private fun sanitizeToken(raw: String?, fallback: String): String {
            if (raw.isNullOrBlank()) return fallback
            val sb = StringBuilder(raw.length)
            for (c in raw) {
                if (c.isLetterOrDigit() || c == '-' || c == '_' || c == '.') sb.append(c)
            }
            return if (sb.isEmpty()) fallback else sb.toString()
        }

        fun sanitize(text: String?): String {
            if (text.isNullOrEmpty()) return ""
            val flat = StringBuilder(minOf(text.length, MAX_MESSAGE_LENGTH * 2))
            for (ch in text) {
                if (ch == '\r' || ch == '\n' || ch == '\t' || Character.isISOControl(ch)) {
                    flat.append(' ')
                } else {
                    flat.append(ch)
                }
            }
            var clean = flat.toString().trim()
            clean = MAC_REGEX.replace(clean, "[mac]")
            clean = IPV4_REGEX.replace(clean, "[ip]")
            clean = IPV6_COMPRESSED_REGEX.replace(clean, "[ip]")
            clean = IPV6_FULL_REGEX.replace(clean, "[ip]")
            clean = ESN_REGEX.replace(clean, "[esn]")
            clean = SECRET_KV_REGEX.replace(clean) { m -> "${m.groupValues[1]}=[redacted]" }
            clean = HEX_TOKEN_REGEX.replace(clean, "[hash]")
            clean = USER_PATH_REGEX.replace(clean, "[userpath]")
            clean = EMAIL_REGEX.replace(clean, "[redacted]")
            return if (clean.length > MAX_MESSAGE_LENGTH) clean.substring(0, MAX_MESSAGE_LENGTH) else clean
        }
    }
}
