# Mirror Deck for Android TV (`1.2.0-beta.2`)

Mirror Deck `1.2.0-beta.2` brings Mirror Deck's local wireless receiver directly to Android TV OS 14 televisions (including **Haier Android TV 14** dual-ABI `armeabi-v7a` / `arm64-v8a` builds) as a standalone universal APK (`com.krypttechnologies.mirrordeck.tv`). All streaming, pairing, and recording stays on your local network with no cloud relay.

> [!NOTE]
> `1.2.0-beta.2` is currently an unpublished preview build pending physical Haier Android TV 14 acceptance testing. Unsigned preview APKs are staged locally under `artifacts/1.2/android-tv/` or CI workflow artifacts until `v1.2.0-beta.2` is signed and tagged.

---

## Sideloading on Haier Android TV OS 14

Mirror Deck ships as a single universal APK targeting both `armeabi-v7a` (32-bit Android TV userlands) and `arm64-v8a` (64-bit devices). Choose any of the three installation methods below:

### Method 1 — From Mirror Deck Desktop (Zero CLI)
1. Enable **Developer options → USB debugging / Wireless debugging** on the TV (Settings → System → About → press **OK** 7 times on **Android TV OS build**).
2. Connect the TV in Mirror Deck Desktop (**Android / VR → Connect wirelessly**).
3. Drag and drop `MirrorDeck-1.2.0-beta.2-android-tv-universal.apk` onto the TV session window using **Send file / APK**, then confirm installation on the TV remote.

### Method 2 — Over `adb` from PC or Mac
```bash
adb connect <TV_LAN_IP>:5555
adb install -r MirrorDeck-1.2.0-beta.2-android-tv-universal.apk
```
To launch immediately from `adb`:
```bash
adb shell am start -n com.krypttechnologies.mirrordeck.tv/.MainActivity
```

### Method 3 — USB Flash Drive + On-TV Installer
1. Copy `MirrorDeck-1.2.0-beta.2-android-tv-universal.apk` onto a FAT32/exFAT USB drive and plug it into the TV.
2. On the TV, open **Settings → Privacy → Security & restrictions → Unknown sources** (or **Apps → Security & restrictions → Install unknown apps**) and allow your file manager app.
3. Open the APK from the USB drive in the TV file manager and confirm **Install**.

---

## First-Run TV Setup Checklist

1. **Network:** Connect the TV to 5 GHz Wi-Fi or wired Ethernet (strongly recommended for 4K60 AirPlay, Multi-Device Grid, and low-latency ADB `scrcpy` mirroring). Avoid guest/client-isolated Wi-Fi networks.
2. **Overscan & TV Banner:** Mirror Deck renders with a TV-safe overscan margin (`48.dp` horizontal / `27.dp` vertical), D-pad focus rings, and an Android TV Leanback home banner (`CATEGORY_LEANBACK_LAUNCHER`).
3. **Background Keep-Alive on Android 14:** When prompted (or via **Fix Connection → Open TV battery settings**), set Mirror Deck to **Unrestricted / Don't optimize** so the foreground receiver service stays discoverable while idle.
4. **mDNS Discovery:** Android TV OS 14 uses `NsdManager` by default. If your TV vendor firmware drops `_airplay._tcp` / `_raop._tcp` multicast packets, toggle **Built-in mDNS fallback** in **Settings**.

---

## Quick Start by Sender Device

| Sender / Input | How to Connect | Notes |
| --- | --- | --- |
| **iPhone / iPad / Mac** | Open Control Center → **Screen Mirroring** (or AirPlay Audio) → select your TV's Mirror Deck name | Supports native AirPlay H.264/HEVC (`MediaCodec` hardware `Surface`), FairPlay / PIN pairing, up to 4K60, and Audio-Only (`_raop._tcp` ALAC + PCM via `AudioTrack`) |
| **Android Phone / VR Headset** | Open **Android & VR** tab → scan the on-TV QR code or enter Wireless Debugging IP:port + 6-digit pairing code | Uses in-app TLSv1.3 + Ed25519 SPAKE2 pairing and bundled `scrcpy-server` 5.1; supports H.264, HEVC, AV1, Audio forwarding, and 11 VR headset crop/lens presets |
| **PC / Laptop (Browser)** | Open `https://<TV_LAN_IP>:8765` on Chrome or Edge, accept the local self-signed TLS SHA-256 fingerprint, enter the 4-digit PIN, and choose Screen/Window | Browser WebCodecs (`H.264` / `HEVC`) + WebSocket over local HTTPS/WSS; zero extension required |
| **Direct LAN (`MDECK1` sender)** | Stream `MDECK1` H.264/HEVC frames over pinned TLS TCP to `:8764` (`_mirrordeck-tv._tcp`, PIN/ACL authenticated) | Low-latency direct LAN feed for desktop/script senders |
| **USB HDMI Capture / UVC (Experimental)** | Plug a UVC HDMI-to-USB dongle into the TV USB port (**Direct USB** mode) | Requires USB host power and UVC permission confirmation on TV |
| **Phone / Laptop Remote Control** | Open `http://<TV_LAN_IP>:8766` (or scan Companion QR in TV **Settings**) | Enter the 6-digit session PIN shown on the TV to view status, trigger screenshots, toggle Clean Feed, or type text |

---

## Remote Control & Layout Shortcuts

| Control | Action |
| --- | --- |
| **D-Pad / OK** | Navigate rail (`Home`, `Android & VR`, `Multi-Grid`, `Customize`, `Fix Connection`, `Settings`), select device, open fullscreen viewer |
| **Back** | Close modal overlay → exit fullscreen toolbar / viewer → step back |
| **Menu / OK / Enter (in Viewer)** | Toggle viewer HUD strip (`Rotate`, `Zoom 50%–400%`, `Fit`/`Fill`/`Stretch`/`1:1`, `Mute`, `Clean Feed`, `Stats`, `Screenshot`, `Record`, `Disconnect`; auto-hides after `4 s`) |
| **`R` / Record button** | Start/stop hardware MP4 recording (stops cleanly if free storage drops below `200 MiB`) |
| **`S` / `F` / `L` / `+`/`-`/`0` / `M` / `D` / `C`** | Bluetooth keyboard shortcuts: Screenshot (`S`), Scale cycle (`F`), Rotate 90° (`L`), Zoom (`+`/`-`/`0`), Mute (`M`), Stats HUD (`D`), Clean Feed Black/Green/Blue (`C`) |

---

## Privacy, Storage & Diagnostics

- **100% Local LAN:** Zero cloud servers, zero telemetry, zero automatic network calls.
- **Opt-In Updates:** GitHub release checking (`Settings → Updates`) is **OFF by default** and never fetches anything without explicit user opt-in.
- **Redacted Diagnostics:** `Fix Connection` checks LAN/Wi-Fi, `NsdManager`/mDNS ports (`7000`, `7100`, `5353`), ADB/Browser/LAN sockets, codecs, and storage, and masks private IPs/ESNs/hostnames before exporting reports.
- **Screenshots & Recordings:** Saved as PNG screenshots (`PixelCopy`) and hardware MP4 recordings (`MediaMuxer`) under the TV's `Pictures/Mirror Deck` and `Movies/Mirror Deck` MediaStore collections.
