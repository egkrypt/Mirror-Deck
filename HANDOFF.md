# Start here for 1.1

Read [the current handoff](docs/HANDOFF-1.1.md), [test matrix](docs/TEST-REPORT-1.1.md) and [release decisions](docs/DECISIONS.md). The notes below describe older builds. The local preview uses scripts/stage-preview.ps1. The release script is now CI-only.

# Mirror Deck handoff

**1.0.0-beta.1 · Krypt Technologies** — Start with [test coverage and open items](docs/TESTING.md), [security](SECURITY.md), [build instructions](docs/BUILD.md) and [release milestones](https://github.com/egkrypt/Mirror-Deck/milestones). The supported installer is installer/MirrorDeck.iss and the release command is scripts/build-release.ps1. WiX and MSIX were experiments and have not been validated for distribution. The portable script is a developer helper.

The private-network checks, approval and pairing protection, resizable video overlay, continuous audio controls, complete light theme, GitHub packaging and installer supersede the earlier notes. Use the GitHub release assets, including the full source archive. Never upload artifacts, data files, logs or signing materials to the Git tree.

## Historical baseline

## Product and scope

MirrorDeck is a GPL-3.0 Windows wireless-display receiver for built-in AirPlay (iPhone, iPad, Mac) and built-in Miracast (Samsung Smart View and other Miracast-capable Android phones) with **no app installed on the phone**. AirPlay works over the local network (Ethernet or Wi-Fi). Miracast requires a Windows Wi-Fi adapter and driver supporting Wi-Fi Direct reception. Targets: Windows 10 22H2 and Windows 11 on x64 and ARM64. Development builds are unsigned.

See [docs/PROJECT-PLAN.md](docs/PROJECT-PLAN.md) for the full approved v2 specification and [docs/SETUP-AND-COMPATIBILITY.md](docs/SETUP-AND-COMPATIBILITY.md) for user setup and troubleshooting.

## Completed and verified

- **Production Native Engine (`src/MirrorDeck.Native/`):**
  - Stable C ABI (`include/mirrordeck.h`) compiled as hardened `MirrorDeck.Native.dll` (x64 MinGW UCRT64 with `-fstack-protector-strong`, `-D_FORTIFY_SOURCE=2`, ASLR, DEP, high-entropy VA; MSVC `/GS /guard:cf /CETCOMPAT` ready).
  - Separated input sources (local files, UxPlay AirPlay compressed callbacks, Miracast shared D3D11 textures) feeding a single `VideoDecoder` + `VideoRenderer` pipeline.
  - Zero-copy FFmpeg 7.1.6 D3D11VA hardware decoding + automatic/forced software fallback with GPU HLSL YUV→BGRA, Bilinear/Bicubic/Lanczos scaling shaders, 0/90/180/270° rotation, DXGI flip-model presentation, device-lost recovery, and WIC PNG screenshots.
  - Production `AudioEngine` (WASAPI shared event mode, endpoint enumeration & selection, mute/volume, `swresample` to 48 kHz float stereo, LPCM / ALAC / AAC-LC / AAC-ELD decoding, and `AvSyncClock` drift/skew sync).
  - Production `AirPlayReceiver` wrapping pinned UxPlay (`dcbeb07`) with persistent device ID & keyfile, `/info` capability advertising, H.265 bit 42, PIN modes, approval/trust callbacks, `nohold=0`, `mirror_video_running` + open-connection tracking (so secondary iPad/iPhone Control Center sockets closing never drop an active mirroring session), bounded video/audio packet queues, LAN socket guard (`SO_EXCLUSIVEADDRUSE`), and `DnsSdPublisher` (Apple Bonjour with event servicing + Windows built-in DNS-SD API fallback + adapter-change watch).
- **Core, Interop, Isolated Engine & Miracast (`src/MirrorDeck.Core/`, `MirrorDeck.Interop/`, `MirrorDeck.Engine/`, `MirrorDeck.Miracast/`):**
  - Versioned bidirectional named-pipe IPC (`EngineProtocol`) over `CurrentUserOnly` pipes, `SettingsStore`, `TrustStore` (with per-device window placement), and `NetworkDiagnostics`.
  - Isolated `MirrorDeck.Engine.exe` supporting both long-lived `--engine-pipe` live sessions and `--playback-pipe` regression checks, managed by `EngineHost` with automatic crash recovery.
  - Full `MiracastController` + `SharedD3DSurface` implementing `MiracastReceiver` lifecycle, authorization/PIN prompts, `MediaPlayer` frame-server → shared D3D11 texture → common renderer, suggested/negotiated quality, and conflict detection.
- **Modern Animated WPF UI (`src/MirrorDeck.App/`):**
  - Fluent Windows 11 Mica backdrop (with Windows 10 solid fallback), Dark/Light/System themes, High Contrast support, Windows Reduce Motion support, keyboard focus visuals, UI Automation labels, and `Resources/Strings.resx`.
  - Home screen with animated Ready pulse, editable PC display name, AirPlay & Android Cast cards with live status & phone guides, and actionable network/device health banner (Switch to Private, Firewall rules, Windows Projecting settings).
  - Full Settings (General, Quality with honest per-protocol notes, Apple, Android, Security/Trusted Devices, About + Copy Diagnostics), `ApprovalDialog` (Allow / Always Allow / Deny / 4-digit PIN), system tray (`Shell_NotifyIconW`), Start with Windows, rolling logs (`%LOCALAPPDATA%\MirrorDeck\logs\mirrordeck.log`), and borderless `PlayerWindow` (`SS_BLACKRECT` + `WaitForSurfaceHandleAsync`) with transparent `PlayerOverlayWindow` (auto-hiding toolbar, Stats HUD `Ctrl+I`, fullscreen `F11`, pin `Ctrl+T`, rotate `Ctrl+R`, screenshot `Ctrl+S`, volume/mute, disconnect `Ctrl+W`).
- **Tests, CI & Packaging:**
  - `scripts/run-all-tests.ps1` passes all 8 automated checks: x64 + ARM64 builds (0 warnings/errors), C# unit tests (`tests/MirrorDeck.Tests`), Native C++ tests (`MirrorDeck.NativeTests.exe`: queue, A/V sync, TXT parser, WASAPI devices, AirPlay loopback `/info`, Bonjour + Windows DNS-SD, recorded AirPlay Annex-B H.264/H.265 replay with mid-stream 720×1280 → 1280×720 resize in D3D11VA + software fallback + PNG screenshot), 22,000-case fuzz smoke (`MirrorDeck.FuzzSmoke.exe`), WPF `--smoke`, isolated 4K60 H.264 (`240/240 · 3.99s · 0.23 CPU s`) & H.265 (`240/240 · 3.98s · 0.19 CPU s`) + missing-file + forced-exit tests, and live engine crash recovery (`--engine-recovery-test`).
  - CI workflow (`.github/workflows/ci.yml`), portable ZIP packager (`scripts/package-portable.ps1` → `artifacts/dist/MirrorDeck-1.0.0-win-x64-portable.zip`), scoped Private-profile firewall script (`scripts/configure-firewall.ps1`), WiX v5 MSI (`installer/wix/MirrorDeck.wxs`), MSIX manifest (`installer/msix/Package.appxmanifest`), and `THIRD-PARTY-NOTICES.md`.

## Reproduce verification

From the repository root
```powershell
.\scripts\run-all-tests.ps1
.\scripts\package-portable.ps1
```

## Remaining work

See [MirrorDeck-Next-Steps.txt](MirrorDeck-Next-Steps.txt) for the exact remaining hardware, live-device, ARM64 native, soak/fuzz, and final release items.

## Audio and wired-capture update

- AirPlay audio now primes a bounded stereo PCM buffer before playback and primes the WASAPI endpoint before starting it. The previous per-packet video-skew correction inserted silence or trimmed up to 10 ms at a time. The audio engine now compensates gradually for sender/device clock differences using the resampler. After a real underrun it waits for enough PCM to resume continuously. The render thread uses Windows multimedia scheduling.
- **Settings → Quality → AirPlay audio buffer** offers 120, 220 and 350 ms. The default is 220 ms. While AirPlay PC audio is enabled, the video clock includes the playout delay and estimates arrival timing from the receiver’s monotonic clock. Live lip-sync and the right default for the owner’s iPad still need measurement.
- The AirPlay card and player toolbar expose PC only, iPad/iPhone only, and PC plus iPad/iPhone. Device-only mutes the Windows endpoint. The two device-dependent choices explain that the iPad controls its speaker and simultaneous destinations. The setting persists and can change during mirroring.
- Wired capture enumerates Windows capture inputs and opens the explicitly selected video source in the GPU player. Optional audio comes from the selected capture input through the Windows AudioGraph. Setup is in [SETUP-AND-COMPATIBILITY.md](docs/SETUP-AND-COMPATIBILITY.md). HDMI-to-USB capture hardware is required. Direct touch or mouse control of the iPad remains outside the AirPlay receiver.
- The redesigned Home groups wireless and wired inputs and puts AirPlay routing next to the AirPlay status. The player toolbar wraps in narrow windows, and the local test video action moved to About.

### Rebuild without closing the running copy

```powershell
.\.dotnet\dotnet.exe build .\src\MirrorDeck.App\MirrorDeck.App.csproj -c Release -a x64 --artifacts-path .\artifacts\audio-update-build
.\scripts\build-native.ps1 -SkipStage
$app = '.\artifacts\audio-update-build\bin\MirrorDeck.App\release_win-x64'
Copy-Item -Path '.\artifacts\native-x64\*.dll' -Destination $app -Force
.\spikes\test-engine.ps1 -AppPath (Join-Path $app 'MirrorDeck.App.exe')
.\scripts\package-portable.ps1 -Version '1.0.0-audio-update' -AppDirectory $app
```

For the next live check, play continuous music or speech while mirroring an iPad. Compare the default and 350 ms options, watch for silence after the initial buffer, and check lip-sync. Test on the same LAN and with Wi-Fi jitter. For wired capture, verify sound, orientation, unplug/replug and latency with an HDMI-to-USB card. Retest the two sender-controlled routing options on the actual iPad because availability varies.

Automated checks covered packet bursts, underrun recovery, buffer changes, native AirPlay replay, x64 WPF launch and isolated 4K60 playback. Managed settings, x64 and ARM64 app builds, and the Windows UI check for the audio routes and capture picker passed. Native ARM64 playback, live iPad audio, and capture-card playback still need hardware verification. The updated x64 portable ZIP is `artifacts/dist/MirrorDeck-1.0.0-audio-update-win-x64-portable.zip`.
