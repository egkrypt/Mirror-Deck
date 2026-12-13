# Phase 0 report

The approved build targets Windows 10 22H2 and Windows 11 on x64 and ARM64. The receiver design uses built-in AirPlay and Miracast on the local network. MirrorDeck development builds are unsigned. The prototypes in this directory are for testing the Windows dependencies before joining them into a receiver.

## Verification on the development PC

The host runs Windows 11 x64 with an NVIDIA GeForce RTX 3050 and an Ethernet connection. Windows identifies the Ethernet network as Public. Bonjour is running and Windows Firewall has inbound blocking enabled on all profiles.

| Brief item | Result |
|---|---|
| 1. Local .NET 10 and WPF | **Pass.** SDK 10.0.404 installed in `.dotnet` and pinned by `global.json`. x64 and ARM64 WPF builds completed with zero warnings and errors. The x64 launch smoke test exited successfully. ARM64 needs a runtime test on an ARM64 PC. |
| 2. H.264/H.265 GPU playback | **Pass on x64.** The pinned FFmpeg 7.1.6 build presented every frame in both 4K60 fixtures through D3D11VA and the WPF-hosted swapchain. |
| 3. AAC-ELD/ALAC on WASAPI | **Pass on x64.** FFmpeg decoded both samples and the default render endpoint consumed the full PCM output in shared event mode. |
| 4. DNS-SD | **Partial.** Bonjour confirmed `_mirrordeck-probe._tcp` registration using the installed Apple responder. The native Windows alternative builds. A loopback test validated AirPlay and RAOP TXT payloads. Publishing the final records and browsing them from another device are open, along with testing the Windows registration path. |
| 5. UxPlay core | **Pass for MinGW x64.** Built the pinned UxPlay `lib/` with OpenSSL 3.6.5 and libplist 2.7.0. The core initialized without GStreamer and answered an RTSP `/info` request over loopback. |
| 6. Live iPhone | **Open.** The UxPlay-to-renderer integration and same-LAN device check are pending. |
| 7. Firewall and coexistence | **Partial.** Existing Bonjour allow rules were visible for Public and Private profiles. MirrorDeck's future Private-profile rules still need testing with a receiver and sender. |
| 8. Miracast API and packaging | **Partial.** The unpackaged app reported `MiracastNotSupported` and `NotListening`. `CreateSessionAsync(null)` succeeded. `StartAsync` reported `UnknownFailure` with `0x80070057`. DISM requires elevation for the optional feature query here. The MSIX comparison and Wireless Display requirement stay open. |
| 9. Live Smart View | **Blocked by hardware.** The PC reports no physical Wi-Fi adapter. Test receiver startup and a Samsung Smart View connection on a Wi-Fi Direct-capable Windows PC. |

## Local media results

| Test | Frames presented | Wall time | Process CPU time |
|---|---:|---:|---:|
| H.264 3840 × 2160 at 60 fps | 240 / 240 | 3.99 s | 0.12 s |
| H.265 Main 10 3840 × 2160 at 60 fps | 240 / 240 | 4.00 s | 0.39 s |
| H.265 Main 10 3840 × 2160 at 60 fps, longer sample | 720 / 720 | 12.00 s | 0.86 s |

The 12-second H.265 run peaked at 25.05% on the Windows Video Decode engine and 7.56% on the 3D engine across five one-second samples. The native probe passes FFmpeg's D3D11 decode texture directly to the video processor. The local fixtures were synthetic. Live latency, frame pacing over Wi-Fi and long-duration performance remain open.

WASAPI consumed 96,000 stereo PCM frames from ALAC and 144,336 stereo PCM frames from AAC-ELD at 48 kHz. The probe session was muted for both tests. Audio/video sync with a live stream remains open.

## Reproduce the native probes

Use the MSYS2 UCRT64 toolchain for the x64 probes. Install `make`, `diffutils`, `mingw-w64-ucrt-x86_64-gcc`, `mingw-w64-ucrt-x86_64-nasm`, `mingw-w64-ucrt-x86_64-libplist`, `mingw-w64-ucrt-x86_64-pkgconf` and `mingw-w64-ucrt-x86_64-ninja`. Use OpenSSL 3 in that toolchain. This run used the [MSYS2 OpenSSL 3.6.5 archive](https://repo.msys2.org/mingw/ucrt64/mingw-w64-ucrt-x86_64-openssl-3.6.5-1-any.pkg.tar.zst).

- Check out [UxPlay `dcbeb07`](https://github.com/FDH2/UxPlay/tree/dcbeb072d537521037d9a3f99e9ce00cf0a93b71) at `.deps/UxPlay`.
- Extract [FFmpeg 7.1.6](https://ffmpeg.org/releases/ffmpeg-7.1.6.tar.xz) at `.deps/ffmpeg-7.1.6`. Its SHA-256 is `d1406dea139dba8b99409d78222272fe25fe30cc5dad7e11c70874f45e4ed17f`.
- From the UCRT64 shell, run `bash spikes/ffmpeg-build.sh .deps/ffmpeg-7.1.6 .deps/ffmpeg-install`. For a checkout containing spaces, use the short drive alias of the checkout for this command, then remove the alias after the build. The resulting FFmpeg probe build uses LGPL configuration and local file input.
- Build the x64 WPF app as shown in the [project README](../README.md). Run `spikes/build-native.ps1` with CMake on `PATH` or pass `-CMake` with its path. Pass `-MinGW`, `-FFmpegRoot` or `-UxPlayRoot` if using custom locations. The script stages the x64 playback DLL and runtime beside the app.
- Run `artifacts/phase0/windows/MirrorDeck.DiscoveryProbe.exe` to register a temporary generic DNS-SD record. Press Enter to remove it. The program uses Bonjour when its service is running and Windows DNS-SD otherwise.
- Run `artifacts/phase0/uxplay/MirrorDeck.UxPlayProbe.exe` with the MinGW `bin` directory on `PATH` to test the UxPlay core and pairing initialization. Add `--loopback-info` to also verify RTSP display capabilities and the two TXT payloads.

## Test inputs

Open a local H.264 or H.265 file with **Open test video**. The prototype uses FFmpeg D3D11VA, a D3D11 video processor and a flip-model swapchain in a WPF `HwndHost`. The status line reports frame submissions, elapsed time and process CPU time. For automation use `MirrorDeck.App.exe --play-test <input> <report>`. The fixtures from this run are under `artifacts/phase0`.

Run `artifacts/phase0/windows/MirrorDeck.AudioProbe.exe <input>` to decode AAC-ELD or ALAC and submit PCM to the default shared WASAPI render endpoint. The probe mutes its own session by default. Add `--audible` to hear the sample. The external AAC-ELD fixture is from the [FFmpeg FATE AAC suite](https://fate-suite.ffmpeg.org/aac/er_eld1001np_44_ep0.mp4). Use a short excerpt of 30 seconds or less.

The x64 WPF app also supports `--smoke` for launch-and-exit and `--miracast-status <report>` for capability diagnostics. For a packaging comparison on supported hardware, capture that status once unpackaged and once with package identity. Repeat receiver startup and the Smart View connection with the Wireless Display feature absent and installed.

### Regenerate fixtures

These commands use an FFmpeg CLI with NVIDIA hardware encoding. The decoder is built separately with the pinned LGPL setup above.

```powershell
New-Item -ItemType Directory -Path artifacts/phase0 -Force | Out-Null
ffmpeg -y -f lavfi -i 'testsrc2=size=3840x2160:rate=60' -t 4 -c:v h264_nvenc -pix_fmt yuv420p artifacts/phase0/h264-4k60.mp4
ffmpeg -y -f lavfi -i 'testsrc2=size=3840x2160:rate=60' -t 4 -c:v hevc_nvenc -pix_fmt p010le artifacts/phase0/hevc-4k60.mp4
ffmpeg -y -stream_loop 2 -i artifacts/phase0/hevc-4k60.mp4 -c:v copy artifacts/phase0/hevc-4k60-counters.mp4
ffmpeg -y -f lavfi -i 'sine=frequency=440:sample_rate=44100:duration=2' -c:a alac artifacts/phase0/tone-alac.m4a
curl.exe --fail --location --output artifacts/phase0/aac-eld.mp4 https://fate-suite.ffmpeg.org/aac/er_eld1001np_44_ep0.mp4
ffmpeg -y -i artifacts/phase0/aac-eld.mp4 -t 3 -c:a copy artifacts/phase0/aac-eld-short.mp4
```
