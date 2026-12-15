#include "audio_engine.h"
#include "../common/log.h"

#include <windows.h>
#include <audioclient.h>
#include <avrt.h>
#include <functiondiscoverykeys_devpkey.h>
#include <mmdeviceapi.h>
#include <propvarutil.h>
#include <wrl/client.h>
extern "C" {
#include <libavutil/opt.h>
}

#include <algorithm>
#include <cmath>
#include <cstring>

using Microsoft::WRL::ComPtr;

namespace mirrordeck {
namespace {

// Exact AirPlay extradata blobs matching Apple / UxPlay specification
constexpr uint8_t kAlacMagicCookie[36] = {
    0x00, 0x00, 0x00, 0x24, 'a',  'l',  'a',  'c',
    0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x60,
    0x00, 0x10, 0x28, 0x0a, 0x0e, 0x02, 0x00, 0xff,
    0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    0x00, 0x00, 0xac, 0x44
};
constexpr uint8_t kAacLcConfig[2] = { 0x12, 0x10 };
constexpr uint8_t kAacEldConfig[4] = { 0xf8, 0xe8, 0x50, 0x00 };

std::string wide_to_utf8(const wchar_t* ws) {
    if (!ws || !ws[0]) return {};
    int len = WideCharToMultiByte(CP_UTF8, 0, ws, -1, nullptr, 0, nullptr, nullptr);
    if (len <= 1) return {};
    std::string out(static_cast<size_t>(len - 1), '\0');
    WideCharToMultiByte(CP_UTF8, 0, ws, -1, out.data(), len, nullptr, nullptr);
    return out;
}

std::wstring utf8_to_wide(const char* s) {
    if (!s || !s[0]) return {};
    int len = MultiByteToWideChar(CP_UTF8, 0, s, -1, nullptr, 0);
    if (len <= 1) return {};
    std::wstring out(static_cast<size_t>(len - 1), L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s, -1, out.data(), len);
    return out;
}

} // namespace

AudioEngine::AudioEngine(AvSyncClock& sync_clock) : sync_clock_(sync_clock) {
    settings_.enabled = 1;
    settings_.muted = 0;
    settings_.volume = 1.0f;
    settings_.device_id[0] = '\0';
}

AudioEngine::~AudioEngine() {
    stop();
    close_decoder();
}

void AudioEngine::set_settings(const md_audio_settings_t& settings) {
    std::lock_guard lock(settings_mutex_);
    const bool dev_changed = std::strncmp(settings_.device_id, settings.device_id, sizeof(settings_.device_id)) != 0;
    settings_ = settings;
    settings_.volume = std::clamp(settings_.volume, 0.0f, 1.0f);
    sync_clock_.set_playout_delay_ms(settings_.enabled ? effective_ms_ : 0);
    if (dev_changed) {
        device_reopen_requested_.store(true, std::memory_order_release);
    }
}

void AudioEngine::set_buffer_ms(int milliseconds) {
    std::lock_guard settings_lock(settings_mutex_);
    const int requested = std::clamp(milliseconds, AudioPlayoutBuffer::min_ms, AudioPlayoutBuffer::max_ms);
    if (requested == buffer_ms_) return; // Volume changes must not erase the adaptive buffer.
    buffer_ms_ = effective_ms_ = requested;
    sync_clock_.set_playout_delay_ms(settings_.enabled ? effective_ms_ : 0);
    std::lock_guard ring_lock(ring_mutex_);
    playout_.set_target_ms(buffer_ms_);
}

void AudioEngine::set_pcm_tap(std::function<void(const float*, int)> tap) {
    std::lock_guard lock(tap_mutex_);
    pcm_tap_ = std::move(tap);
}

md_audio_settings_t AudioEngine::settings() const {
    std::lock_guard lock(settings_mutex_);
    return settings_;
}

void AudioEngine::set_airplay_client_volume_db(float db) {
    std::lock_guard lock(settings_mutex_);
    if (db <= -140.0f) {
        client_volume_linear_ = 0.0f;
    } else {
        // AirPlay dB range is [-30, 0]
        const float clamped = std::clamp(db, -30.0f, 0.0f);
        client_volume_linear_ = std::pow(10.0f, clamped / 20.0f);
    }
}

bool AudioEngine::start() {
    if (running_.exchange(true)) {
        return true;
    }
    {
        std::lock_guard lock(ring_mutex_);
        playout_.reset_counters();
    }
    playback_thread_ = std::thread(&AudioEngine::playback_thread_main, this);
    return true;
}

void AudioEngine::stop() {
    if (!running_.exchange(false)) {
        return;
    }
    if (playback_thread_.joinable()) {
        playback_thread_.join();
    }
    active_.store(false, std::memory_order_relaxed);
    flush();
}

void AudioEngine::flush() {
    std::lock_guard decode_lock(decode_mutex_);
    close_decoder();
    std::lock_guard settings_lock(settings_mutex_);
    std::lock_guard ring_lock(ring_mutex_);
    effective_ms_ = buffer_ms_;
    sync_clock_.set_playout_delay_ms(settings_.enabled ? effective_ms_ : 0);
    if (playout_.queued_frames() || playout_.underruns() || playout_.dropped_frames()) {
        MD_LOGI("AirPlay audio totals: %zu underruns, %zu excess frames discarded.",
                playout_.underruns(), playout_.dropped_frames());
    }
    playout_.clear();
    playout_.set_target_ms(buffer_ms_);
    playout_.reset_counters();
}

void AudioEngine::close_decoder() {
    if (swr_ctx_) swr_free(&swr_ctx_);
    if (packet_) av_packet_free(&packet_);
    if (frame_) av_frame_free(&frame_);
    if (codec_ctx_) avcodec_free_context(&codec_ctx_);
    current_ct_ = 0;
    frames_since_rate_update_ = 0;
    average_depth_ = 0.0;
}

bool AudioEngine::ensure_decoder(uint8_t ct) {
    if (current_ct_ == ct && (ct == 1 || codec_ctx_ != nullptr)) {
        return true;
    }
    close_decoder();
    {
        std::lock_guard lock(ring_mutex_);
        playout_.clear();
    }

    if (ct == 1) {
        // LPCM 44100/16/2 S16LE -> 48000 float stereo via swresample
        AVChannelLayout stereo = AV_CHANNEL_LAYOUT_STEREO;
        if (swr_alloc_set_opts2(&swr_ctx_, &stereo, AV_SAMPLE_FMT_FLT, kOutputSampleRate,
                                &stereo, AV_SAMPLE_FMT_S16, 44100, 0, nullptr) < 0 ||
            av_opt_set_int(swr_ctx_, "flags", SWR_FLAG_RESAMPLE, 0) < 0 ||
            swr_init(swr_ctx_) < 0) {
            close_decoder();
            return false;
        }
        current_ct_ = ct;
        return true;
    }

    AVCodecID codec_id = AV_CODEC_ID_NONE;
    const uint8_t* extradata = nullptr;
    int extradata_size = 0;

    if (ct == 2) {
        codec_id = AV_CODEC_ID_ALAC;
        extradata = kAlacMagicCookie;
        extradata_size = sizeof(kAlacMagicCookie);
    } else if (ct == 4) {
        codec_id = AV_CODEC_ID_AAC;
        extradata = kAacLcConfig;
        extradata_size = sizeof(kAacLcConfig);
    } else if (ct == 8) {
        codec_id = AV_CODEC_ID_AAC;
        extradata = kAacEldConfig;
        extradata_size = sizeof(kAacEldConfig);
    } else {
        MD_LOGW("Unsupported AirPlay audio compression type: %u", ct);
        return false;
    }

    const AVCodec* codec = avcodec_find_decoder(codec_id);
    if (!codec) {
        MD_LOGE("Audio decoder not found for codec id %d", static_cast<int>(codec_id));
        return false;
    }

    codec_ctx_ = avcodec_alloc_context3(codec);
    frame_ = av_frame_alloc();
    packet_ = av_packet_alloc();
    if (!codec_ctx_ || !frame_ || !packet_) {
        close_decoder();
        return false;
    }

    codec_ctx_->sample_rate = 44100;
    AVChannelLayout stereo = AV_CHANNEL_LAYOUT_STEREO;
    av_channel_layout_copy(&codec_ctx_->ch_layout, &stereo);
    codec_ctx_->extradata = static_cast<uint8_t*>(av_mallocz(static_cast<size_t>(extradata_size) + AV_INPUT_BUFFER_PADDING_SIZE));
    if (!codec_ctx_->extradata) {
        close_decoder();
        return false;
    }
    std::memcpy(codec_ctx_->extradata, extradata, static_cast<size_t>(extradata_size));
    codec_ctx_->extradata_size = extradata_size;

    if (avcodec_open2(codec_ctx_, codec, nullptr) < 0) {
        MD_LOGE("Failed to open audio decoder (ct=%u)", ct);
        close_decoder();
        return false;
    }

    current_ct_ = ct;
    MD_LOGI("Opened AirPlay audio decoder (ct=%u, codec=%s)", ct, codec->name);
    return true;
}

void AudioEngine::convert_and_buffer(const uint8_t** data, int frames) {
    const int capacity = swr_get_out_samples(swr_ctx_, frames);
    if (capacity <= 0 || capacity > kOutputSampleRate) return;
    pcm_scratch_.resize(static_cast<size_t>(capacity) * kOutputChannels);
    auto* destination = reinterpret_cast<uint8_t*>(pcm_scratch_.data());
    const int converted = swr_convert(swr_ctx_, &destination, capacity, data, frames);
    if (converted <= 0) return;
    {
        std::lock_guard tap_lock(tap_mutex_);
        if (pcm_tap_) pcm_tap_(pcm_scratch_.data(), converted);
    }
    std::lock_guard lock(ring_mutex_);
    playout_.push(pcm_scratch_.data(), static_cast<size_t>(converted));
    update_rate_correction(converted);
}

void AudioEngine::update_rate_correction(int produced_frames) {
    // Queue depth measures the actual sender/device clock mismatch. Per-packet
    // sender timing jitter must never splice silence or remove sound from PCM.
    constexpr int interval = kOutputSampleRate;
    if (!playout_.playing()) {
        if (average_depth_ != 0.0) swr_set_compensation(swr_ctx_, 0, 0);
        average_depth_ = 0.0;
        frames_since_rate_update_ = 0;
        return;
    }
    const auto depth = static_cast<double>(playout_.queued_frames());
    const auto alpha = std::min(1.0, produced_frames / (interval * 0.75));
    average_depth_ = average_depth_ == 0.0 ? depth : average_depth_ + alpha * (depth - average_depth_);
    frames_since_rate_update_ += produced_frames;
    if (frames_since_rate_update_ < interval) return;
    frames_since_rate_update_ = 0;
    const auto target = static_cast<double>(playout_.target_frames());
    const auto delta = static_cast<int>(std::clamp((target - average_depth_) * 0.08, -240.0, 240.0));
    swr_set_compensation(swr_ctx_, delta, interval); // At most 0.5% over one second.
}

bool AudioEngine::push_airplay_packet(uint8_t ct, const uint8_t* data, int size) {
    if (!data || size <= 0) {
        return false;
    }

    std::lock_guard lock(decode_mutex_);
    if (!ensure_decoder(ct)) {
        return false;
    }

    if (ct == 1) {
        // Raw S16LE 44100 stereo
        const int in_frames = size / 4;
        if (in_frames <= 0) return false;
        const uint8_t* in_ptr = data;
        convert_and_buffer(&in_ptr, in_frames);
        return true;
    }

    av_packet_unref(packet_);
    if (av_new_packet(packet_, size) < 0) {
        return false;
    }
    std::memcpy(packet_->data, data, static_cast<size_t>(size));
    const int send_rc = avcodec_send_packet(codec_ctx_, packet_);
    av_packet_unref(packet_);
    if (send_rc < 0) {
        return false;
    }

    while (true) {
        const int rc = avcodec_receive_frame(codec_ctx_, frame_);
        if (rc == AVERROR(EAGAIN) || rc == AVERROR_EOF) {
            break;
        }
        if (rc < 0) {
            return false;
        }

        if (!swr_ctx_) {
            AVChannelLayout out_layout = AV_CHANNEL_LAYOUT_STEREO;
            if (swr_alloc_set_opts2(&swr_ctx_, &out_layout, AV_SAMPLE_FMT_FLT, kOutputSampleRate,
                                    &frame_->ch_layout, static_cast<AVSampleFormat>(frame_->format),
                                    frame_->sample_rate > 0 ? frame_->sample_rate : 44100, 0, nullptr) < 0 ||
                av_opt_set_int(swr_ctx_, "flags", SWR_FLAG_RESAMPLE, 0) < 0 ||
                swr_init(swr_ctx_) < 0) {
                swr_free(&swr_ctx_);
                av_frame_unref(frame_);
                return false;
            }
        }

        convert_and_buffer(const_cast<const uint8_t**>(frame_->extended_data), frame_->nb_samples);
        av_frame_unref(frame_);
    }

    return true;
}

void AudioEngine::playback_thread_main() {
    const HRESULT com_hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool com_owned = SUCCEEDED(com_hr);
    DWORD task_index = 0;
    const HANDLE audio_priority = AvSetMmThreadCharacteristicsW(L"Audio", &task_index);

    while (running_.load(std::memory_order_acquire)) {
        device_reopen_requested_.store(false, std::memory_order_relaxed);

        ComPtr<IMMDeviceEnumerator> enumerator;
        if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator)))) {
            Sleep(500);
            continue;
        }

        std::wstring wanted_id;
        {
            std::lock_guard lock(settings_mutex_);
            wanted_id = utf8_to_wide(settings_.device_id);
        }

        ComPtr<IMMDevice> endpoint;
        HRESULT hr = E_FAIL;
        if (!wanted_id.empty()) {
            hr = enumerator->GetDevice(wanted_id.c_str(), &endpoint);
        }
        DWORD state = 0;
        if (endpoint && (FAILED(endpoint->GetState(&state)) || !(state & DEVICE_STATE_ACTIVE))) endpoint.Reset();
        const bool fallback = !wanted_id.empty() && !endpoint;
        if (fallback && !default_fallback_) MD_LOGW("Audio output unavailable. Using system default.");
        default_fallback_ = fallback;
        if (FAILED(hr) || !endpoint) {
            hr = enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &endpoint);
        }
        if (FAILED(hr) || !endpoint) {
            active_.store(false, std::memory_order_relaxed);
            Sleep(500);
            continue;
        }

        ComPtr<IAudioClient> audio;
        if (FAILED(endpoint->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &audio))) {
            Sleep(500);
            continue;
        }

        WAVEFORMATEX format{};
        format.wFormatTag = WAVE_FORMAT_IEEE_FLOAT;
        format.nChannels = kOutputChannels;
        format.nSamplesPerSec = kOutputSampleRate;
        format.wBitsPerSample = sizeof(float) * 8;
        format.nBlockAlign = sizeof(float) * kOutputChannels;
        format.nAvgBytesPerSec = kOutputSampleRate * format.nBlockAlign;

        hr = audio->Initialize(
            AUDCLNT_SHAREMODE_SHARED,
            AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY,
            400000, // 40 ms endpoint buffer, in addition to the network playout buffer
            0, &format, nullptr);
        if (FAILED(hr)) {
            MD_LOGW("WASAPI Initialize failed: 0x%08lX", static_cast<unsigned long>(hr));
            Sleep(500);
            continue;
        }

        HANDLE ready_event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
        if (!ready_event) {
            Sleep(500);
            continue;
        }
        if (FAILED(audio->SetEventHandle(ready_event))) {
            CloseHandle(ready_event);
            Sleep(500);
            continue;
        }

        ComPtr<IAudioRenderClient> sink;
        UINT32 buffer_frames = 0;
        BYTE* first_buffer = nullptr;
        if (FAILED(audio->GetService(IID_PPV_ARGS(&sink))) ||
            FAILED(audio->GetBufferSize(&buffer_frames)) ||
            FAILED(sink->GetBuffer(buffer_frames, &first_buffer)) ||
            FAILED(sink->ReleaseBuffer(buffer_frames, AUDCLNT_BUFFERFLAGS_SILENT)) ||
            FAILED(audio->Start())) {
            CloseHandle(ready_event);
            Sleep(500);
            continue;
        }

        MD_LOGI("Audio output ready (%s).", fallback ? "fallback" : wanted_id.empty() ? "default" : "selected");
        auto check_default = GetTickCount64() + 1500;
        while (running_.load(std::memory_order_acquire) &&
               !device_reopen_requested_.load(std::memory_order_acquire)) {
            if (GetTickCount64() >= check_default) {
                check_default = GetTickCount64() + 1500;
                if (fallback) {
                    ComPtr<IMMDevice> desired;
                    if (SUCCEEDED(enumerator->GetDevice(wanted_id.c_str(), &desired)) &&
                        SUCCEEDED(desired->GetState(&state)) && (state & DEVICE_STATE_ACTIVE)) break;
                }
                if (wanted_id.empty() || fallback) {
                    ComPtr<IMMDevice> current;
                    LPWSTR a = nullptr, b = nullptr;
                    const bool changed = SUCCEEDED(enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &current)) &&
                        SUCCEEDED(current->GetId(&a)) && SUCCEEDED(endpoint->GetId(&b)) && wcscmp(a, b) != 0;
                    CoTaskMemFree(a);
                    CoTaskMemFree(b);
                    if (changed) break;
                }
            }
            const DWORD wait = WaitForSingleObject(ready_event, 100);
            if (wait == WAIT_TIMEOUT) {
                continue;
            }
            if (wait != WAIT_OBJECT_0) {
                break;
            }

            UINT32 padding = 0;
            hr = audio->GetCurrentPadding(&padding);
            if (FAILED(hr)) {
                break; // Device invalidated; reopen
            }
            if (padding >= buffer_frames) {
                continue;
            }
            const UINT32 available = buffer_frames - padding;

            BYTE* out_bytes = nullptr;
            hr = sink->GetBuffer(available, &out_bytes);
            if (FAILED(hr)) {
                break;
            }

            bool muted = false;
            bool enabled = true;
            float gain = 1.0f, balance = 0;
            bool mono = false;
            {
                std::lock_guard lock(settings_mutex_);
                enabled = (settings_.enabled != 0);
                muted = (settings_.muted != 0);
                balance = settings_.balance;
                mono = settings_.mono != 0;
                gain = AudioPlayoutBuffer::gain(enabled, muted, settings_.volume, client_volume_linear_);
            }

            auto* dst = reinterpret_cast<float*>(out_bytes);
            size_t frames = 0;
            int recovered = 0;
            {
                std::lock_guard settings_lock(settings_mutex_);
                std::lock_guard ring_lock(ring_mutex_);
                const auto before = playout_.underruns();
                frames = playout_.render(dst, available);
                if (playout_.underruns() > before && settings_.enabled) {
                    effective_ms_ = playout_.recover(effective_ms_);
                    sync_clock_.set_playout_delay_ms(effective_ms_);
                    recovered = effective_ms_;
                }
            }
            if (recovered) MD_LOGW("Audio rebuffering at %d ms.", recovered);
            const bool audible = frames > 0 && enabled && !muted && gain > 0.0001f;
            if (audible) {
                AudioPlayoutBuffer::mix(dst, frames, gain, balance, mono);
            }
            active_.store(audible, std::memory_order_relaxed);
            if (FAILED(sink->ReleaseBuffer(available, audible ? 0 : AUDCLNT_BUFFERFLAGS_SILENT))) {
                break;
            }
        }

        audio->Stop();
        CloseHandle(ready_event);
        active_.store(false, std::memory_order_relaxed);
    }

    if (audio_priority) AvRevertMmThreadCharacteristics(audio_priority);
    if (com_owned) {
        CoUninitialize();
    }
}

bool AudioEngine::list_devices(std::vector<md_audio_device_info_t>& out_devices) {
    out_devices.clear();
    const HRESULT com_hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    const bool com_owned = SUCCEEDED(com_hr);

    bool ok = false;
    {
        ComPtr<IMMDeviceEnumerator> enumerator;
        if (SUCCEEDED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator)))) {
            std::wstring default_id;
            ComPtr<IMMDevice> def_dev;
            if (SUCCEEDED(enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &def_dev))) {
                LPWSTR id_str = nullptr;
                if (SUCCEEDED(def_dev->GetId(&id_str)) && id_str) {
                    default_id = id_str;
                    CoTaskMemFree(id_str);
                }
            }

            ComPtr<IMMDeviceCollection> collection;
            if (SUCCEEDED(enumerator->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &collection))) {
                UINT count = 0;
                collection->GetCount(&count);
                for (UINT i = 0; i < count; ++i) {
                    ComPtr<IMMDevice> dev;
                    if (FAILED(collection->Item(i, &dev))) continue;
                    LPWSTR id_str = nullptr;
                    if (FAILED(dev->GetId(&id_str)) || !id_str) continue;

                    md_audio_device_info_t info{};
                    info.is_default = (default_id == id_str) ? 1 : 0;
                    const std::string utf8_id = wide_to_utf8(id_str);
                    std::strncpy(info.id, utf8_id.c_str(), sizeof(info.id) - 1);
                    CoTaskMemFree(id_str);

                    ComPtr<IPropertyStore> props;
                    if (SUCCEEDED(dev->OpenPropertyStore(STGM_READ, &props))) {
                        PROPVARIANT var;
                        PropVariantInit(&var);
                        if (SUCCEEDED(props->GetValue(PKEY_Device_FriendlyName, &var)) && var.vt == VT_LPWSTR && var.pwszVal) {
                            const std::string utf8_name = wide_to_utf8(var.pwszVal);
                            std::strncpy(info.name, utf8_name.c_str(), sizeof(info.name) - 1);
                        }
                        PropVariantClear(&var);
                    }
                    if (!info.name[0]) {
                        std::strncpy(info.name, "Audio Device", sizeof(info.name) - 1);
                    }
                    out_devices.push_back(info);
                }
                ok = true;
            }
        }
    }

    if (com_owned) {
        CoUninitialize();
    }
    return ok;
}

} // namespace mirrordeck
