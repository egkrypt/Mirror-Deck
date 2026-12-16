package com.krypttechnologies.mirrordeck.tv.ui

import android.view.KeyEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.focusable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.unit.IntSize
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.HotkeyRegistry
import com.krypttechnologies.mirrordeck.tv.core.ScaleMode
import com.krypttechnologies.mirrordeck.tv.core.TvHotkeyAction
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import com.krypttechnologies.mirrordeck.tv.media.VideoDecoderStats
import com.krypttechnologies.mirrordeck.tv.viewer.AndroidKeyEventMapper
import com.krypttechnologies.mirrordeck.tv.viewer.RecordingStopReason
import com.krypttechnologies.mirrordeck.tv.viewer.ScreenshotResult
import com.krypttechnologies.mirrordeck.tv.viewer.TvMp4Recorder
import com.krypttechnologies.mirrordeck.tv.viewer.TvScreenshotCapturer
import com.krypttechnologies.mirrordeck.tv.viewer.ViewerTransformState
import kotlinx.coroutines.delay

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun FullscreenViewerScreen(
    deviceName: String,
    videoDecoder: HardwareVideoDecoder,
    stats: VideoDecoderStats,
    tokens: TvThemeTokens,
    initialChroma: CleanFeedChroma,
    hotkeyRegistry: HotkeyRegistry,
    controlModeActive: Boolean = false,
    onMuteChanged: (Boolean) -> Unit,
    onDisconnect: () -> Unit,
    onCloseViewer: () -> Unit
) {
    val context = LocalContext.current
    var viewerState by remember {
        mutableStateOf(
            ViewerTransformState(
                cleanFeedChroma = initialChroma,
                hudLastInteractionMs = System.currentTimeMillis()
            )
        )
    }
    var nowMs by remember { mutableLongStateOf(System.currentTimeMillis()) }
    var surfaceViewRef by remember { mutableStateOf<SurfaceView?>(null) }
    var recorderRef by remember { mutableStateOf<TvMp4Recorder?>(null) }

    LaunchedEffect(Unit) {
        while (true) {
            delay(500L)
            nowMs = System.currentTimeMillis()
            recorderRef?.let { rec ->
                if (viewerState.recordingActive) {
                    viewerState = viewerState.copy(recordingDurationSec = rec.currentDurationSeconds())
                }
            }
        }
    }

    DisposableEffect(videoDecoder) {
        onDispose {
            recorderRef?.let {
                videoDecoder.setSampleTap(null)
                it.stop()
            }
            recorderRef = null
            videoDecoder.attachSurface(null)
        }
    }

    fun touchHud() {
        nowMs = System.currentTimeMillis()
        viewerState = viewerState.showHud(nowMs)
    }

    fun triggerScreenshot() {
        val sv = surfaceViewRef ?: return
        TvScreenshotCapturer.captureSurfaceView(context, sv, deviceName) { res ->
            nowMs = System.currentTimeMillis()
            viewerState = when (res) {
                is ScreenshotResult.Saved -> viewerState.withToast("Saved screenshot: ${res.displayName}", nowMs)
                is ScreenshotResult.Failed -> viewerState.withToast(res.reason, nowMs)
            }
        }
    }

    fun toggleRecording() {
        nowMs = System.currentTimeMillis()
        val existing = recorderRef
        if (existing != null && viewerState.recordingActive) {
            videoDecoder.setSampleTap(null)
            val stopRes = existing.stop()
            recorderRef = null
            viewerState = viewerState.copy(recordingActive = false, recordingDurationSec = 0)
            val msg = when (stopRes) {
                is RecordingStopReason.Completed -> "Saved MP4: ${stopRes.fileName}"
                is RecordingStopReason.LowStorageAborted -> "Low storage (<200 MB): saved ${stopRes.fileName}"
                is RecordingStopReason.Failed -> stopRes.reason
            }
            viewerState = viewerState.withToast(msg, nowMs)
            return
        }

        val rec = TvMp4Recorder(context, deviceName) { autoReason ->
            videoDecoder.setSampleTap(null)
            recorderRef = null
            val msg = when (autoReason) {
                is RecordingStopReason.LowStorageAborted -> "Stopped (<200 MB free): ${autoReason.fileName}"
                is RecordingStopReason.Completed -> "Saved MP4: ${autoReason.fileName}"
                is RecordingStopReason.Failed -> autoReason.reason
            }
            viewerState = viewerState.copy(recordingActive = false, recordingDurationSec = 0)
                .withToast(msg, System.currentTimeMillis())
        }
        rec.updateVideoDimensions(stats.width, stats.height)
        if (rec.start()) {
            recorderRef = rec
            videoDecoder.setSampleTap(rec)
            viewerState = viewerState.copy(recordingActive = true, recordingDurationSec = 0)
                .withToast("Recording MP4 to Movies/Mirror Deck...", nowMs)
        } else {
            viewerState = viewerState.withToast("Cannot start recording (requires >= 200 MB free space).", nowMs)
        }
    }

    fun handleAction(action: TvHotkeyAction) {
        touchHud()
        when (action) {
            TvHotkeyAction.TOGGLE_OVERLAY -> viewerState = if (viewerState.isHudShownAt(nowMs)) viewerState.hideHud() else viewerState.showHud(nowMs)
            TvHotkeyAction.SCREENSHOT -> triggerScreenshot()
            TvHotkeyAction.TOGGLE_RECORDING -> toggleRecording()
            TvHotkeyAction.ROTATE_LEFT -> viewerState = viewerState.rotateLeft()
            TvHotkeyAction.ROTATE_RIGHT -> viewerState = viewerState.rotateRight()
            TvHotkeyAction.CYCLE_SCALE -> viewerState = viewerState.cycleScale()
            TvHotkeyAction.TOGGLE_MUTE -> {
                val nextMute = !viewerState.muted
                viewerState = viewerState.copy(muted = nextMute)
                onMuteChanged(nextMute)
            }
            TvHotkeyAction.TOGGLE_CLEAN_FEED -> viewerState = viewerState.copy(cleanFeed = !viewerState.cleanFeed)
            TvHotkeyAction.TOGGLE_STATS -> viewerState = viewerState.copy(showStats = !viewerState.showStats)
            TvHotkeyAction.ZOOM_IN -> viewerState = viewerState.zoomIn()
            TvHotkeyAction.ZOOM_OUT -> viewerState = viewerState.zoomOut()
            TvHotkeyAction.ZOOM_RESET -> viewerState = viewerState.zoomReset()
            TvHotkeyAction.DISCONNECT -> onDisconnect()
        }
    }

    val bgColor = if (viewerState.cleanFeed) {
        when (viewerState.cleanFeedChroma) {
            CleanFeedChroma.BLACK -> Color.Black
            CleanFeedChroma.CHROMA_GREEN -> Color(0xFF00FF00)
            CleanFeedChroma.CHROMA_BLUE -> Color(0xFF0000FF)
        }
    } else {
        tokens.videoBackground
    }

    var viewport by remember { mutableStateOf(IntSize.Zero) }
    val scales = viewerState.scales(viewport.width, viewport.height, stats.width, stats.height)
    val focus = remember { FocusRequester() }
    LaunchedEffect(viewerState.isHudShownAt(nowMs)) { focus.requestFocus() }
    androidx.activity.compose.BackHandler { onCloseViewer() }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(bgColor)
            .onSizeChanged { viewport = it }
            .focusRequester(focus)
            .onKeyEvent { keyEv ->
                if (keyEv.type != KeyEventType.KeyDown) return@onKeyEvent false
                val native = keyEv.nativeKeyEvent
                if (native.keyCode == KeyEvent.KEYCODE_BACK || native.keyCode == KeyEvent.KEYCODE_ESCAPE) {
                    onCloseViewer()
                    return@onKeyEvent true
                }
                if (native.keyCode == KeyEvent.KEYCODE_DPAD_CENTER || native.keyCode == KeyEvent.KEYCODE_MENU) {
                    handleAction(TvHotkeyAction.TOGGLE_OVERLAY)
                    return@onKeyEvent true
                }
                val action = AndroidKeyEventMapper.dispatch(
                    registry = hotkeyRegistry,
                    keyCode = native.keyCode,
                    isCtrl = native.isCtrlPressed,
                    isAlt = native.isAltPressed,
                    isShift = native.isShiftPressed,
                    controlModeActive = controlModeActive
                )
                if (action != null) {
                    handleAction(action)
                    true
                } else {
                    false
                }
            }
            .focusable()
    ) {
        AndroidView(
            modifier = Modifier
                .fillMaxSize()
                .graphicsLayer(
                    rotationZ = viewerState.rotation.toFloat(),
                    scaleX = scales.first,
                    scaleY = scales.second
                ),
            factory = { ctx ->
                SurfaceView(ctx).apply {
                    holder.addCallback(object : SurfaceHolder.Callback {
                        override fun surfaceCreated(holder: SurfaceHolder) {
                            videoDecoder.attachSurface(holder.surface)
                        }

                        override fun surfaceChanged(holder: SurfaceHolder, format: Int, width: Int, height: Int) {
                            videoDecoder.attachSurface(holder.surface)
                        }

                        override fun surfaceDestroyed(holder: SurfaceHolder) {
                            videoDecoder.attachSurface(null)
                        }
                    })
                    surfaceViewRef = this
                }
            }
        )

        if (!viewerState.cleanFeed && viewerState.recordingActive) {
            Row(
                modifier = Modifier
                    .align(Alignment.TopEnd)
                    .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL)
                    .background(Color(0xAA000000), RoundedCornerShape(999.dp))
                    .padding(horizontal = 12.dp, vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Box(modifier = Modifier.size(10.dp).background(Color(0xFFEF4444), CircleShape))
                Text("REC ${viewerState.formatRecordingClock()}", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Bold)
            }
        }

        if (!viewerState.cleanFeed && viewerState.showStats) {
            Column(
                modifier = Modifier
                    .align(Alignment.TopStart)
                    .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL)
                    .background(Color(0xB80E1118), RoundedCornerShape(10.dp))
                    .border(1.dp, tokens.border, RoundedCornerShape(10.dp))
                    .padding(12.dp)
            ) {
                Text("$deviceName · ${stats.codec.name} · ${stats.width}x${stats.height}@${stats.fps}", color = Color.White, fontSize = 13.sp)
                Text(
                    "Decode: ${if (stats.hardwareAccelerated) "Hardware MediaCodec" else "Software"} · Dropped: ${stats.droppedPackets}",
                    color = tokens.textMuted,
                    fontSize = 12.sp
                )
            }
        }

        viewerState.activeToastAt(nowMs)?.let { toast ->
            Box(
                modifier = Modifier
                    .align(Alignment.TopCenter)
                    .padding(top = TvSafeArea.OVERSCAN_VERTICAL)
                    .background(tokens.surface, RoundedCornerShape(10.dp))
                    .border(1.dp, tokens.accent, RoundedCornerShape(10.dp))
                    .padding(horizontal = 16.dp, vertical = 8.dp)
            ) {
                Text(toast, color = tokens.text, fontSize = 14.sp)
            }
        }

        if (viewerState.isHudShownAt(nowMs)) {
            Row(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth()
                    .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL)
                    .background(tokens.surface.copy(alpha = 0.92f), RoundedCornerShape(14.dp))
                    .border(1.dp, tokens.border, RoundedCornerShape(14.dp))
                    .horizontalScroll(rememberScrollState())
                    .padding(12.dp),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                TvFocusButton("Rotate L", tokens) { handleAction(TvHotkeyAction.ROTATE_LEFT) }
                TvFocusButton("Rotate R", tokens) { handleAction(TvHotkeyAction.ROTATE_RIGHT) }
                TvFocusButton("Zoom −", tokens) { handleAction(TvHotkeyAction.ZOOM_OUT) }
                TvFocusButton("Zoom + ${viewerState.zoomPercent}%", tokens) { handleAction(TvHotkeyAction.ZOOM_IN) }
                TvFocusButton(viewerState.scaleMode.name, tokens) { handleAction(TvHotkeyAction.CYCLE_SCALE) }
                TvFocusButton(if (viewerState.muted) "Unmute" else "Mute", tokens, selected = viewerState.muted) {
                    handleAction(TvHotkeyAction.TOGGLE_MUTE)
                }
                TvFocusButton("Clean Feed", tokens, selected = viewerState.cleanFeed) { handleAction(TvHotkeyAction.TOGGLE_CLEAN_FEED) }
                TvFocusButton("Stats", tokens, selected = viewerState.showStats) { handleAction(TvHotkeyAction.TOGGLE_STATS) }
                TvFocusButton("Screenshot", tokens) { handleAction(TvHotkeyAction.SCREENSHOT) }
                TvFocusButton(if (viewerState.recordingActive) "Stop Rec" else "Record", tokens, selected = viewerState.recordingActive, isDanger = viewerState.recordingActive) {
                    handleAction(TvHotkeyAction.TOGGLE_RECORDING)
                }
                TvFocusButton("Disconnect", tokens, isDanger = true) { handleAction(TvHotkeyAction.DISCONNECT) }
                TvFocusButton("Exit Viewer", tokens) { onCloseViewer() }
            }
        }
    }
}
