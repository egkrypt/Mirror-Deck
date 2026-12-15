#pragma once

#include "../include/mirrordeck.h"
#include "../sync/av_sync.h"
#include "playout_buffer.h"

extern "C" {
#include <libavcodec/avcodec.h>
#include <libswresample/swresample.h>
}

#include <atomic>
#include <cstdint>
#include <functional>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

namespace mirrordeck {

class AudioEngine {
public:
    explicit AudioEngine(AvSyncClock& sync_clock);
    ~AudioEngine();

    AudioEngine(const AudioEngine&) = delete;
    AudioEngine& operator=(const AudioEngine&) = delete;

    void set_settings(const md_audio_settings_t& settings);
    void set_buffer_ms(int milliseconds);
    void set_pcm_tap(std::function<void(const float*, int)> tap);
    md_audio_settings_t settings() const;

    bool start();
    void stop();
    void flush();

    // Decodes a compressed AirPlay audio packet (ct: 1=LPCM, 2=ALAC, 4=AAC-LC, 8=AAC-ELD)
    // and pushes resampled 48kHz stereo float PCM to the WASAPI ring buffer.
    bool push_airplay_packet(uint8_t ct, const uint8_t* data, int size);

    // Sets AirPlay client volume in dB (-30..0, -144 = mute)
    void set_airplay_client_volume_db(float db);

    bool is_active() const { return active_.load(std::memory_order_relaxed); }

    static bool list_devices(std::vector<md_audio_device_info_t>& out_devices);

private:
    bool ensure_decoder(uint8_t ct);
    void close_decoder();
    void convert_and_buffer(const uint8_t** data, int frames);
    void update_rate_correction(int produced_frames);
    void playback_thread_main();

    AvSyncClock& sync_clock_;

    mutable std::mutex settings_mutex_;
    md_audio_settings_t settings_{};
    float client_volume_linear_ = 1.0f;
    std::atomic<bool> device_reopen_requested_{false};
    int buffer_ms_ = AudioPlayoutBuffer::default_ms;
    int effective_ms_ = AudioPlayoutBuffer::default_ms;
    bool default_fallback_ = false;

    // Decoder state (accessed on audio input thread)
    std::mutex decode_mutex_;
    uint8_t current_ct_ = 0;
    AVCodecContext* codec_ctx_ = nullptr;
    SwrContext* swr_ctx_ = nullptr;
    AVFrame* frame_ = nullptr;
    AVPacket* packet_ = nullptr;
    std::vector<float> pcm_scratch_;
    int frames_since_rate_update_ = 0;
    double average_depth_ = 0.0;

    std::mutex ring_mutex_;
    AudioPlayoutBuffer playout_;
    std::mutex tap_mutex_;
    std::function<void(const float*, int)> pcm_tap_;
    static constexpr int kOutputSampleRate = AudioPlayoutBuffer::sample_rate;
    static constexpr int kOutputChannels = AudioPlayoutBuffer::channels;

    std::atomic<bool> running_{false};
    std::atomic<bool> active_{false};
    std::thread playback_thread_;
};

} // namespace mirrordeck
