# Android TV (`1.2.0-beta.2`)

Mirror Deck `1.2.0-beta.2` runs natively on **Android TV OS 14** (tested in automation on API 34 Google TV emulator; targeting **Haier Android TV 14** and general Android TV / Google TV boxes) as a standalone universal APK (`com.krypttechnologies.mirrordeck.tv`, `armeabi-v7a` + `arm64-v8a`).

See [the full Android TV Sideload & User Guide](https://github.com/egkrypt/Mirror-Deck/blob/dev/1.2-beta/docs/ANDROID_TV.md) for detailed USB, `adb`, and desktop push instructions.

## Supported Inputs

- **Apple AirPlay:** H.264 / HEVC hardware `MediaCodec` video up to 4K60, FairPlay & PIN pairing, Audio-Only (`_raop._tcp` ALAC / PCM), `_airplay._tcp` via `NsdManager` with built-in mDNS fallback.
- **Android & VR Wireless / USB:** On-TV QR code and 6-digit Wireless Debugging pairing (`TLSv1.3` + `Ed25519 SPAKE2`), bundled `scrcpy-server` 5.1 (H.264 / HEVC / AV1 + Audio), 11 VR headset crop/lens presets, and remembered auto-reconnect.
- **PC Browser Cast (`:8765`):** Chrome/Edge screen/window casting over local HTTPS/WSS (`H.264` / `HEVC` WebCodecs, 4-digit PIN + TLS SHA-256 fingerprint, zero browser extension).
- **Direct LAN (`:8764`):** Low-latency `MDECK1` TLS TCP stream (`_mirrordeck-tv._tcp`, PIN/ACL authenticated).
- **USB HDMI / UVC Capture (Experimental):** Direct UVC dongle capture when plugged into the TV USB port.
- **Companion Web Remote (`:8766`):** Local PIN-gated phone/PC browser remote control (`_mirrordeck-companion._tcp`).

## TV UI & Controls

- **10-Foot Leanback Layout:** Navigation rail (`Home`, `Android & VR`, `Multi-Grid`, `Customize`, `Fix Connection`, `Settings`), overscan margins (`48.dp` × `27.dp`), and high-contrast D-pad focus rings.
- **Multi-Device Grid:** Tile active streams simultaneously with `Solo` or `Mix` audio focus and hardware decoder admission checks.
- **Viewer Tools:** `PixelCopy` PNG screenshots (`Pictures/Mirror Deck`), hardware `MediaMuxer` MP4 recording (`Movies/Mirror Deck`, `200 MiB` free-space guard), rotation/zoom/scale, HUD auto-hide (`4 s`), and OBS/camera **Clean Feed** (`Black` / Chroma Green / Chroma Blue).

## Related Pages

- [[Home]]
- [[Android Wireless & Pairing|Android-Wireless-and-Pairing]]
- [[Recording & Screenshots|Recording-and-Screenshots]]
- [[Multiple Devices|Multiple-Devices]]
- [[Fix Connection & Troubleshooting|Fix-Connection-and-Troubleshooting]]
- [[Privacy & Security|Privacy-and-Security]]
- [[Third-Party Components & Licences|Third-Party-Components-and-Licences]]
