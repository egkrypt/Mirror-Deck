#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <wrl/client.h>

extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
#include <libavutil/hwcontext_d3d11va.h>
}

#include <algorithm>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <memory>
#include <stdexcept>
#include <string>

using Microsoft::WRL::ComPtr;
using Clock = std::chrono::steady_clock;

namespace {
void check(HRESULT result, const char* operation) {
    if (FAILED(result)) {
        char message[128];
        std::snprintf(message, sizeof(message), "%s returned 0x%08lX.", operation, static_cast<unsigned long>(result));
        throw std::runtime_error(message);
    }
}

void check_ffmpeg(int result, const char* operation) {
    if (result < 0) {
        char message[AV_ERROR_MAX_STRING_SIZE]{};
        av_strerror(result, message, sizeof(message));
        throw std::runtime_error(std::string(operation) + ": " + message);
    }
}

unsigned long long ticks(FILETIME value) {
    return (static_cast<unsigned long long>(value.dwHighDateTime) << 32) | value.dwLowDateTime;
}

double process_cpu_seconds() {
    FILETIME creation{}, exit{}, kernel{}, user{};
    if (!GetProcessTimes(GetCurrentProcess(), &creation, &exit, &kernel, &user))
        return 0;
    return (ticks(kernel) + ticks(user)) / 10'000'000.0;
}

class VideoSurface {
public:
    explicit VideoSurface(HWND window) : window_(window) {
        check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_VIDEO_SUPPORT | D3D11_CREATE_DEVICE_BGRA_SUPPORT,
            nullptr, 0, D3D11_SDK_VERSION, &device, nullptr, &context_), "D3D11CreateDevice");
        check(device.As(&video_device_), "ID3D11VideoDevice");
        check(context_.As(&video_context_), "ID3D11VideoContext");
        ComPtr<IDXGIDevice> dxgi;
        ComPtr<IDXGIAdapter> adapter;
        ComPtr<IDXGIFactory2> factory;
        check(device.As(&dxgi), "IDXGIDevice");
        check(dxgi->GetAdapter(&adapter), "GetAdapter");
        check(adapter->GetParent(IID_PPV_ARGS(&factory)), "IDXGIFactory2");
        DXGI_SWAP_CHAIN_DESC1 desc{};
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.SampleDesc.Count = 1;
        desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        desc.BufferCount = 2;
        desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
        check(factory->CreateSwapChainForHwnd(device.Get(), window, &desc, nullptr, nullptr, &swapchain_),
            "CreateSwapChainForHwnd");
    }

    bool present(const AVFrame& frame) {
        if (frame.format != AV_PIX_FMT_D3D11)
            throw std::runtime_error("The decoder did not return a D3D11 texture.");

        RECT bounds{};
        if (!GetClientRect(window_, &bounds) || bounds.right == 0 || bounds.bottom == 0)
            return false;

        if (bounds.right != width_ || bounds.bottom != height_) {
            check(swapchain_->ResizeBuffers(0, bounds.right, bounds.bottom, DXGI_FORMAT_UNKNOWN, 0), "ResizeBuffers");
            width_ = bounds.right;
            height_ = bounds.bottom;
            processor_.Reset();
        }

        if (!processor_ || frame.width != video_width_ || frame.height != video_height_) {
            processor_.Reset();
            enumerator_.Reset();
            D3D11_VIDEO_PROCESSOR_CONTENT_DESC desc{};
            desc.InputFrameFormat = D3D11_VIDEO_FRAME_FORMAT_PROGRESSIVE;
            desc.InputWidth = frame.width;
            desc.InputHeight = frame.height;
            desc.OutputWidth = width_;
            desc.OutputHeight = height_;
            desc.Usage = D3D11_VIDEO_USAGE_PLAYBACK_NORMAL;
            check(video_device_->CreateVideoProcessorEnumerator(&desc, &enumerator_), "CreateVideoProcessorEnumerator");
            check(video_device_->CreateVideoProcessor(enumerator_.Get(), 0, &processor_), "CreateVideoProcessor");
            video_width_ = frame.width;
            video_height_ = frame.height;
        }

        auto* texture = reinterpret_cast<ID3D11Texture2D*>(frame.data[0]);
        D3D11_VIDEO_PROCESSOR_INPUT_VIEW_DESC input_desc{};
        input_desc.ViewDimension = D3D11_VPIV_DIMENSION_TEXTURE2D;
        input_desc.Texture2D.ArraySlice = static_cast<UINT>(reinterpret_cast<uintptr_t>(frame.data[1]));
        ComPtr<ID3D11VideoProcessorInputView> input;
        check(video_device_->CreateVideoProcessorInputView(texture, enumerator_.Get(), &input_desc, &input), "CreateVideoProcessorInputView");

        ComPtr<ID3D11Texture2D> back_buffer;
        check(swapchain_->GetBuffer(0, IID_PPV_ARGS(&back_buffer)), "GetBuffer");
        D3D11_VIDEO_PROCESSOR_OUTPUT_VIEW_DESC output_desc{};
        output_desc.ViewDimension = D3D11_VPOV_DIMENSION_TEXTURE2D;
        ComPtr<ID3D11VideoProcessorOutputView> output;
        check(video_device_->CreateVideoProcessorOutputView(back_buffer.Get(), enumerator_.Get(), &output_desc, &output), "CreateVideoProcessorOutputView");

        const double scale = std::min(static_cast<double>(width_) / frame.width, static_cast<double>(height_) / frame.height);
        const LONG display_width = static_cast<LONG>(frame.width * scale);
        const LONG display_height = static_cast<LONG>(frame.height * scale);
        const LONG x = (width_ - display_width) / 2;
        const LONG y = (height_ - display_height) / 2;
        const RECT source{0, 0, frame.width, frame.height};
        const RECT destination{x, y, x + display_width, y + display_height};
        video_context_->VideoProcessorSetStreamSourceRect(processor_.Get(), 0, TRUE, &source);
        video_context_->VideoProcessorSetStreamDestRect(processor_.Get(), 0, TRUE, &destination);
        video_context_->VideoProcessorSetOutputTargetRect(processor_.Get(), TRUE, &bounds);

        D3D11_VIDEO_PROCESSOR_STREAM stream{};
        stream.Enable = TRUE;
        stream.pInputSurface = input.Get();
        check(video_context_->VideoProcessorBlt(processor_.Get(), output.Get(), 0, 1, &stream), "VideoProcessorBlt");
        const auto result = swapchain_->Present(1, 0);
        check(result, "Present");
        return result == S_OK;
    }

    ComPtr<ID3D11Device> device;

private:
    HWND window_;
    LONG width_ = 0;
    LONG height_ = 0;
    int video_width_ = 0;
    int video_height_ = 0;
    ComPtr<ID3D11DeviceContext> context_;
    ComPtr<ID3D11VideoDevice> video_device_;
    ComPtr<ID3D11VideoContext> video_context_;
    ComPtr<IDXGISwapChain1> swapchain_;
    ComPtr<ID3D11VideoProcessorEnumerator> enumerator_;
    ComPtr<ID3D11VideoProcessor> processor_;
};

AVPixelFormat choose_hardware_format(AVCodecContext*, const AVPixelFormat* formats) {
    for (auto format = formats; *format != AV_PIX_FMT_NONE; ++format) {
        if (*format == AV_PIX_FMT_D3D11)
            return *format;
    }
    return AV_PIX_FMT_NONE;
}

void play(HWND window, const char* path, HANDLE stop, char* message, int capacity) {
    AVFormatContext* opened = nullptr;
    check_ffmpeg(avformat_open_input(&opened, path, nullptr, nullptr), "Open file");
    const std::unique_ptr<AVFormatContext, decltype([](AVFormatContext* p) { avformat_close_input(&p); })> input(opened);
    check_ffmpeg(avformat_find_stream_info(input.get(), nullptr), "Read stream information");
    const AVCodec* codec = nullptr;
    const int index = av_find_best_stream(input.get(), AVMEDIA_TYPE_VIDEO, -1, -1, &codec, 0);
    check_ffmpeg(index, "Find video stream");
    auto* stream = input->streams[index];
    if (codec->id != AV_CODEC_ID_H264 && codec->id != AV_CODEC_ID_HEVC)
        throw std::runtime_error("Use an H.264 or H.265 test file.");

    VideoSurface surface(window);
    const std::unique_ptr<AVCodecContext, decltype([](AVCodecContext* p) { avcodec_free_context(&p); })> decoder(avcodec_alloc_context3(codec));
    if (!decoder)
        throw std::bad_alloc();
    check_ffmpeg(avcodec_parameters_to_context(decoder.get(), stream->codecpar), "Configure decoder");
    decoder->hw_device_ctx = av_hwdevice_ctx_alloc(AV_HWDEVICE_TYPE_D3D11VA);
    if (!decoder->hw_device_ctx)
        throw std::runtime_error("FFmpeg was built without D3D11VA.");
    auto* hw_context = reinterpret_cast<AVHWDeviceContext*>(decoder->hw_device_ctx->data);
    auto* d3d_context = static_cast<AVD3D11VADeviceContext*>(hw_context->hwctx);
    d3d_context->device = surface.device.Get();
    d3d_context->device->AddRef();
    check_ffmpeg(av_hwdevice_ctx_init(decoder->hw_device_ctx), "Initialize D3D11VA");
    decoder->get_format = choose_hardware_format;
    check_ffmpeg(avcodec_open2(decoder.get(), codec, nullptr), "Open decoder");

    const std::unique_ptr<AVPacket, decltype([](AVPacket* p) { av_packet_free(&p); })> packet(av_packet_alloc());
    const std::unique_ptr<AVFrame, decltype([](AVFrame* p) { av_frame_free(&p); })> frame(av_frame_alloc());
    if (!frame || !packet)
        throw std::bad_alloc();

    const auto start = Clock::now();
    const auto cpu_start = process_cpu_seconds();
    int64_t first_pts = AV_NOPTS_VALUE;
    int decoded = 0;
    int presented = 0;
    bool cancelled = false;

    const auto receive = [&] {
        while (!cancelled) {
            const int result = avcodec_receive_frame(decoder.get(), frame.get());
            if (result == AVERROR(EAGAIN) || result == AVERROR_EOF)
                return;
            check_ffmpeg(result, "Decode video frame");
            ++decoded;

            const auto pts = frame->best_effort_timestamp;
            if (pts != AV_NOPTS_VALUE) {
                if (first_pts == AV_NOPTS_VALUE)
                    first_pts = pts;
                const auto due = start + std::chrono::duration<double>((pts - first_pts) * av_q2d(stream->time_base));
                const auto wait = std::chrono::ceil<std::chrono::milliseconds>(due - Clock::now()).count();
                cancelled = WaitForSingleObject(stop, static_cast<DWORD>(std::clamp(wait, decltype(wait){0}, decltype(wait){60'000}))) == WAIT_OBJECT_0;
            }
            if (!cancelled && surface.present(*frame))
                ++presented;
            av_frame_unref(frame.get());
        }
    };

    int read_result = 0;
    while (!cancelled && WaitForSingleObject(stop, 0) != WAIT_OBJECT_0) {
        read_result = av_read_frame(input.get(), packet.get());
        if (read_result < 0)
            break;
        if (packet->stream_index == index) {
            check_ffmpeg(avcodec_send_packet(decoder.get(), packet.get()), "Send video packet");
            receive();
        }
        av_packet_unref(packet.get());
    }
    if (!cancelled && read_result == AVERROR_EOF && WaitForSingleObject(stop, 0) != WAIT_OBJECT_0) {
        check_ffmpeg(avcodec_send_packet(decoder.get(), nullptr), "Flush decoder");
        receive();
    } else if (read_result < 0 && read_result != AVERROR_EOF) {
        check_ffmpeg(read_result, "Read packet");
    }

    const double elapsed = std::chrono::duration<double>(Clock::now() - start).count();
    const double cpu = process_cpu_seconds() - cpu_start;
    std::snprintf(message, capacity, "%s · %d×%d · D3D11VA · %d/%d frames presented · %.2f s · %.2f CPU seconds",
        codec->name, decoder->width, decoder->height, presented, decoded, elapsed, cpu);
}
} // namespace

extern "C" __declspec(dllexport) int md_probe_play_file(HWND window, const char* path, HANDLE stop, char* message, int capacity) noexcept {
    if (!message || capacity < 1)
        return 1;
    message[0] = '\0';
    try {
        play(window, path, stop, message, capacity);
        return 0;
    } catch (const std::exception& error) {
        std::snprintf(message, capacity, "%s", error.what());
    } catch (...) {
        std::snprintf(message, capacity, "Unexpected native error.");
    }
    return 1;
}
