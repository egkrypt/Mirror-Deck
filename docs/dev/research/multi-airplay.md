# Multi-Device Architecture & Multi-AirPlay Research

## Overview

Mirror Deck v1.2 upgrades `SessionManager` (`src/MirrorDeck.Core/SessionManager.cs`) from a single global foreground slot (`SessionInfo? current`) to a concurrent thread-safe session list (`IReadOnlyList<SessionInfo> Active`) keyed by unique `RunId`.

### Supported Concurrent Matrix in 1.2.0-beta.1

| Combination | Supported? | Notes |
| --- | --- | --- |
| Multiple Android USB/Wi-Fi devices | Yes | Distinct ADB serials (`--serial=<serial>`) each launch an independent `scrcpy` child process and embedded `AndroidViewer` window (`ProcessRunner.Run(..., onStarted)`). |
| Android + VR Headset | Yes | Separate ADB serials tracked independently under `SessionKind.Android` and `SessionKind.Headset`. Same serial in both tabs at once is rejected cleanly. |
| Android / VR + 1 AirPlay or Miracast | Yes | Avalonia Android/VR sessions and the WPF/native receiver run concurrently in separate processes (`scrcpy` + `MirrorDeck.Receiver` / `MirrorDeck.Engine.exe`). |
| Duplicate cast of the same ADB serial | Rejected | `SessionManager.TryStart` prevents two concurrent sessions targeting the same `DeviceId`. |
| AirPlay + Miracast at the same time | Rejected | Both share `MainWindow.activePlayer` and receiver state on the WPF receiver process (`SessionManager.TryStart` enforces mutual exclusion). |
| Multiple simultaneous AirPlay receivers | Documented / Not enabled | Single-instance native engine constraint (see below). |

## Why AirPlay Is Single-Client per Instance

Inspection of the native C++ layer and bundled UxPlay 1.74 integration shows three architectural singletons:

1. **Process-wide `EngineState` singleton (`src/MirrorDeck.Native/core/mirrordeck_api.cpp`)**:
   - `mirrordeck::engine()` returns a single function-local `static EngineState state;` owning one `VideoRenderer`, one `VideoDecoder`, one `AudioEngine`, and one `AirPlayReceiver` (`airplay`).
   - All C ABI entry points (`md_init`, `md_start_airplay`, `md_attach_window`, etc.) operate on this singleton, and `md_callbacks_t` callbacks do not carry a receiver-instance ID.

2. **Single UxPlay `raop_t*` instance (`src/MirrorDeck.Native/airplay/airplay_receiver.cpp`)**:
   - `AirPlayReceiver::start()` initializes one `raop_init(&cbs)` + `raop_init2(raop_, 0, device_id.c_str(), keyfile.c_str())` and starts one HTTP/RAOP listener (`raop_start_httpd`).
   - With `nohold = 0`, secondary AirPlay `/info` probes do not kick the active mirroring client, and `MirrorDeck.Native` maintains a single `connected_client_id_` + active decoder/renderer pipeline.

3. **Shared host identity & network ports**:
   - `AirPlayReceiver::load_or_create_hw_addr` persists one MAC address in `<data_dir>/device_id.txt` and FairPlay/pairing keys in `<data_dir>/airplay.key`.
   - `md_airplay_config_t` binds a configured/ephemeral `raop_port`, `mirror_port`, and `udp_ports[3]` and publishes one `_airplay._tcp` + `<MAC>@<name>._raop._tcp` record pair via Windows DNS-SD.

## Requirements for Supporting N Concurrent AirPlay Receivers in a Future Release

If multi-iPhone concurrent AirPlay mirroring is prioritized later, two clean approaches exist:

1. **Multi-process engine workers (lowest risk, reuses existing isolation)**:
   - Spawn one `MirrorDeck.Engine.exe` process + `PlayerWindow` per receiver slot (e.g., `"Mirror Deck (1)"`, `"Mirror Deck (2)"`).
   - Assign each slot an isolated subdirectory (`<data_dir>/airplay-slot-N/`) so each generates its own locally-administered MAC in `device_id.txt` and `airplay.key`.
   - Bind non-overlapping TCP (`raop_port`, `mirror_port`) and UDP timing/audio port ranges per slot (already parameterized in `md_airplay_config_t`) and add matching firewall coverage.
   - Manage a pool of `EngineHost` + `PlayerWindow` instances in `MainWindow` keyed by `Guid RunId`.

2. **Multi-instance `MirrorDeck.Native` refactor (higher risk)**:
   - Replace static `engine()` with an opaque handle (`md_engine_t*`) passed to all C ABI functions and callbacks, plus multiple WASAPI `IAudioClient` streams and D3D11 swapchains in one process. Not warranted while each scrcpy/engine process already isolates crashes cleanly via Win32 job objects.
