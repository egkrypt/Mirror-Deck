package com.krypttechnologies.mirrordeck.tv

import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeCallbacks
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeConfig
import com.krypttechnologies.mirrordeck.tv.airplay.AirPlayStartResult
import com.krypttechnologies.mirrordeck.tv.airplay.KeyStorageBridge

object NativeBridge {
    private val loaded: Boolean = try {
        System.loadLibrary("plist-2.0")
        System.loadLibrary("mirrordeck_airplay")
        true
    } catch (_: UnsatisfiedLinkError) {
        false
    }

    fun isLoaded(): Boolean = loaded

    fun version(): String = if (loaded) nativeGetVersion() else BuildConfig.VERSION_NAME

    fun abi(): String = if (loaded) nativeGetAbi() else "unloaded"

    fun setKeyStorageBridge(bridge: KeyStorageBridge?) {
        if (loaded) nativeSetKeyStorageBridge(bridge)
    }

    fun startAirPlay(config: AirPlayNativeConfig, callbacks: AirPlayNativeCallbacks): AirPlayStartResult {
        if (!loaded) {
            return AirPlayStartResult(
                ok = false,
                raopPort = 0,
                hwAddrHex = "",
                airplayTxtBytes = ByteArray(0),
                raopTxtBytes = ByteArray(0),
                errorMessage = "Native AirPlay library not loaded."
            )
        }
        return nativeStartAirPlay(config, callbacks)
    }

    fun stopAirPlay() {
        if (loaded) nativeStopAirPlay()
    }

    fun disconnectAirPlayClient(): Boolean = loaded && nativeDisconnectAirPlayClient()

    fun setTrustedKeys(keys: List<String>) {
        if (loaded) nativeSetTrustedKeys(keys.toTypedArray())
    }

    fun respondConnection(deviceId: String, allow: Boolean, remember: Boolean): Boolean =
        loaded && nativeRespondConnection(deviceId, allow, remember)

    fun isAirPlayRunning(): Boolean = loaded && nativeIsAirPlayRunning()

    fun alacCreate(magicCookie: ByteArray): Long = if (loaded) nativeAlacCreate(magicCookie) else 0L

    fun alacDecode(handle: Long, packet: ByteArray): ByteArray? =
        if (loaded && handle != 0L) nativeAlacDecode(handle, packet) else null

    fun alacDestroy(handle: Long) {
        if (loaded && handle != 0L) nativeAlacDestroy(handle)
    }

    fun generateSelfSignedCert(commonName: String, validDays: Int = 825): Array<String>? =
        if (loaded) nativeGenerateSelfSignedCert(commonName, validDays) else null

    fun tlsClientConnect(
        host: String,
        port: Int,
        certPem: String,
        keyPem: String,
        timeoutMs: Int = 10_000
    ): Long = if (loaded) nativeTlsClientConnect(host, port, certPem, keyPem, timeoutMs) else 0L

    fun tlsExportKeyingMaterial(handle: Long, label: String, outLen: Int): ByteArray? =
        if (loaded && handle != 0L) nativeTlsExportKeyingMaterial(handle, label, outLen) else null

    fun tlsWrite(handle: Long, data: ByteArray, offset: Int = 0, length: Int = data.size): Int =
        if (loaded && handle != 0L) nativeTlsWrite(handle, data, offset, length) else -1

    fun tlsReadExact(handle: Long, length: Int): ByteArray? =
        if (loaded && handle != 0L) nativeTlsReadExact(handle, length) else null

    fun tlsClose(handle: Long) {
        if (loaded && handle != 0L) nativeTlsClose(handle)
    }

    private external fun nativeGetVersion(): String
    private external fun nativeGetAbi(): String
    private external fun nativeSetKeyStorageBridge(bridge: KeyStorageBridge?)
    private external fun nativeStartAirPlay(config: AirPlayNativeConfig, callbacks: AirPlayNativeCallbacks): AirPlayStartResult
    private external fun nativeStopAirPlay()
    private external fun nativeDisconnectAirPlayClient(): Boolean
    private external fun nativeSetTrustedKeys(keys: Array<String>)
    private external fun nativeRespondConnection(deviceId: String, allow: Boolean, remember: Boolean): Boolean
    private external fun nativeIsAirPlayRunning(): Boolean
    private external fun nativeAlacCreate(cookie: ByteArray): Long
    private external fun nativeAlacDecode(handle: Long, packet: ByteArray): ByteArray?
    private external fun nativeAlacDestroy(handle: Long)
    private external fun nativeGenerateSelfSignedCert(commonName: String, validDays: Int): Array<String>?
    private external fun nativeTlsClientConnect(host: String, port: Int, certPem: String, keyPem: String, timeoutMs: Int): Long
    private external fun nativeTlsExportKeyingMaterial(handle: Long, label: String, outLen: Int): ByteArray?
    private external fun nativeTlsWrite(handle: Long, data: ByteArray, offset: Int, length: Int): Int
    private external fun nativeTlsReadExact(handle: Long, length: Int): ByteArray?
    private external fun nativeTlsClose(handle: Long)
}
