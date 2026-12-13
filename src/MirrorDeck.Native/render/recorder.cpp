#include "recorder.h"
#include "../common/log.h"
#include <mfapi.h>
#include <mfidl.h>
#include <algorithm>
#include <cstring>

using Microsoft::WRL::ComPtr;
namespace mirrordeck {
namespace {
constexpr UINT fps = 30;
constexpr LONGLONG interval = 10000000 / fps;
struct Apartment {
    HRESULT status = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    ~Apartment() { if (SUCCEEDED(status)) CoUninitialize(); }
};
}

bool Recorder::start(const wchar_t* path, ID3D11Texture2D* texture, ID3D11DeviceContext* context) {
    if (writer_ || !texture || !context || !path || !*path) return false;
    Apartment com;
    if (FAILED(MFStartup(MF_VERSION))) return false;
    D3D11_TEXTURE2D_DESC d{};
    texture->GetDesc(&d);
    // Keep a fixed canvas across device rotation. Bound CPU readback and encoder size.
    const double scale = std::min(1.0, 1920.0 / std::max(d.Width, d.Height));
    width_ = static_cast<UINT>(d.Width * scale) & ~1u;
    height_ = static_cast<UINT>(d.Height * scale) & ~1u;
    auto init = [&]() {
        ComPtr<IMFMediaType> output, input;
        auto type = [&](IMFMediaType* t, GUID format) {
            return SUCCEEDED(t->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video)) &&
                SUCCEEDED(t->SetGUID(MF_MT_SUBTYPE, format)) &&
                SUCCEEDED(t->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive)) &&
                SUCCEEDED(MFSetAttributeSize(t, MF_MT_FRAME_SIZE, width_, height_)) &&
                SUCCEEDED(MFSetAttributeRatio(t, MF_MT_FRAME_RATE, fps, 1)) &&
                SUCCEEDED(MFSetAttributeRatio(t, MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
        };
        return SUCCEEDED(MFCreateSinkWriterFromURL(path, nullptr, nullptr, &writer_)) &&
            SUCCEEDED(MFCreateMediaType(&output)) && type(output.Get(), MFVideoFormat_H264) &&
            SUCCEEDED(output->SetUINT32(MF_MT_AVG_BITRATE, 8000000)) &&
            SUCCEEDED(writer_->AddStream(output.Get(), &stream_)) &&
            SUCCEEDED(MFCreateMediaType(&input)) && type(input.Get(), MFVideoFormat_RGB32) &&
            SUCCEEDED(input->SetUINT32(MF_MT_DEFAULT_STRIDE, width_ * 4)) &&
            SUCCEEDED(writer_->SetInputMediaType(stream_, input.Get(), nullptr)) &&
            SUCCEEDED(writer_->BeginWriting());
    };
    if (!init()) { writer_.Reset(); MFShutdown(); return false; }
    failed_ = false;
    started_ = Clock::now();
    last_ = 0;
    if (encode(texture, context, 0)) return true;
    stop();
    return false;
}

void Recorder::submit(ID3D11Texture2D* texture, ID3D11DeviceContext* context) {
    if (!writer_ || failed_) return;
    auto now = std::chrono::duration_cast<std::chrono::nanoseconds>(Clock::now() - started_).count() / 100;
    if (now - last_ < interval - 10000) return;
    Apartment com;
    last_ = now;
    if (!encode(texture, context, now)) {
        failed_ = true;
        MD_LOGW("Recording stopped. Check disk space and the Windows media encoder.");
    }
}

bool Recorder::encode(ID3D11Texture2D* texture, ID3D11DeviceContext* context, LONGLONG time) {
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

bool Recorder::stop() {
    if (!writer_) return false;
    Apartment com;
    LONGLONG elapsed = std::chrono::duration_cast<std::chrono::nanoseconds>(Clock::now() - started_).count() / 100;
    writer_->SendStreamTick(stream_, std::max(elapsed, last_ + interval));
    const bool ok = SUCCEEDED(writer_->Finalize()) && !failed_;
    staging_.Reset();
    writer_.Reset();
    MFShutdown();
    return ok;
}
}
