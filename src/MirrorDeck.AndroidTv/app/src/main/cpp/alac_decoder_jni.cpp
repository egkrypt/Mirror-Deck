#include <jni.h>

#include "ALACAudioTypes.h"
#include "ALACBitUtilities.h"
#include "ALACDecoder.h"

#include <cstring>
#include <vector>

namespace {
struct AlacHandle {
    ALACDecoder decoder;
    uint32_t frame_length = 352;
    uint32_t num_channels = 2;
    uint32_t bit_depth = 16;
};
} // namespace

extern "C" JNIEXPORT jlong JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeAlacCreate(
    JNIEnv* env,
    jobject /* thiz */,
    jbyteArray cookie_arr) {
    if (!cookie_arr) return 0;
    const jsize len = env->GetArrayLength(cookie_arr);
    if (len < 24 || len > 128) return 0;

    std::vector<uint8_t> cookie(static_cast<size_t>(len));
    env->GetByteArrayRegion(cookie_arr, 0, len, reinterpret_cast<jbyte*>(cookie.data()));

    auto* ctx = new AlacHandle();
    const int32_t err = ctx->decoder.Init(cookie.data(), static_cast<uint32_t>(cookie.size()));
    if (err != ALAC_noErr) {
        delete ctx;
        return 0;
    }
    if (ctx->decoder.mConfig.frameLength > 0 && ctx->decoder.mConfig.frameLength <= 16384) {
        ctx->frame_length = ctx->decoder.mConfig.frameLength;
    }
    if (ctx->decoder.mConfig.numChannels >= 1 && ctx->decoder.mConfig.numChannels <= 2) {
        ctx->num_channels = ctx->decoder.mConfig.numChannels;
    }
    ctx->bit_depth = ctx->decoder.mConfig.bitDepth == 16 ? 16 : 16;
    return reinterpret_cast<jlong>(ctx);
}

extern "C" JNIEXPORT jbyteArray JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeAlacDecode(
    JNIEnv* env,
    jobject /* thiz */,
    jlong handle,
    jbyteArray packet_arr) {
    if (!handle || !packet_arr) return nullptr;
    auto* ctx = reinterpret_cast<AlacHandle*>(handle);
    const jsize len = env->GetArrayLength(packet_arr);
    if (len <= 0 || len > 65536) return nullptr;

    std::vector<uint8_t> input(static_cast<size_t>(len));
    env->GetByteArrayRegion(packet_arr, 0, len, reinterpret_cast<jbyte*>(input.data()));

    BitBuffer bits{};
    BitBufferInit(&bits, input.data(), static_cast<uint32_t>(input.size()));

    const size_t max_bytes = static_cast<size_t>(ctx->frame_length) * ctx->num_channels * (ctx->bit_depth / 8);
    std::vector<uint8_t> pcm_out(max_bytes);
    uint32_t out_samples = 0;

    const int32_t status = ctx->decoder.Decode(
        &bits, pcm_out.data(), ctx->frame_length, ctx->num_channels, &out_samples);
    if (status != ALAC_noErr || out_samples == 0 || out_samples > ctx->frame_length) {
        return nullptr;
    }

    const size_t valid_bytes = static_cast<size_t>(out_samples) * ctx->num_channels * (ctx->bit_depth / 8);
    jbyteArray out = env->NewByteArray(static_cast<jsize>(valid_bytes));
    if (out) {
        env->SetByteArrayRegion(out, 0, static_cast<jsize>(valid_bytes), reinterpret_cast<const jbyte*>(pcm_out.data()));
    }
    return out;
}

extern "C" JNIEXPORT void JNICALL
Java_com_krypttechnologies_mirrordeck_tv_NativeBridge_nativeAlacDestroy(
    JNIEnv* /* env */,
    jobject /* thiz */,
    jlong handle) {
    auto* ctx = reinterpret_cast<AlacHandle*>(handle);
    delete ctx;
}
