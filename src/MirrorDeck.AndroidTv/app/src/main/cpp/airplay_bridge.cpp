#include "airplay_bridge.h"
#include "socket_guard_android.h"

#include <android/log.h>
#include <openssl/rand.h>

extern "C" {
#include "dnssd.h"
#include "raop.h"
}

#include <algorithm>
#include <chrono>
#include <cstdio>
#include <cstring>

namespace mirrordeck::android {
namespace {

constexpr const char* kLogTag = "MirrorDeckAirPlay";

void cb_video_process(void* cls, raop_ntp_t*, video_decode_struct* data) {
    if (!cls || !data) return;
    static_cast<AirPlayAndroidBridge*>(cls)->handle_video_packet(
        data->is_h265, data->nal_count, data->data, data->data_len,
        data->ntp_time_local, data->ntp_time_remote);
}

void cb_audio_process(void* cls, raop_ntp_t*, audio_decode_struct* data) {
    if (!cls || !data) return;
    static_cast<AirPlayAndroidBridge*>(cls)->handle_audio_packet(
        data->ct, data->data, data->data_len,
        data->ntp_time_local, data->ntp_time_remote, data->rtp_time, data->seqnum);
}

int cb_video_set_codec_and_size(void* cls, video_codec_t codec,
                                unsigned short width_source, unsigned short height_source,
                                unsigned short, unsigned short,
                                unsigned short width, unsigned short height) {
    if (!cls) return -1;
    return static_cast<AirPlayAndroidBridge*>(cls)->handle_video_codec_and_size(
        static_cast<int>(codec), width_source, height_source, width, height);
}

void cb_video_pause(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_video_pause();
}

void cb_video_resume(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_video_resume();
}

void cb_video_flush(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_video_flush();
}

void cb_video_reset(void* cls, reset_type_t reset_type) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_video_reset(static_cast<int>(reset_type));
}

void cb_audio_flush(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_audio_flush();
}

double cb_audio_set_client_volume(void*) {
    return 0.0;
}

void cb_audio_set_volume(void* cls, float volume) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_audio_volume_db(volume);
}

void cb_audio_set_metadata(void* cls, const void* buffer, int buflen) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_audio_metadata(buffer, buflen);
}

void cb_audio_set_coverart(void* cls, const void* buffer, int buflen) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_audio_coverart(buffer, buflen);
}

void cb_audio_stop_coverart(void*) {}
void cb_audio_remote_control_id(void*, const char*, const char*) {}
void cb_audio_set_progress(void*, uint32_t*, uint32_t*, uint32_t*) {}
void cb_audio_get_format(void*, unsigned char*, unsigned short*, bool*, bool*, uint64_t*) {}
void cb_export_dacp(void*, const char*, const char*) {}

void cb_conn_init(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_conn_init();
}

void cb_conn_destroy(void* cls) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_conn_destroy();
}

void cb_conn_reset(void* cls, int reason) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_conn_reset(reason);
}

void cb_conn_feedback(void*) {
    // Non-null required: UxPlay calls conn_feedback every 2s without a NULL check.
}

void cb_mirror_video_running(void* cls, bool is_running) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_mirror_video_running(is_running);
}

void cb_on_video_play(void*, const char*, const float) {}
void cb_on_video_scrub(void*, const float) {}
void cb_on_video_rate(void*, const float) {}
void cb_on_video_stop(void*) {}
void cb_on_video_acquire_playback_info(void*, playback_info_t*) {}
float cb_on_video_playlist_remove(void*) { return 0.0f; }

void cb_report_client_request(void* cls, char* deviceid, char* model, char* name, bool* admit) {
    if (!cls || !admit) return;
    static_cast<AirPlayAndroidBridge*>(cls)->handle_client_request(deviceid, model, name, admit);
}

void cb_display_pin(void* cls, char* pin) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_display_pin(pin);
}

void cb_register_client(void* cls, const char* device_id, const char* pk_str, const char* name) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_register_client(device_id, pk_str, name);
}

bool cb_check_register(void* cls, const char* pk_str) {
    if (!cls) return false;
    return static_cast<AirPlayAndroidBridge*>(cls)->handle_check_register(pk_str);
}

const char* cb_passwd_fixed(void* cls, int* length) {
    if (!cls) return nullptr;
    return static_cast<AirPlayAndroidBridge*>(cls)->handle_password(length);
}

const char* cb_passwd_random(void*, int* length) {
    if (length) *length = -1;
    return nullptr;
}

void cb_raop_log(void* cls, int level, const char* msg) {
    if (cls) static_cast<AirPlayAndroidBridge*>(cls)->handle_log(level, msg);
}

} // namespace

AirPlayAndroidBridge::~AirPlayAndroidBridge() {
    stop();
}

void AirPlayAndroidBridge::set_trusted_keys(const std::set<std::string>& keys) {
    std::lock_guard<std::mutex> lock(state_mutex_);
    trusted_keys_ = keys;
}

AirPlayStartInfo AirPlayAndroidBridge::start(const AirPlayConfig& cfg, AirPlayHostCallbacks callbacks) {
    stop();
    AirPlayStartInfo out{};

    if (!cfg.allow_mirroring && !cfg.allow_audio_only) {
        out.error_message = "Both mirroring and audio-only AirPlay are disabled.";
        return out;
    }

    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        config_ = cfg;
        callbacks_ = std::move(callbacks);
    }

    AndroidSocketBindPolicy policy{};
    policy.loopback_only = cfg.loopback_only;
    policy.explicit_ipv4 = cfg.explicit_ipv4;
    policy.enable_internal_mdnsd = cfg.enable_internal_mdnsd && !cfg.loopback_only;
    set_socket_bind_policy(policy);

    uint8_t mac[6]{};
    if (cfg.has_mac_addr) {
        std::memcpy(mac, cfg.mac_addr, sizeof(mac));
    } else if (RAND_bytes(mac, sizeof(mac)) == 1) {
        mac[0] = static_cast<uint8_t>((mac[0] | 0x02) & 0xFE);
    } else {
        mac[0] = 0x02; mac[1] = 0x4D; mac[2] = 0x44;
        mac[3] = 0x10; mac[4] = 0x20; mac[5] = 0x30;
    }

    char formatted_mac[32]{};
    std::snprintf(formatted_mac, sizeof(formatted_mac), "%02X:%02X:%02X:%02X:%02X:%02X",
                  mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
    char hex_mac[16]{};
    std::snprintf(hex_mac, sizeof(hex_mac), "%02X%02X%02X%02X%02X%02X",
                  mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);

    raop_callbacks_t cbs{};
    cbs.cls = this;
    cbs.audio_process = cb_audio_process;
    cbs.video_process = cb_video_process;
    cbs.video_pause = cb_video_pause;
    cbs.video_resume = cb_video_resume;
    cbs.video_flush = cb_video_flush;
    cbs.video_reset = cb_video_reset;
    cbs.video_set_codec_and_size = cb_video_set_codec_and_size;
    cbs.audio_flush = cb_audio_flush;
    cbs.audio_set_client_volume = cb_audio_set_client_volume;
    cbs.audio_set_volume = cb_audio_set_volume;
    cbs.audio_set_metadata = cb_audio_set_metadata;
    cbs.audio_set_coverart = cb_audio_set_coverart;
    cbs.audio_stop_coverart_rendering = cb_audio_stop_coverart;
    cbs.audio_remote_control_id = cb_audio_remote_control_id;
    cbs.audio_set_progress = cb_audio_set_progress;
    cbs.audio_get_format = cb_audio_get_format;
    cbs.export_dacp = cb_export_dacp;
    cbs.conn_init = cb_conn_init;
    cbs.conn_destroy = cb_conn_destroy;
    cbs.conn_reset = cb_conn_reset;
    cbs.conn_feedback = cb_conn_feedback;
    cbs.mirror_video_running = cb_mirror_video_running;
    cbs.on_video_play = cb_on_video_play;
    cbs.on_video_scrub = cb_on_video_scrub;
    cbs.on_video_rate = cb_on_video_rate;
    cbs.on_video_stop = cb_on_video_stop;
    cbs.on_video_acquire_playback_info = cb_on_video_acquire_playback_info;
    cbs.on_video_playlist_remove = cb_on_video_playlist_remove;
    cbs.report_client_request = cb_report_client_request;
    cbs.display_pin = cb_display_pin;
    cbs.register_client = cb_register_client;
    cbs.check_register = cb_check_register;

    const bool use_password = (cfg.pin_mode == 3 && !cfg.fixed_password.empty());
    if (cfg.pin_mode == 2) {
        cbs.passwd = cb_passwd_random;
    } else if (use_password) {
        cbs.passwd = cb_passwd_fixed;
    }

    raop_ = raop_init(&cbs);
    if (!raop_) {
        out.error_message = "UxPlay raop_init failed.";
        return out;
    }
    raop_set_log_callback(raop_, cb_raop_log, this);
    raop_set_log_level(raop_, 6);

    const char* key_id = cfg.loopback_only ? "" : cfg.key_id.c_str();
    if (raop_init2(raop_, 0, formatted_mac, key_id) != 0) {
        raop_destroy(raop_);
        raop_ = nullptr;
        out.error_message = "UxPlay raop_init2 failed.";
        return out;
    }

    unsigned char pin_pw = 0;
    if (use_password) pin_pw = 2;
    else if (cfg.pin_mode == 2) pin_pw = 3;
    else if (cfg.pin_mode == 1 || cfg.pin_mode == 3) pin_pw = 1;

    const std::string safe_name = cfg.device_name.empty() ? "Mirror Deck TV" : cfg.device_name;
    int dnssd_err = 0;
    dnssd_ = dnssd_init(safe_name.c_str(), static_cast<int>(safe_name.size()),
                        reinterpret_cast<const char*>(mac), sizeof(mac), pin_pw, &dnssd_err);
    if (!dnssd_) {
        raop_destroy(raop_);
        raop_ = nullptr;
        out.error_message = "UxPlay dnssd_init failed.";
        return out;
    }

    dnssd_set_airplay_features(dnssd_, 0, 0);
    dnssd_set_airplay_features(dnssd_, 4, 0);
    dnssd_set_airplay_features(dnssd_, 7, cfg.allow_mirroring ? 1 : 0);
    dnssd_set_airplay_features(dnssd_, 9, 1);
    dnssd_set_airplay_features(dnssd_, 12, 1);
    dnssd_set_airplay_features(dnssd_, 14, 1);
    dnssd_set_airplay_features(dnssd_, 22, 1);
    dnssd_set_airplay_features(dnssd_, 27, 1);
    dnssd_set_airplay_features(dnssd_, 30, 1);
    dnssd_set_airplay_features(dnssd_, 42, (cfg.allow_mirroring && cfg.allow_h265) ? 1 : 0);

    raop_set_dnssd(raop_, dnssd_);

    const int width = std::clamp(cfg.max_width > 0 ? cfg.max_width : 1920, 640, 3840);
    const int height = std::clamp(cfg.max_height > 0 ? cfg.max_height : 1080, 480, 2160);
    const int fps = std::clamp(cfg.max_fps > 0 ? cfg.max_fps : 60, 15, 60);
    raop_set_plist(raop_, "width", width);
    raop_set_plist(raop_, "height", height);
    raop_set_plist(raop_, "refreshRate", fps);
    raop_set_plist(raop_, "maxFPS", fps);
    if (pin_pw == 1) {
        raop_set_plist(raop_, "pin", 0);
    }

    unsigned short raop_port = cfg.loopback_only ? 0 : cfg.raop_port;
    if (!cfg.loopback_only) {
        unsigned short tcp_ports[2] = { cfg.mirror_port, raop_port };
        unsigned short udp_ports[3] = { cfg.udp_ports[0], cfg.udp_ports[1], cfg.udp_ports[2] };
        if (tcp_ports[0] != 0 || tcp_ports[1] != 0) raop_set_tcp_ports(raop_, tcp_ports);
        if (udp_ports[0] != 0 || udp_ports[1] != 0 || udp_ports[2] != 0) raop_set_udp_ports(raop_, udp_ports);
    }

    if (raop_start_httpd(raop_, &raop_port) != 1 || raop_port == 0) {
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
        raop_destroy(raop_);
        raop_ = nullptr;
        out.error_message = "UxPlay failed to bind AirPlay TCP listener.";
        return out;
    }
    raop_set_port(raop_, raop_port);

    if (dnssd_register_airplay(dnssd_, raop_port) != 0 ||
        dnssd_register_raop(dnssd_, raop_port) != 0) {
        raop_stop_httpd(raop_);
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
        raop_destroy(raop_);
        raop_ = nullptr;
        out.error_message = "UxPlay failed to construct DNS-SD TXT records.";
        return out;
    }

    int ap_len = 0;
    int raop_len = 0;
    const char* ap_txt = dnssd_get_airplay_txt(dnssd_, &ap_len);
    const char* raop_txt = dnssd_get_raop_txt(dnssd_, &raop_len);
    if (ap_txt && ap_len > 0) {
        out.airplay_txt.assign(reinterpret_cast<const uint8_t*>(ap_txt),
                               reinterpret_cast<const uint8_t*>(ap_txt) + ap_len);
    }
    if (raop_txt && raop_len > 0) {
        out.raop_txt.assign(reinterpret_cast<const uint8_t*>(raop_txt),
                            reinterpret_cast<const uint8_t*>(raop_txt) + raop_len);
    }

    video_seq_.store(0, std::memory_order_release);
    running_.store(true, std::memory_order_release);
    out.ok = true;
    out.raop_port = raop_port;
    out.hw_addr_hex = hex_mac;
    return out;
}

void AirPlayAndroidBridge::stop() {
    const bool was_running = running_.exchange(false, std::memory_order_acq_rel);
    if (!was_running && !raop_ && !dnssd_) {
        return;
    }

    {
        std::lock_guard<std::mutex> lock(approval_mutex_);
        for (auto& [_, entry] : pending_approvals_) {
            entry.decided = true;
            entry.allowed = false;
        }
        approval_cv_.notify_all();
    }

    if (raop_) {
        raop_remove_known_connections(raop_);
        raop_stop_httpd(raop_);
    }

    if (dnssd_) {
        dnssd_unregister(dnssd_);
        dnssd_destroy(dnssd_);
        dnssd_ = nullptr;
    }
    if (raop_) {
        raop_destroy(raop_);
        raop_ = nullptr;
    }

    clear_session_flags();
    open_connections_.store(0, std::memory_order_release);
}

void AirPlayAndroidBridge::clear_session_flags() {
    session_active_.store(false, std::memory_order_release);
    mirror_running_.store(false, std::memory_order_release);
    video_seq_.store(0, std::memory_order_release);
}

bool AirPlayAndroidBridge::disconnect_client() {
    if (!raop_) return false;
    raop_remove_known_connections(raop_);
    clear_session_flags();
    return true;
}

bool AirPlayAndroidBridge::respond_connection(const std::string& device_id, bool allow, bool remember) {
    std::lock_guard<std::mutex> lock(approval_mutex_);
    auto it = pending_approvals_.find(device_id);
    if (it == pending_approvals_.end()) return false;
    it->second.decided = true;
    it->second.allowed = allow;
    it->second.remember = remember;
    approval_cv_.notify_all();
    return true;
}

void AirPlayAndroidBridge::handle_video_packet(bool is_h265, int nal_count, const uint8_t* data, int len,
                                               uint64_t ntp_local, uint64_t ntp_remote) {
    if (!running_.load(std::memory_order_acquire) || !session_active_.load(std::memory_order_acquire)) return;
    if (!data || len < 4 || len > 24 * 1024 * 1024 || data[0] != 0) return;

    AirPlayHostCallbacks cb;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        if (!config_.allow_mirroring) return;
        cb = callbacks_;
    }
    video_seq_.fetch_add(1, std::memory_order_relaxed);
    if (cb.on_video_packet) {
        cb.on_video_packet(is_h265, nal_count, data, len, ntp_local, ntp_remote);
    }
}

int AirPlayAndroidBridge::handle_video_codec_and_size(int codec, uint16_t src_w, uint16_t src_h,
                                                      uint16_t disp_w, uint16_t disp_h) {
    if (src_w > 8192 || src_h > 8192 || disp_w > 8192 || disp_h > 8192 ||
        static_cast<uint64_t>(src_w) * src_h > 4096ULL * 2304) {
        return -1;
    }
    std::function<int(int, uint16_t, uint16_t, uint16_t, uint16_t)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_video_codec_and_size;
    }
    return fn ? fn(codec, src_w, src_h, disp_w, disp_h) : 0;
}

void AirPlayAndroidBridge::handle_video_pause() {
    std::function<void()> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_video_pause;
    }
    if (fn) fn();
}

void AirPlayAndroidBridge::handle_video_resume() {
    std::function<void()> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_video_resume;
    }
    if (fn) fn();
}

void AirPlayAndroidBridge::handle_video_flush() {
    std::function<void()> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_video_flush;
    }
    if (fn) fn();
}

void AirPlayAndroidBridge::handle_video_reset(int reset_type) {
    if (reset_type == RESET_TYPE_RTP_SHUTDOWN) {
        mirror_running_.store(false, std::memory_order_release);
        const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
        std::string dev_id;
        std::function<void(const std::string&, int)> fn;
        {
            std::lock_guard<std::mutex> lock(state_mutex_);
            dev_id = active_device_id_;
            active_device_id_.clear();
            active_device_name_.clear();
            fn = callbacks_.on_session_ended;
        }
        if (was_active && fn) fn(dev_id, 0);
    } else {
        handle_video_flush();
    }
}

void AirPlayAndroidBridge::handle_mirror_video_running(bool is_running) {
    const bool prev = mirror_running_.exchange(is_running, std::memory_order_acq_rel);
    if (prev && !is_running) {
        const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
        std::string dev_id;
        std::function<void(const std::string&, int)> fn;
        {
            std::lock_guard<std::mutex> lock(state_mutex_);
            dev_id = active_device_id_;
            active_device_id_.clear();
            active_device_name_.clear();
            fn = callbacks_.on_session_ended;
        }
        if (was_active && fn) fn(dev_id, 0);
    }
}

void AirPlayAndroidBridge::handle_audio_packet(uint8_t ct, const uint8_t* data, int len,
                                               uint64_t ntp_local, uint64_t ntp_remote,
                                               uint32_t rtp_time, uint16_t seqnum) {
    if (!running_.load(std::memory_order_acquire) || !session_active_.load(std::memory_order_acquire)) return;
    if (!data || len <= 0 || len > 1024 * 1024) return;

    std::function<void(uint8_t, const uint8_t*, int, uint64_t, uint64_t, uint32_t, uint16_t)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        if (!config_.allow_audio_only &&
            !mirror_running_.load(std::memory_order_acquire) &&
            video_seq_.load(std::memory_order_acquire) == 0) {
            return;
        }
        fn = callbacks_.on_audio_packet;
    }
    if (fn) fn(ct, data, len, ntp_local, ntp_remote, rtp_time, seqnum);
}

void AirPlayAndroidBridge::handle_audio_flush() {
    std::function<void()> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_audio_flush;
    }
    if (fn) fn();
}

void AirPlayAndroidBridge::handle_audio_volume_db(float volume_db) {
    std::function<void(float)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_audio_volume_db;
    }
    if (fn) fn(volume_db);
}

void AirPlayAndroidBridge::handle_audio_metadata(const void* buf, int len) {
    if (!buf || len <= 0) return;
    std::function<void(const uint8_t*, int)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_audio_metadata;
    }
    if (fn) fn(static_cast<const uint8_t*>(buf), len);
}

void AirPlayAndroidBridge::handle_audio_coverart(const void* buf, int len) {
    if (!buf || len <= 0) return;
    std::function<void(const uint8_t*, int)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_audio_coverart;
    }
    if (fn) fn(static_cast<const uint8_t*>(buf), len);
}

void AirPlayAndroidBridge::handle_conn_init() {
    open_connections_.fetch_add(1, std::memory_order_acq_rel);
}

void AirPlayAndroidBridge::handle_conn_destroy() {
    int remaining = open_connections_.fetch_sub(1, std::memory_order_acq_rel) - 1;
    if (remaining < 0) {
        open_connections_.store(0, std::memory_order_release);
        remaining = 0;
    }
    if (remaining > 0 || mirror_running_.load(std::memory_order_acquire)) {
        return;
    }
    const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
    std::string dev_id;
    std::function<void(const std::string&, int)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        dev_id = active_device_id_;
        active_device_id_.clear();
        active_device_name_.clear();
        fn = callbacks_.on_session_ended;
    }
    if (was_active && fn) fn(dev_id, 0);
}

void AirPlayAndroidBridge::handle_conn_reset(int reason) {
    mirror_running_.store(false, std::memory_order_release);
    const bool was_active = session_active_.exchange(false, std::memory_order_acq_rel);
    std::string dev_id;
    std::function<void(const std::string&, int)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        dev_id = active_device_id_;
        active_device_id_.clear();
        active_device_name_.clear();
        fn = callbacks_.on_session_ended;
    }
    if (was_active && fn) fn(dev_id, reason);
}

bool AirPlayAndroidBridge::handle_check_register(const char* pk_str) {
    if (!pk_str) return false;
    std::lock_guard<std::mutex> lock(state_mutex_);
    if (config_.ask_every_time) return false;
    return trusted_keys_.find(pk_str) != trusted_keys_.end();
}

const char* AirPlayAndroidBridge::handle_password(int* length) const {
    std::lock_guard<std::mutex> lock(state_mutex_);
    if (length) *length = static_cast<int>(config_.fixed_password.size());
    return config_.fixed_password.empty() ? nullptr : config_.fixed_password.c_str();
}

void AirPlayAndroidBridge::handle_display_pin(const char* pin) {
    std::function<void(const std::string&)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_display_pin;
    }
    if (fn) fn(pin ? std::string(pin) : std::string());
}

void AirPlayAndroidBridge::handle_client_request(const char* device_id, const char* model,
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

    std::function<void(const std::string&, const std::string&, const std::string&)> on_req;
    std::function<void(const std::string&, const std::string&)> on_start;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        on_req = callbacks_.on_client_request;
        on_start = callbacks_.on_session_started;
    }

    bool allowed = false;
    bool remember = false;
    if (on_req) {
        {
            std::lock_guard<std::mutex> lock(approval_mutex_);
            pending_approvals_[id] = PendingApproval{};
        }
        on_req(id, mdl, nm);

        std::unique_lock<std::mutex> lock(approval_mutex_);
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
        }
        pending_approvals_.erase(id);
    }

    *admit = allowed;
    if (allowed) {
        clear_session_flags();
        {
            std::lock_guard<std::mutex> lock(state_mutex_);
            remember_current_ = remember;
            active_device_id_ = id;
            active_device_name_ = nm;
        }
        session_active_.store(true, std::memory_order_release);
        if (on_start) on_start(id, nm);
    }
}

void AirPlayAndroidBridge::handle_register_client(const char* device_id, const char* pk_str, const char* name) {
    if (!pk_str) return;
    std::function<void(const std::string&, const std::string&, const std::string&)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        if (!remember_current_ || !device_id || active_device_id_ != device_id || !session_active_) return;
        trusted_keys_.insert(pk_str);
        fn = callbacks_.on_register_client;
    }
    if (fn) fn(device_id ? device_id : "", pk_str, name ? name : "Apple Device");
}

void AirPlayAndroidBridge::handle_log(int level, const char* msg) {
    if (!msg || !*msg) return;
    // Strip any pairing material / passwords before logging or forwarding.
    if (std::strstr(msg, "PIN") || std::strstr(msg, "pin") ||
        std::strstr(msg, "password") || std::strstr(msg, "passwd")) {
        return;
    }
    int android_prio = ANDROID_LOG_DEBUG;
    if (level <= 3) android_prio = ANDROID_LOG_ERROR;
    else if (level <= 4) android_prio = ANDROID_LOG_WARN;
    else if (level <= 6) android_prio = ANDROID_LOG_INFO;
    __android_log_print(android_prio, kLogTag, "%s", msg);

    std::function<void(int, const std::string&)> fn;
    {
        std::lock_guard<std::mutex> lock(state_mutex_);
        fn = callbacks_.on_log;
    }
    if (fn) fn(level, msg);
}

} // namespace mirrordeck::android
