#include <jni.h>

#if defined(__arm__)
#define MIRRORDECK_ABI "armeabi-v7a"
#elif defined(__aarch64__)
#define MIRRORDECK_ABI "arm64-v8a"
#elif defined(__x86_64__)
#define MIRRORDECK_ABI "x86_64"
#elif defined(__i386__)
#define MIRRORDECK_ABI "x86"
#else
#define MIRRORDECK_ABI "unknown"
#endif

extern "C" JNIEXPORT jstring JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeGetVersion(
    JNIEnv* env,
    jobject /* thiz */) {
    return env->NewStringUTF(MIRRORDECK_TV_VERSION);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeGetAbi(
    JNIEnv* env,
    jobject /* thiz */) {
    return env->NewStringUTF(MIRRORDECK_ABI);
}
