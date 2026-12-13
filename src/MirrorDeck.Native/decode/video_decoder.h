#pragma once

#include "../include/mirrordeck.h"
#include "../render/video_renderer.h"
#include "../sync/av_sync.h"

extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
}

#include <atomic>
#include <chrono>
#include <cstdint>
#include <functional>
#include <mutex>
#include <string>

namespace mirrordeck {

struct VideoDecodeCallbacks {
    std::function<void(int width, int height)> on_size_changed;
};

// Decodes H.264 / H.265 from EITHER a local media file (AVFormat) OR raw Annex-B
// packets (UxPlay AirPlay mirroring) into a shared VideoRenderer.
// Supports D3D11VA hardware decode (zero-copy) with automatic or forced software fallback.
class VideoDecoder {
public:
    VideoDecoder(VideoRenderer& renderer, AvSyncClock& sync_clock);
    ~VideoDecoder();

    VideoDecoder(const VideoDecoder&) = delete;
    VideoDecoder& operator=(const VideoDecoder&) = delete;

    void set_callbacks(VideoDecodeCallbacks cb);
    void set_settings(const md_video_settings_t& settings);

    // Raw compressed Annex-B packet API (used by UxPlay AirPlay & replay harness)
    bool open_raw(AVCodecID codec_id, bool force_software);
    bool decode_annexb_packet(bool is_h265, const uint8_t* data, int size,
                              uint64_t ntp_local_ns, uint64_t ntp_remote_ns);
    bool flush_raw();
    void close_raw();
    void end_session();

    // Local file playback through the exact same decoder + renderer pipeline
    bool play_file(const char* path, HANDLE stop_event, std::string& summary_or_error);

    md_stats_t snapshot_stats() const;
    void reset_stats();

private:
    bool open_codec_context(AVCodecID codec_id, const AVCodecParameters* params, bool use_hw);
    void close_codec_context();
    bool drain_frames(bool is_live, uint64_t ntp_local_ns, uint64_t ntp_remote_ns,
                      const AVRational* file_tb, std::chrono::steady_clock::time_point file_start,
                      int64_t* first_pts, HANDLE stop_event, bool* cancelled);
    void update_rate_counters(int bytes_in, bool frame_decoded, bool frame_presented,
                              double decode_ms, int width, int height, AVCodecID codec_id, bool hw);

    VideoRenderer& renderer_;
    AvSyncClock& sync_clock_;
    VideoDecodeCallbacks callbacks_;

    mutable std::mutex settings_mutex_;
    md_video_settings_t settings_{};

    AVCodecContext* ctx_ = nullptr;
    AVFrame* frame_ = nullptr;
    AVPacket* packet_ = nullptr;
    AVCodecID active_codec_id_ = AV_CODEC_ID_NONE;
    bool using_hw_ = false;
    bool forced_at_open_ = false;
    int last_reported_w_ = 0;
    int last_reported_h_ = 0;

    mutable std::mutex stats_mutex_;
    md_stats_t stats_{};
    std::chrono::steady_clock::time_point rate_window_start_;
    uint64_t window_bytes_ = 0;
    uint64_t window_decoded_ = 0;
    uint64_t window_presented_ = 0;
};

} // namespace mirrordeck
