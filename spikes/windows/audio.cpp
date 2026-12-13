#include <windows.h>
#include <audioclient.h>
#include <mmdeviceapi.h>
#include <wrl/client.h>

extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libswresample/swresample.h>
}

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {
constexpr int SampleRate = 48000;
constexpr int Channels = 2;

void check(HRESULT result, const char* operation) {
    if (FAILED(result)) {
        char message[128];
        std::snprintf(message, sizeof(message), "%s returned 0x%08lX", operation, static_cast<unsigned long>(result));
        throw std::runtime_error(message);
    }
}

void ffcheck(int code, const char* operation) {
    if (code < 0) {
        char message[AV_ERROR_MAX_STRING_SIZE]{};
        av_strerror(code, message, sizeof(message));
        throw std::runtime_error(std::string(operation) + ": " + message);
    }
}

std::vector<float> decode(const char* path) {
    AVFormatContext* opened = nullptr;
    ffcheck(avformat_open_input(&opened, path, nullptr, nullptr), "Open file");
    const std::unique_ptr<AVFormatContext, decltype([](AVFormatContext* p) { avformat_close_input(&p); })> input(opened);
    ffcheck(avformat_find_stream_info(input.get(), nullptr), "Read streams");
    const AVCodec* codec = nullptr;
    const int index = av_find_best_stream(input.get(), AVMEDIA_TYPE_AUDIO, -1, -1, &codec, 0);
    ffcheck(index, "Find audio stream");
    const std::unique_ptr<AVCodecContext, decltype([](AVCodecContext* p) { avcodec_free_context(&p); })> decoder(avcodec_alloc_context3(codec));
    if (!decoder)
        throw std::bad_alloc();
    ffcheck(avcodec_parameters_to_context(decoder.get(), input->streams[index]->codecpar), "Configure decoder");
    ffcheck(avcodec_open2(decoder.get(), codec, nullptr), "Open decoder");
    AVChannelLayout stereo = AV_CHANNEL_LAYOUT_STEREO;
    SwrContext* converter = nullptr;
    ffcheck(swr_alloc_set_opts2(&converter, &stereo, AV_SAMPLE_FMT_FLT, SampleRate,
        &decoder->ch_layout, decoder->sample_fmt, decoder->sample_rate, 0, nullptr), "Configure resampler");
    const std::unique_ptr<SwrContext, decltype([](SwrContext* p) { swr_free(&p); })> resampler(converter);
    ffcheck(swr_init(resampler.get()), "Initialize resampler");
    const std::unique_ptr<AVPacket, decltype([](AVPacket* p) { av_packet_free(&p); })> packet(av_packet_alloc());
    const std::unique_ptr<AVFrame, decltype([](AVFrame* p) { av_frame_free(&p); })> frame(av_frame_alloc());
    if (!packet || !frame)
        throw std::bad_alloc();

    std::vector<float> samples;
    const auto convert = [&](const uint8_t** data, int count) {
        const int available = swr_get_out_samples(resampler.get(), count);
        ffcheck(available, "Size audio buffer");
        if (samples.size() + available * Channels > 30 * SampleRate * Channels)
            throw std::runtime_error("Use an audio test sample shorter than 30 seconds.");
        const size_t offset = samples.size();
        samples.resize(offset + available * Channels);
        auto* output = reinterpret_cast<uint8_t*>(samples.data() + offset);
        const int converted = swr_convert(resampler.get(), &output, available, data, count);
        ffcheck(converted, "Convert to stereo PCM");
        samples.resize(offset + converted * Channels);
    };
    const auto receive = [&] {
        for (;;) {
            const int result = avcodec_receive_frame(decoder.get(), frame.get());
            if (result == AVERROR(EAGAIN) || result == AVERROR_EOF)
                return;
            ffcheck(result, "Decode audio frame");
            convert(const_cast<const uint8_t**>(frame->extended_data), frame->nb_samples);
            av_frame_unref(frame.get());
        }
    };

    int read = 0;
    while ((read = av_read_frame(input.get(), packet.get())) >= 0) {
        if (packet->stream_index == index) {
            ffcheck(avcodec_send_packet(decoder.get(), packet.get()), "Send audio packet");
            receive();
        }
        av_packet_unref(packet.get());
    }
    if (read != AVERROR_EOF)
        ffcheck(read, "Read audio packet");
    ffcheck(avcodec_send_packet(decoder.get(), nullptr), "Flush decoder");
    receive();
    convert(nullptr, 0);
    if (samples.empty())
        throw std::runtime_error("No decoded samples.");
    const auto* profile = avcodec_profile_name(codec->id, decoder->profile);
    std::printf("Decoded %s%s%s into %zu stereo PCM frames at %d Hz.\n",
        codec->name, profile ? " / " : "", profile ? profile : "", samples.size() / Channels, SampleRate);
    return samples;
}

void render(const std::vector<float>& samples, bool audible) {
    ComPtr<IMMDeviceEnumerator> enumerator;
    check(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(&enumerator)), "Create endpoint enumerator");
    ComPtr<IMMDevice> endpoint;
    check(enumerator->GetDefaultAudioEndpoint(eRender, eConsole, &endpoint), "Open default playback endpoint");
    ComPtr<IAudioClient> audio;
    check(endpoint->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, &audio), "Activate audio client");
    WAVEFORMATEX format{};
    format.wFormatTag = WAVE_FORMAT_IEEE_FLOAT;
    format.nChannels = Channels;
    format.nSamplesPerSec = SampleRate;
    format.wBitsPerSample = sizeof(float) * 8;
    format.nBlockAlign = sizeof(float) * Channels;
    format.nAvgBytesPerSec = SampleRate * format.nBlockAlign;
    GUID session{};
    check(CoCreateGuid(&session), "Create probe session ID");
    check(audio->Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_EVENTCALLBACK |
        AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY, 0, 0, &format, &session), "Initialize WASAPI");
    const std::unique_ptr<void, decltype(&CloseHandle)> ready(CreateEventW(nullptr, FALSE, FALSE, nullptr), CloseHandle);
    if (!ready)
        throw std::runtime_error("Create audio event failed.");
    check(audio->SetEventHandle(ready.get()), "Set event handle");
    ComPtr<ISimpleAudioVolume> volume;
    check(audio->GetService(IID_PPV_ARGS(&volume)), "Get probe session volume");
    check(volume->SetMute(!audible, nullptr), "Set probe session mute");
    ComPtr<IAudioRenderClient> sink;
    check(audio->GetService(IID_PPV_ARGS(&sink)), "Get WASAPI render client");
    UINT32 capacity = 0;
    check(audio->GetBufferSize(&capacity), "Get buffer size");
    const size_t total = samples.size() / Channels;
    size_t submitted = 0;
    const auto submit = [&](UINT32 available) {
        const auto count = static_cast<UINT32>(std::min<size_t>(available, total - submitted));
        if (count == 0)
            return;
        BYTE* output = nullptr;
        check(sink->GetBuffer(count, &output), "Get audio buffer");
        std::memcpy(output, samples.data() + submitted * Channels, count * format.nBlockAlign);
        check(sink->ReleaseBuffer(count, 0), "Release audio buffer");
        submitted += count;
    };

    submit(capacity);
    check(audio->Start(), "Start WASAPI");
    for (;;) {
        if (WaitForSingleObject(ready.get(), 2000) != WAIT_OBJECT_0)
            throw std::runtime_error("WASAPI stopped signaling.");
        UINT32 padding = 0;
        check(audio->GetCurrentPadding(&padding), "Get audio padding");
        if (submitted == total && padding == 0)
            break;
        submit(capacity - padding);
    }
    check(audio->Stop(), "Stop WASAPI");
    std::printf("WASAPI consumed %zu PCM frames in shared event mode%s.\n", submitted, audible ? "" : " (muted probe session)");
}
} // namespace

int wmain(int argc, wchar_t** argv) {
    if (argc < 2 || argc > 3 || (argc == 3 && std::wstring(argv[2]) != L"--audible")) {
        std::fputs("Usage: MirrorDeck.AudioProbe <file> [--audible]\n", stderr);
        return 2;
    }
    try {
        const auto length = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, argv[1], -1, nullptr, 0, nullptr, nullptr);
        if (length == 0)
            throw std::runtime_error("Bad file path.");
        std::string path(length, '\0');
        WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, argv[1], -1, path.data(), length, nullptr, nullptr);
        const auto samples = decode(path.c_str());
        check(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED), "Initialize COM");
        struct ComScope { ~ComScope() { CoUninitialize(); } } com;
        render(samples, argc == 3);
        return 0;
    } catch (const std::exception& error) {
        std::fprintf(stderr, "%s\n", error.what());
        return 1;
    }
}
