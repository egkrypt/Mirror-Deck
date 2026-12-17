package com.krypttechnologies.mirrordeck.tv.viewer

import android.view.KeyEvent
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.HotkeyRegistry
import com.krypttechnologies.mirrordeck.tv.core.KeyChord
import com.krypttechnologies.mirrordeck.tv.core.ScaleMode
import com.krypttechnologies.mirrordeck.tv.core.TvHotkeyAction

enum class VrCropMode {
    NONE,
    LEFT,
    RIGHT
}

data class ViewerGeometry(
    val scaleX: Float,
    val scaleY: Float,
    val translationX: Float = 0f,
    val translationY: Float = 0f
)

data class ViewerTransformState(
    val rotation: Int = 0,
    val zoomPercent: Int = 100,
    val scaleMode: ScaleMode = ScaleMode.FIT,
    val vrCropMode: VrCropMode = VrCropMode.NONE,
    val muted: Boolean = false,
    val cleanFeed: Boolean = false,
    val cleanFeedChroma: CleanFeedChroma = CleanFeedChroma.BLACK,
    val showStats: Boolean = false,
    val hudVisible: Boolean = true,
    val hudLastInteractionMs: Long = 0L,
    val recordingActive: Boolean = false,
    val recordingDurationSec: Int = 0,
    val toastMessage: String? = null,
    val toastExpiresMs: Long = 0L
) {
    /** Scale a viewport-sized video before rotating it about its center. */
    fun scales(viewWidth: Int, viewHeight: Int, videoWidth: Int, videoHeight: Int): Pair<Float, Float> {
        val geom = transformGeometry(viewWidth, viewHeight, videoWidth, videoHeight)
        return geom.scaleX to geom.scaleY
    }

    fun transformGeometry(viewWidth: Int, viewHeight: Int, videoWidth: Int, videoHeight: Int): ViewerGeometry {
        val zoom = zoomPercent / 100f
        if (minOf(viewWidth, viewHeight, videoWidth, videoHeight) <= 0) {
            return ViewerGeometry(zoom, zoom, 0f, 0f)
        }
        val effectiveVideoW = if (vrCropMode == VrCropMode.NONE) videoWidth.toFloat() else videoWidth / 2f
        val effectiveVideoH = videoHeight.toFloat()
        val sideways = rotation % 180 != 0
        val x = (if (sideways) viewHeight else viewWidth).toFloat() / effectiveVideoW
        val y = (if (sideways) viewWidth else viewHeight).toFloat() / effectiveVideoH
        val uniform = when (scaleMode) {
            ScaleMode.FIT -> minOf(x, y)
            ScaleMode.FILL -> maxOf(x, y)
            ScaleMode.ONE_TO_ONE -> 1f
            ScaleMode.STRETCH -> null
        }
        val sx = videoWidth * (uniform ?: x) * zoom / viewWidth
        val sy = videoHeight * (uniform ?: y) * zoom / viewHeight
        val tx = when (vrCropMode) {
            VrCropMode.NONE -> 0f
            VrCropMode.LEFT -> 0.25f * viewWidth * sx
            VrCropMode.RIGHT -> -0.25f * viewWidth * sx
        }
        return ViewerGeometry(scaleX = sx, scaleY = sy, translationX = tx, translationY = 0f)
    }

    fun rotateLeft(): ViewerTransformState = copy(rotation = (rotation + 270) % 360)
    fun rotateRight(): ViewerTransformState = copy(rotation = (rotation + 90) % 360)

    fun zoomIn(step: Int = 25): ViewerTransformState =
        copy(zoomPercent = (zoomPercent + step).coerceIn(50, 400))

    fun zoomOut(step: Int = 25): ViewerTransformState =
        copy(zoomPercent = (zoomPercent - step).coerceIn(50, 400))

    fun zoomReset(): ViewerTransformState = copy(zoomPercent = 100)

    fun cycleScale(): ViewerTransformState {
        val entries = ScaleMode.entries
        return copy(scaleMode = entries[(scaleMode.ordinal + 1) % entries.size])
    }

    fun showHud(nowMs: Long): ViewerTransformState =
        copy(hudVisible = true, hudLastInteractionMs = nowMs)

    fun hideHud(): ViewerTransformState = copy(hudVisible = false)

    fun isHudShownAt(nowMs: Long, timeoutMs: Long = HUD_AUTO_HIDE_MS): Boolean =
        !cleanFeed && hudVisible && (nowMs - hudLastInteractionMs) < timeoutMs

    fun withToast(message: String, nowMs: Long, durationMs: Long = TOAST_DURATION_MS): ViewerTransformState =
        copy(toastMessage = message, toastExpiresMs = nowMs + durationMs)

    fun activeToastAt(nowMs: Long): String? =
        if (!cleanFeed && !toastMessage.isNullOrBlank() && nowMs < toastExpiresMs) toastMessage else null

    fun cleanFeedBackgroundHex(): String = cleanFeedChroma.hexColor()

    fun formatRecordingClock(): String {
        val mins = recordingDurationSec / 60
        val secs = recordingDurationSec % 60
        return "%02d:%02d".format(mins, secs)
    }

    companion object {
        const val HUD_AUTO_HIDE_MS = 4_000L
        const val TOAST_DURATION_MS = 3_000L
    }
}

object AndroidKeyEventMapper {
    fun toKeyChord(keyCode: Int, isCtrl: Boolean, isAlt: Boolean, isShift: Boolean): KeyChord? {
        val keyName = when (keyCode) {
            KeyEvent.KEYCODE_MENU -> "Menu"
            KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_ENTER -> "Enter"
            KeyEvent.KEYCODE_MEDIA_RECORD -> "MediaRecord"
            KeyEvent.KEYCODE_PLUS, KeyEvent.KEYCODE_EQUALS -> "Plus"
            KeyEvent.KEYCODE_MINUS -> "Minus"
            KeyEvent.KEYCODE_0 -> "0"
            KeyEvent.KEYCODE_C -> "C"
            KeyEvent.KEYCODE_D -> "D"
            KeyEvent.KEYCODE_F -> "F"
            KeyEvent.KEYCODE_L -> "L"
            KeyEvent.KEYCODE_M -> "M"
            KeyEvent.KEYCODE_R -> "R"
            KeyEvent.KEYCODE_S -> "S"
            KeyEvent.KEYCODE_W -> "W"
            else -> if (keyCode in KeyEvent.KEYCODE_A..KeyEvent.KEYCODE_Z) {
                ('A' + (keyCode - KeyEvent.KEYCODE_A)).toString()
            } else null
        } ?: return null

        return KeyChord(keyName, ctrl = isCtrl, alt = isAlt, shift = isShift)
    }

    fun dispatch(
        registry: HotkeyRegistry,
        keyCode: Int,
        isCtrl: Boolean,
        isAlt: Boolean,
        isShift: Boolean,
        controlModeActive: Boolean
    ): TvHotkeyAction? {
        val chord = toKeyChord(keyCode, isCtrl, isAlt, isShift) ?: return null
        return registry.resolve(chord, controlModeActive)
    }
}
