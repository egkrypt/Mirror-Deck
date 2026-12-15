#pragma once

#include "../include/mirrordeck.h"

#include <atomic>
#include <cstdint>
#include <functional>
#include <mutex>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace mirrordeck {

struct TxtEntry {
    std::string key;
    std::string value;
};

struct AirPlayServiceRecords {
    std::string airplay_name;      // e.g. "Demo-PC"
    std::string raop_name;         // e.g. "020000000001@Demo-PC"
    uint16_t airplay_port = 7000;
    uint16_t raop_port = 7000;
    std::vector<uint8_t> airplay_txt;
    std::vector<uint8_t> raop_txt;
};

// Pure parser for DNS-SD length-prefixed TXT records (RFC 6763).
bool parse_dnssd_txt_record(const uint8_t* data, size_t len, std::vector<TxtEntry>& out_entries);

// Detects whether Apple Bonjour Service is currently running.
bool is_bonjour_service_running();

class DnsSdPublisher {
public:
    DnsSdPublisher();
    ~DnsSdPublisher();

    DnsSdPublisher(const DnsSdPublisher&) = delete;
    DnsSdPublisher& operator=(const DnsSdPublisher&) = delete;

    using StatusCallback = std::function<void(md_discovery_backend_t backend, bool active,
                                              uint16_t port, const std::string& detail)>;

    bool start(const AirPlayServiceRecords& records, bool prefer_windows_dnssd, StatusCallback on_status);
    void stop();

    md_discovery_backend_t backend() const { return backend_.load(std::memory_order_acquire); }
    bool is_active() const { return active_.load(std::memory_order_acquire); }

private:
    bool start_bonjour(const AirPlayServiceRecords& records, std::string& detail);
    void stop_bonjour();
    void bonjour_event_loop();

    bool start_windows_dnssd(const AirPlayServiceRecords& records, std::string& detail);
    void stop_windows_dnssd();

    void start_interface_watch();
    void stop_interface_watch();

    std::mutex mutex_;
    AirPlayServiceRecords current_records_;
    bool prefer_windows_ = false;
    StatusCallback status_cb_;

    std::atomic<md_discovery_backend_t> backend_{MD_DISCOVERY_NONE};
    std::atomic<bool> active_{false};
    std::atomic<bool> stop_requested_{false};

    // Bonjour state
    // Callback context must outlive the registration and its event thread.
    int32_t bonjour_ap_result_ = 0;
    int32_t bonjour_raop_result_ = 0;
    void* bonjour_module_ = nullptr;
    void* bonjour_airplay_ref_ = nullptr;
    void* bonjour_raop_ref_ = nullptr;
    std::thread bonjour_thread_;

    // Windows DNS-SD state
    void* win_airplay_instance_ = nullptr;
    void* win_raop_instance_ = nullptr;

    // Adapter change watch handle
    void* ip_notify_handle_ = nullptr;
};

} // namespace mirrordeck
