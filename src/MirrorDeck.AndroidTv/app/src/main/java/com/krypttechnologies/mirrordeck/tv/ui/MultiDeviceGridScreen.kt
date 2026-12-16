package com.krypttechnologies.mirrordeck.tv.ui

import android.view.KeyEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.krypttechnologies.mirrordeck.tv.core.GridLayoutMath
import com.krypttechnologies.mirrordeck.tv.grid.GridAudioFocusMode
import com.krypttechnologies.mirrordeck.tv.grid.GridTileEntry
import com.krypttechnologies.mirrordeck.tv.grid.MultiDeviceGridController
import com.krypttechnologies.mirrordeck.tv.viewer.ScreenshotResult
import com.krypttechnologies.mirrordeck.tv.viewer.TvScreenshotCapturer

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun MultiDeviceGridScreen(
    controller: MultiDeviceGridController,
    tokens: TvThemeTokens,
    onExpandTile: (GridTileEntry) -> Unit
) {
    val snap by controller.state.collectAsState()
    val context = LocalContext.current
    var tileMenuTarget by remember { mutableStateOf<GridTileEntry?>(null) }
    var tileSurfaceMap by remember { mutableStateOf<Map<String, SurfaceView>>(emptyMap()) }
    var noticeText by remember { mutableStateOf("") }

    Column(modifier = Modifier.fillMaxSize(), verticalArrangement = Arrangement.spacedBy(10.dp)) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .background(tokens.surface, RoundedCornerShape(10.dp))
                .border(1.dp, tokens.border, RoundedCornerShape(10.dp))
                .padding(10.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            for (preset in listOf("auto", "1x2", "2x2", "focusStrip")) {
                TvFocusButton(
                    label = when (preset) {
                        "1x2" -> "1×2"
                        "2x2" -> "2×2"
                        "focusStrip" -> "Focus + Strip"
                        else -> "Auto"
                    },
                    tokens = tokens,
                    selected = snap.preset == preset
                ) { controller.setPreset(preset) }
            }
            Spacer(Modifier.weight(1f))
            TvFocusButton(
                label = if (snap.audioFocusMode == GridAudioFocusMode.SOLO_FOCUSED_TILE) "Audio: Solo" else "Audio: Mix All",
                tokens = tokens
            ) {
                val next = if (snap.audioFocusMode == GridAudioFocusMode.SOLO_FOCUSED_TILE) {
                    GridAudioFocusMode.MIX_ALL_ACTIVE
                } else {
                    GridAudioFocusMode.SOLO_FOCUSED_TILE
                }
                controller.setAudioFocusMode(next)
            }
        }

        val banner = noticeText.ifBlank { snap.codecNotice.orEmpty() }
        if (banner.isNotBlank()) {
            Text(banner, color = tokens.warning, fontSize = 13.sp)
        }

        if (snap.tiles.isEmpty()) {
            TvSectionCard("No Active Video Tiles", tokens) {
                Text(
                    "Connect any combination of AirPlay (iPhone/iPad/Mac), Android Phone / VR Headset (ADB), PC WebCodecs (:8765), Direct LAN Stream (:8764), or USB HDMI Capture to view simultaneous hardware-decoded tiles side-by-side.",
                    color = tokens.textMuted,
                    fontSize = 15.sp
                )
            }
        } else {
            BoxWithConstraints(
                modifier = Modifier
                    .weight(1f)
                    .fillMaxWidth()
                    .background(tokens.videoBackground, RoundedCornerShape(10.dp))
            ) {
                val density = LocalDensity.current
                val widthPx = with(density) { maxWidth.toPx().toDouble() }
                val heightPx = with(density) { maxHeight.toPx().toDouble() }
                val gapPx = with(density) { 10.dp.toPx().toDouble() }
                val rects = remember(snap.preset, snap.tiles.size, widthPx, heightPx) {
                    GridLayoutMath.computeTiles(snap.preset, snap.tiles.size, 0.0, 0.0, widthPx, heightPx, gapPx)
                }

                snap.tiles.forEachIndexed { idx, tile ->
                    val rect = rects.getOrNull(idx) ?: return@forEachIndexed
                    val xDp = with(density) { rect.x.toFloat().toDp() }
                    val yDp = with(density) { rect.y.toFloat().toDp() }
                    val wDp = with(density) { rect.width.toFloat().toDp() }
                    val hDp = with(density) { rect.height.toFloat().toDp() }
                    val isFocused = tile.runId == snap.focusedRunId
                    var hasDpadFocus by remember { mutableStateOf(false) }

                    Box(
                        modifier = Modifier
                            .offset(x = xDp, y = yDp)
                            .size(width = wDp, height = hDp)
                            .border(
                                width = if (hasDpadFocus || isFocused) 3.dp else 1.dp,
                                color = if (hasDpadFocus || isFocused) tokens.accent else tokens.border,
                                shape = RoundedCornerShape(8.dp)
                            )
                            .onFocusChanged { f ->
                                hasDpadFocus = f.isFocused
                                if (f.isFocused) controller.focusTile(tile.runId)
                            }
                            .focusable()
                            .clickable { onExpandTile(tile) }
                            .onKeyEvent { kev ->
                                if (kev.type != KeyEventType.KeyDown) return@onKeyEvent false
                                when (kev.nativeKeyEvent.keyCode) {
                                    KeyEvent.KEYCODE_DPAD_CENTER, KeyEvent.KEYCODE_ENTER -> {
                                        onExpandTile(tile)
                                        true
                                    }
                                    KeyEvent.KEYCODE_MENU -> {
                                        tileMenuTarget = tile
                                        true
                                    }
                                    else -> false
                                }
                            }
                    ) {
                        AndroidView(
                            modifier = Modifier
                                .fillMaxSize()
                                .graphicsLayer(rotationZ = tile.rotation.toFloat()),
                            factory = { ctx ->
                                SurfaceView(ctx).apply {
                                    holder.addCallback(object : SurfaceHolder.Callback {
                                        override fun surfaceCreated(holder: SurfaceHolder) {
                                            tile.videoDecoder.attachSurface(holder.surface)
                                        }

                                        override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {
                                            tile.videoDecoder.attachSurface(holder.surface)
                                        }

                                        override fun surfaceDestroyed(holder: SurfaceHolder) {
                                            tile.videoDecoder.attachSurface(null)
                                        }
                                    })
                                    tileSurfaceMap = tileSurfaceMap + (tile.runId to this)
                                }
                            }
                        )
                        Row(
                            modifier = Modifier
                                .align(Alignment.TopStart)
                                .fillMaxWidth()
                                .background(Color(0x99000000))
                                .padding(horizontal = 10.dp, vertical = 5.dp),
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Text(
                                "${tile.name} · ${tile.kind.name}",
                                color = Color.White,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Medium
                            )
                            Text(
                                (if (tile.hardwareAccelerated) "HW" else "SW") + if (tile.muted) " · Muted" else " · Audio",
                                color = if (tile.muted) Color(0xFF94A3B8) else tokens.success,
                                fontSize = 12.sp
                            )
                        }
                    }
                }
            }
        }

        tileMenuTarget?.let { target ->
            TvSectionCard("Tile Menu · ${target.name}", tokens) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TvFocusButton("Solo Audio", tokens) {
                        controller.setAudioFocusMode(GridAudioFocusMode.SOLO_FOCUSED_TILE)
                        controller.focusTile(target.runId)
                        tileMenuTarget = null
                    }
                    TvFocusButton("Rotate 90°", tokens) {
                        controller.rotateTile(target.runId)
                        tileMenuTarget = null
                    }
                    TvFocusButton("Screenshot", tokens) {
                        val sv = tileSurfaceMap[target.runId]
                        if (sv != null) {
                            TvScreenshotCapturer.captureSurfaceView(context, sv, target.name) { res ->
                                noticeText = when (res) {
                                    is ScreenshotResult.Saved -> "Tile screenshot saved: ${res.displayName}"
                                    is ScreenshotResult.Failed -> res.reason
                                }
                            }
                        }
                        tileMenuTarget = null
                    }
                    TvFocusButton("Fullscreen", tokens) {
                        tileMenuTarget = null
                        onExpandTile(target)
                    }
                    TvFocusButton("Disconnect Tile", tokens, isDanger = true) {
                        target.onDisconnectRequested()
                        controller.removeTile(target.runId)
                        tileMenuTarget = null
                    }
                    TvFocusButton("Close", tokens) { tileMenuTarget = null }
                }
            }
        }
    }
}
