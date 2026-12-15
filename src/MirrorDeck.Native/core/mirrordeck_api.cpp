#include "../include/mirrordeck.h"
#include "../airplay/airplay_receiver.h"
#include "../audio/audio_engine.h"
#include "../common/log.h"
#include "../decode/video_decoder.h"
#include "../render/video_renderer.h"
#include "../sync/av_sync.h"

#include <winsock2.h>
#include <windows.h>

#include <cstdio>
#include <cstring>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <vector>

namespace mirrordeck {
namespace {

struct EngineState {
    std::mutex mutex;
    bool initialized = false;
    std::string device_name = "MirrorDeck";
    std::string data_dir;
    md_callbacks_t callbacks{};
    AvSyncClock sync_clock;
    VideoRenderer renderer;
    VideoDecoder decoder{renderer, sync_clock};
    AudioEngine audio{sync_clock};
    AirPlayReceiver airplay{decoder, audio, sync_clock};
    bool winsock_started = false;
};

EngineState& engine() {
    static EngineState state;
    return state;
}

} // namespace
} // namespace mirrordeck

using namespace mirrordeck;

extern "C" {

MD_API int32_t md_get_abi_version(void) {
    return MD_ABI_VERSION;
}

MD_API int32_t md_init(const char* device_name, const char* data_dir, const md_callbacks_t* cb) {
    try {
        auto& st = engine();
        std::lock_guard lock(st.mutex);
        if (st.initialized) {
            return MD_OK;
        }
        WSADATA wsa{};
        if (WSAStartup(MAKEWORD(2, 2), &wsa) == 0) {
            st.winsock_started = true;
        }
        st.device_name = (device_name && device_name[0]) ? device_name : "MirrorDeck";
        st.data_dir = (data_dir && data_dir[0]) ? data_dir : "";
        if (cb) {
            st.callbacks = *cb;
            Logger::instance().set_callback(cb->on_log, cb->ctx);
        } else {
            st.callbacks = {};
            Logger::instance().set_callback(nullptr, nullptr);
        }

        VideoDecodeCallbacks vcb{};
        vcb.on_size_changed = [](int w, int h) {
            auto& s = engine();
            if (s.callbacks.on_video_size_changed) {
                s.callbacks.on_video_size_changed(s.callbacks.ctx, w, h);
            }
        };
        st.decoder.set_callbacks(std::move(vcb));
        st.audio.set_pcm_tap([](const float* pcm, int frames) {
            engine().renderer.submit_audio(pcm, frames);
        });
        st.airplay.configure_identity(st.device_name, st.data_dir, st.callbacks);
        st.initialized = true;
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API void md_shutdown(void) {
    try {
        auto& st = engine();
        st.audio.set_pcm_tap(nullptr);
        st.airplay.stop();
        st.audio.stop();
        st.decoder.close_raw();
        st.renderer.detach_window();

        std::lock_guard lock(st.mutex);
        Logger::instance().set_callback(nullptr, nullptr);
        if (st.winsock_started) {
            WSACleanup();
            st.winsock_started = false;
        }
        st.initialized = false;
    } catch (...) {
    }
}

MD_API int32_t md_set_device_name(const char* device_name) {
    if (!device_name || !device_name[0]) return MD_ERR_INVALID_ARG;
    try {
        auto& st = engine();
        std::lock_guard lock(st.mutex);
        st.device_name = device_name;
        st.airplay.configure_identity(st.device_name, st.data_dir, st.callbacks);
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_attach_surface(void* hwnd) {
    try {
        auto& st = engine();
        if (!st.renderer.attach_window(static_cast<HWND>(hwnd))) {
            return MD_ERR_RENDER;
        }
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API void md_detach_surface(void) {
    try {
        engine().renderer.detach_window();
    } catch (...) {
    }
}

MD_API int32_t md_attach_clean_feed(void* hwnd, uint32_t bg_rgb) {
    try {
        auto& st = engine();
        if (!st.renderer.attach_clean_feed(static_cast<HWND>(hwnd), bg_rgb)) {
            return MD_ERR_RENDER;
        }
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API void md_detach_clean_feed(void) {
    try {
        engine().renderer.detach_clean_feed();
    } catch (...) {
    }
}

MD_API int32_t md_set_video_settings(const md_video_settings_t* settings) {
    if (!settings) return MD_ERR_INVALID_ARG;
    try {
        auto& st = engine();
        st.decoder.set_settings(*settings);
        st.renderer.redraw_last();
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_submit_external_texture(void* d3d11_shared_handle, int32_t width, int32_t height) {
    if (!d3d11_shared_handle || width <= 0 || height <= 0 || width > 8192 || height > 8192 ||
        static_cast<int64_t>(width) * height > 4096LL * 2304) return MD_ERR_INVALID_ARG;
    try {
        auto& st = engine();
        return st.renderer.present_shared_texture(static_cast<HANDLE>(d3d11_shared_handle), width, height)
                   ? MD_OK
                   : MD_ERR_RENDER;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_record(const wchar_t* path) {
    try { return engine().renderer.record(path) ? MD_OK : MD_ERR_IO; }
    catch (...) { return MD_ERR_INTERNAL; }
}

MD_API int32_t md_screenshot(const wchar_t* png_path) {
    if (!png_path || !png_path[0]) return MD_ERR_INVALID_ARG;
    try {
        return engine().renderer.save_screenshot(png_path) ? MD_OK : MD_ERR_IO;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_set_audio_settings(const md_audio_settings_t* settings) {
    if (!settings) return MD_ERR_INVALID_ARG;
    try {
        engine().audio.set_settings(*settings);
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_set_audio_buffer_ms(int32_t milliseconds) {
    try {
        engine().audio.set_buffer_ms(milliseconds);
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_list_audio_devices(md_audio_device_info_t* out_devices, int32_t max_count, int32_t* out_count) {
    if (!out_count || max_count < 0) return MD_ERR_INVALID_ARG;
    try {
        std::vector<md_audio_device_info_t> devices;
        if (!AudioEngine::list_devices(devices)) {
            *out_count = 0;
            return MD_ERR_AUDIO;
        }
        const int32_t total = static_cast<int32_t>(devices.size());
        *out_count = total;
        if (out_devices && max_count > 0) {
            const int32_t to_copy = std::min(total, max_count);
            for (int32_t i = 0; i < to_copy; ++i) {
                out_devices[i] = devices[static_cast<size_t>(i)];
            }
        }
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_play_file(void* hwnd, const char* path, void* stop_event,
                            const md_video_settings_t* settings, char* message, int32_t capacity) {
    if (!message || capacity < 1) return MD_ERR_INVALID_ARG;
    message[0] = '\0';
    try {
        auto& st = engine();
        if (settings) {
            st.decoder.set_settings(*settings);
        }
        if (!st.renderer.attach_window(static_cast<HWND>(hwnd))) {
            std::snprintf(message, static_cast<size_t>(capacity), "%s", st.renderer.last_error().c_str());
            return MD_ERR_RENDER;
        }
        std::string summary;
        const bool ok = st.decoder.play_file(path, static_cast<HANDLE>(stop_event), summary);
        std::snprintf(message, static_cast<size_t>(capacity), "%s", summary.c_str());
        st.renderer.detach_window();
        return ok ? MD_OK : MD_ERR_DECODE;
    } catch (const std::exception& ex) {
        std::snprintf(message, static_cast<size_t>(capacity), "%s", ex.what());
        return MD_ERR_INTERNAL;
    } catch (...) {
        std::snprintf(message, static_cast<size_t>(capacity), "Unexpected native playback error.");
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_airplay_start(const md_airplay_config_t* config) {
    if (!config) return MD_ERR_INVALID_ARG;
    try {
        auto& st = engine();
        if (!st.initialized) return MD_ERR_NOT_INITIALIZED;
        return st.airplay.start(*config) ? MD_OK : MD_ERR_NETWORK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_airplay_stop(void) {
    try {
        engine().airplay.stop();
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_airplay_is_running(void) {
    return engine().airplay.is_running() ? 1 : 0;
}

MD_API uint16_t md_airplay_get_port(void) {
    return engine().airplay.bound_port();
}

MD_API int32_t md_airplay_disconnect_client(void) {
    try {
        return engine().airplay.disconnect_client() ? MD_OK : MD_ERR_INTERNAL;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_respond_connection(const char* device_id, int32_t allow, int32_t remember) {
    if (!device_id) return MD_ERR_INVALID_ARG;
    try {
        return engine().airplay.respond_connection(device_id, allow != 0, remember != 0)
                   ? MD_OK
                   : MD_ERR_INVALID_ARG;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_set_trusted_keys(const char* const* public_keys, int32_t count) {
    if (count < 0 || (count > 0 && !public_keys)) return MD_ERR_INVALID_ARG;
    try {
        std::set<std::string> keys;
        for (int32_t i = 0; i < count; ++i) {
            if (public_keys[i] && public_keys[i][0]) {
                keys.insert(public_keys[i]);
            }
        }
        engine().airplay.set_trusted_keys(keys);
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_get_stats(md_stats_t* out_stats) {
    if (!out_stats) return MD_ERR_INVALID_ARG;
    try {
        auto& st = engine();
        *out_stats = st.decoder.snapshot_stats();
        out_stats->audio_active = st.audio.is_active() ? 1 : 0;
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_replay_begin(void* hwnd, const md_video_settings_t* settings, int32_t enable_checksum) {
    try {
        auto& st = engine();
        if (settings) {
            st.decoder.set_settings(*settings);
        }
        st.renderer.set_checksum_enabled(enable_checksum != 0);
        if (!st.renderer.attach_window(static_cast<HWND>(hwnd))) {
            return MD_ERR_RENDER;
        }
        st.decoder.reset_stats();
        st.sync_clock.reset();
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_replay_push_video(int32_t is_h265, const uint8_t* annexb_data, int32_t data_len,
                                    uint64_t ntp_local_ns, uint64_t ntp_remote_ns) {
    if (!annexb_data || data_len <= 0) return MD_ERR_INVALID_ARG;
    try {
        return engine().decoder.decode_annexb_packet(is_h265 != 0, annexb_data, data_len,
                                                     ntp_local_ns, ntp_remote_ns)
                   ? MD_OK
                   : MD_ERR_DECODE;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_replay_flush(void) {
    try {
        return engine().decoder.flush_raw() ? MD_OK : MD_ERR_DECODE;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

MD_API int32_t md_replay_end(md_stats_t* out_stats) {
    try {
        auto& st = engine();
        st.decoder.flush_raw();
        if (out_stats) {
            *out_stats = st.decoder.snapshot_stats();
        }
        st.decoder.close_raw();
        st.renderer.set_checksum_enabled(false);
        st.renderer.detach_window();
        return MD_OK;
    } catch (...) {
        return MD_ERR_INTERNAL;
    }
}

} // extern "C"
