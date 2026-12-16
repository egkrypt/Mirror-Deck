package com.krypttechnologies.mirrordeck.tv

object NativeBridge {
    private val loaded: Boolean = try {
        System.loadLibrary("mirrordeck_airplay")
        true
    } catch (_: UnsatisfiedLinkError) {
        false
    }

    fun isLoaded(): Boolean = loaded

    fun version(): String = if (loaded) nativeGetVersion() else BuildConfig.VERSION_NAME

    fun abi(): String = if (loaded) nativeGetAbi() else "unloaded"

    private external fun nativeGetVersion(): String

    private external fun nativeGetAbi(): String
}
