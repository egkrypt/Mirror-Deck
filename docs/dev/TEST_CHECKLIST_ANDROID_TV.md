# 1.2.0-beta.2 Android TV Validation Checklist

Record the tested git revision, Haier TV Android TV OS build (`UKNV.260408.001`), network connection (`Ethernet` or `Wi-Fi`), sender device model, and observed result. Keep IP addresses, MAC addresses, pairing keys, TV ESNs, serial numbers, and raw screen traces private. Desktop `1.2.0-beta.1` validation remains tracked separately in [TEST_CHECKLIST.md](TEST_CHECKLIST.md).

Never mark a physical Haier TV checkbox `[x]` from an emulator run, mock, or CI build.

---

- 2026-12-16 17:42 Kuwait · TV-0/13. Both initial hosted jobs stopped before Gradle. Verified the baseline locally and added explicit Android tooling plus API 34 x86 TV test support. Await hosted evidence. Owner waived the physical gate for this beta only. No physical check was completed.

- 2026-12-16 17:48 Kuwait · TV-2/3. Added private LAN loss and invalid address tests. CI-equivalent local build and 49/49 tests passed. Still check handoff between Ethernet and Wi-Fi on a real TV.

- 2026-12-16 17:51 Kuwait · TV-7/8. 50 local unit tests passed, including the new open-client shutdown test. Verify reconnect, PC certificates, PIN renewal and disconnect on hardware.

- 2026-12-16 17:56 Kuwait · Viewer checkpoint passed 51/51 local tests, lint and APK audits. Test remote navigation, approval expiry and real stream scaling on hardware.

- 2026-12-16 17:59 Kuwait · Signed APK rehearsal passed v2/v3 verification, ARM libraries, metadata and source ZIP test. Hardware verification remains open.

- 2026-12-16 18:01 Kuwait · Final local candidate passed 51/51 JVM tests in 18 suites, both APK audits, lint, versions and wiki checks. Android phone/VR playback, USB capture and live grid cannot be accepted in this beta.

## First Session on Haier Android TV 14 (Owner Quick Acceptance Walk)

Target TV: **Haier Android TV DVB (`Living Room TV`) — Android TV OS 14 (API 34), Build `UKNV.260408.001`, Kernel `5.15.180+`**.

1. **Sideload & Home Launcher Tile:**
   - Install `MirrorDeck-1.2.0-beta.2-android-tv-universal.apk` onto the Haier TV using either:
     - `adb install -r MirrorDeck-1.2.0-beta.2-android-tv-universal.apk` (or drag & drop `.apk` onto **Mirror Deck Desktop → Android Send file / APK** `N3`), OR
     - USB flash drive + TV file manager (with **Install unknown apps** permitted).
   - Confirm installation succeeds cleanly (no `INSTALL_FAILED_NO_MATCHING_ABIS`), `Mirror Deck` appears with its `320×180` TV banner on the Android TV **Apps** row, and D-pad navigation works across all tabs within the 5% overscan safe area.
   - Open **Fix Connection** on the TV and note the active ABI (`armeabi-v7a` or `arm64-v8a`), network interface (`Ethernet` or `Wi-Fi`), and hardware decoder status (`H.264`, `HEVC / 4K60`, `c2.android.aac.decoder`).
2. **AirPlay 4K60 & Audio-Only (iPhone / iPad / Mac → TV):**
   - Start AirPlay receiver → open Control Center → **Screen Mirroring** on an iPhone/iPad and verify `Living Room TV` (or configured name) appears within ~10 s.
   - Stream portrait & rotated landscape video for ≥ 2 minutes, test volume/mute, switch AirPlay audio-only speaker mode (`Now Playing` metadata + cover art), test **Approve / Block / PIN**, and stop cleanly.
3. **Android Device & VR Deck Casting ON TV:**
   - Open **Android & VR → Pair via QR / 6-digit code**, scan from an Android phone's **Wireless debugging → Pair device with QR code** (and optionally test USB OTG cable).
   - Confirm low-latency Android mirroring (`Turn screen off`, `Clipboard sync`, `Virtual display + Launch App`, `Camera mode`, and optional `Control` + Bluetooth mouse/keyboard).
   - If a standalone VR headset (Meta Quest / Pico / Vive) is available, test VR profile auto-detection, `Left` / `Right` / `Both` eye crop, and live battery indicator.
4. **Windows PC → Haier TV & Companion Web UI:**
   - On a Windows PC browser (Edge/Chrome), open the TV's `https://<TV-IP>:8765` WebRTC URL/QR, verify PIN/TV remote approval, and share a screen/window with system audio at 60 fps.
   - Open the Companion Web UI (`http://<TV-IP>:8766`), pair with PIN, change TV display name, import a custom desktop Theme `.json`, and download a saved screenshot/recording back to PC.
5. **Multi-Device Live Grid, Screenshots & MP4 Recording:**
   - Connect ≥ 2 sources simultaneously (e.g., iPhone AirPlay + Android phone or PC WebRTC) in **Multi-Device Grid** (`1×2` or `2×2` or `Focus + Strip`), toggle audio solo per tile, take a screenshot (`Pictures/Mirror Deck`), record a 30 s MP4 (`Movies/Mirror Deck`), test Clean Feed, and confirm clean playback of saved media.
6. **TV Standby, Resume & 30-Minute Soak:**
   - Press Power (standby) on the Haier remote during active/idle state, wake TV, reopen Mirror Deck, and confirm discovery recovers without rebooting the TV or leaking background wakes.

---

## Per-Task Verification Matrix (`TV-0` → `TV-14`)

### TV-0 — Toolchain, Scaffold & CI
- [x] **Automated / CI:** `gradlew :app:assembleDebug :app:testDebugUnitTest :app:lintDebug` (plus `:app:assembleRelease`) passes locally on portable toolchain (`2026-12-16`).
- [x] **Automated / CI:** `scripts/verify-android-apk.sh` confirms `armeabi-v7a` + `arm64-v8a` `.so` (`+ x86_64` debug), `LEANBACK_LAUNCHER`, TV `banner`, `targetSdkVersion=34`, `foregroundServiceType="mediaPlayback"`, and `1.2.0-beta.2` on both debug and release APKs.
- [ ] **Automated / CI:** Desktop `scripts/test-version.ps1` (`1.2.0-beta.1`) passed locally; full `ubuntu-latest` `android-tv.yml` run including `scripts/test-wiki.ps1` (`pwsh`) awaiting CI push.

### TV-1 — Core Kotlin Architecture
- [x] **Automated / CI:** Unit tests pass (`15/15` across 6 suites, `0` skipped) for `SessionManager` 32-thread contention, `SettingsStore` v2 unknown-version & higher-schema preservation + hashed `devices`, encrypted `TrustStore`, `AppLog` redaction & rotation, `ThemeDocument`/`LayoutDocument`/`KeyMappingProfile` schema & URL/traversal rejection, `VrProfileCatalog` loading all 11 `assets/profiles/*.json`, `MediaPaths`, `HotkeyRegistry`, and `GridLayoutMath` (`2026-12-16`).

### TV-2 — Native NDK & UxPlay 1.74 JNI Bridge
- [x] **Automated / CI:** OpenSSL 3.6.5 (`a2157c...`), libplist 2.7.0 (`libplist-2.0.so`, `7ac423...`), Apple ALAC (`98635e...`), and UxPlay 1.74 (`dcbeb07`) compile cleanly with NDK r27 across `armeabi-v7a`, `arm64-v8a`, and `x86_64`, verified in both debug and release APKs (`2026-12-16`).
- [ ] **Automated / CI:** Kotlin TXT parser & config unit tests (`DnsSdTxtAndBridgeTest`: `3/3`) passed; live JNI/ALAC/Keystore instrumentation execution awaits Android TV emulator / physical TV in `TV-13`.

### TV-3 — Android 14 Discovery, Networking & Foreground Service
- [ ] **Automated / CI:** JVM unit tests (`NetworkAndDiscoveryTest`: `2/2` RFC 1918 Ethernet+Wi-Fi filter, RAOP naming, boot-off guard) passed (`2026-12-16`); live `NsdManager` + API 34 `foregroundServiceType="mediaPlayback"` emulator verification runs in `TV-13`.
- [ ] **Physical Haier TV 14:** iPhone/iPad discovers TV over **Wi-Fi** AND over **Ethernet** in ≤ 10 s; live rename updates advertised name immediately; `Built-in mDNS` fallback tested if OEM NSD drops `_raop._tcp`.

### TV-4 — Zero-Copy 4K60 Video & Audio Engine
- [ ] **Automated / CI:** Kotlin pipeline unit tests (`MediaPipelineTest`: `5/5` dB volume, ALAC/AAC-ELD extradata, Annex-B NAL config/IDR inspection, keyframe-preserving backpressure queue, 4K60 profile clamping, DMAP metadata parser) passed (`2026-12-16`); real `MediaCodec` + `AudioTrack` emulator/device playback runs in `TV-13` / hardware check.
- [ ] **Physical Haier TV 14:** iPhone/iPad/Mac 1080p/4K60 AirPlay mirroring runs smoothly (`MediaCodec` hardware decode), rotates portrait↔landscape without disconnect, handles `ALAC` (`ct=2`) + `AAC-ELD` (`ct=8`) + `LPCM` (`ct=1`) with synced audio, keeps screen awake during active mirroring, and shows Now Playing art/metadata in **Audio-only AirPlay** mode.

### TV-5 — Built-in ADB Protocol Client on TV
- [x] **Automated / CI:** `AdbClientAndQrTest` (`6/6`) passes for BoringSSL-compatible Ed25519 SPAKE2 + HKDF + AES-128-GCM pairing handshake (valid & wrong PIN rejection), ADB 24-byte framing/checksum, Keystore/TrustStore RSA-2048 ADB pubkey & DigestInfo signing, mock TCP ADB daemon handshake/`shell`/`dumpsys battery`/`sync:` push/`openStream`, `WIFI:T:ADB` `QrCodeGenerator` V4-M matrix, session history, and single-shot auto-reconnect (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Android phone pairs via TV screen QR scan AND 6-digit PIN; USB OTG port connection prompts once and authorizes cleanly; connection history & opt-in auto-reconnect behave without reconnect loops.

### TV-6 — Native `scrcpy-server` 5.1 Client (Android + VR Deck)
- [x] **Automated / CI:** `ScrcpyProtocolAndConfigTest` (`3/3`) + APK check pass for `scrcpy-server` 5.1 SHA-256 verification (`7ADB82...C1739`), `PACKET_FLAG_SESSION` / `CONFIG` / `KEY_FRAME` demuxing, Opus `AOPUSHDR` parsing, VR Left/Right/Both crop + forced `control=false`, Camera Mode & Virtual Display argument builders, and `KeyMapTranslator` (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Android phone mirrors smoothly via `scrcpy-server` 5.1 on Haier TV with `--turn-screen-off`, `--stay-awake`, clipboard sync, `--new-display` + app launch, `--audio-dup` / `--audio-source=mic`, Camera Mode, and opt-in BT mouse/keyboard + Keymap control.
- [ ] **Physical Haier TV 14 + VR Headset:** Meta Quest / Pico / Vive connects, auto-selects headset profile, switches `Left` / `Right` / `Both` eye crop cleanly, and displays headset battery %.

### TV-7 — Windows / Browser PC → TV & Experimental UVC Capture
- [x] **Automated / CI:** `PcCastAndProtocolTest` (`4/4`) passes for RFC 6455 WebSocket accept vector & masked framing, `LanSdpFilter` RFC 1918 host-only filtering, `MDECK1` binary framing, and live `PcBrowserCastServer` & `DirectLanStreamServer` wrong-PIN rejection + valid-PIN H.264/HEVC frame delivery (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Windows/Linux/macOS browser casts 1080p/4K screen + system audio smoothly to Haier TV over LAN (`https://<TV-IP>:8765`); Direct LAN Stream (`_mirrordeck-tv._tcp`) works cleanly; optional USB HDMI capture dongle (`LENS_FACING_EXTERNAL`) tested if available.

### TV-8 — Mirror Deck Companion Web Bridge
- [x] **Automated / CI:** `CompanionApiTest` (`1/1`) verifies live HTTP `401` bearer gate, 5-strike `429` PIN lockout, settings update without `fixedPassword` plaintext echo, strict Theme/Layout JSON `400` validation (rejecting remote URLs & protected IDs), path traversal `403`/`400` rejection (`../`, `%2e%2e%2f`), and public-IP ADB pair `400` rejection (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Phone/PC browser pairs via TV PIN, changes TV settings/password, imports/exports Theme & Layout JSON live, pushes an `.apk` to a TV-connected phone, and downloads TV screenshots/recordings.

### TV-9 — 10-Foot TV UI Shell & Access Control
- [x] **Automated / CI:** `TvUiModelAndThemeTest` (`2/2`) verifies all 5 built-in themes (`Default`, `Light`, `OLED Black`, `High Contrast`, `Midnight Blue`), 5% overscan constants (`48dp`/`27dp`), 6 destinations, `LayoutDocument` left/right/hidden sidebar placement, overlay priority (Approval > PIN > Dialogs), and live theme/layout switches without disrupting active receiver state (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Complete D-pad navigation using only the Haier TV remote (no dead focus traps, readable at 10-foot viewing distance, clean 5% overscan margins), **Approve / Remember / Deny / Block** modal, 4-digit PIN overlay, Fixed Password, and live theme/layout switching without restarting active AirPlay.

### TV-10 — Viewer Overlay, Screenshots, MP4 Recording & Clean Feed
- [x] **Automated / CI:** `ViewerToolsAndRecordingTest` (`3/3`) + `MediaPaths` tests pass for `MonotonicPtsFilter` (duplicate/backward PTS clamping per track), `StorageSpaceGuard` (`< 200 MiB` floor), rotation/zoom/scale wrapping, 4 s HUD auto-hide, Clean Feed HUD/toast suppression + chroma hex, and `HotkeyRegistry` + control-mode passthrough (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Remote `OK`/`MENU` reveals auto-hide HUD; Rotate 90°, Zoom 50–400%, Fit/Fill/Stretch/1:1 work live; `PixelCopy` PNG screenshots save cleanly to `Pictures/Mirror Deck`; MP4 recordings play with intact audio & sync in Android TV gallery/VLC (including stop on disconnect); Clean Feed displays zero UI with Black/Green/Blue chroma.

### TV-11 — Live Concurrent Multi-Device Video Grid
- [x] **Automated / CI:** `MultiDeviceGridTest` (`2/2`) + `GridLayoutMath` tests verify `GridCodecAdmissionGuard` hardware slot caps (`1080p30`/`720p30` + SW fallback notice, max 4 tiles), `SOLO_FOCUSED_TILE` / `MIX_ALL_ACTIVE` audio switching, preset layout math (`auto`/`1x2`/`2x2`/`focusStrip`), tile rotation, and clean decoder teardown (`2026-12-16`).
- [ ] **Physical Haier TV 14:** 2+ live hardware video streams (e.g., iPhone AirPlay + Android phone or PC WebRTC) play side-by-side smoothly on the Haier TV in `1×2`, `2×2`, and `Focus + Strip`; D-pad switches active tile audio solo, fullscreens, records, and disconnects individual tiles cleanly.

### TV-12 — Fix Connection & Opt-in Update Check
- [x] **Automated / CI:** `DiagnosticsAndUpdatesTest` (`2/2`) verifies all 8 diagnostic checks against mock probes, complete redaction of IPv4, MAC, Netflix ESN, PIN, password, and file paths via `buildRedactedReport`, SemVer ordering, and zero HTTP requests when `optInEnabled = false` (`2026-12-16`).
- [ ] **Physical Haier TV 14:** Fix Connection accurately reflects Ethernet/Wi-Fi, NSD/mDNS toggle, codec caps, and Android 14 battery optimization deep-link on Haier TV; exported report contains zero private identifiers; opt-in update check fetches latest GitHub release only after consent.

### TV-13 — Android TV 14 Emulator CI Smoke & Audit
- [x] [GitHub TV 14 emulator job](https://github.com/egkrypt/Mirror-Deck/actions/runs/49822999340/job/153518993470) passed with the matching x86 debug app and instrumentation. Home screenshot reviewed.
- [x] **Automated / CI (local checks):** Full `:app:testDebugUnitTest` (`48/48`, 17 suites), `:app:compileDebugAndroidTestKotlin`, `:app:lintDebug` (`0` errors), dual-ABI APK verification (`verify-android-apk.sh` debug & release), and `.github/workflows/android-tv.yml` `actionlint` all pass locally; API 34 KVM `android-tv-emulator-smoke` CI job added and triggers on push (`2026-12-16`).

### TV-14 — Docs, Wiki & `v1.2.0-beta.2` APK-Only Release
- [x] **Automated / CI (local docs, packaging & invariants):** `docs/ANDROID_TV.md`, `docs/wiki/Android-TV.md` (`_Sidebar.md`, `Home.md`), `README.md`, `FEATURES.md`, `CHANGELOG.md`, `THIRD-PARTY-NOTICES.md`, `docs/releases/v1.2.0-beta.2.md`, `scripts/package-android-source.sh` (508-entry source ZIP), `.github/workflows/android-tv.yml` (`release-android-tv` tag-gated job + `actionlint` clean), `test-version.ps1`, `test-android-version.ps1`, wiki parity check (`39` pages, `63` links), `verify-android-apk.sh` (staged debug & release APKs), and `:app:testDebugUnitTest` (`48/48`, 17 suites) all pass locally (`2026-12-16`).
- [ ] **Tagged CI Release & Attestation:** Signing identity configured. Awaiting tag `v1.2.0-beta.2` (triggers signed universal APK, source archive, `SHA256SUMS.txt`, provenance attestation, and draft pre-release digest check).
- [ ] **Physical Haier TV 14 (waived for this beta only):** Owner signs off on Haier Android TV 14 end-to-end acceptance and verifies in-place upgrade/sideload of signed `MirrorDeck-1.2.0-beta.2-android-tv-universal.apk`.
