# Keep JNI classes, fields, and callbacks accessed from libmirrordeck_airplay.so
-keepclasseswithmembernames class * {
    native <methods>;
}
-keep class com.krypttechnologies.mirrordeck.tv.NativeBridge { *; }
-keep class com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeConfig { *; }
-keep class com.krypttechnologies.mirrordeck.tv.airplay.AirPlayStartResult { *; }
-keep interface com.krypttechnologies.mirrordeck.tv.airplay.AirPlayNativeCallbacks { *; }
-keep interface com.krypttechnologies.mirrordeck.tv.airplay.KeyStorageBridge { *; }
