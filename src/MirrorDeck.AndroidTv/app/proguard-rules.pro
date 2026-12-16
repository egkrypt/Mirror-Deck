# Keep JNI callbacks invoked from native code
-keepclasseswithmembernames class * {
    native <methods>;
}
-keep class com.krypttechnologies.mirrordeck.tv.NativeBridge { *; }
