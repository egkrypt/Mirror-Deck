package com.krypttechnologies.mirrordeck.tv.ui

import android.graphics.SurfaceTexture
import android.view.KeyEvent
import android.view.Surface
import android.view.TextureView
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.focusable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.onKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.tv.material3.ExperimentalTvMaterial3Api
import androidx.tv.material3.Text
import com.krypttechnologies.mirrordeck.tv.ReceiverController
import com.krypttechnologies.mirrordeck.tv.ViewerToolCallbacks
import com.krypttechnologies.mirrordeck.tv.core.CleanFeedChroma
import com.krypttechnologies.mirrordeck.tv.core.HotkeyRegistry
import com.krypttechnologies.mirrordeck.tv.core.TvHotkeyAction
import com.krypttechnologies.mirrordeck.tv.media.HardwareVideoDecoder
import com.krypttechnologies.mirrordeck.tv.media.VideoDecoderStats
import com.krypttechnologies.mirrordeck.tv.viewer.AndroidKeyEventMapper
import com.krypttechnologies.mirrordeck.tv.viewer.RecordingStopReason
import com.krypttechnologies.mirrordeck.tv.viewer.ScreenshotResult
import com.krypttechnologies.mirrordeck.tv.viewer.TvMp4Recorder
import com.krypttechnologies.mirrordeck.tv.viewer.TvScreenshotCapturer
import kotlinx.coroutines.delay

@OptIn(ExperimentalTvMaterial3Api::class)
@Composable
fun FullscreenViewerScreen(
    deviceName: String,
    companionUrl: String,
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
    val viewerState by ReceiverController.viewerState.collectAsState()
    var nowMs by remember { mutableLongStateOf(System.currentTimeMillis()) }
    var textureViewRef by remember { mutableStateOf<TextureView?>(null) }
    var recorderRef by remember { mutableStateOf<TvMp4Recorder?>(null) }

    LaunchedEffect(initialChroma) {
        ReceiverController.setCleanFeedChroma(initialChroma)
    }

    LaunchedEffect(Unit) {
        while (true) {
            delay(500L)
            nowMs = System.currentTimeMillis()
            recorderRef?.let { rec ->
                if (ReceiverController.viewerState.value.recordingActive) {
                    ReceiverController.updateViewerState {
                        it.copy(recordingDurationSec = rec.currentDurationSeconds())
                    }
                }
            }
        }
    }

    fun triggerScreenshot() {
        val tv = textureViewRef ?: return
        TvScreenshotCapturer.captureTextureView(context, tv, deviceName) { res ->
            val t = System.currentTimeMillis()
            nowMs = t
            ReceiverController.updateViewerState { st ->
                when (res) {
                    is ScreenshotResult.Saved -> st.withToast("Saved screenshot: ${res.displayName}", t)
                    is ScreenshotResult.Failed -> st.withToast(res.reason, t)
                }
            }
        }
    }

    fun toggleRecording() {
        val t = System.currentTimeMillis()
        nowMs = t
        val existing = recorderRef
        if (existing != null && ReceiverController.viewerState.value.recordingActive) {
            videoDecoder.setSampleTap(null)
            val stopRes = existing.stop()
            recorderRef = null
            val msg = when (stopRes) {
                is RecordingStopReason.Completed -> "Saved MP4: ${stopRes.fileName}"
                is RecordingStopReason.LowStorageAborted -> "Low storage (<200 MB): saved ${stopRes.fileName}"
                is RecordingStopReason.Failed -> stopRes.reason
            }
            ReceiverController.updateViewerState {
                it.copy(recordingActive = false, recordingDurationSec = 0).withToast(msg, t)
            }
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
            ReceiverController.updateViewerState {
                it.copy(recordingActive = false, recordingDurationSec = 0).withToast(msg, System.currentTimeMillis())
            }
        }
        rec.updateVideoDimensions(stats.width, stats.height)
        if (rec.start()) {
            recorderRef = rec
            videoDecoder.setSampleTap(rec)
            ReceiverController.updateViewerState {
                it.copy(recordingActive = true, recordingDurationSec = 0)
                    .withToast("Recording MP4 to Movies/Mirror Deck...", t)
            }
        } else {
            ReceiverController.updateViewerState {
                it.withToast("Cannot start recording (requires >= 200 MB free space).", t)
            }
        }
    }

    DisposableEffect(videoDecoder, deviceName) {
        ReceiverController.registerViewerToolCallbacks(
            object : ViewerToolCallbacks {
                override fun onScreenshot() = triggerScreenshot()
                override fun onToggleRecord() = toggleRecording()
                override fun onMuteChanged(muted: Boolean) = onMuteChanged(muted)
                override fun onDisconnect() = onDisconnect()
                override fun onCloseViewer() = onCloseViewer()
            }
        )
        onDispose {
            ReceiverController.registerViewerToolCallbacks(null)
            recorderRef?.let {
                videoDecoder.setSampleTap(null)
                it.stop()
            }
            recorderRef = null
            videoDecoder.attachSurface(null)
        }
    }

    fun dispatchHotkeyAction(action: TvHotkeyAction) {
        val cmd = when (action) {
            TvHotkeyAction.SCREENSHOT -> "screenshot"
            TvHotkeyAction.TOGGLE_RECORDING -> "toggleRecord"
            TvHotkeyAction.ROTATE_LEFT -> "rotateLeft"
            TvHotkeyAction.ROTATE_RIGHT -> "rotateRight"
            TvHotkeyAction.CYCLE_SCALE -> "cycleScale"
            TvHotkeyAction.TOGGLE_MUTE -> "toggleMute"
            TvHotkeyAction.TOGGLE_CLEAN_FEED -> "toggleCleanFeed"
            TvHotkeyAction.TOGGLE_STATS -> "toggleStats"
            TvHotkeyAction.ZOOM_IN -> "zoomIn"
            TvHotkeyAction.ZOOM_OUT -> "zoomOut"
            TvHotkeyAction.ZOOM_RESET -> "zoomReset"
            TvHotkeyAction.DISCONNECT -> "disconnect"
            TvHotkeyAction.TOGGLE_OVERLAY -> "toggleStats"
        }
        ReceiverController.applyViewerCommand(cmd)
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
    val geometry = viewerState.transformGeometry(viewport.width, viewport.height, stats.width, stats.height)
    val focus = remember { FocusRequester() }
    LaunchedEffect(Unit) { focus.requestFocus() }
    androidx.activity.compose.BackHandler { onCloseViewer() }

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(bgColor)
            .clipToBounds()
            .onSizeChanged { viewport = it }
            .focusRequester(focus)
            .onKeyEvent { keyEv ->
                if (keyEv.type != KeyEventType.KeyDown) return@onKeyEvent false
                val native = keyEv.nativeKeyEvent
                if (native.keyCode == KeyEvent.KEYCODE_BACK || native.keyCode == KeyEvent.KEYCODE_ESCAPE) {
                    onCloseViewer()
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
                    dispatchHotkeyAction(action)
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
                    scaleX = geometry.scaleX,
                    scaleY = geometry.scaleY,
                    translationX = geometry.translationX,
                    translationY = geometry.translationY
                ),
            factory = { ctx ->
                TextureView(ctx).apply {
                    isOpaque = false
                    var attachedSurface: Surface? = null
                    surfaceTextureListener = object : TextureView.SurfaceTextureListener {
                        override fun onSurfaceTextureAvailable(st: SurfaceTexture, width: Int, height: Int) {
                            attachedSurface?.release()
                            val surf = Surface(st)
                            attachedSurface = surf
                            videoDecoder.attachSurface(surf)
                        }

                        override fun onSurfaceTextureSizeChanged(st: SurfaceTexture, width: Int, height: Int) {
                            if (attachedSurface == null || attachedSurface?.isValid != true) {
                                attachedSurface?.release()
                                val surf = Surface(st)
                                attachedSurface = surf
                                videoDecoder.attachSurface(surf)
                            }
                        }

                        override fun onSurfaceTextureDestroyed(st: SurfaceTexture): Boolean {
                            videoDecoder.attachSurface(null)
                            attachedSurface?.release()
                            attachedSurface = null
                            return true
                        }

                        override fun onSurfaceTextureUpdated(st: SurfaceTexture) {}
                    }
                    textureViewRef = this
                }
            }
        )

        if (!viewerState.cleanFeed && stats.framesDecoded == 0L) {
            Column(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .padding(horizontal = TvSafeArea.OVERSCAN_HORIZONTAL, vertical = TvSafeArea.OVERSCAN_VERTICAL)
                    .background(Color(0xC80E1118), RoundedCornerShape(12.dp))
                    .border(1.dp, tokens.border, RoundedCornerShape(12.dp))
                    .padding(horizontal = 18.dp, vertical = 10.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                val diagLine = if (!stats.lastError.isNullOrBlank()) {
                    "Decoder error: ${stats.lastError}"
                } else if (stats.framesReceived > 0) {
                    "Connected to $deviceName · Initializing ${stats.codec.name} (${stats.width}x${stats.height})..."
                } else {
                    "Connected to $deviceName · Waiting for video stream..."
                }
                Text(diagLine, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Medium)
                val controlHint = if (companionUrl.isNotBlank()) {
                    "Viewer controls moved to Companion Remote: $companionUrl · Press Back to exit"
                } else {
                    "Use Companion Web Remote for zoom/fit/rotate/record · Press Back to exit"
                }
                Text(controlHint, color = tokens.textMuted, fontSize = 12.sp)
            }
        }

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
                    "Decode: ${if (stats.hardwareAccelerated) "HW" else "SW"} ${stats.codecName.ifBlank { "MediaCodec" }} · Rx/Dec: ${stats.framesReceived}/${stats.framesDecoded}",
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
    }
}
