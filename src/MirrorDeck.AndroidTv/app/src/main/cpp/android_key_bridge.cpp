#include "android_key_bridge.h"

#include <openssl/crypto.h>
#include <pthread.h>
#include <mutex>

namespace mirrordeck::android {
namespace {

std::mutex g_key_mutex;
JavaVM* g_jvm = nullptr;
jobject g_bridge = nullptr;
jmethodID g_load_method = nullptr;
jmethodID g_save_method = nullptr;

class ScopedJniEnv {
public:
    explicit ScopedJniEnv(JavaVM* jvm) : jvm_(jvm) {
        if (!jvm_) return;
        jint status = jvm_->GetEnv(reinterpret_cast<void**>(&env_), JNI_VERSION_1_6);
        if (status == JNI_EDETACHED) {
            if (jvm_->AttachCurrentThread(&env_, nullptr) == JNI_OK) {
                attached_ = true;
            } else {
                env_ = nullptr;
            }
        }
    }
    ~ScopedJniEnv() {
        if (attached_ && jvm_) {
            jvm_->DetachCurrentThread();
        }
    }
    JNIEnv* get() const { return env_; }
private:
    JavaVM* jvm_ = nullptr;
    JNIEnv* env_ = nullptr;
    bool attached_ = false;
};

} // namespace

void set_key_storage_bridge(JavaVM* jvm, jobject bridge_obj) {
    std::lock_guard<std::mutex> lock(g_key_mutex);
    g_jvm = jvm;
    if (g_bridge && jvm) {
        ScopedJniEnv env(jvm);
        if (env.get()) env.get()->DeleteGlobalRef(g_bridge);
        g_bridge = nullptr;
        g_load_method = nullptr;
        g_save_method = nullptr;
    }
    if (!jvm || !bridge_obj) return;
    ScopedJniEnv env(jvm);
    JNIEnv* e = env.get();
    if (!e) return;
    g_bridge = e->NewGlobalRef(bridge_obj);
    jclass cls = e->GetObjectClass(bridge_obj);
    g_load_method = e->GetMethodID(cls, "loadEd25519Key", "(Ljava/lang/String;)[B");
    g_save_method = e->GetMethodID(cls, "saveEd25519Key", "(Ljava/lang/String;[B)Z");
    e->DeleteLocalRef(cls);
}

void clear_key_storage_bridge() {
    set_key_storage_bridge(nullptr, nullptr);
}

} // namespace mirrordeck::android

extern "C" EVP_PKEY* md_android_load_key(const char* key_id) {
    if (!key_id || !*key_id) return nullptr;
    JavaVM* jvm = nullptr;
    jobject bridge = nullptr;
    jmethodID load_mid = nullptr;
    {
        std::lock_guard<std::mutex> lock(mirrordeck::android::g_key_mutex);
        jvm = mirrordeck::android::g_jvm;
        bridge = mirrordeck::android::g_bridge;
        load_mid = mirrordeck::android::g_load_method;
    }
    if (!jvm || !bridge || !load_mid) return nullptr;

    mirrordeck::android::ScopedJniEnv scoped(jvm);
    JNIEnv* env = scoped.get();
    if (!env) return nullptr;

    jstring jid = env->NewStringUTF(key_id);
    if (!jid) return nullptr;
    auto jraw = static_cast<jbyteArray>(env->CallObjectMethod(bridge, load_mid, jid));
    env->DeleteLocalRef(jid);
    if (env->ExceptionCheck()) {
        env->ExceptionClear();
        return nullptr;
    }
    if (!jraw) return nullptr;

    EVP_PKEY* pkey = nullptr;
    jsize len = env->GetArrayLength(jraw);
    if (len == 32) {
        unsigned char raw[32]{};
        env->GetByteArrayRegion(jraw, 0, 32, reinterpret_cast<jbyte*>(raw));
        pkey = EVP_PKEY_new_raw_private_key(EVP_PKEY_ED25519, nullptr, raw, sizeof(raw));
        OPENSSL_cleanse(raw, sizeof(raw));
    }
    env->DeleteLocalRef(jraw);
    return pkey;
}

extern "C" int md_android_save_key(const char* key_id, EVP_PKEY* key) {
    if (!key_id || !*key_id || !key) return 0;
    unsigned char raw[32]{};
    size_t len = sizeof(raw);
    if (EVP_PKEY_get_raw_private_key(key, raw, &len) != 1 || len != sizeof(raw)) {
        OPENSSL_cleanse(raw, sizeof(raw));
        return 0;
    }

    JavaVM* jvm = nullptr;
    jobject bridge = nullptr;
    jmethodID save_mid = nullptr;
    {
        std::lock_guard<std::mutex> lock(mirrordeck::android::g_key_mutex);
        jvm = mirrordeck::android::g_jvm;
        bridge = mirrordeck::android::g_bridge;
        save_mid = mirrordeck::android::g_save_method;
    }
    if (!jvm || !bridge || !save_mid) {
        OPENSSL_cleanse(raw, sizeof(raw));
        return 0;
    }

    mirrordeck::android::ScopedJniEnv scoped(jvm);
    JNIEnv* env = scoped.get();
    if (!env) {
        OPENSSL_cleanse(raw, sizeof(raw));
        return 0;
    }

    jstring jid = env->NewStringUTF(key_id);
    jbyteArray jraw = env->NewByteArray(32);
    if (!jid || !jraw) {
        if (jid) env->DeleteLocalRef(jid);
        if (jraw) env->DeleteLocalRef(jraw);
        OPENSSL_cleanse(raw, sizeof(raw));
        return 0;
    }
    env->SetByteArrayRegion(jraw, 0, 32, reinterpret_cast<const jbyte*>(raw));
    OPENSSL_cleanse(raw, sizeof(raw));

    jboolean saved = env->CallBooleanMethod(bridge, save_mid, jid, jraw);
    if (env->ExceptionCheck()) {
        env->ExceptionClear();
        saved = JNI_FALSE;
    }
    env->DeleteLocalRef(jid);
    env->DeleteLocalRef(jraw);
    return saved == JNI_TRUE ? 1 : 0;
}
