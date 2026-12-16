package com.krypttechnologies.mirrordeck.tv.core

import android.content.res.AssetManager
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.io.File
import java.nio.charset.StandardCharsets

@Serializable
data class VrHeadsetProfile(
    val id: String,
    val displayName: String,
    val vendor: String,
    val aliases: List<String> = emptyList(),
    val transport: String = "ADB",
    val supportLevel: String = "Experimental",
    val left: String? = null,
    val right: String? = null,
    val defaultPreset: String = "Balanced",
    val steps: List<String> = emptyList(),
    val knownIssues: List<String> = emptyList()
) {
    val label: String
        get() = if (vendor == "Meta") "Meta $displayName" else displayName
}

object VrProfileCatalog {
    private val json = Json { ignoreUnknownKeys = true }
    private val NON_ALNUM = Regex("[^A-Za-z0-9]")
    private val CROP_REGEX = Regex("^[0-9]{1,5}(:[0-9]{1,5}){3}$")

    fun loadFromDirectory(dir: File): List<VrHeadsetProfile> {
        if (!dir.isDirectory) return emptyList()
        val parsed = dir.listFiles { f -> f.isFile && f.extension == "json" }
            ?.map { file -> json.decodeFromString(VrHeadsetProfile.serializer(), file.readText(StandardCharsets.UTF_8)) }
            ?: emptyList()
        return sortProfiles(parsed)
    }

    fun loadFromAssets(assets: AssetManager, folder: String = "profiles"): List<VrHeadsetProfile> {
        val entries = assets.list(folder)?.filter { it.endsWith(".json") }.orEmpty()
        val parsed = entries.mapNotNull { fileName ->
            runCatching {
                assets.open("$folder/$fileName").use { stream ->
                    json.decodeFromString(
                        VrHeadsetProfile.serializer(),
                        stream.readBytes().toString(StandardCharsets.UTF_8)
                    )
                }
            }.getOrNull()
        }
        return sortProfiles(parsed)
    }

    fun detect(profiles: List<VrHeadsetProfile>, model: String?): VrHeadsetProfile? {
        if (model.isNullOrBlank()) return null
        val targetKey = normalizeKey(model)
        if (targetKey.isEmpty()) return null
        return profiles.firstOrNull { p ->
            p.transport.equals("ADB", ignoreCase = true) &&
                (p.aliases + p.displayName + p.label).any { candidate -> normalizeKey(candidate) == targetKey }
        }
    }

    fun isValidCrop(crop: String?): Boolean {
        if (crop.isNullOrBlank() || !CROP_REGEX.matches(crop.trim())) return false
        val parts = crop.trim().split(':').map { it.toIntOrNull() ?: return false }
        if (parts.size != 4) return false
        val w = parts[0]
        val h = parts[1]
        val x = parts[2]
        val y = parts[3]
        return w >= 16 && h >= 16 && (w + x) <= 16384 && (h + y) <= 16384
    }

    private fun normalizeKey(s: String): String = NON_ALNUM.replace(s, "").uppercase()

    private fun sortProfiles(profiles: List<VrHeadsetProfile>): List<VrHeadsetProfile> =
        profiles.sortedWith(
            compareBy<VrHeadsetProfile>(
                { it.vendor != "Meta" },
                { it.id == "generic" },
                { it.id }
            )
        )
}
