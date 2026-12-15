# Mirror Deck 1.2 — AI Handoff Log
Last updated: 2026-12-15 19:15 Kuwait by Gemini
Branch: dev/1.2-beta · Last commit: bb6c925 feat(customize): add theme/layout import, export, hot-reload and schema fallback

## Resume here
- Current task: M1 — Concurrent devices via A1 (`SessionManager`) & multi-AirPlay research — NOT STARTED
- Exact next step: Upgrade `src/MirrorDeck.Core/SessionManager.cs` to track `IReadOnlyList<SessionInfo> Active` (multiple Android/VR serials + single AirPlay/Miracast receiver), pass per-session `onStarted` callback through `Processes.cs`/`Casting.cs`, update `Sessions.cs`/`Shell.cs`/`Receiving.cs`/`TrayController.cs` to run multiple Android/VR casts concurrently without blocking, write `docs/dev/research/multi-airplay.md`, extend `SessionTests.cs`, and verify.
- Uncommitted or stashed work: none

## Start here if you are taking over

1. Read [the complete task definitions](docs/dev/ROADMAP_1.2.md), especially §19. This file tracks implementation progress. [The test checklist](docs/dev/TEST_CHECKLIST.md) tracks which results still require hardware. Read [AGENTS.md](AGENTS.md) for project conventions.
2. Check the branch and working tree before touching files. If changes are present, inspect them and preserve other people's work. Check the actual HEAD because this log names its parent.
3. For a clean checkout on the development PC, run these commands in PowerShell 7 from the repository root. For a different PC, read [the build guide](docs/BUILD.md) first. The full suite needs native dependencies and an interactive Windows session.

```powershell
git status -sb
git branch --show-current
git log -5 --oneline
git stash list
. ./scripts/dev-env.ps1
dotnet build MirrorDeck.sln -c Release
dotnet run --project tests/MirrorDeck.Core.Tests -c Release
dotnet run --project tests/MirrorDeck.App.Tests -c Release
./scripts/run-all-tests.ps1
```

4. After each task update the table, Resume here, the session log and the checklist. Record the files, evidence, limitations and next concrete action. Commit and push only the development branch at this stage. Keep prior builds. A local cross-publish is insufficient evidence of a Linux runtime pass.

## Project facts
- Stack / UI toolkit: C# .NET 10.0.404, Avalonia 12.2.1 desktop and Windows WPF receiver, native C++ and FFmpeg 7.1.6. Read [roadmap](docs/dev/ROADMAP_1.2.md) and [1.1 history](docs/HANDOFF-1.1.md). Older root notes preserved under docs/history.
- AirPlay engine (+version): UxPlay 1.74 dcbeb07 linked in MirrorDeck.Native via Engine. Android engine (+version): external scrcpy 5.1 and adb 1.0.41 (Windows reference 37.0.4).
- Build: PowerShell 7, `. ./scripts/dev-env.ps1`, `dotnet build MirrorDeck.sln -c Release`, `./scripts/stage-preview.ps1`. Run: artifacts/1.2/preview/MirrorDeck.App.exe (the 1.1 preview is preserved). Tests: `./scripts/run-all-tests.ps1` plus tests/MirrorDeck.Core.Tests and tests/MirrorDeck.App.Tests via dotnet run.
- App data / settings location: %LOCALAPPDATA%\MirrorDeck\settings.json, Windows DPAPI pairing records. Linux XDG config and data under MirrorDeck. Keep build tools and outputs in .deps, .dotnet and artifacts.

## What to work on next

| Order | Start in | Next action and evidence |
| --- | --- | --- |
| Hardware as soon as available | [Device checklist](docs/dev/TEST_CHECKLIST.md) | Run the staged preview on a private LAN. Check AirPlay approval and audio, Samsung USB and Wi-Fi, disconnect, reconnect, fullscreen and per-device view choices. Reopen B1, B2 or B3 for failures and record the reproduction with no personal data. |
| A3 · Themes | [Avalonia design](src/MirrorDeck.App/Design.cs), [WPF palette](src/MirrorDeck.Receiver/App.xaml), [theme manager](src/MirrorDeck.Receiver/ThemeManager.cs) | Capture the existing default look first. Map the two palettes to shared named values in Core. Preserve OS high contrast and the light sidebar. Replace inline colors and control dimensions in both viewer headers. Compare screenshots and run window tests. |
| A4 · Logs | [Receiver](src/MirrorDeck.Receiver/MainWindow.xaml.cs), [Settings panel](src/MirrorDeck.App/Preferences.cs) | Reuse the 1 MiB rotation behavior in AppendLogLine. Share a bounded logger with the desktop. Allow only safe fields, add Open logs folder and test rotation, access failure and redaction. |
| A5 · Shortcuts | [Desktop viewer](src/MirrorDeck.App/AndroidViewer.cs), [Windows player](src/MirrorDeck.Receiver/PlayerWindow.cs), [settings](src/MirrorDeck.Core/SettingsStore.cs) | Move shortcut handling to a shared action registry with configurable bindings, conflicts, reset and focus tests. Avoid sending viewer shortcuts to a controlled phone. |
| T1, then F1 | [IPC](src/MirrorDeck.App/InstanceChannel.cs), [commands](src/MirrorDeck.App/Receiving.cs), [connection help](src/MirrorDeck.App/ConnectionHelp.cs) | Reuse existing forwarded actions and the current session snapshot. Keep only one tray icon. Cover empty state, hide, restore, quit, launch forwarding and private diagnostics. |
| Later | [Roadmap §§6–17](docs/dev/ROADMAP_1.2.md) | Continue V, R, C, M, N, W, X, Z, D in order. Preserve 1.0 and 1.1 functionality. Defer version bump, Wiki publication and releases until their assigned tasks and acceptance checks. |

## Task status

The table tracks new 1.2 requirements. Some rows marked NOT STARTED already have older, narrower implementations, including screenshots, recording, quality presets, pairing and update checks. Inspect those before adding code.

| ID | Task | Status | Notes / key files |
|----|------|--------|-------------------|
| B1 | AirPlay lifecycle and IPC | DONE (not tested on real device) | Receiving.cs, DesktopReceiver.cs, ChildJob.cs, InstanceChannel.cs. Verify physical LAN and adb as listed. |
| B2 | Connection reliability | PARTIAL | LAN registration verified, phones pending. ConnectionHelp.cs and dnssd_publisher.cpp. |
| B3 | Device window | PARTIAL | Windows player header verified. Opt-in Android wrapper tested with a fixture. See remaining input and monitor checks. |
| A1 | Session manager | PARTIAL | Shared lifetime, cancellation, window and state wired. Native event attribution, future recorder, clean feed and toolbar integration remain. |
| A2 | Settings migration | DONE (not tested on real device) | Version 2 preserves global fields and saves hashed per-device views. See SettingsStore.cs, DeviceSettings.cs and SettingsTests.cs. |
| A3 | Theme tokens | DONE (not tested on real device) | ThemeTokens.cs, Design.cs, WindowChrome.cs, AndroidViewer.cs, ThemeManager.cs, App.xaml, PlayerOverlayWindow.xaml, ThemeTests.cs. OS High Contrast & live receiver theme switch pending manual check. |
| A4 | Private logs | DONE (not tested on real device) | AppLog.cs, MainWindow.xaml.cs, ShellModel.cs, Shell.cs, Receiving.cs, Sessions.cs, Preferences.cs, LogTests.cs. Manual "Open logs folder" & live receiver log review pending. |
| A5 | Shortcut registry | DONE (not tested on real device) | HotkeyManager.cs, SettingsStore.cs, PlayerWindow.cs, PlayerOverlayWindow.xaml/.cs, AndroidWindow.xaml.cs, AndroidViewer.cs, Preferences.cs, HotkeyTests.cs, WindowTests. Manual Settings capture & phone control-mode typing pending. |
| T1 | Tray and jump list | DONE (not tested on real device) | TrayMenuModel.cs, TrayController.cs, TaskbarJumpList.cs, DesktopReceiver.cs, Shell.cs, Preferences.cs, TrayTests.cs. Manual tray click, jump list & close-to-tray notice checks pending. |
| F1 | Fix connection | DONE (not tested on real device) | ConnectionDiagnostics.cs, NetworkDiagnostics.cs, ConnectionHelp.cs, Devices.cs, ConnectionDiagnosticsTests.cs. Manual UAC firewall add/undo, public profile switch & Copy report checks pending. |
| V1 | Viewer toolbar | DONE (not tested on real device) | ViewerTools.cs, video_renderer.cpp, PlayerWindow.cs, PlayerOverlayWindow.xaml/.cs, SettingsStore.cs, DeviceSettings.cs, Preferences.cs, WindowTests. Real-stream 1:1 visual & docking check pending. |
| V2 | Screenshots | DONE (not tested on real device) | MediaPaths.cs, SettingsStore.cs, Preferences.cs, Shell.cs, Sessions.cs, PlayerOverlayWindow.xaml/.cs, PlayerWindow.cs, MainWindow.xaml.cs, MediaPathsTests.cs, WindowTests. Real-device PNG save, Open folder & clipboard paste pending. |
| V3 | Recording | DONE (not tested on real device) | recorder.h/.cpp, audio_engine.h/.cpp, mirrordeck_api.cpp, PlayerOverlayWindow.xaml/.cs, PlayerWindow.cs, AndroidViewer.cs, Sessions.cs, TrayMenuModel.cs. Real-device audio+video MP4 playback & disk-full check pending. |
| V4 | Clean feed | DONE (not tested on real device) | ViewerTools.cs, SettingsStore.cs, Casting.cs, EngineProtocol.cs, SessionManager.cs, video_renderer.h/.cpp, mirrordeck_api.cpp, CleanFeedWindow.cs, MainWindow.xaml.cs, DesktopReceiver.cs, TrayController.cs, Shell.cs, Preferences.cs, ViewerToolsTests.cs, WindowTests. Real OBS capture & live resolution/chroma switch check pending. |
| V5 | Quality presets | DONE (not tested on real device) | SettingsStore.cs, MainWindow.xaml/.cs, DesktopReceiver.cs, Preferences.cs, Strings.json, ViewerToolsTests.cs. Maps Performance (Low latency), Balanced, Quality (Presentation), and Ultra to bitrate, buffer, size, FPS, H.265, LowLatency, Scaling, and AirPlayAudioBufferMs with live receiver sync. Real-stream perceptual & scrcpy latency check pending. |
| R1 | Keep awake | DONE (not tested on real device) | PowerAwake.cs, PowerAwakeWindows.cs, SettingsStore.cs, Shell.cs, Preferences.cs, Strings.json, ReceiverOptionsTests.cs. Uses SetThreadExecutionState while sessions are active; real sleep/display timeout soak test pending. |
| R2 | Audio-only AirPlay | DONE (not tested on real device) | mirrordeck.h, airplay_receiver.h/.cpp, NativeMethods.cs, EngineProtocol.cs, SettingsStore.cs, MainWindow.xaml.cs, DesktopReceiver.cs, Receiving.cs, Shell.cs, Devices.cs, native_tests.cpp, ReceiverOptionsTests.cs. Independent AirPlayAudioOnlyEnabled speaker mode without advertising mirroring; real iPhone audio-only check pending. |
| R3 | Advertised size and refresh | DONE (not tested on real device) | DisplayProfile.cs, MonitorEnumerator.cs, SettingsStore.cs, MainWindow.xaml.cs, DesktopReceiver.cs, Preferences.cs, Strings.json, ReceiverOptionsTests.cs. Advertises active monitor resolution/refresh rate (clamped to 4K/60) by default; real multi-monitor AirPlay capture check pending. |
| R4 | Receiver name | DONE (not tested on real device) | SettingsStore.cs, MainWindow.xaml.cs, DesktopReceiver.cs, Preferences.cs, Strings.json, ReceiverOptionsTests.cs. Normalizes 1–63 char display name and restarts AirPlay/Miracast discovery live when saved; real iPhone discovery rename check pending. |
| R5 | Access control | DONE (not tested on real device) | AccessPolicy.cs, mirrordeck.h, airplay_receiver.h/.cpp, NativeMethods.cs, EngineProtocol.cs, TrustedDevice.cs, Services.cs, TrustStore.cs, LinuxDevices.cs, ApprovalDialog.xaml/.cs, MainWindow.xaml/.cs, DesktopReceiver.cs, Preferences.cs, Devices.cs, native_tests.cpp, ReceiverOptionsTests.cs, MirrorDeck.Tests. Supports FixedPassword (`pin_pw=2`), DPAPI password storage, AllowListOnly, and device Block/Unblock; live iPhone PIN/password & block check pending. |
| R6 | Audio routing | DONE (not tested on real device) | Casting.cs (Core + App), MainWindow.xaml.cs, DesktopReceiver.cs, Preferences.cs, Sessions.cs, Strings.json, ReceiverOptionsTests.cs. Supports WASAPI playback selector in Settings and Android `--audio-dup` / `--audio-source=mic` routing; live audio device switch & Android 11+ dup/mic device checks pending. |
| R7 | Startup | DONE (not tested on real device) | SettingsStore.cs, StartupManager.cs, MainWindow.xaml.cs, DesktopReceiver.cs, Preferences.cs, Strings.json, ReceiverOptionsTests.cs. StartWithWindows (default off) + StartMinimized (default true) Registry Run integration; real Windows reboot autostart check pending. |
| R8 | Monitor selection | DONE (not tested on real device) | SettingsStore.cs, Casting.cs (Core), DisplayProfile.cs, MonitorEnumerator.cs, PlayerWindow.cs, MainWindow.xaml.cs, DesktopReceiver.cs, Preferences.cs, Sessions.cs, Strings.json, ReceiverOptionsTests.cs. Chooses target display for AirPlay & Android windows (preserving per-device saved placements); multi-monitor live check pending. |
| R9 | Update consent | DONE (not tested on real device) | SettingsStore.cs, UpdatePanel.cs, Shell.cs, Strings.json, ReceiverOptionsTests.cs. AutoCheckUpdates defaults off, prompts once via consent drawer before any GitHub API call, and never auto-downloads; live interactive first-run & GitHub check pending. |
| C1 | Theme schema | DONE (not tested on real device) | ThemeDocument.cs, ThemeTokens.cs, docs/schemas/theme.schema.json, CustomizeTests.cs. Defines schemaVersion=1 theme JSON format, field-level validator, remote-URL/traversal rejection, and ToThemeTokens() mapping. |
| C2 | Layout schema | DONE (not tested on real device) | LayoutDocument.cs, docs/schemas/layout.schema.json, CustomizeTests.cs. Defines schemaVersion=1 layout JSON format, sidebar/sections/toolbar/grid validation, and ToToolbarPosition() mapping. |
| C3 | Presets | DONE (not tested on real device) | CustomizePresets.cs, CustomizeTests.cs. Defines 5 built-in themes (Default, Light, OLED Black, High Contrast WCAG AAA, Midnight Blue), 5 built-in layouts (Default, Compact, Streamer, Presenter, Multi-device Grid), Duplicate(), and ComputeContrastWarnings(). |
| C4 | Editor | DONE (not tested on real device) | SettingsStore.cs, CustomizeStore.cs, CustomizePage.cs, Design.cs, Shell.cs, Strings.json, CustomizeTests.cs. Customize page with Themes/Layouts tabs, live miniature Main + Device previews, swatch/hex color pickers, contrast warnings, and Undo/Reset/Save/Rename/Delete; interactive GUI walk pending. |
| C5 | Import and reload | DONE (not tested on real device) | CustomizeStore.cs, CustomizePage.cs, Shell.cs, Strings.json, CustomizeTests.cs. Supports JSON Import/Export, Open folder, debounced FileSystemWatcher hot-reload, remote-URL/size guards, and Default fallback + diagnostics banner; GUI picker & external edit watch check pending. |
| C6 | Live application | DONE (not tested on real device) | TrayMenuModel.cs, Design.cs, Shell.cs, Devices.cs, TrayController.cs, CustomizePage.cs, AndroidViewer.cs, ThemeManager.cs, PlayerOverlayWindow.xaml/.cs, PlayerWindow.cs, DesktopReceiver.cs. Live switches themes/layouts across Avalonia main shell, tray menus, Android viewer, and WPF receiver + Win11 backdrop/compact header without restart; interactive multi-window visual check pending. |
| M1 | Concurrent devices | NOT STARTED | |
| M2 | Grid | NOT STARTED | |
| M3 | Per-session options | NOT STARTED | |
| N1 | History and reconnect | NOT STARTED | |
| N2 | Wireless pairing and QR | NOT STARTED | |
| N3 | Files and APKs | NOT STARTED | |
| N4 | Clipboard | NOT STARTED | |
| N5 | Screen and power | NOT STARTED | |
| N6 | Virtual display | NOT STARTED | |
| N7 | Key mapping | NOT STARTED | |
| W1 | Android camera | NOT STARTED | |
| W2 | Virtual camera | NOT STARTED | |
| X1 | AirPlay video | NOT STARTED | |
| Z1 | Cast research | NOT STARTED | |
| Z2 | Miracast | NOT STARTED | |
| Z3 | Secure screens | NOT STARTED | |
| Z4 | Audio return research | NOT STARTED | |
| D1 | Features | NOT STARTED | |
| D2 | Wiki | NOT STARTED | |
| D3 | Release | NOT STARTED | |

## Decisions (what, why, source)
- The new brief supersedes the previous development branch and authorizes development pushes. Started at origin/main bd58690 then fast-forwarded the new branch to local 0adc0e5 to keep 1.1. Preserve main, old tags and release assets. Existing approval and hardware evidence still matter for release quality.
- Versions checked in .deps/UxPlay/uxplay.cpp, the scrcpy distribution and src project files. Use portable code and preserve Linux.

- B1 uses a per-process, non-inheritable job handle for managed tools and preserves unrelated user processes. See [Microsoft job objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects) and [pipe options](https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions). The native status callbacks are in src/MirrorDeck.Native/airplay/airplay_receiver.cpp and discovery/dnssd_publisher.cpp.
- [DNS-SD registration](https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsserviceregister) is asynchronous. Keep context alive across timeout and use [registration cancellation](https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsserviceregistercancel) for pending registrations. See the native publisher and tests.
- Reused the WPF surface and separate overlay. For external Android windows see [SetParent](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setparent) and [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos). The child must belong to the newly launched scrcpy process. Cross-process DPI behavior is hardware-sensitive, so retain a separate-window fallback.


- A1 uses an immutable Core snapshot for cross-thread reads. Session<TWindow> stays with its owning dispatcher. See src/MirrorDeck.Core/SessionManager.cs and tests/MirrorDeck.Core.Tests/SessionTests.cs. Existing engine events in EngineProtocol.cs lack a reliable run ID on all responses, so a fresh managed ID protects managed callbacks only.
- A2 keeps global settings at the JSON root. See [the store](src/MirrorDeck.Core/SettingsStore.cs) and [migration tests](tests/MirrorDeck.Core.Tests/SettingsTests.cs). The older store preserves unknown values via JsonExtensionData. Devices keys hash the mode and identifier together. These hashes can be linked across sessions, so exclude them from logs and exports. No trust or control permission is granted by a preference.
## Known issues / bugs found
- B1 reproduced before edits. On 0adc0e5 open Devices → Start receiving, then close the Windows receiver. An isolated source copy with temp data, loopback and timed close recorded the same shell PID 6116 visible → hidden → visible and receiver counts 0 → 1 → 0 (artifacts/1.2/repro/out/trace.txt). Shell.Receive explicitly hid Avalonia, awaited WindowsPlatform.OpenAsync launching Receiver.exe --receive-airplay, then showed Avalonia. No UAC or restart was needed.
## Needs the user (hardware tests, manual steps, confirmations)
- iPhone, iPad, Android, VR and capture tests are pending. No remote 1.1 tag at start. gh absent from PATH. The wiki remote returned repository not found on 15 December. If the Wiki tab has no pages, enable Wiki and save its first page before D2 publication. Check permissions first if a page already exists.
## Session log (newest first)
### 2026-12-15 19:15 — Gemini
- Did: Finished C6 live application of custom themes and layouts without restart across core snapshot (`TrayMenuModel.cs`), Avalonia shell (`Design.cs`, `Shell.cs`, `Devices.cs`, `TrayController.cs`, `CustomizePage.cs`, `AndroidViewer.cs`), and WPF receiver (`ThemeManager.ApplyCustomToApp`, `ApplyWindowBackdrop` Win11 Mica/Acrylic support, `PlayerOverlayWindow`, `PlayerWindow.ApplyAppearance`, `DesktopReceiver.ApplyCustomization`), keeping the 1-arg `ThemeManager.ApplyToApp` reflection contract intact for `WindowTests`.
- Verified how: Full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), `Core.Tests`, `App.Tests`, `WindowTests`, and `linux-x64` cross-publish all passed (0 warnings, 0 errors). Phase P7 (`C1–C6`) is now complete.
- Not done / left: Visual inspection across all open desktop/tray/player windows under custom themes, Mica/Acrylic backdrops, compact headers, and top-nav (`hidden`) sidebar mode remains in `TEST_CHECKLIST.md`. Next task is M1.
### 2026-12-15 20:35 — Gemini
- Did: Implemented C5 file sharing, hot-reload, and schema fallback (`CustomizeStore.ImportThemeFile`/`ExportThemeFile`/`ImportLayoutFile`/`ExportLayoutFile`, `ResolveActiveTheme`/`Layout` with fallback flag, debounced `FileSystemWatcher` via `StartWatching`, Avalonia `StorageProvider` Import/Export buttons + Open folder + broken-file diagnostics banner in `CustomizePage.cs` / `Shell.cs` / `Strings.json`, plus `TestCustomizeImportExportHotReloadAndFallback` in `CustomizeTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including `CustomizeTests`), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Interactive file-picker Import/Export, external text-editor save triggering hot-reload, and inspecting a malformed `.json` warning banner in the live UI remain in `TEST_CHECKLIST.md`. Next task is C6.
### 2026-12-15 20:28 — Gemini
- Did: Implemented C4 Customize page & visual Theme/Layout editor (`SettingsStore.ActiveThemeId`/`ActiveLayoutId`, `CustomizeStore.cs` CRUD + read-only built-in protection, `CustomizePage.cs`, `"Customize"` nav rail entry + icon in `Shell.cs` / `Design.cs` / `Strings.json`, plus `Shell.Smoke()` coverage). Includes separate Themes & Layouts tabs, **Duplicate & edit**, live miniature Main + Device window previews, hex/swatch color pickers, WCAG contrast warnings, sidebar/section reordering, Undo, Reset, Save, Rename, and Delete. Added `TestCustomizeStoreCrud()` in `CustomizeTests.cs`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including `CustomizeTests`), `App.Tests`, `MirrorDeck.Tests`, staged preview `--smoke` (visiting `Customize`), and `linux-x64` cross-publish all passed.
- Not done / left: Interactive palette clicking, slider dragging, Undo/Reset, and custom theme editing in the running desktop window remain in `TEST_CHECKLIST.md`. Next task is C5.
### 2026-12-15 20:17 — Gemini
- Did: Implemented C3 built-in Theme & Layout presets (`CustomizePresets.cs`) providing 5 built-in themes (`default`, `light`, `oled-black`, `high-contrast`, `midnight-blue`), 5 built-in layouts (`default`, `compact`, `streamer`, `presenter`, `multi-device-grid`), safe `DuplicateTheme`/`DuplicateLayout` helpers, and `ComputeContrastWarnings` WCAG AA checker. Added full preset/contrast assertions in `CustomizeTests.cs`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including `CustomizeTests`), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Interactive preset selection & duplication covered in C4–C6. Next task is C4.
### 2026-12-15 20:10 — Gemini
- Did: Implemented C2 Layout JSON format & schema (`LayoutDocument.cs`, `docs/schemas/layout.schema.json`, and layout validation/round-trip tests in `CustomizeTests.cs`). Validates sidebar position/width, section IDs & duplicates, device list style, viewer toolbar position, device header style, and multi-device grid preset.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Layout editor & live sidebar/section rendering covered in C3–C6. Next task is C3.
### 2026-12-15 20:05 — Gemini
- Did: Implemented C1 Theme JSON format & schema (`ThemeDocument.cs`, `ThemeTokens.cs` metadata extensions, `docs/schemas/theme.schema.json`, and `CustomizeTests.cs`). Validates `schemaVersion=1`, hex colors (`#RRGGBB`/`#AARRGGBB`), typography/shape/density/backdrop/deviceHeader bounds, and rejects remote URLs or `..` traversal in `backgroundImage`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including `CustomizeTests`), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Visual application & editor UI covered in C3–C6. Next task is C2.
### 2026-12-15 19:57 — Gemini
- Did: Implemented R9 optional GitHub Releases update check (`SettingsStore.AutoCheckUpdates`/`UpdateCheckPrompted` defaulting `false`, Settings opt-in toggle in `UpdatePanel.cs`, non-blocking first-run consent drawer & opt-in notification check in `Shell.cs` / `Strings.json` making zero HTTP calls before consent and never auto-downloading, plus `TestUpdateConsentDefaults` in `ReceiverOptionsTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), and `linux-x64` cross-publish all passed.
- Not done / left: Launching with a fresh `settings.json` to test the first-run consent prompt and opting in against a live GitHub Releases endpoint remain in `TEST_CHECKLIST.md`. Phase P6 (`R1–R9`) is now complete; next is Phase P7 (`C1–C6`).
### 2026-12-15 19:50 — Gemini
- Did: Implemented R8 Preferred monitor selector for device windows (`SettingsStore.TargetMonitor`, `CastRequest.WindowX`/`WindowY` emitting `--window-x`/`--window-y`, `PlayerWindow.ApplyTargetMonitor` with DPI-aware `ComputeWindowOrigin`, `DesktopReceiver.ApplyTargetMonitor` also refreshing `AutoAdvertisedDisplay`, monitor selector in `Preferences.cs` / `Sessions.cs` / `Strings.json`, plus `TestMonitorPlacementAndCastWindowOrigin` in `ReceiverOptionsTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Selecting a secondary monitor in Settings and verifying new AirPlay and Android viewer windows open centered on that display (and restart when **Match AirPlay resolution** is active) remains in `TEST_CHECKLIST.md`. Next task is R9.
### 2026-12-15 19:40 — Gemini
- Did: Implemented R7 Start with Windows & start minimized to tray (`SettingsStore.StartMinimized`, `AppSettings.BuildAutostartCommand`, `StartupManager.SetEnabled(enable, startMinimized)`, `DesktopReceiver.SyncAutostart`/`ApplyStartupSettings`, Windows toggles in `Preferences.cs` / `Strings.json`, plus `TestAutostartCommand` in `ReceiverOptionsTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Enabling **Start Mirror Deck with Windows** in Settings, rebooting/signing back into Windows, and verifying tray launch without taskbar flash remain in `TEST_CHECKLIST.md`. Next task is R8.
### 2026-12-15 19:35 — Gemini
- Did: Implemented R6 audio output picker & Android audio routing (`AndroidAudioMode` emitting `--audio-dup` / `--audio-source=mic` in `Core/Casting.cs`, cached `AudioDeviceDto[]` + `GetAudioDevices`/`ApplyAudioDevice` bridges in `MainWindow.xaml.cs` and `DesktopReceiver.cs`, Settings **Audio output** device selector in `Preferences.cs`, Android audio routing selector in `App/Casting.cs` / `Sessions.cs` / `Strings.json`, plus `TestAndroidAudioModes` in `ReceiverOptionsTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, and `linux-x64` cross-publish (0 warnings, 0 errors) all passed.
- Not done / left: Selecting a secondary WASAPI playback endpoint during AirPlay streaming and testing Android `--audio-dup` (Android 11+) and `--audio-source=mic` on real phones remain in `TEST_CHECKLIST.md`. Next task is R7.
### 2026-12-15 19:29 — Gemini
- Did: Implemented R5 Access control (`MD_PIN_PASSWORD` + `password[64]` in `mirrordeck.h`, `airplay_receiver.h/.cpp` using UxPlay `pin_pw=2` + `cbs.passwd`, `NativeMethods.cs`, `EngineProtocol.cs`, `TrustedDevice.Blocked`, `IDeviceStore.SetBlocked`, DPAPI encrypted `airplay-password.bin` in `TrustStore.cs`, `AccessPolicy.cs`, `Block` button in `ApprovalDialog`, auto-deny enforcement in `MainWindow.xaml.cs`, Settings **Access control** card in `Preferences.cs`, and Block/Unblock in `Devices.cs`). Added tests across `native_tests.cpp`, `ReceiverOptionsTests.cs`, and `MirrorDeck.Tests`.
- Verified how: Native build + `MirrorDeck.NativeTests.exe` (including loopback `MD_PIN_PASSWORD` start/stop), Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Testing iPhone pairing under Fixed access password, triggering Block/Unblock during an incoming request, and verifying `Only allow remembered devices` rejects unremembered devices remain in `TEST_CHECKLIST.md`. Next task is R6.
### 2026-12-15 19:22 — Gemini
- Did: Implemented R4 live receiver display name sync (`SettingsStore.NormalizeDisplayName` 1–63 char control-char sanitization, `DesktopReceiver.ApplyDisplayName` -> `MainWindow.ApplyDisplayNamePreferenceAsync` updating UI boxes, `engineHost.SetDeviceNameAsync`, and restarting active AirPlay/Miracast discovery, clear `"Receiver name (shown on iPhone / AirPlay)"` label in `Preferences.cs` / `Strings.json`, plus `TestDisplayNameNormalization` in `ReceiverOptionsTests.cs`).
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Changing Receiver name in Settings while AirPlay is active and confirming the updated name appears immediately in iPhone Control Center remains in `TEST_CHECKLIST.md`. Next task is R5.
### 2026-12-15 19:16 — Gemini
- Did: Implemented R3 advertised AirPlay resolution & refresh rate (`DisplayProfile.cs`, `MonitorEnumerator.cs` using Win32 `EnumDisplayMonitors`/`GetMonitorInfoW`/`EnumDisplaySettingsW`, `SettingsStore.AutoAdvertisedDisplay`, live injection in `MainWindow.xaml.cs` and `DesktopReceiver.cs`, and Settings toggle in `Preferences.cs` / `Strings.json`). Added `TestDisplayProfile()` to `ReceiverOptionsTests.cs`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Connecting an iPhone across primary/secondary monitors of different resolutions/refresh rates (and toggling the setting off for manual override) remains in `TEST_CHECKLIST.md`. Next task is R4.
### 2026-12-15 19:08 — Gemini
- Did: Implemented R2 independent Audio-only AirPlay receiver toggle across `mirrordeck.h`, `airplay_receiver.h/.cpp` (gates UxPlay Screen Mirroring feature bit 7 & packet ingestion on `allow_mirroring` while keeping audio-only RAOP active), `NativeMethods.cs`, `EngineProtocol.cs`, `SettingsStore.cs` (`AirPlayAudioOnlyEnabled`, `IsAirPlayReceiverActive`), `MainWindow.xaml.cs`, `DesktopReceiver.cs`, `Receiving.cs`, `Shell.cs` (`SetAudioOnlyAirPlayAsync`, `TrayToggleAudioOnlyAirPlay`), and `Devices.cs` (`Strings.json`). Added tests in `native_tests.cpp` and `ReceiverOptionsTests.cs`.
- Verified how: Native build + `MirrorDeck.NativeTests.exe` (including loopback `allow_mirroring = 0` start/stop), Release build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Physical iPhone audio playback check when only **Audio-only AirPlay speaker** is enabled (verifying iOS lists PC as speaker without Screen Mirroring) remains in `TEST_CHECKLIST.md`. Next task is R3.
### 2026-12-15 19:01 — Gemini
- Did: Implemented R1 keep-PC-awake guard (`PowerAwake.cs`, `PowerAwakeWindows.cs`, `SettingsStore.cs`, `Shell.cs`, `Preferences.cs`, `Strings.json`) using `SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)` while sessions are active and restoring normal sleep on end/toggle-off/exit. Added `PowerAwakeGuard` and setting round-trip tests in `ReceiverOptionsTests.cs`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including `ReceiverOptionsTests`), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- Not done / left: Physical Windows idle-sleep/display-timeout soak test during an active AirPlay/Android session remains in `TEST_CHECKLIST.md`. Next task is R2.
### 2026-12-15 18:54 — Gemini
- Did: Implemented V5 full Quality presets (`SettingsStore.cs`, `MainWindow.xaml/.cs`, `DesktopReceiver.cs`, `Preferences.cs`, `Strings.json`) mapping Low latency (gaming) / Balanced / Quality (presentation) / Ultra across all 9 parameters (`VideoMbps`, `VideoBufferMs`, `MaxWidth`, `MaxHeight`, `MaxFps`, `AllowH265`, `LowLatency`, `Scaling`, `AirPlayAudioBufferMs`) with live forwarding from Avalonia Settings to the Windows WPF receiver (`ApplyQualitySettings`) and full `SyncQualityUiFromSettings` refresh. Added comprehensive preset assertions to `ViewerToolsTests.cs`.
- Verified how: Release build (0 warnings, 0 errors), `Core.Tests` (including full `QualityPreset` tests), `App.Tests`, full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), and `linux-x64` cross-publish all passed.
- Not done / left: Physical iPhone/Android latency & visual verification comparing Low latency vs Balanced vs Quality presets remains in `TEST_CHECKLIST.md`. Phase P5 (`V1–V5`) is now complete; next is R1.
### 2026-12-15 18:45 — Gemini
- Did: Implemented V4 Clean feed window for OBS across `ViewerTools.cs` (`CleanFeedOptions`), `SettingsStore.cs`, `Casting.cs` (Android clean-feed toggle sharing `CleanFeedOptions.WindowTitle` and resolution with VR Deck without duplicating logic), `video_renderer.h/.cpp` & `mirrordeck_api.cpp` (dedicated secondary DXGI swapchain `clean_` via `md_attach_clean_feed`/`md_detach_clean_feed` rendering Fit/1.0x/rotation onto configurable Black/Chroma Green/Chroma Blue background), `EngineProtocol.cs`/`EngineHost.cs`/`Engine`, `CleanFeedWindow.cs`, `MainWindow.xaml.cs`/`DesktopReceiver.cs`, `TrayController.cs`/`Shell.cs` (active checkbox in device tray submenu), and `Preferences.cs` (`Strings.json`). Added `ViewerToolsTests.cs`, `CleanFeedWindow` test in `WindowTests`, and headless check in `native_tests.cpp`.
- Verified how: Native build (`MirrorDeck.Native.dll`) + `MirrorDeck.NativeTests.exe` (ALL NATIVE TESTS PASSED), Release managed build (0 warnings, 0 errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Live OBS Studio Window Capture of both AirPlay `CleanFeedWindow` and Android clean feed mode, chroma green/blue keying check, and mid-stream resolution switch remain in `TEST_CHECKLIST.md`. Next task is V5.
### 2026-12-15 18:35 — Gemini
- Did: Implemented V3 MP4 (H.264 + AAC) recording (`recorder.h/.cpp`, `audio_engine.h/.cpp`, `video_renderer.h/.cpp`, `mirrordeck_api.cpp`) with PCM audio tap, wall-clock-anchored AAC timestamps, video-only fallback when AAC MFT is unavailable, and immediate SinkWriter finalization on write failure. Updated `PlayerOverlayWindow.xaml/.cs`, `PlayerWindow.cs`, `AndroidViewer.cs`, `Sessions.cs`, and `TrayMenuModel.cs` for `<Device>_YYYY-MM-DD_HH-mm-ss.mp4` naming, live elapsed `mm:ss` recording timers, Open-folder toast on stop, and tray `● REC` indicator. Updated `native_tests.cpp`, `TrayTests.cs`, and `WindowTests`.
- Verified how: Native build + `MirrorDeck.NativeTests.exe` (reopened MP4 verified valid), Release managed build (0 warnings/errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Live AirPlay audio+video MP4 playback, Android scrcpy `--record` finalization on disconnect, and disk-full write error test remain in `TEST_CHECKLIST.md`. Next task is V4.
### 2026-12-15 18:29 — Gemini
- Did: Implemented V2 configurable screenshots (`MediaPaths.cs`, `SettingsStore.cs`, `Preferences.cs`, `Shell.cs`, `Sessions.cs`, `PlayerOverlayWindow.xaml/.cs`, `PlayerWindow.cs`, `MainWindow.xaml.cs`, `DesktopReceiver.cs`, `Strings.json`). Defaults to `Pictures\Mirror Deck` with `<Device>_YYYY-MM-DD_HH-mm-ss.png` collision-safe naming, configurable folder & clipboard copy toggle in Settings, clickable "Open folder" toast action in `PlayerOverlayWindow` (and inline Open folder button in Android/VR session panel), and clipboard image copy for both AirPlay/Miracast and Android/VR captures. Added `MediaPathsTests.cs` and toast button checks in `WindowTests`.
- Verified how: Release solution built with 0 warnings/errors. `Core.Tests` (including `MediaPathsTests`), `App.Tests`, `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Live AirPlay and Android PNG capture, "Open folder" Explorer launch, and clipboard paste check remain in `TEST_CHECKLIST.md`. Next task is V3.
### 2026-12-15 18:24 — Gemini
- Did: Implemented V1 in-window viewer toolbar (`ViewerTools.cs`, `SettingsStore.cs`, `DeviceSettings.cs`, `video_renderer.cpp`, `PlayerWindow.cs`, `PlayerOverlayWindow.xaml/.cs`, `MainWindow.xaml.cs`, `DesktopReceiver.cs`, `Preferences.cs`, `Strings.json`). Added 1:1 native pixel scale mode in native D3D11 renderer & `DeviceView`, Rotate Left (`↺`) alongside Rotate Right (`↻`), `ZoomSlider` (`50%–400%`) synced with `ZoomBtn`, `CleanFeedBtn`, and configurable `ToolbarPosition` (`Bottom`/`Top`/`Left`/`Right`/`Floating`/`Hidden`) live-updated from Settings. Updated `SettingsTests.cs` and `WindowTests/Program.cs`.
- Verified how: Native build + `MirrorDeck.NativeTests.exe` (including replay), Release managed build (0 warnings/errors), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, and `linux-x64` cross-publish all passed.
- Not done / left: Physical AirPlay stream verification of 1:1 pixel scaling, Rotate Left/Right, Zoom slider dragging, and toolbar auto-hide across all 6 dock positions remain in `TEST_CHECKLIST.md`. Next task is V2.
### 2026-12-15 18:19 — Gemini
- Did: Implemented F1 full Fix connection page (`ConnectionDiagnostics.cs`, `NetworkDiagnostics.cs`, `ConnectionHelp.cs`, `Shell.cs`, `Devices.cs`, `Strings.json`, `ConnectionDiagnosticsTests.cs`). Covers all 7 checks (mDNS/DNS-SD discovery, Windows Firewall Private LocalSubnet rules via read-only `HNetCfg.FwPolicy2`, network profile, VPN/virtual adapters + local advertised IPv4, guest Wi-Fi / client isolation guidance, bounded ADB status, and AirPlay port conflict detection), explicit UAC confirmation drawers with reversible firewall rule add/remove and public-to-private network switch, and a redacted "Copy report" button.
- Verified how: Release solution built with 0 warnings/errors. Full `./scripts/run-all-tests.ps1` passed (including `ConnectionDiagnosticsTests`, x64/ARM64 Receiver builds, native C++ build & tests, 22,000 fuzz inputs, WPF smoke, 4K60 H.264/HEVC engine tests, engine crash recovery, `WindowTests`, preview `--smoke`, `--linux-layout`, `--test-viewer`, `--airplay-loopback-test`) and `linux-x64` cross-publish passed.
- Not done / left: Interactive UAC firewall add/undo, public network profile switch, conflicting port/VPN reproduction, and clipboard paste check remain in `TEST_CHECKLIST.md`. Next task is V1.
### 2026-12-15 18:14 — Gemini
- Did: Implemented T1 unified system tray (`TrayMenuModel.cs`, `TrayController.cs` via Avalonia `TrayIcon` + `NativeMenu`), Windows Taskbar Jump List (`TaskbarJumpList.cs` forwarding `--toggle-airplay`, `--fix-connection`, `--recordings`, `--settings` via B1 IPC), `DesktopReceiver` tray/session action bridges, and `CloseToTray` setting + one-time close notice drawer in `Shell.cs` and `Preferences.cs` (`Strings.json`). Added `tests/MirrorDeck.Core.Tests/TrayTests.cs`.
- Verified how: Release solution built with 0 warnings/errors. `Core.Tests` (including `TrayTests`), `App.Tests`, `MirrorDeck.Tests`, `WindowTests`, staged preview checks (`--smoke`, `--smoke --linux-layout`, `--smoke --test-viewer`, `--airplay-loopback-test`), and `linux-x64` cross-publish all passed.
- Not done / left: Interactive Windows tray left/right-click, jump list task launches, first-close-to-tray prompt, and Linux tray DE behavior remain in `TEST_CHECKLIST.md`. Next task is F1.
### 2026-12-15 18:07 — Gemini
- Did: Implemented A5 central shortcut registry (`src/MirrorDeck.Core/HotkeyManager.cs`) with conflict detection, reserved OS chord guards, control-mode unmodified-key pass-through, and persistence in `AppSettings.Hotkeys`. Wired `PlayerWindow.cs`, `PlayerOverlayWindow.xaml/.cs` (dynamic tooltip updates + `ToggleMute`/`ToggleRecording` bindings), `MainWindow.xaml.cs`, `DesktopReceiver.cs`, `AndroidWindow.xaml.cs`, `AndroidViewer.cs`, `Sessions.cs`, and added the rebindable "Keyboard shortcuts" card in `Preferences.cs` (`Strings.json`). Added `tests/MirrorDeck.Core.Tests/HotkeyTests.cs` and rebound-shortcut coverage in `tests/MirrorDeck.WindowTests/Program.cs`.
- Verified how: Release solution built with 0 warnings/errors. `Core.Tests` (including `HotkeyTests`), `App.Tests`, `MirrorDeck.Tests`, `WindowTests` (rebound `TogglePin` verification on a real `PlayerWindow`), and `linux-x64` cross-publish passed.
- Not done / left: Manual interactive key-capture in Settings and typing into a controlled Android phone while viewer shortcuts are bound remain in `TEST_CHECKLIST.md`. Next task is T1.
### 2026-12-15 18:02 — Gemini
- Did: Implemented A4 rotating privacy-filtered logger in `src/MirrorDeck.Core/AppLog.cs` (1 MiB rotation, up to 3 archives, IPv4/IPv6/MAC/hex-hash/user-path/email/control-char scrubbing, allowlisted field keys, non-throwing I/O failure tracking). Wired into `MirrorDeck.Receiver/MainWindow.xaml.cs` (`AppendLogLine`), `MirrorDeck.App/ShellModel.cs`, `Shell.cs`, `Receiving.cs`, `Sessions.cs`, and added "Open logs folder" in `Preferences.cs` (`Strings.json`). Added `tests/MirrorDeck.Core.Tests/LogTests.cs`.
- Verified how: Release solution built with 0 warnings/errors. `Core.Tests` (including `LogTests` rotation, directory-collision and file-lock failure handling, and redaction), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- Not done / left: Manual "Open logs folder" click and live session log inspection remain in `TEST_CHECKLIST.md`. Next task is A5.
### 2026-12-15 17:58 — Gemini
- Did: Implemented A3 unified theme tokens in `src/MirrorDeck.Core/ThemeTokens.cs` (`ThemeCatalog.DefaultDark` and `DefaultLight`, WCAG contrast helper) and wired both Avalonia (`Design.cs`, `WindowChrome.cs`, `AndroidViewer.cs`, `Shell.cs`, `Devices.cs`, `Casting.cs`, `Preferences.cs`) and WPF (`ThemeManager.cs`, `App.xaml`, `PlayerOverlayWindow.xaml`, `PlayerWindow.cs`, `MainWindow.xaml.cs`, `DesktopReceiver.cs`, dialog XAMLs). Added live theme forwarding to `DesktopReceiver` and `ThemeTests.cs`.
- Verified how: Release solution built with 0 warnings/errors. `Core.Tests` (including `ThemeTests`), `App.Tests`, `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, preview staging, `--smoke`, and `linux-x64` cross-publish passed. Pixel comparison of pre/post A3 screenshots showed 0% diff on all 6 Avalonia captures and expected 0.4%–2.4% unified secondary/success/accent alignment on WPF captures (visually inspected `home.png`, `dark.png`, `device-bar.png`).
- Not done / left: Manual Windows High Contrast and live desktop+receiver theme switching during an active AirPlay session remain in `TEST_CHECKLIST.md`. Next task is A4.
### 2026-12-15 17:48 — Gemini
- Started by Gemini, state found: clean dev/1.2-beta at 9d2a85c, synced with origin, no stashes. Release solution build passed with 0 warnings/errors; Core.Tests and App.Tests passed. Spot-checked A2, A1, and B1 — code and statuses match. Continuing from Resume here with A3.
- Verified how: `git status -sb`, `git log --oneline -20`, `dotnet build MirrorDeck.sln -c Release`, `dotnet run --project tests/MirrorDeck.Core.Tests -c Release`, `dotnet run --project tests/MirrorDeck.App.Tests -c Release`.
- Not done / left: A3 through D3.
### 2026-12-15 17:46 — Codex
- Did: Implemented A2 in src/MirrorDeck.Core/SettingsStore.cs and DeviceSettings.cs. Upgrades keep the original global keys, unknown fields, trust records and placements. The Devices section stores a separate rotation, Fit/Fill/Stretch mode and zoom for remembered AirPlay and Miracast senders. Forget and Clear all remove the view. Fullscreen preserves the previous windowed view. The desktop Settings page warns about a newer file and leaves it untouched.
- Did: Extended HANDOFF.md with a takeover guide, implementation order and links to the next source files. See b7ffdcb for A1 and the earlier entries for work that predates this session.
- Verified how: Release solution built with zero warnings or errors. Core migration and isolation tests, App tests, WPF toolbar and fullscreen tests passed. Linux x64 self-contained cross-publish succeeded on Windows. The Windows suite passed, including native replay, parser smoke tests, job cleanup, viewer fixture and ten AirPlay loopback cycles. Logs in artifacts/1.2/a2-build.log, a2-linux.log and a2-verified.log are local only. Gitleaks reported no staged findings.
- Not done / left: A2 has no real-device upgrade or sender reconnect result. Only Windows receiver viewers consume these new view preferences. Android and VR still use their existing paths. No Linux runtime, physical device, capture, headset, owner acceptance, Wiki or release test. Next engineering task is A3. The app still reports 1.1.0-beta.1 until D3.
### 2026-12-15 17:41 — Codex
- Did: Added SessionManager in Core and integrated it in the Avalonia session flow, WPF receiver and legacy Android and HDMI panels. Each run has a new ID. It tracks cancellation, the hosted window, mute, volume, rotation and recording state. scrcpy recording is tracked as requested because the process does not confirm recording start here. Only one active cast is allowed. Added onboarding instructions above.
- Verified how: scripts/run-all-tests.ps1 passed, including the new Core contention and stale-callback tests, desktop viewer fixture, WPF window, child job, loopback, native suite, 22,000 malformed inputs and 240/240 frames for both 4K replays. Local log in artifacts/1.2/a1-verified.log.
- Not done / left: B2/B3/A1 need the hardware checklist. Before M1, propagate run IDs across native events and replace the single foreground slot only after routing per-device media safely. V1/V3/V4 should store the toolbar, recorder and clean feed on the owning session.
### 2026-12-15 17:35 — Codex
- Started by Codex, state found: clean dev/1.2-beta at a4a9c5a, no stashes. The pasted 17:30 handoff matches the repository. No new remote commits.
- Verified how: Release solution build passed with zero warnings and errors. App tests passed, including the child job check. Ten native AirPlay loopback cycles passed in 12.495 s using the existing preview.
- Not done / left: Hardware acceptance is still pending. Continuing with A1.
### 2026-12-15 17:30 — Codex
- Did: Pushed B1, B2 and B3 checkpoints and built a fresh shallow GitHub clone at f7fd006 in artifacts/1.2/clean-f7fd006. Main and release tags are untouched. All 50 roadmap rows are in the table.
- Verified how: Fresh managed solution build had zero errors and warnings. Core and App test programs passed with the locally prepared SDK and NuGet cache. Full native and media tests ran separately in the original checkout. The new guide in docs/BUILD.md records the commands.
- Not done / left: Pausing at the P1 checkpoint per roadmap §0.10. B2 and B3 need hardware acceptance and follow-up as recorded. Start the remaining implementation with A1. F1 has only the initial drawer. Later phases including tray replacement, advanced tools, customization, multi-device, publication and releases remain pending. Current version metadata still says 1.1.0-beta.1. Keep old assets intact.
### 2026-12-15 17:28 — Codex
- Did: Added a themed 34 px device header with transport and recording state, minimize, hide, restore, disconnect, drag, double-click, Ctrl+M/H/W and top-edge fullscreen controls in the Windows receiver. H and Alt+drag preserve prior label behavior. Added placement/fullscreen persistence for remembered devices and improved overlay positioning. Added opt-in experimental AndroidViewer for Windows. Fixed shell reconnect toggling off an active receiver. Shared trust changes between the WPF and Avalonia views.
- Verified how: scripts/run-all-tests.ps1 passed, including WPF controls against a real HWND, a separate-process viewer fixture, both 240/240 4K60 replays, worker recovery in the standalone path, 22,000 malformed inputs and desktop loopback. Linux x64 published from Windows. Final solution build had zero warnings or errors. See artifacts/1.2/verified.log, solution.log, windows/device-bar.png and Devices.png.
- Not done / left: No real device, Snap or mixed-DPI acceptance. In Android mode F11 and shortcuts currently depend on wrapper focus. The scrcpy view has no verified double-click or hover interception. Use the main session buttons for fullscreen and restore. The wrapper is optional. Retest scrcpy focus, recording finalization and saved bounds. Do not claim multi-device support. No public release, version bump or wiki publication.
### 2026-12-15 17:19 — Codex
- Did: B2 audit found async DNS-SD registration storing a pointer to a stack variable beyond timeout and Bonjour keeping a callback pointer past function return. Moved state to owned storage, bounded registration and discovery, guarded Android target selection and added connection guidance. Only publish Ready after the listener and discovery acknowledge success.
- Verified how: Native build and native test suite passed. Windows solution and Core tests passed. Private LAN registration test with a temporary receiver reported Ready after 2.126 seconds and Off after 2.426 seconds. No receiver left running.
- Not done / left: Verify visibility and streams with actual iOS and Android hardware. The initial connection drawer is an entry point for the more detailed F1 checks.
### 2026-12-15 17:14 — Codex
- Did: Reproduced and removed the window swap. Retained Avalonia and hosted WPF windows on a dedicated dispatcher. AirPlay runs the existing native engine inside the desktop, keeping the standalone worker for tests. Added current-user activation IPC and Windows job tracking. Staged 1.2 separately. Version bump remains D3.
- Not done / left: Physical connection, foreground behavior under OS restrictions and real external helper tests. Process assignment occurs immediately after launch, so double-check rapidly spawning descendants. Native crashes can now take down the whole desktop. Existing engine-only firewall rules may need manual review.
- Verified how: Solution built without warnings. App.Tests passed including abrupt parent termination. Ten real native loopback cycles with suppressed discovery passed in 16.4 s total on the staged desktop. Forwarded --settings reached the original shell. Process counts sampled after each toggle showed just the original desktop. No MirrorDeck, adb or scrcpy processes after exit. See docs/dev/TEST_CHECKLIST.md.
### 2026-12-15 — Codex
- Did: Inspected branch, build files, source structure, 1.1 notes and saved the brief.
- Not done / left: B1 through D3.
- Verified how: clean status, no stashes, git history, ls-remote, version output.
