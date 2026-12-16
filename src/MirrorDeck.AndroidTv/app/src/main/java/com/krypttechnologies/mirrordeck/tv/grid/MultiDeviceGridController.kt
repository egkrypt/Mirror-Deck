package com.krypttechnologies.mirrordeck.tv.grid

import com.krypttechnologies.mirrordeck.tv.core.GridLayoutMath
import com.krypttechnologies.mirrordeck.tv.core.ScaleMode
import com.krypttechnologies.mirrordeck.tv.core.SessionKind
import com.krypttechnologies.mirrordeck.tv.core.TileRect
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

enum class GridAudioFocusMode {
    SOLO_FOCUSED_TILE,
    MIX_ALL_ACTIVE
}

data class GridTileAdmission(
    val allowed: Boolean,
    val hardwareAccelerated: Boolean,
    val recommendedWidth: Int,
    val recommendedHeight: Int,
    val recommendedFps: Int,
    val notice: String? = null
)

object GridCodecAdmissionGuard {
    const val MAX_TILES = 4

    fun evaluate(currentTileCount: Int, maxHardwareInstances: Int): GridTileAdmission {
        if (currentTileCount >= MAX_TILES) {
            return GridTileAdmission(
                allowed = false,
                hardwareAccelerated = false,
                recommendedWidth = 1280,
                recommendedHeight = 720,
                recommendedFps = 30,
                notice = "Maximum of $MAX_TILES concurrent video tiles reached."
            )
        }
        val safeHwCap = maxHardwareInstances.coerceAtLeast(1)
        val totalAfterAdd = currentTileCount + 1
        val useHardware = currentTileCount < safeHwCap
        val (recW, recH, recFps) = when {
            totalAfterAdd == 1 -> Triple(1920, 1080, 60)
            totalAfterAdd == 2 -> Triple(1920, 1080, 30)
            else -> Triple(1280, 720, 30)
        }
        val notice = if (!useHardware) {
            "Hardware decoder cap ($safeHwCap) reached; tile using software decode at ${recH}p$recFps."
        } else {
            null
        }
        return GridTileAdmission(
            allowed = true,
            hardwareAccelerated = useHardware,
            recommendedWidth = recW,
            recommendedHeight = recH,
            recommendedFps = recFps,
            notice = notice
        )
    }
}

data class GridTileEntry(
    val runId: String,
    val deviceId: String,
    val name: String,
    val kind: SessionKind,
    val videoDecoder: HardwareVideoDecoder,
    val rotation: Int = 0,
    val scaleMode: ScaleMode = ScaleMode.FIT,
    val muted: Boolean = false,
    val hardwareAccelerated: Boolean = true,
    val onMuteChanged: (Boolean) -> Unit = {},
    val onDisconnectRequested: () -> Unit = {}
)

data class GridStateSnapshot(
    val preset: String = "auto",
    val tiles: List<GridTileEntry> = emptyList(),
    val focusedRunId: String? = null,
    val audioFocusMode: GridAudioFocusMode = GridAudioFocusMode.SOLO_FOCUSED_TILE,
    val codecNotice: String? = null
)

class MultiDeviceGridController(
    private var maxHardwareInstances: Int = 4
) {
    private val gate = Any()
    private val _state = MutableStateFlow(GridStateSnapshot())
    val state: StateFlow<GridStateSnapshot> = _state.asStateFlow()

    fun setMaxHardwareInstances(maxInstances: Int) {
        synchronized(gate) {
            maxHardwareInstances = maxInstances.coerceAtLeast(1)
        }
    }

    fun addTile(
        runId: String,
        deviceId: String,
        name: String,
        kind: SessionKind,
        videoDecoder: HardwareVideoDecoder = HardwareVideoDecoder(),
        onMuteChanged: (Boolean) -> Unit = {},
        onDisconnectRequested: () -> Unit = {}
    ): GridTileAdmission = synchronized(gate) {
        val current = _state.value
        val existingIdx = current.tiles.indexOfFirst { it.runId == runId || it.deviceId.equals(deviceId, true) }
        if (existingIdx >= 0) {
            return GridTileAdmission(true, current.tiles[existingIdx].hardwareAccelerated, 1920, 1080, 60)
        }

        val admission = GridCodecAdmissionGuard.evaluate(current.tiles.size, maxHardwareInstances)
        if (!admission.allowed) {
            _state.value = current.copy(codecNotice = admission.notice)
            return admission
        }

        val entry = GridTileEntry(
            runId = runId,
            deviceId = deviceId,
            name = name,
            kind = kind,
            videoDecoder = videoDecoder,
            hardwareAccelerated = admission.hardwareAccelerated,
            onMuteChanged = onMuteChanged,
            onDisconnectRequested = onDisconnectRequested
        )
        val nextFocused = current.focusedRunId ?: runId
        val nextList = current.tiles + entry
        val applied = applyAudioFocusLocked(nextList, nextFocused, current.audioFocusMode)
        _state.value = current.copy(
            tiles = applied,
            focusedRunId = nextFocused,
            codecNotice = admission.notice
        )
        admission
    }

    fun focusTile(runId: String) = synchronized(gate) {
        val current = _state.value
        if (current.tiles.none { it.runId == runId }) return@synchronized
        val applied = applyAudioFocusLocked(current.tiles, runId, current.audioFocusMode)
        _state.value = current.copy(tiles = applied, focusedRunId = runId)
    }

    fun setAudioFocusMode(mode: GridAudioFocusMode) = synchronized(gate) {
        val current = _state.value
        val applied = applyAudioFocusLocked(current.tiles, current.focusedRunId, mode)
        _state.value = current.copy(tiles = applied, audioFocusMode = mode)
    }

    fun setPreset(preset: String) = synchronized(gate) {
        val normalized = when (preset.trim().lowercase()) {
            "1x2", "2x2", "focusstrip" -> if (preset.equals("focusstrip", true)) "focusStrip" else preset.lowercase()
            else -> "auto"
        }
        _state.value = _state.value.copy(preset = normalized)
    }

    fun rotateTile(runId: String) = synchronized(gate) {
        val current = _state.value
        val nextTiles = current.tiles.map {
            if (it.runId == runId) it.copy(rotation = (it.rotation + 90) % 360) else it
        }
        _state.value = current.copy(tiles = nextTiles)
    }

    fun removeTile(runId: String): Boolean = synchronized(gate) {
        val current = _state.value
        val target = current.tiles.firstOrNull { it.runId == runId } ?: return@synchronized false
        runCatching { target.videoDecoder.stop() }
        val remaining = current.tiles.filterNot { it.runId == runId }
        val nextFocus = if (current.focusedRunId == runId) remaining.firstOrNull()?.runId else current.focusedRunId
        val applied = applyAudioFocusLocked(remaining, nextFocus, current.audioFocusMode)
        _state.value = current.copy(
            tiles = applied,
            focusedRunId = nextFocus,
            codecNotice = if (remaining.size <= maxHardwareInstances) null else current.codecNotice
        )
        true
    }

    fun computeTileRects(areaWidth: Double, areaHeight: Double, gap: Double = 10.0): List<TileRect> {
        val snap = _state.value
        return GridLayoutMath.computeTiles(snap.preset, snap.tiles.size, 0.0, 0.0, areaWidth, areaHeight, gap)
    }

    fun clearAll() = synchronized(gate) {
        _state.value.tiles.forEach { tile ->
            runCatching { tile.videoDecoder.stop() }
        }
        _state.value = GridStateSnapshot(preset = _state.value.preset, audioFocusMode = _state.value.audioFocusMode)
    }

    private fun applyAudioFocusLocked(
        tiles: List<GridTileEntry>,
        focusedRunId: String?,
        mode: GridAudioFocusMode
    ): List<GridTileEntry> = tiles.map { tile ->
        val shouldMute = when (mode) {
            GridAudioFocusMode.MIX_ALL_ACTIVE -> false
            GridAudioFocusMode.SOLO_FOCUSED_TILE -> tile.runId != focusedRunId
        }
        tile.onMuteChanged(shouldMute)
        if (tile.muted != shouldMute) tile.copy(muted = shouldMute) else tile
    }
}
