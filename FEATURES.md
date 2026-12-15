# Mirror Deck Features (`v1.2.0-beta.1`)

Honest status key:
- **Stable** — Architecture and automated checks verified in CI/local suite; ready for everyday use (still pending hardware checklist on physical iPhone/Android matrix where noted).
- **Beta** — New in 1.2 or platform-dependent behavior ready for community testing; some edge cases or firmware variations apply.
- **Experimental** — Works under specific hardware/OS constraints documented inline.
- **Deferred / Research** — Documented evaluation only in v1.2; not enabled in binaries.

## Connection & Receivers

| Feature | What it does | How to use | Status |
| --- | --- | --- | --- |
| Single-window AirPlay lifecycle | Toggles AirPlay/Miracast without replacing main desktop window; IPC forwards second-launch actions | **Devices → AirPlay → Receive** | Stable |
| AirPlay screen mirroring | Receives iOS/macOS video + AAC audio on private LAN (UxPlay 1.74 + D3D11VA) | **Devices → AirPlay → Receive** | Stable |
| Audio-only AirPlay mode | Advertises AirPlay speaker without screen mirroring | **Devices → Audio-only AirPlay** or tray | Stable |
| Samsung Smart View / Miracast | Receives Wi-Fi Direct Miracast where PC Wi-Fi hardware & policy allow | **Devices → Smart View** | Experimental |
| HDMI / USB capture cards | Displays local UVC/HDMI capture devices with low-latency audio routing | **Devices → Open capture input** | Stable |
| Live receiver name & auto display size | Renames AirPlay/Miracast receiver live and advertises chosen monitor's resolution/FPS | **Settings → Device name / Match resolution** | Beta |
| Access control & blocklist | Confirmation prompt, every-time PIN, DPAPI fixed password, allow-list, and device block/unblock | **Settings → Access control** / **⋯ → Block** | Beta |
| Preferred monitor selection | Centers newly opened AirPlay and Android windows on chosen display | **Settings → Preferred monitor** | Beta |

## Android & VR Deck

| Feature | What it does | How to use | Status |
| --- | --- | --- | --- |
| Android USB & wireless mirroring | Low-latency `scrcpy 5.1` screen cast with optional mouse/keyboard SDK control | **Android → Start** | Stable |
| VR Deck & 11 headset profiles | Side-by-side eye crop (`Left`/`Right`/`Both`) and battery readout for Quest/Pico/etc. | **VR → Select model → Start** | Beta |
| Android 11+ QR & code wireless pairing | Displays scannable `WIFI:T:ADB` QR code (`adb mdns services`) alongside 6-digit pairing | **Android → Pair** | Beta |
| Enhanced history & opt-in auto-reconnect | Shows recent device models and optionally starts cast once when known Android device connects | **History** / **Settings → Auto-reconnect** | Beta |
| Drag & drop file transfer & APK install | Pushes dropped/picked files to `/sdcard/Download/` and installs `.apk` via `adb install -r` | Drag onto session card or viewer / **Send file / APK** | Beta |
| Bidirectional clipboard & manual push | Scrcpy auto-sync toggle (`--no-clipboard-autosync` when off) plus direct PC→phone push | **Android → Show more** / **Send PC clipboard** | Beta |
| Screen off & stay awake | Turns phone screen off while mirroring (`--turn-screen-off`) and keeps awake on USB | **Android → Show more** | Beta |
| Virtual display & launch app | Creates isolated virtual display (`--new-display`) and starts package/search query | **Android → Show more** | Beta |
| Android Camera Mode | Streams Android 12+ front/back/external cameras (`--video-source=camera`) | **Android → Show more → Camera mode** | Beta |
| Keyboard-to-touch key mapping | Visual canvas mapping keys to normalized touch coordinates (per-app JSON, off by default) | **Android → Key mapping (Beta)** | Beta |

## Viewer, Audio, Recording & Streaming

| Feature | What it does | How to use | Status |
| --- | --- | --- | --- |
| Auto-hiding viewer toolbar | Rotate 90° L/R, 50%–400% zoom, Fit/Fill/Stretch/1:1, Pin, Screenshot, Record, Stats HUD | Hover bottom/configured edge in viewer window | Stable |
| PNG screenshots & clipboard copy | Captures lossless PNGs with toast "Open folder" and optional clipboard copy | Click **Screenshot** or `Ctrl+S` | Beta |
| Per-device MP4 recording (H.264 + AAC) | Records video + audio to `<Device>_YYYY-MM-DD_HH-mm-ss.mp4` with elapsed timer | Click **Record** or `Ctrl+R` | Beta |
| Clean Feed window (OBS & Webcam) | Borderless video-only output (`Mirror Deck Clean Feed – <device>`) with green/blue/black chroma; pairs with OBS Virtual Camera for Zoom/Teams/Discord | Click **Clean feed** or **Android → Clean feed mode** | Beta |
| Quality presets | Low Latency (gaming), Balanced, Quality (presentation), Ultra, and Custom profiles | Sidebar preset selector / **Android presets** | Stable |
| Audio output picker & Android dup/mic | Switches PC WASAPI playback endpoint, enables Android `--audio-dup` or `--audio-source=mic` | **Settings → Audio output** / **Android → Show more** | Beta |
| Global shortcut registry | Rebinds viewer shortcuts with conflict detection and control-mode guards | **Settings → Shortcuts** | Stable |

## Customization & Multi-Device

| Feature | What it does | How to use | Status |
| --- | --- | --- | --- |
| Theme & Layout JSON system | 5 built-in themes + 5 layouts, visual editor, WCAG contrast warnings, Import/Export, hot-reload | **Customize** tab or Tray **Appearance** | Beta |
| Concurrent multi-device sessions | Runs multiple Android/VR devices simultaneously alongside an AirPlay session | Start additional devices in **Android** / **VR** | Beta |
| Multi-Device Session Grid & tiling | Arranges active sessions (`Auto`, `1×2`, `2×2`, `Focus + strip`) and tiles separate viewer windows | **Open session grid** in Devices, Android, or Tray | Beta |
| Per-session quality, mute, rotate & record | Configures quality preset, rotation, audio mute, and recording per active device | Per-session controls on card, Grid tile, or Tray | Beta |

## Tools, Privacy & Platform

| Feature | What it does | How to use | Status |
| --- | --- | --- | --- |
| Fix Connection diagnostics | Checks Bonjour/mDNS, Firewall, Public/Private LAN profile, VPNs, ADB, ports + redacted report | **Devices / Android → Fix connection** | Beta |
| System tray & taskbar jump list | Device submenus, toggle AirPlay, grid access, close-to-tray with one-time notice | System tray icon / right-click taskbar icon | Beta |
| Keep PC awake & startup options | Prevents sleep/display off during active casts (`SetThreadExecutionState`); optional autostart | **Settings → Keep PC awake / Start with Windows** | Beta |
| Opt-in GitHub update check | Off by default with one-time consent prompt; SHA-256 verified downloads when chosen | **Settings → Updates** | Stable |
| Linux x64 preview (Android & VR Deck) | Self-contained Avalonia client for Android & VR mirroring (`adb` / `scrcpy`) | Extract `MirrorDeck-*-linux-x64.tar.gz` or `.AppImage` / `.deb` | Experimental |
| AirPlay HLS URL video casting | Native AirPlay non-mirror URL playback (deferred; UxPlay HLS relies on GStreamer) | See [airplay-video-hls.md](docs/dev/research/airplay-video-hls.md) | Deferred / Research |
| Google Cast receiver / Secure FLAG_SECURE / PC audio→phone | Research spikes evaluating protocol, DRM/security, and Android API constraints | See `docs/dev/research/` | Deferred / Research |
