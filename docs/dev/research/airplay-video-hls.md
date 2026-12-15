# AirPlay Video Casting (HLS / URL Playback) Evaluation (X1)

## Decision

**Status: DEFERRED** for Mirror Deck v1.2.0-beta.1. Mirror Deck continues to support **AirPlay Screen Mirroring** and **Audio-Only AirPlay (`R2`)** cleanly without external GStreamer dependencies.

## Verified Technical Findings

1. **Bundled UxPlay 1.74 supports HLS video only via GStreamer (`playbin`)**:
   - Inspection of `.deps/UxPlay/uxplay.cpp` and `.deps/UxPlay/lib/raop_handlers.h` shows `-hls` mode supports non-DRM HTTP Live Streaming video (such as AirPlay from the YouTube app) by feeding playlist URLs and playback control callbacks (`on_video_play`, `on_video_scrub`, `on_video_rate`, `on_video_stop`, `on_video_acquire_playback_info`) to a GStreamer `playbin` pipeline (`gst_hls_position_id`, `video_renderer_hls_ready`).

2. **Mirror Deck intentionally builds UxPlay without GStreamer**:
   - `src/MirrorDeck.Native/CMakeLists.txt` explicitly compiles only UxPlay's static core libraries (`mdnsd`, `llhttp`, `playfair`, `fairplay_v2`, `airplay`) and renders video/audio through **FFmpeg 7.1 LGPL + D3D11VA (`VideoDecoder` / `VideoRenderer`) + WASAPI (`AudioEngine`)**.
   - In `src/MirrorDeck.Native/airplay/airplay_receiver.cpp`:
     - AirPlay feature bit `0` (`dnssd_set_airplay_features(dnssd_, 0, 0)`) disables HLS video casting advertisement.
     - `cb_on_video_play`, `cb_on_video_scrub`, `cb_on_video_rate`, `cb_on_video_stop`, and `cb_on_video_acquire_playback_info` are registered as no-op stubs.

3. **Why GStreamer is not added & what native FFmpeg HLS requires**:
   - Bundling GStreamer runtimes and plugins (`gst-plugins-base/good/bad/ugly`) would bloat the installer substantially, alter third-party licensing surface (`GPL`/`LGPL` plugin separation already audited in `THIRD-PARTY-NOTICES.md`), and bypass Mirror Deck's zero-copy D3D11VA/Clean Feed renderer.
   - Supporting HLS natively inside `MirrorDeck.Native` requires building an HTTP/TLS HLS playlist/segment fetcher (`on_video_play` URL handling), connecting `libavformat`'s HLS demuxer into `VideoDecoder` + `AudioEngine`, and tracking seek/rate/position state for `on_video_acquire_playback_info`.
   - Even with HLS enabled, DRM-protected Apple TV / FairPlay streaming video cannot be decrypted via third-party open receivers.
