package com.krypttechnologies.mirrordeck.tv.scrcpy

import com.krypttechnologies.mirrordeck.tv.core.AppSettings
import com.krypttechnologies.mirrordeck.tv.core.QualityPreset
import com.krypttechnologies.mirrordeck.tv.core.VrHeadsetProfile
import com.krypttechnologies.mirrordeck.tv.core.VrProfileCatalog
import java.io.InputStream
import java.security.MessageDigest

enum class AndroidAudioMode {
    DEVICE_OUTPUT,
    PHONE_AND_TV,
    MICROPHONE,
    MUTED
}

enum class VrEyeMode {
    LEFT,
    RIGHT,
    BOTH
}

enum class ScrcpyVideoCodec(val wireName: String) {
    H264("h264"),
    H265("h265"),
    AV1("av1")
}

enum class ScrcpyAudioCodec(val wireName: String) {
    OPUS("opus"),
    AAC("aac"),
    RAW("raw")
}

data class CameraOption(
    val id: String,
    val facing: String,
    val summary: String
)

object ScrcpyValidators {
    const val SCRCPY_SERVER_VERSION = "5.1"
    const val SCRCPY_SERVER_SHA256 = "7adb82c9634e015df3b34d7eef44a2a0fde4cd2a5d302a886e438e47f15c1739"
    const val REMOTE_SERVER_PATH = "/data/local/tmp/scrcpy-server.jar"

    private val VIRTUAL_DISPLAY_REGEX = Regex("""^(?:(\d{3,4})x(\d{3,4}))?(?:/(\d{2,3}))?$""")
    private val APP_QUERY_REGEX = Regex("""^[+?]{0,2}[A-Za-z0-9][A-Za-z0-9._-]{0,125}$""")
    private val CAMERA_ID_REGEX = Regex("""^[A-Za-z0-9._-]{1,32}$""")
    private val CAMERA_SIZE_REGEX = Regex("""^(\d{3,4})x(\d{3,4})$""")
    private val CAMERA_LINE_REGEX = Regex("""--camera-id=([A-Za-z0-9._-]+)\s*\(([^)]+)\)""", RegexOption.IGNORE_CASE)

    fun isValidVirtualDisplaySpec(spec: String?): Boolean {
        if (spec.isNullOrEmpty()) return true
        val m = VIRTUAL_DISPLAY_REGEX.matchEntire(spec.trim()) ?: return false
        val hasSize = m.groupValues[1].isNotEmpty() && m.groupValues[2].isNotEmpty()
        val hasDpi = m.groupValues[3].isNotEmpty()
        if (!hasSize && !hasDpi) return false
        if (hasSize) {
            val w = m.groupValues[1].toIntOrNull() ?: return false
            val h = m.groupValues[2].toIntOrNull() ?: return false
            if (w !in 320..3840 || h !in 320..3840) return false
        }
        if (hasDpi) {
            val dpi = m.groupValues[3].toIntOrNull() ?: return false
            if (dpi !in 72..640) return false
        }
        return true
    }

    fun isValidAppQuery(app: String?): Boolean {
        if (app.isNullOrBlank()) return false
        val trimmed = app.trim()
        return trimmed.length <= 128 && APP_QUERY_REGEX.matches(trimmed)
    }

    fun isValidCameraId(id: String?): Boolean =
        !id.isNullOrBlank() && CAMERA_ID_REGEX.matches(id.trim())

    fun isValidCameraSize(size: String?): Boolean {
        if (size.isNullOrBlank()) return false
        val m = CAMERA_SIZE_REGEX.matchEntire(size.trim()) ?: return false
        val w = m.groupValues[1].toIntOrNull() ?: return false
        val h = m.groupValues[2].toIntOrNull() ?: return false
        return w in 320..3840 && h in 240..2160
    }

    fun parseCameras(output: String?): List<CameraOption> {
        if (output.isNullOrBlank()) return emptyList()
        val out = mutableListOf<CameraOption>()
        for (line in output.lineSequence()) {
            val m = CAMERA_LINE_REGEX.find(line) ?: continue
            val id = m.groupValues[1]
            val meta = m.groupValues[2].trim()
            val facing = meta.split(',', ' ').firstOrNull { it.isNotBlank() }?.lowercase() ?: "unknown"
            out.add(CameraOption(id = id, facing = facing, summary = "ID $id ($meta)"))
        }
        return out
    }

    fun verifyAssetSha256(bytes: ByteArray): Boolean =
        sha256Hex(bytes) == SCRCPY_SERVER_SHA256

    fun verifyAssetSha256(input: InputStream): Boolean {
        val md = MessageDigest.getInstance("SHA-256")
        val buf = ByteArray(16 * 1024)
        while (true) {
            val n = input.read(buf)
            if (n <= 0) break
            md.update(buf, 0, n)
        }
        val hex = md.digest().joinToString("") { "%02x".format(it) }
        return hex == SCRCPY_SERVER_SHA256
    }

    fun sha256Hex(bytes: ByteArray): String =
        MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }
}

data class ScrcpyLaunchConfig(
    val deviceId: String,
    val displayName: String,
    val headset: Boolean = false,
    val vrProfile: VrHeadsetProfile? = null,
    val vrEyeMode: VrEyeMode = VrEyeMode.LEFT,
    val maxSize: Int = 1920,
    val maxFps: Int = 60,
    val videoMbps: Int = 12,
    val videoCodec: ScrcpyVideoCodec = ScrcpyVideoCodec.H264,
    val audioEnabled: Boolean = true,
    val audioMode: AndroidAudioMode = AndroidAudioMode.DEVICE_OUTPUT,
    val audioCodec: ScrcpyAudioCodec = ScrcpyAudioCodec.OPUS,
    val cropOverride: String? = null,
    val rotation: Int = 0,
    val control: Boolean = false,
    val clipboardSync: Boolean = true,
    val turnScreenOff: Boolean = false,
    val stayAwake: Boolean = false,
    val newDisplay: String? = null,
    val startApp: String? = null,
    val cameraMode: Boolean = false,
    val cameraId: String? = null,
    val cameraFacing: String? = null,
    val cameraSize: String? = null,
    val cameraFps: Int? = null
) {
    fun effectiveCrop(): String? {
        if (!cropOverride.isNullOrBlank()) return cropOverride.trim()
        if (!headset || vrProfile == null) return null
        return when (vrEyeMode) {
            VrEyeMode.LEFT -> vrProfile.left
            VrEyeMode.RIGHT -> vrProfile.right
            VrEyeMode.BOTH -> null
        }
    }

    fun effectiveControlEnabled(): Boolean = !headset && !cameraMode && control

    fun validate(): List<String> {
        val errors = mutableListOf<String>()
        if (deviceId.isBlank()) errors.add("deviceId cannot be blank")
        if (maxSize !in 640..3840) errors.add("maxSize must be in 640..3840")
        if (maxFps !in 15..60) errors.add("maxFps must be in 15..60")
        if (videoMbps !in 1..100) errors.add("videoMbps must be in 1..100")
        if (rotation !in setOf(0, 90, 180, 270)) errors.add("rotation must be 0, 90, 180, or 270")
        val crop = effectiveCrop()
        if (crop != null && !VrProfileCatalog.isValidCrop(crop)) {
            errors.add("Invalid crop specification: $crop")
        }
        if (newDisplay != null && !ScrcpyValidators.isValidVirtualDisplaySpec(newDisplay)) {
            errors.add("Invalid virtual display specification: $newDisplay")
        }
        if (!startApp.isNullOrBlank() && !ScrcpyValidators.isValidAppQuery(startApp)) {
            errors.add("Invalid startApp query: $startApp")
        }
        if (cameraMode) {
            if (!cameraId.isNullOrBlank() && !ScrcpyValidators.isValidCameraId(cameraId)) {
                errors.add("Invalid cameraId: $cameraId")
            }
            if (!cameraFacing.isNullOrBlank() && cameraFacing !in setOf("front", "back", "external")) {
                errors.add("Invalid cameraFacing: $cameraFacing")
            }
            if (!cameraSize.isNullOrBlank() && !ScrcpyValidators.isValidCameraSize(cameraSize)) {
                errors.add("Invalid cameraSize: $cameraSize")
            }
            if (cameraFps != null && cameraFps !in 15..60) {
                errors.add("cameraFps must be 15..60")
            }
        }
        return errors
    }

    fun buildServerArgs(scidHex: String): List<String> {
        val errs = validate()
        require(errs.isEmpty()) { errs.joinToString("; ") }
        require(Regex("^[0-9a-fA-F]{1,8}$").matches(scidHex)) { "Invalid scidHex: $scidHex" }

        val enableControl = effectiveControlEnabled()
        val enableAudio = audioEnabled && audioMode != AndroidAudioMode.MUTED
        val args = mutableListOf(
            "scid=$scidHex",
            "log_level=info",
            "tunnel_forward=true",
            "send_dummy_byte=true",
            "send_device_meta=true",
            "send_stream_meta=true",
            "send_frame_meta=true",
            "video=true",
            "video_codec=${videoCodec.wireName}",
            "video_bit_rate=${videoMbps * 1_000_000}",
            "audio=$enableAudio",
            "control=$enableControl",
            "cleanup=true"
        )

        if (!cameraMode) {
            args.add("max_size=$maxSize")
            args.add("max_fps=$maxFps")
        } else {
            args.add("video_source=camera")
            if (!cameraId.isNullOrBlank()) args.add("camera_id=${cameraId.trim()}")
            else if (!cameraFacing.isNullOrBlank()) args.add("camera_facing=$cameraFacing")
            if (!cameraSize.isNullOrBlank()) args.add("camera_size=${cameraSize.trim()}")
            if (cameraFps != null) args.add("camera_fps=$cameraFps")
        }

        if (enableAudio) {
            args.add("audio_codec=${audioCodec.wireName}")
            when (audioMode) {
                AndroidAudioMode.PHONE_AND_TV -> args.add("audio_dup=true")
                AndroidAudioMode.MICROPHONE -> args.add("audio_source=mic")
                AndroidAudioMode.DEVICE_OUTPUT, AndroidAudioMode.MUTED -> {}
            }
        }

        effectiveCrop()?.let { args.add("crop=$it") }
        if (rotation != 0) args.add("capture_orientation=$rotation")
        if (!cameraMode) {
            args.add("clipboard_autosync=$clipboardSync")
            if (stayAwake) args.add("stay_awake=true")
            if (turnScreenOff && enableControl) args.add("power_off_on_close=false")
            if (newDisplay != null) {
                if (newDisplay.isBlank()) args.add("new_display")
                else args.add("new_display=${newDisplay.trim()}")
            }
            if (!startApp.isNullOrBlank() && enableControl) {
                args.add("start_app=${startApp.trim()}")
            }
        }
        return args
    }

    companion object {
        fun fromSettings(
            settings: AppSettings,
            deviceId: String,
            displayName: String,
            headset: Boolean = false,
            vrProfile: VrHeadsetProfile? = null,
            presetOverride: QualityPreset? = null
        ): ScrcpyLaunchConfig {
            val effective = if (presetOverride != null && presetOverride != QualityPreset.CUSTOM) {
                settings.applyPreset(presetOverride)
            } else {
                settings
            }
            return ScrcpyLaunchConfig(
                deviceId = deviceId,
                displayName = displayName,
                headset = headset,
                vrProfile = vrProfile,
                maxSize = effective.maxWidth.coerceIn(640, 3840),
                maxFps = effective.maxFps.coerceIn(15, 60),
                videoMbps = effective.videoMbps.coerceIn(1, 100),
                videoCodec = if (effective.allowH265) ScrcpyVideoCodec.H265 else ScrcpyVideoCodec.H264,
                clipboardSync = effective.androidClipboardSync,
                turnScreenOff = effective.androidTurnScreenOff,
                stayAwake = effective.androidStayAwake
            )
        }
    }
}
