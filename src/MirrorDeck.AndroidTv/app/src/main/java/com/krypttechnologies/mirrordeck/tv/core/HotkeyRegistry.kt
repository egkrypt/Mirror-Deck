package com.krypttechnologies.mirrordeck.tv.core

import java.util.Locale

enum class TvHotkeyAction {
    TOGGLE_OVERLAY,
    SCREENSHOT,
    TOGGLE_RECORDING,
    ROTATE_LEFT,
    ROTATE_RIGHT,
    CYCLE_SCALE,
    TOGGLE_MUTE,
    TOGGLE_CLEAN_FEED,
    TOGGLE_STATS,
    ZOOM_IN,
    ZOOM_OUT,
    ZOOM_RESET,
    DISCONNECT
}

data class KeyChord(
    val key: String,
    val ctrl: Boolean = false,
    val alt: Boolean = false,
    val shift: Boolean = false
) {
    val isReserved: Boolean
        get() = (alt && !ctrl && !shift && key in setOf("F4", "Tab", "Esc")) ||
            (ctrl && alt && !shift && key == "Delete") ||
            (!ctrl && !alt && !shift && key in setOf("Home", "Power", "VolumeUp", "VolumeDown"))

    val isUnmodifiedPrintable: Boolean
        get() = !ctrl && !alt && (
            (key.length == 1 && (key[0] in 'A'..'Z' || key[0] in '0'..'9')) ||
                key in setOf("Plus", "Minus", "Space", "Enter", "Backspace", "Tab")
            )

    fun format(): String {
        if (key.isBlank()) return ""
        val parts = mutableListOf<String>()
        if (ctrl) parts.add("Ctrl")
        if (alt) parts.add("Alt")
        if (shift) parts.add("Shift")
        parts.add(
            when (key) {
                "Plus" -> "+"
                "Minus" -> "-"
                else -> key
            }
        )
        return parts.joinToString("+")
    }

    companion object {
        private val MODIFIER_NAMES = setOf(
            "CTRL", "CONTROL", "LEFTCTRL", "RIGHTCTRL", "LCTRL", "RCTRL",
            "SHIFT", "LEFTSHIFT", "RIGHTSHIFT", "LSHIFT", "RSHIFT",
            "ALT", "LEFTALT", "RIGHTALT", "LALT", "RALT", "WIN", "META"
        )

        fun normalizeKey(raw: String?): String? {
            if (raw.isNullOrBlank()) return null
            val upper = raw.trim().uppercase(Locale.ROOT)
            if (upper in MODIFIER_NAMES) return null

            return when (upper) {
                "+", "PLUS", "ADD", "OEMPLUS" -> "Plus"
                "-", "MINUS", "SUBTRACT", "OEMMINUS" -> "Minus"
                "ESC", "ESCAPE" -> "Esc"
                "ENTER", "RETURN", "DPAD_CENTER" -> "Enter"
                "MENU" -> "Menu"
                "SPACE" -> "Space"
                "TAB" -> "Tab"
                "BACK", "BACKSPACE" -> "Backspace"
                "DEL", "DELETE" -> "Delete"
                "HOME" -> "Home"
                "POWER" -> "Power"
                "VOLUME_UP", "VOLUMEUP" -> "VolumeUp"
                "VOLUME_DOWN", "VOLUMEDOWN" -> "VolumeDown"
                "MUTE", "VOLUME_MUTE" -> "Mute"
                "UP", "DPAD_UP" -> "Up"
                "DOWN", "DPAD_DOWN" -> "Down"
                "LEFT", "DPAD_LEFT" -> "Left"
                "RIGHT", "DPAD_RIGHT" -> "Right"
                "MEDIA_RECORD", "RECORD" -> "MediaRecord"
                else -> {
                    if (upper.length == 1 && (upper[0] in 'A'..'Z' || upper[0] in '0'..'9')) return upper
                    if (upper.length == 2 && upper[0] == 'D' && upper[1] in '0'..'9') return upper[1].toString()
                    if (upper.startsWith("NUMPAD") && upper.length == 7 && upper[6] in '0'..'9') return upper[6].toString()
                    if (upper.startsWith("F") && upper.substring(1).toIntOrNull() in 1..12) {
                        return "F${upper.substring(1).toInt()}"
                    }
                    null
                }
            }
        }

        fun tryParse(text: String?): KeyChord? {
            if (text.isNullOrBlank()) return null
            val raw = text.trim()
            val trailingPlus = raw == "+" || raw.endsWith("++")
            val prefix = when {
                raw == "+" -> ""
                trailingPlus -> raw.dropLast(2)
                else -> raw
            }
            var ctrl = false
            var alt = false
            var shift = false
            var primary: String? = if (trailingPlus) "Plus" else null

            if (prefix.isNotEmpty()) {
                for (token in prefix.split('+')) {
                    val t = token.trim()
                    if (t.isEmpty()) return null
                    when (t.uppercase(Locale.ROOT)) {
                        "CTRL", "CONTROL" -> ctrl = true
                        "ALT" -> alt = true
                        "SHIFT" -> shift = true
                        else -> {
                            val norm = normalizeKey(t) ?: return null
                            if (primary != null) return null
                            primary = norm
                        }
                    }
                }
            }
            val finalKey = primary ?: return null
            return KeyChord(finalKey, ctrl, alt, shift)
        }
    }
}

sealed class RebindResult {
    data class Success(val chord: KeyChord) : RebindResult()
    data object Invalid : RebindResult()
    data object Reserved : RebindResult()
    data class Conflict(val conflictingAction: TvHotkeyAction) : RebindResult()
}

class HotkeyRegistry(overrides: Map<String, String> = emptyMap()) {
    private val bindings = defaultBindings.toMutableMap()

    init {
        for ((actionName, chordText) in overrides) {
            val action = runCatching { TvHotkeyAction.valueOf(actionName) }.getOrNull() ?: continue
            val chord = KeyChord.tryParse(chordText) ?: continue
            if (!chord.isReserved) bindings[action] = chord
        }
    }

    fun get(action: TvHotkeyAction): KeyChord = bindings[action] ?: defaultBindings.getValue(action)

    fun exportOverrides(): Map<String, String> =
        bindings.filter { (k, v) -> defaultBindings[k] != v }.mapKeys { it.key.name }.mapValues { it.value.format() }

    fun rebind(action: TvHotkeyAction, chord: KeyChord): RebindResult {
        if (chord.key.isBlank()) return RebindResult.Invalid
        if (chord.isReserved) return RebindResult.Reserved
        val conflict = bindings.entries.firstOrNull { it.key != action && it.value == chord }?.key
        if (conflict != null) return RebindResult.Conflict(conflict)
        bindings[action] = chord
        return RebindResult.Success(chord)
    }

    fun reset(action: TvHotkeyAction) {
        bindings[action] = defaultBindings.getValue(action)
    }

    fun resetAll() {
        bindings.clear()
        bindings.putAll(defaultBindings)
    }

    fun resolve(chord: KeyChord, controlModeActive: Boolean): TvHotkeyAction? {
        if (controlModeActive && chord.isUnmodifiedPrintable) return null
        return bindings.entries.firstOrNull { it.value == chord }?.key
    }

    companion object {
        val defaultBindings: Map<TvHotkeyAction, KeyChord> = mapOf(
            TvHotkeyAction.TOGGLE_OVERLAY to KeyChord("Menu"),
            TvHotkeyAction.SCREENSHOT to KeyChord("S", ctrl = true),
            TvHotkeyAction.TOGGLE_RECORDING to KeyChord("R", ctrl = true, shift = true),
            TvHotkeyAction.ROTATE_LEFT to KeyChord("L", ctrl = true),
            TvHotkeyAction.ROTATE_RIGHT to KeyChord("R", ctrl = true),
            TvHotkeyAction.CYCLE_SCALE to KeyChord("F", ctrl = true),
            TvHotkeyAction.TOGGLE_MUTE to KeyChord("M", ctrl = true),
            TvHotkeyAction.TOGGLE_CLEAN_FEED to KeyChord("C", ctrl = true, shift = true),
            TvHotkeyAction.TOGGLE_STATS to KeyChord("D", ctrl = true),
            TvHotkeyAction.ZOOM_IN to KeyChord("Plus", ctrl = true),
            TvHotkeyAction.ZOOM_OUT to KeyChord("Minus", ctrl = true),
            TvHotkeyAction.ZOOM_RESET to KeyChord("0", ctrl = true),
            TvHotkeyAction.DISCONNECT to KeyChord("W", ctrl = true)
        )
    }
}
