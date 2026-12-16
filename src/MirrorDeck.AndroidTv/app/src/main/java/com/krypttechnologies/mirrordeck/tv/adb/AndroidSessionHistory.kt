package com.krypttechnologies.mirrordeck.tv.adb

import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File
import java.io.FileOutputStream
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.StandardCopyOption

@Serializable
data class AndroidTargetCandidate(
    val localId: String,
    val serial: String,
    val model: String,
    val authorized: Boolean = true,
    val wireless: Boolean = true
)

@Serializable
data class AndroidSessionEntry(
    val startedEpochMs: Long,
    val method: String,
    val deviceName: String? = null
)

/**
 * Stores only timestamp, sanitized method, and sanitized device model label — never IP addresses or keys.
 */
class AndroidSessionHistory(private val directory: File) {
    private val file: File get() = File(directory, "history.json")
    private val gate = Any()
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    fun read(): List<AndroidSessionEntry> = synchronized(gate) {
        if (!file.isFile) return emptyList()
        return try {
            val raw = file.readText(StandardCharsets.UTF_8)
            json.decodeFromString<List<AndroidSessionEntry>>(raw).take(MAX_ENTRIES)
        } catch (_: Exception) {
            emptyList()
        }
    }

    fun add(method: String, deviceName: String? = null) = synchronized(gate) {
        val safeMethod = method.trim().filterNot { Character.isISOControl(it) }.take(32).ifEmpty { "android" }
        val safeName = deviceName?.trim()?.filterNot { Character.isISOControl(it) }?.take(64)?.ifBlank { null }
        val next = (listOf(AndroidSessionEntry(System.currentTimeMillis(), safeMethod, safeName)) + read())
            .take(MAX_ENTRIES)
        directory.mkdirs()
        val tmp = File(directory, "history.json.tmp.${System.nanoTime()}")
        FileOutputStream(tmp).use { fos ->
            fos.write(json.encodeToString(next).toByteArray(StandardCharsets.UTF_8))
            fos.fd.sync()
        }
        try {
            Files.move(tmp.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE)
        } catch (_: Exception) {
            Files.move(tmp.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING)
        }
    }

    fun clear() = synchronized(gate) {
        file.delete()
    }

    companion object {
        const val MAX_ENTRIES = 50
    }
}

/**
 * Tracks known authorized Android targets so opt-in auto-reconnect triggers once per arrival
 * and re-arms only after the device disappears or disconnects.
 */
class AutoReconnectTracker {
    private val triggered = HashSet<String>()

    fun selectCandidates(
        detected: List<AndroidTargetCandidate>,
        knownTrustedIds: Set<String>,
        blockedIds: Set<String>,
        activeDeviceIds: Set<String>
    ): List<AndroidTargetCandidate> {
        val visibleIds = detected.map { it.localId.lowercase() }.toSet()
        triggered.removeAll { it !in visibleIds }

        val knownLower = knownTrustedIds.map { it.lowercase() }.toSet()
        val blockedLower = blockedIds.map { it.lowercase() }.toSet()
        val activeLower = activeDeviceIds.map { it.lowercase() }.toSet()

        val candidates = mutableListOf<AndroidTargetCandidate>()
        for (target in detected) {
            if (!target.authorized) continue
            val key = target.localId.lowercase()
            if (key in blockedLower || key !in knownLower) continue
            if (key in activeLower) {
                triggered.add(key)
                continue
            }
            if (triggered.add(key)) {
                candidates.add(target)
            }
        }
        return candidates
    }

    fun reset() {
        triggered.clear()
    }
}
