#include "mirrordeck.h"
#include "audio/playout_buffer.h"
#include "common/packet_queue.h"
#include "discovery/dnssd_publisher.h"
#include "sync/av_sync.h"

#include <winsock2.h>
#include <windows.h>
#include <ws2tcpip.h>
#include <openssl/pem.h>
#include "airplay/protected_key.h"

extern "C" {
#include <libavcodec/avcodec.h>
#include <libavformat/avformat.h>
}

#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <stdexcept>
#include <string>
#include <utility>
#include <vector>

namespace {

int g_failures = 0;

void expect(bool cond, const char* msg) {
    if (!cond) {
        std::fprintf(stderr, "FAIL: %s\n", msg);
        ++g_failures;
    }
}

std::vector<uint8_t> read_file_bytes(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    if (!in) return {};
    return std::vector<uint8_t>((std::istreambuf_iterator<char>(in)), std::istreambuf_iterator<char>());
}

// Splits a raw Annex-B file into access-unit-like chunks by grouping non-VCL (SPS/PPS/VPS/SEI)
// with the following VCL slice, matching UxPlay's video_process callback contract.
std::vector<std::vector<uint8_t>> split_annexb_packets(const std::vector<uint8_t>& bytes, bool is_h265) {
    std::vector<size_t> starts;
    for (size_t i = 0; i + 4 <= bytes.size(); ++i) {
        if (bytes[i] == 0 && bytes[i + 1] == 0 && bytes[i + 2] == 0 && bytes[i + 3] == 1) {
            starts.push_back(i);
            i += 3;
        }
    }
    std::vector<std::vector<uint8_t>> packets;
    std::vector<uint8_t> current;
    for (size_t idx = 0; idx < starts.size(); ++idx) {
        const size_t begin = starts[idx];
        const size_t end = (idx + 1 < starts.size()) ? starts[idx + 1] : bytes.size();
        if (end <= begin + 4) continue;

        const uint8_t hdr = bytes[begin + 4];
        bool is_vcl = false;
        if (is_h265) {
            const int nalu_type = (hdr >> 1) & 0x3F;
            is_vcl = (nalu_type < 32);
        } else {
            const int nalu_type = hdr & 0x1F;
            is_vcl = (nalu_type >= 1 && nalu_type <= 5);
        }

        current.insert(current.end(), bytes.begin() + static_cast<ptrdiff_t>(begin),
                       bytes.begin() + static_cast<ptrdiff_t>(end));
        if (is_vcl) {
            packets.push_back(std::move(current));
            current.clear();
        }
    }
    if (!current.empty()) {
        packets.push_back(std::move(current));
    }
    return packets;
}

void test_packet_queue() {
    std::puts("[Test] BoundedPacketQueue ordering and overflow bounds...");
    mirrordeck::BoundedPacketQueue<mirrordeck::VideoPacket> q(3, 1024);
    for (uint64_t i = 1; i <= 5; ++i) {
        mirrordeck::VideoPacket p;
        p.sequence = i;
        p.data.assign(100, static_cast<uint8_t>(i));
        expect(q.push(std::move(p)), "queue push succeeds");
    }
    expect(q.size() == 3, "queue bounded to max_packets=3");
    expect(q.dropped_count() == 2, "queue dropped 2 oldest packets");

    auto p1 = q.pop(std::chrono::milliseconds(10));
    auto p2 = q.pop(std::chrono::milliseconds(10));
    auto p3 = q.pop(std::chrono::milliseconds(10));
    expect(p1 && p1->sequence == 3, "first popped sequence is 3");
    expect(p2 && p2->sequence == 4, "second popped sequence is 4");
    expect(p3 && p3->sequence == 5, "third popped sequence is 5");
}

void test_av_sync() {
    std::puts("[Test] AvSyncClock pacing, skew, and discontinuity handling...");
    mirrordeck::AvSyncClock clk;
    const uint64_t t0 = mirrordeck::AvSyncClock::now_ns();
    expect(clk.compute_video_wait_us(1'000'000'000ULL, t0, true) == 0, "low latency first frame wait == 0");
    expect(clk.compute_video_wait_us(1'016'666'667ULL, t0, true) == 0, "low latency mode always waits 0");

    const int64_t smooth_wait = clk.compute_video_wait_us(1'033'333'333ULL, t0, false);
    expect(smooth_wait >= 0 && smooth_wait <= 50'000, "smooth mode wait bounded to [0, 50ms]");

    // Large 10-second jump should cleanly re-anchor without stalling
    const int64_t jump_wait = clk.compute_video_wait_us(11'033'333'333ULL, t0, false);
    expect(jump_wait == 0, "discontinuity re-anchors with 0 wait");

    const double skew = clk.compute_audio_skew_ms(11'033'333'333ULL);
    expect(skew >= -100.0 && skew <= 100.0, "aligned audio skew near zero");

    clk.reset();
    clk.set_playout_delay_ms(220);
    const auto buffered_wait = clk.compute_video_wait_us(1'000'000'000ULL, mirrordeck::AvSyncClock::now_ns(), true);
    expect(buffered_wait >= 210'000 && buffered_wait <= 220'000, "buffered audio also delays first video presentation");
}

void test_audio_playout() {
    std::puts("[Test] Buffered stereo audio under bursty delivery and dropouts...");
    mirrordeck::AudioPlayoutBuffer buffer;
    float samples[] = { 1.f, 0.5f };
    buffer.mix(samples, 1, .5f, -.5f, false);
    expect(samples[0] == .5f && samples[1] == .125f, "volume and stereo balance");
    buffer.mix(samples, 1, 1.f, 0.f, true);
    expect(samples[0] == .3125f && samples[0] == samples[1], "mono downmix");
    constexpr size_t frames = 480;
    float input[frames * 2];
    float output[frames * 2];
    auto push = [&](size_t tick) {
        for (size_t i = 0; i < frames; ++i) {
            input[i * 2] = static_cast<float>(tick * frames + i + 1);
            input[i * 2 + 1] = -input[i * 2];
        }
        buffer.push(input, frames);
    };
    for (size_t tick = 0; tick < 22; ++tick) {
        expect(buffer.render(output, frames) == 0, "startup waits for the complete buffer");
        push(tick);
    }
    for (size_t tick = 0; tick < 500; ++tick) {
        if (tick % 12 == 0) {
            for (size_t packet = 0; packet < 12; ++packet) push(22 + tick + packet);
        }
        expect(buffer.render(output, frames) == frames, "120 ms packet bursts play without gaps");
        expect(output[0] == static_cast<float>(tick * frames + 1) && output[1] == -output[0],
               "stereo samples remain in order across the ring wrap");
    }
    expect(buffer.underruns() == 0 && buffer.dropped_frames() == 0, "normal jitter causes neither gaps nor trimming");
    while (buffer.queued_frames() >= frames) buffer.render(output, frames);
    expect(buffer.render(output, frames) == 0 && buffer.underruns() == 1, "true starvation re-enters buffering");
    for (size_t tick = 0; tick < 21; ++tick) push(tick);
    expect(buffer.render(output, frames) == 0 && output[0] == 0.0f, "output stays silent until re-primed");
    push(21);
    expect(buffer.render(output, frames) == frames && output[0] == 1.0f, "audio resumes continuously after rebuffering");
    buffer.set_target_ms(350);
    expect(buffer.render(output, frames) == 0, "increasing the buffer takes effect during playback");
    buffer.set_target_ms(120);
    expect(buffer.queued_frames() == buffer.target_frames() && buffer.render(output, frames) == frames,
           "an explicit decrease removes the extra delay immediately");
    expect(buffer.recover(120) == 220 && buffer.recover(400) == 450, "adaptive buffer grows with bounded recovery");
    expect(buffer.gain(true, true, 1, 1) == 0 && buffer.gain(false, false, 1, 1) == 0 &&
           buffer.gain(true, false, .5f, .5f) == .25f, "PC enable, mute and volume combine with sender gain");
    buffer.clear();
    for (size_t tick = 0; tick < 130; ++tick) push(tick);
    expect(buffer.queued_frames() <= mirrordeck::AudioPlayoutBuffer::sample_rate && buffer.dropped_frames() > 0,
           "oversized backlog remains bounded");
}

void test_dnssd_txt_parser() {
    std::puts("[Test] DNS-SD TXT record parser...");
    const uint8_t valid[] = {
        11, 'f', 'e', 'a', 't', 'u', 'r', 'e', 's', '=', '0', 'x',
        8,  'p', 'w', '=', 'f', 'a', 'l', 's', 'e'
    };
    std::vector<mirrordeck::TxtEntry> entries;
    expect(mirrordeck::parse_dnssd_txt_record(valid, sizeof(valid), entries), "valid TXT parses");
    expect(entries.size() == 2 && entries[0].key == "features" && entries[0].value == "0x" &&
           entries[1].key == "pw" && entries[1].value == "false", "TXT keys/values match");

    const uint8_t truncated[] = { 20, 'a', '=', 'b' };
    expect(!mirrordeck::parse_dnssd_txt_record(truncated, sizeof(truncated), entries), "truncated TXT rejected");

    const uint8_t empty_key[] = { 3, '=', '1', '2' };
    expect(!mirrordeck::parse_dnssd_txt_record(empty_key, sizeof(empty_key), entries), "empty key TXT rejected");
}

void test_audio_devices() {
    std::puts("[Test] WASAPI audio device enumeration...");
    md_audio_device_info_t devices[16]{};
    int32_t count = 0;
    const int32_t rc = md_list_audio_devices(devices, 16, &count);
    expect(rc == MD_OK, "md_list_audio_devices returns MD_OK");
    std::printf("  Found %d active audio render device(s).\n", count);
}

void test_airplay_loopback() {
    std::puts("[Test] Production AirPlay receiver loopback /info and H.265 capability...");
    md_airplay_config_t cfg{};
    cfg.video.max_width = 3840;
    cfg.video.max_height = 2160;
    cfg.video.max_fps = 60;
    cfg.video.allow_h265 = 1;
    cfg.video.low_latency = 1;
    cfg.video.scaling = MD_SCALING_BICUBIC;
    cfg.pin_mode = MD_PIN_FIRST_TIME;
    cfg.allow_audio_only = 1;
    cfg.allow_mirroring = 1;
    cfg.require_approval = 1;
    cfg.loopback_only = 1;
    cfg.suppress_discovery = 1;

    expect(md_airplay_start(&cfg) == MD_OK, "md_airplay_start loopback succeeds");
    const uint16_t port = md_airplay_get_port();
    expect(port != 0, "AirPlay receiver bound an ephemeral loopback port");

    // Send GET /info RTSP/1.0 over loopback
    SOCKET s = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    expect(s != INVALID_SOCKET, "loopback client socket created");
    sockaddr_in addr{};
    addr.sin_family = AF_INET;
    addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    addr.sin_port = htons(port);
    expect(connect(s, reinterpret_cast<sockaddr*>(&addr), sizeof(addr)) == 0, "connected to AirPlay RTSP listener");

    const DWORD timeout = 3000;
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&timeout), sizeof(timeout));
    const char req[] = "GET /info RTSP/1.0\r\nCSeq: 1\r\nUser-Agent: MirrorDeck-Test\r\n\r\n";
    send(s, req, static_cast<int>(sizeof(req) - 1), 0);

    char buf[4096]{};
    const int n = recv(s, buf, sizeof(buf) - 1, 0);
    expect(n > 0 && std::strncmp(buf, "RTSP/1.0 200 ", 13) == 0, "RTSP /info returned 200 OK");

    // Verify 2-second heartbeat POST /feedback does not jump to a NULL callback
    const char fb_req[] = "POST /feedback RTSP/1.0\r\nCSeq: 2\r\nUser-Agent: MirrorDeck-Test\r\n\r\n";
    send(s, fb_req, static_cast<int>(sizeof(fb_req) - 1), 0);
    std::memset(buf, 0, sizeof(buf));
    const int n2 = recv(s, buf, sizeof(buf) - 1, 0);
    closesocket(s);
    expect(n2 > 0 && std::strncmp(buf, "RTSP/1.0 200 ", 13) == 0, "RTSP /feedback heartbeat returned 200 OK");

    expect(md_airplay_stop() == MD_OK, "md_airplay_stop succeeds");
    expect(md_airplay_is_running() == 0, "AirPlay reports not running after stop");

    // R2: Audio-only receiver mode (allow_mirroring = 0, allow_audio_only = 1) starts independently
    cfg.allow_mirroring = 0;
    cfg.allow_audio_only = 1;
    expect(md_airplay_start(&cfg) == MD_OK, "md_airplay_start audio-only mode succeeds");
    expect(md_airplay_get_port() != 0 && md_airplay_is_running() == 1, "Audio-only AirPlay binds port cleanly");
    expect(md_airplay_stop() == MD_OK && md_airplay_is_running() == 0, "Audio-only AirPlay stops cleanly");

    // R5: Fixed password mode (MD_PIN_PASSWORD) starts and binds cleanly
    cfg.allow_mirroring = 1;
    cfg.pin_mode = MD_PIN_PASSWORD;
    std::snprintf(cfg.password, sizeof(cfg.password), "%s", "2468");
    expect(md_airplay_start(&cfg) == MD_OK, "md_airplay_start fixed password mode succeeds");
    expect(md_airplay_get_port() != 0 && md_airplay_is_running() == 1, "Fixed password AirPlay binds port cleanly");
    expect(md_airplay_stop() == MD_OK && md_airplay_is_running() == 0, "Fixed password AirPlay stops cleanly");
}

void test_dnssd_registration_both_backends() {
    std::puts("[Test] DNS-SD AirPlay/RAOP registration (Bonjour + Windows DNS-SD fallback)...");
    mirrordeck::AirPlayServiceRecords recs{};
    recs.airplay_name = "MirrorDeck-SelfTest";
    recs.raop_name = "020000000001@MirrorDeck-SelfTest";
    recs.airplay_port = 47991;
    recs.raop_port = 47991;
    const uint8_t ap_txt[] = {
        26, 'd','e','v','i','c','e','i','d','=','0','2',':','0','0',':','0','0',':','0','0',':','0','0',':','0','1',
        14, 'f','e','a','t','u','r','e','s','=','0','x','5','A','7',
        8,  'p','w','=','f','a','l','s','e'
    };
    recs.airplay_txt.assign(ap_txt, ap_txt + sizeof(ap_txt));
    recs.raop_txt.assign(ap_txt, ap_txt + sizeof(ap_txt));

    mirrordeck::DnsSdPublisher pub;
    // Always test Windows DNS-SD API explicitly
    bool win_ok = pub.start(recs, true, nullptr);
    expect(win_ok && pub.backend() == MD_DISCOVERY_WINDOWS_DNSSD, "Windows DNS-SD registers _airplay._tcp and _raop._tcp");
    pub.stop();
    expect(!pub.is_active(), "Windows DNS-SD deregisters cleanly");

    // If Bonjour is running on this machine, also verify Bonjour path
    if (mirrordeck::is_bonjour_service_running()) {
        bool bonjour_ok = pub.start(recs, false, nullptr);
        expect(bonjour_ok && pub.backend() == MD_DISCOVERY_BONJOUR, "Bonjour registers _airplay._tcp and _raop._tcp");
        pub.stop();
        expect(!pub.is_active(), "Bonjour deregisters cleanly");
    }
}

void test_recorded_airplay_replay(const std::filesystem::path& fixtures_dir) {
    const auto portrait_path = fixtures_dir / "airplay-portrait-720x1280.h264";
    const auto landscape_path = fixtures_dir / "airplay-landscape-1280x720.h264";
    const auto hevc_path = fixtures_dir / "airplay-hevc-1280x720.hevc";
    if (!std::filesystem::exists(portrait_path) || !std::filesystem::exists(landscape_path)) {
        std::puts("[Skip] Annex-B replay fixtures not found; generate them with scripts/run-native-tests.ps1.");
        return;
    }

    std::puts("[Test] Recorded AirPlay Annex-B replay + mid-stream rotation/resize (D3D11VA & Software)...");
    const auto p_bytes = read_file_bytes(portrait_path);
    const auto l_bytes = read_file_bytes(landscape_path);
    const auto p_pkts = split_annexb_packets(p_bytes, false);
    const auto l_pkts = split_annexb_packets(l_bytes, false);
    expect(!p_pkts.empty() && !l_pkts.empty(), "Annex-B H.264 replay fixtures split into packets");

    std::vector<std::pair<int, int>> observed_sizes;
    md_callbacks_t cb{};
    cb.ctx = &observed_sizes;
    cb.on_video_size_changed = [](void* ctx, int32_t w, int32_t h) {
        static_cast<std::vector<std::pair<int, int>>*>(ctx)->emplace_back(w, h);
    };
    md_shutdown();
    expect(md_init("MirrorDeck-ReplayTest", "", &cb) == MD_OK, "re-init with size callback");

    // Run 1: Hardware D3D11VA decode with mid-stream portrait -> landscape size change & Fill mode
    md_video_settings_t vs{};
    vs.max_width = 1920; vs.max_height = 1080; vs.max_fps = 60;
    vs.allow_h265 = 1; vs.low_latency = 1; vs.scaling = MD_SCALING_LANCZOS;
    vs.force_software_decode = 0; vs.fill_mode = 1;

    expect(md_replay_begin(nullptr, &vs, 1) == MD_OK, "md_replay_begin (HW) succeeds");
    uint64_t ts = 1'000'000'000ULL;
    for (const auto& pkt : p_pkts) {
        expect(md_replay_push_video(0, pkt.data(), static_cast<int32_t>(pkt.size()), ts, ts) == MD_OK, "push portrait H.264");
        ts += 16'666'667ULL;
    }
    for (const auto& pkt : l_pkts) {
        expect(md_replay_push_video(0, pkt.data(), static_cast<int32_t>(pkt.size()), ts, ts) == MD_OK, "push landscape H.264");
        ts += 16'666'667ULL;
    }
    md_replay_flush();

    // Verify screenshot capture directly from GPU intermediate texture
    const auto png_path = fixtures_dir / "replay-screenshot.png";
    expect(md_screenshot(png_path.wstring().c_str()) == MD_OK, "WIC PNG screenshot succeeds");
    expect(std::filesystem::exists(png_path) && std::filesystem::file_size(png_path) > 100, "PNG screenshot file non-empty");

    const auto mp4 = fixtures_dir / "recording-test.mp4";
    expect(md_record(mp4.wstring().c_str()) == MD_OK, "start MP4 recording");
    for (size_t n = 0; n < std::min<size_t>(12, p_pkts.size()); ++n) {
        Sleep(35);
        md_replay_push_video(0, p_pkts[n].data(), static_cast<int>(p_pkts[n].size()), ts, ts);
    }
    expect(md_record(nullptr) == MD_OK, "finalize MP4");
    AVFormatContext* movie = nullptr;
    bool valid = avformat_open_input(&movie, mp4.string().c_str(), nullptr, nullptr) == 0 &&
        avformat_find_stream_info(movie, nullptr) >= 0 && movie->nb_streams >= 1 &&
        movie->streams[0]->codecpar->codec_id == AV_CODEC_ID_H264 && movie->streams[0]->nb_frames > 1 &&
        (movie->nb_streams == 1 || movie->streams[1]->codecpar->codec_id == AV_CODEC_ID_AAC);
    expect(valid, "MP4 reopens with multiple H.264 frames");
    avformat_close_input(&movie);

    expect(md_attach_clean_feed(nullptr, 0x00FF00u) == MD_OK, "md_attach_clean_feed headless check succeeds");
    md_detach_clean_feed();

    md_stats_t hw_stats{};
    expect(md_replay_end(&hw_stats) == MD_OK, "md_replay_end (HW) succeeds");
    const auto stale = fixtures_dir / "stale.png";
    expect(md_screenshot(stale.wstring().c_str()) != MD_OK, "disconnected receiver must not expose the previous screenshot");
    expect(hw_stats.hardware_decode == 1, "HW replay used D3D11VA");
    expect(hw_stats.frames_decoded >= p_pkts.size() + l_pkts.size() - 2, "HW replay decoded all frames");
    expect(hw_stats.last_frame_checksum != 0, "HW replay produced non-zero frame checksum");
    expect(observed_sizes.size() >= 2 &&
           observed_sizes[0].first == 720 && observed_sizes[0].second == 1280 &&
           observed_sizes[1].first == 1280 && observed_sizes[1].second == 720,
           "mid-stream resolution change 720x1280 -> 1280x720 observed cleanly");

    // Run 2: Deterministic repeat check + software decode fallback verification
    observed_sizes.clear();
    vs.force_software_decode = 1;
    vs.scaling = MD_SCALING_BICUBIC;
    vs.rotation_degrees = 90;
    expect(md_replay_begin(nullptr, &vs, 1) == MD_OK, "md_replay_begin (SW fallback) succeeds");
    for (const auto& pkt : p_pkts) {
        expect(md_replay_push_video(0, pkt.data(), static_cast<int32_t>(pkt.size()), ts, ts) == MD_OK, "push portrait SW");
        ts += 16'666'667ULL;
    }
    for (const auto& pkt : l_pkts) {
        expect(md_replay_push_video(0, pkt.data(), static_cast<int32_t>(pkt.size()), ts, ts) == MD_OK, "push landscape SW");
        ts += 16'666'667ULL;
    }
    md_stats_t sw_stats{};
    expect(md_replay_end(&sw_stats) == MD_OK, "md_replay_end (SW) succeeds");
    expect(sw_stats.hardware_decode == 0, "SW replay used software decoder fallback");
    expect(sw_stats.frames_decoded >= p_pkts.size() + l_pkts.size() - 2, "SW replay decoded all frames");
    expect(sw_stats.last_frame_checksum != 0, "SW replay produced non-zero checksum");
    expect(observed_sizes.size() >= 2 &&
           observed_sizes[0].first == 720 && observed_sizes[0].second == 1280 &&
           observed_sizes[1].first == 1280 && observed_sizes[1].second == 720,
           "SW fallback handled mid-stream size change cleanly");

    // The same stream can leave troubleshooting mode without restarting the engine.
    expect(md_replay_begin(nullptr, &vs, 0) == MD_OK, "start decoder mode transition");
    for (const auto& pkt : p_pkts) md_replay_push_video(0, pkt.data(), static_cast<int>(pkt.size()), ts, ts);
    vs.force_software_decode = 0;
    md_set_video_settings(&vs);
    for (const auto& pkt : l_pkts) md_replay_push_video(0, pkt.data(), static_cast<int>(pkt.size()), ts, ts);
    md_stats_t auto_stats{};
    md_replay_end(&auto_stats);
    expect(auto_stats.hardware_decode && auto_stats.width == 1280, "automatic GPU mode recovers after CPU override");

    // Run 3: H.265 Annex-B replay if present
    if (std::filesystem::exists(hevc_path)) {
        const auto h_bytes = read_file_bytes(hevc_path);
        const auto h_pkts = split_annexb_packets(h_bytes, true);
        vs.force_software_decode = 0;
        vs.rotation_degrees = 0;
        expect(md_replay_begin(nullptr, &vs, 1) == MD_OK, "md_replay_begin (HEVC) succeeds");
        for (const auto& pkt : h_pkts) {
            expect(md_replay_push_video(1, pkt.data(), static_cast<int32_t>(pkt.size()), ts, ts) == MD_OK, "push HEVC packet");
            ts += 16'666'667ULL;
        }
        md_stats_t hevc_stats{};
        expect(md_replay_end(&hevc_stats) == MD_OK, "md_replay_end (HEVC) succeeds");
        expect(hevc_stats.codec == MD_CODEC_H265 && hevc_stats.width == 1280 && hevc_stats.height == 720,
               "HEVC Annex-B replay decoded 1280x720 H.265");
        expect(hevc_stats.last_frame_checksum != 0, "HEVC replay produced non-zero checksum");
    }
}

} // namespace

int main(int argc, char** argv) {
    expect(md_get_abi_version() == MD_ABI_VERSION, "ABI version matches header");
    expect(md_init("MirrorDeck-NativeTest", "", nullptr) == MD_OK, "md_init succeeds");

    test_packet_queue();
    test_av_sync();
    test_dnssd_txt_parser();
    // Exercise the real DPAPI key store without advertising a receiver.
    {
        char folder[MAX_PATH], path[MAX_PATH];
        expect(GetTempPathA(MAX_PATH, folder) && GetTempFileNameA(folder, "mdk", 0, path), "temporary key file");
        EVP_PKEY* key = EVP_PKEY_Q_keygen(nullptr, nullptr, "ED25519");
        expect(key && md_save_key(path, key), "save protected receiver identity");
        EVP_PKEY* restored = md_load_key(path);
        expect(restored && EVP_PKEY_eq(key, restored) == 1, "reload receiver identity");
        EVP_PKEY_free(restored);
        FILE* old = fopen(path, "wb");
        expect(old && PEM_write_PrivateKey(old, key, nullptr, nullptr, 0, nullptr, nullptr) == 1, "create legacy test key");
        fclose(old);
        restored = md_load_key(path);
        expect(restored && EVP_PKEY_eq(key, restored) == 1, "migrate legacy identity");
        EVP_PKEY_free(restored);
        EVP_PKEY_free(key);
        std::ifstream saved(path, std::ios::binary);
        expect(saved.peek() != '-', "no PEM on disk after migration");
        saved.close();
        DeleteFileA(path);
    }
    test_audio_devices();
    test_audio_playout();
    test_airplay_loopback();
    test_dnssd_registration_both_backends();

    if (argc >= 2) {
        test_recorded_airplay_replay(argv[1]);
    }

    md_shutdown();

    if (g_failures == 0) {
        std::puts("ALL NATIVE TESTS PASSED.");
        return 0;
    }
    std::fprintf(stderr, "NATIVE TESTS FAILED (%d failure(s)).\n", g_failures);
    return 1;
}
