#include "recorder.h"
#include "../common/log.h"
#include <mfapi.h>
#include <mfidl.h>
#include <algorithm>
#include <cstdint>
#include <cstring>

using Microsoft::WRL::ComPtr;
namespace mirrordeck {
namespace {
constexpr UINT fps = 30;
constexpr LONGLONG interval = 10000000 / fps;
constexpr UINT32 audio_rate = 48000;
constexpr UINT32 audio_channels = 2;

struct Apartment {
    HRESULT status = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    ~Apartment() { if (SUCCEEDED(status)) CoUninitialize(); }
};
}

bool Recorder::start(const wchar_t* path, ID3D11Texture2D* texture, ID3D11DeviceContext* context) {
    std::lock_guard lock(write_mutex_);
    if (writer_ || !texture || !context || !path || !*path) return false;

    Apartment com;
    if (FAILED(MFStartup(MF_VERSION))) return false;
    mf_started_ = true;

    D3D11_TEXTURE2D_DESC d{};
    texture->GetDesc(&d);
    // Keep a fixed canvas across device rotation. Bound CPU readback and encoder size.
    const double scale = std::min(1.0, 1920.0 / std::max(d.Width, d.Height));
    width_ = static_cast<UINT>(d.Width * scale) & ~1u;
    height_ = static_cast<UINT>(d.Height * scale) & ~1u;

    auto init = [&](bool with_audio) {
        writer_.Reset();
        has_audio_ = false;
        ComPtr<IMFMediaType> output, input;
        auto video_type = [&](IMFMediaType* t, GUID format) {
            return SUCCEEDED(t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video)) &&
                SUCCEEDED(t->SetGUID(MF_MT_SUBTYPE, format)) &&
                SUCCEEDED(t->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive)) &&
                SUCCEEDED(MFSetAttributeSize(t, MF_MT_FRAME_SIZE, width_, height_)) &&
                SUCCEEDED(MFSetAttributeRatio(t, MF_MT_FRAME_RATE, fps, 1)) &&
                SUCCEEDED(MFSetAttributeRatio(t, MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
        };
        if (FAILED(MFCreateSinkWriterFromURL(path, nullptr, nullptr, &writer_)) ||
            FAILED(MFCreateMediaType(&output)) || !video_type(output.Get(), MFVideoFormat_H264) ||
            FAILED(output->SetUINT32(MF_MT_AVG_BITRATE, 8000000)) ||
            FAILED(writer_->AddStream(output.Get(), &stream_)) ||
            FAILED(MFCreateMediaType(&input)) || !video_type(input.Get(), MFVideoFormat_RGB32) ||
            FAILED(input->SetUINT32(MF_MT_DEFAULT_STRIDE, width_ * 4)) ||
            FAILED(writer_->SetInputMediaType(stream_, input.Get(), nullptr))) {
            return false;
        }

        if (with_audio) {
            ComPtr<IMFMediaType> a_out, a_in;
            const bool aac_ok = SUCCEEDED(MFCreateMediaType(&a_out)) &&
                SUCCEEDED(a_out->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio)) &&
                SUCCEEDED(a_out->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC)) &&
                SUCCEEDED(a_out->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16)) &&
                SUCCEEDED(a_out->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, audio_rate)) &&
                SUCCEEDED(a_out->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, audio_channels)) &&
                SUCCEEDED(a_out->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 20000)) &&
                SUCCEEDED(writer_->AddStream(a_out.Get(), &audio_stream_)) &&
                SUCCEEDED(MFCreateMediaType(&a_in)) &&
                SUCCEEDED(a_in->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio)) &&
                SUCCEEDED(a_in->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM)) &&
                SUCCEEDED(a_in->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16)) &&
                SUCCEEDED(a_in->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, audio_rate)) &&
                SUCCEEDED(a_in->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, audio_channels)) &&
                SUCCEEDED(a_in->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, audio_channels * 2)) &&
                SUCCEEDED(a_in->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, audio_rate * audio_channels * 2)) &&
                SUCCEEDED(writer_->SetInputMediaType(audio_stream_, a_in.Get(), nullptr));
            if (!aac_ok) return false;
            has_audio_ = true;
        }

        return SUCCEEDED(writer_->BeginWriting());
    };

    if (!init(true) && !init(false)) {
        writer_.Reset();
        if (mf_started_) { MFShutdown(); mf_started_ = false; }
        return false;
    }

    failed_ = false;
    started_ = Clock::now();
    last_ = 0;
    audio_next_pts_ = 0;
    has_audio_samples_ = false;
    if (encode_video_locked(texture, context, 0)) {
        active_.store(true, std::memory_order_release);
        return true;
    }

    finalize_locked();
    return false;
}

void Recorder::submit(ID3D11Texture2D* texture, ID3D11DeviceContext* context) {
    if (!active_.load(std::memory_order_relaxed)) return;
    std::lock_guard lock(write_mutex_);
    if (!writer_ || failed_) return;
    auto now = std::chrono::duration_cast<std::chrono::nanoseconds>(Clock::now() - started_).count() / 100;
    if (now - last_ < interval - 10000) return;
    Apartment com;
    last_ = now;
    if (!encode_video_locked(texture, context, now)) {
        failed_ = true;
        MD_LOGW("Recording stopped. Finalizing MP4 after write error (check disk space).");
        finalize_locked();
    }
}

void Recorder::submit_audio(const float* stereo_float, int frames) {
    if (!active_.load(std::memory_order_relaxed)) return;
    if (!stereo_float || frames <= 0) return;
    std::lock_guard lock(write_mutex_);
    if (!writer_ || failed_ || !has_audio_) return;

    Apartment com;
    const DWORD byte_len = static_cast<DWORD>(frames) * audio_channels * sizeof(int16_t);
    ComPtr<IMFMediaBuffer> buffer;
    ComPtr<IMFSample> sample;
    BYTE* dest = nullptr;
    if (FAILED(MFCreateMemoryBuffer(byte_len, &buffer)) || FAILED(buffer->Lock(&dest, nullptr, nullptr)))
        return;

    auto* out = reinterpret_cast<int16_t*>(dest);
    const int total = frames * static_cast<int>(audio_channels);
    for (int i = 0; i < total; ++i) {
        const float clamped = std::clamp(stereo_float[i], -1.0f, 1.0f);
        out[i] = static_cast<int16_t>(clamped * 32767.0f);
    }
    buffer->Unlock();

    const LONGLONG wall = std::chrono::duration_cast<std::chrono::nanoseconds>(Clock::now() - started_).count() / 100;
    const LONGLONG dur = (static_cast<LONGLONG>(frames) * 10000000LL) / audio_rate;
    if (!has_audio_samples_) {
        audio_next_pts_ = std::max<LONGLONG>(0, wall);
        has_audio_samples_ = true;
    } else if (wall > audio_next_pts_ + 2000000LL) {
        audio_next_pts_ = wall;
    }
    const LONGLONG pts = audio_next_pts_;
    audio_next_pts_ += dur;

    if (FAILED(buffer->SetCurrentLength(byte_len)) ||
        FAILED(MFCreateSample(&sample)) ||
        FAILED(sample->AddBuffer(buffer.Get())) ||
        FAILED(sample->SetSampleTime(pts)) ||
        FAILED(sample->SetSampleDuration(dur)) ||
        FAILED(writer_->WriteSample(audio_stream_, sample.Get()))) {
        failed_ = true;
        MD_LOGW("Audio recording stopped. Finalizing MP4 after write error.");
        finalize_locked();
    }
}

bool Recorder::encode_video_locked(ID3D11Texture2D* texture, ID3D11DeviceContext* context, LONGLONG time) {
    D3D11_TEXTURE2D_DESC src{}, previous{};
    texture->GetDesc(&src);
    if (staging_) staging_->GetDesc(&previous);
    if (src.Width != previous.Width || src.Height != previous.Height) {
        ComPtr<ID3D11Device> device;
        texture->GetDevice(&device);
        src.Usage = D3D11_USAGE_STAGING;
        src.BindFlags = src.MiscFlags = 0;
        src.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        if (FAILED(device->CreateTexture2D(&src, nullptr, staging_.ReleaseAndGetAddressOf()))) return false;
    }

    const DWORD size = width_ * height_ * 4;
    ComPtr<IMFMediaBuffer> buffer;
    ComPtr<IMFSample> sample;
    BYTE* dest = nullptr;
    if (FAILED(MFCreateMemoryBuffer(size, &buffer)) || FAILED(buffer->Lock(&dest, nullptr, nullptr))) return false;
    context->CopyResource(staging_.Get(), texture);
    D3D11_MAPPED_SUBRESOURCE map{};
    if (FAILED(context->Map(staging_.Get(), 0, D3D11_MAP_READ, 0, &map))) { buffer->Unlock(); return false; }
    auto scale = std::min(double(width_) / src.Width, double(height_) / src.Height);
    UINT w = static_cast<UINT>(src.Width * scale), h = static_cast<UINT>(src.Height * scale);
    if (w != width_ || h != height_) std::memset(dest, 0, size);
    for (UINT y = 0; y < h; ++y) {
        auto in = static_cast<const BYTE*>(map.pData) + (y * src.Height / h) * map.RowPitch;
        auto out = dest + ((y + (height_ - h) / 2) * width_ + (width_ - w) / 2) * 4;
        if (w == src.Width) std::memcpy(out, in, w * 4);
        else for (UINT x = 0; x < w; ++x) std::memcpy(out + x * 4, in + (x * src.Width / w) * 4, 4);
    }
    context->Unmap(staging_.Get(), 0);
    buffer->Unlock();
    return SUCCEEDED(buffer->SetCurrentLength(size)) && SUCCEEDED(MFCreateSample(&sample)) &&
        SUCCEEDED(sample->AddBuffer(buffer.Get())) && SUCCEEDED(sample->SetSampleTime(time)) &&
        SUCCEEDED(sample->SetSampleDuration(interval)) && SUCCEEDED(writer_->WriteSample(stream_, sample.Get()));
}

bool Recorder::finalize_locked() {
    active_.store(false, std::memory_order_release);
    if (!writer_) return false;
    Apartment com;
    LONGLONG elapsed = std::chrono::duration_cast<std::chrono::nanoseconds>(Clock::now() - started_).count() / 100;
    writer_->SendStreamTick(stream_, std::max(elapsed, last_ + interval));
    if (has_audio_ && has_audio_samples_) {
        writer_->SendStreamTick(audio_stream_, std::max(elapsed, audio_next_pts_));
    }
    const bool ok = SUCCEEDED(writer_->Finalize()) && !failed_;
    staging_.Reset();
    writer_.Reset();
    has_audio_ = false;
    if (mf_started_) {
        MFShutdown();
        mf_started_ = false;
    }
    return ok;
}

bool Recorder::stop() {
    std::lock_guard lock(write_mutex_);
    return finalize_locked();
}
}
