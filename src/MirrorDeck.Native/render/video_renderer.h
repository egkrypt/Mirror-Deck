#pragma once

#include "../include/mirrordeck.h"

#include <windows.h>
#include <d3d11.h>
#include <d3d11_4.h>
#include <dxgi1_6.h>
#include <wrl/client.h>
#include "recorder.h"

extern "C" {
#include <libavutil/frame.h>
}

#include <cstdint>
#include <mutex>
#include <string>

namespace mirrordeck {

class VideoRenderer {
public:
    VideoRenderer();
    ~VideoRenderer();

    VideoRenderer(const VideoRenderer&) = delete;
    VideoRenderer& operator=(const VideoRenderer&) = delete;

    bool initialize_device();
    bool attach_window(HWND hwnd);
    void detach_window();
    bool attach_clean_feed(HWND hwnd, uint32_t bg_rgb);
    void detach_clean_feed();

    void set_scaling(md_scaling_t scaling);
    void set_low_latency(bool low_latency);
    void set_rotation(int rotation_degrees);
    void set_fill_mode(int mode, int zoom_percent);
    void set_checksum_enabled(bool enabled);

    // Presents a decoded FFmpeg frame (D3D11VA zero-copy OR software YUV/NV12).
    // Returns true if presented (or processed in headless mode).
    bool present_frame(const AVFrame& frame, bool* device_lost = nullptr);

    // Presents a Miracast/external shared D3D11 BGRA texture.
    bool present_shared_texture(HANDLE shared_handle, int width, int height);

    // Re-renders the last frame (e.g. after window resize or rotation change).
    bool redraw_last();

    // Captures the last presented video frame as PNG using Windows Imaging Component (WIC).
    bool record(const wchar_t* path);
    void submit_audio(const float* stereo_float, int frames);
    bool save_screenshot(const wchar_t* png_path);

    // Recovers from DXGI_ERROR_DEVICE_REMOVED / DXGI_ERROR_DEVICE_RESET.
    bool reset_device();

    Microsoft::WRL::ComPtr<ID3D11Device> device() const {
        std::lock_guard lock(mutex_);
        return device_;
    }

    int last_video_width() const {
        std::lock_guard lock(mutex_);
        return video_width_;
    }

    int last_video_height() const {
        std::lock_guard lock(mutex_);
        return video_height_;
    }

    uint64_t last_frame_checksum() const {
        std::lock_guard lock(mutex_);
        return last_checksum_;
    }

    std::string last_error() const {
        std::lock_guard lock(mutex_);
        return last_error_;
    }

private:
    struct SwapTarget {
        HWND hwnd = nullptr;
        LONG width = 0;
        LONG height = 0;
        Microsoft::WRL::ComPtr<IDXGISwapChain1> swapchain;
    };

    bool create_device_locked();
    bool create_shaders_locked();
    bool create_swapchain_locked(SwapTarget& target);
    bool ensure_intermediate_locked(int width, int height);
    bool ensure_video_processor_locked(int width, int height);
    bool convert_d3d11_frame_locked(const AVFrame& frame);
    bool convert_software_frame_locked(const AVFrame& frame);
    bool render_to_target_locked(SwapTarget& target, int fill_mode, float zoom, const float clear_color[4],
                                 bool mark_presented, bool* device_lost);
    bool render_intermediate_to_swapchain_locked(bool* device_lost);
    uint64_t compute_intermediate_checksum_locked();

    mutable std::mutex mutex_;
    Recorder recorder_;
    SwapTarget primary_;
    SwapTarget clean_;
    uint32_t clean_bg_rgb_ = 0;
    int video_width_ = 0;
    int video_height_ = 0;
    bool has_frame_ = false;
    bool presented_once_ = false;
    bool tearing_supported_ = false;

    md_scaling_t scaling_ = MD_SCALING_BICUBIC;
    bool low_latency_ = true;
    int rotation_degrees_ = 0;
    int fill_mode_ = 0;
    float zoom_ = 1.0f;
    bool checksum_enabled_ = false;
    uint64_t last_checksum_ = 0;
    std::string last_error_;

    Microsoft::WRL::ComPtr<ID3D11Device> device_;
    Microsoft::WRL::ComPtr<ID3D11DeviceContext> context_;
    Microsoft::WRL::ComPtr<ID3D11VideoDevice> video_device_;
    Microsoft::WRL::ComPtr<ID3D11VideoContext> video_context_;
    Microsoft::WRL::ComPtr<ID3D11VideoProcessorEnumerator> vp_enumerator_;
    Microsoft::WRL::ComPtr<ID3D11VideoProcessor> vp_;
    int vp_width_ = 0;
    int vp_height_ = 0;

    // GPU-only BGRA intermediate texture (holds latest converted video frame)
    Microsoft::WRL::ComPtr<ID3D11Texture2D> intermediate_tex_;
    Microsoft::WRL::ComPtr<ID3D11RenderTargetView> intermediate_rtv_;
    Microsoft::WRL::ComPtr<ID3D11ShaderResourceView> intermediate_srv_;

    // Software upload textures
    Microsoft::WRL::ComPtr<ID3D11Texture2D> sw_y_tex_;
    Microsoft::WRL::ComPtr<ID3D11ShaderResourceView> sw_y_srv_;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> sw_u_tex_;
    Microsoft::WRL::ComPtr<ID3D11ShaderResourceView> sw_u_srv_;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> sw_v_tex_;
    Microsoft::WRL::ComPtr<ID3D11ShaderResourceView> sw_v_srv_;
    int sw_tex_w_ = 0;
    int sw_tex_h_ = 0;
    int sw_pix_fmt_ = -1;

    // HLSL pipeline for Bilinear/Bicubic/Lanczos + rotation + YUV->BGRA
    Microsoft::WRL::ComPtr<ID3D11VertexShader> quad_vs_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> ps_bilinear_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> ps_bicubic_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> ps_lanczos_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> ps_yuv420_;
    Microsoft::WRL::ComPtr<ID3D11PixelShader> ps_nv12_;
    Microsoft::WRL::ComPtr<ID3D11SamplerState> sampler_linear_;
    Microsoft::WRL::ComPtr<ID3D11SamplerState> sampler_point_;
    Microsoft::WRL::ComPtr<ID3D11Buffer> constant_buffer_;
};

} // namespace mirrordeck
