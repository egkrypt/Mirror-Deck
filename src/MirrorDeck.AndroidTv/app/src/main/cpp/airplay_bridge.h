#pragma once

#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <functional>
#include <map>
#include <mutex>
#include <set>
#include <string>
#include <vector>

struct dnssd_s;
struct raop_s;

namespace mirrordeck::android {

struct AirPlayConfig {
    std::string device_name = "Mirror Deck TV";
    std::string key_id = "airplay_ed25519";
    std::string explicit_ipv4;
    std::string fixed_password;
    uint8_t mac_addr[6]{};
    bool has_mac_addr = false;
    int max_width = 3840;
    int max_height = 2160;
    int max_fps = 60;
    bool allow_h265 = true;
    bool allow_mirroring = true;
    bool allow_audio_only = true;
    int pin_mode = 1; // 0=Off, 1=FirstTime, 2=EveryTime, 3=Password
    bool ask_every_time = false;
    bool enable_internal_mdnsd = false;
    bool loopback_only = false;
    uint16_t raop_port = 7000;
    uint16_t mirror_port = 7100;
    uint16_t udp_ports[3] = { 6000, 6001, 7011 };
};

struct AirPlayStartInfo {
    bool ok = false;
    uint16_t raop_port = 0;
    std::string hw_addr_hex;
    std::vector<uint8_t> airplay_txt;
    std::vector<uint8_t> raop_txt;
    std::string error_message;
};

struct AirPlayHostCallbacks {
    std::function<void(bool is_h265, int nal_count, const uint8_t* data, int len, uint64_t ntp_local, uint64_t ntp_remote)> on_video_packet;
    std::function<int(int codec, uint16_t src_w, uint16_t src_h, uint16_t disp_w, uint16_t disp_h)> on_video_codec_and_size;
    std::function<void()> on_video_pause;
    std::function<void()> on_video_resume;
    std::function<void()> on_video_flush;
    std::function<void(uint8_t ct, const uint8_t* data, int len, uint64_t ntp_local, uint64_t ntp_remote, uint32_t rtp_time, uint16_t seqnum)> on_audio_packet;
    std::function<void()> on_audio_flush;
    std::function<void(float volume_db)> on_audio_volume_db;
    std::function<void(const uint8_t* data, int len)> on_audio_metadata;
    std::function<void(const uint8_t* data, int len)> on_audio_coverart;
    std::function<void(const std::string& device_id, const std::string& model, const std::string& name)> on_client_request;
    std::function<void(const std::string& pin)> on_display_pin;
    std::function<void(const std::string& device_id, const std::string& pk_str, const std::string& name)> on_register_client;
    std::function<void(const std::string& device_id, const std::string& name)> on_session_started;
    std::function<void(const std::string& device_id, int reason)> on_session_ended;
    std::function<void(int level, const std::string& message)> on_log;
};

class AirPlayAndroidBridge {
public:
    AirPlayAndroidBridge() = default;
    ~AirPlayAndroidBridge();

    AirPlayAndroidBridge(const AirPlayAndroidBridge&) = delete;
    AirPlayAndroidBridge& operator=(const AirPlayAndroidBridge&) = delete;

    AirPlayStartInfo start(const AirPlayConfig& cfg, AirPlayHostCallbacks callbacks);
    void stop();
    bool disconnect_client();
    void set_trusted_keys(const std::set<std::string>& keys);
    bool respond_connection(const std::string& device_id, bool allow, bool remember);
    bool is_running() const { return running_.load(std::memory_order_acquire); }

    // UxPlay internal trampoline hooks
    void handle_video_packet(bool is_h265, int nal_count, const uint8_t* data, int len, uint64_t ntp_local, uint64_t ntp_remote);
    int handle_video_codec_and_size(int codec, uint16_t src_w, uint16_t src_h, uint16_t disp_w, uint16_t disp_h);
    void handle_video_pause();
    void handle_video_resume();
    void handle_video_flush();
    void handle_video_reset(int reset_type);
    void handle_mirror_video_running(bool is_running);
    void handle_audio_packet(uint8_t ct, const uint8_t* data, int len, uint64_t ntp_local, uint64_t ntp_remote, uint32_t rtp_time, uint16_t seqnum);
    void handle_audio_flush();
    void handle_audio_volume_db(float volume_db);
    void handle_audio_metadata(const void* buf, int len);
    void handle_audio_coverart(const void* buf, int len);
    void handle_conn_init();
    void handle_conn_destroy();
    void handle_conn_reset(int reason);
    void handle_client_request(const char* device_id, const char* model, const char* name, bool* admit);
    void handle_display_pin(const char* pin);
    void handle_register_client(const char* device_id, const char* pk_str, const char* name);
    bool handle_check_register(const char* pk_str);
    const char* handle_password(int* length) const;
    void handle_log(int level, const char* msg);

private:
    struct PendingApproval {
        bool decided = false;
        bool allowed = false;
        bool remember = false;
    };

    void clear_session_flags();

    mutable std::mutex state_mutex_;
    AirPlayConfig config_{};
    AirPlayHostCallbacks callbacks_{};
    std::set<std::string> trusted_keys_;
    std::string active_device_id_;
    std::string active_device_name_;
    bool remember_current_ = false;

    std::mutex approval_mutex_;
    std::condition_variable approval_cv_;
    std::map<std::string, PendingApproval> pending_approvals_;

    raop_s* raop_ = nullptr;
    dnssd_s* dnssd_ = nullptr;
    std::atomic<bool> running_{false};
    std::atomic<bool> session_active_{false};
    std::atomic<bool> mirror_running_{false};
    std::atomic<int> open_connections_{0};
    std::atomic<uint64_t> video_seq_{0};
};

} // namespace mirrordeck::android
