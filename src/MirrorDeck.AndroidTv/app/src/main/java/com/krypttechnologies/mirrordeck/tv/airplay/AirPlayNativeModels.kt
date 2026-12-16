package com.krypttechnologies.mirrordeck.tv.airplay

import java.nio.charset.StandardCharsets

interface KeyStorageBridge {
    fun loadEd25519Key(keyId: String): ByteArray?
    fun saveEd25519Key(keyId: String, rawPrivateKey32: ByteArray): Boolean
}

class AirPlayNativeConfig(
    @JvmField val deviceName: String = "Mirror Deck TV",
    @JvmField val keyId: String = "airplay_ed25519",
    @JvmField val explicitIpv4: String = "",
    @JvmField val fixedPassword: String = "",
    @JvmField val macAddress: ByteArray? = null,
    maxWidth: Int = 3840,
    maxHeight: Int = 2160,
    maxFps: Int = 60,
    @JvmField val allowH265: Boolean = true,
    @JvmField val allowMirroring: Boolean = true,
    @JvmField val allowAudioOnly: Boolean = true,
    @JvmField val pinMode: Int = 1,
    @JvmField val askEveryTime: Boolean = false,
    @JvmField val enableInternalMdnsd: Boolean = false,
    @JvmField val loopbackOnly: Boolean = false,
    @JvmField val raopPort: Int = 7000,
    @JvmField val mirrorPort: Int = 7100
) {
    @JvmField val maxWidth: Int = maxWidth.coerceIn(640, 3840)
    @JvmField val maxHeight: Int = maxHeight.coerceIn(480, 2160)
    @JvmField val maxFps: Int = maxFps.coerceIn(15, 60)
}

class AirPlayStartResult(
    val ok: Boolean,
    val raopPort: Int,
    val hwAddrHex: String,
    val airplayTxtBytes: ByteArray,
    val raopTxtBytes: ByteArray,
    val errorMessage: String
)

interface AirPlayNativeCallbacks {
    fun onVideoPacket(isH265: Boolean, nalCount: Int, data: ByteArray, ntpLocal: Long, ntpRemote: Long)
    fun onVideoCodecAndSize(codec: Int, srcWidth: Int, srcHeight: Int, displayWidth: Int, displayHeight: Int): Int
    fun onVideoPause()
    fun onVideoResume()
    fun onVideoFlush()
    fun onAudioPacket(ct: Int, data: ByteArray, ntpLocal: Long, ntpRemote: Long, rtpTime: Long, seqNum: Int)
    fun onAudioFlush()
    fun onAudioVolumeDb(volumeDb: Float)
    fun onAudioMetadata(data: ByteArray)
    fun onAudioCoverArt(data: ByteArray)
    fun onClientRequest(deviceId: String, model: String, name: String)
    fun onDisplayPin(pin: String)
    fun onRegisterClient(deviceId: String, publicKey: String, name: String)
    fun onSessionStarted(deviceId: String, name: String)
    fun onSessionEnded(deviceId: String, reason: Int)
    fun onNativeLog(level: Int, message: String)
}

object DnsSdTxtParser {
    fun parse(raw: ByteArray?): Map<String, String> {
        if (raw == null || raw.isEmpty()) return emptyMap()
        val entries = LinkedHashMap<String, String>()
        var pos = 0
        while (pos < raw.size) {
            val len = raw[pos++].toInt() and 0xFF
            if (len > raw.size - pos) {
                return emptyMap()
            }
            if (len > 0) {
                val item = String(raw, pos, len, StandardCharsets.UTF_8)
                val eq = item.indexOf('=')
                if (eq > 0) {
                    val key = item.substring(0, eq)
                    val value = item.substring(eq + 1)
                    entries[key] = value
                } else if (eq < 0 && item.isNotEmpty()) {
                    entries[item] = ""
                } else {
                    return emptyMap()
                }
                pos += len
            }
        }
        return entries
    }
}
