#ifndef MIRRORDECK_H
#define MIRRORDECK_H

#include <stdint.h>
#include <stddef.h>

#ifdef _WIN32
  #ifdef MIRRORDECK_NATIVE_EXPORTS
    #define MD_API __declspec(dllexport)
  #else
    #define MD_API __declspec(dllimport)
  #endif
#else
  #define MD_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

#define MD_ABI_VERSION 1

typedef enum md_mode_e {
    MD_MODE_LOCAL_FILE = 0,
    MD_MODE_AIRPLAY    = 1,
    MD_MODE_MIRACAST   = 2
} md_mode_t;

typedef enum md_scaling_e {
    MD_SCALING_BILINEAR = 0,
    MD_SCALING_BICUBIC  = 1,
    MD_SCALING_LANCZOS  = 2
} md_scaling_t;

typedef enum md_pin_mode_e {
    MD_PIN_OFF        = 0,
    MD_PIN_FIRST_TIME = 1,
    MD_PIN_EVERY_TIME = 2,
    MD_PIN_PASSWORD   = 3
} md_pin_mode_t;

typedef enum md_log_level_e {
    MD_LOG_DEBUG = 0,
    MD_LOG_INFO  = 1,
    MD_LOG_WARN  = 2,
    MD_LOG_ERROR = 3
} md_log_level_t;

typedef enum md_codec_e {
    MD_CODEC_UNKNOWN = 0,
    MD_CODEC_H264    = 1,
    MD_CODEC_H265    = 2,
    MD_CODEC_BGRA    = 3
} md_codec_t;

typedef enum md_discovery_backend_e {
    MD_DISCOVERY_NONE          = 0,
    MD_DISCOVERY_BONJOUR       = 1,
    MD_DISCOVERY_WINDOWS_DNSSD = 2
} md_discovery_backend_t;

typedef enum md_error_e {
    MD_OK                  = 0,
    MD_ERR_INVALID_ARG     = 1,
    MD_ERR_NOT_INITIALIZED = 2,
    MD_ERR_ALREADY_RUNNING = 3,
    MD_ERR_INTERNAL        = 4,
    MD_ERR_DECODE          = 5,
    MD_ERR_RENDER          = 6,
    MD_ERR_AUDIO           = 7,
    MD_ERR_NETWORK         = 8,
    MD_ERR_DISCOVERY       = 9,
    MD_ERR_IO              = 10,
    MD_ERR_TIMEOUT         = 11
} md_error_t;

typedef struct md_video_settings_s {
    int32_t max_width;            // Advertised AirPlay width (e.g. 1920, 3840)
    int32_t max_height;           // Advertised AirPlay height (e.g. 1080, 2160)
    int32_t max_fps;              // Advertised AirPlay max FPS (30 or 60)
    int32_t allow_h265;           // 1 = advertise H.265 (bit 42), 0 = H.264 only
    int32_t low_latency;          // 1 = present ASAP, 0 = smooth jitter buffer + vsync
    int32_t scaling;              // md_scaling_t: 0 bilinear, 1 bicubic, 2 lanczos
    int32_t force_software_decode;// 1 = force CPU decode, 0 = D3D11VA with SW fallback
    int32_t rotation_degrees;     // 0, 90, 180, 270
    int32_t fill_mode;            // 0 Fit, 1 Fill, 2 Stretch
    int32_t zoom_percent;         // 50..400, zero selects 100%
} md_video_settings_t;

typedef struct md_audio_settings_s {
    int32_t enabled;              // 1 = enable audio playback
    int32_t muted;                // 1 = mute output
    float   volume;               // 0.0 to 1.0
    char    device_id[256];       // UTF-8 WASAPI endpoint ID, empty = system default
    float balance;               // -1 left to +1 right
    int32_t mono;
} md_audio_settings_t;

typedef struct md_airplay_config_s {
    md_video_settings_t video;
    int32_t pin_mode;             // md_pin_mode_t
    int32_t allow_audio_only;     // 1 = accept audio-only AirPlay
    int32_t allow_mirroring;      // 1 = advertise and accept screen mirroring
    int32_t require_approval;     // 1 = ask before admitting untrusted clients (or every time)
    int32_t ask_every_time;       // 1 = require approval even for trusted clients
    int32_t loopback_only;        // 1 = bind 127.0.0.1 and suppress LAN mDNS (test mode)
    int32_t suppress_discovery;   // 1 = do not register DNS-SD records
    uint16_t raop_port;           // Default 7000 (0 = ephemeral)
    uint16_t mirror_port;         // Default 7100 (0 = ephemeral)
    uint16_t udp_ports[3];        // Default {6000, 6001, 7011} (0 = ephemeral)
    char     bind_ipv4[64];       // Optional explicit LAN IPv4 bind address; empty = LAN-filtered bind
    int32_t  prefer_windows_dnssd;// 1 = force Windows DNS-SD API instead of Bonjour (for testing)
    char     password[64];        // UTF-8 fixed access password when pin_mode == MD_PIN_PASSWORD
} md_airplay_config_t;

typedef struct md_stats_s {
    int32_t  width;
    int32_t  height;
    int32_t  codec;               // md_codec_t
    int32_t  hardware_decode;     // 1 = D3D11VA, 0 = software
    int32_t  audio_active;        // 1 = audio playing
    double   fps_received;
    double   fps_displayed;
    double   bitrate_kbps;
    double   decode_time_ms;
    double   estimated_latency_ms;
    uint64_t frames_decoded;
    uint64_t frames_presented;
    uint64_t frames_dropped;
    uint64_t bytes_received;
    uint64_t last_frame_checksum; // FNV-1a checksum when checksum mode is enabled
} md_stats_t;

typedef struct md_audio_device_info_s {
    char    id[256];
    char    name[256];
    int32_t is_default;
} md_audio_device_info_t;

typedef struct md_callbacks_s {
    void (*on_connection_request)(void* ctx, const char* device_id, const char* model,
                                  const char* name, int32_t mode);
    void (*on_show_pin)(void* ctx, const char* pin);
    void (*on_client_registered)(void* ctx, const char* device_id, const char* public_key,
                                 const char* name);
    void (*on_session_started)(void* ctx, const char* device_id, const char* name, int32_t mode);
    void (*on_video_size_changed)(void* ctx, int32_t width, int32_t height);
    void (*on_session_ended)(void* ctx, const char* device_id, int32_t reason_code);
    void (*on_discovery_status)(void* ctx, int32_t backend, int32_t active, uint16_t port,
                                const char* detail);
    void (*on_log)(void* ctx, int32_t level, const char* message);
    void* ctx;
} md_callbacks_t;

// Lifecycle
MD_API int32_t md_get_abi_version(void);
MD_API int32_t md_init(const char* device_name, const char* data_dir, const md_callbacks_t* cb);
MD_API void    md_shutdown(void);
MD_API int32_t md_set_device_name(const char* device_name);

// Video surface and presentation
MD_API int32_t md_attach_surface(void* hwnd);
MD_API void    md_detach_surface(void);
MD_API int32_t md_attach_clean_feed(void* hwnd, uint32_t bg_rgb);
MD_API void    md_detach_clean_feed(void);
MD_API int32_t md_set_video_settings(const md_video_settings_t* settings);
MD_API int32_t md_submit_external_texture(void* d3d11_shared_handle, int32_t width, int32_t height);
MD_API int32_t md_record(const wchar_t* path);
MD_API int32_t md_screenshot(const wchar_t* png_path);

// Audio control
MD_API int32_t md_set_audio_settings(const md_audio_settings_t* settings);
MD_API int32_t md_set_audio_buffer_ms(int32_t milliseconds);
MD_API int32_t md_list_audio_devices(md_audio_device_info_t* out_devices, int32_t max_count, int32_t* out_count);

// Local file playback through the production decoder + renderer pipeline
MD_API int32_t md_play_file(void* hwnd, const char* path, void* stop_event,
                            const md_video_settings_t* settings, char* message, int32_t capacity);

// AirPlay receiver
MD_API int32_t md_airplay_start(const md_airplay_config_t* config);
MD_API int32_t md_airplay_stop(void);
MD_API int32_t md_airplay_is_running(void);
MD_API uint16_t md_airplay_get_port(void);
MD_API int32_t md_airplay_disconnect_client(void);
MD_API int32_t md_respond_connection(const char* device_id, int32_t allow, int32_t remember);
MD_API int32_t md_set_trusted_keys(const char* const* public_keys, int32_t count);

// Stats & diagnostics
MD_API int32_t md_get_stats(md_stats_t* out_stats);

// Test / replay hooks (used by native automated tests to verify recorded AirPlay packet ingestion
// and mid-stream size changes without requiring a physical iOS device)
MD_API int32_t md_replay_begin(void* hwnd, const md_video_settings_t* settings, int32_t enable_checksum);
MD_API int32_t md_replay_push_video(int32_t is_h265, const uint8_t* annexb_data, int32_t data_len,
                                    uint64_t ntp_local_ns, uint64_t ntp_remote_ns);
MD_API int32_t md_replay_flush(void);
MD_API int32_t md_replay_end(md_stats_t* out_stats);

#ifdef __cplusplus
}
#endif

#endif // MIRRORDECK_H
