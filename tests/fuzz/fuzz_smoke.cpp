#include "mirrordeck.h"
#include "discovery/dnssd_publisher.h"

#include <cstdio>
#include <cstdint>
#include <random>
#include <vector>

// Deterministic parser & packet fuzz smoke runner (also see libFuzzer targets in this folder).
int main() {
    std::mt19937_64 rng(0x4D4952524F52444BULL);

    // 1. Fuzz DNS-SD TXT parser with 20,000 malformed and random buffers
    std::vector<mirrordeck::TxtEntry> entries;
    std::vector<uint8_t> buf;
    for (int i = 0; i < 20000; ++i) {
        const size_t len = static_cast<size_t>(rng() % 512);
        buf.resize(len);
        for (size_t j = 0; j < len; ++j) {
            buf[j] = static_cast<uint8_t>(rng() & 0xFF);
        }
        (void)mirrordeck::parse_dnssd_txt_record(buf.data(), buf.size(), entries);
    }

    // 2. Fuzz Annex-B video packet ingress with 2,000 corrupted / bad-decrypt / random buffers
    md_init("MirrorDeck-Fuzz", "", nullptr);
    md_video_settings_t vs{};
    vs.max_width = 1280; vs.max_height = 720; vs.max_fps = 60;
    vs.force_software_decode = 1;
    md_replay_begin(nullptr, &vs, 0);

    for (int i = 0; i < 2000; ++i) {
        const size_t len = static_cast<size_t>(rng() % 2048);
        buf.resize(len);
        for (size_t j = 0; j < len; ++j) {
            buf[j] = static_cast<uint8_t>(rng() & 0xFF);
        }
        if (len >= 5 && (i % 3 == 0)) {
            // Prefix with valid Annex-B start code so packet reaches FFmpeg parser
            buf[0] = 0; buf[1] = 0; buf[2] = 0; buf[3] = 1;
        }
        (void)md_replay_push_video(i % 2, buf.data(), static_cast<int32_t>(buf.size()), 0, 0);
    }

    md_replay_end(nullptr);
    md_shutdown();
    std::puts("FUZZ SMOKE PASSED (20,000 TXT + 2,000 Annex-B malformed inputs, 0 crashes).");
    return 0;
}
