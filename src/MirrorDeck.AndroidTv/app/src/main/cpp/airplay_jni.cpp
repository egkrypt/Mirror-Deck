#include <jni.h>
#include <pthread.h>

#include "airplay_bridge.h"
#include "android_key_bridge.h"

#include <mutex>
#include <set>
#include <string>
#include <vector>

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

namespace {

JavaVM* g_vm = nullptr;
pthread_key_t g_detach_key;
pthread_once_t g_key_once = PTHREAD_ONCE_INIT;

void detach_current_thread(void*) {
    if (g_vm) {
        g_vm->DetachCurrentThread();
    }
}

void create_detach_key() {
    pthread_key_create(&g_detach_key, detach_current_thread);
}

JNIEnv* get_jni_env() {
    if (!g_vm) return nullptr;
    JNIEnv* env = nullptr;
    const jint res = g_vm->GetEnv(reinterpret_cast<void**>(&env), JNI_VERSION_1_6);
    if (res == JNI_OK) return env;
    if (res == JNI_EDETACHED) {
        if (g_vm->AttachCurrentThread(&env, nullptr) == JNI_OK) {
            pthread_once(&g_key_once, create_detach_key);
            pthread_setspecific(g_detach_key, env);
            return env;
        }
    }
    return nullptr;
}

std::mutex g_bridge_mutex;
mirrordeck::android::AirPlayAndroidBridge g_airplay;
jobject g_callbacks_obj = nullptr;
jmethodID g_mid_video_pkt = nullptr;
jmethodID g_mid_video_fmt = nullptr;
jmethodID g_mid_video_pause = nullptr;
jmethodID g_mid_video_resume = nullptr;
jmethodID g_mid_video_flush = nullptr;
jmethodID g_mid_audio_pkt = nullptr;
jmethodID g_mid_audio_flush = nullptr;
jmethodID g_mid_audio_vol = nullptr;
jmethodID g_mid_audio_meta = nullptr;
jmethodID g_mid_audio_art = nullptr;
jmethodID g_mid_client_req = nullptr;
jmethodID g_mid_display_pin = nullptr;
jmethodID g_mid_reg_client = nullptr;
jmethodID g_mid_sess_started = nullptr;
jmethodID g_mid_sess_ended = nullptr;
jmethodID g_mid_log = nullptr;

std::string jstring_to_std(JNIEnv* env, jstring s) {
    if (!s) return {};
    const char* chars = env->GetStringUTFChars(s, nullptr);
    if (!chars) return {};
    std::string out(chars);
    env->ReleaseStringUTFChars(s, chars);
    return out;
}

void release_callbacks_ref(JNIEnv* env) {
    if (g_callbacks_obj && env) {
        env->DeleteGlobalRef(g_callbacks_obj);
    }
    g_callbacks_obj = nullptr;
    g_mid_video_pkt = nullptr;
    g_mid_video_fmt = nullptr;
    g_mid_video_pause = nullptr;
    g_mid_video_resume = nullptr;
    g_mid_video_flush = nullptr;
    g_mid_audio_pkt = nullptr;
    g_mid_audio_flush = nullptr;
    g_mid_audio_vol = nullptr;
    g_mid_audio_meta = nullptr;
    g_mid_audio_art = nullptr;
    g_mid_client_req = nullptr;
    g_mid_display_pin = nullptr;
    g_mid_reg_client = nullptr;
    g_mid_sess_started = nullptr;
    g_mid_sess_ended = nullptr;
    g_mid_log = nullptr;
}

jobject get_cb_ref_and_clear_exc(JNIEnv* env) {
    std::lock_guard<std::mutex> lock(g_bridge_mutex);
    if (!g_callbacks_obj || !env) return nullptr;
    return env->NewLocalRef(g_callbacks_obj);
}

void check_and_clear_exc(JNIEnv* env) {
    if (env && env->ExceptionCheck()) {
        env->ExceptionClear();
    }
}

jbyteArray make_jbytes(JNIEnv* env, const uint8_t* data, int len) {
    jbyteArray arr = env->NewByteArray(len > 0 ? len : 0);
    if (arr && data && len > 0) {
        env->SetByteArrayRegion(arr, 0, len, reinterpret_cast<const jbyte*>(data));
    }
    return arr;
}

} // namespace

extern "C" JNIEXPORT jint JNICALL JNI_OnLoad(JavaVM* vm, void*) {
    g_vm = vm;
    return JNI_VERSION_1_6;
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeGetVersion(JNIEnv* env, jobject) {
    return env->NewStringUTF(MIRRORDECK_TV_VERSION);
}

extern "C" JNIEXPORT jstring JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeGetAbi(JNIEnv* env, jobject) {
    return env->NewStringUTF(MIRRORDECK_ABI);
}

extern "C" JNIEXPORT void JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeSetKeyStorageBridge(
    JNIEnv* /* env */,
    jobject,
    jobject bridge_obj) {
    mirrordeck::android::set_key_storage_bridge(g_vm, bridge_obj);
}

extern "C" JNIEXPORT jobject JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeStartAirPlay(
    JNIEnv* env,
    jobject,
    jobject config_obj,
    jobject callbacks_obj) {
    if (!config_obj || !callbacks_obj) return nullptr;

    jclass cfg_cls = env->GetObjectClass(config_obj);
    auto get_str = [&](const char* name) {
        jfieldID fid = env->GetFieldID(cfg_cls, name, "Ljava/lang/String;");
        auto s = static_cast<jstring>(env->GetObjectField(config_obj, fid));
        std::string res = jstring_to_std(env, s);
        if (s) env->DeleteLocalRef(s);
        return res;
    };
    auto get_int = [&](const char* name) {
        jfieldID fid = env->GetFieldID(cfg_cls, name, "I");
        return static_cast<int>(env->GetIntField(config_obj, fid));
    };
    auto get_bool = [&](const char* name) {
        jfieldID fid = env->GetFieldID(cfg_cls, name, "Z");
        return env->GetBooleanField(config_obj, fid) == JNI_TRUE;
    };

    mirrordeck::android::AirPlayConfig cfg{};
    cfg.device_name = get_str("deviceName");
    cfg.key_id = get_str("keyId");
    cfg.explicit_ipv4 = get_str("explicitIpv4");
    cfg.fixed_password = get_str("fixedPassword");
    cfg.max_width = get_int("maxWidth");
    cfg.max_height = get_int("maxHeight");
    cfg.max_fps = get_int("maxFps");
    cfg.allow_h265 = get_bool("allowH265");
    cfg.allow_mirroring = get_bool("allowMirroring");
    cfg.allow_audio_only = get_bool("allowAudioOnly");
    cfg.pin_mode = get_int("pinMode");
    cfg.ask_every_time = get_bool("askEveryTime");
    cfg.enable_internal_mdnsd = get_bool("enableInternalMdnsd");
    cfg.loopback_only = get_bool("loopbackOnly");
    cfg.raop_port = static_cast<uint16_t>(get_int("raopPort"));
    cfg.mirror_port = static_cast<uint16_t>(get_int("mirrorPort"));

    jfieldID mac_fid = env->GetFieldID(cfg_cls, "macAddress", "[B");
    auto mac_arr = static_cast<jbyteArray>(env->GetObjectField(config_obj, mac_fid));
    if (mac_arr) {
        if (env->GetArrayLength(mac_arr) == 6) {
            env->GetByteArrayRegion(mac_arr, 0, 6, reinterpret_cast<jbyte*>(cfg.mac_addr));
            cfg.has_mac_addr = true;
        }
        env->DeleteLocalRef(mac_arr);
    }
    env->DeleteLocalRef(cfg_cls);

    {
        std::lock_guard<std::mutex> lock(g_bridge_mutex);
        release_callbacks_ref(env);
        g_callbacks_obj = env->NewGlobalRef(callbacks_obj);
        jclass cb_cls = env->GetObjectClass(callbacks_obj);
        g_mid_video_pkt = env->GetMethodID(cb_cls, "onVideoPacket", "(ZI[BJJ)V");
        g_mid_video_fmt = env->GetMethodID(cb_cls, "onVideoCodecAndSize", "(IIIII)I");
        g_mid_video_pause = env->GetMethodID(cb_cls, "onVideoPause", "()V");
        g_mid_video_resume = env->GetMethodID(cb_cls, "onVideoResume", "()V");
        g_mid_video_flush = env->GetMethodID(cb_cls, "onVideoFlush", "()V");
        g_mid_audio_pkt = env->GetMethodID(cb_cls, "onAudioPacket", "(I[BJJJI)V");
        g_mid_audio_flush = env->GetMethodID(cb_cls, "onAudioFlush", "()V");
        g_mid_audio_vol = env->GetMethodID(cb_cls, "onAudioVolumeDb", "(F)V");
        g_mid_audio_meta = env->GetMethodID(cb_cls, "onAudioMetadata", "([B)V");
        g_mid_audio_art = env->GetMethodID(cb_cls, "onAudioCoverArt", "([B)V");
        g_mid_client_req = env->GetMethodID(cb_cls, "onClientRequest", "(Ljava/lang/String;Ljava/lang/String;Ljava/lang/String;)V");
        g_mid_display_pin = env->GetMethodID(cb_cls, "onDisplayPin", "(Ljava/lang/String;)V");
        g_mid_reg_client = env->GetMethodID(cb_cls, "onRegisterClient", "(Ljava/lang/String;Ljava/lang/String;Ljava/lang/String;)V");
        g_mid_sess_started = env->GetMethodID(cb_cls, "onSessionStarted", "(Ljava/lang/String;Ljava/lang/String;)V");
        g_mid_sess_ended = env->GetMethodID(cb_cls, "onSessionEnded", "(Ljava/lang/String;I)V");
        g_mid_log = env->GetMethodID(cb_cls, "onNativeLog", "(ILjava/lang/String;)V");
        env->DeleteLocalRef(cb_cls);
    }

    mirrordeck::android::AirPlayHostCallbacks host_cbs{};
    host_cbs.on_video_packet = [](bool is_h265, int nals, const uint8_t* data, int len, uint64_t l, uint64_t r) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_video_pkt) { if (obj) e->DeleteLocalRef(obj); return; }
        jbyteArray arr = make_jbytes(e, data, len);
        e->CallVoidMethod(obj, g_mid_video_pkt, is_h265 ? JNI_TRUE : JNI_FALSE, nals, arr,
                          static_cast<jlong>(l), static_cast<jlong>(r));
        check_and_clear_exc(e);
        if (arr) e->DeleteLocalRef(arr);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_video_codec_and_size = [](int codec, uint16_t sw, uint16_t sh, uint16_t dw, uint16_t dh) -> int {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_video_fmt) { if (obj) e->DeleteLocalRef(obj); return 0; }
        jint rc = e->CallIntMethod(obj, g_mid_video_fmt, codec, sw, sh, dw, dh);
        check_and_clear_exc(e);
        e->DeleteLocalRef(obj);
        return static_cast<int>(rc);
    };
    host_cbs.on_video_pause = []() {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (obj && g_mid_video_pause) { e->CallVoidMethod(obj, g_mid_video_pause); check_and_clear_exc(e); }
        if (obj) e->DeleteLocalRef(obj);
    };
    host_cbs.on_video_resume = []() {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (obj && g_mid_video_resume) { e->CallVoidMethod(obj, g_mid_video_resume); check_and_clear_exc(e); }
        if (obj) e->DeleteLocalRef(obj);
    };
    host_cbs.on_video_flush = []() {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (obj && g_mid_video_flush) { e->CallVoidMethod(obj, g_mid_video_flush); check_and_clear_exc(e); }
        if (obj) e->DeleteLocalRef(obj);
    };
    host_cbs.on_audio_packet = [](uint8_t ct, const uint8_t* data, int len, uint64_t l, uint64_t r, uint32_t rtp, uint16_t seq) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_audio_pkt) { if (obj) e->DeleteLocalRef(obj); return; }
        jbyteArray arr = make_jbytes(e, data, len);
        e->CallVoidMethod(obj, g_mid_audio_pkt, static_cast<jint>(ct), arr,
                          static_cast<jlong>(l), static_cast<jlong>(r), static_cast<jlong>(rtp), static_cast<jint>(seq));
        check_and_clear_exc(e);
        if (arr) e->DeleteLocalRef(arr);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_audio_flush = []() {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (obj && g_mid_audio_flush) { e->CallVoidMethod(obj, g_mid_audio_flush); check_and_clear_exc(e); }
        if (obj) e->DeleteLocalRef(obj);
    };
    host_cbs.on_audio_volume_db = [](float db) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (obj && g_mid_audio_vol) { e->CallVoidMethod(obj, g_mid_audio_vol, static_cast<jfloat>(db)); check_and_clear_exc(e); }
        if (obj) e->DeleteLocalRef(obj);
    };
    host_cbs.on_audio_metadata = [](const uint8_t* data, int len) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_audio_meta) { if (obj) e->DeleteLocalRef(obj); return; }
        jbyteArray arr = make_jbytes(e, data, len);
        e->CallVoidMethod(obj, g_mid_audio_meta, arr);
        check_and_clear_exc(e);
        if (arr) e->DeleteLocalRef(arr);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_audio_coverart = [](const uint8_t* data, int len) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_audio_art) { if (obj) e->DeleteLocalRef(obj); return; }
        jbyteArray arr = make_jbytes(e, data, len);
        e->CallVoidMethod(obj, g_mid_audio_art, arr);
        check_and_clear_exc(e);
        if (arr) e->DeleteLocalRef(arr);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_client_request = [](const std::string& id, const std::string& model, const std::string& name) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_client_req) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jid = e->NewStringUTF(id.c_str());
        jstring jmdl = e->NewStringUTF(model.c_str());
        jstring jnm = e->NewStringUTF(name.c_str());
        e->CallVoidMethod(obj, g_mid_client_req, jid, jmdl, jnm);
        check_and_clear_exc(e);
        if (jid) e->DeleteLocalRef(jid);
        if (jmdl) e->DeleteLocalRef(jmdl);
        if (jnm) e->DeleteLocalRef(jnm);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_display_pin = [](const std::string& pin) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_display_pin) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jpin = e->NewStringUTF(pin.c_str());
        e->CallVoidMethod(obj, g_mid_display_pin, jpin);
        check_and_clear_exc(e);
        if (jpin) e->DeleteLocalRef(jpin);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_register_client = [](const std::string& id, const std::string& pk, const std::string& name) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_reg_client) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jid = e->NewStringUTF(id.c_str());
        jstring jpk = e->NewStringUTF(pk.c_str());
        jstring jnm = e->NewStringUTF(name.c_str());
        e->CallVoidMethod(obj, g_mid_reg_client, jid, jpk, jnm);
        check_and_clear_exc(e);
        if (jid) e->DeleteLocalRef(jid);
        if (jpk) e->DeleteLocalRef(jpk);
        if (jnm) e->DeleteLocalRef(jnm);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_session_started = [](const std::string& id, const std::string& name) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_sess_started) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jid = e->NewStringUTF(id.c_str());
        jstring jnm = e->NewStringUTF(name.c_str());
        e->CallVoidMethod(obj, g_mid_sess_started, jid, jnm);
        check_and_clear_exc(e);
        if (jid) e->DeleteLocalRef(jid);
        if (jnm) e->DeleteLocalRef(jnm);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_session_ended = [](const std::string& id, int reason) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_sess_ended) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jid = e->NewStringUTF(id.c_str());
        e->CallVoidMethod(obj, g_mid_sess_ended, jid, reason);
        check_and_clear_exc(e);
        if (jid) e->DeleteLocalRef(jid);
        e->DeleteLocalRef(obj);
    };
    host_cbs.on_log = [](int level, const std::string& msg) {
        JNIEnv* e = get_jni_env();
        jobject obj = get_cb_ref_and_clear_exc(e);
        if (!obj || !g_mid_log) { if (obj) e->DeleteLocalRef(obj); return; }
        jstring jmsg = e->NewStringUTF(msg.c_str());
        e->CallVoidMethod(obj, g_mid_log, level, jmsg);
        check_and_clear_exc(e);
        if (jmsg) e->DeleteLocalRef(jmsg);
        e->DeleteLocalRef(obj);
    };

    const auto info = g_airplay.start(cfg, std::move(host_cbs));

    jclass res_cls = env->FindClass("com/krypttechnologies/mirrordeck/tv/airplay/AirPlayStartResult");
    jmethodID ctor = env->GetMethodID(
        res_cls,
        "<init>",
        "(ZILjava/lang/String;[B[BLjava/lang/String;)V");
    jstring jhw = env->NewStringUTF(info.hw_addr_hex.c_str());
    jbyteArray jap = make_jbytes(env, info.airplay_txt.data(), static_cast<int>(info.airplay_txt.size()));
    jbyteArray jraop = make_jbytes(env, info.raop_txt.data(), static_cast<int>(info.raop_txt.size()));
    jstring jerr = env->NewStringUTF(info.error_message.c_str());
    jobject result = env->NewObject(
        res_cls, ctor,
        info.ok ? JNI_TRUE : JNI_FALSE,
        static_cast<jint>(info.raop_port),
        jhw, jap, jraop, jerr);
    env->DeleteLocalRef(jhw);
    if (jap) env->DeleteLocalRef(jap);
    if (jraop) env->DeleteLocalRef(jraop);
    env->DeleteLocalRef(jerr);
    env->DeleteLocalRef(res_cls);
    return result;
}

extern "C" JNIEXPORT void JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeStopAirPlay(JNIEnv* env, jobject) {
    g_airplay.stop();
    std::lock_guard<std::mutex> lock(g_bridge_mutex);
    release_callbacks_ref(env);
}

extern "C" JNIEXPORT jboolean JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeDisconnectAirPlayClient(JNIEnv*, jobject) {
    return g_airplay.disconnect_client() ? JNI_TRUE : JNI_FALSE;
}

extern "C" JNIEXPORT void JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeSetTrustedKeys(
    JNIEnv* env, jobject, jobjectArray keys_arr) {
    std::set<std::string> keys;
    if (keys_arr) {
        const jsize count = env->GetArrayLength(keys_arr);
        for (jsize i = 0; i < count; ++i) {
            auto s = static_cast<jstring>(env->GetObjectArrayElement(keys_arr, i));
            std::string val = jstring_to_std(env, s);
            if (!val.empty()) keys.insert(std::move(val));
            if (s) env->DeleteLocalRef(s);
        }
    }
    g_airplay.set_trusted_keys(keys);
}

extern "C" JNIEXPORT jboolean JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeRespondConnection(
    JNIEnv* env, jobject, jstring device_id, jboolean allow, jboolean remember) {
    const std::string id = jstring_to_std(env, device_id);
    return g_airplay.respond_connection(id, allow == JNI_TRUE, remember == JNI_TRUE) ? JNI_TRUE : JNI_FALSE;
}

extern "C" JNIEXPORT jboolean JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeIsAirPlayRunning(JNIEnv*, jobject) {
    return g_airplay.is_running() ? JNI_TRUE : JNI_FALSE;
}
