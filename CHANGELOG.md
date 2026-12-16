# Changelog

## 1.2.0-beta.2 (Android TV APK · Preview) · December 16, 2026

APK-only **Android TV OS 14** update (`com.krypttechnologies.mirrordeck.tv`, `versionCode = 1020002`, dual release ABIs `armeabi-v7a` + `arm64-v8a` targeting Haier Android TV 14 and general Android TV / Google TV devices). Desktop `1.2.0-beta.1` binaries and tag remain unchanged.

### Added
- Standalone Android TV Jetpack Compose (`androidx.tv`) Leanback app with D-pad focus rings, `48.dp` × `27.dp` overscan-safe margins, 6-section navigation rail (`Home`, `Android & VR`, `Multi-Grid`, `Customize`, `Fix Connection`, `Settings`), and `AndroidManifest` TV banner launcher.
- Embedded JNI AirPlay engine (`UxPlay 1.74`, `OpenSSL 3.6.5`, `libplist 2.7.0`, Apple `ALAC`) with `MediaCodec` hardware `Surface` decoding up to 4K60, `AudioTrack` ALAC/PCM, FairPlay/PIN pairing, and `NsdManager` + built-in mDNS fallback inside an Android 14 `ForegroundService`.
- In-app Android & VR receiver (`scrcpy-server` 5.1, H.264/HEVC/AV1 + audio, 11 VR headset crop/lens presets) featuring on-TV ISO 18004 QR & 6-digit Wireless Debugging pairing (`TLSv1.3` + `Ed25519 SPAKE2`), USB host transport, and remembered auto-reconnect.
- PC Browser WebCast (`:8765` `H.264`/`HEVC` WebCodecs WSS with 4-digit PIN), Direct LAN `MDECK1` TLS TCP (`:8764`), experimental USB UVC/HDMI capture input, and PIN-gated Companion Web Remote (`:8766`).
- Fullscreen TV viewer tools (`PixelCopy` PNG screenshots to `Pictures/Mirror Deck`, hardware `MediaMuxer` MP4 recording to `Movies/Mirror Deck` with `200 MiB` free-space guard, rotation/zoom/scale, auto-hiding HUD, OBS/camera Clean Feed) and Multi-Device Grid (`Solo`/`Mix` audio focus + decoder admission guard).
- Fix Connection 8-point diagnostics with battery optimization deep-link and redacted report copy, strict opt-in GitHub update checker, `ANDROID_TV.md` sideload guide, and API 34 Google TV emulator CI smoke test.

## 1.2.0-beta.1 · December 15, 2026

### Changed

- The Windows shell, embedded receiver, installers and package workflow use 1.2.0-beta.1. The numeric Windows version is 1.2.0.0.
- Startup update checks remain optional. The stable channel excludes pre-releases. The desktop shows a version-specific overview after the update consent choice.
- The Windows receiver and Avalonia desktop share theme values. Viewer shortcuts can be changed in Settings. The tray can restore hidden windows and route device actions.

- Remembered AirPlay and Miracast devices keep separate zoom, rotation and Fit, Fill or Stretch choices on Windows. Forgetting the device clears its view preferences. The settings screen warns when a newer version owns the file.
- A single session now owns each cast's window and tracks its connection, audio and recording state. A duplicate Android serial cannot claim the same session. AirPlay and Miracast share a receiver slot.

### Fixed

- Windows packages use the libwinpthread runtime and license matching the source bundle. CI checks the libplist package revision as well.
- The Windows tray and session grid now target the selected cast, including HDMI capture. Old commands are ignored after reconnection. Unsupported player controls are disabled.
- **Check for updates** in the tray now runs a one-time check without changing the startup preference.
- Customization files reject invalid and reserved filenames. Background images reject Windows network paths. Failed saves now report permission and space errors.

- Screenshots and recordings use filenames that work on both Linux and Windows. Device names are shortened without splitting an emoji surrogate pair.

- AirPlay starts and stops in the Windows desktop without replacing the main window. A second launch forwards the requested action. The receiver reports listening and discovery states.
- Windows tracks app-owned helper processes in a kill-on-close job.

- AirPlay registration callbacks retain their state during late completion. Android device checks have a shared deadline and explain blocked wireless connections. Fix connection opens network and USB guidance.

- Reconnecting a remembered Apple device keeps a running receiver on. The shell and embedded Windows receiver share remembered devices and apply revocations to the engine.

### Added

- Added a 1.2 Wiki source tree covering installation, device guides, customization and development.

- Windows receiver device header with a transport badge, recording indicator, minimize, hide and disconnect. Drag the bar to move, double-click it to maximize or restore, and use Alt+drag for the older floating label behavior. Restore hidden sessions from the desktop. Ctrl+M, Ctrl+H and Ctrl+W affect the player.
- Fullscreen fits the picture and hides the header. The optional top-edge controls overlay the video. Remembered devices store fullscreen and placement.
- Android has optional experimental Windows viewer controls. The default scrcpy window remains available. Device hotkeys while scrcpy owns focus and physical-device behavior still need validation.

- Customize includes five themes and five layouts, a visual editor, JSON import and export, and file watching.
- Added per-device Android and VR sessions, a control grid, window tiling and per-session settings. The grid does not render a combined video wall.
- Added Android wireless QR pairing, file and APK transfer, clipboard actions, display and power options, key mapping and camera mode.
- Added an OBS clean feed, configurable media folders and recording controls. The Windows recorder targets H.264 and AAC. Android uses scrcpy's selected codecs.
- Added audio-only AirPlay, access policies, audio routing, monitor selection, keep-awake options, diagnostics, rotating logs and a startup preference.

### Known issues

- Verify real-device pairing, recording, rapid reconnects, audio/video synchronization, experimental Android viewer focus, and Linux desktop behavior. See [the hardware checklist](docs/dev/TEST_CHECKLIST.md).
- The embedded AirPlay engine can bring down the shell on a fatal native failure. Some events lack per-run identifiers.
- AirPlay URL playback, simultaneous AirPlay senders and a built-in virtual webcam are unavailable. Use Screen Mirroring and the OBS Virtual Camera guide.

## 1.1.0-beta.1 (development preview)

### Added

- Added manual update checks with an optional beta channel, Windows download verification, packaging and a draft workflow.
- New Avalonia shell with a dedicated Windows receiver for existing AirPlay, Smart View, capture, Android and advanced settings. Existing settings and paired devices remain in place.
- Added grouped device cards, a shared details drawer, theme and receiver preferences, a quick performance menu, history and remembered-device actions.
- Updated the Windows title bar, added the VR Deck setup guide, 11 headset profiles, local capture controls, custom tool paths and Android pairing. Hardware validation is pending.
- Added a Linux x64 preview for Android and VR Deck with native decorations, separate configuration and data, optional user autostart and a consent-based Quest USB rule. Windows-only methods show an explanation.

### Changed

- The Windows title bar uses the square logo and theme colors. Restore and maximize have distinct icons. Caption controls stay usable over the details drawer. Windows 11 receiver windows also request matching caption colors.

### Fixed

- Screenshots and recordings use filenames that work on both Linux and Windows. Device names are shortened without splitting an emoji surrogate pair.

- Device selection waits for the chosen device after disconnect. Changing targets clears Android control. Presets preserve cast options. Vision Pro has a separate AirPlay guide.

### Known issues

- Headset validation, Linux desktop testing and release verification were still pending. No 1.1 release was found at the 1.2 preparation checkpoint.

## 1.0.0-beta.1 · December 13, 2026

First public Windows x64 testing build from Krypt Technologies.

### Added

- AirPlay, compatible Smart View receivers, Android through scrcpy and HDMI capture.
- Approval prompts, remembered devices, local history, private-network checks and Windows-protected pairing data.
- Resizable mirroring window with Fit, Fill, Stretch, zoom, rotation, screenshots, pinning and local recording.
- One-percent volume steps, AirPlay output selection, balance, mono and adjustable buffering with automatic recovery after underruns.
- Devices, History and Settings with light and dark navigation, a connection guide and keyboard shortcuts.
- Per-user installer and portable archive with .NET 10.0.16. See [test coverage](docs/TESTING.md) for hardware limitations and unverified paths.
