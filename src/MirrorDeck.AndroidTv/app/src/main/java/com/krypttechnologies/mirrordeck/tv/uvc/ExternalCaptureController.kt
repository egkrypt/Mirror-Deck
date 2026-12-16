package com.krypttechnologies.mirrordeck.tv.uvc

import android.annotation.SuppressLint
import android.content.Context
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.media.AudioDeviceInfo
import android.media.AudioManager
import android.os.Handler
import android.os.HandlerThread
import android.util.Size
import android.view.Surface
import android.view.SurfaceHolder
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.io.Closeable

data class ExternalCaptureDevice(
    val cameraId: String,
    val preferredSize: Size,
    val hasUsbAudioInput: Boolean
)

data class ExternalCaptureState(
    val experimentalNotice: String = EXPERIMENTAL_NOTICE,
    val availableDevices: List<ExternalCaptureDevice> = emptyList(),
    val activeCameraId: String? = null,
    val error: String? = null
) {
    companion object {
        const val EXPERIMENTAL_NOTICE = "Experimental (requires USB UVC support in TV firmware)"
    }
}

class ExternalCaptureController(
    private val context: Context
) : Closeable {
    private val gate = Any()
    private var bgThread: HandlerThread? = null
    private var bgHandler: Handler? = null
    private var openCamera: CameraDevice? = null
    private var session: CameraCaptureSession? = null

    private val _state = MutableStateFlow(ExternalCaptureState())
    val state: StateFlow<ExternalCaptureState> = _state.asStateFlow()

    fun probeDevices(): List<ExternalCaptureDevice> {
        val cm = context.getSystemService(CameraManager::class.java) ?: return emptyList()
        val audioMgr = context.getSystemService(AudioManager::class.java)
        val hasUsbAudio = audioMgr?.getDevices(AudioManager.GET_DEVICES_INPUTS)?.any {
            it.type == AudioDeviceInfo.TYPE_USB_DEVICE || it.type == AudioDeviceInfo.TYPE_USB_HEADSET
        } == true

        val found = mutableListOf<ExternalCaptureDevice>()
        runCatching {
            for (id in cm.cameraIdList) {
                val chars = cm.getCameraCharacteristics(id)
                val facing = chars.get(CameraCharacteristics.LENS_FACING)
                if (facing != CameraCharacteristics.LENS_FACING_EXTERNAL) continue
                val map = chars.get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP)
                val sizes = map?.getOutputSizes(SurfaceHolder::class.java)?.sortedByDescending { it.width * it.height }
                val best = sizes?.firstOrNull { it.width <= 3840 && it.height <= 2160 } ?: Size(1920, 1080)
                found.add(ExternalCaptureDevice(id, best, hasUsbAudio))
            }
        }.onFailure { err ->
            _state.value = _state.value.copy(error = err.message ?: "Unable to query external capture devices")
        }
        _state.value = _state.value.copy(availableDevices = found)
        return found
    }

    @SuppressLint("MissingPermission")
    fun startPreview(cameraId: String, surface: Surface) {
        stopPreview()
        val cm = context.getSystemService(CameraManager::class.java) ?: return
        val thread = HandlerThread("MirrorDeck-UvcCapture").apply { start() }
        val handler = Handler(thread.looper)
        synchronized(gate) {
            bgThread = thread
            bgHandler = handler
        }
        try {
            cm.openCamera(
                cameraId,
                object : CameraDevice.StateCallback() {
                    override fun onOpened(camera: CameraDevice) {
                        synchronized(gate) { openCamera = camera }
                        @Suppress("DEPRECATION")
                        runCatching {
                            camera.createCaptureSession(
                                listOf(surface),
                                object : CameraCaptureSession.StateCallback() {
                                    override fun onConfigured(s: CameraCaptureSession) {
                                        synchronized(gate) { session = s }
                                        val req = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW).apply {
                                            addTarget(surface)
                                        }.build()
                                        runCatching { s.setRepeatingRequest(req, null, handler) }
                                        _state.value = _state.value.copy(activeCameraId = cameraId, error = null)
                                    }

                                    override fun onConfigureFailed(s: CameraCaptureSession) {
                                        _state.value = _state.value.copy(error = "UVC preview configuration failed")
                                    }
                                },
                                handler
                            )
                        }
                    }

                    override fun onDisconnected(camera: CameraDevice) {
                        camera.close()
                        _state.value = _state.value.copy(activeCameraId = null)
                    }

                    override fun onError(camera: CameraDevice, error: Int) {
                        camera.close()
                        _state.value = _state.value.copy(activeCameraId = null, error = "UVC camera error ($error)")
                    }
                },
                handler
            )
        } catch (se: SecurityException) {
            _state.value = _state.value.copy(error = "Camera permission required for USB HDMI/UVC capture")
            stopPreview()
        }
    }

    fun stopPreview() {
        synchronized(gate) {
            runCatching { session?.close() }
            runCatching { openCamera?.close() }
            runCatching { bgThread?.quitSafely() }
            session = null
            openCamera = null
            bgHandler = null
            bgThread = null
        }
        _state.value = _state.value.copy(activeCameraId = null)
    }

    override fun close() = stopPreview()
}
