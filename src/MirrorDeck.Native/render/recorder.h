#pragma once
#include <d3d11.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wrl/client.h>
#include <atomic>
#include <chrono>
#include <mutex>

namespace mirrordeck {

// Thread-safe MP4 (H.264 + optional AAC) recorder backed by Media Foundation SinkWriter.
class Recorder {
public:
    bool start(const wchar_t* path, ID3D11Texture2D* texture, ID3D11DeviceContext* context);
    bool stop();
    void submit(ID3D11Texture2D* texture, ID3D11DeviceContext* context);
    void submit_audio(const float* stereo_float, int frames);
    bool is_recording() const { return active_.load(std::memory_order_relaxed); }

private:
    using Clock = std::chrono::steady_clock;
    bool encode_video_locked(ID3D11Texture2D* texture, ID3D11DeviceContext* context, LONGLONG time);
    bool finalize_locked();

    std::mutex write_mutex_;
    std::atomic<bool> active_{false};
    Microsoft::WRL::ComPtr<IMFSinkWriter> writer_;
    Microsoft::WRL::ComPtr<ID3D11Texture2D> staging_;
    DWORD stream_ = 0;
    DWORD audio_stream_ = 0;
    bool has_audio_ = false;
    bool mf_started_ = false;
    UINT width_ = 0, height_ = 0;
    Clock::time_point started_;
    LONGLONG last_ = 0;
    LONGLONG audio_next_pts_ = 0;
    bool has_audio_samples_ = false;
    bool failed_ = false;
};
}
