#include <cstdio>
#include <cstring>
#include <memory>

#include "raop.h"

namespace {
void receive_audio(void*, raop_ntp_t*, audio_decode_struct*) {}
void receive_video(void*, raop_ntp_t*, video_decode_struct*) {}
void reject_stream(void*, char*, char*, char*, bool* allow) { *allow = false; }
double initial_volume(void*) { return 0.0; }
} // namespace

#ifdef __MINGW32__
int test_loopback_info(raop_t* receiver);
#endif

int main(int argc, char** argv) {
    const bool loopback_info = argc == 2 && std::strcmp(argv[1], "--loopback-info") == 0;
    if (argc != 1 && !loopback_info) {
        std::fputs("Usage: MirrorDeck.UxPlayProbe [--loopback-info]\n", stderr);
        return 2;
    }
    raop_callbacks_t callbacks{};
    callbacks.audio_process = receive_audio;
    callbacks.video_process = receive_video;
    callbacks.report_client_request = reject_stream;
    callbacks.audio_set_client_volume = initial_volume;
    auto* core = raop_init(&callbacks);
    if (!core) {
        std::fputs("UxPlay raop_init failed.\n", stderr);
        return 1;
    }
    // Only the offline initialization probe uses a deterministic, disposable key.
    // UxPlay's destructor requires successful second-stage initialization.
    if (raop_init2(core, 0, "02:00:00:00:00:01", "") != 0) {
        std::fputs("UxPlay raop_init2 failed.\n", stderr);
        return 1;
    }
    const std::unique_ptr<raop_t, decltype(&raop_destroy)> receiver(core, raop_destroy);
    if (raop_is_running(receiver.get()))
        return 1;
#ifdef __MINGW32__
    if (loopback_info)
        return test_loopback_info(receiver.get());
#else
    if (loopback_info)
        return 2;
#endif
    std::puts("UxPlay core initialized successfully. No receiver or responder started.");
}
