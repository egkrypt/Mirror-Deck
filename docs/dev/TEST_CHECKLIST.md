# 1.2 validation

Record the exact revision, platform, source model, connection type and observed result. Keep keys, IP addresses, account names, raw traces and screen content private. The [1.1 matrix](../TEST-REPORT-1.1.md) remains relevant for regressions.

## First session with the owner

Use the staged Windows preview from `artifacts/1.2/preview/MirrorDeck.App.exe` on the development PC. Leave the other files beside it. Quit any previous version from its tray first so the single-instance check opens the right build. Confirm version **1.2.0-beta.1**. Use a private network and ordinary, non-protected test content.

1. Toggle receiving ten times, leave it on, then open the app a second time. Check that the same window comes forward. On Windows, `Get-Process MirrorDeck* -ErrorAction SilentlyContinue` distinguishes the desktop from its separate media worker.
2. Mirror an iPad for at least two minutes. Try output selection, volume and mute. Note any gaps or audio drift, then disconnect and try an iPhone. Check that no frame or audio from the previous device remains. On failure, note whether discovery, approval or playback failed.
3. Try Samsung over USB with a data cable. Approve debugging on the phone. Verify view-only, then explicitly enable control for a second connection. Repeat with Android wireless pairing. Check whether each device window moves, resizes, hides and restores.
4. If available, run a second source alongside Android. Test individual tray controls, then disconnect one. Confirm the other continues. Stop all sessions, quit from the tray, wait 30 seconds and check for leftover app-owned processes.
5. Record each result below with the tested revision. Share redacted messages and timings only. Keep any unavailable device or adapter unchecked.

## Development build checkpoint

- [x] Fresh shallow GitHub clone of dev/1.2-beta at f7fd006. The release configuration of MirrorDeck.sln built with no warnings or errors. Core and App tests passed in the clone using the prepared local SDK and NuGet cache. See artifacts/1.2/clean-build.log in the development checkout.
- [x] The complete Windows suite ran in the prepared development checkout with native tools and media fixtures. The clean clone check covered managed projects only.
- [x] Linux x64 cross-publish and hosted X11 smoke succeeded. Physical Linux and Wayland tests are pending.
- [ ] Repeat the fresh-clone build with native prerequisites on a clean Windows machine before packaging. D3 now reports 1.2.0-beta.1.

## B1

- [x] Reproduce the original visibility sequence on 0adc0e5 with an isolated copy.
- [x] Run the desktop with --airplay-loopback-test on Windows. The test uses temporary data, suppresses discovery, checks a forwarded --settings launch and performs ten on/off cycles while sampling processes.
- [x] App.Tests launches an owned test child, forcibly ends its parent and checks that Windows ends the child.
- [ ] On a private LAN, toggle AirPlay ten times. Verify one desktop process throughout. Start a second copy, confirm focus and state retention. Quit with a connected phone, leave for 30 seconds, check for remaining app-owned helpers. Repeat with adb and scrcpy and observe any existing unrelated adb service separately.
- [ ] Verify the separate Windows settings and HDMI controls, including manual firewall consent and undo for the new app executable. Test transient network failure, player close and settings persistence.

## B2

- [x] On this Windows private LAN, run --airplay-loopback-test --discovery in a complete developer build. This mode actually advertises a temporary receiver and always asks for approval. DNS-SD registration and native startup reported Ready after 2.126 seconds and Off after 2.426 seconds in the latest test. External visibility still needs a phone.
- [x] Native suite including DNS-SD registration and replay passed. Core tests reject non-private wireless discovery and raw TCP targets and accept an authorized TLS service name.

- [ ] Time startup with receiving enabled on private Ethernet and private Wi-Fi. Verify the advertised name appears on iPhone and iPad. Complete PIN and approval and play audio and video. Reject a second sender and check the old player.
- [ ] Verify public/mixed network, missing mDNS, guest network, port collision and VPN error states and recovery. Check no listener remains after stop.
- [ ] Test Samsung USB authorization, rejection and reconnect. Pair on Android 11+ via code, verify discovery and retry with wireless debugging disabled, and unplug during connection.
- [x] Windows 5206e32. Load the staged MirrorDeck.Core.dll in PowerShell 7.7. Point ProcessRunner at a nonexistent executable and at the App.Tests executable with `--job-child` (a 20-second wait). The missing file returned Windows error 2. RunWithTimeout at 600 ms returned cancellation after 628 ms. Run with the same 8-second cancellation budget used in Casting.cs returned in 8,008 ms. Neither child survived. This exercises the runner in isolation.
- [ ] Repeat missing and hanging tool cases through the Android and VR screens. Confirm the stale selection clears, Start is disabled, the message offers a next step and a subsequent retry with working tools succeeds.

## B3

- [x] Windows receiver window test uses a live video HWND and exercises resize, volume, Fit, Fill, Stretch, zoom, pinning, minimize, hide, restore, fullscreen transitions, header persistence and closing the player while leaving the app open. Inspect artifacts/1.2/windows/device-bar.png.
- [x] --smoke --test-viewer starts a separate fixture window, embeds it, resizes, hides, restores, toggles fullscreen, closes and verifies the child regains its own window. This is not scrcpy or a phone.
- [ ] On Android select **Use Mirror Deck window controls (experimental)** before casting. Verify tap, keyboard typing, drag, window movement, resize, phone rotation and detach on USB and Wi-Fi. Check the recorded file plays after closing. If the viewer fails to attach, leave the option off and use the native scrcpy window.
- [ ] Confirm desktop removal of a remembered device updates the active receiver. Confirm Reconnect opens the existing player or instructions instead of switching off AirPlay.

- [ ] Test AirPlay and Android with mixed DPI screens. Drag the header, use Win+arrows, double-click to maximize and restore, resize all edges, minimize, hide and restore. Confirm controls never interact with the phone.
- [ ] Check F11, Esc, video double-click, Ctrl+M, Ctrl+H and Ctrl+W. Verify fullscreen content is unobscured, preserves aspect and restores to the previous monitor. Disconnect while recording.

## A1

- [x] Core tests race 32 attempts for the same device, block a different transport, stop twice, reconnect with the same ID and inject callbacks from the previous run. Exercise all five session kinds.
- [ ] With a phone, stop and immediately reconnect the same device. Try a different source while the first is starting, playing and stopping. Confirm only one window and one audio stream remain. Repeat after a failed start, unplug and receiver shutdown.
- [ ] Test the separate Android compatibility panel, the optional embedded viewer and HDMI capture. Verify recording files play after cancellation and no unrelated adb process is terminated.
- [ ] Test late recording and disconnect events from the native receiver on fast reconnect. Its messages do not all carry a per-run identifier.

## A2

- [x] Use temporary files for unversioned, v1 and v2 settings. Check compatibility with global values, unknown properties, existing approval defaults, invalid device values, separate receiver modes, forget one and forget all.
- [x] Check that a file declaring version 100 with an unknown theme stays byte-for-byte unchanged after Save.
- [x] Restore 90° rotation, Stretch and 175% zoom on a Windows player. Check the toolbar and verify the view survives entering and exiting fullscreen.
- [ ] On a test Windows account, upgrade a 1.0 or 1.1 install with a trusted device. Confirm settings, pairing, history and placement survive. Never include real settings or trust files in Git.
- [ ] Remember two Apple devices. Give each a different zoom, rotation and scale mode. Close one in fullscreen and one normally. Restart Mirror Deck, reconnect each and confirm its picture. Test one-time approval separately and verify the app saves no view for the unremembered sender.
- [ ] Forget a device from each UI, including during a cast. Reconnect and check the defaults and approval prompt. Clear all trust from the Windows receiver and verify old view choices are gone.

## A3

- [x] Automated screenshot parity: Avalonia Dark/Light captures showed 0% pixel diff; WPF Light/Dark and device header bar visually verified via `MirrorDeck.WindowTests`.
- [ ] Enable Windows High Contrast and verify both Avalonia and WPF receiver windows remain legible. Switch Dark/Light/System in Settings while a Windows receiver player is open and verify live update.

## A4

- [x] `LogTests` verified 1 MiB-style archive rotation, directory-collision and file-lock write failures without throwing, and redaction of IPv4, IPv6, MAC, 64-hex hashes, user paths, emails, newline injection, and non-allowlisted fields.
- [ ] In Settings, click **Open logs folder** and inspect `mirrordeck.log` after AirPlay and Android sessions to confirm no device names, serials, PINs, or IP addresses are recorded.

## A5

- [x] `HotkeyTests` verified parsing (`Ctrl++`, `Ctrl+-`, `Ctrl+0`, `NumPad0`, `OemPlus`), reserved-chord rejection (`Alt+F4`, `Ctrl+Alt+Delete`), conflict detection, single/all reset, `SettingsStore` round-trip, fullscreen `Esc`, and control-mode suppression of unmodified printable keys. `MirrorDeck.WindowTests` verified live `UpdateHotkeys` rebinding on `PlayerWindow`.
- [ ] In Settings → **Keyboard shortcuts**, rebind a viewer shortcut, verify conflict warning when choosing an existing chord, test the new shortcut in `PlayerWindow` and `AndroidViewer`, and confirm typing letters in a controlled Android session still reaches the phone.

## T1

- [x] `TrayTests` verified tooltip/header formatting, privacy filtering (no raw device names or IPs in tooltip), 120-char limit, Linux unavailable labels, and `CloseToTray` persistence. Preview `--smoke`, `--smoke --linux-layout`, `--smoke --test-viewer`, and `--airplay-loopback-test` passed.
- [ ] Left-click tray icon to show/hide main window; right-click tray menu and verify single tray icon only, disabled labels when idle, device submenu actions when connected, Theme switch, and Quit Mirror Deck.
- [ ] Close main window with ✕ and verify one-time tray notice; test **Closing main window** preference switch. Right-click taskbar icon and verify all 4 Jump List tasks forward to the running instance.

## F1

- [x] `ConnectionDiagnosticsTests` verified all 7 checks across healthy LAN, broken LAN, self-owned AirPlay ports, missing/timed-out ADB, Linux mode, and full redaction of IPv4/IPv6/MAC/DisplayName/user paths/hashes in `BuildRedactedReport`.
- [ ] Open **Fix connection** from Devices, Tray, and AirPlay error state. Test **Add firewall rules** (UAC), verify check flips to ✓, then test **Remove rules** (UAC undo). Test **Copy report** and confirm zero personal/network identifiers appear.
- [ ] Test on a Public Wi-Fi network (test **Switch to Private** confirmation and revert in Windows Network Settings), with an active VPN adapter, and with a competing process holding port 7100.

## V1

- [x] Native D3D11 renderer rebuilt and `MirrorDeck.NativeTests.exe` passed. `MirrorDeck.WindowTests` verified `Fit`/`Fill`/`Stretch`/`1:1` cycle, `ZoomSlider` sync, `RotateLeft`, and `ApplyToolbarPosition` vertical/horizontal docking.
- [ ] During a live AirPlay stream, test Rotate Left/Right, Zoom slider drag + `%` reset, `Fit`/`Fill`/`Stretch`/`1:1`, Always on top, and switching **Viewer toolbar position** in Settings (Bottom, Top, Left, Right, Floating, Hidden).

## V2

- [x] `MediaPathsTests` verified component sanitization, `<Device>_YYYY-MM-DD_HH-mm-ss.png/.mp4` naming, collision suffixes, custom vs default directories, and `SettingsStore` round-trip. `WindowTests` verified `ToastOpenBtn` visibility with and without a folder path.
- [ ] Capture screenshots during live AirPlay and Android sessions via toolbar button and hotkey. Confirm PNG saves to `Pictures\Mirror Deck` (and custom configured folder), click **Open folder** on the toast, and enable **Copy screenshots to clipboard** to verify image paste.

## V3

- [x] Native `Recorder` + `MirrorDeck.NativeTests.exe` verified MP4 creation and reopen with FFmpeg (`H.264` + `AAC`). `WindowTests` and `TrayTests` verified elapsed recording badge/timer visibility and tray `● REC` indicator.
- [ ] Record a live AirPlay session with audio and an Android session (`--record`), verify `<Device>_YYYY-MM-DD_HH-mm-ss.mp4` saves to `Videos\Mirror Deck` (and custom configured folder), check elapsed timer accuracy, disconnect mid-recording, and verify the MP4 plays cleanly with A/V sync. Test recording to a full/read-only target.

## V4

- [x] `ViewerToolsTests` verified `CleanFeedOptions` titles, chroma RGB mapping, resolution clamping, `SettingsStore` round-trip, and shared Android/VR clean-feed `CastRequest` arguments. `WindowTests` verified borderless `CleanFeedWindow` (`WindowStyle.None`, `Cursors.None`, `1920x1080`, Chroma Green `#00FF00` background). `MirrorDeck.NativeTests.exe` passed with headless `md_attach_clean_feed`/`md_detach_clean_feed`.
- [ ] During a live AirPlay session, toggle Clean feed from the viewer toolbar and from the system tray submenu; verify OBS Studio captures `"Mirror Deck Clean Feed · <device>"` with zero UI/cursor overlays, test Chroma Green/Blue backgrounds, switch resolution in Settings, and confirm closing the main player auto-closes the clean feed window. Also test Android **Clean feed mode** checkbox.

## V5

- [x] `ViewerToolsTests`, `CastTests`, and `MirrorDeck.Tests` verified `Performance` (Low latency: 6 Mbps, 0 ms video buffer, 720p30, Bilinear, 150 ms audio buffer), `Balanced` (12 Mbps, 50 ms, 1080p60, Bicubic, 220 ms), `Quality` (Presentation: 24 Mbps, 90 ms, 1440p60 H.265, Lanczos, 260 ms), and `Ultra` (40 Mbps, 120 ms, 4K60 H.265, Lanczos, 300 ms). Full `./scripts/run-all-tests.ps1` and `linux-x64` cross-publish passed.
- [ ] Switch between **Low latency (gaming)**, **Balanced**, and **Quality (presentation)** during live Android USB/Wi-Fi and AirPlay sessions; confirm AirPlay receiver restarts cleanly when resolution/FPS/H.265 changes and latency/image sharpness reflect each preset.

## R1

- [x] `ReceiverOptionsTests` verified `PowerAwakeGuard` state transitions, no-op duplicate updates, toggle-off release mid-session, `Dispose()` restoration, and `KeepAwakeDuringSessions` persistence.
- [ ] Start an active AirPlay or Android mirroring session on Windows with short Windows screen/sleep timeouts, confirm the PC stays awake while **Keep PC awake during mirroring sessions** is enabled, and confirm normal sleep resumes when toggled off or disconnected.

## R2

- [x] `MirrorDeck.NativeTests.exe` verified `md_airplay_start` with `allow_mirroring = 0` & `allow_audio_only = 1` binds and stops cleanly; `ReceiverOptionsTests` verified `ToAirPlayStartDto` mirroring vs audio-only flag combinations.
- [ ] Enable **Audio-only AirPlay speaker** on the Devices page (or tray menu) with Screen Mirroring turned off; verify an iPhone lists the PC under AirPlay audio speakers without Screen Mirroring and streams music cleanly. Also confirm toggling Mirroring on/off leaves the audio-only speaker active.

## R3

- [x] `ReceiverOptionsTests` verified `DisplayProfile.ResolveAdvertisedDisplay` across 4K@144Hz -> 3840x2160@60, 1440p@60Hz, 1080p@30Hz, manual override, null fallback, and `AutoAdvertisedDisplay` persistence.
- [ ] On a multi-monitor Windows setup, start AirPlay with **Match AirPlay advertised resolution & refresh rate** enabled vs disabled and confirm the iPhone mirrors at the active monitor's native aspect/resolution cleanly.

## R4

- [x] `ReceiverOptionsTests` verified `AppSettings.NormalizeDisplayName` whitespace trimming, control-character stripping, 63-char truncation, and fallback.
- [ ] While AirPlay is Ready, change **Receiver name (shown on iPhone / AirPlay)** in Settings and click **Save**; confirm an iPhone sees the updated receiver name without restarting Mirror Deck.

## R5

- [x] `MirrorDeck.NativeTests.exe` verified `MD_PIN_PASSWORD` binds cleanly. `ReceiverOptionsTests` verified `AccessPolicy` decisions (blocked, allow-list denial, remembered auto-allow, ask-every-time prompt). `MirrorDeck.Tests` verified DPAPI `airplay-password.bin` encryption, `SetBlocked` exclusion from `IsTrusted` and `GetAirPlayPublicKeys`, and unblock.
- [ ] Configure a fixed password in Settings → **Access control**, connect an iPhone, and confirm iOS prompts for the password. Test **Block** in an approval popup (and Unblock in Settings/Devices) and test **Only allow remembered devices** with an unknown device.

## R6

- [x] `ReceiverOptionsTests` verified `AndroidAudioMode` (`DeviceOutput`, `PhoneAndPc` → `--audio-dup`, `Microphone` → `--audio-source=mic`, and `--no-audio` override).
- [ ] While AirPlay is running, switch **Audio output** device in Settings and confirm sound routes to the selected headset/speaker. Test Android **Play on phone and PC (`--audio-dup`)** (Android 11+) and **Phone microphone (`--audio-source=mic`)** on a real phone.

## R7

- [x] `ReceiverOptionsTests` verified `AppSettings.BuildAutostartCommand` with `--minimized` on/off and default `StartWithWindows == false`, `StartMinimized == true` persistence.
- [ ] Enable **Start Mirror Deck with Windows** and **Start minimized to system tray** in Settings, sign out and back in to Windows, and verify Mirror Deck launches silently into the system tray and opens cleanly on tray click.

## R8

- [x] `ReceiverOptionsTests` verified `DisplayProfile.ComputeWindowOrigin` (primary centering, negative-X secondary centering, oversized clamping), `TargetMonitor` persistence, and `--window-x`/`--window-y` scrcpy args.
- [ ] On a multi-monitor PC, select a secondary display under **Preferred monitor for device windows** in Settings and confirm newly connected AirPlay (without prior saved placement) and Android windows open centered on that monitor.

## R9

- [x] `ReceiverOptionsTests` verified `AutoCheckUpdates` and `UpdateCheckPrompted` default `false` and round-trip cleanly. Full `./scripts/run-all-tests.ps1` and `linux-x64` cross-publish passed (`0` network checks in smoke/loopback/minimized modes).
- [ ] Launch Mirror Deck with a fresh config directory and confirm the **Optional update checks** consent drawer appears once without network calls beforehand; choose **Enable update checks** and verify update availability is notified without automatic download.

## C1

- [x] `CustomizeTests` verified `ThemeDocument` serialization/validation, `ToThemeTokens()`, field-specific error reporting, range enforcement, and rejection of remote URLs or `..` traversal in `backgroundImage`.
- [ ] Export a custom theme from the editor and validate the JSON against the [theme schema](../schemas/theme.schema.json).

## C2

- [x] `CustomizeTests` verified `LayoutDocument` round-trip serialization, `ToToolbarPosition()`, sidebar bounds, duplicate section detection, and grid validation.
- [ ] Export a custom layout from the editor and validate the JSON against the [layout schema](../schemas/layout.schema.json).

## C3

- [x] `CustomizeTests` verified all 5 built-in themes and 5 built-in layouts pass schema validation, achieve >= 4.5:1 primary/surface contrast (>= 7.0:1 for High Contrast), emit zero contrast warnings cleanly, and clone without mutating built-in definitions.
- [ ] Visually inspect **OLED Black**, **High Contrast**, **Midnight Blue**, **Compact**, **Streamer**, **Presenter**, and **Multi-device Grid** presets in the Customize page.

## C4

- [x] `CustomizeTests` verified `CustomizeStore` CRUD, read-only built-in protection, duplicate/rename/delete, and resolution. Preview `--smoke` verified the **Customize** navigation tab and page render without errors.
- [ ] In the **Customize** page, switch between **Themes** and **Layouts**, duplicate a preset, adjust colors/radii/sections, verify the live preview & WCAG contrast warnings update, and test **Undo**, **Reset**, **Rename**, and **Delete**.

## C5

- [x] `CustomizeTests` verified broken JSON falls back to Default while recording filename + exact field errors, rejects >256 KiB and remote-URL imports, exports/re-imports built-in presets with unique IDs, and triggers `FileSystemWatcher` hot-reload.
- [ ] Click **Export** and **Import JSON** on the **Customize** page, click **Open folder** to drop an invalid `.json` file into `themes\`, and confirm the validation banner names the broken file and field cleanly.

## C6

- [x] Full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), `Core.Tests`, `App.Tests`, `WindowTests`, and `linux-x64` cross-publish passed after wiring live custom themes, layouts, compact device headers, and Windows 11 Mica/Acrylic backdrops without restart.
- [ ] Switch themes & layouts from both **Customize** and the system tray **Appearance** submenus while **Fix connection**, an active AirPlay stream, and an embedded Android viewer are open; verify sidebar left/right/hidden, device section ordering, Mica/Acrylic backdrop, compact header, and header badge toggle apply immediately without restarting.

## M1

- [x] `SessionTests` verified concurrent `SessionManager` state tracking across multiple Android serials + 1 AirPlay session, duplicate `DeviceId` rejection (including same serial across Android/VR tabs), AirPlay/Miracast mutual exclusion, and late-event teardown isolation; documented single-instance UxPlay constraints in [multi-airplay research](research/multi-airplay.md). Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- [ ] Plug in or pair two Android devices simultaneously and start casting both (plus optionally an iPhone via AirPlay); confirm both scrcpy sessions, tray submenus, and individual **Disconnect** actions operate cleanly with zero orphaned processes on quit.

## M2

- [x] `MultiDeviceTests` verified `GridLayoutMath.ComputeTiles` across `auto`, `1x2`, `2x2`, and `focusStrip` presets for `0..5` sessions with zero overlaps and strict container bounds. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- [x] Windows player test with a simulated HDMI session verified hide, restore, stale command rejection and disconnect by session ID. No physical capture card was used.
- [ ] Run HDMI and Android together. Hide and restore HDMI from the tray, try mute, rotation, screenshot and recording, then disconnect it. Confirm Android is unaffected. Reconnect HDMI and check that an old menu cannot close the new player. Try **Disconnect all** from the grid.
- [ ] With startup checks off, use **Check for updates** once from the tray. Check the result or offline message, then confirm startup checks remain off after restart.
- [ ] While 2+ devices are casting, open **Open session grid** from Devices, Android/VR, or the system tray; test **Auto grid**, **1×2 split**, **2×2 grid**, **Focus + strip** (plus **Focus**), **Tile separate windows**, and per-tile Show/Fullscreen/Screenshot/Disconnect buttons.

## M3

- [x] `MultiDeviceTests` verified `CastRequest.FromPreset` independence, `--display-orientation` validation/generation, distinct per-device MP4 recording filenames, and isolated `SessionOptions` updates across simultaneous sessions. Full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), `Core.Tests`, `App.Tests`, and `linux-x64` cross-publish passed.
- [ ] Launch two simultaneous Android/VR casts with different quality presets and orientations; toggle per-session **Rotate 90°**, **Mute/Unmute**, **Quality**, and **Record** on one device (from Android cards, Session Grid, or Tray) and verify the second device keeps running unaffected with independent MP4 files.

## N1

- [x] `AndroidExtrasTests` verified `AutoReconnectKnownAndroid` default-false persistence, sanitized `SessionEntry.DeviceName` recording, non-blocked/authorized filtering in `AutoReconnectTracker`, loop prevention while plugged in, and clean re-arming after disconnect. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish all passed.
- [ ] Trust an Android phone, enable **Auto-reconnect known Android devices**, unplug and re-plug USB (or toggle Wireless Debugging), and confirm casting starts once automatically and does not immediately re-trigger after manual **Disconnect**.

## N2

- [x] `AndroidExtrasTests` verified ISO/IEC 18004 format bits (`0x5412`), 33×33 QR matrix structure, `WIFI:T:ADB;S:...;P:...;;` payload generation, private-IPv4 mDNS `_adb-tls-pairing._tcp` parsing, and `Discovery.PairQr` stdin flow. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] Open Android → **Pair** on a private Wi-Fi network, scan the displayed QR code from Android 11+ **Developer options → Wireless debugging → Pair device with QR code**, and verify automatic pairing and device appearance (also test manual 6-digit code fallback).

## N3

- [x] `AndroidExtrasTests` verified `AndroidFileTransfer.Classify` separates `.apk` installs from `/sdcard/Download/` pushes, sanitizes unsafe filename characters, skips folders/missing files, and invokes `RunWithTimeout` (>= 60s). Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] During an active Android cast, drag & drop a file and an `.apk` onto the session card and onto an embedded viewer window (plus click **Send file / APK**); confirm live progress, `/sdcard/Download/` placement, and app installation.

## N4

- [x] `AndroidExtrasTests` verified `AndroidClipboardSync` default-true persistence, `--no-clipboard-autosync` emission only when disabled, safe single-quoted shell text escaping, and `PushClipboardTextAsync` via fake `IProcessRunner`. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] With an Android phone connected, copy text on Android and paste on PC (and vice versa), test toggling **Sync clipboard automatically both ways** off, and test **Send PC clipboard**.

## N5

- [x] `AndroidExtrasTests` verified `AndroidTurnScreenOff`/`AndroidStayAwake` defaults and persistence plus `--turn-screen-off` / `--stay-awake` `CastRequest` flag generation. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] Enable **Turn phone screen off while mirroring** and **Keep device awake while plugged in** on a real Android phone and verify the device display turns off cleanly while mirroring continues and restores on disconnect.

## N6

- [x] `AndroidExtrasTests` verified `AndroidLaunchValidators.IsValidVirtualDisplaySpec`/`IsValidAppQuery`, injection rejection, and `--new-display` / `--start-app` `CastRequest` argument generation. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] Enable **Launch on a new virtual display** (e.g., empty or `1280x720/240`) with a valid package/query in **Launch Android app on start** against a real Android phone and verify the app opens in a secondary display window without taking over the phone's physical home screen.

## N7

- [x] `AndroidExtrasTests` verified `KeyMappingEnabled` defaults `false`, `KeyMappingProfile` validation/duplicate-key rejection, `KeyMappingStore` save/load/delete, `KeyMappingMath.ParseWmSize` override preference, and normalized-to-pixel clamping. Full `./scripts/run-all-tests.ps1` (`ALL AUTOMATED CHECKS PASSED.`), `Core.Tests`, `App.Tests`, and `linux-x64` cross-publish passed.
- [ ] Open Android → **Key mapping (Beta)**, read the warning, create a profile with placed keys on the visual canvas, enable key mapping with **Control** + **Custom viewer** active, and confirm keypresses tap the expected phone coordinates while non-mapped keys keep working normally.

## W1

- [x] `CameraTests` verified `AndroidCameraTools.ParseCameras`, size validation, and `--video-source=camera` / `--camera-facing` / `--camera-size` / `--camera-fps` / `--no-control` `CastRequest` flags. Release build (0 warnings), `Core.Tests`, `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed.
- [ ] Connect an Android 12+ phone, open **Show more → Camera mode**, click **Scan cameras**, test Front/Back facing & resolutions, and verify smooth camera stream playback (plus Clean Feed if streaming).

## W2

- [x] Documented Windows 11 `MFCreateVirtualCamera` vs OBS Virtual Camera + Clean Feed in [virtual-camera research](research/virtual-camera.md) and added the in-app webcam setup guide drawer (`Casting.cs`).
- [ ] Capture an active `Mirror Deck Clean Feed – <device>` window in OBS Studio, click **Start Virtual Camera**, and verify it renders correctly in Zoom, Microsoft Teams, or Discord.

## D1

- [x] Release build (0 warnings), `Core.Tests` (`LastSeenWhatsNewVersion` persistence), `App.Tests`, `MirrorDeck.Tests`, and `linux-x64` cross-publish passed; updated `README.md` and created `FEATURES.md`.
- [ ] Launch the staged preview with a fresh settings directory to verify the **What's new** drawer triggers cleanly (after optional update consent) and doesn't repeat on next launch; inspect **Settings → About → Features** and **Tray → About**.

## D2

- [x] Validate the Wiki sidebar, page links and theme/layout examples with scripts/test-wiki.ps1. Exercise the publisher against a temporary local bare Git repository, including dry run, initial push and repeated run.
- [ ] Initialize or enable access to the GitHub Wiki, publish and check rendered Home, sidebar links, code blocks and the architecture diagram. GitHub clone failed with repository not found.

## D3

- [x] Build the Release solution, run scripts/test-version.ps1, scripts/test-wiki.ps1, actionlint, PowerShell parsing and Linux packaging syntax checks. Confirm the Windows App, Engine and Receiver report 1.2.0.0, product 1.2.0-beta.1, Krypt Technologies.
- [x] Run scripts/run-all-tests.ps1 with scrcpy 5.1 available. Smoke includes declining update checks with temporary settings, checking the welcome version and opening Features. Windows Devices and Customize images are in docs/images.
- [x] Cross-publish self-contained linux-x64 and run a transitive NuGet vulnerability check. No listed vulnerable packages at the checkpoint.
- [x] At 5206e32 the clean shallow clone built without warnings or errors and passed Core, App and Windows managed tests with local SDK and package cache. Full Windows suite passed in the prepared checkout. Hardware decode presented 240 of 240 frames per 4K codec. The QA setup compiled locally and was never installed. A branch scan covering 64 commits since bd58690 found no leaks with Gitleaks.
- [x] Compare the historical dependency archive with the SHA-256 pin, check the UxPlay commit, FFmpeg checksum, libplist and OpenSSL recipe versions and desktop dependency versions. The build pulls only the third-party source directory from that archive.
- [x] [Hosted run on 5206e32](https://github.com/egkrypt/Mirror-Deck/actions/runs/49627248316) passed Windows and Ubuntu builds, tests, packaging, X11 and Windows smoke checks. Review found the runner selected a different libwinpthread revision from the archived recipe. Do not ship the old workflow artifacts. The new pinned DLL and license match the local MSYS2 copies byte for byte.
- [x] [3b7183c hosted Windows and Ubuntu checks](https://github.com/egkrypt/Mirror-Deck/actions/runs/49629271591) passed. The Windows log confirms the libwinpthread checksum and libplist revision. Both package sets uploaded. These are unsigned CI test builds. Only the tagged workflow creates the source package and release checksums.
- [x] Repeated the complete Windows suite at 3b7183c. Both 4K streams presented all 240 frames, 22,000 malformed inputs completed without a crash, recovery restored AirPlay, window and simulated HDMI tests passed, and no Mirror Deck, adb or scrcpy process remained. Local evidence is in `artifacts/1.2/verified-3b7183c.log`.
- [x] Reproduced the archive stage on Windows after fixing the case-insensitive PowerShell switch collision. The QA check used the exact `v1.2.0-beta.1` tag and checksum-verified dependency ZIP, and found all 288 Git paths and 12 third-party source entries. The source ZIP keeps the original tag's build script. Use the corrected packaging script on main to reproduce the source step.
- [ ] Verify the release tag archive, matching native sources and recipes, licenses, SHA256SUMS.txt, artifact attestations and actual signing status. Keep previews separate from release assets.
- [ ] On a clean Windows x64 test system install the tagged setup, launch, test upgrade over 1.0, verify existing preferences and approval state, then uninstall. Verify user recordings remain intact.
- [ ] Test the three Linux formats on Ubuntu and Fedora including X11 and Wayland. Check missing tools, USB permission handling and desktop integration.
- [x] Fresh shallow clone of f77dbff built with the local SDK and NuGet cache. Core, App and Windows managed tests passed. Inno compiled the local preview as a QA-only installer. It was not installed.
- [x] Reproduce the first hosted Ubuntu failure from job 152829211472. Media filenames now use portable invalid-character rules, invariant timestamps and a test for Unicode truncation. Recheck hosted results after the push.
- [x] [Ubuntu run on 58b36fd](https://github.com/egkrypt/Mirror-Deck/actions/runs/49625247127/job/152831302316) completed Core and App tests, Linux x64 packaging, X11 smoke under Xvfb and the packages-Linux artifact upload. This covers neither a physical device nor a Wayland session.
- [x] Verify rejection of network image paths, linked-file handling in code, reserved profile IDs, out-of-folder deletion attempts, oversized files and failed writes. The Windows tests use temporary files and never contact a network share.
