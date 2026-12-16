package com.krypttechnologies.mirrordeck.tv.core

import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import java.util.UUID

enum class SessionKind {
    AIRPLAY,
    AIRPLAY_AUDIO,
    ANDROID_WIFI,
    ANDROID_USB,
    VR_HEADSET,
    PC_WEBRTC,
    PC_LAN_STREAM,
    UVC_HDMI;

    val isAirPlay: Boolean
        get() = this == AIRPLAY || this == AIRPLAY_AUDIO

    val isAdbBased: Boolean
        get() = this == ANDROID_WIFI || this == ANDROID_USB || this == VR_HEADSET
}

enum class SessionState {
    STARTING,
    CONNECTED,
    STOPPING
}

enum class RecordingState {
    OFF,
    REQUESTED,
    ACTIVE
}

enum class ScaleMode(val code: Int) {
    FIT(0),
    FILL(1),
    STRETCH(2),
    ONE_TO_ONE(3);

    companion object {
        fun fromCode(code: Int): ScaleMode = entries.firstOrNull { it.code == code } ?: FIT
    }
}

enum class VrEyeMode {
    BOTH,
    LEFT,
    RIGHT
}

enum class QualityPreset {
    PERFORMANCE,
    BALANCED,
    QUALITY,
    ULTRA,
    CUSTOM
}

enum class AndroidAudioMode {
    DEVICE_OUTPUT,
    PHONE_AND_TV,
    MICROPHONE
}

data class SessionOptions(
    val control: Boolean = false,
    val muted: Boolean = false,
    val volume: Float = 1.0f,
    val rotation: Int = 0,
    val scaleMode: ScaleMode = ScaleMode.FIT,
    val zoomPercent: Int = 100,
    val cleanFeed: Boolean = false,
    val quality: QualityPreset = QualityPreset.BALANCED,
    val audioMode: AndroidAudioMode = AndroidAudioMode.DEVICE_OUTPUT,
    val vrEyeMode: VrEyeMode = VrEyeMode.BOTH,
    val batteryPercent: Int? = null,
    val recordingPath: String? = null
)

data class ActiveSession(
    val runId: String,
    val deviceId: String,
    val kind: SessionKind,
    val name: String,
    val state: SessionState,
    val options: SessionOptions,
    val recording: RecordingState = RecordingState.OFF
)

data class SessionSnapshot(
    val sessions: List<ActiveSession> = emptyList()
) {
    val count: Int get() = sessions.size
    val current: ActiveSession? get() = sessions.lastOrNull()
    fun findByRunId(runId: String): ActiveSession? = sessions.firstOrNull { it.runId == runId }
    fun findByDevice(deviceId: String): ActiveSession? =
        sessions.firstOrNull { it.deviceId.equals(deviceId, ignoreCase = true) }
}

class SessionManager {
    private val gate = Any()
    private val active = mutableListOf<ActiveSession>()
    private val _snapshot = MutableStateFlow(SessionSnapshot())
    val snapshot: StateFlow<SessionSnapshot> = _snapshot.asStateFlow()

    val count: Int
        get() = synchronized(gate) { active.size }

    val activeSessions: List<ActiveSession>
        get() = synchronized(gate) { active.toList() }

    fun get(runId: String): ActiveSession? =
        synchronized(gate) { active.firstOrNull { it.runId == runId } }

    fun findByDevice(deviceId: String): ActiveSession? =
        synchronized(gate) { active.firstOrNull { it.deviceId.equals(deviceId, ignoreCase = true) } }

    fun tryStart(
        deviceId: String,
        kind: SessionKind,
        name: String,
        options: SessionOptions = SessionOptions(),
        recordRequested: Boolean = false
    ): ManagedSession? {
        if (deviceId.isBlank()) return null
        val created: ActiveSession
        synchronized(gate) {
            if (kind.isAirPlay && active.any { it.kind.isAirPlay }) {
                return null
            }
            if (active.any {
                    it.deviceId.equals(deviceId, ignoreCase = true) &&
                        (it.kind == kind || (it.kind.isAdbBased && kind.isAdbBased))
                }
            ) {
                return null
            }
            created = ActiveSession(
                runId = UUID.randomUUID().toString(),
                deviceId = deviceId,
                kind = kind,
                name = name.ifBlank { "Device" },
                state = SessionState.STARTING,
                options = options,
                recording = if (recordRequested) RecordingState.REQUESTED else RecordingState.OFF
            )
            active.add(created)
            publishLocked()
        }
        return ManagedSession(this, created.runId)
    }

    fun markActive(runId: String): Boolean = update(runId) { current ->
        if (current.state == SessionState.STARTING) current.copy(state = SessionState.CONNECTED) else current
    }

    fun isCurrentRun(deviceId: String, runId: String): Boolean = synchronized(gate) {
        active.any {
            it.runId == runId &&
                it.deviceId.equals(deviceId, ignoreCase = true) &&
                it.state != SessionState.STOPPING
        }
    }

    fun updateOptions(runId: String, transform: (SessionOptions) -> SessionOptions): Boolean =
        update(runId) { it.copy(options = transform(it.options)) }

    fun setRecording(runId: String, activeRecording: Boolean): Boolean =
        update(runId) {
            it.copy(recording = if (activeRecording) RecordingState.ACTIVE else RecordingState.OFF)
        }

    fun end(runId: String): Boolean {
        synchronized(gate) {
            val idx = active.indexOfFirst { it.runId == runId }
            if (idx < 0) return false
            active.removeAt(idx)
            publishLocked()
            return true
        }
    }

    fun endAll(): List<String> {
        synchronized(gate) {
            if (active.isEmpty()) return emptyList()
            val removedIds = active.map { it.runId }
            active.clear()
            publishLocked()
            return removedIds
        }
    }

    internal fun update(runId: String, change: (ActiveSession) -> ActiveSession?): Boolean {
        synchronized(gate) {
            val idx = active.indexOfFirst { it.runId == runId }
            if (idx < 0) return false
            val current = active[idx]
            val next = change(current)
            if (next == null) {
                active.removeAt(idx)
            } else if (next != current) {
                active[idx] = next
            } else {
                return false
            }
            publishLocked()
            return true
        }
    }

    private fun publishLocked() {
        _snapshot.value = SessionSnapshot(active.toList())
    }
}

class ManagedSession internal constructor(
    private val owner: SessionManager,
    val runId: String
) {
    val info: ActiveSession? get() = owner.get(runId)
    val isCurrent: Boolean
        get() = info?.let { it.state == SessionState.STARTING || it.state == SessionState.CONNECTED } == true

    fun markConnected(): Boolean = owner.markActive(runId)
    fun recordingChanged(active: Boolean): Boolean = owner.setRecording(runId, active)
    fun updateOptions(transform: (SessionOptions) -> SessionOptions): Boolean = owner.updateOptions(runId, transform)
    fun rotated(degrees: Int): Boolean {
        val norm = ((degrees % 360) + 360) % 360
        val clean = if (norm in setOf(0, 90, 180, 270)) norm else 0
        return updateOptions { it.copy(rotation = clean) }
    }

    fun stop(): Boolean = owner.update(runId) {
        if (it.state == SessionState.STOPPING) it else it.copy(state = SessionState.STOPPING)
    }

    fun end(): Boolean = owner.end(runId)
}
