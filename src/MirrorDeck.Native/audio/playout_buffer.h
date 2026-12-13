#pragma once

#include <algorithm>
#include <cstddef>
#include <vector>

namespace mirrordeck {

// Caller serializes access. All lengths and positions are in stereo frames.
class AudioPlayoutBuffer {
public:
    static constexpr int sample_rate = 48000;
    static constexpr int channels = 2;
    static constexpr int default_ms = 220;
    static constexpr int min_ms = 120;
    static constexpr int max_ms = 450;

    void set_target_ms(int milliseconds) {
        const auto updated_target = static_cast<size_t>(std::clamp(milliseconds, min_ms, max_ms)) * sample_rate / 1000;
        if (updated_target > target_ && queued_ < updated_target) {
            playing_ = false;
        } else if (updated_target < target_ && queued_ > updated_target) {
            // An explicit lower-delay selection takes effect once, without
            // making automatic rate correction splice or trim packets.
            advance(queued_ - updated_target);
        }
        target_ = updated_target;
    }

    // Increase the floor only after starvation. The session owner resets it on disconnect.
    int recover(int current_ms) {
        const int next = std::min(max_ms, current_ms + 100);
        set_target_ms(next);
        return next;
    }

    static float gain(bool enabled, bool muted, float volume, float sender) {
        return enabled && !muted ? std::clamp(volume, 0.0f, 1.0f) * std::clamp(sender, 0.0f, 1.0f) : 0.0f;
    }

    static void mix(float* samples, size_t frames, float gain, float balance, bool mono) {
        const float left = gain * std::clamp(1.f - balance, 0.f, 1.f);
        const float right = gain * std::clamp(1.f + balance, 0.f, 1.f);
        for (size_t i = 0; i < frames; ++i) {
            float l = samples[2*i], r = samples[2*i+1];
            if (mono) l = r = (l + r) * 0.5f;
            samples[2*i] = std::clamp(l * left, -1.f, 1.f);
            samples[2*i+1] = std::clamp(r * right, -1.f, 1.f);
        }
    }

    size_t queued_frames() const { return queued_; }
    size_t target_frames() const { return target_; }
    bool playing() const { return playing_; }
    size_t underruns() const { return underruns_; }
    size_t dropped_frames() const { return dropped_; }

    void clear() {
        head_ = 0;
        queued_ = 0;
        playing_ = false;
    }

    void reset_counters() {
        underruns_ = 0;
        dropped_ = 0;
    }

    void push(const float* source, size_t frames) {
        if (frames > capacity_) {
            const auto excess = frames - capacity_;
            source += excess * channels;
            dropped_ += excess;
            frames = capacity_;
        }
        if (frames + queued_ > capacity_) {
            const auto discard = std::min(queued_, frames + queued_ - target_);
            dropped_ += discard;
            advance(discard);
        }

        const auto tail = (head_ + queued_) % capacity_;
        const auto first = std::min(frames, capacity_ - tail);
        std::copy_n(source, first * channels, samples_.data() + tail * channels);
        std::copy_n(source + first * channels, (frames - first) * channels, samples_.data());
        queued_ += frames;
    }

    // A device request always receives a full buffer. After a real underrun,
    // wait for the target again instead of playing each arriving packet in isolation.
    size_t render(float* output, size_t frames) {
        if (!playing_ && queued_ >= std::max(target_, frames))
            playing_ = true;
        const auto count = playing_ ? std::min(queued_, frames) : 0;
        if (count != 0) {
            const auto first = std::min(count, capacity_ - head_);
            std::copy_n(samples_.data() + head_ * channels, first * channels, output);
            std::copy_n(samples_.data(), (count - first) * channels, output + first * channels);
            advance(count);
        }
        if (count < frames) {
            if (playing_) {
                ++underruns_;
                playing_ = false;
            }
            std::fill_n(output + count * channels, (frames - count) * channels, 0.0f);
        }
        return count;
    }

private:
    void advance(size_t frames) {
        head_ = (head_ + frames) % capacity_;
        queued_ -= frames;
    }

    static constexpr size_t capacity_ = sample_rate;
    std::vector<float> samples_ = std::vector<float>(capacity_ * channels);
    size_t target_ = default_ms * sample_rate / 1000;
    size_t head_ = 0;
    size_t queued_ = 0;
    size_t underruns_ = 0;
    size_t dropped_ = 0;
    bool playing_ = false;
};

} // namespace mirrordeck
