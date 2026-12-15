#include "airplay_receiver.h"
#include "socket_guard.h"
#include "../common/log.h"

#include <winsock2.h>
#include <windows.h>
#include <bcrypt.h>

extern "C" {
#include "dnssd.h"
#include "raop.h"
#include "utils.h"
}

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <vector>

namespace mirrordeck {
namespace {

void cb_video_process(void* cls, raop_ntp_t*, video_decode_struct* data) {
    if (!cls || !data) return;
    static_cast<AirPlayReceiver*>(cls)->handle_video_packet(
        data->is_h265, data->nal_count, data->data, data->data_len,
        data->ntp_time_local, data->ntp_time_remote);
}

void cb_audio_process(void* cls, raop_ntp_t*, audio_decode_struct* data) {
    if (!cls || !data) return;
    static_cast<AirPlayReceiver*>(cls)->handle_audio_packet(
        data->ct, data->data, data->data_len,
        data->ntp_time_local, data->ntp_time_remote, data->rtp_time, data->seqnum);
}

int cb_video_set_codec_and_size(void* cls, video_codec_t codec,
                                unsigned short width_source, unsigned short height_source,
                                unsigned short x_offset, unsigned short y_offset,
                                unsigned short width, unsigned short height) {
    if (!cls) return -1;
    return static_cast<AirPlayReceiver*>(cls)->handle_video_codec_and_size(
        static_cast<int>(codec), width_source, height_source, x_offset, y_offset, width, height);
}

void cb_video_pause(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_video_pause();
}

void cb_video_resume(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_video_resume();
}

void cb_video_flush(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_video_flush();
}

void cb_audio_flush(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_audio_flush();
}

double cb_audio_set_client_volume(void*) {
    return 0.0; // Initial AirPlay client volume in dB (0 dB = unity)
}

void cb_audio_set_volume(void* cls, float volume) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_audio_volume(volume);
}

void cb_conn_init(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_conn_init();
}

void cb_conn_destroy(void* cls) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_conn_destroy();
}

void cb_conn_reset(void* cls, int reason) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_conn_reset(reason);
}

void cb_conn_feedback(void*) {
    // 2-second AirPlay RTSP POST /feedback heartbeat — called without NULL check by UxPlay!
}

void cb_audio_get_format(void*, unsigned char*, unsigned short*, bool*, bool*, uint64_t*) {}
void cb_audio_set_metadata(void*, const void*, int) {}
void cb_audio_set_coverart(void*, const void*, int) {}
void cb_audio_stop_coverart(void*) {}
void cb_audio_remote_control_id(void*, const char*, const char*) {}
void cb_audio_set_progress(void*, uint32_t*, uint32_t*, uint32_t*) {}
void cb_export_dacp(void*, const char*, const char*) {}
void cb_on_video_play(void*, const char*, const float) {}
void cb_on_video_scrub(void*, const float) {}
void cb_on_video_rate(void*, const float) {}
void cb_on_video_stop(void*) {}
void cb_on_video_acquire_playback_info(void*, playback_info_t*) {}
float cb_on_video_playlist_remove(void*) { return 0.0f; }

void cb_mirror_video_running(void* cls, bool is_running) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_mirror_video_running(is_running);
}

void cb_video_reset(void* cls, reset_type_t reset_type) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_video_reset(static_cast<int>(reset_type));
}

void cb_report_client_request(void* cls, char* deviceid, char* model, char* name, bool* admit) {
    if (!cls || !admit) return;
    static_cast<AirPlayReceiver*>(cls)->handle_client_request(deviceid, model, name, admit);
}

void cb_display_pin(void* cls, char* pin) {
    if (cls && pin) static_cast<AirPlayReceiver*>(cls)->handle_display_pin(pin);
}

void cb_register_client(void* cls, const char* device_id, const char* pk_str, const char* name) {
    if (cls) static_cast<AirPlayReceiver*>(cls)->handle_register_client(device_id, pk_str, name);
}

bool cb_check_register(void* cls, const char* pk_str) {
    if (!cls) return false;
    return static_cast<AirPlayReceiver*>(cls)->handle_check_register(pk_str);
}

void cb_raop_log(void*, int level, const char* msg) {
    if (!msg) return;
    if (std::strstr(msg, "timeout_limit")) {
        MD_LOGW("AirPlay control connection timed out after inactivity.");
        return;
    }
    // Never send raw pairing material to the UI or its diagnostic log.
    if (std::strstr(msg, "PIN") || std::strstr(msg, "pin") || std::strstr(msg, "password")) return;
    md_log_level_t mapped = MD_LOG_DEBUG;
    if (level <= 3) mapped = MD_LOG_ERROR;
    else if (level <= 4) mapped = MD_LOG_WARN;
    else if (level <= 6) mapped = MD_LOG_INFO;
    Logger::instance().logf(mapped, "[UxPlay] %s", msg);
}

} // namespace

AirPlayReceiver::AirPlayReceiver(VideoDecoder& decoder, AudioEngine& audio, AvSyncClock& sync_clock)
    : decoder_(decoder), audio_(audio), sync_clock_(sync_clock) {}

AirPlayReceiver::~AirPlayReceiver() {
    stop();
}

void AirPlayReceiver::configure_identity(const std::string& device_name, const std::string& data_dir,
                                         const md_callbacks_t& callbacks) {
    std::lock_guard lock(state_mutex_);
    if (!device_name.empty()) {
        device_name_ = device_name;
    }
    data_dir_ = data_dir;
    callbacks_ = callbacks;
}

void AirPlayReceiver::set_trusted_keys(const std::set<std::string>& keys) {
    std::lock_guard lock(state_mutex_);
    trusted_keys_ = keys;
}

bool AirPlayReceiver::load_or_create_hw_addr(uint8_t out_mac[6], std::string& out_device_id) {
    std::filesystem::path id_path;
    if (!data_dir_.empty()) {
        std::error_code ec;
        std::filesystem::create_directories(data_dir_, ec);
        id_path = std::filesystem::path(data_dir_) / "device_id.txt";
        if (std::filesystem::exists(id_path, ec)) {
            std::ifstream in(id_path);
            std::string line;
            if (std::getline(in, line)) {
                unsigned int b[6]{};
                if (std::sscanf(line.c_str(), "%02X:%02X:%02X:%02X:%02X:%02X",
                                &b[0], &b[1], &b[2], &b[3], &b[4], &b[5]) == 6) {
                    for (int i = 0; i < 6; ++i) out_mac[i] = static_cast<uint8_t>(b[i]);
                    out_device_id = line;
                    return true;
                }
            }
        }
    }

    // Generate cryptographically random locally-administered unicast MAC address
    if (BCryptGenRandom(nullptr, out_mac, 6, BCRYPT_USE_SYSTEM_PREFERRED_RNG) != 0) {
        out_mac[0] = 0x02; out_mac[1] = 0x4D; out_mac[2] = 0x44;
        out_mac[3] = 0x10; out_mac[4] = 0x20; out_mac[5] = 0x30;
    } else {
        out_mac[0] = static_cast<uint8_t>((out_mac[0] | 0x02) & 0xFE);
    }

    char formatted[32]{};
    std::snprintf(formatted, sizeof(formatted), "%02X:%02X:%02X:%02X:%02X:%02X",
                  out_mac[0], out_mac[1], out_mac[2], out_mac[3], out_mac[4], out_mac[5]);
    out_device_id = formatted;

    if (!id_path.empty()) {
        std::ofstream out(id_path, std::ios::trunc);
        if (out) {
            out << out_device_id << "\n";
        }
    }
    return true;
}

bool AirPlayReceiver::start(const md_airplay_config_t& config) {
    stop();
    if (!config.allow_mirroring && !config.allow_audio_only) {
        MD_LOGW("AirPlay start skipped: both mirroring and audio-only are disabled.");
        return false;
    }

    std::string device_name;
    std::string data_dir;
    {
        std::lock_guard lock(state_mutex_);
        config_ = config;
        allow_mirroring_.store(config.allow_mirroring != 0, std::memory_order_release);
        char pw_buf[65]{};
        std::memcpy(pw_buf, config.password, 64);
        access_password_ = pw_buf;
        device_name = device_name_;
        data_dir = data_dir_;
    }

    SocketBindPolicy policy{};
    policy.loopback_only = (config.loopback_only != 0);
    policy.explicit_ipv4 = config.bind_ipv4;
    set_socket_bind_policy(policy);

    uint8_t mac[6]{};
    std::string device_id;
    load_or_create_hw_addr(mac, device_id);

    std::string keyfile;
    if (!data_dir.empty() && !config.loopback_only) {
        keyfile = (std::filesystem::path(data_dir) / "airplay.key").string();
    }

    raop_callbacks_t cbs{};
    cbs.cls = this;
    cbs.audio_process = cb_audio_process;
    cbs.video_process = cb_video_process;
    cbs.video_pause = cb_video_pause;
    cbs.video_resume = cb_video_resume;
    cbs.video_flush = cb_video_flush;
    cbs.audio_flush = cb_audio_flush;
    cbs.video_reset = cb_video_reset;
    cbs.video_set_codec_and_size = cb_video_set_codec_and_size;
    cbs.audio_set_client_volume = cb_audio_set_client_volume;
    cbs.audio_set_volume = cb_audio_set_volume;
    cbs.conn_init = cb_conn_init;
    cbs.conn_destroy = cb_conn_destroy;
    cbs.conn_reset = cb_conn_reset;
    cbs.conn_feedback = cb_conn_feedback;
    cbs.mirror_video_running = cb_mirror_video_running;
    cbs.audio_get_format = cb_audio_get_format;
    cbs.audio_set_metadata = cb_audio_set_metadata;
    cbs.audio_set_coverart = cb_audio_set_coverart;
    cbs.audio_stop_coverart_rendering = cb_audio_stop_coverart;
    cbs.audio_remote_control_id = cb_audio_remote_control_id;
    cbs.audio_set_progress = cb_audio_set_progress;
    cbs.export_dacp = cb_export_dacp;
    cbs.on_video_play = cb_on_video_play;
    cbs.on_video_scrub = cb_on_video_scrub;
    cbs.on_video_rate = cb_on_video_rate;
    cbs.on_video_stop = cb_on_video_stop;
    cbs.on_video_acquire_playback_info = cb_on_video_acquire_playback_info;
    cbs.on_video_playlist_remove = cb_on_video_playlist_remove;
    cbs.report_client_request = cb_report_client_request;
    const bool use_password = (config.pin_mode == MD_PIN_PASSWORD && !access_password_.empty());
    // UxPlay distinguishes a random per-session password from a fixed password and first-time pairing.
    if (config.pin_mode == MD_PIN_EVERY_TIME) {
        cbs.passwd = [](void*, int* length) -> const char* { *length = -1; return nullptr; };
    } else if (use_password) {
        cbs.passwd = [](void* cls, int* length) -> const char* {
            return static_cast<AirPlayReceiver*>(cls)->handle_password(length);
        };
    }
    cbs.display_pin = cb_display_pin;
    cbs.register_client = cb_register_client;
    cbs.check_register = cb_check_register;

    // CRITICAL on Windows: UxPlay's raop_ntp.c divides by g_system_qpc_frequency on the
    // first NTP timing packet. Calling ntp_global_init() initializes QPC frequency so it
    // never triggers STATUS_INTEGER_DIVIDE_BY_ZERO (0xC0000094).
    ntp_global_init();

    raop_ = raop_init(&cbs);
    if (!raop_) {
        MD_LOGE("UxPlay raop_init failed.");
        return false;
    }
    raop_set_log_callback(raop_, cb_raop_log, nullptr);
    raop_set_log_level(raop_, 6); // LOGGER_INFO

    // nohold = 0 (UxPlay default) so secondary AirPlay /info probes never kick the active mirror session.
    if (raop_init2(raop_, 0, device_id.c_str(), keyfile.c_str()) != 0) {
        MD_LOGE("UxPlay raop_init2 failed.");
        raop_destroy(raop_);
        raop_ = nullptr;
        return false;
    }

    unsigned char pin_pw = 0;
    if (use_password) pin_pw = 2;
    else if (config.pin_mode == MD_PIN_EVERY_TIME) pin_pw = 3;
    else if (config.pin_mode == MD_PIN_FIRST_TIME || config.pin_mode == MD_PIN_PASSWORD) pin_pw = 1;

    int dnssd_err = 0;
    dnssd_ = dnssd_init(device_name.c_str(), static_cast<int>(device_name.size()),
                        reinterpret_cast<const char*>(mac), sizeof(mac), pin_pw, &dnssd_err);
    if (!dnssd_) {
        MD_LOGE("UxPlay dnssd_init failed (err=%d).", dnssd_err);
        raop_destroy(raop_);
        raop_ = nullptr;
        return false;
    }

    // Configure AirPlay feature bits consistently between TXT records and /info
    dnssd_set_airplay_features(dnssd_, 0, 0);  // HLS video off in v1
    dnssd_set_airplay_features(dnssd_, 4, 0);
    dnssd_set_airplay_features(dnssd_, 7, config.allow_mirroring ? 1 : 0);  // Screen mirroring
    dnssd_set_airplay_features(dnssd_, 9, 1);  // Audio
    dnssd_set_airplay_features(dnssd_, 12, 1); // FairPlay
    dnssd_set_airplay_features(dnssd_, 14, 1);
    dnssd_set_airplay_features(dnssd_, 22, 1);
    dnssd_set_airplay_features(dnssd_, 27, 1); // Legacy pairing
    dnssd_set_airplay_features(dnssd_, 30, 1); // RAOP
    dnssd_set_airplay_features(dnssd_, 42, (config.allow_mirroring && config.video.allow_h265) ? 1 : 0); // H.265 / 4K

    raop_set_dnssd(raop_, dnssd_);

    const int width = std::clamp(config.video.max_width > 0 ? config.video.max_width : 1920, 640, 3840);
    const int height = std::clamp(config.video.max_height > 0 ? config.video.max_height : 1080, 480, 2160);
    const int fps = std::clamp(config.video.max_fps > 0 ? config.video.max_fps : 60, 15, 60);
    raop_set_plist(raop_, "width", width);
    raop_set_plist(raop_, "height", height);
    raop_set_plist(raop_, "refreshRate", fps);
    raop_set_plist(raop_, "maxFPS", fps);
    if (pin_pw == 1) {
        raop_set_plist(raop_, "pin", 0);
    }

    unsigned short raop_port = config.loopback_only ? 0 : config.raop_port;
    if (!config.loopback_only) {
        unsigned short tcp_ports[2] = { config.mirror_port, raop_port };
        unsigned short udp_ports[3] = { config.udp_ports[0], config.udp_ports[1], config.udp_ports[2] };
        if (tcp_ports[0] != 0 || tcp_ports[1] != 0) {
            raop_set_tcp_ports(raop_, tcp_ports);
        }
        if (udp_ports[0] != 0 || udp_ports[1] != 0 || udp_ports[2] != 0) {
            raop_set_udp_ports(raop_, udp_ports);
        }
    }

    if (raop_start_httpd(raop_, &raop_port) != 1 || raop_port == 0) {
        MD_LOGE("UxPlay raop_start_httpd failed on port %u.", raop_port);
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
        raop_destroy(raop_);
        raop_ = nullptr;
        return false;
    }
    raop_set_port(raop_, raop_port);
    bound_port_.store(raop_port, std::memory_order_release);

    // Populate UxPlay TXT buffers (internal mdnsd multicast is suppressed by socket_guard.cpp)
    if (dnssd_register_airplay(dnssd_, raop_port) != 0 ||
        dnssd_register_raop(dnssd_, raop_port) != 0) {
        MD_LOGE("Failed to generate UxPlay AirPlay/RAOP TXT payloads.");
        raop_stop_httpd(raop_);
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
        raop_destroy(raop_);
        raop_ = nullptr;
        return false;
    }

    decoder_.set_settings(config.video);
    decoder_.reset_stats();
    sync_clock_.reset();
    video_queue_.reset();
    audio_queue_.reset();
    video_seq_.store(0, std::memory_order_release);
    running_.store(true, std::memory_order_release);

    audio_.start();
    video_worker_ = std::thread(&AirPlayReceiver::video_worker_main, this);
    audio_worker_ = std::thread(&AirPlayReceiver::audio_worker_main, this);

    // Publish real _airplay._tcp and _raop._tcp DNS-SD records unless suppressed (loopback/unit tests)
    if (!config.loopback_only && !config.suppress_discovery) {
        int ap_len = 0;
        int raop_len = 0;
        const char* ap_txt = dnssd_get_airplay_txt(dnssd_, &ap_len);
        const char* raop_txt = dnssd_get_raop_txt(dnssd_, &raop_len);

        char hex_hw[16]{};
        std::snprintf(hex_hw, sizeof(hex_hw), "%02X%02X%02X%02X%02X%02X",
                      mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);

        AirPlayServiceRecords recs{};
        recs.airplay_name = device_name;
        recs.raop_name = std::string(hex_hw) + "@" + device_name;
        recs.airplay_port = raop_port;
        recs.raop_port = raop_port;
        if (ap_txt && ap_len > 0) {
            recs.airplay_txt.assign(reinterpret_cast<const uint8_t*>(ap_txt),
                                    reinterpret_cast<const uint8_t*>(ap_txt) + ap_len);
        }
        if (raop_txt && raop_len > 0) {
            recs.raop_txt.assign(reinterpret_cast<const uint8_t*>(raop_txt),
                                 reinterpret_cast<const uint8_t*>(raop_txt) + raop_len);
        }

        publisher_.start(recs, config.prefer_windows_dnssd != 0,
            [this](md_discovery_backend_t backend, bool active, uint16_t port, const std::string& detail) {
                md_callbacks_t cb{};
                {
                    std::lock_guard lock(state_mutex_);
                    cb = callbacks_;
                }
                if (cb.on_discovery_status) {
                    cb.on_discovery_status(cb.ctx, static_cast<int32_t>(backend), active ? 1 : 0, port, detail.c_str());
                }
            });
    }

    MD_LOGI("AirPlay receiver listening on port %u (%dx%d@%dfps, H.265=%d, PIN=%d).",
            raop_port, width, height, fps, config.video.allow_h265, config.pin_mode);
    return true;
}

void AirPlayReceiver::stop() {
    if (!running_.exchange(false, std::memory_order_acq_rel) && !raop_) {
        return;
    }

    // Wake any blocked approval wait immediately
    {
        std::lock_guard lock(approval_mutex_);
        for (auto& [_, entry] : pending_approvals_) {
            entry.decided = true;
            entry.allowed = false;
        }
        approval_cv_.notify_all();
    }

    publisher_.stop();

    if (raop_) {
        raop_remove_known_connections(raop_);
        raop_stop_httpd(raop_);
    }

    video_queue_.stop();
    audio_queue_.stop();
    if (video_worker_.joinable()) video_worker_.join();
    if (audio_worker_.joinable()) audio_worker_.join();
    audio_.stop();
    clear_session();

    if (dnssd_) {
        dnssd_unregister(dnssd_);
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
    }
    if (raop_) {
        raop_destroy(raop_);
        raop_ = nullptr;
    }

    bound_port_.store(0, std::memory_order_release);
    session_active_.store(false, std::memory_order_release);
    mirror_running_.store(false, std::memory_order_release);
    open_connections_.store(0, std::memory_order_release);
    MD_LOGI("AirPlay receiver stopped.");
}

void AirPlayReceiver::clear_session() {
    std::scoped_lock lock(video_gate_, audio_gate_);
    ++generation_;
    video_queue_.clear();
    audio_queue_.clear();
    video_seq_ = 0;
    decoder_.end_session();
    audio_.flush();
    audio_.set_airplay_client_volume_db(0.0f);
}

bool AirPlayReceiver::disconnect_client() {
    if (!raop_) return false;
    raop_remove_known_connections(raop_);
    session_active_ = false;
    clear_session();
    return true;
}

bool AirPlayReceiver::respond_connection(const std::string& device_id, bool allow, bool remember) {
    std::lock_guard lock(approval_mutex_);
    auto it = pending_approvals_.find(device_id);
    if (it == pending_approvals_.end()) {
        return false;
    }
    it->second.decided = true;
    it->second.allowed = allow;
    it->second.remember = remember;
    approval_cv_.notify_all();
    return true;
}

void AirPlayReceiver::handle_video_packet(bool is_h265, int nal_count, const uint8_t* data, int data_len,
                                          uint64_t ntp_local, uint64_t ntp_remote) {
    const auto generation = generation_.load();
    if (!session_active_ || !running_ || !data || data_len < 4 || data_len > 24 * 1024 * 1024) {
        return;
    }
    // UxPlay sets data[0] = 1 when decryption or NALU framing failed.
    if (data[0] != 0) {
        MD_LOGD("Dropping invalid/corrupted AirPlay video packet (len=%d).", data_len);
        return;
    }

    if (!allow_mirroring_.load(std::memory_order_acquire) || !session_active_ || !running_ || !data || data_len <= 0) {
        return;
    }
    const uint64_t seq = video_seq_.fetch_add(1, std::memory_order_relaxed);
    if (seq == 0) {
        MD_LOGI("Received first AirPlay video packet (is_h265=%d, len=%d, nals=%d).",
                is_h265 ? 1 : 0, data_len, nal_count);
    }

    VideoPacket pkt;
    pkt.generation = generation;
    pkt.is_h265 = is_h265;
    pkt.nal_count = nal_count;
    pkt.ntp_local_ns = AvSyncClock::now_ns();
    pkt.ntp_remote_ns = ntp_remote;
    pkt.sequence = seq;
    pkt.data.assign(data, data + data_len);
    video_queue_.push(std::move(pkt));
}

void AirPlayReceiver::handle_audio_packet(uint8_t ct, const uint8_t* data, int data_len,
                                          uint64_t ntp_local, uint64_t ntp_remote,
                                          uint32_t rtp_time, uint16_t seqnum) {
    const auto generation = generation_.load();
    if (!session_active_ || !running_ || !data || data_len <= 0 || data_len > 1024 * 1024 ||
        (!config_.allow_audio_only && !mirror_running_ && video_seq_ == 0)) {
        return;
    }
    AudioPacket pkt;
    pkt.generation = generation;
    pkt.compression_type = ct;
    pkt.ntp_local_ns = ntp_local ? ntp_local : AvSyncClock::now_ns();
    pkt.ntp_remote_ns = ntp_remote;
    pkt.rtp_time = rtp_time;
    pkt.seqnum = seqnum;
    pkt.data.assign(data, data + data_len);
    audio_queue_.push(std::move(pkt));
}

int AirPlayReceiver::handle_video_codec_and_size(int codec, uint16_t width_src, uint16_t height_src,
                                                 uint16_t, uint16_t, uint16_t width, uint16_t height) {
    if (width_src > 8192 || height_src > 8192 || width > 8192 || height > 8192 ||
        static_cast<uint64_t>(width_src) * height_src > 4096ULL * 2304) return -1;
    MD_LOGI("AirPlay video stream format: codec=%d src=%ux%u disp=%ux%u",
            codec, width_src, height_src, width, height);
    VideoPacket marker;
    marker.generation = generation_.load();
    marker.is_h265 = (codec == VIDEO_CODEC_H265);
    marker.is_codec_reset = true;
    video_queue_.push(std::move(marker));
    return 0;
}

void AirPlayReceiver::handle_video_pause() {
    MD_LOGD("AirPlay video stream paused by sender.");
}

void AirPlayReceiver::handle_video_resume() {
    MD_LOGD("AirPlay video stream resumed by sender.");
}

void AirPlayReceiver::handle_video_flush() {
    video_queue_.clear();
    VideoPacket marker;
    marker.generation = generation_.load();
    marker.is_flush = true;
    video_queue_.push(std::move(marker));
}

void AirPlayReceiver::handle_video_reset(int reset_type) {
    MD_LOGI("AirPlay video_reset received (type=%d).", reset_type);
    if (reset_type == RESET_TYPE_RTP_SHUTDOWN) {
        // Sender (iPhone/iPad/Mac) stopped Screen Mirroring via TEARDOWN
        mirror_running_.store(false, std::memory_order_release);
        const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
        clear_session();
        std::string dev_id;
        md_callbacks_t cb{};
        {
            std::lock_guard lock(state_mutex_);
            dev_id = active_device_id_;
            active_device_id_.clear();
            active_device_name_.clear();
            cb = callbacks_;
        }
        if (was_active && cb.on_session_ended) {
            cb.on_session_ended(cb.ctx, dev_id.c_str(), 0);
        }
        MD_LOGI("AirPlay mirroring ended cleanly by sender (TEARDOWN).");
    } else {
        handle_video_flush();
    }
}

void AirPlayReceiver::handle_audio_flush() {
    audio_queue_.clear();
    AudioPacket marker;
    marker.generation = generation_.load();
    marker.is_flush = true;
    audio_queue_.push(std::move(marker));
}

void AirPlayReceiver::handle_audio_volume(float volume_db) {
    audio_.set_airplay_client_volume_db(volume_db);
}

void AirPlayReceiver::handle_conn_init() {
    const int count = open_connections_.fetch_add(1, std::memory_order_acq_rel) + 1;
    if (count == 1) {
        sync_clock_.reset();
    }
    MD_LOGI("AirPlay TCP connection opened (active connections: %d).", count);
}

void AirPlayReceiver::handle_mirror_video_running(bool is_running) {
    const bool prev = mirror_running_.exchange(is_running, std::memory_order_acq_rel);
    MD_LOGI("AirPlay mirror video running: %s (open connections: %d).",
            is_running ? "true" : "false", open_connections_.load(std::memory_order_acquire));
    if (prev && !is_running) {
        // Mirroring TCP stream actually stopped (user tapped Stop Mirroring or stream ended).
        const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
        clear_session();
        std::string dev_id;
        md_callbacks_t cb{};
        {
            std::lock_guard lock(state_mutex_);
            dev_id = active_device_id_;
            active_device_id_.clear();
            active_device_name_.clear();
            cb = callbacks_;
        }
        if (was_active && cb.on_session_ended) {
            cb.on_session_ended(cb.ctx, dev_id.c_str(), 0);
        }
    }
}

void AirPlayReceiver::handle_conn_destroy() {
    int remaining = open_connections_.fetch_sub(1, std::memory_order_acq_rel) - 1;
    if (remaining < 0) {
        open_connections_.store(0, std::memory_order_release);
        remaining = 0;
    }
    MD_LOGI("AirPlay TCP connection closed (remaining connections: %d, mirror_running: %d).",
            remaining, mirror_running_.load(std::memory_order_acquire) ? 1 : 0);

    // Secondary AirPlay control / /info connections frequently close when the user exits
    // Control Center on iPhone/iPad while Screen Mirroring is still active. Do NOT terminate
    // the active mirroring session while mirroring or another RAOP connection is still open!
    if (remaining > 0 || mirror_running_.load(std::memory_order_acquire)) {
        return;
    }

    const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
    clear_session();
    std::string dev_id;
    md_callbacks_t cb{};
    {
        std::lock_guard lock(state_mutex_);
        dev_id = active_device_id_;
        active_device_id_.clear();
        active_device_name_.clear();
        cb = callbacks_;
    }
    if (was_active && cb.on_session_ended) {
        cb.on_session_ended(cb.ctx, dev_id.c_str(), 0);
    }
    MD_LOGI("AirPlay client session ended.");
}

void AirPlayReceiver::handle_conn_reset(int reason) {
    MD_LOGI("AirPlay connection reset (reason=%d).", reason);
    mirror_running_.store(false, std::memory_order_release);
    const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
    clear_session();
    std::string dev_id;
    md_callbacks_t cb{};
    {
        std::lock_guard lock(state_mutex_);
        dev_id = active_device_id_;
        active_device_id_.clear();
        active_device_name_.clear();
        cb = callbacks_;
    }
    if (was_active && cb.on_session_ended) {
        cb.on_session_ended(cb.ctx, dev_id.c_str(), reason);
    }
}

bool AirPlayReceiver::handle_check_register(const char* pk_str) {
    if (!pk_str) return false;
    std::lock_guard lock(state_mutex_);
    if (config_.ask_every_time) {
        return false;
    }
    return trusted_keys_.find(pk_str) != trusted_keys_.end();
}

const char* AirPlayReceiver::handle_password(int* length) const {
    if (length) *length = static_cast<int>(access_password_.size());
    return access_password_.empty() ? nullptr : access_password_.c_str();
}

void AirPlayReceiver::handle_display_pin(const char* pin) {
    md_callbacks_t cb{};
    {
        std::lock_guard lock(state_mutex_);
        cb = callbacks_;
    }
    MD_LOGI("AirPlay PIN requested by sender.");
    if (cb.on_show_pin) {
        cb.on_show_pin(cb.ctx, pin);
    }
}

void AirPlayReceiver::handle_client_request(const char* device_id, const char* model,
                                            const char* name, bool* admit) {
    if (!admit) return;
    *admit = false;
    auto valid = [](const char* text) {
        return !text || (std::strlen(text) <= 192 && !std::strpbrk(text, "\r\n\t"));
    };
    if (!device_id || !*device_id || !valid(device_id) || !valid(model) || !valid(name)) return;
    const std::string id = device_id;
    const std::string mdl = model ? model : "Apple Device";
    const std::string nm = name ? name : mdl;

    md_callbacks_t cb{};
    {
        std::lock_guard lock(state_mutex_);
        cb = callbacks_;
    }
    // The sender-provided device ID is not a credential. UxPlay verifies the PIN/key.
    bool allowed = false;
    bool remember = false;
    if (cb.on_connection_request) {
        {
            std::lock_guard lock(approval_mutex_);
            pending_approvals_[id] = PendingApproval{};
        }
        cb.on_connection_request(cb.ctx, id.c_str(), mdl.c_str(), nm.c_str(), MD_MODE_AIRPLAY);

        std::unique_lock lock(approval_mutex_);
        approval_cv_.wait_for(lock, std::chrono::seconds(30), [&] {
            auto it = pending_approvals_.find(id);
            return !running_.load(std::memory_order_acquire) ||
                   it == pending_approvals_.end() ||
                   it->second.decided;
        });
        auto it = pending_approvals_.find(id);
        if (it != pending_approvals_.end() && it->second.decided) {
            allowed = it->second.allowed;
            remember = allowed && it->second.remember;
        } else {
            allowed = false;
            MD_LOGW("AirPlay connection request timed out and was denied.");
        }
        pending_approvals_.erase(id);
    }

    *admit = allowed;
    if (allowed) {
        session_active_ = false;
        clear_session();
        {
            std::lock_guard lock(state_mutex_);
            remember_current_ = remember;
            active_device_id_ = id;
            active_device_name_ = nm;
        }
        session_active_.store(true, std::memory_order_release);
        if (cb.on_session_started) {
            cb.on_session_started(cb.ctx, id.c_str(), nm.c_str(), MD_MODE_AIRPLAY);
        }
    }
}

void AirPlayReceiver::handle_register_client(const char* device_id, const char* pk_str, const char* name) {
    if (!pk_str) return;
    md_callbacks_t cb{};
    {
        std::lock_guard lock(state_mutex_);
        if (!remember_current_ || !device_id || active_device_id_ != device_id || !session_active_) return;
        trusted_keys_.insert(pk_str);
        cb = callbacks_;
    }
    if (cb.on_client_registered) {
        cb.on_client_registered(cb.ctx, device_id ? device_id : "", pk_str, name ? name : "Apple Device");
    }
}

void AirPlayReceiver::video_worker_main() {
    while (running_.load(std::memory_order_acquire)) {
        auto maybe_pkt = video_queue_.pop(std::chrono::milliseconds(100));
        if (!maybe_pkt) {
            continue;
        }
        std::lock_guard lock(video_gate_);
        const auto& pkt = *maybe_pkt;
        if (!session_active_ || pkt.generation != generation_) continue;
        if (pkt.is_flush) {
            decoder_.flush_raw();
            continue;
        }
        if (pkt.is_codec_reset) {
            continue; // VideoDecoder switches automatically when first packet arrives
        }
        if (!pkt.data.empty()) {
            decoder_.decode_annexb_packet(pkt.is_h265, pkt.data.data(),
                                          static_cast<int>(pkt.data.size()),
                                          pkt.ntp_local_ns, pkt.ntp_remote_ns);
        }
    }
}

void AirPlayReceiver::audio_worker_main() {
    while (running_.load(std::memory_order_acquire)) {
        auto maybe_pkt = audio_queue_.pop(std::chrono::milliseconds(100));
        if (!maybe_pkt) {
            continue;
        }
        std::lock_guard lock(audio_gate_);
        const auto& pkt = *maybe_pkt;
        if (!session_active_ || pkt.generation != generation_) continue;
        if (pkt.is_flush) {
            audio_.flush();
            continue;
        }
        if (!pkt.data.empty()) {
            audio_.push_airplay_packet(pkt.compression_type, pkt.data.data(), static_cast<int>(pkt.data.size()));
        }
    }
}

} // namespace mirrordeck
