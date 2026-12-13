#include "video_decoder.h"
#include "../common/log.h"

extern "C" {
#include <libavutil/hwcontext_d3d11va.h>
}

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <memory>

namespace mirrordeck {
namespace {

using Clock = std::chrono::steady_clock;

unsigned long long filetime_ticks(FILETIME value) {
    return (static_cast<unsigned long long>(value.dwHighDateTime) << 32) | value.dwLowDateTime;
}

double process_cpu_seconds() {
    FILETIME creation{}, exit{}, kernel{}, user{};
    if (!GetProcessTimes(GetCurrentProcess(), &creation, &exit, &kernel, &user)) {
        return 0.0;
    }
    return (filetime_ticks(kernel) + filetime_ticks(user)) / 10'000'000.0;
}

std::string ffmpeg_error_string(int code) {
    char buf[AV_ERROR_MAX_STRING_SIZE]{};
    av_strerror(code, buf, sizeof(buf));
    return buf;
}

AVPixelFormat choose_d3d11_format(AVCodecContext*, const AVPixelFormat* formats) {
    for (auto p = formats; *p != AV_PIX_FMT_NONE; ++p) {
        if (*p == AV_PIX_FMT_D3D11) {
            return *p;
        }
    }
    return formats[0]; // Allow automatic fallback to software pixel format
}

md_codec_t to_md_codec(AVCodecID id) {
    if (id == AV_CODEC_ID_H264) return MD_CODEC_H264;
    if (id == AV_CODEC_ID_HEVC) return MD_CODEC_H265;
    return MD_CODEC_UNKNOWN;
}

} // namespace

VideoDecoder::VideoDecoder(VideoRenderer& renderer, AvSyncClock& sync_clock)
    : renderer_(renderer), sync_clock_(sync_clock), rate_window_start_(Clock::now()) {
    settings_.max_width = 1920;
    settings_.max_height = 1080;
    settings_.max_fps = 60;
    settings_.allow_h265 = 1;
    settings_.low_latency = 1;
    settings_.scaling = MD_SCALING_BICUBIC;
    settings_.force_software_decode = 0;
    settings_.rotation_degrees = 0;
}

VideoDecoder::~VideoDecoder() {
    close_codec_context();
}

void VideoDecoder::set_callbacks(VideoDecodeCallbacks cb) {
    callbacks_ = std::move(cb);
}

void VideoDecoder::set_settings(const md_video_settings_t& settings) {
    std::lock_guard lock(settings_mutex_);
    settings_ = settings;
    renderer_.set_scaling(static_cast<md_scaling_t>(settings.scaling));
    renderer_.set_low_latency(settings.low_latency != 0);
    renderer_.set_rotation(settings.rotation_degrees);
    renderer_.set_fill_mode(settings.fill_mode, settings.zoom_percent);
}

void VideoDecoder::reset_stats() {
    std::lock_guard lock(stats_mutex_);
    stats_ = {};
    rate_window_start_ = Clock::now();
    window_bytes_ = 0;
    window_decoded_ = 0;
    window_presented_ = 0;
    last_reported_w_ = 0;
    last_reported_h_ = 0;
}

md_stats_t VideoDecoder::snapshot_stats() const {
    std::lock_guard lock(stats_mutex_);
    md_stats_t copy = stats_;
    copy.estimated_latency_ms = sync_clock_.estimated_latency_ms();
    copy.last_frame_checksum = renderer_.last_frame_checksum();
    return copy;
}

void VideoDecoder::update_rate_counters(int bytes_in, bool frame_decoded, bool frame_presented,
                                        double decode_ms, int width, int height, AVCodecID codec_id, bool hw) {
    std::lock_guard lock(stats_mutex_);
    if (bytes_in > 0) {
        stats_.bytes_received += static_cast<uint64_t>(bytes_in);
        window_bytes_ += static_cast<uint64_t>(bytes_in);
    }
    if (frame_decoded) {
        ++stats_.frames_decoded;
        ++window_decoded_;
        if (stats_.decode_time_ms <= 0.0) {
            stats_.decode_time_ms = decode_ms;
        } else {
            stats_.decode_time_ms = stats_.decode_time_ms * 0.85 + decode_ms * 0.15;
        }
    }
    if (frame_presented) {
        ++stats_.frames_presented;
        ++window_presented_;
    } else if (frame_decoded) {
        ++stats_.frames_dropped;
    }
    if (width > 0 && height > 0) {
        stats_.width = width;
        stats_.height = height;
    }
    stats_.codec = static_cast<int32_t>(to_md_codec(codec_id));
    stats_.hardware_decode = hw ? 1 : 0;

    const auto now = Clock::now();
    const double secs = std::chrono::duration<double>(now - rate_window_start_).count();
    if (secs >= 0.5) {
        stats_.fps_received = static_cast<double>(window_decoded_) / secs;
        stats_.fps_displayed = static_cast<double>(window_presented_) / secs;
        stats_.bitrate_kbps = (static_cast<double>(window_bytes_) * 8.0 / 1000.0) / secs;
        rate_window_start_ = now;
        window_bytes_ = 0;
        window_decoded_ = 0;
        window_presented_ = 0;
    }
}

void VideoDecoder::close_codec_context() {
    if (packet_) {
        av_packet_free(&packet_);
    }
    if (frame_) {
        av_frame_free(&frame_);
    }
    if (ctx_) {
        avcodec_free_context(&ctx_);
    }
    active_codec_id_ = AV_CODEC_ID_NONE;
    using_hw_ = false;
}

bool VideoDecoder::open_codec_context(AVCodecID codec_id, const AVCodecParameters* params, bool use_hw) {
    close_codec_context();

    const AVCodec* codec = avcodec_find_decoder(codec_id);
    if (!codec) {
        MD_LOGE("FFmpeg decoder not found for codec id %d", static_cast<int>(codec_id));
        return false;
    }

    ctx_ = avcodec_alloc_context3(codec);
    frame_ = av_frame_alloc();
    packet_ = av_packet_alloc();
    if (!ctx_ || !frame_ || !packet_) {
        close_codec_context();
        return false;
    }

    ctx_->max_pixels = 4096LL * 2304;
    if (params) {
        if (avcodec_parameters_to_context(ctx_, params) < 0) {
            close_codec_context();
            return false;
        }
    }

    ctx_->flags |= AV_CODEC_FLAG_LOW_DELAY;
    ctx_->flags2 |= AV_CODEC_FLAG2_FAST;

    bool hw_ready = false;
    if (use_hw && renderer_.initialize_device()) {
        auto d3d_dev = renderer_.device();
        if (d3d_dev) {
            AVBufferRef* hw_ctx_ref = av_hwdevice_ctx_alloc(AV_HWDEVICE_TYPE_D3D11VA);
            if (hw_ctx_ref) {
                auto* hw_ctx = reinterpret_cast<AVHWDeviceContext*>(hw_ctx_ref->data);
                auto* d3d_ctx = static_cast<AVD3D11VADeviceContext*>(hw_ctx->hwctx);
                d3d_ctx->device = d3d_dev.Get();
                d3d_ctx->device->AddRef();
                if (av_hwdevice_ctx_init(hw_ctx_ref) == 0) {
                    ctx_->hw_device_ctx = hw_ctx_ref;
                    ctx_->get_format = choose_d3d11_format;
                    hw_ready = true;
                } else {
                    av_buffer_unref(&hw_ctx_ref);
                    MD_LOGW("D3D11VA init failed; falling back to software decode.");
                }
            }
        }
    }

    if (!hw_ready) {
        ctx_->thread_count = 0; // Multi-threaded frame+slice decode for smooth software fallback
        ctx_->thread_type = FF_THREAD_FRAME | FF_THREAD_SLICE;
    }

    if (avcodec_open2(ctx_, codec, nullptr) < 0) {
        if (hw_ready) {
            MD_LOGW("Opening D3D11VA decoder failed; retrying with software decoder.");
            return open_codec_context(codec_id, params, false);
        }
        close_codec_context();
        return false;
    }

    active_codec_id_ = codec_id;
    using_hw_ = hw_ready;
    MD_LOGI("Opened %s decoder (%s)", codec->name, using_hw_ ? "D3D11VA" : "Software");
    return true;
}

bool VideoDecoder::open_raw(AVCodecID codec_id, bool force_software) {
    return open_codec_context(codec_id, nullptr, !force_software);
}

void VideoDecoder::end_session() {
    close_raw();
    renderer_.detach_window();
    reset_stats();
    sync_clock_.reset();
    MD_LOGI("Session cleared: decoder closed, surface detached and retained frame released.");
}

void VideoDecoder::close_raw() {
    close_codec_context();
}

bool VideoDecoder::drain_frames(bool is_live, uint64_t ntp_local_ns, uint64_t ntp_remote_ns,
                                const AVRational* file_tb, Clock::time_point file_start,
                                int64_t* first_pts, HANDLE stop_event, bool* cancelled) {
    bool low_latency = true;
    {
        std::lock_guard lock(settings_mutex_);
        low_latency = (settings_.low_latency != 0);
    }

    while (!cancelled || !*cancelled) {
        const auto t0 = Clock::now();
        const int rc = avcodec_receive_frame(ctx_, frame_);
        if (rc == AVERROR(EAGAIN) || rc == AVERROR_EOF) {
            return true;
        }
        if (rc < 0) {
            MD_LOGW("avcodec_receive_frame failed: %s", ffmpeg_error_string(rc).c_str());
            return false;
        }
        const double decode_ms = std::chrono::duration<double, std::milli>(Clock::now() - t0).count();

        if (frame_->width > 0 && frame_->height > 0 &&
            (frame_->width != last_reported_w_ || frame_->height != last_reported_h_)) {
            last_reported_w_ = frame_->width;
            last_reported_h_ = frame_->height;
            MD_LOGI("Video frame size changed to %dx%d (%s)",
                    frame_->width, frame_->height,
                    frame_->width >= frame_->height ? "landscape" : "portrait");
            if (callbacks_.on_size_changed) {
                callbacks_.on_size_changed(frame_->width, frame_->height);
            }
        }

        if (!is_live && file_tb && first_pts) {
            const int64_t pts = frame_->best_effort_timestamp;
            if (pts != AV_NOPTS_VALUE) {
                if (*first_pts == AV_NOPTS_VALUE) {
                    *first_pts = pts;
                }
                const auto due = file_start + std::chrono::duration<double>((pts - *first_pts) * av_q2d(*file_tb));
                const auto wait_ms = std::chrono::ceil<std::chrono::milliseconds>(due - Clock::now()).count();
                if (stop_event) {
                    const DWORD clamped = static_cast<DWORD>(std::clamp<long long>(wait_ms, 0, 60'000));
                    if (WaitForSingleObject(stop_event, clamped) == WAIT_OBJECT_0) {
                        if (cancelled) *cancelled = true;
                        av_frame_unref(frame_);
                        return true;
                    }
                } else if (wait_ms > 0) {
                    Sleep(static_cast<DWORD>(std::min<long long>(wait_ms, 60'000)));
                }
            }
        } else if (is_live) {
            const int64_t wait_us = sync_clock_.compute_video_wait_us(ntp_remote_ns, ntp_local_ns, low_latency);
            if (wait_us > 1000) {
                Sleep(static_cast<DWORD>(wait_us / 1000));
            }
        }

        bool device_lost = false;
        const bool is_hw_frame = (frame_->format == AV_PIX_FMT_D3D11);
        bool presented = renderer_.present_frame(*frame_, &device_lost);
        if (device_lost) {
            MD_LOGW("D3D11 device lost during presentation; recovering renderer.");
            if (renderer_.reset_device() && !is_hw_frame) {
                presented = renderer_.present_frame(*frame_, &device_lost);
            }
        }

        update_rate_counters(0, true, presented, decode_ms, frame_->width, frame_->height,
                             active_codec_id_, is_hw_frame);
        av_frame_unref(frame_);
    }
    return true;
}

bool VideoDecoder::decode_annexb_packet(bool is_h265, const uint8_t* data, int size,
                                        uint64_t ntp_local_ns, uint64_t ntp_remote_ns) {
    // Reject corrupted or UxPlay invalid-decryption packets (UxPlay sets byte 0 to 1 on decrypt failure).
    if (!data || size < 4 || data[0] != 0) {
        return false;
    }

    const AVCodecID desired = is_h265 ? AV_CODEC_ID_HEVC : AV_CODEC_ID_H264;
    bool force_sw = false;
    {
        std::lock_guard lock(settings_mutex_);
        force_sw = (settings_.force_software_decode != 0);
    }

    if (!ctx_ || active_codec_id_ != desired || force_sw != forced_at_open_) {
        if (!open_codec_context(desired, nullptr, !force_sw)) return false;
        forced_at_open_ = force_sw;
    }
    update_rate_counters(size, false, false, 0.0, 0, 0, desired, using_hw_);

    // A codec reopen also replaces packet_. Rebuild the padded packet on every retry.
    auto send = [&]() {
        av_packet_unref(packet_);
        if (av_new_packet(packet_, size) < 0) return AVERROR(ENOMEM);
        std::memcpy(packet_->data, data, static_cast<size_t>(size));
        packet_->pts = packet_->dts = static_cast<int64_t>(ntp_remote_ns);
        const int result = avcodec_send_packet(ctx_, packet_);
        av_packet_unref(packet_);
        return result;
    };
    int rc = send();
    if (rc < 0 && using_hw_) {
        MD_LOGW("D3D11VA packet error (%s). Retrying decoder.", ffmpeg_error_string(rc).c_str());
        if (open_codec_context(desired, nullptr, true)) rc = send();
        if (rc < 0) {
            MD_LOGW("GPU retry failed. Switching to software.");
            if (!open_codec_context(desired, nullptr, false)) return false;
            rc = send();
        }
    }
    if (rc < 0) {
        return false;
    }

    return drain_frames(true, ntp_local_ns, ntp_remote_ns, nullptr, Clock::now(), nullptr, nullptr, nullptr);
}

bool VideoDecoder::flush_raw() {
    if (!ctx_) {
        return true;
    }
    if (avcodec_send_packet(ctx_, nullptr) < 0) {
        return false;
    }
    const bool ok = drain_frames(true, 0, 0, nullptr, Clock::now(), nullptr, nullptr, nullptr);
    avcodec_flush_buffers(ctx_);
    return ok;
}

bool VideoDecoder::play_file(const char* path, HANDLE stop_event, std::string& summary_or_error) {
    if (!path || !path[0]) {
        summary_or_error = "Open file: empty path.";
        return false;
    }

    AVFormatContext* opened = nullptr;
    int rc = avformat_open_input(&opened, path, nullptr, nullptr);
    if (rc < 0) {
        summary_or_error = "Open file: " + ffmpeg_error_string(rc);
        return false;
    }
    const std::unique_ptr<AVFormatContext, decltype([](AVFormatContext* p) { avformat_close_input(&p); })> input(opened);

    rc = avformat_find_stream_info(input.get(), nullptr);
    if (rc < 0) {
        summary_or_error = "Read stream information: " + ffmpeg_error_string(rc);
        return false;
    }

    const AVCodec* codec = nullptr;
    const int stream_index = av_find_best_stream(input.get(), AVMEDIA_TYPE_VIDEO, -1, -1, &codec, 0);
    if (stream_index < 0 || !codec) {
        summary_or_error = "Find video stream: " + ffmpeg_error_string(stream_index);
        return false;
    }
    if (codec->id != AV_CODEC_ID_H264 && codec->id != AV_CODEC_ID_HEVC) {
        summary_or_error = "Use an H.264 or H.265 test file.";
        return false;
    }

    bool force_sw = false;
    {
        std::lock_guard lock(settings_mutex_);
        force_sw = (settings_.force_software_decode != 0);
    }

    reset_stats();
    sync_clock_.reset();
    if (!open_codec_context(codec->id, input->streams[stream_index]->codecpar, !force_sw)) {
        summary_or_error = "Open decoder failed.";
        return false;
    }

    const auto start = Clock::now();
    const double cpu_start = process_cpu_seconds();
    int64_t first_pts = AV_NOPTS_VALUE;
    bool cancelled = false;
    const AVRational tb = input->streams[stream_index]->time_base;

    int read_rc = 0;
    while (!cancelled && (!stop_event || WaitForSingleObject(stop_event, 0) != WAIT_OBJECT_0)) {
        read_rc = av_read_frame(input.get(), packet_);
        if (read_rc < 0) {
            break;
        }
        if (packet_->stream_index == stream_index) {
            update_rate_counters(packet_->size, false, false, 0.0, 0, 0, codec->id, using_hw_);
            rc = avcodec_send_packet(ctx_, packet_);
            if (rc < 0) {
                av_packet_unref(packet_);
                summary_or_error = "Send video packet: " + ffmpeg_error_string(rc);
                close_codec_context();
                return false;
            }
            if (!drain_frames(false, 0, 0, &tb, start, &first_pts, stop_event, &cancelled)) {
                av_packet_unref(packet_);
                summary_or_error = "Decode video frame failed.";
                close_codec_context();
                return false;
            }
        }
        av_packet_unref(packet_);
    }

    if (!cancelled && read_rc == AVERROR_EOF &&
        (!stop_event || WaitForSingleObject(stop_event, 0) != WAIT_OBJECT_0)) {
        avcodec_send_packet(ctx_, nullptr);
        drain_frames(false, 0, 0, &tb, start, &first_pts, stop_event, &cancelled);
    } else if (read_rc < 0 && read_rc != AVERROR_EOF) {
        summary_or_error = "Read packet: " + ffmpeg_error_string(read_rc);
        close_codec_context();
        return false;
    }

    const double elapsed = std::chrono::duration<double>(Clock::now() - start).count();
    const double cpu = process_cpu_seconds() - cpu_start;
    const auto st = snapshot_stats();
    const char* mode_label = st.hardware_decode ? "D3D11VA" : "Software";
    char buf[256];
    std::snprintf(buf, sizeof(buf), "%s · %dx%d · %s · %llu/%llu frames presented · %.2f s · %.2f CPU seconds",
                  codec->name, st.width, st.height, mode_label,
                  static_cast<unsigned long long>(st.frames_presented),
                  static_cast<unsigned long long>(st.frames_decoded),
                  elapsed, cpu);
    summary_or_error = buf;
    close_codec_context();
    return true;
}

} // namespace mirrordeck
