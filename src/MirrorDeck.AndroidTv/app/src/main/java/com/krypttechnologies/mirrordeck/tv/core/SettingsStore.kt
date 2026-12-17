package com.krypttechnologies.mirrordeck.tv.core

import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import java.io.File
import java.io.FileOutputStream
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.nio.file.StandardCopyOption
import java.security.MessageDigest

enum class ReceiverMode {
    AIRPLAY,
    ANDROID,
    VR,
    PC_WEBRTC,
    PC_LAN,
    UVC_HDMI
}

enum class AirPlayPinMode {
    OFF,
    FIRST_TIME,
    EVERY_TIME,
    PASSWORD
}

enum class DiscoveryBackend {
    AUTO_NSD,
    MDNSD_FALLBACK
}

enum class CleanFeedChroma {
    BLACK,
    CHROMA_GREEN,
    CHROMA_BLUE;

    fun hexColor(): String = when (this) {
        BLACK -> "#000000"
        CHROMA_GREEN -> "#00FF00"
        CHROMA_BLUE -> "#0000FF"
    }
}

@Serializable
data class DeviceViewPrefs(
    val rotation: Int = 0,
    val fill: Int = 0,
    val zoom: Int = 100
) {
    fun validated(): DeviceViewPrefs = DeviceViewPrefs(
        rotation = if (rotation in setOf(0, 90, 180, 270)) rotation else 0,
        fill = if (fill in 0..3) fill else 0,
        zoom = zoom.coerceIn(50, 400)
    )
}

@Serializable
data class AccessPolicySettings(
    val pinMode: AirPlayPinMode = AirPlayPinMode.FIRST_TIME,
    val requireApproval: Boolean = true,
    val askEveryTime: Boolean = false,
    val allowListOnly: Boolean = false
)

enum class AccessDecision {
    ALLOW,
    PROMPT,
    DENY_BLOCKED,
    DENY_NOT_ALLOWED
}

object AccessPolicy {
    fun evaluate(
        isBlocked: Boolean,
        isTrusted: Boolean,
        allowListOnly: Boolean,
        askEveryTime: Boolean
    ): AccessDecision {
        if (isBlocked) return AccessDecision.DENY_BLOCKED
        if (allowListOnly && !isTrusted) return AccessDecision.DENY_NOT_ALLOWED
        if (isTrusted && !askEveryTime) return AccessDecision.ALLOW
        return AccessDecision.PROMPT
    }
}

@Serializable
data class AppSettings(
    val schemaVersion: Int = CURRENT_SCHEMA_VERSION,
    val receiverName: String = "Mirror Deck TV",
    val airPlayEnabled: Boolean = true,
    val airPlayAudioOnlyEnabled: Boolean = false,
    val pcWebRtcEnabled: Boolean = true,
    val pcCastRequirePin: Boolean = false,
    val pcLanStreamEnabled: Boolean = false,
    val companionEnabled: Boolean = true,
    val companionRequirePin: Boolean = false,
    val autoAdvertisedDisplay: Boolean = true,
    val maxWidth: Int = 3840,
    val maxHeight: Int = 2160,
    val maxFps: Int = 60,
    val allowH265: Boolean = true,
    val lowLatency: Boolean = true,
    val videoMbps: Int = 12,
    val videoBufferMs: Int = 50,
    val airPlayAudioBufferMs: Int = 220,
    val preset: QualityPreset = QualityPreset.BALANCED,
    val accessPolicy: AccessPolicySettings = AccessPolicySettings(),
    val discoveryBackend: DiscoveryBackend = DiscoveryBackend.AUTO_NSD,
    val keepAwake: Boolean = true,
    val startOnBoot: Boolean = false,
    val autoCheckUpdates: Boolean = false,
    val updateCheckPrompted: Boolean = false,
    val lastSeenWhatsNewVersion: String = "",
    val activeThemeId: String = "default",
    val activeLayoutId: String = "default",
    val cleanFeedChroma: CleanFeedChroma = CleanFeedChroma.BLACK,
    val cleanFeedWidth: Int = 1920,
    val cleanFeedHeight: Int = 1080,
    val autoReconnectKnownAndroid: Boolean = false,
    val androidClipboardSync: Boolean = true,
    val androidTurnScreenOff: Boolean = false,
    val androidStayAwake: Boolean = false,
    val keyMappingEnabled: Boolean = false,
    val activeKeyMapId: String = "",
    val hotkeys: Map<String, String> = emptyMap(),
    val devices: Map<String, DeviceViewPrefs> = emptyMap()
) {
    fun applyPreset(target: QualityPreset): AppSettings = when (target) {
        QualityPreset.PERFORMANCE -> copy(
            preset = QualityPreset.PERFORMANCE,
            videoMbps = 6,
            videoBufferMs = 0,
            maxWidth = 1280,
            maxHeight = 720,
            maxFps = 30,
            allowH265 = false,
            lowLatency = true,
            airPlayAudioBufferMs = 150
        )

        QualityPreset.BALANCED -> copy(
            preset = QualityPreset.BALANCED,
            videoMbps = 12,
            videoBufferMs = 50,
            maxWidth = 1920,
            maxHeight = 1080,
            maxFps = 60,
            allowH265 = false,
            lowLatency = true,
            airPlayAudioBufferMs = 220
        )

        QualityPreset.QUALITY -> copy(
            preset = QualityPreset.QUALITY,
            videoMbps = 24,
            videoBufferMs = 90,
            maxWidth = 2560,
            maxHeight = 1440,
            maxFps = 60,
            allowH265 = true,
            lowLatency = false,
            airPlayAudioBufferMs = 260
        )

        QualityPreset.ULTRA -> copy(
            preset = QualityPreset.ULTRA,
            videoMbps = 40,
            videoBufferMs = 120,
            maxWidth = 3840,
            maxHeight = 2160,
            maxFps = 60,
            allowH265 = true,
            lowLatency = false,
            airPlayAudioBufferMs = 300
        )

        QualityPreset.CUSTOM -> copy(preset = QualityPreset.CUSTOM)
    }

    fun getDeviceView(mode: ReceiverMode, deviceId: String): DeviceViewPrefs {
        if (deviceId.isBlank()) return DeviceViewPrefs()
        return devices[deviceKey(mode, deviceId)]?.validated() ?: DeviceViewPrefs()
    }

    fun saveDeviceView(mode: ReceiverMode, deviceId: String, view: DeviceViewPrefs): AppSettings {
        if (deviceId.isBlank()) return this
        val next = devices.toMutableMap()
        next[deviceKey(mode, deviceId)] = view.validated()
        return copy(devices = next)
    }

    fun forgetDevice(mode: ReceiverMode, deviceId: String): AppSettings {
        if (deviceId.isBlank()) return this
        val next = devices.toMutableMap()
        next.remove(deviceKey(mode, deviceId))
        return copy(devices = next)
    }

    fun clearAllDevices(): AppSettings = copy(devices = emptyMap())

    fun normalized(): AppSettings = copy(
        receiverName = normalizeDisplayName(receiverName),
        maxWidth = maxWidth.coerceIn(640, 3840),
        maxHeight = maxHeight.coerceIn(480, 2160),
        maxFps = maxFps.coerceIn(15, 60),
        videoMbps = videoMbps.coerceIn(1, 100),
        videoBufferMs = videoBufferMs.coerceIn(0, 500),
        airPlayAudioBufferMs = airPlayAudioBufferMs.coerceIn(80, 500),
        cleanFeedWidth = cleanFeedWidth.coerceIn(640, 3840),
        cleanFeedHeight = cleanFeedHeight.coerceIn(360, 2160)
    )

    companion object {
        const val CURRENT_SCHEMA_VERSION = 2

        fun deviceKey(mode: ReceiverMode, deviceId: String): String {
            val digest = MessageDigest.getInstance("SHA-256")
                .digest("${mode.name}|${deviceId.trim()}".toByteArray(StandardCharsets.UTF_8))
            return digest.joinToString("") { "%02X".format(it) }
        }

        fun normalizeDisplayName(name: String?, fallback: String = "Mirror Deck TV"): String {
            fun clean(raw: String?): String {
                if (raw.isNullOrBlank()) return ""
                val filtered = raw.trim().filterNot { Character.isISOControl(it) }
                return if (filtered.length <= 63) filtered else filtered.substring(0, 63).trim()
            }
            val cleaned = clean(name)
            if (cleaned.isNotEmpty()) return cleaned
            val fb = clean(fallback)
            return fb.ifEmpty { "Mirror Deck TV" }
        }
    }
}

data class LoadedSettings(
    val settings: AppSettings,
    val fromNewerSchema: Boolean = false
)

class SettingsStore(
    val dataDirectory: File
) {
    private val gate = Any()
    private val settingsFile: File get() = File(dataDirectory, "settings.json")
    private var preservedUnknownFields: Map<String, JsonElement> = emptyMap()
    private var newerSchemaLocked: Boolean = false

    private val json = Json {
        prettyPrint = true
        encodeDefaults = true
        ignoreUnknownKeys = true
    }

    fun loadWithStatus(): LoadedSettings = synchronized(gate) {
        if (!settingsFile.isFile) {
            preservedUnknownFields = emptyMap()
            newerSchemaLocked = false
            return LoadedSettings(AppSettings().normalized(), fromNewerSchema = false)
        }
        return try {
            val raw = settingsFile.readText(StandardCharsets.UTF_8)
            val parsedObj = json.parseToJsonElement(raw).jsonObject
            val fileVersion = parsedObj["schemaVersion"]?.jsonPrimitive?.intOrNull
                ?: parsedObj["settingsVersion"]?.jsonPrimitive?.intOrNull
                ?: 1

            if (fileVersion > AppSettings.CURRENT_SCHEMA_VERSION) {
                newerSchemaLocked = true
                val decoded = json.decodeFromString<AppSettings>(raw).normalized()
                return LoadedSettings(decoded, fromNewerSchema = true)
            }

            newerSchemaLocked = false
            val knownKeys = json.encodeToJsonElement(AppSettings.serializer(), AppSettings()).jsonObject.keys
            preservedUnknownFields = parsedObj.filterKeys { it !in knownKeys }
            val decoded = json.decodeFromString<AppSettings>(raw)
            val migrated = decoded.copy(schemaVersion = AppSettings.CURRENT_SCHEMA_VERSION).normalized()
            LoadedSettings(migrated, fromNewerSchema = false)
        } catch (_: Exception) {
            preservedUnknownFields = emptyMap()
            newerSchemaLocked = false
            LoadedSettings(AppSettings().normalized(), fromNewerSchema = false)
        }
    }

    fun load(): AppSettings = loadWithStatus().settings

    fun save(settings: AppSettings): Boolean = synchronized(gate) {
        if (newerSchemaLocked) {
            return false
        }
        dataDirectory.mkdirs()
        val normalized = settings.copy(schemaVersion = AppSettings.CURRENT_SCHEMA_VERSION).normalized()
        val baseObj = json.encodeToJsonElement(AppSettings.serializer(), normalized).jsonObject
        val merged = LinkedHashMap<String, JsonElement>(preservedUnknownFields.size + baseObj.size)
        merged.putAll(preservedUnknownFields)
        merged.putAll(baseObj)
        val outText = json.encodeToString(JsonObject.serializer(), JsonObject(merged)) + "\n"

        val tmpFile = File(dataDirectory, "settings.json.tmp.${System.nanoTime()}")
        try {
            FileOutputStream(tmpFile).use { fos ->
                fos.write(outText.toByteArray(StandardCharsets.UTF_8))
                fos.fd.sync()
            }
            Files.move(
                tmpFile.toPath(),
                settingsFile.toPath(),
                StandardCopyOption.REPLACE_EXISTING,
                StandardCopyOption.ATOMIC_MOVE
            )
            true
        } catch (_: Exception) {
            try {
                Files.move(tmpFile.toPath(), settingsFile.toPath(), StandardCopyOption.REPLACE_EXISTING)
                true
            } catch (_: Exception) {
                tmpFile.delete()
                false
            }
        }
    }
}
