package com.krypttechnologies.mirrordeck.tv.core

import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.File
import java.nio.charset.StandardCharsets
import java.nio.file.Files
import java.util.Locale
import kotlin.math.max
import kotlin.math.min
import kotlin.math.pow

@Serializable
data class ThemeDocumentColors(
    val background: String,
    val surface: String,
    val surfaceAlt: String,
    val border: String,
    val text: String,
    val textMuted: String,
    val accent: String,
    val accentText: String,
    val success: String,
    val warning: String,
    val danger: String,
    val headerBackground: String,
    val headerText: String,
    val videoBackground: String,
    val selected: String? = null,
    val accentFill: String? = null,
    val accentHover: String? = null,
    val dangerFill: String? = null,
    val closeHover: String? = null,
    val overlayBackground: String? = null,
    val overlayBorder: String? = null,
    val overlayText: String? = null,
    val overlayMuted: String? = null,
    val overlayHover: String? = null,
    val scrim: String? = null
)

@Serializable
data class ThemeDocumentTypography(
    val fontFamily: String = "Segoe UI Variable Text, Segoe UI, Inter, sans-serif",
    val fallback: String = "Segoe UI, sans-serif",
    val baseSize: Double = 14.0,
    val weight: String = "normal"
)

@Serializable
data class ThemeDocumentShape(
    val cornerRadius: Double = 12.0,
    val borderWidth: Double = 1.0
)

@Serializable
data class ThemeDocumentEffects(
    val shadow: Boolean = true,
    val backdrop: String = "none"
)

@Serializable
data class ThemeDocumentDeviceHeader(
    val height: Double = 34.0,
    val showBadge: Boolean = true,
    val buttonStyle: String = "standard"
)

@Serializable
data class ThemeDocument(
    val schemaVersion: Int = CURRENT_SCHEMA_VERSION,
    val id: String,
    val name: String,
    val author: String,
    val version: String,
    val base: String,
    val colors: ThemeDocumentColors,
    val typography: ThemeDocumentTypography = ThemeDocumentTypography(),
    val shape: ThemeDocumentShape = ThemeDocumentShape(),
    val density: String = "comfortable",
    val effects: ThemeDocumentEffects = ThemeDocumentEffects(),
    val deviceHeader: ThemeDocumentDeviceHeader = ThemeDocumentDeviceHeader(),
    val backgroundImage: String? = null
) {
    fun serialize(): String = JSON.encodeToString(this)

    fun validate(): List<String> {
        val errors = mutableListOf<String>()
        if (schemaVersion != CURRENT_SCHEMA_VERSION) {
            errors.add("schemaVersion: expected $CURRENT_SCHEMA_VERSION, got $schemaVersion.")
        }
        if (!CustomizationFiles.validId(id)) {
            errors.add("id: use 1-48 lowercase letters, digits, underscores or hyphens and avoid reserved names.")
        }
        if (name.isBlank() || name.length > 64 || name.any { Character.isISOControl(it) }) {
            errors.add("name: required, 1-64 chars with no control characters.")
        }
        if (author.isBlank() || author.length > 64 || author.any { Character.isISOControl(it) }) {
            errors.add("author: required, 1-64 chars with no control characters.")
        }
        if (version.isBlank() || version.length > 32 || version.any { Character.isISOControl(it) }) {
            errors.add("version: required, 1-32 chars.")
        }
        if (base.lowercase(Locale.ROOT) !in VALID_BASES) {
            errors.add("base: must be 'dark' or 'light'.")
        }

        fun checkHex(field: String, value: String?, required: Boolean) {
            if (value == null) {
                if (required) errors.add("$field: required hex color is missing.")
                return
            }
            if (!ThemeColorMath.isValidHexColor(value)) {
                errors.add("$field: '$value' is not a valid #RRGGBB or #AARRGGBB hex color.")
            }
        }

        checkHex("colors.background", colors.background, true)
        checkHex("colors.surface", colors.surface, true)
        checkHex("colors.surfaceAlt", colors.surfaceAlt, true)
        checkHex("colors.border", colors.border, true)
        checkHex("colors.text", colors.text, true)
        checkHex("colors.textMuted", colors.textMuted, true)
        checkHex("colors.accent", colors.accent, true)
        checkHex("colors.accentText", colors.accentText, true)
        checkHex("colors.success", colors.success, true)
        checkHex("colors.warning", colors.warning, true)
        checkHex("colors.danger", colors.danger, true)
        checkHex("colors.headerBackground", colors.headerBackground, true)
        checkHex("colors.headerText", colors.headerText, true)
        checkHex("colors.videoBackground", colors.videoBackground, true)
        checkHex("colors.selected", colors.selected, false)
        checkHex("colors.accentFill", colors.accentFill, false)
        checkHex("colors.accentHover", colors.accentHover, false)
        checkHex("colors.dangerFill", colors.dangerFill, false)
        checkHex("colors.closeHover", colors.closeHover, false)
        checkHex("colors.overlayBackground", colors.overlayBackground, false)
        checkHex("colors.overlayBorder", colors.overlayBorder, false)
        checkHex("colors.overlayText", colors.overlayText, false)
        checkHex("colors.overlayMuted", colors.overlayMuted, false)
        checkHex("colors.overlayHover", colors.overlayHover, false)
        checkHex("colors.scrim", colors.scrim, false)

        if (typography.fontFamily.isBlank() || typography.fontFamily.length > 160) {
            errors.add("typography.fontFamily: must be 1-160 characters.")
        }
        if (typography.baseSize < 10.0 || typography.baseSize > 32.0) {
            errors.add("typography.baseSize: must be between 10 and 32.")
        }
        if (typography.weight.lowercase(Locale.ROOT) !in VALID_WEIGHTS) {
            errors.add("typography.weight: must be normal, medium, semibold, or bold.")
        }
        if (shape.cornerRadius < 0.0 || shape.cornerRadius > 32.0) {
            errors.add("shape.cornerRadius: must be between 0 and 32.")
        }
        if (shape.borderWidth < 0.0 || shape.borderWidth > 8.0) {
            errors.add("shape.borderWidth: must be between 0 and 8.")
        }
        if (density.lowercase(Locale.ROOT) !in VALID_DENSITIES) {
            errors.add("density: must be compact, comfortable, or spacious.")
        }
        if (effects.backdrop.lowercase(Locale.ROOT) !in VALID_BACKDROPS) {
            errors.add("effects.backdrop: must be none, mica, or acrylic.")
        }
        if (deviceHeader.height < 24.0 || deviceHeader.height > 64.0) {
            errors.add("deviceHeader.height: must be between 24 and 64.")
        }
        if (deviceHeader.buttonStyle.lowercase(Locale.ROOT) !in VALID_BUTTON_STYLES) {
            errors.add("deviceHeader.buttonStyle: must be standard, pill, or minimal.")
        }
        if (!backgroundImage.isNullOrBlank() && !CustomizationFiles.isSafeLocalAssetImage(backgroundImage)) {
            errors.add("backgroundImage: must be a safe local .png/.jpg/.jpeg/.webp filename without URLs, UNC/device syntax, or '..' traversal.")
        }
        return errors
    }

    companion object {
        const val CURRENT_SCHEMA_VERSION = 1
        private val VALID_BASES = setOf("dark", "light")
        private val VALID_WEIGHTS = setOf("normal", "medium", "semibold", "bold")
        private val VALID_DENSITIES = setOf("compact", "comfortable", "spacious")
        private val VALID_BACKDROPS = setOf("none", "mica", "acrylic")
        private val VALID_BUTTON_STYLES = setOf("standard", "pill", "minimal")

        internal val JSON = Json {
            prettyPrint = true
            encodeDefaults = true
            ignoreUnknownKeys = true
        }

        fun parseAndValidate(rawJson: String): Pair<ThemeDocument?, List<String>> {
            if (rawJson.isBlank()) return null to listOf("root: theme JSON cannot be empty.")
            if (rawJson.toByteArray(StandardCharsets.UTF_8).size > CustomizationFiles.MAX_JSON_BYTES) {
                return null to listOf("root: theme JSON exceeds ${CustomizationFiles.MAX_JSON_BYTES} byte limit.")
            }
            return try {
                val doc = JSON.decodeFromString(serializer(), rawJson)
                val errors = doc.validate()
                if (errors.isEmpty()) doc to emptyList() else null to errors
            } catch (ex: Exception) {
                null to listOf("json: ${ex.message ?: "invalid JSON"}")
            }
        }
    }
}

@Serializable
data class LayoutSidebar(
    val position: String = "left",
    val width: Int = 208
)

@Serializable
data class LayoutSection(
    val id: String,
    val visible: Boolean = true
)

@Serializable
data class LayoutDocument(
    val schemaVersion: Int = CURRENT_SCHEMA_VERSION,
    val id: String,
    val name: String,
    val author: String,
    val version: String,
    val sidebar: LayoutSidebar = LayoutSidebar(),
    val deviceListStyle: String = "cards",
    val sections: List<LayoutSection>,
    val viewerToolbar: String = "bottom",
    val deviceHeaderStyle: String = "standard",
    val multiDeviceGrid: String = "auto"
) {
    fun serialize(): String = ThemeDocument.JSON.encodeToString(this)

    fun validate(): List<String> {
        val errors = mutableListOf<String>()
        if (schemaVersion != CURRENT_SCHEMA_VERSION) {
            errors.add("schemaVersion: expected $CURRENT_SCHEMA_VERSION, got $schemaVersion.")
        }
        if (!CustomizationFiles.validId(id)) {
            errors.add("id: use 1-48 lowercase letters, digits, underscores or hyphens and avoid reserved names.")
        }
        if (name.isBlank() || name.length > 64 || name.any { Character.isISOControl(it) }) {
            errors.add("name: required, 1-64 chars with no control characters.")
        }
        if (author.isBlank() || author.length > 64 || author.any { Character.isISOControl(it) }) {
            errors.add("author: required, 1-64 chars with no control characters.")
        }
        if (version.isBlank() || version.length > 32 || version.any { Character.isISOControl(it) }) {
            errors.add("version: required, 1-32 chars.")
        }
        if (sidebar.position.lowercase(Locale.ROOT) !in VALID_SIDEBAR_POSITIONS) {
            errors.add("sidebar.position: must be left, right, or hidden.")
        }
        if (sidebar.width !in 160..320) {
            errors.add("sidebar.width: must be between 160 and 320.")
        }
        if (deviceListStyle.lowercase(Locale.ROOT) !in VALID_DEVICE_LIST_STYLES) {
            errors.add("deviceListStyle: must be list, cards, or grid.")
        }
        if (sections.isEmpty() || sections.size > 4) {
            errors.add("sections: must contain 1-4 entries.")
        } else {
            val seen = mutableSetOf<String>()
            sections.forEachIndexed { idx, sec ->
                if (sec.id !in VALID_SECTION_IDS) {
                    errors.add("sections[$idx].id: must be receivers, devices, quickActions, or recentDevices.")
                } else if (!seen.add(sec.id)) {
                    errors.add("sections[$idx].id: duplicate section '${sec.id}'.")
                }
            }
        }
        if (viewerToolbar.lowercase(Locale.ROOT) !in VALID_TOOLBARS) {
            errors.add("viewerToolbar: must be bottom, top, left, right, floating, or hidden.")
        }
        if (deviceHeaderStyle.lowercase(Locale.ROOT) !in VALID_HEADER_STYLES) {
            errors.add("deviceHeaderStyle: must be standard or compact.")
        }
        if (multiDeviceGrid !in VALID_GRID_PRESETS) {
            errors.add("multiDeviceGrid: must be auto, 1x2, 2x2, or focusStrip.")
        }
        return errors
    }

    companion object {
        const val CURRENT_SCHEMA_VERSION = 1
        private val VALID_SIDEBAR_POSITIONS = setOf("left", "right", "hidden")
        private val VALID_DEVICE_LIST_STYLES = setOf("list", "cards", "grid")
        private val VALID_SECTION_IDS = setOf("receivers", "devices", "quickActions", "recentDevices")
        private val VALID_TOOLBARS = setOf("bottom", "top", "left", "right", "floating", "hidden")
        private val VALID_HEADER_STYLES = setOf("standard", "compact")
        private val VALID_GRID_PRESETS = setOf("auto", "1x2", "2x2", "focusStrip")

        fun parseAndValidate(rawJson: String): Pair<LayoutDocument?, List<String>> {
            if (rawJson.isBlank()) return null to listOf("root: layout JSON cannot be empty.")
            if (rawJson.toByteArray(StandardCharsets.UTF_8).size > CustomizationFiles.MAX_JSON_BYTES) {
                return null to listOf("root: layout JSON exceeds ${CustomizationFiles.MAX_JSON_BYTES} byte limit.")
            }
            return try {
                val doc = ThemeDocument.JSON.decodeFromString(serializer(), rawJson)
                val errors = doc.validate()
                if (errors.isEmpty()) doc to emptyList() else null to errors
            } catch (ex: Exception) {
                null to listOf("json: ${ex.message ?: "invalid JSON"}")
            }
        }
    }
}

@Serializable
data class KeyMapBinding(
    val key: String,
    val x: Double,
    val y: Double,
    val label: String = ""
)

@Serializable
data class KeyMappingProfile(
    val schemaVersion: Int = CURRENT_SCHEMA_VERSION,
    val id: String,
    val name: String,
    val appPackage: String = "",
    val bindings: List<KeyMapBinding>
) {
    fun serialize(): String = ThemeDocument.JSON.encodeToString(this)

    fun validate(): List<String> {
        val errors = mutableListOf<String>()
        if (schemaVersion != CURRENT_SCHEMA_VERSION) {
            errors.add("schemaVersion: expected $CURRENT_SCHEMA_VERSION, got $schemaVersion.")
        }
        if (!CustomizationFiles.validId(id)) {
            errors.add("id: invalid profile id.")
        }
        if (name.isBlank() || name.length > 64 || name.any { Character.isISOControl(it) }) {
            errors.add("name: required, 1-64 non-control characters.")
        }
        if (appPackage.isNotEmpty() && !PACKAGE_REGEX.matches(appPackage)) {
            errors.add("appPackage: must be empty or a valid Android package identifier.")
        }
        val seenKeys = mutableSetOf<String>()
        bindings.forEachIndexed { idx, b ->
            val norm = KeyChord.normalizeKey(b.key)
            if (norm == null) {
                errors.add("bindings[$idx].key: unsupported key '${b.key}'.")
            } else if (!seenKeys.add(norm.uppercase(Locale.ROOT))) {
                errors.add("bindings[$idx].key: duplicate key '$norm'.")
            }
            if (b.x.isNaN() || b.y.isNaN() || b.x < 0.0 || b.x > 1.0 || b.y < 0.0 || b.y > 1.0) {
                errors.add("bindings[$idx]: coordinates must be normalized in [0, 1].")
            }
            if (b.label.length > 32 || b.label.any { Character.isISOControl(it) }) {
                errors.add("bindings[$idx].label: max 32 non-control chars.")
            }
        }
        return errors
    }

    companion object {
        const val CURRENT_SCHEMA_VERSION = 1
        private val PACKAGE_REGEX = Regex("^[A-Za-z0-9._-]{1,128}$")

        fun parseAndValidate(rawJson: String): Pair<KeyMappingProfile?, List<String>> {
            if (rawJson.isBlank()) return null to listOf("root: keymap JSON cannot be empty.")
            if (rawJson.toByteArray(StandardCharsets.UTF_8).size > CustomizationFiles.MAX_JSON_BYTES) {
                return null to listOf("root: keymap JSON exceeds ${CustomizationFiles.MAX_JSON_BYTES} byte limit.")
            }
            return try {
                val doc = ThemeDocument.JSON.decodeFromString(serializer(), rawJson)
                val errors = doc.validate()
                if (errors.isEmpty()) doc to emptyList() else null to errors
            } catch (ex: Exception) {
                null to listOf("json: ${ex.message ?: "invalid JSON"}")
            }
        }
    }
}

object CustomizationFiles {
    const val MAX_JSON_BYTES = 256 * 1024

    private val VALID_ID_REGEX = Regex("^(?!(?:con|prn|aux|nul|com[1-9]|lpt[1-9])$)[a-z0-9][a-z0-9_-]{0,47}$")
    private val VALID_IMAGE_EXT = setOf("png", "jpg", "jpeg", "webp")
    private val SCHEME_OR_DRIVE_REGEX = Regex("^[A-Za-z][A-Za-z0-9+.-]*:")

    fun validId(id: String?): Boolean = !id.isNullOrBlank() && VALID_ID_REGEX.matches(id)

    fun isSafeLocalAssetImage(path: String?): Boolean {
        if (path.isNullOrBlank()) return false
        val trimmed = path.trim()
        if (trimmed.length > 260) return false
        if (trimmed.any { Character.isISOControl(it) }) return false
        val lower = trimmed.lowercase(Locale.ROOT)
        if (lower.startsWith("http://") || lower.startsWith("https://") ||
            lower.startsWith("file://") || lower.startsWith("ftp://") ||
            lower.startsWith("data:") || trimmed.startsWith("\\\\") ||
            trimmed.startsWith("//") || trimmed.startsWith("/") || trimmed.startsWith("\\")
        ) {
            return false
        }
        if (SCHEME_OR_DRIVE_REGEX.containsMatchIn(trimmed)) return false
        val parts = trimmed.split('/', '\\')
        if (parts.any { it == ".." || it == "." || it.isEmpty() }) return false
        val dotIdx = trimmed.lastIndexOf('.')
        if (dotIdx < 0 || dotIdx == trimmed.length - 1) return false
        val ext = trimmed.substring(dotIdx + 1).lowercase(Locale.ROOT)
        return ext in VALID_IMAGE_EXT
    }
}

object ThemeColorMath {
    private val HEX_COLOR_REGEX = Regex("^#(?:[0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")

    fun isValidHexColor(hex: String?): Boolean = !hex.isNullOrBlank() && HEX_COLOR_REGEX.matches(hex.trim())

    fun parseColorArgb(hex: String?): Int? {
        if (!isValidHexColor(hex)) return null
        val digits = hex!!.trim().substring(1)
        val a: Int
        val r: Int
        val g: Int
        val b: Int
        if (digits.length == 6) {
            a = 0xFF
            r = digits.substring(0, 2).toInt(16)
            g = digits.substring(2, 4).toInt(16)
            b = digits.substring(4, 6).toInt(16)
        } else {
            a = digits.substring(0, 2).toInt(16)
            r = digits.substring(2, 4).toInt(16)
            g = digits.substring(4, 6).toInt(16)
            b = digits.substring(6, 8).toInt(16)
        }
        return (a shl 24) or (r shl 16) or (g shl 8) or b
    }

    fun contrastRatio(foregroundHex: String, backgroundHex: String): Double {
        val fg = parseColorArgb(foregroundHex) ?: return 0.0
        val bg = parseColorArgb(backgroundHex) ?: return 0.0

        fun linearize(channel: Int): Double {
            val s = channel / 255.0
            return if (s <= 0.04045) s / 12.92 else ((s + 0.055) / 1.055).pow(2.4)
        }

        fun relativeLuminance(argb: Int): Double {
            val r = (argb ushr 16) and 0xFF
            val g = (argb ushr 8) and 0xFF
            val b = argb and 0xFF
            return 0.2126 * linearize(r) + 0.7152 * linearize(g) + 0.0722 * linearize(b)
        }

        val l1 = relativeLuminance(fg)
        val l2 = relativeLuminance(bg)
        val hi = max(l1, l2)
        val lo = min(l1, l2)
        return (hi + 0.05) / (lo + 0.05)
    }

    fun computeContrastWarnings(doc: ThemeDocument): List<String> {
        val warnings = mutableListOf<String>()
        val c = doc.colors
        val textBg = contrastRatio(c.text, c.surface)
        if (textBg < 4.5) {
            warnings.add("Text on surface contrast is ${"%.2f".format(Locale.US, textBg)}:1 (WCAG AA recommends >= 4.5:1).")
        }
        val mutedBg = contrastRatio(c.textMuted, c.surface)
        if (mutedBg < 3.0) {
            warnings.add("Muted text on surface contrast is ${"%.2f".format(Locale.US, mutedBg)}:1 (TV UI recommends >= 3.0:1).")
        }
        val accentBtnBg = c.accentFill ?: c.accent
        val accentTextContrast = contrastRatio(c.accentText, accentBtnBg)
        if (accentTextContrast < 4.5) {
            warnings.add("Accent text on accent button contrast is ${"%.2f".format(Locale.US, accentTextContrast)}:1 (WCAG AA recommends >= 4.5:1).")
        }
        return warnings
    }
}

object CustomizePresets {
    val builtInThemes: List<ThemeDocument> = listOf(
        ThemeDocument(
            schemaVersion = 1,
            id = "default",
            name = "Default",
            author = "Mirror Deck",
            version = "1.2.0",
            base = "dark",
            colors = ThemeDocumentColors(
                background = "#16151E",
                surface = "#252332",
                surfaceAlt = "#323040",
                border = "#484555",
                text = "#FAF9FF",
                textMuted = "#CBC9D7",
                accent = "#CFBCFF",
                accentText = "#FFFFFF",
                success = "#81DBAF",
                warning = "#FFCD80",
                danger = "#FFA49C",
                headerBackground = "#252332",
                headerText = "#FAF9FF",
                videoBackground = "#000000",
                selected = "#40345E",
                accentFill = "#6443B0",
                accentHover = "#523596",
                dangerFill = "#B42318",
                closeHover = "#C42B1C",
                overlayBackground = "#1C1A27",
                overlayBorder = "#393647",
                overlayText = "#FFFFFF",
                overlayMuted = "#CBC9D7",
                overlayHover = "#393647",
                scrim = "#80000000"
            )
        ),
        ThemeDocument(
            schemaVersion = 1,
            id = "light",
            name = "Light",
            author = "Mirror Deck",
            version = "1.2.0",
            base = "light",
            colors = ThemeDocumentColors(
                background = "#F7F7F8",
                surface = "#FFFFFF",
                surfaceAlt = "#F7F7F8",
                border = "#E3E3E8",
                text = "#18181B",
                textMuted = "#545462",
                accent = "#5B3FA6",
                accentText = "#FFFFFF",
                success = "#206546",
                warning = "#A66A00",
                danger = "#B42318",
                headerBackground = "#FFFFFF",
                headerText = "#18181B",
                videoBackground = "#000000",
                selected = "#EFEBF8",
                accentFill = "#5B3FA6",
                accentHover = "#493187",
                dangerFill = "#B42318",
                closeHover = "#C42B1C",
                overlayBackground = "#1C1A27",
                overlayBorder = "#393647",
                overlayText = "#FFFFFF",
                overlayMuted = "#CBC9D7",
                overlayHover = "#393647",
                scrim = "#80000000"
            )
        ),
        ThemeDocument(
            schemaVersion = 1,
            id = "oled-black",
            name = "OLED Black",
            author = "Mirror Deck",
            version = "1.2.0",
            base = "dark",
            colors = ThemeDocumentColors(
                background = "#000000",
                surface = "#0D0D12",
                surfaceAlt = "#181822",
                border = "#2E2E3E",
                text = "#F8FAFC",
                textMuted = "#B4B8C5",
                accent = "#C4B5FD",
                accentText = "#FFFFFF",
                success = "#81DBAF",
                warning = "#FFCD80",
                danger = "#FFA49C",
                headerBackground = "#0D0D12",
                headerText = "#F8FAFC",
                videoBackground = "#000000",
                selected = "#2A1F47",
                accentFill = "#6D28D9",
                accentHover = "#5B21B6",
                dangerFill = "#B42318",
                closeHover = "#C42B1C"
            )
        ),
        ThemeDocument(
            schemaVersion = 1,
            id = "high-contrast",
            name = "High Contrast",
            author = "Mirror Deck",
            version = "1.2.0",
            base = "dark",
            colors = ThemeDocumentColors(
                background = "#000000",
                surface = "#0F0F0F",
                surfaceAlt = "#1C1C1C",
                border = "#FFFFFF",
                text = "#FFFFFF",
                textMuted = "#E5E5E5",
                accent = "#FFD84D",
                accentText = "#000000",
                success = "#4ADE80",
                warning = "#FDE047",
                danger = "#FF8A8A",
                headerBackground = "#000000",
                headerText = "#FFFFFF",
                videoBackground = "#000000",
                selected = "#292308",
                accentFill = "#FFD84D",
                accentHover = "#FFE47A",
                dangerFill = "#E03131",
                closeHover = "#E03131"
            ),
            typography = ThemeDocumentTypography(baseSize = 15.0, weight = "semibold"),
            shape = ThemeDocumentShape(cornerRadius = 8.0, borderWidth = 2.0),
            effects = ThemeDocumentEffects(shadow = false, backdrop = "none"),
            deviceHeader = ThemeDocumentDeviceHeader(height = 36.0, showBadge = true, buttonStyle = "standard")
        ),
        ThemeDocument(
            schemaVersion = 1,
            id = "midnight-blue",
            name = "Midnight Blue",
            author = "Mirror Deck",
            version = "1.2.0",
            base = "dark",
            colors = ThemeDocumentColors(
                background = "#0B1220",
                surface = "#131E33",
                surfaceAlt = "#1C2A45",
                border = "#2D4063",
                text = "#F1F5F9",
                textMuted = "#B6C4DA",
                accent = "#93C5FD",
                accentText = "#FFFFFF",
                success = "#6EE7B7",
                warning = "#FCD34D",
                danger = "#FDA4AF",
                headerBackground = "#131E33",
                headerText = "#F1F5F9",
                videoBackground = "#000000",
                selected = "#1E3A5F",
                accentFill = "#2563EB",
                accentHover = "#1D4ED8",
                dangerFill = "#B91C1C",
                closeHover = "#DC2626"
            )
        )
    )

    val builtInLayouts: List<LayoutDocument> = listOf(
        LayoutDocument(
            schemaVersion = 1,
            id = "default",
            name = "Default",
            author = "Mirror Deck",
            version = "1.2.0",
            sidebar = LayoutSidebar("left", 208),
            deviceListStyle = "cards",
            sections = listOf(
                LayoutSection("receivers", true),
                LayoutSection("devices", true),
                LayoutSection("quickActions", true),
                LayoutSection("recentDevices", true)
            ),
            viewerToolbar = "bottom",
            deviceHeaderStyle = "standard",
            multiDeviceGrid = "auto"
        ),
        LayoutDocument(
            schemaVersion = 1,
            id = "compact",
            name = "Compact",
            author = "Mirror Deck",
            version = "1.2.0",
            sidebar = LayoutSidebar("left", 176),
            deviceListStyle = "list",
            sections = listOf(
                LayoutSection("receivers", true),
                LayoutSection("devices", true),
                LayoutSection("recentDevices", true),
                LayoutSection("quickActions", true)
            ),
            viewerToolbar = "bottom",
            deviceHeaderStyle = "compact",
            multiDeviceGrid = "2x2"
        ),
        LayoutDocument(
            schemaVersion = 1,
            id = "streamer",
            name = "Streamer",
            author = "Mirror Deck",
            version = "1.2.0",
            sidebar = LayoutSidebar("right", 192),
            deviceListStyle = "cards",
            sections = listOf(
                LayoutSection("quickActions", true),
                LayoutSection("receivers", true),
                LayoutSection("devices", true),
                LayoutSection("recentDevices", true)
            ),
            viewerToolbar = "floating",
            deviceHeaderStyle = "compact",
            multiDeviceGrid = "focusStrip"
        ),
        LayoutDocument(
            schemaVersion = 1,
            id = "presenter",
            name = "Presenter",
            author = "Mirror Deck",
            version = "1.2.0",
            sidebar = LayoutSidebar("hidden", 180),
            deviceListStyle = "cards",
            sections = listOf(
                LayoutSection("devices", true),
                LayoutSection("receivers", true),
                LayoutSection("recentDevices", true),
                LayoutSection("quickActions", false)
            ),
            viewerToolbar = "hidden",
            deviceHeaderStyle = "compact",
            multiDeviceGrid = "1x2"
        ),
        LayoutDocument(
            schemaVersion = 1,
            id = "multi-device-grid",
            name = "Multi-device Grid",
            author = "Mirror Deck",
            version = "1.2.0",
            sidebar = LayoutSidebar("left", 188),
            deviceListStyle = "grid",
            sections = listOf(
                LayoutSection("devices", true),
                LayoutSection("receivers", true),
                LayoutSection("quickActions", true),
                LayoutSection("recentDevices", true)
            ),
            viewerToolbar = "top",
            deviceHeaderStyle = "standard",
            multiDeviceGrid = "2x2"
        )
    )

    private val builtInThemeIds = builtInThemes.map { it.id.lowercase(Locale.ROOT) }.toSet()
    private val builtInLayoutIds = builtInLayouts.map { it.id.lowercase(Locale.ROOT) }.toSet()

    fun isBuiltInThemeId(id: String?): Boolean = !id.isNullOrBlank() && id.trim().lowercase(Locale.ROOT) in builtInThemeIds
    fun isBuiltInLayoutId(id: String?): Boolean = !id.isNullOrBlank() && id.trim().lowercase(Locale.ROOT) in builtInLayoutIds

    fun duplicateTheme(source: ThemeDocument, newId: String, newName: String): ThemeDocument =
        source.copy(id = newId, name = newName, author = "Custom")

    fun duplicateLayout(source: LayoutDocument, newId: String, newName: String): LayoutDocument =
        source.copy(id = newId, name = newName, author = "Custom")
}

data class ResolvedTheme(val theme: ThemeDocument, val fellBackToDefault: Boolean, val errors: List<String>)
data class ResolvedLayout(val layout: LayoutDocument, val fellBackToDefault: Boolean, val errors: List<String>)

class CustomizeStore(private val dataDirectory: File) {
    val themesDirectory: File get() = File(dataDirectory, "themes")
    val layoutsDirectory: File get() = File(dataDirectory, "layouts")

    fun listCustomThemes(): List<ThemeDocument> = loadAllFrom(themesDirectory) { ThemeDocument.parseAndValidate(it).first }
    fun listCustomLayouts(): List<LayoutDocument> = loadAllFrom(layoutsDirectory) { LayoutDocument.parseAndValidate(it).first }

    fun importThemeJson(rawJson: String): Pair<ThemeDocument?, List<String>> {
        val (doc, errors) = ThemeDocument.parseAndValidate(rawJson)
        if (doc == null) return null to errors
        if (CustomizePresets.isBuiltInThemeId(doc.id)) {
            return null to listOf("id: '${doc.id}' is a protected built-in theme ID.")
        }
        themesDirectory.mkdirs()
        File(themesDirectory, "${doc.id}.json").writeText(doc.serialize(), StandardCharsets.UTF_8)
        return doc to emptyList()
    }

    fun importLayoutJson(rawJson: String): Pair<LayoutDocument?, List<String>> {
        val (doc, errors) = LayoutDocument.parseAndValidate(rawJson)
        if (doc == null) return null to errors
        if (CustomizePresets.isBuiltInLayoutId(doc.id)) {
            return null to listOf("id: '${doc.id}' is a protected built-in layout ID.")
        }
        layoutsDirectory.mkdirs()
        File(layoutsDirectory, "${doc.id}.json").writeText(doc.serialize(), StandardCharsets.UTF_8)
        return doc to emptyList()
    }

    fun deleteTheme(id: String): Boolean {
        if (!CustomizationFiles.validId(id) || CustomizePresets.isBuiltInThemeId(id)) return false
        val target = File(themesDirectory, "$id.json")
        return target.isFile && !Files.isSymbolicLink(target.toPath()) && target.delete()
    }

    fun deleteLayout(id: String): Boolean {
        if (!CustomizationFiles.validId(id) || CustomizePresets.isBuiltInLayoutId(id)) return false
        val target = File(layoutsDirectory, "$id.json")
        return target.isFile && !Files.isSymbolicLink(target.toPath()) && target.delete()
    }

    fun resolveActiveTheme(id: String): ResolvedTheme {
        val builtIn = CustomizePresets.builtInThemes.firstOrNull { it.id.equals(id, ignoreCase = true) }
        if (builtIn != null) return ResolvedTheme(builtIn, fellBackToDefault = false, errors = emptyList())
        if (!CustomizationFiles.validId(id)) {
            return ResolvedTheme(CustomizePresets.builtInThemes.first(), fellBackToDefault = true, errors = listOf("id: invalid theme id '$id'."))
        }
        val file = File(themesDirectory, "$id.json")
        val (doc, errs) = readAndValidateFile(file) { ThemeDocument.parseAndValidate(it) }
        return if (doc != null) {
            ResolvedTheme(doc, fellBackToDefault = false, errors = emptyList())
        } else {
            ResolvedTheme(CustomizePresets.builtInThemes.first(), fellBackToDefault = true, errors = errs)
        }
    }

    fun resolveActiveLayout(id: String): ResolvedLayout {
        val builtIn = CustomizePresets.builtInLayouts.firstOrNull { it.id.equals(id, ignoreCase = true) }
        if (builtIn != null) return ResolvedLayout(builtIn, fellBackToDefault = false, errors = emptyList())
        if (!CustomizationFiles.validId(id)) {
            return ResolvedLayout(CustomizePresets.builtInLayouts.first(), fellBackToDefault = true, errors = listOf("id: invalid layout id '$id'."))
        }
        val file = File(layoutsDirectory, "$id.json")
        val (doc, errs) = readAndValidateFile(file) { LayoutDocument.parseAndValidate(it) }
        return if (doc != null) {
            ResolvedLayout(doc, fellBackToDefault = false, errors = emptyList())
        } else {
            ResolvedLayout(CustomizePresets.builtInLayouts.first(), fellBackToDefault = true, errors = errs)
        }
    }

    private fun <T> loadAllFrom(dir: File, parser: (String) -> T?): List<T> {
        if (!dir.isDirectory) return emptyList()
        return dir.listFiles { f -> f.isFile && f.extension == "json" }
            ?.sortedBy { it.name }
            ?.mapNotNull { file ->
                if (Files.isSymbolicLink(file.toPath()) || file.length() > CustomizationFiles.MAX_JSON_BYTES) {
                    null
                } else {
                    parser(file.readText(StandardCharsets.UTF_8))
                }
            }
            ?: emptyList()
    }

    private fun <T> readAndValidateFile(
        file: File,
        parser: (String) -> Pair<T?, List<String>>
    ): Pair<T?, List<String>> {
        if (!file.isFile) return null to listOf("file: '${file.name}' not found.")
        if (Files.isSymbolicLink(file.toPath())) return null to listOf("file: symbolic links are rejected.")
        if (file.length() > CustomizationFiles.MAX_JSON_BYTES) {
            return null to listOf("file: '${file.name}' exceeds ${CustomizationFiles.MAX_JSON_BYTES} byte limit.")
        }
        return parser(file.readText(StandardCharsets.UTF_8))
    }
}
