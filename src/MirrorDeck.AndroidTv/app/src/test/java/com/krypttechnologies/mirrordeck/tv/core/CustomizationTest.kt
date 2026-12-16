package com.krypttechnologies.mirrordeck.tv.core

import org.junit.jupiter.api.Assertions.assertEquals
import org.junit.jupiter.api.Assertions.assertNotNull
import org.junit.jupiter.api.Assertions.assertNull
import org.junit.jupiter.api.Assertions.assertTrue
import org.junit.jupiter.api.Test
import org.junit.jupiter.api.io.TempDir
import java.io.File
import java.nio.charset.StandardCharsets

class CustomizationTest {

    @Test
    fun `all 5 built-in themes and 5 layouts pass validation`() {
        assertEquals(5, CustomizePresets.builtInThemes.size)
        CustomizePresets.builtInThemes.forEach { theme ->
            val errors = theme.validate()
            assertTrue(errors.isEmpty(), "Theme ${theme.id} errors: $errors")
            val (parsed, parseErrors) = ThemeDocument.parseAndValidate(theme.serialize())
            assertNotNull(parsed, "Parse failed for ${theme.id}: $parseErrors")
        }

        assertEquals(5, CustomizePresets.builtInLayouts.size)
        CustomizePresets.builtInLayouts.forEach { layout ->
            val errors = layout.validate()
            assertTrue(errors.isEmpty(), "Layout ${layout.id} errors: $errors")
            val (parsed, parseErrors) = LayoutDocument.parseAndValidate(layout.serialize())
            assertNotNull(parsed, "Parse failed for ${layout.id}: $parseErrors")
        }
    }

    @Test
    fun `rejects remote URLs traversal reserved IDs oversized files and computes contrast warnings`(@TempDir dir: File) {
        val base = CustomizePresets.builtInThemes.first()
        val lowContrast = CustomizePresets.duplicateTheme(base, "low-contrast", "Low Contrast").let {
            it.copy(
                colors = it.colors.copy(text = "#333344", surface = "#252332"),
                backgroundImage = "https://evil.test/bg.png"
            )
        }
        val errors = lowContrast.validate()
        assertTrue(errors.any { it.contains("backgroundImage") })
        assertTrue(ThemeColorMath.computeContrastWarnings(lowContrast).isNotEmpty())

        assertTrue(lowContrast.copy(backgroundImage = "..\\secret.png").validate().any { it.contains("backgroundImage") })
        assertTrue(lowContrast.copy(backgroundImage = "\\\\server\\share\\img.png").validate().any { it.contains("backgroundImage") })
        assertTrue(lowContrast.copy(id = "con", backgroundImage = null).validate().any { it.contains("id:") })

        val store = CustomizeStore(dir)
        val goodCustom = CustomizePresets.duplicateTheme(base, "my-tv-theme", "My TV Theme")
        val (imported, importErrs) = store.importThemeJson(goodCustom.serialize())
        assertNotNull(imported, "Import errors: $importErrs")
        assertEquals("my-tv-theme", store.resolveActiveTheme("my-tv-theme").theme.id)

        // Broken custom file falls back cleanly to Default
        File(store.themesDirectory, "broken-theme.json").writeText("{ invalid json", StandardCharsets.UTF_8)
        val fallback = store.resolveActiveTheme("broken-theme")
        assertTrue(fallback.fellBackToDefault)
        assertEquals("default", fallback.theme.id)
        assertTrue(fallback.errors.isNotEmpty())

        // Oversized payload rejection
        val huge = "\"" + "a".repeat(CustomizationFiles.MAX_JSON_BYTES + 10) + "\""
        val (hugeDoc, hugeErrs) = ThemeDocument.parseAndValidate(huge)
        assertNull(hugeDoc)
        assertTrue(hugeErrs.isNotEmpty())

        // KeyMappingProfile validation
        val validKeyMap = KeyMappingProfile(
            id = "wasd-pad",
            name = "WASD Controls",
            appPackage = "com.example.game",
            bindings = listOf(KeyMapBinding("W", 0.25, 0.5, "Forward"))
        )
        assertTrue(validKeyMap.validate().isEmpty())
        assertTrue(validKeyMap.copy(bindings = listOf(KeyMapBinding("W", 1.5, 0.5))).validate().isNotEmpty())
    }
}
