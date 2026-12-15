# Mirror Deck

Mirror a phone, tablet or headset to your PC. No Mirror Deck account, ads or telemetry.

**1.2.0-beta.1** builds on the Avalonia desktop shell, embedded Windows AirPlay/Miracast receiver, and `adb` / `scrcpy` Android engine with full Theme & Layout customization, Clean Feed for OBS, MP4 recording, Fix Connection diagnostics, multi-device sessions + Grid view, and expanded Android controls.

> **Hardware validation notice:** Real physical iPhone/iPad, Android, VR headset, Capture Card, and Linux runtime checks are tracked in [the hardware test checklist](docs/dev/TEST_CHECKLIST.md) and are pending owner testing.

- [Features table](FEATURES.md) · [Changelog](CHANGELOG.md) · [Wiki](https://github.com/egkrypt/Mirror-Deck/wiki) · [Build from source](docs/BUILD.md)
- [Offline tools](docs/TOOLS.md) · [Privacy](PRIVACY.md) · [Security](SECURITY.md) · [Third-party licenses](THIRD-PARTY-NOTICES.md)
- [Published builds](https://github.com/egkrypt/Mirror-Deck/releases) · [Headset feedback](https://github.com/egkrypt/Mirror-Deck/issues/new?template=headset-report.yml)

---

## Previews

![Mirror Deck main shell and devices view](docs/images/connect.png)

> *Additional 1.2 screenshot/GIF placeholders (pending owner capture on real devices):*
> - `docs/images/customize-editor.png` — Live Theme & Layout editor with miniature Main + Device preview
> - `docs/images/multi-device-grid.png` — Multi-device Session Grid with simultaneous Android + AirPlay tiles
> - `docs/images/fix-connection.png` — Fix Connection diagnostics page with one-click Firewall & LAN checks

---

## Features

### AirPlay & Wireless Display (Windows)
- **AirPlay Screen Mirroring** — Receive iPhone, iPad, or Mac screen + AAC audio over your private LAN via UxPlay 1.74 & D3D11VA hardware decoding without hiding the desktop window.
- **Audio-Only AirPlay Mode** — Stream music or podcasts from Apple devices independently without advertising screen mirroring.
- **Live Display Name & Auto Display Profile** — Rename your receiver live and automatically advertise your chosen monitor's resolution/refresh rate (clamped to 4K/60).
- **Access Control** — Require on-screen confirmation, one-time PIN, fixed encrypted password (Windows DPAPI), allow-list only, and per-device Block / Unblock.
- **Miracast / Samsung Smart View (Experimental)** — Built-in `Windows.Media.Miracast` receiver on compatible Windows Wi-Fi adapters; conflicts with Windows *Project to this PC* are detected cleanly.

### Android & VR (Windows & Linux)
- **USB & Android 11+ Wireless Mirroring** — Low-latency H.264/H.265 mirroring and optional mouse/keyboard control powered by `scrcpy 5.1` and `adb`.
- **QR & Pairing-Code Wireless Setup** — Pair Android 11+ phones via pairing code or scannable ISO/IEC 18004 QR code (`adb mdns services` on private Wi-Fi).
- **Drag & Drop Files & APKs** — Drop regular files onto an Android card or viewer window to push to `/sdcard/Download/`, or drop `.apk` files to install (`adb install -r`).
- **Bidirectional Clipboard & Power Options** — Sync clipboards automatically or push PC text directly, turn the phone screen off while mirroring (`--turn-screen-off`), and keep awake while plugged in (`--stay-awake`).
- **Virtual Display & App Launcher** — Launch any Android app inside an isolated virtual display (`--new-display`, `--start-app`).
- **Camera Mode & VR Deck** — Mirror Android 12+ cameras (`--video-source=camera`) and crop left/right/both eyes for 11 VR headset profiles.
- **Keyboard-to-Touch Key Mapping (Beta)** — Visual profile editor mapping keyboard keys to normalized screen taps (off by default, per-app JSON profiles).

### Viewer, Audio & Shortcuts
- **Auto-Hiding In-Window Toolbar** — Rotate 90° left/right, 50%–400% zoom slider, Fit / Fill / Stretch / 1:1 scaling, Always on top, stats HUD (`Ctrl+I`), and configurable toolbar position.
- **WASAPI Output Picker & Android Audio Modes** — Choose PC playback speaker, play audio on both phone & PC (`--audio-dup`), or route the phone mic (`--audio-source=mic`).
- **Global & Customizable Shortcuts** — Rebind every viewer shortcut in Settings with conflict detection and control-mode safety guards.

### Recording & Streaming
- **H.264 + AAC MP4 Recording** — Record AirPlay (via Media Foundation) and Android sessions directly to configurable per-device `<Device>_YYYY-MM-DD_HH-mm-ss.mp4` files with header/tray timers.
- **Clean Feed Window (OBS & Webcam)** — Dedicated borderless `Mirror Deck Clean Feed – <device>` video output with resolution & chroma-key options (also usable with OBS Virtual Camera for Zoom/Teams/Discord).
- **Quality Presets** — Instant Low Latency (gaming), Balanced, Quality (presentation), Ultra, or Custom encoder parameters.

### Customize
- **Theme & Layout JSON Engine** — Schema-validated themes (`themes\`) and layouts (`layouts\`) with 5 built-in themes (Default, Light, OLED Black, High Contrast WCAG, Midnight Blue) and 5 built-in layouts.
- **No-Restart Visual Editor** — Duplicate presets, tweak palettes/radii/Mica/Acrylic backdrop/sidebar/sections with WCAG contrast warnings, Import/Export JSON, hot-reload on edit, and safe Default fallback.

### Multi-Device & Tools
- **Concurrent Sessions & Session Grid** — Mirror multiple Android/VR devices alongside an AirPlay session, arrange tiles (`Auto`, `1×2`, `2×2`, `Focus + strip`), tile separate viewer windows, and control recording/mute/rotation per device.
- **Fix Connection Tool** — Interactive checks for mDNS/Bonjour, Windows Firewall rules, Public vs Private network profile, VPN/virtual adapters, ADB state, and port conflicts with safe undoable fixes and redacted GitHub issue reports.
- **Tray, Taskbar Jump List & Optional Updates** — Single-instance IPC, live system-tray device submenus, close-to-tray option, Keep PC Awake guard, Start with Windows/minimized, and opt-in GitHub update notifications (zero network calls until you consent).

---

## Download & Quick Start

1. Get the **Setup EXE** (`MirrorDeck-<version>-Setup.exe`) or extract the **portable ZIP** from [Releases](https://github.com/egkrypt/Mirror-Deck/releases), then launch **MirrorDeck.App.exe** (Windows 10 20H1+ / Windows 11 x64). On Linux x64, extract the Linux package for Android & VR Deck.
2. Open **Devices** and toggle **AirPlay** for iPhone/iPad/Mac, or open **Android** / **VR** for USB or paired Wi-Fi devices.
3. Experiencing discovery issues? Click **Fix connection** for instant network, firewall, and ADB checks.

---

## Is it safe?

- **Open source (`GPL-3.0`)**: Every line of C#, C++, and build script is in this repository.
- **Unsigned beta builds**: Windows SmartScreen may show an unknown publisher prompt on new releases. **Do not disable Windows Defender.** Always verify the installer or archive SHA-256 hash against `SHA256SUMS.txt` published alongside the release.
- **Zero telemetry**: Mirror Deck never phones home cleanly — even update checks stay off until you explicitly opt in on first run, and never auto-download files without consent. Logs automatically redact IPs, serials, MACs, and PINs. See [SECURITY.md](SECURITY.md) and [PRIVACY.md](PRIVACY.md).

---

## Build from Source

See [docs/BUILD.md](docs/BUILD.md) and the developer section of the [Wiki](https://github.com/egkrypt/Mirror-Deck/wiki).
