#pragma once

#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <deque>
#include <mutex>
#include <optional>
#include <vector>

namespace mirrordeck {

struct VideoPacket {
    uint64_t generation = 0;
    bool is_h265 = false;
    int nal_count = 0;
    uint64_t ntp_local_ns = 0;
    uint64_t ntp_remote_ns = 0;
    uint64_t sequence = 0;
    bool is_flush = false;
    bool is_codec_reset = false;
    std::vector<uint8_t> data;
};

struct AudioPacket {
    uint64_t generation = 0;
    uint8_t compression_type = 0; // 1=LPCM, 2=ALAC, 4=AAC-LC, 8=AAC-ELD
    uint64_t ntp_local_ns = 0;
    uint64_t ntp_remote_ns = 0;
    uint32_t rtp_time = 0;
    uint16_t seqnum = 0;
    bool is_flush = false;
    std::vector<uint8_t> data;
};

template <typename Packet>
class BoundedPacketQueue {
public:
    BoundedPacketQueue(size_t max_packets, size_t max_bytes)
        : max_packets_(max_packets), max_bytes_(max_bytes) {}

    // Copies packet into the bounded queue. Returns false if stopped.
    // On overflow, drops oldest queued packets to maintain real-time low latency
    // while tracking drop count.
    bool push(Packet packet) {
        std::lock_guard lock(mutex_);
        if (stopped_) {
            return false;
        }
        const size_t pkt_bytes = packet.data.size();
        if (pkt_bytes > max_bytes_) {
            ++dropped_count_;
            return false;
        }
        while (!queue_.empty() &&
               (queue_.size() >= max_packets_ || total_bytes_ + pkt_bytes > max_bytes_)) {
            total_bytes_ -= queue_.front().data.size();
            queue_.pop_front();
            ++dropped_count_;
        }
        total_bytes_ += pkt_bytes;
        queue_.push_back(std::move(packet));
        cv_.notify_one();
        return true;
    }

    // Blocks up to timeout waiting for a packet. Returns std::nullopt on timeout or stop.
    std::optional<Packet> pop(std::chrono::milliseconds timeout) {
        std::unique_lock lock(mutex_);
        if (!cv_.wait_for(lock, timeout, [&] { return stopped_ || !queue_.empty(); })) {
            return std::nullopt;
        }
        if (queue_.empty()) {
            return std::nullopt;
        }
        Packet pkt = std::move(queue_.front());
        queue_.pop_front();
        total_bytes_ -= pkt.data.size();
        return pkt;
    }

    void clear() {
        std::lock_guard lock(mutex_);
        queue_.clear();
        total_bytes_ = 0;
    }

    void stop() {
        std::lock_guard lock(mutex_);
        stopped_ = true;
        cv_.notify_all();
    }

    void reset() {
        std::lock_guard lock(mutex_);
        queue_.clear();
        total_bytes_ = 0;
        stopped_ = false;
    }

    size_t size() const {
        std::lock_guard lock(mutex_);
        return queue_.size();
    }

    size_t total_bytes() const {
        std::lock_guard lock(mutex_);
        return total_bytes_;
    }

    uint64_t dropped_count() const {
        return dropped_count_.load(std::memory_order_relaxed);
    }

private:
    size_t max_packets_;
    size_t max_bytes_;
    mutable std::mutex mutex_;
    std::condition_variable cv_;
    std::deque<Packet> queue_;
    size_t total_bytes_ = 0;
    bool stopped_ = false;
    std::atomic<uint64_t> dropped_count_{0};
};

} // namespace mirrordeck
