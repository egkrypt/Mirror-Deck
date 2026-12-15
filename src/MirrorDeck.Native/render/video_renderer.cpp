#include "video_renderer.h"
#include "../common/log.h"

#include <d3dcompiler.h>
#include <wincodec.h>

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace mirrordeck {
namespace {

struct alignas(16) ShaderConstants {
    float tex_size[2];
    float inv_tex_size[2];
    float rotation_idx;  // 0, 1 (90), 2 (180), 3 (270)
    float is_10bit;      // 1.0 for 10-bit P010/YUV420P10LE
    float full_range;    // 1.0 for full-range YUV
    float pad;
    float uv_scale[2];   // <= 1.0 for aspect-preserving center crop (Fill mode)
    float pad2[2];
};

constexpr const char* kQuadVertexShader = R"(
struct VSOut {
    float4 pos : SV_POSITION;
    float2 uv  : TEXCOORD0;
};

cbuffer Params : register(b0) {
    float2 texSize;
    float2 invTexSize;
    float rotationIdx;
    float is10Bit;
    float fullRange;
    float pad;
    float2 uvScale;
    float2 pad2;
};

VSOut main(uint id : SV_VertexID) {
    VSOut o;
    float2 raw = float2((id << 1) & 2, id & 2);
    o.pos = float4(raw.x * 2.0 - 1.0, 1.0 - raw.y * 2.0, 0.0, 1.0);
    // Apply aspect-preserving center crop in screen space first (uvScale = (1,1) in Fit mode)
    float2 uv = (raw - 0.5) * uvScale + 0.5;
    int r = (int)(rotationIdx + 0.5);
    if (r == 1) {
        o.uv = float2(uv.y, 1.0 - uv.x);
    } else if (r == 2) {
        o.uv = float2(1.0 - uv.x, 1.0 - uv.y);
    } else if (r == 3) {
        o.uv = float2(1.0 - uv.y, uv.x);
    } else {
        o.uv = uv;
    }
    return o;
}
)";

constexpr const char* kPsBilinear = R"(
Texture2D srcTex : register(t0);
SamplerState linSamp : register(s0);
float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
    return float4(srcTex.Sample(linSamp, uv).rgb, 1.0);
}
)";

constexpr const char* kPsBicubic = R"(
Texture2D srcTex : register(t0);
SamplerState ptSamp : register(s1);

cbuffer Params : register(b0) {
    float2 texSize;
    float2 invTexSize;
    float rotationIdx;
    float is10Bit;
    float fullRange;
    float pad;
};

float catmull(float x) {
    x = abs(x);
    if (x <= 1.0) return (1.5 * x - 2.5) * x * x + 1.0;
    if (x < 2.0)  return ((-0.5 * x + 2.5) * x - 4.0) * x + 2.0;
    return 0.0;
}

float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
    float2 p = uv * texSize - 0.5;
    float2 f = frac(p);
    float2 base = floor(p) + 0.5;
    float3 sum = 0.0;
    float wsum = 0.0;
    [unroll]
    for (int y = -1; y <= 2; ++y) {
        float wy = catmull((float)y - f.y);
        [unroll]
        for (int x = -1; x <= 2; ++x) {
            float w = catmull((float)x - f.x) * wy;
            float2 c = (base + float2(x, y)) * invTexSize;
            sum += srcTex.SampleLevel(ptSamp, clamp(c, invTexSize * 0.5, 1.0 - invTexSize * 0.5), 0).rgb * w;
            wsum += w;
        }
    }
    return float4(saturate(sum / max(wsum, 1e-5)), 1.0);
}
)";

constexpr const char* kPsLanczos = R"(
Texture2D srcTex : register(t0);
SamplerState ptSamp : register(s1);

cbuffer Params : register(b0) {
    float2 texSize;
    float2 invTexSize;
    float rotationIdx;
    float is10Bit;
    float fullRange;
    float pad;
};

static const float PI = 3.14159265359;

float sinc(float x) {
    if (abs(x) < 1e-5) return 1.0;
    float px = PI * x;
    return sin(px) / px;
}

float lanczos2(float x) {
    x = abs(x);
    if (x >= 2.0) return 0.0;
    return sinc(x) * sinc(x * 0.5);
}

float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
    float2 p = uv * texSize - 0.5;
    float2 f = frac(p);
    float2 base = floor(p) + 0.5;
    float3 sum = 0.0;
    float wsum = 0.0;
    [unroll]
    for (int y = -1; y <= 2; ++y) {
        float wy = lanczos2((float)y - f.y);
        [unroll]
        for (int x = -1; x <= 2; ++x) {
            float w = lanczos2((float)x - f.x) * wy;
            float2 c = (base + float2(x, y)) * invTexSize;
            sum += srcTex.SampleLevel(ptSamp, clamp(c, invTexSize * 0.5, 1.0 - invTexSize * 0.5), 0).rgb * w;
            wsum += w;
        }
    }
    return float4(saturate(sum / max(wsum, 1e-5)), 1.0);
}
)";

constexpr const char* kPsYuv420 = R"(
Texture2D yTex : register(t0);
Texture2D uTex : register(t1);
Texture2D vTex : register(t2);
SamplerState linSamp : register(s0);

cbuffer Params : register(b0) {
    float2 texSize;
    float2 invTexSize;
    float rotationIdx;
    float is10Bit;
    float fullRange;
    float pad;
};

float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
    float scale10 = is10Bit > 0.5 ? 64.0 : 1.0;
    float y = yTex.Sample(linSamp, uv).r * scale10;
    float u = uTex.Sample(linSamp, uv).r * scale10;
    float v = vTex.Sample(linSamp, uv).r * scale10;
    if (fullRange < 0.5) {
        y = (y - 16.0 / 255.0) * (255.0 / 219.0);
        u = (u - 128.0 / 255.0) * (255.0 / 224.0);
        v = (v - 128.0 / 255.0) * (255.0 / 224.0);
    } else {
        u -= 0.5;
        v -= 0.5;
    }
    float r = y + 1.5748 * v;
    float g = y - 0.1873 * u - 0.4681 * v;
    float b = y + 1.8556 * u;
    return float4(saturate(float3(r, g, b)), 1.0);
}
)";

constexpr const char* kPsNv12 = R"(
Texture2D yTex  : register(t0);
Texture2D uvTex : register(t1);
SamplerState linSamp : register(s0);

cbuffer Params : register(b0) {
    float2 texSize;
    float2 invTexSize;
    float rotationIdx;
    float is10Bit;
    float fullRange;
    float pad;
};

float4 main(float4 pos : SV_POSITION, float2 uv : TEXCOORD0) : SV_TARGET {
    float y = yTex.Sample(linSamp, uv).r;
    float2 ch = uvTex.Sample(linSamp, uv).rg;
    float u = ch.x;
    float v = ch.y;
    if (fullRange < 0.5) {
        y = (y - 16.0 / 255.0) * (255.0 / 219.0);
        u = (u - 128.0 / 255.0) * (255.0 / 224.0);
        v = (v - 128.0 / 255.0) * (255.0 / 224.0);
    } else {
        u -= 0.5;
        v -= 0.5;
    }
    float r = y + 1.5748 * v;
    float g = y - 0.1873 * u - 0.4681 * v;
    float b = y + 1.8556 * u;
    return float4(saturate(float3(r, g, b)), 1.0);
}
)";

bool compile_shader(const char* source, const char* target, ComPtr<ID3DBlob>& blob, std::string& err) {
    ComPtr<ID3DBlob> errors;
    const HRESULT hr = D3DCompile(source, std::strlen(source), nullptr, nullptr, nullptr,
                                  "main", target, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &blob, &errors);
    if (FAILED(hr)) {
        char buf[256];
        std::snprintf(buf, sizeof(buf), "D3DCompile(%s) failed 0x%08lX: %s", target,
                      static_cast<unsigned long>(hr),
                      errors ? static_cast<const char*>(errors->GetBufferPointer()) : "unknown");
        err = buf;
        return false;
    }
    return true;
}

uint64_t fnv1a_hash(const uint8_t* data, size_t len, uint64_t seed = 14695981039346656037ULL) {
    uint64_t h = seed;
    for (size_t i = 0; i < len; ++i) {
        h ^= data[i];
        h *= 1099511628211ULL;
    }
    return h;
}

} // namespace

VideoRenderer::VideoRenderer() = default;
VideoRenderer::~VideoRenderer() {
    detach_window();
}

bool VideoRenderer::initialize_device() {
    std::lock_guard lock(mutex_);
    if (device_) {
        return true;
    }
    return create_device_locked();
}

bool VideoRenderer::create_device_locked() {
    D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    HRESULT hr = D3D11CreateDevice(
        nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
        D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT,
        levels, 2, D3D11_SDK_VERSION, &device_, nullptr, &context_);
    if (FAILED(hr)) {
        hr = D3D11CreateDevice(
            nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            levels, 2, D3D11_SDK_VERSION, &device_, nullptr, &context_);
    }
    if (FAILED(hr)) {
        char buf[128];
        std::snprintf(buf, sizeof(buf), "D3D11CreateDevice failed: 0x%08lX", static_cast<unsigned long>(hr));
        last_error_ = buf;
        MD_LOGE("%s", buf);
        return false;
    }

    ComPtr<ID3D11Multithread> mt;
    if (SUCCEEDED(context_.As(&mt))) {
        mt->SetMultithreadProtected(TRUE);
    }

    device_.As(&video_device_);
    context_.As(&video_context_);

    // Check tearing support for lowest-latency present
    tearing_supported_ = false;
    ComPtr<IDXGIDevice> dxgi;
    ComPtr<IDXGIAdapter> adapter;
    ComPtr<IDXGIFactory5> factory5;
    if (SUCCEEDED(device_.As(&dxgi)) &&
        SUCCEEDED(dxgi->GetAdapter(&adapter)) &&
        SUCCEEDED(adapter->GetParent(IID_PPV_ARGS(&factory5)))) {
        BOOL allow = FALSE;
        if (SUCCEEDED(factory5->CheckFeatureSupport(DXGI_FEATURE_PRESENT_ALLOW_TEARING, &allow, sizeof(allow)))) {
            tearing_supported_ = (allow == TRUE);
        }
    }

    if (!create_shaders_locked()) {
        return false;
    }

    return true;
}

bool VideoRenderer::create_shaders_locked() {
    ComPtr<ID3DBlob> blob;
    if (!compile_shader(kQuadVertexShader, "vs_5_0", blob, last_error_) ||
        FAILED(device_->CreateVertexShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &quad_vs_))) {
        MD_LOGE("Failed to create quad vertex shader: %s", last_error_.c_str());
        return false;
    }

    auto make_ps = [&](const char* src, ComPtr<ID3D11PixelShader>& out) {
        ComPtr<ID3DBlob> ps_blob;
        if (!compile_shader(src, "ps_5_0", ps_blob, last_error_)) {
            return false;
        }
        return SUCCEEDED(device_->CreatePixelShader(
            ps_blob->GetBufferPointer(), ps_blob->GetBufferSize(), nullptr, &out));
    };

    if (!make_ps(kPsBilinear, ps_bilinear_) ||
        !make_ps(kPsBicubic, ps_bicubic_) ||
        !make_ps(kPsLanczos, ps_lanczos_) ||
        !make_ps(kPsYuv420, ps_yuv420_) ||
        !make_ps(kPsNv12, ps_nv12_)) {
        MD_LOGE("Failed to compile pixel shaders: %s", last_error_.c_str());
        return false;
    }

    D3D11_SAMPLER_DESC samp{};
    samp.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
    samp.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
    samp.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
    samp.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
    if (FAILED(device_->CreateSamplerState(&samp, &sampler_linear_))) {
        return false;
    }
    samp.Filter = D3D11_FILTER_MIN_MAG_MIP_POINT;
    if (FAILED(device_->CreateSamplerState(&samp, &sampler_point_))) {
        return false;
    }

    D3D11_BUFFER_DESC cb{};
    cb.ByteWidth = sizeof(ShaderConstants);
    cb.Usage = D3D11_USAGE_DYNAMIC;
    cb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
    cb.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
    if (FAILED(device_->CreateBuffer(&cb, nullptr, &constant_buffer_))) {
        return false;
    }

    return true;
}

bool VideoRenderer::attach_window(HWND hwnd) {
    std::lock_guard lock(mutex_);
    if (!device_ && !create_device_locked()) {
        return false;
    }
    if (primary_.hwnd == hwnd && (hwnd == nullptr || primary_.swapchain)) {
        return true;
    }
    primary_.swapchain.Reset();
    primary_.width = 0;
    primary_.height = 0;
    primary_.hwnd = hwnd;
    if (hwnd == nullptr) {
        return true;
    }
    if (!create_swapchain_locked(primary_)) {
        return false;
    }
    if (has_frame_ && intermediate_srv_) {
        bool lost = false;
        render_intermediate_to_swapchain_locked(&lost);
    }
    return true;
}

void VideoRenderer::detach_window() {
    std::lock_guard lock(mutex_);
    primary_ = {};
    clean_ = {};
    clean_bg_rgb_ = 0;
    recorder_.stop();
    presented_once_ = has_frame_ = false;
    video_width_ = video_height_ = 0;
    last_checksum_ = 0;
    intermediate_srv_.Reset();
    intermediate_rtv_.Reset();
    intermediate_tex_.Reset();
}

bool VideoRenderer::attach_clean_feed(HWND hwnd, uint32_t bg_rgb) {
    std::lock_guard lock(mutex_);
    clean_bg_rgb_ = bg_rgb;
    if (!device_ && !create_device_locked()) {
        return false;
    }
    if (clean_.hwnd != hwnd || (hwnd != nullptr && !clean_.swapchain)) {
        clean_.swapchain.Reset();
        clean_.width = 0;
        clean_.height = 0;
        clean_.hwnd = hwnd;
        if (hwnd != nullptr && !create_swapchain_locked(clean_)) {
            clean_.hwnd = nullptr;
            return false;
        }
    }
    if (clean_.hwnd && clean_.swapchain && has_frame_ && intermediate_srv_) {
        const float bg[4] = {
            static_cast<float>((clean_bg_rgb_ >> 16) & 0xFF) / 255.0f,
            static_cast<float>((clean_bg_rgb_ >> 8) & 0xFF) / 255.0f,
            static_cast<float>(clean_bg_rgb_ & 0xFF) / 255.0f,
            1.0f
        };
        bool lost = false;
        render_to_target_locked(clean_, 0, 1.0f, bg, false, &lost);
    }
    return true;
}

void VideoRenderer::detach_clean_feed() {
    std::lock_guard lock(mutex_);
    clean_ = {};
}

bool VideoRenderer::create_swapchain_locked(SwapTarget& target) {
    ComPtr<IDXGIDevice> dxgi;
    ComPtr<IDXGIAdapter> adapter;
    ComPtr<IDXGIFactory2> factory;
    if (FAILED(device_.As(&dxgi)) ||
        FAILED(dxgi->GetAdapter(&adapter)) ||
        FAILED(adapter->GetParent(IID_PPV_ARGS(&factory)))) {
        last_error_ = "Failed to acquire IDXGIFactory2.";
        return false;
    }

    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 2;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    desc.Flags = 0;

    HRESULT hr = factory->CreateSwapChainForHwnd(device_.Get(), target.hwnd, &desc, nullptr, nullptr, &target.swapchain);
    if (FAILED(hr)) {
        char buf[128];
        std::snprintf(buf, sizeof(buf), "CreateSwapChainForHwnd failed: 0x%08lX", static_cast<unsigned long>(hr));
        last_error_ = buf;
        MD_LOGE("%s", buf);
        return false;
    }

    RECT rc{};
    if (GetClientRect(target.hwnd, &rc)) {
        target.width = rc.right;
        target.height = rc.bottom;
    }
    return true;
}

bool VideoRenderer::reset_device() {
    std::lock_guard lock(mutex_);
    MD_LOGW("Resetting D3D11 renderer device.");
    primary_.swapchain.Reset();
    primary_.width = 0;
    primary_.height = 0;
    clean_.swapchain.Reset();
    clean_.width = 0;
    clean_.height = 0;
    vp_.Reset();
    vp_enumerator_.Reset();
    intermediate_srv_.Reset();
    intermediate_rtv_.Reset();
    intermediate_tex_.Reset();
    sw_y_srv_.Reset(); sw_y_tex_.Reset();
    sw_u_srv_.Reset(); sw_u_tex_.Reset();
    sw_v_srv_.Reset(); sw_v_tex_.Reset();
    quad_vs_.Reset();
    ps_bilinear_.Reset();
    ps_bicubic_.Reset();
    ps_lanczos_.Reset();
    ps_yuv420_.Reset();
    ps_nv12_.Reset();
    sampler_linear_.Reset();
    sampler_point_.Reset();
    constant_buffer_.Reset();
    video_context_.Reset();
    video_device_.Reset();
    context_.Reset();
    device_.Reset();
    video_width_ = 0;
    video_height_ = 0;
    vp_width_ = 0;
    vp_height_ = 0;
    sw_tex_w_ = 0;
    sw_tex_h_ = 0;
    has_frame_ = false;

    if (!create_device_locked()) {
        return false;
    }
    bool ok = true;
    if (primary_.hwnd) {
        ok = create_swapchain_locked(primary_);
    }
    if (clean_.hwnd && !create_swapchain_locked(clean_)) {
        clean_ = {};
    }
    return ok;
}

void VideoRenderer::set_scaling(md_scaling_t scaling) {
    std::lock_guard lock(mutex_);
    scaling_ = scaling;
}

void VideoRenderer::set_low_latency(bool low_latency) {
    std::lock_guard lock(mutex_);
    low_latency_ = low_latency;
}

void VideoRenderer::set_rotation(int rotation_degrees) {
    std::lock_guard lock(mutex_);
    const int normalized = ((rotation_degrees % 360) + 360) % 360;
    rotation_degrees_ = (normalized / 90) * 90;
}

void VideoRenderer::set_fill_mode(int mode, int zoom_percent) {
    std::lock_guard lock(mutex_);
    fill_mode_ = std::clamp(mode, 0, 3);
    zoom_ = zoom_percent ? std::clamp(zoom_percent, 50, 400) / 100.0f : 1.f;
}

void VideoRenderer::set_checksum_enabled(bool enabled) {
    std::lock_guard lock(mutex_);
    checksum_enabled_ = enabled;
}

bool VideoRenderer::ensure_intermediate_locked(int width, int height) {
    if (intermediate_tex_ && video_width_ == width && video_height_ == height) {
        return true;
    }
    intermediate_srv_.Reset();
    intermediate_rtv_.Reset();
    intermediate_tex_.Reset();

    D3D11_TEXTURE2D_DESC desc{};
    desc.Width = static_cast<UINT>(width);
    desc.Height = static_cast<UINT>(height);
    desc.MipLevels = 1;
    desc.ArraySize = 1;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.Usage = D3D11_USAGE_DEFAULT;
    desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;

    HRESULT hr = device_->CreateTexture2D(&desc, nullptr, &intermediate_tex_);
    if (FAILED(hr)) {
        last_error_ = "CreateTexture2D for intermediate surface failed.";
        return false;
    }
    if (FAILED(device_->CreateRenderTargetView(intermediate_tex_.Get(), nullptr, &intermediate_rtv_)) ||
        FAILED(device_->CreateShaderResourceView(intermediate_tex_.Get(), nullptr, &intermediate_srv_))) {
        last_error_ = "Failed to create intermediate RTV/SRV.";
        return false;
    }
    video_width_ = width;
    video_height_ = height;
    return true;
}

bool VideoRenderer::ensure_video_processor_locked(int width, int height) {
    if (!video_device_ || !video_context_) {
        last_error_ = "D3D11 video device is unavailable.";
        return false;
    }
    if (vp_ && vp_width_ == width && vp_height_ == height) {
        return true;
    }
    vp_.Reset();
    vp_enumerator_.Reset();

    D3D11_VIDEO_PROCESSOR_CONTENT_DESC desc{};
    desc.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
    desc.InputWidth = static_cast<UINT>(width);
    desc.InputHeight = static_cast<UINT>(height);
    desc.OutputWidth = static_cast<UINT>(width);
    desc.OutputHeight = static_cast<UINT>(height);
    desc.Usage = D3D11_VIDEO_USAGE_PLAYBACK_NORMAL;

    if (FAILED(video_device_->CreateVideoProcessorEnumerator(&desc, &vp_enumerator_)) ||
        FAILED(video_device_->CreateVideoProcessor(vp_enumerator_.Get(), 0, &vp_))) {
        last_error_ = "Failed to initialize ID3D11VideoProcessor.";
        return false;
    }
    vp_width_ = width;
    vp_height_ = height;
    return true;
}

bool VideoRenderer::convert_d3d11_frame_locked(const AVFrame& frame) {
    if (!ensure_intermediate_locked(frame.width, frame.height) ||
        !ensure_video_processor_locked(frame.width, frame.height)) {
        return false;
    }

    auto* texture = reinterpret_cast<ID3D11Texture2D*>(frame.data[0]);
    if (!texture) {
        last_error_ = "Null D3D11 texture in AVFrame.";
        return false;
    }

    D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC in_desc{};
    in_desc.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
    in_desc.Texture2D.ArraySlice = static_cast<UINT>(reinterpret_cast<uintptr_t>(frame.data[1]));
    ComPtr<ID3D11VideoProcessorInputView> in_view;
    if (FAILED(video_device_->CreateVideoProcessorInputView(texture, vp_enumerator_.Get(), &in_desc, &in_view))) {
        last_error_ = "CreateVideoProcessorInputView failed.";
        return false;
    }

    D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC out_desc{};
    out_desc.ViewDimension = D3D11_VPOV_DIMENSION_TEXTURE2D;
    ComPtr<ID3D11VideoProcessorOutputView> out_view;
    if (FAILED(video_device_->CreateVideoProcessorOutputView(intermediate_tex_.Get(), vp_enumerator_.Get(), &out_desc, &out_view))) {
        last_error_ = "CreateVideoProcessorOutputView failed.";
        return false;
    }

    const RECT rect{ 0, 0, frame.width, frame.height };
    video_context_->VideoProcessorSetStreamSourceRect(vp_.Get(), 0, TRUE, &rect);
    video_context_->VideoProcessorSetStreamDestRect(vp_.Get(), 0, TRUE, &rect);
    video_context_->VideoProcessorSetOutputTargetRect(vp_.Get(), TRUE, &rect);

    D3D11_VIDEO_PROCESSOR_STREAM stream{};
    stream.Enable = TRUE;
    stream.pInputSurface = in_view.Get();
    const HRESULT hr = video_context_->VideoProcessorBlt(vp_.Get(), out_view.Get(), 0, 1, &stream);
    if (FAILED(hr)) {
        last_error_ = "VideoProcessorBlt failed.";
        return false;
    }
    return true;
}

bool VideoRenderer::convert_software_frame_locked(const AVFrame& frame) {
    const int w = frame.width;
    const int h = frame.height;
    const bool is_yuv420 = (frame.format == AV_PIX_FMT_YUV420P || frame.format == AV_PIX_FMT_YUVJ420P ||
                            frame.format == AV_PIX_FMT_YUV420P10LE);
    const bool is_nv12 = (frame.format == AV_PIX_FMT_NV12 || frame.format == AV_PIX_FMT_P010LE);
    if (!is_yuv420 && !is_nv12) {
        last_error_ = "Unsupported software pixel format.";
        return false;
    }
    if (!ensure_intermediate_locked(w, h)) {
        return false;
    }

    const bool is_10bit = (frame.format == AV_PIX_FMT_YUV420P10LE || frame.format == AV_PIX_FMT_P010LE);
    const DXGI_FORMAT y_fmt = is_10bit ? DXGI_FORMAT_R16_UNORM : DXGI_FORMAT_R8_UNORM;
    const DXGI_FORMAT uv_fmt = is_nv12
        ? (is_10bit ? DXGI_FORMAT_R16G16_UNORM : DXGI_FORMAT_R8G8_UNORM)
        : y_fmt;

    if (!sw_y_tex_ || sw_tex_w_ != w || sw_tex_h_ != h || sw_pix_fmt_ != frame.format) {
        sw_y_srv_.Reset(); sw_y_tex_.Reset();
        sw_u_srv_.Reset(); sw_u_tex_.Reset();
        sw_v_srv_.Reset(); sw_v_tex_.Reset();

        auto create_plane = [&](int pw, int ph, DXGI_FORMAT fmt, ComPtr<ID3D11Texture2D>& tex, ComPtr<ID3D11ShaderResourceView>& srv) {
            D3D11_TEXTURE2D_DESC td{};
            td.Width = static_cast<UINT>(pw);
            td.Height = static_cast<UINT>(ph);
            td.MipLevels = 1;
            td.ArraySize = 1;
            td.Format = fmt;
            td.SampleDesc.Count = 1;
            td.Usage = D3D11_USAGE_DYNAMIC;
            td.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            td.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
            return SUCCEEDED(device_->CreateTexture2D(&td, nullptr, &tex)) &&
                   SUCCEEDED(device_->CreateShaderResourceView(tex.Get(), nullptr, &srv));
        };

        const int cw = (w + 1) / 2;
        const int ch = (h + 1) / 2;
        if (!create_plane(w, h, y_fmt, sw_y_tex_, sw_y_srv_) ||
            !create_plane(cw, ch, uv_fmt, sw_u_tex_, sw_u_srv_)) {
            last_error_ = "Failed to allocate software upload textures.";
            return false;
        }
        if (is_yuv420 && !create_plane(cw, ch, uv_fmt, sw_v_tex_, sw_v_srv_)) {
            last_error_ = "Failed to allocate V plane texture.";
            return false;
        }
        sw_tex_w_ = w;
        sw_tex_h_ = h;
        sw_pix_fmt_ = frame.format;
    }

    auto upload_plane = [&](ID3D11Texture2D* tex, const uint8_t* src, int src_stride, int row_bytes, int rows) {
        D3D11_MAPPED_SUBRESOURCE mapped{};
        if (FAILED(context_->Map(tex, 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped))) {
            return false;
        }
        auto* dst = static_cast<uint8_t*>(mapped.pData);
        for (int row = 0; row < rows; ++row) {
            std::memcpy(dst + row * mapped.RowPitch, src + row * src_stride, static_cast<size_t>(row_bytes));
        }
        context_->Unmap(tex, 0);
        return true;
    };

    const int bpp = is_10bit ? 2 : 1;
    const int cw = (w + 1) / 2;
    const int ch = (h + 1) / 2;
    if (!upload_plane(sw_y_tex_.Get(), frame.data[0], frame.linesize[0], w * bpp, h)) {
        return false;
    }
    if (is_nv12) {
        if (!upload_plane(sw_u_tex_.Get(), frame.data[1], frame.linesize[1], cw * 2 * bpp, ch)) {
            return false;
        }
    } else {
        if (!upload_plane(sw_u_tex_.Get(), frame.data[1], frame.linesize[1], cw * bpp, ch) ||
            !upload_plane(sw_v_tex_.Get(), frame.data[2], frame.linesize[2], cw * bpp, ch)) {
            return false;
        }
    }

    // Run YUV->BGRA shader into intermediate_rtv_
    D3D11_MAPPED_SUBRESOURCE mapped{};
    if (SUCCEEDED(context_->Map(constant_buffer_.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped))) {
        ShaderConstants sc{};
        sc.tex_size[0] = static_cast<float>(w);
        sc.tex_size[1] = static_cast<float>(h);
        sc.inv_tex_size[0] = 1.0f / static_cast<float>(w);
        sc.inv_tex_size[1] = 1.0f / static_cast<float>(h);
        sc.rotation_idx = 0.0f;
        sc.is_10bit = (frame.format == AV_PIX_FMT_YUV420P10LE) ? 1.0f : 0.0f;
        sc.full_range = (frame.format == AV_PIX_FMT_YUVJ420P || frame.color_range == AVCOL_RANGE_JPEG) ? 1.0f : 0.0f;
        sc.uv_scale[0] = 1.0f;
        sc.uv_scale[1] = 1.0f;
        std::memcpy(mapped.pData, &sc, sizeof(sc));
        context_->Unmap(constant_buffer_.Get(), 0);
    }

    D3D11_VIEWPORT vp{};
    vp.Width = static_cast<float>(w);
    vp.Height = static_cast<float>(h);
    vp.MaxDepth = 1.0f;

    ID3D11RenderTargetView* rtv = intermediate_rtv_.Get();
    context_->OMSetRenderTargets(1, &rtv, nullptr);
    context_->RSSetViewports(1, &vp);
    context_->IASetInputLayout(nullptr);
    context_->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    context_->VSSetShader(quad_vs_.Get(), nullptr, 0);
    context_->VSSetConstantBuffers(0, 1, constant_buffer_.GetAddressOf());
    context_->PSSetShader(is_nv12 ? ps_nv12_.Get() : ps_yuv420_.Get(), nullptr, 0);
    context_->PSSetConstantBuffers(0, 1, constant_buffer_.GetAddressOf());
    ID3D11SamplerState* samps[] = { sampler_linear_.Get() };
    context_->PSSetSamplers(0, 1, samps);
    ID3D11ShaderResourceView* srvs[] = { sw_y_srv_.Get(), sw_u_srv_.Get(), is_nv12 ? nullptr : sw_v_srv_.Get() };
    context_->PSSetShaderResources(0, 3, srvs);
    context_->Draw(3, 0);

    ID3D11ShaderResourceView* null_srvs[3] = {};
    context_->PSSetShaderResources(0, 3, null_srvs);
    ID3D11RenderTargetView* null_rtv = nullptr;
    context_->OMSetRenderTargets(1, &null_rtv, nullptr);
    return true;
}

bool VideoRenderer::render_to_target_locked(SwapTarget& target, int fill_mode, float zoom,
                                          const float clear_color[4], bool mark_presented, bool* device_lost) {
    if (!target.hwnd || !target.swapchain || !intermediate_srv_) {
        return true; // Headless mode or detached window
    }

    RECT bounds{};
    if (!GetClientRect(target.hwnd, &bounds) || bounds.right <= 0 || bounds.bottom <= 0) {
        return false;
    }

    if (bounds.right != target.width || bounds.bottom != target.height) {
        context_->OMSetRenderTargets(0, nullptr, nullptr);
        const HRESULT hr = target.swapchain->ResizeBuffers(0, static_cast<UINT>(bounds.right), static_cast<UINT>(bounds.bottom),
                                                           DXGI_FORMAT_UNKNOWN, 0);
        if (hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET) {
            if (device_lost) *device_lost = true;
            return false;
        }
        if (FAILED(hr)) {
            last_error_ = "ResizeBuffers failed.";
            return false;
        }
        target.width = bounds.right;
        target.height = bounds.bottom;
    }

    ComPtr<ID3D11Texture2D> back_buffer;
    HRESULT hr = target.swapchain->GetBuffer(0, IID_PPV_ARGS(&back_buffer));
    if (FAILED(hr)) {
        if (hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET) {
            if (device_lost) *device_lost = true;
        }
        return false;
    }

    ComPtr<ID3D11RenderTargetView> bb_rtv;
    hr = device_->CreateRenderTargetView(back_buffer.Get(), nullptr, &bb_rtv);
    if (FAILED(hr)) {
        return false;
    }

    context_->ClearRenderTargetView(bb_rtv.Get(), clear_color);

    const bool swapped_axes = (rotation_degrees_ == 90 || rotation_degrees_ == 270);
    const double eff_w = static_cast<double>(swapped_axes ? video_height_ : video_width_);
    const double eff_h = static_cast<double>(swapped_axes ? video_width_ : video_height_);

    D3D11_VIEWPORT vp{};
    vp.MaxDepth = 1.0f;

    // Zoom the chosen layout, clipping texture coordinates instead of creating
    // an oversized D3D viewport. This keeps portrait video centered on rotation.
    const double sx = static_cast<double>(target.width) / eff_w;
    const double sy = static_cast<double>(target.height) / eff_h;
    const double scale = fill_mode == 3 ? 1.0 : fill_mode == 1 ? std::max(sx, sy) : std::min(sx, sy);
    const float w = static_cast<float>((fill_mode == 2 ? target.width : eff_w * scale) * zoom);
    const float h = static_cast<float>((fill_mode == 2 ? target.height : eff_h * scale) * zoom);
    vp.Width = std::min(w, static_cast<float>(target.width));
    vp.Height = std::min(h, static_cast<float>(target.height));
    vp.TopLeftX = (target.width - vp.Width) * .5f;
    vp.TopLeftY = (target.height - vp.Height) * .5f;
    const float uv_scale_x = vp.Width / w;
    const float uv_scale_y = vp.Height / h;

    D3D11_MAPPED_SUBRESOURCE mapped{};
    if (SUCCEEDED(context_->Map(constant_buffer_.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped))) {
        ShaderConstants sc{};
        sc.tex_size[0] = static_cast<float>(video_width_);
        sc.tex_size[1] = static_cast<float>(video_height_);
        sc.inv_tex_size[0] = 1.0f / static_cast<float>(video_width_);
        sc.inv_tex_size[1] = 1.0f / static_cast<float>(video_height_);
        sc.rotation_idx = static_cast<float>(rotation_degrees_ / 90);
        sc.uv_scale[0] = uv_scale_x;
        sc.uv_scale[1] = uv_scale_y;
        std::memcpy(mapped.pData, &sc, sizeof(sc));
        context_->Unmap(constant_buffer_.Get(), 0);
    }

    ID3D11PixelShader* ps = ps_bilinear_.Get();
    if (scaling_ == MD_SCALING_BICUBIC) {
        ps = ps_bicubic_.Get();
    } else if (scaling_ == MD_SCALING_LANCZOS) {
        ps = ps_lanczos_.Get();
    }

    ID3D11RenderTargetView* rtv = bb_rtv.Get();
    context_->OMSetRenderTargets(1, &rtv, nullptr);
    context_->RSSetViewports(1, &vp);
    context_->IASetInputLayout(nullptr);
    context_->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    context_->VSSetShader(quad_vs_.Get(), nullptr, 0);
    context_->VSSetConstantBuffers(0, 1, constant_buffer_.GetAddressOf());
    context_->PSSetShader(ps, nullptr, 0);
    context_->PSSetConstantBuffers(0, 1, constant_buffer_.GetAddressOf());
    ID3D11SamplerState* samps[] = { sampler_linear_.Get(), sampler_point_.Get() };
    context_->PSSetSamplers(0, 2, samps);
    ID3D11ShaderResourceView* srvs[] = { intermediate_srv_.Get() };
    context_->PSSetShaderResources(0, 1, srvs);
    context_->Draw(3, 0);

    ID3D11ShaderResourceView* null_srv = nullptr;
    context_->PSSetShaderResources(0, 1, &null_srv);
    ID3D11RenderTargetView* null_rtv = nullptr;
    context_->OMSetRenderTargets(1, &null_rtv, nullptr);

    const UINT sync_interval = low_latency_ ? 0 : 1;
    hr = target.swapchain->Present(sync_interval, 0);
    if (hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET) {
        if (device_lost) *device_lost = true;
        return false;
    }
    if (FAILED(hr)) {
        char buf[96];
        std::snprintf(buf, sizeof(buf), "DXGI Present failed: 0x%08lX", static_cast<unsigned long>(hr));
        last_error_ = buf;
        MD_LOGE("%s", buf);
        return false;
    }
    if (mark_presented && hr == S_OK && !presented_once_) {
        presented_once_ = true;
        MD_LOGI("First frame presented to player.");
    }
    return hr == S_OK || hr == DXGI_STATUS_OCCLUDED;
}

bool VideoRenderer::render_intermediate_to_swapchain_locked(bool* device_lost) {
    const float primary_bg[4] = { 0.0f, 0.0f, 0.0f, 1.0f };
    const bool primary_ok = render_to_target_locked(primary_, fill_mode_, zoom_, primary_bg, true, device_lost);
    if (clean_.hwnd && clean_.swapchain && !(device_lost && *device_lost)) {
        const float clean_bg[4] = {
            static_cast<float>((clean_bg_rgb_ >> 16) & 0xFF) / 255.0f,
            static_cast<float>((clean_bg_rgb_ >> 8) & 0xFF) / 255.0f,
            static_cast<float>(clean_bg_rgb_ & 0xFF) / 255.0f,
            1.0f
        };
        render_to_target_locked(clean_, 0, 1.0f, clean_bg, false, device_lost);
    }
    return primary_ok;
}

uint64_t VideoRenderer::compute_intermediate_checksum_locked() {
    if (!intermediate_tex_ || video_width_ <= 0 || video_height_ <= 0) {
        return 0;
    }
    D3D11_TEXTURE2D_DESC desc{};
    intermediate_tex_->GetDesc(&desc);
    desc.Usage = D3D11_USAGE_STAGING;
    desc.BindFlags = 0;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    ComPtr<ID3D11Texture2D> staging;
    if (FAILED(device_->CreateTexture2D(&desc, nullptr, &staging))) {
        return 0;
    }
    context_->CopyResource(staging.Get(), intermediate_tex_.Get());
    D3D11_MAPPED_SUBRESOURCE mapped{};
    if (FAILED(context_->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped))) {
        return 0;
    }
    uint64_t hash = 14695981039346656037ULL;
    const auto* base = static_cast<const uint8_t*>(mapped.pData);
    // Sample every 16th row to keep checksum fast even at 4K
    const size_t row_bytes = static_cast<size_t>(video_width_) * 4;
    for (int y = 0; y < video_height_; y += 16) {
        hash = fnv1a_hash(base + static_cast<size_t>(y) * mapped.RowPitch, row_bytes, hash);
    }
    context_->Unmap(staging.Get(), 0);
    return hash;
}

bool VideoRenderer::present_frame(const AVFrame& frame, bool* device_lost) {
    std::lock_guard lock(mutex_);
    if (device_lost) *device_lost = false;
    if (!device_ && !create_device_locked()) {
        return false;
    }

    bool converted = false;
    if (frame.format == AV_PIX_FMT_D3D11) {
        converted = convert_d3d11_frame_locked(frame);
    } else {
        converted = convert_software_frame_locked(frame);
    }
    if (!converted) {
        return false;
    }

    has_frame_ = true;
    recorder_.submit(intermediate_tex_.Get(), context_.Get());
    if (checksum_enabled_) {
        last_checksum_ = compute_intermediate_checksum_locked();
    }
    return render_intermediate_to_swapchain_locked(device_lost);
}

bool VideoRenderer::present_shared_texture(HANDLE shared_handle, int width, int height) {
    std::lock_guard lock(mutex_);
    if (!shared_handle || width <= 0 || height <= 0) {
        return false;
    }
    if (!device_ && !create_device_locked()) {
        return false;
    }
    ComPtr<ID3D11Texture2D> shared_tex;
    HRESULT hr = device_->OpenSharedResource(shared_handle, IID_PPV_ARGS(&shared_tex));
    if (FAILED(hr)) {
        ComPtr<ID3D11Device1> dev1;
        if (SUCCEEDED(device_.As(&dev1))) {
            hr = dev1->OpenSharedResource1(shared_handle, IID_PPV_ARGS(&shared_tex));
        }
    }
    if (FAILED(hr) || !shared_tex) {
        last_error_ = "OpenSharedResource failed for external Miracast texture.";
        return false;
    }
    D3D11_TEXTURE2D_DESC td{};
    shared_tex->GetDesc(&td);
    const int tex_w = static_cast<int>(td.Width);
    const int tex_h = static_cast<int>(td.Height);
    if (!ensure_intermediate_locked(tex_w, tex_h)) {
        return false;
    }
    context_->CopyResource(intermediate_tex_.Get(), shared_tex.Get());
    has_frame_ = true;
    recorder_.submit(intermediate_tex_.Get(), context_.Get());
    if (checksum_enabled_) {
        last_checksum_ = compute_intermediate_checksum_locked();
    }
    bool lost = false;
    return render_intermediate_to_swapchain_locked(&lost);
}

bool VideoRenderer::redraw_last() {
    std::lock_guard lock(mutex_);
    if (!has_frame_ || !intermediate_srv_) {
        return false;
    }
    bool lost = false;
    return render_intermediate_to_swapchain_locked(&lost);
}

bool VideoRenderer::record(const wchar_t* path) {
    std::lock_guard lock(mutex_);
    if (!path || !*path) return recorder_.stop();
    return has_frame_ && recorder_.start(path, intermediate_tex_.Get(), context_.Get());
}

void VideoRenderer::submit_audio(const float* stereo_float, int frames) {
    recorder_.submit_audio(stereo_float, frames);
}

bool VideoRenderer::save_screenshot(const wchar_t* png_path) {
    if (!png_path || !png_path[0]) {
        return false;
    }

    std::vector<uint8_t> pixels;
    int width = 0;
    int height = 0;
    {
        std::lock_guard lock(mutex_);
        if (!has_frame_ || !intermediate_tex_ || !device_ || video_width_ <= 0 || video_height_ <= 0) {
            last_error_ = "No video frame available for screenshot.";
            return false;
        }
        width = video_width_;
        height = video_height_;

        D3D11_TEXTURE2D_DESC desc{};
        intermediate_tex_->GetDesc(&desc);
        desc.Usage = D3D11_USAGE_STAGING;
        desc.BindFlags = 0;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;

        ComPtr<ID3D11Texture2D> staging;
        if (FAILED(device_->CreateTexture2D(&desc, nullptr, &staging))) {
            last_error_ = "Failed to allocate staging texture for screenshot.";
            return false;
        }
        context_->CopyResource(staging.Get(), intermediate_tex_.Get());

        D3D11_MAPPED_SUBRESOURCE mapped{};
        if (FAILED(context_->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped))) {
            last_error_ = "Failed to map staging texture for screenshot.";
            return false;
        }
        pixels.resize(static_cast<size_t>(width) * static_cast<size_t>(height) * 4);
        const auto* src = static_cast<const uint8_t*>(mapped.pData);
        for (int y = 0; y < height; ++y) {
            std::memcpy(pixels.data() + static_cast<size_t>(y) * width * 4,
                        src + static_cast<size_t>(y) * mapped.RowPitch,
                        static_cast<size_t>(width) * 4);
        }
        context_->Unmap(staging.Get(), 0);
    }

    const HRESULT com_hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool com_owned = SUCCEEDED(com_hr);

    bool ok = false;
    {
        ComPtr<IWICImagingFactory> factory;
        ComPtr<IWICStream> stream;
        ComPtr<IWICBitmapEncoder> encoder;
        ComPtr<IWICBitmapFrameEncode> frame;
        WICPixelFormatGUID format = GUID_WICPixelFormat32bppBGRA;

        if (SUCCEEDED(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&factory))) &&
            SUCCEEDED(factory->CreateStream(&stream)) &&
            SUCCEEDED(stream->InitializeFromFilename(png_path, GENERIC_WRITE)) &&
            SUCCEEDED(factory->CreateEncoder(GUID_ContainerFormatPng, nullptr, &encoder)) &&
            SUCCEEDED(encoder->Initialize(stream.Get(), WICBitmapEncoderNoCache)) &&
            SUCCEEDED(encoder->CreateNewFrame(&frame, nullptr)) &&
            SUCCEEDED(frame->Initialize(nullptr)) &&
            SUCCEEDED(frame->SetSize(static_cast<UINT>(width), static_cast<UINT>(height))) &&
            SUCCEEDED(frame->SetPixelFormat(&format)) &&
            SUCCEEDED(frame->WritePixels(static_cast<UINT>(height), static_cast<UINT>(width * 4),
                                         static_cast<UINT>(pixels.size()), pixels.data())) &&
            SUCCEEDED(frame->Commit()) &&
            SUCCEEDED(encoder->Commit())) {
            ok = true;
        }
    }

    if (com_owned) {
        CoUninitialize();
    }
    return ok;
}

} // namespace mirrordeck
