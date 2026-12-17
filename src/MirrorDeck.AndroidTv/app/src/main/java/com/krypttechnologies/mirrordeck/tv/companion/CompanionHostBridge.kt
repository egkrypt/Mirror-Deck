package com.krypttechnologies.mirrordeck.tv.companion

import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionEntry
import com.krypttechnologies.mirrordeck.tv.adb.AndroidSessionHistory
import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.CustomizationFiles
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.core.CustomizeStore
import com.krypttechnologies.mirrordeck.tv.core.KeyMappingProfile
import com.krypttechnologies.mirrordeck.tv.core.LayoutDocument
import com.krypttechnologies.mirrordeck.tv.core.ReceiverMode
import com.krypttechnologies.mirrordeck.tv.core.SessionManager
import com.krypttechnologies.mirrordeck.tv.core.SettingsStore
import com.krypttechnologies.mirrordeck.tv.core.ThemeDocument
import com.krypttechnologies.mirrordeck.tv.core.TrustStore
import com.krypttechnologies.mirrordeck.tv.core.TrustedDevice
import com.krypttechnologies.mirrordeck.tv.network.NetworkClassifier
import kotlinx.serialization.Serializable
import java.io.File
import java.net.URLDecoder
import java.nio.charset.StandardCharsets
import java.nio.file.Files

@Serializable
data class CompanionVideoStatsDto(
    val codec: String = "H264",
    val width: Int = 0,
    val height: Int = 0,
    val fps: Int = 0,
    val framesReceived: Long = 0,
    val framesDecoded: Long = 0,
    val droppedPackets: Long = 0,
    val hardwareAccelerated: Boolean = true,
    val codecName: String = "",
    val lastError: String? = null
)

@Serializable
data class CompanionViewerDto(
    val rotation: Int = 0,
    val zoomPercent: Int = 100,
    val scaleMode: String = "FIT",
    val vrCropMode: String = "NONE",
    val muted: Boolean = false,
    val cleanFeed: Boolean = false,
    val cleanFeedChroma: String = "BLACK",
    val showStats: Boolean = false,
    val recordingActive: Boolean = false,
    val recordingDurationSec: Int = 0
)

@Serializable
data class CompanionApprovalDto(
    val deviceId: String,
    val model: String,
    val name: String
)

@Serializable
data class CompanionAdbTargetDto(
    val serviceName: String,
    val host: String,
    val port: Int,
    val kind: String
)

@Serializable
data class CompanionVrProfileDto(
    val id: String,
    val name: String
)

@Serializable
data class CompanionAuthInfoDto(
    val requirePin: Boolean,
    val receiverName: String,
    val version: String,
    val lanIpv4: String,
    val pcCastUrl: String? = null,
    val pcCastRequirePin: Boolean = false
)

@Serializable
data class CompanionDiagItemDto(
    val id: String,
    val title: String,
    val severity: String,
    val summary: String,
    val actionHint: String? = null
)

@Serializable
data class CompanionDiagnosticsDto(
    val report: String,
    val checks: List<CompanionDiagItemDto> = emptyList()
)

@Serializable
data class CompanionStatusDto(
    val version: String,
    val abi: String,
    val receiverState: String,
    val lanIpv4: String,
    val activeSessionCount: Int,
    val pcCastPin: String? = null,
    val activeDeviceName: String = "",
    val fullscreenOpen: Boolean = false,
    val companionRequirePin: Boolean = false,
    val pcCastUrl: String? = null,
    val pcCastRequirePin: Boolean = false,
    val activeDestination: String = "HOME",
    val displayedPin: String? = null,
    val pendingApproval: CompanionApprovalDto? = null,
    val videoStats: CompanionVideoStatsDto = CompanionVideoStatsDto(),
    val viewer: CompanionViewerDto = CompanionViewerDto(),
    val discoveredAdb: List<CompanionAdbTargetDto> = emptyList(),
    val vrProfiles: List<CompanionVrProfileDto> = emptyList()
)

@Serializable
data class CompanionSettingsEnvelope(
    val settings: AppSettings,
    val hasFixedPassword: Boolean
)

@Serializable
data class CompanionMediaItem(
    val kind: String,
    val name: String,
    val sizeBytes: Long,
    val modifiedEpochMs: Long
)

@Serializable
data class CompanionResult(
    val ok: Boolean,
    val message: String = "",
    val errors: List<String> = emptyList()
)

interface CompanionHostBridge {
    fun getStatus(): CompanionStatusDto
    fun getSettings(): CompanionSettingsEnvelope
    fun updateSettings(next: AppSettings, newFixedPassword: String?): CompanionSettingsEnvelope
    fun listTrust(): List<TrustedDevice>
    fun setBlocked(deviceId: String, name: String, mode: ReceiverMode, blocked: Boolean): Boolean
    fun removeTrust(mode: ReceiverMode, deviceId: String): Boolean
    fun getHistory(): List<AndroidSessionEntry>

    fun listThemes(): List<ThemeDocument>
    fun getTheme(id: String): ThemeDocument?
    fun importTheme(rawJson: String): Pair<ThemeDocument?, List<String>>
    fun deleteTheme(id: String): Boolean

    fun listLayouts(): List<LayoutDocument>
    fun getLayout(id: String): LayoutDocument?
    fun importLayout(rawJson: String): Pair<LayoutDocument?, List<String>>
    fun deleteLayout(id: String): Boolean

    fun listKeymaps(): List<KeyMappingProfile>
    fun importKeymap(rawJson: String): Pair<KeyMappingProfile?, List<String>>

    fun listMedia(): List<CompanionMediaItem>
    fun readMediaFile(kind: String, rawFileName: String): Pair<Int, ByteArray?>

    fun triggerAdbPair(host: String, port: Int, pairingCode: String): CompanionResult
    fun triggerAdbClipboard(text: String): CompanionResult
    fun triggerAdbPush(fileName: String, content: ByteArray): CompanionResult

    fun getAuthInfo(): CompanionAuthInfoDto = getStatus().let { st ->
        CompanionAuthInfoDto(
            requirePin = st.companionRequirePin,
            receiverName = st.activeDeviceName.ifBlank { "Mirror Deck TV" },
            version = st.version,
            lanIpv4 = st.lanIpv4,
            pcCastUrl = st.pcCastUrl,
            pcCastRequirePin = st.pcCastRequirePin
        )
    }
    fun handleViewerCommand(command: String, value: String? = null): CompanionResult =
        CompanionResult(false, "Viewer control unavailable in this test host.")
    fun handleRemoteAction(action: String, value: String? = null): CompanionResult =
        CompanionResult(false, "Remote actions unavailable in this test host.")
    fun triggerAdbConnect(
        host: String,
        port: Int,
        isVr: Boolean = false,
        vrProfileId: String = "quest-3",
        vrEyeMode: String = "LEFT",
        displayMode: String = "default",
        deviceName: String? = null
    ): CompanionResult = CompanionResult(false, "ADB mirror unavailable in this test host.")
    fun triggerAdbDisconnect(): CompanionResult =
        CompanionResult(false, "ADB mirror unavailable in this test host.")
    fun runDiagnostics(): CompanionDiagnosticsDto =
        CompanionDiagnosticsDto(report = "Diagnostics unavailable in this test host.")
}

object SafeMediaPathResolver {
    private val SAFE_NAME_REGEX = Regex("""^[A-Za-z0-9][A-Za-z0-9._ -]{0,127}$""")

    fun resolveSafeChild(rootDir: File, rawName: String): File? {
        val decoded = runCatching { URLDecoder.decode(rawName, StandardCharsets.UTF_8.name()) }.getOrNull()
            ?: return null
        val trimmed = decoded.trim()
        if (trimmed.isEmpty() ||
            trimmed.contains("..") ||
            trimmed.contains('/') ||
            trimmed.contains('\\') ||
            trimmed.contains('\u0000') ||
            !SAFE_NAME_REGEX.matches(trimmed)
        ) {
            return null
        }
        val canonicalRoot = runCatching { rootDir.canonicalFile }.getOrNull() ?: return null
        val candidate = File(canonicalRoot, trimmed)
        val canonicalCandidate = runCatching { candidate.canonicalFile }.getOrNull() ?: return null
        if (canonicalCandidate.parentFile != canonicalRoot) return null
        if (!canonicalCandidate.isFile || Files.isSymbolicLink(candidate.toPath())) return null
        return canonicalCandidate
    }
}

class DefaultCompanionHostBridge(
    private val dataDir: File,
    private val settingsStore: SettingsStore,
    private val trustStore: TrustStore,
    private val customizeStore: CustomizeStore,
    private val history: AndroidSessionHistory,
    private val sessionManager: SessionManager,
    private val statusProvider: () -> CompanionStatusDto,
    private val screenshotsDir: File = File(dataDir, "media/screenshots"),
    private val recordingsDir: File = File(dataDir, "media/recordings"),
    private val onSettingsApplied: (AppSettings) -> Unit = {},
    private val adbPairHandler: (String, Int, String) -> CompanionResult = { _, _, _ ->
        CompanionResult(false, "ADB pairing service unavailable in this test host.")
    },
    private val adbClipboardHandler: (String) -> CompanionResult = {
        CompanionResult(false, "No connected Android device.")
    },
    private val adbPushHandler: (String, ByteArray) -> CompanionResult = { _, _ ->
        CompanionResult(false, "No connected Android device.")
    },
    private val authInfoProvider: (() -> CompanionAuthInfoDto)? = null,
    private val viewerCommandHandler: (String, String?) -> CompanionResult = { _, _ ->
        CompanionResult(false, "Viewer control unavailable in this test host.")
    },
    private val remoteActionHandler: (String, String?) -> CompanionResult = { _, _ ->
        CompanionResult(false, "Remote actions unavailable in this test host.")
    },
    private val adbConnectHandler: (host: String, port: Int, isVr: Boolean, vrProfileId: String, vrEyeMode: String, displayMode: String, deviceName: String?) -> CompanionResult = { _, _, _, _, _, _, _ ->
        CompanionResult(false, "ADB mirror unavailable in this test host.")
    },
    private val adbDisconnectHandler: () -> CompanionResult = {
        CompanionResult(false, "No active Android or VR session.")
    },
    private val diagnosticsRunner: () -> CompanionDiagnosticsDto = {
        CompanionDiagnosticsDto(report = "Diagnostics unavailable in this test host.")
    }
) : CompanionHostBridge {

    private val keymapsDir: File get() = File(dataDir, "keymaps")

    override fun getStatus(): CompanionStatusDto = statusProvider()

    override fun getSettings(): CompanionSettingsEnvelope {
        val settings = settingsStore.load()
        val hasPw = !trustStore.getSecret("airplay_fixed_password").isNullOrEmpty()
        return CompanionSettingsEnvelope(settings, hasPw)
    }

    override fun updateSettings(next: AppSettings, newFixedPassword: String?): CompanionSettingsEnvelope {
        if (newFixedPassword != null) {
            trustStore.setSecret("airplay_fixed_password", newFixedPassword.ifEmpty { null })
        }
        val normalized = next.normalized()
        settingsStore.save(normalized)
        onSettingsApplied(normalized)
        val hasPw = !trustStore.getSecret("airplay_fixed_password").isNullOrEmpty()
        return CompanionSettingsEnvelope(settingsStore.load(), hasPw)
    }

    override fun listTrust(): List<TrustedDevice> = trustStore.getAll()

    override fun setBlocked(deviceId: String, name: String, mode: ReceiverMode, blocked: Boolean): Boolean =
        trustStore.setBlocked(deviceId, name, mode, blocked)

    override fun removeTrust(mode: ReceiverMode, deviceId: String): Boolean =
        trustStore.remove(deviceId, mode)

    override fun getHistory(): List<AndroidSessionEntry> = history.read()

    override fun listThemes(): List<ThemeDocument> =
        CustomizePresets.builtInThemes + customizeStore.listCustomThemes()

    override fun getTheme(id: String): ThemeDocument? {
        if (!CustomizationFiles.validId(id)) return null
        val resolved = customizeStore.resolveActiveTheme(id)
        return if (resolved.theme.id.equals(id, ignoreCase = true) && !resolved.fellBackToDefault) resolved.theme else null
    }

    override fun importTheme(rawJson: String): Pair<ThemeDocument?, List<String>> =
        customizeStore.importThemeJson(rawJson)

    override fun deleteTheme(id: String): Boolean = customizeStore.deleteTheme(id)

    override fun listLayouts(): List<LayoutDocument> =
        CustomizePresets.builtInLayouts + customizeStore.listCustomLayouts()

    override fun getLayout(id: String): LayoutDocument? {
        if (!CustomizationFiles.validId(id)) return null
        val resolved = customizeStore.resolveActiveLayout(id)
        return if (resolved.layout.id.equals(id, ignoreCase = true) && !resolved.fellBackToDefault) resolved.layout else null
    }

    override fun importLayout(rawJson: String): Pair<LayoutDocument?, List<String>> =
        customizeStore.importLayoutJson(rawJson)

    override fun deleteLayout(id: String): Boolean = customizeStore.deleteLayout(id)

    override fun listKeymaps(): List<KeyMappingProfile> {
        if (!keymapsDir.isDirectory) return emptyList()
        return keymapsDir.listFiles { f -> f.isFile && f.extension == "json" }
            ?.sortedBy { it.name }
            ?.mapNotNull { file ->
                if (Files.isSymbolicLink(file.toPath()) || file.length() > CustomizationFiles.MAX_JSON_BYTES) null
                else KeyMappingProfile.parseAndValidate(file.readText(StandardCharsets.UTF_8)).first
            }.orEmpty()
    }

    override fun importKeymap(rawJson: String): Pair<KeyMappingProfile?, List<String>> {
        val (profile, errors) = KeyMappingProfile.parseAndValidate(rawJson)
        if (profile == null) return null to errors
        keymapsDir.mkdirs()
        File(keymapsDir, "${profile.id}.json").writeText(profile.serialize(), StandardCharsets.UTF_8)
        return profile to emptyList()
    }

    override fun listMedia(): List<CompanionMediaItem> {
        val items = mutableListOf<CompanionMediaItem>()
        fun collect(kind: String, dir: File) {
            if (!dir.isDirectory) return
            dir.listFiles { f -> f.isFile && !Files.isSymbolicLink(f.toPath()) }?.forEach { f ->
                items.add(CompanionMediaItem(kind, f.name, f.length(), f.lastModified()))
            }
        }
        collect("screenshots", screenshotsDir)
        collect("recordings", recordingsDir)
        return items.sortedByDescending { it.modifiedEpochMs }
    }

    override fun readMediaFile(kind: String, rawFileName: String): Pair<Int, ByteArray?> {
        val dir = when (kind) {
            "screenshots" -> screenshotsDir
            "recordings" -> recordingsDir
            else -> return 400 to null
        }
        val decoded = runCatching { URLDecoder.decode(rawFileName, StandardCharsets.UTF_8.name()) }.getOrNull()
            ?: return 400 to null
        if (decoded.contains("..") || decoded.contains('/') || decoded.contains('\\')) {
            return 403 to null
        }
        val target = SafeMediaPathResolver.resolveSafeChild(dir, rawFileName)
            ?: return if (File(dir, decoded).exists()) 403 to null else 404 to null
        return 200 to Files.readAllBytes(target.toPath())
    }

    override fun triggerAdbPair(host: String, port: Int, pairingCode: String): CompanionResult {
        if (!NetworkClassifier.isPrivateRfc1918Ipv4(host) && host != "127.0.0.1") {
            return CompanionResult(false, "ADB host must be a private RFC 1918 LAN IPv4 address.")
        }
        if (port !in 1..65535) {
            return CompanionResult(false, "ADB port must be in 1..65535.")
        }
        if (!Regex("""^\d{6}$""").matches(pairingCode.trim())) {
            return CompanionResult(false, "Pairing code must be 6 digits.")
        }
        return adbPairHandler(host.trim(), port, pairingCode.trim())
    }

    override fun triggerAdbClipboard(text: String): CompanionResult = adbClipboardHandler(text)

    override fun triggerAdbPush(fileName: String, content: ByteArray): CompanionResult =
        adbPushHandler(fileName, content)

    override fun getAuthInfo(): CompanionAuthInfoDto = authInfoProvider?.invoke() ?: super.getAuthInfo()

    override fun handleViewerCommand(command: String, value: String?): CompanionResult =
        viewerCommandHandler(command, value)

    override fun handleRemoteAction(action: String, value: String?): CompanionResult =
        remoteActionHandler(action, value)

    override fun triggerAdbConnect(
        host: String,
        port: Int,
        isVr: Boolean,
        vrProfileId: String,
        vrEyeMode: String,
        displayMode: String,
        deviceName: String?
    ): CompanionResult {
        if (!NetworkClassifier.isPrivateRfc1918Ipv4(host) && host != "127.0.0.1") {
            return CompanionResult(false, "Device host must be a private RFC 1918 LAN IPv4 address.")
        }
        if (port !in 1..65535) {
            return CompanionResult(false, "ADB port must be in 1..65535.")
        }
        return adbConnectHandler(host.trim(), port, isVr, vrProfileId, vrEyeMode, displayMode, deviceName)
    }

    override fun triggerAdbDisconnect(): CompanionResult = adbDisconnectHandler()

    override fun runDiagnostics(): CompanionDiagnosticsDto = diagnosticsRunner()
}
