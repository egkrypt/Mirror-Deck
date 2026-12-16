#pragma once

#include <openssl/evp.h>

#ifdef __cplusplus
extern "C" {
#endif

EVP_PKEY* md_android_load_key(const char* key_id);
int md_android_save_key(const char* key_id, EVP_PKEY* key);

#ifdef __cplusplus
}

#include <jni.h>
namespace mirrordeck::android {
void set_key_storage_bridge(JavaVM* jvm, jobject bridge_obj);
void clear_key_storage_bridge();
}
#endif
