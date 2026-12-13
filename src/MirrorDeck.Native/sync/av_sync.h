#pragma once

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <mutex>

namespace mirrordeck {

// Maps remote sender timestamps (nanoseconds) onto local steady_clock timeline
// with drift smoothing and provides A/V sync offset + smooth-mode pacing delay.
class AvSyncClock {
public:
    using Clock = std::chrono::steady_clock;

    void reset() {
        std::lock_guard lock(mutex_);
        initialized_ = false;
        remote_origin_ns_ = 0;
        local_origin_ns_ = 0;
        drift_offset_ns_ = 0;
        last_video_remote_ns_ = 0;
        last_audio_remote_ns_ = 0;
        estimated_latency_ms_ = 0.0;
    }

    static uint64_t now_ns() {
        return static_cast<uint64_t>(
            std::chrono::duration_cast<std::chrono::nanoseconds>(
                Clock::now().time_since_epoch()).count());
    }

    void set_playout_delay_ms(int milliseconds) {
        std::lock_guard lock(mutex_);
        playout_delay_ns_ = static_cast<int64_t>(milliseconds) * 1'000'000;
    }

    // Records a video packet timestamp and returns recommended wait duration
    // (0 in low-latency mode; bounded jitter-buffer pacing in smooth mode).
    int64_t compute_video_wait_us(uint64_t remote_ns, uint64_t local_arrival_ns, bool low_latency) {
        std::lock_guard lock(mutex_);
        const uint64_t local_now = now_ns();
        if (remote_ns == 0) {
            return 0;
        }
        const auto observed = local_arrival_ns != 0 && local_arrival_ns <= local_now &&
            local_now - local_arrival_ns < 2'000'000'000ULL ? local_arrival_ns : local_now;
        if (!initialized_) {
            initialized_ = true;
            remote_origin_ns_ = remote_ns;
            local_origin_ns_ = observed;
            drift_offset_ns_ = 0;
            last_video_remote_ns_ = remote_ns;
        }

        // Detect large timestamp discontinuity (> 2 seconds) and re-anchor cleanly.
        const int64_t remote_delta = static_cast<int64_t>(remote_ns - remote_origin_ns_);
        const int64_t local_delta = static_cast<int64_t>(observed) - static_cast<int64_t>(local_origin_ns_);
        const int64_t raw_diff_ns = remote_delta - local_delta;
        if (std::llabs(raw_diff_ns) > 2'000'000'000LL) {
            remote_origin_ns_ = remote_ns;
            local_origin_ns_ = observed;
            drift_offset_ns_ = 0;
            last_video_remote_ns_ = remote_ns;
            return playout_delay_ns_ / 1000;
        }

        // Slow exponential smoothing for clock drift
        drift_offset_ns_ = static_cast<int64_t>(drift_offset_ns_ * 0.98 + raw_diff_ns * 0.02);
        last_video_remote_ns_ = remote_ns;

        if (local_arrival_ns > 0 && local_now >= local_arrival_ns) {
            const double pipeline_ms = static_cast<double>(local_now - local_arrival_ns) / 1'000'000.0;
            estimated_latency_ms_ = estimated_latency_ms_ * 0.85 + pipeline_ms * 0.15;
        }

        if (low_latency && playout_delay_ns_ == 0) {
            return 0;
        }

        // Smooth mode: add a 2-frame (~33 ms) jitter buffer target and clamp wait to [0, 50ms].
        constexpr int64_t kSmoothBufferNs = 33'000'000LL;
        const int64_t extra_delay = playout_delay_ns_ + (low_latency ? 0 : kSmoothBufferNs);
        const int64_t target_local_ns = static_cast<int64_t>(local_origin_ns_) + remote_delta - drift_offset_ns_ + extra_delay;
        const int64_t wait_ns = target_local_ns - static_cast<int64_t>(local_now);
        const int64_t wait_us = wait_ns / 1000;
        return std::clamp<int64_t>(wait_us, 0, 50'000 + playout_delay_ns_ / 1000);
    }

    // Returns audio lead/lag in milliseconds relative to the shared clock:
    // positive = audio is late (should skip/drop samples); negative = audio is early (should delay/pad).
    double compute_audio_skew_ms(uint64_t audio_remote_ns) {
        std::lock_guard lock(mutex_);
        if (audio_remote_ns == 0) {
            return 0.0;
        }
        const uint64_t local_now = now_ns();
        if (!initialized_) {
            initialized_ = true;
            remote_origin_ns_ = audio_remote_ns;
            local_origin_ns_ = local_now;
            drift_offset_ns_ = 0;
            last_audio_remote_ns_ = audio_remote_ns;
            return 0.0;
        }
        last_audio_remote_ns_ = audio_remote_ns;
        const int64_t expected_local_ns =
            static_cast<int64_t>(local_origin_ns_) +
            static_cast<int64_t>(audio_remote_ns - remote_origin_ns_) -
            drift_offset_ns_;
        const int64_t skew_ns = static_cast<int64_t>(local_now) - expected_local_ns;
        if (std::llabs(skew_ns) > 2'000'000'000LL) {
            return 0.0;
        }
        return static_cast<double>(skew_ns) / 1'000'000.0;
    }

    double estimated_latency_ms() const {
        std::lock_guard lock(mutex_);
        return estimated_latency_ms_;
    }

    void update_latency_ms(double ms) {
        std::lock_guard lock(mutex_);
        if (estimated_latency_ms_ <= 0.0) {
            estimated_latency_ms_ = ms;
        } else {
            estimated_latency_ms_ = estimated_latency_ms_ * 0.85 + ms * 0.15;
        }
    }

private:
    mutable std::mutex mutex_;
    bool initialized_ = false;
    uint64_t remote_origin_ns_ = 0;
    uint64_t local_origin_ns_ = 0;
    int64_t drift_offset_ns_ = 0;
    int64_t playout_delay_ns_ = 0;
    uint64_t last_video_remote_ns_ = 0;
    uint64_t last_audio_remote_ns_ = 0;
    double estimated_latency_ms_ = 0.0;
};

} // namespace mirrordeck
