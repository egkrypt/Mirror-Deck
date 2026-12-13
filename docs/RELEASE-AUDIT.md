# Mirror Deck release audit · Phase 0

**Historical Phase 0 decision — hold the public release.** See [the current review](../SECURITY.md) and [beta test report](TESTING.md) for changes since then. The x64 baseline passes automated playback tests. The live logs show audio buffer starvation and an iPhone pause followed by a timeout. The renderer can show retained content from a previous session. Windows reports no Miracast receiver support on this PC. No product code, personal settings or firewall rules changed in this phase.

## Baseline and evidence

The local Git repository began with 89 untracked project files, no commits and no remote. The [public destination](https://github.com/egkrypt/Mirror-Deck) reported size zero and no main branch was returned. The Phase 0 commit contains only this report and [DESIGN.md](../DESIGN.md). **Keep the original working directory.** This commit by itself cannot rebuild the app. Before committing the implementation, preserve a clean baseline, remove personal examples and paths, check every staged file and exclude runtime state. Do not upload the local logs, key, settings, trust database or build trees.

Ran `scripts/run-all-tests.ps1` from the project root. All eight stages passed. The existing native build was up to date. This was an incremental developer-machine build. A clean Windows installation test is still required.

| Check | Observed result |
|---|---|
| Managed builds | .NET SDK 10.0.404, Release x64 and ARM64, zero warnings and errors |
| Native build | CMake/Ninja, MinGW-w64 UCRT64, x64 DLL staged. Native ARM64 remains open. |
| Managed tests | Settings, routes, trust operations, pipe framing and diagnostics passed |
| Native tests | Queue, timing, buffered audio, 7 active audio outputs, AirPlay loopback, Windows DNS-SD and Bonjour registration, H.264/HEVC replay, rotation, software and GPU paths passed |
| Parser smoke | 20,000 TXT inputs and 2,000 malformed Annex-B inputs, no crash |
| Desktop startup | WPF smoke passed |
| Separate playback engine | H.264 and H.265 each presented 240/240 frames at 3840 × 2160 in 3.99 s using D3D11VA. Missing-file and killed-worker errors were expected and caught. |
| Recovery | Worker restarted and restored loopback AirPlay after a forced exit |

The app's `--miracast-status` probe was run separately. Local-only reports are in `artifacts/release-phase0-tests.log` and `artifacts/release-phase0-miracast.txt`. Saved settings had the same hash before and after the suite. No live device, capture card, remote input, installer or clean-PC test was performed in this phase.

## What runs where

| Path | Implementation | Limits |
|---|---|---|
| Windows app | C# WPF targeting .NET 10 with Windows SDK projection, Win32 tray, HWND player and overlay. A separate .NET worker loads C++20 through a C ABI. Current-user named pipes carry versioned JSON capped at 256 KiB. | Process separation helps recovery. Both processes still run with the user's privileges. |
| Apple AirPlay | Local network via Ethernet or Wi-Fi. Bonjour when installed, otherwise Windows DNS-SD. UxPlay handles RTSP, pairing, mirroring and RAOP audio. FFmpeg decodes H.264/HEVC, using D3D11VA or CPU. Direct3D 11 and DXGI present the picture. PCM, AAC or ALAC go through the resampler and stereo WASAPI output. | View only. The Apple device initiates casting. Windows cannot force its speaker or simultaneous playback. HLS and protected-content playback are outside the verified path. |
| Samsung Smart View | Windows.Media.Miracast handles Wi-Fi Direct, authorization and negotiation. A MediaPlayer frame server provides shared D3D11 textures to the worker. Audio uses Windows media playback. | Requires a working receiver-capable Wi-Fi adapter and driver. No Google Cast receiver. The current PC cannot accept this test. |
| HDMI capture | The user chooses a Windows video capture input and optional audio input. MediaCapture and MediaPlayer feed a separate preview worker. AudioGraph feeds the default Windows output. | Requires a USB capture card and video output from the sender, often with an HDMI adapter. PC HDMI output cannot serve as this input. Apple devices are view-only. Hardware delay remains. |
| Local playback | About opens a local video through a separate playback worker. | A test path, independent of live discovery and pairing. |
| Android USB and Wi-Fi control | Planned integration with [scrcpy](https://github.com/Genymobile/scrcpy) and Android debugging authorization. | No working scrcpy or ADB integration in this baseline. A plain USB cable does not currently mirror a phone. |

## Five reported problems

1. **Old picture on switch.** In `MainWindow.xaml.cs`, `CloseLivePlayer` clears the active reference before closing the window. The Closed handler then skips its guarded detach and disconnect work. A late session-ended event can close a newer window. In `airplay_receiver.cpp`, ordinary disconnect clears queues and audio while full stop closes the video decoder. In `video_renderer.cpp`, detach releases the swap chain but keeps the frame, and attach explicitly redraws it. Settings can trigger another redraw. These paths explain how old pixels can return. The reported Samsung transition has no confirmed live Miracast session in the available evidence.
   - First reproduce with two distinguishable test pictures and a delayed first frame. Log session numbers, stop, flush, release, detach, clear and first present. Serialize ownership across wireless and wired inputs. Reject late events and frame submissions. Require a blank player and no screenshot of the old device during the gap.
2. **iPhone.** The latest matching log sequence shows player attachment at 16:57:22.188, H.264 software decoder opening at 16:57:22.198 and a 498 × 1080 size event one millisecond later. A sender pause appears at 16:57:36.936, then a 60-second inactivity timeout at 16:59:01.131 and session end at 16:59:01.150. Earlier sessions include pause and resume. These timestamps have no date or build ID. No first-present confirmation is logged. The cause of the reported failure is open.
   - Trace discovery, approval, transport, first decoded frame, first successful presentation, pause/resume and teardown separately. Compare a fresh iPhone connection with a switch from iPad using an unlocked screen and a local clip.
3. **Samsung.** The fresh probe returned `WiFiStatus=MiracastNotSupported`, `ListeningStatus=NotListening` and `WlanAdapterVisible=False`. Windows listed one physical Ethernet adapter, Private network, no present wireless adapter in the network device check, and stopped WLAN AutoConfig. This is a PC-side blocker. Ethernet can carry AirPlay. It does not establish Smart View reception here. See [Microsoft's receiver status definitions](https://learn.microsoft.com/en-us/uwp/api/windows.media.miracast.miracastreceiverwifistatus?view=winrt-26100).
   - Keep the existing capability check. Make Settings and Home agree, offer refresh after an adapter change and clearly explain the available cable choices. Test actual reception on compatible hardware. Do not advertise a working USB button before Phase 3.
4. **AirPlay audio.** Two iPad sessions log 26 and 22 underruns at 19:58:10 and 20:04:05, with zero excess frames discarded. The current saved target is 120 ms, but earlier sessions did not record their target. These counts prove starvation occurred, without identifying whether interruptions came from source pauses, delivery, decoding or the output device. No audio start is logged in the last iPhone sequence.
   - The current PC-only and simultaneous routes send identical PC playback settings. Device-only disables PC output. The separate audio-only acceptance flag reaches the native structure but has no native policy check. Device selection requests a WASAPI reopen, which can silently fall back to default or retry. Gain combines PC and sender volume. The sender gain can survive a session change. An active saved endpoint was present during the audit. Enumeration alone cannot establish audibility.
   - Measure packet gaps, sequence discontinuities, decoder errors, queued milliseconds, endpoint changes, gain, mute and underruns without identifiers. Compare the same uninterrupted clip at 220 and 350 ms. Test actual output with Windows loopback, including hot unplug, mute, volume and reconnect. Clearly label sender-only choices. Preserve working features and ask before removing controls.
5. **Software decoding.** `ForceSoftwareDecode` defaults to false. The troubleshooting checkbox saves true, and the current profile contains true. The log includes an older D3D11VA session and later software sessions. There is no evidence establishing who changed it. GPU decoding succeeded for both local 4K fixtures. The live reopen condition switches to software when forced but does not explicitly reopen the same codec when the override is cleared. A retry can also replace the packet object before resending it.
   - Verify a fresh session with the override off. Test changing it both ways, a rejected GPU stream and recovery on the following session. Keep automatic GPU selection and a clearly identified troubleshooting override.

## Security and privacy

| Priority | Evidence and action |
|---|---|
| Block release | Receiving is saved off for AirPlay on this installation, but approval, ask-every-time and PIN are also off. Fresh settings enable receiving and approval with PIN off. The app can bind wildcard IPv4 and IPv6 addresses. Public-network detection displays guidance without enforcing a listener policy. Some settings handlers can restart while paused. Stop listeners and advertisements on pause, profile changes and unknown or Public networks, including mixed adapters. |
| Block release | This PC has enabled Public-profile inbound TCP and UDP rules for the development worker on any local port. Their origin is unknown. The packaged script asks for Private rules but omits a local-subnet constraint. The helper can change all Public profiles or delete multiple rules by display name. The installer templates request inconsistent ports. Leave existing Windows rules alone until approved. Offer an explicit, scoped change with exact program, network, ports and undo. |
| Block release | Device IDs and keys share a trust set. Registration can persist a client key without checking the dialog's Remember result. The receiver key is written as unencrypted PEM by UxPlay and trusted records are JSON. Bind trust to verified protocol identities, expire challenges and keep one-time permission temporary. Protect secrets using [Windows user-scoped DPAPI](https://learn.microsoft.com/en-us/windows/win32/api/dpapi/nf-dpapi-cryptprotectdata) without leaving a plaintext working key. Test denial, timeout, revocation, migration and restart. |
| Block release | Raw logs include addresses, device names and identifiers. Copy Diagnostics includes network and display details. Logging appends to a file with no visible size limit. Redact before writing or exporting, rotate logs, test IPv4 and IPv6, and keep captures and history local. No telemetry client was found in the app review. |
| Validate | UxPlay source uses AES-CTR for mirrored video and AES-CBC for complete RAOP audio blocks. A partial final audio block can travel in clear. Discovery, some control messages, timing and packet headers are visible. Miracast link protection is handled by Windows and remains unverified here. No packet capture was made. Verify negotiated protection per mode. Keep future Android wireless debugging paired and encrypted. |
| Validate | Bounded queues and IPC checks exist. Packet data can be copied before its queue limit is applied. Add early size and dimension checks, validation of decoded inputs and shared textures, timeouts and sustained parser tests. A short smoke run cannot establish resistance to malformed network input. |

All six managed projects returned no known vulnerable packages from the configured NuGet sources with `dotnet package list --vulnerable --include-transitive --no-restore`. This excludes the native dependency and runtime review. A preliminary file-pattern check found no matching common private-key or token signatures. It did find personal examples or machine-specific paths in the handoff, original plan, managed tests and DNS-SD header. There was no local commit history to scan. Run full staged-file, history, native advisory and binary scans before publication.

## Distribution and licenses

Keep **GPL-3.0** for the combined application. The native target statically links UxPlay components including GPLv3 playfair code. An MIT-only grant cannot cover this distribution. The existing notices claim corresponding source is already provided, but the dependency trees are ignored. Supply the exact corresponding sources, changes, licenses, build scripts and instructions alongside the release. See [UxPlay](https://github.com/FDH2/UxPlay) and [GPLv3 sections 5 and 6](https://choosealicense.com/licenses/gpl-3.0/).

| Dependency | Evidence and packaging action |
|---|---|
| UxPlay | CI pin `dcbeb072d537521037d9a3f99e9ce00cf0a93b71`. Local lib tree includes GPLv3 playfair, LGPL-2.1-or-later sections including fairplay_v2 and mdnsd, and MIT llhttp. Verify the local tree against the pin in a clean build. Preserve all notices. |
| FFmpeg 7.1.6 | Shared avcodec, avformat, avutil, swresample with GPL and nonfree disabled. Follow [FFmpeg's LGPL guidance](https://ffmpeg.org/legal.html), preserve rebuild options and review codec distribution requirements. |
| OpenSSL 3.6.5 and libplist 2.7.0 | [OpenSSL 3 is Apache-2.0](https://openssl-library.org/source/license/index.html). The [libplist library](https://github.com/libimobiledevice/libplist) header states LGPL-2.1-or-later. Native imports libcrypto and libplist. The staged libssl DLL had no direct importer in the inspected native set. Confirm runtime requirements before trimming. |
| GCC and MinGW-w64 | libgcc and libstdc++ carry GPLv3 with GCC Runtime Library Exception. Include the exception and the MIT and BSD-style notices in libwinpthread's COPYING. |
| .NET 10, WPF, Windows SDK | Framework-dependent Windows Desktop build. Include applicable .NET MIT and third-party notices when redistributing. The [Windows SDK projection package](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.57) points to [Microsoft SDK terms](https://aka.ms/WinSDKLicenseURL). Verify redistributable files individually before labeling them MIT. |
| Bonjour and Windows APIs | The engine loads an existing system Bonjour DLL or uses Windows DNS-SD. No Bonjour installer or DLL was present in the inspected portable directory. Keep it external. |
| Planned Android support | scrcpy is Apache-2.0. Review its server, ADB, Android SDK terms and bundled codecs and runtimes separately before distribution. The scrcpy license does not establish redistribution rights for every Windows download component. |

## Owner checks before Phase 1

Use one copy of the x64 app from `src/MirrorDeck.App/bin/Release/net10.0-windows10.0.19041.0/win-x64/MirrorDeck.App.exe`. Use a trusted Private LAN with no other connected networks. Do not add firewall rules or share raw diagnostics for these checks. Use a non-sensitive local video with clear speech and motion.

1. With AirPlay off, open Settings → Security. Enable both on-screen approval and asking every time. Under Apple · AirPlay select **Show new PIN every connection**. Under Quality clear **Force software video decoding**, enable PC audio, select **System default audio output** and choose **220 ms**. On Home choose **PC only** and enable AirPlay. Approve only your own device. If prompts are missing, stop and report it.
2. Start with the unlocked iPhone. Open Control Center → Screen Mirroring and select the PC. Follow the PIN and approval prompts. Play the clip for one minute. Press Ctrl+I in the player and note GPU or CPU and displayed FPS. Stop mirroring on the phone. Note whether the window closes.
3. Mirror the iPad. With Windows volume at a comfortable level, test the player's mute, unmute and volume slider. If available, switch between two known working outputs under Quality. Compare uninterrupted speech at 220 and 350 ms for one minute each. Note dropouts and lip-sync separately. Leave a distinctive, non-sensitive image visible and stop mirroring.
4. Immediately connect the iPhone again. Report whether the iPad picture appears, even briefly, and whether the new picture moves. If a connection fails, indicate the last successful step and approximate local time.
5. With the iPad disconnected, check the Android card. On this PC it should indicate unavailable. Optionally open Samsung Smart View and note whether the receiver appears. No repeated pairing attempts, new hardware or USB debugging are needed for this phase. Turn AirPlay off after testing.

Reply with observations only. Omit device names, addresses, PINs, personal screenshots and logs.

## Remaining phases

1. **Bugs** — collect privacy-safe evidence before each fix, then test switching, iPhone, Smart View availability, PC audio and GPU fallback.
2. **Devices** — extend the existing trust store and remove action with per-device state, rename, last connected, explicit approval and single ownership. Use a native challenge where supported. For sender-initiated protocols, explain how to start on the phone.
3. **Cables** — integrate authorized Android USB mirroring and guided setup. Label HDMI input correctly and test capture, optional audio, unplug and reconnect on real devices.
4. **Control** — Android USB first, then paired Wi-Fi. Verify taps, swipes, scrolling, typing, Back, Home, Recents, active-control notice and immediate disconnect. Keep iOS view-only.
5. **Player** — implement header gestures and placement, local recording and persistent Pin. Exercise focus, restore, reconnect, multi-monitor and fullscreen behavior.
6. **Design** — apply the supplied logo and [design brief](../DESIGN.md), first-run help, accessible navigation and state-specific next steps. Preserve existing working functions.
7. **Security** — complete the controls and scans above, test ordinary-user operation, publish remaining risks and verify that listening stops. Keep development testing on trusted networks meanwhile.
8. **Release** — revise README, tutorial with sanitized real screenshots, notices, changelog, ignore rules and CI. The portable script currently copies build output. WiX and MSIX are templates. Build a setup EXE with runtime handling, shortcuts and clean uninstall. Test on clean Windows, verify per-architecture support and provide setup, portable and source archives with SHA-256 checksums. Sign and timestamp if a trusted certificate is available. Flag unsigned builds and potential Windows warnings. Recheck the remote before the final approved push and release.

Build, test, commit locally, provide device checks and pause for feedback after each phase. Mark unsupported and untested cases explicitly.
