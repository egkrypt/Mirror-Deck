// Standalone libFuzzer target for AirPlay Annex-B H.264/H.265 packet decoder ingress.
// Build with clang++ -fsanitize=fuzzer,address -std=c++20 fuzz_annexb.cpp -lMirrorDeck.Native
#include "mirrordeck.h"
#include <cstddef>
#include <cstdint>

namespace {
struct FuzzInit {
    FuzzInit() {
        md_init("Fuzz", "", nullptr);
        md_video_settings_t vs{};
        vs.max_width = 1280; vs.max_height = 720; vs.max_fps = 60;
        vs.force_software_decode = 1;
        md_replay_begin(nullptr, &vs, 0);
    }
    ~FuzzInit() {
        md_replay_end(nullptr);
        md_shutdown();
    }
};
} // namespace

extern "C" int LLVMFuzzerTestOneInput(const uint8_t* data, size_t size) {
    static FuzzInit init;
    if (size < 2 || size > 65536) return 0;
    const int32_t is_h265 = data[0] & 1;
    (void)md_replay_push_video(is_h265, data + 1, static_cast<int32_t>(size - 1), 0, 0);
    return 0;
}
