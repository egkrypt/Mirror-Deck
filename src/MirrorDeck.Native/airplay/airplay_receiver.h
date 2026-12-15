#pragma once

#include "../audio/audio_engine.h"
#include "../common/packet_queue.h"
#include "../decode/video_decoder.h"
#include "../discovery/dnssd_publisher.h"
#include "../include/mirrordeck.h"
#include "../sync/av_sync.h"

#include <atomic>
#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <set>
#include <string>
#include <thread>
#include <unordered_map>

struct raop_s;
struct dnssd_s;
struct raop_ntp_s;

namespace mirrordeck {

class AirPlayReceiver {
public:
    AirPlayReceiver(VideoDecoder& decoder, AudioEngine& audio, AvSyncClock& sync_clock);
    ~AirPlayReceiver();

    AirPlayReceiver(const AirPlayReceiver&) = delete;
    AirPlayReceiver& operator=(const AirPlayReceiver&) = delete;

    void configure_identity(const std::string& device_name, const std::string& data_dir,
                            const md_callbacks_t& callbacks);
    void set_trusted_keys(const std::set<std::string>& keys);

    bool start(const md_airplay_config_t& config);
    void stop();
    bool is_running() const { return running_.load(std::memory_order_acquire); }
    uint16_t bound_port() const { return bound_port_.load(std::memory_order_acquire); }

    bool disconnect_client();
    bool respond_connection(const std::string& device_id, bool allow, bool remember);

    // Exposed for direct C callbacks from UxPlay
    void handle_video_packet(bool is_h265, int nal_count, const uint8_t* data, int data_len,
                             uint64_t ntp_local, uint64_t ntp_remote);
    void handle_audio_packet(uint8_t ct, const uint8_t* data, int data_len,
                             uint64_t ntp_local, uint64_t ntp_remote,
                             uint32_t rtp_time, uint16_t seqnum);
    int  handle_video_codec_and_size(int codec, uint16_t width_src, uint16_t height_src,
                                     uint16_t x_off, uint16_t y_off, uint16_t width, uint16_t height);
    void handle_video_pause();
    void handle_video_resume();
    void handle_video_flush();
    void handle_video_reset(int reset_type);
    void handle_audio_flush();
    void handle_audio_volume(float volume_db);
    void handle_conn_init();
    void handle_conn_destroy();
    void handle_conn_reset(int reason);
    void handle_mirror_video_running(bool is_running);
    void handle_client_request(const char* device_id, const char* model, const char* name, bool* admit);
    void handle_display_pin(const char* pin);
    void handle_register_client(const char* device_id, const char* pk_str, const char* name);
    bool handle_check_register(const char* pk_str);
    const char* handle_password(int* length) const;

private:
    bool load_or_create_hw_addr(uint8_t out_mac[6], std::string& out_device_id);
    void clear_session();
    std::atomic<uint64_t> generation_{0};
    std::mutex video_gate_, audio_gate_;
    void video_worker_main();
    void audio_worker_main();

    VideoDecoder& decoder_;
    AudioEngine& audio_;
    AvSyncClock& sync_clock_;
    DnsSdPublisher publisher_;

    mutable std::mutex state_mutex_;
    std::string device_name_ = "MirrorDeck";
    std::string data_dir_;
    md_callbacks_t callbacks_{};
    md_airplay_config_t config_{};
    std::string access_password_;
    std::set<std::string> trusted_keys_;

    raop_s* raop_ = nullptr;
    dnssd_s* dnssd_ = nullptr;

    std::atomic<bool> running_{false};
    std::atomic<uint16_t> bound_port_{0};
    std::atomic<bool> session_active_{false};
    std::atomic<bool> mirror_running_{false};
    std::atomic<bool> allow_mirroring_{true};
    std::atomic<int> open_connections_{0};
    std::atomic<uint64_t> video_seq_{0};

    bool remember_current_ = false;
    std::string active_device_id_;
    std::string active_device_name_;

    // Pending user approval coordination
    struct PendingApproval {
        bool decided = false;
        bool allowed = false;
        bool remember = false;
    };
    std::mutex approval_mutex_;
    std::condition_variable approval_cv_;
    std::unordered_map<std::string, PendingApproval> pending_approvals_;

    // Bounded media queues (prevent unbounded growth and decouple UxPlay threads from decode)
    BoundedPacketQueue<VideoPacket> video_queue_{120, 24 * 1024 * 1024};
    BoundedPacketQueue<AudioPacket> audio_queue_{200, 4 * 1024 * 1024};
    std::thread video_worker_;
    std::thread audio_worker_;
};

} // namespace mirrordeck
