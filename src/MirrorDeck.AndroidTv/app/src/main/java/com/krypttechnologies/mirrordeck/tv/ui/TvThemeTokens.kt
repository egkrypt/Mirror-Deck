package com.krypttechnologies.mirrordeck.tv.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.tv.material3.ColorScheme
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.darkColorScheme
import androidx.tv.material3.lightColorScheme
import com.krypttechnologies.mirrordeck.tv.core.CustomizePresets
import com.krypttechnologies.mirrordeck.tv.core.QrCodeGenerator
import com.krypttechnologies.mirrordeck.tv.core.ThemeColorMath
import com.krypttechnologies.mirrordeck.tv.core.ThemeDocument

object TvSafeArea {
    // Mandatory 5% overscan safe margins for 10-foot TVs (e.g. Haier Android TV 14)
    val OVERSCAN_HORIZONTAL: Dp = 48.dp
    val OVERSCAN_VERTICAL: Dp = 27.dp
    val FOCUS_BORDER_WIDTH: Dp = 3.dp
}

data class TvThemeTokens(
    val id: String,
    val name: String,
    val isLight: Boolean,
    val background: Color,
    val surface: Color,
    val surfaceAlt: Color,
    val border: Color,
    val text: Color,
    val textMuted: Color,
    val accent: Color,
    val accentText: Color,
    val success: Color,
    val warning: Color,
    val danger: Color,
    val headerBackground: Color,
    val headerText: Color,
    val videoBackground: Color,
    val selected: Color,
    val scrim: Color,
    val cornerRadiusDp: Float,
    val borderWidthDp: Float
) {
    @OptIn(ExperimentalTvMaterial3Api::class)
    fun toTvColorScheme(): ColorScheme = if (isLight) {
        lightColorScheme(
            primary = accent,
            onPrimary = accentText,
            surface = surface,
            onSurface = text,
            background = background,
            onBackground = text,
            error = danger
        )
    } else {
        darkColorScheme(
            primary = accent,
            onPrimary = accentText,
            surface = surface,
            onSurface = text,
            background = background,
            onBackground = text,
            error = danger
        )
    }

    companion object {
        fun from(doc: ThemeDocument): TvThemeTokens {
            val c = doc.colors
            fun col(hex: String?, fallback: Int): Color {
                val parsed = ThemeColorMath.parseColorArgb(hex) ?: fallback
                return Color(parsed)
            }
            return TvThemeTokens(
                id = doc.id,
                name = doc.name,
                isLight = doc.base.equals("light", ignoreCase = true),
                background = col(c.background, 0xFF0E1118.toInt()),
                surface = col(c.surface, 0xFF151A26.toInt()),
                surfaceAlt = col(c.surfaceAlt, 0xFF1E2636.toInt()),
                border = col(c.border, 0xFF2E384D.toInt()),
                text = col(c.text, 0xFFF8FAFC.toInt()),
                textMuted = col(c.textMuted, 0xFFB8C4D9.toInt()),
                accent = col(c.accent, 0xFF93C5FD.toInt()),
                accentText = col(c.accentText, 0xFFFFFFFF.toInt()),
                success = col(c.success, 0xFF6EE7B7.toInt()),
                warning = col(c.warning, 0xFFFCD34D.toInt()),
                danger = col(c.danger, 0xFFFDA4AF.toInt()),
                headerBackground = col(c.headerBackground, 0xFF151A26.toInt()),
                headerText = col(c.headerText, 0xFFF8FAFC.toInt()),
                videoBackground = col(c.videoBackground, 0xFF000000.toInt()),
                selected = col(c.selected, 0xFF1E3A5F.toInt()),
                scrim = col(c.scrim, 0xB8000000.toInt()),
                cornerRadiusDp = doc.shape.cornerRadius.toFloat().coerceIn(2f, 28f),
                borderWidthDp = doc.shape.borderWidth.toFloat().coerceIn(1f, 4f)
            )
        }

        val Default: TvThemeTokens = from(CustomizePresets.builtInThemes.first())
    }
}

@Composable
fun QrCodeCard(
    matrix: QrCodeGenerator.QrMatrix,
    modifier: Modifier = Modifier
) {
    Box(
        modifier = modifier
            .background(Color.White, RoundedCornerShape(12.dp))
            .padding(10.dp)
    ) {
        Canvas(modifier = Modifier.aspectRatio(1f)) {
            val count = matrix.size
            if (count <= 0) return@Canvas
            val cell = minOf(size.width, size.height) / count
            for (r in 0 until count) {
                for (c in 0 until count) {
                    if (matrix[r, c]) {
                        drawRect(
                            color = Color.Black,
                            topLeft = Offset(c * cell, r * cell),
                            size = Size(cell + 0.5f, cell + 0.5f)
                        )
                    }
                }
            }
        }
    }
}
