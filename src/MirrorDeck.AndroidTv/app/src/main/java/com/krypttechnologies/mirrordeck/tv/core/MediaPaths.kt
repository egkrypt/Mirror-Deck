package com.krypttechnologies.mirrordeck.tv.core

import java.io.File
import java.time.Instant
import java.time.ZoneId
import java.time.format.DateTimeFormatter
import java.util.Locale

object MediaPaths {
    private const val INVALID_CHARS = "<>:\"/\\|?*"
    private val STAMP_FMT: DateTimeFormatter =
        DateTimeFormatter.ofPattern("yyyy-MM-dd_HH-mm-ss", Locale.ROOT)

    fun sanitizeFileComponent(name: String?): String {
        if (name.isNullOrBlank()) return "Device"
        val trimmed = name.trim()
        val sb = StringBuilder(trimmed.length)
        var lastUnderscore = false
        for (c in trimmed) {
            if (Character.isISOControl(c) || c in INVALID_CHARS) {
                if (!lastUnderscore && sb.isNotEmpty()) {
                    sb.append('_')
                    lastUnderscore = true
                }
                continue
            }
            sb.append(c)
            lastUnderscore = (c == '_')
        }
        val cleaned = sb.toString().trim(' ', '.', '_')
        if (cleaned.isBlank()) return "Device"
        if (cleaned.length <= 48) return cleaned
        val limit = if (Character.isHighSurrogate(cleaned[47])) 47 else 48
        return cleaned.substring(0, limit).trimEnd(' ', '.', '_')
    }

    fun buildCaptureFileName(
        deviceName: String?,
        extension: String,
        timestampEpochMs: Long = System.currentTimeMillis(),
        zoneId: ZoneId = ZoneId.systemDefault()
    ): String {
        val ext = if (extension.startsWith(".")) extension else ".$extension"
        val safeDevice = sanitizeFileComponent(deviceName)
        val stamp = STAMP_FMT.format(Instant.ofEpochMilli(timestampEpochMs).atZone(zoneId))
        return "${safeDevice}_${stamp}${ext}"
    }

    fun uniqueFile(
        directory: File,
        deviceName: String?,
        extension: String,
        timestampEpochMs: Long = System.currentTimeMillis(),
        zoneId: ZoneId = ZoneId.systemDefault()
    ): File {
        directory.mkdirs()
        val ext = if (extension.startsWith(".")) extension else ".$extension"
        val safeDevice = sanitizeFileComponent(deviceName)
        val stamp = STAMP_FMT.format(Instant.ofEpochMilli(timestampEpochMs).atZone(zoneId))
        val stem = "${safeDevice}_$stamp"
        var candidate = File(directory, stem + ext)
        var index = 1
        while (candidate.exists()) {
            candidate = File(directory, "$stem-$index$ext")
            index++
        }
        return candidate
    }
}
