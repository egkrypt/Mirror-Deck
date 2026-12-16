# Mirror Deck → v1.2.0-beta.2 (Android TV APK) — Master Build Roadmap

You are an autonomous senior Android & native C++/NDK engineer working in the **Mirror Deck** repository (`https://github.com/egkrypt/Mirror-Deck`, GNU GPL v3.0).

This milestone delivers an **Android / Android TV APK-only update (`v1.2.0-beta.2`, `versionCode = 1020002`)** in the `1.2` series, engineered specifically to run **natively and smoothly on the owner's Haier Android TV OS 14** (`Haier Android TV DVB`, 4K) while bringing **full Mirror Deck 1.2 feature parity** to Android TV:

- **AirPlay Receiver (iPhone, iPad, Mac → TV)** via embedded UxPlay 1.74 + zero-copy hardware 4K60 `MediaCodec` (`H.264` / `H.265`) + `ALAC` / `AAC-ELD` / `AAC-LC` / `LPCM` audio + Audio-only AirPlay mode + Access Control (Approve / PIN / Fixed Password / Blocklist)
- **Android Device Receiver ON TV (Phones & Tablets → TV)** via built-in ADB client (`WIFI:T:ADB` QR pairing, 6-digit wireless pairing, USB OTG host) + native `scrcpy-server` 5.1 streaming (view-only by default, optional BT/remote SDK control, key mapping, virtual display + app launch, camera mode, bidirectional clipboard, screen off / stay awake, file push & APK install, history & opt-in auto-reconnect)
- **VR Deck ON TV (Headsets → TV)** using all 11 existing headset profiles from `src/MirrorDeck.Core/Profiles/*.json` (auto-detect, `Left` / `Right` / `Both` eye crop, live battery readout)
- **Windows / Linux / Browser PC → TV & Companion App Connections**: zero-install LAN WebRTC browser screen/audio cast (`https://<TV-IP>:8765`), low-latency direct LAN desktop stream receiver (`_mirrordeck-tv._tcp`), experimental USB HDMI/UVC Camera2 capture, and PIN-paired LAN Companion Web & JSON API (`http://<TV-IP>:8766` / `_mirrordeck-companion._tcp`) for remote settings, trusted/blocked device management, theme/layout JSON import/export, saved media downloads, and launching casts
- **Live Concurrent Multi-Device Video Grid ON TV**: simultaneous hardware-decoded video tiles (`Auto`, `1×2`, `2×2`, `Focus + Strip`) mixing AirPlay + Android + VR + PC feeds
- **10-Foot TV UI, Viewer Tools & Customization**: Rotate 90° L/R, Zoom 50–400%, Fit/Fill/Stretch/1:1, `PixelCopy` PNG screenshots, `MediaMuxer` zero-reencode MP4 recording, borderless Clean Feed with Black/Green/Blue chroma, rebindable remote/keyboard shortcut registry, full desktop-compatible JSON Theme & Layout schemas (`docs/schemas/theme.schema.json`, `docs/schemas/layout.schema.json`), Fix Connection diagnostics, and opt-in GitHub Releases update check

**Desktop preservation rule (mandatory):** Windows and Linux `1.2.0-beta.1` binaries, `.NET 10` projects (`src/Directory.Build.props`, `src/MirrorDeck.*`), `scripts/test-version.ps1`, `.github/workflows/ci.yml`, `CHANGELOG.md` (until `TV-14`), and existing tags/releases (`v1.0.0-beta.1`, `v1.2.0-beta.1`) MUST remain completely untouched and passing.

---

## §0 Ground rules (read before touching code)

1. **Inspect before changing & follow §5 Continue Procedure.** Check `git status -sb`, `git branch --show-current`, `git log --oneline -20`, `HANDOFF.md`, `docs/dev/TEST_CHECKLIST_ANDROID_TV.md`, and relevant source files before editing. Keep desktop builds (`scripts/test-version.ps1`, `scripts/test-wiki.ps1`, `MirrorDeck.sln`) clean.
2. **Branch:** Work on `dev/1.2-beta` only. Never force-push, never rewrite `main` history, never delete or overwrite existing releases or tags (`v1.0.0-beta.1`, `v1.2.0-beta.1`), and never advance `main` or tag `v1.2.0-beta.2` without explicit owner authorization after physical Haier TV testing.
3. **Per-task loop:** implement → build & lint/test → verify → update `HANDOFF.md` (status table, `Resume here`, session log) and `docs/dev/TEST_CHECKLIST_ANDROID_TV.md` → commit with conventional messages (`feat(android-tv): ...`, `fix(android-tv): ...`, `ci(android-tv): ...`, `docs(android-tv): ...`) → push `origin dev/1.2-beta`. Never leave more than ~1 hour of work uncommitted.
4. **Honest statuses only:** `DONE (verified)`, `DONE (not tested on real device)`, `PARTIAL`, `BLOCKED`, `NOT STARTED`, `SKIPPED (reason)`. Never mark `DONE` if the APK or tests do not build cleanly. Never claim a physical Haier Android TV test passed based on an Android emulator run, mock, or CI build.
5. **Keep dev assets inside this checkout:** Store downloaded Android toolchains, cross-compiled native dependency caches, and staged APKs under `.deps/android/`, `.deps/android-native/`, and `artifacts/1.2/android-tv/` (gitignored where appropriate — never commit huge binary caches or signing keystores).
6. **Security & privacy:** Zero telemetry; private RFC 1918 LAN discovery/streaming only; no cloud relay; GitHub Releases update check is strictly opt-in (off by default with one-time user consent) and never auto-downloads without confirmation. Theme/layout/keymap JSON files are pure data — reject remote `http`/`https`/`file` URLs, `..` traversal, symlinks, and invalid IDs. Always redact IPv4/IPv6 addresses, MAC addresses, PINs, passwords, device serials, ESNs, and raw pairing secrets from `AppLog` and exported diagnostics. Never log or commit personal hardware identifiers (including any TV ESN).
7. **Licences & GPL-3.0 compliance:** Mirror Deck is GNU GPL v3.0. All bundled dependencies must be GPL-3.0 compatible open-source (pinned UxPlay 1.74 GPL-3.0, OpenSSL 3.6.5 Apache-2.0, libplist 2.7.0 LGPL-2.1+, Apple ALAC reference decoder Apache-2.0, Genymobile `scrcpy-server` 5.1 Apache-2.0, AndroidX/Jetpack Compose/Ktor/WebRTC-compatible Apache-2.0/BSD/MIT libraries). No paid dependencies or license changes without owner approval. Keep `THIRD-PARTY-NOTICES.md` and `THIRD_PARTY_NOTICES_ANDROID.md` updated and ship a verifiable GPL-3.0 corresponding source ZIP for `v1.2.0-beta.2`.
8. **Running low on context/tokens:** Do not start a new task half-way. Finish or cleanly park the current task, write the exact file/function next step in `HANDOFF.md` → `Resume here`, commit, and push.

---

## §1 Target Hardware Profile — Owner's Haier Android TV OS 14

Verified from the owner's device **About** screen (all private serial/ESN values excluded):

| Property | Observed Hardware Value / Requirement |
|---|---|
| Device Name / Model | `Living Room TV` · `Haier Android TV DVB` (4K RefPlus Android TV platform) |
| OS & API Level | **Android TV OS 14 (API 34)** · Build `UKNV.260408.001` · Security patch `May 1, 2026` |
| Linux Kernel | `5.15.180+` |
| **Mandatory Native ABI Rule** | 64-bit ARM kernels on RefPlus 4K Android TVs frequently run a **32-bit `armeabi-v7a` Android userland** (while newer SoCs run `arm64-v8a`). The universal APK **MUST** bundle both **`armeabi-v7a`** and **`arm64-v8a`** native `.so` libraries so sideloading never fails with `INSTALL_FAILED_NO_MATCHING_ABIS`. Build `x86_64` in debug/CI builds for Android TV Emulator testing. |
| Display & Refresh | 4K UHD (`3840×2160@60` cap); query TV `Display.Mode` and `MediaCodecList(REGULAR_CODECS)` dynamically at runtime. |
| Networking | Must operate seamlessly over **Ethernet (`TRANSPORT_ETHERNET`)** and **Wi-Fi (`TRANSPORT_WIFI`)**, supporting IPv4 + IPv6 interface discovery and AP-isolation diagnostics. |
| Input & Overscan | 100% TV Remote D-pad navigable (`DPAD_UP/DOWN/LEFT/RIGHT/CENTER`, `BACK`, `MENU`), high-contrast focus rings, **5% TV overscan safe margins** (`48dp` horizontal, `27dp` vertical), plus optional Bluetooth mouse/keyboard/gamepad support. |

---

## §2 Architecture, Stack & Shared Single-Source Assets

- **Project location:** `src/MirrorDeck.AndroidTv/`
- **Application ID / Package:** `com.krypttechnologies.mirrordeck.tv`
- **APK Version:** `versionName = "1.2.0-beta.2"`, `versionCode = 1020002` (completely decoupled from desktop `1.2.0-beta.1` `src/Directory.Build.props`)
- **SDK Levels:** `minSdk = 26` (Android 8.0 Oreo, required for zero-latency `MediaCodec` + Android TV channels + `AudioTrack` / Keystore APIs), `compileSdk = 34`, `targetSdk = 34` (Android 14)
- **Language & Tooling:**
  - **Gradle 8.x (Kotlin DSL)** + **Kotlin 2.0+** + Coroutines/Flow + `kotlinx.serialization`
  - **UI:** **Jetpack Compose for TV** (`androidx.tv:tv-material`, `androidx.tv:tv-foundation`, Material 3 icons) for native D-pad focus choreography, overscan padding, 10-foot typography, and live Theme/Layout token rendering
  - **Native Engine (`src/MirrorDeck.AndroidTv/app/src/main/cpp/`):** **Android NDK r27** (`27.2.12479018`) + **CMake 3.22+** + C++20/C11 wrapping **UxPlay 1.74** + **OpenSSL 3.6.5** + **libplist 2.7.0** + **Apple ALAC decoder**
  - **Why Kotlin + Compose TV + NDK (instead of .NET/Avalonia Android):** Direct zero-copy `MediaCodec → SurfaceView` hardware 4K60 decoding (essential for multi-tile grid on TV SoCs), built-in `NsdManager`/`AudioTrack`/`MediaMuxer`/`PixelCopy`/`UsbManager`/Android Keystore APIs, clean 15–25 MB universal APK without bundling heavy `.NET` or `FFmpeg` video decoders, and native `ubuntu-latest` CI builds with headless Android TV emulator smoke testing.

### Shared Single-Source Repo Assets
1. **VR Deck Headset Profiles (11 profiles):** Copy `src/MirrorDeck.Core/Profiles/*.json` (`focus-3`, `focus-vision`, `generic`, `pico-4`, `pico-4-ultra`, `quest-2`, `quest-3`, `quest-3s`, `quest-pro`, `vision-pro`, `xr-elite`) into `app/src/main/assets/profiles/` via a Gradle `Copy` task at build time — zero duplication or drift from desktop VR Deck!
2. **Theme & Layout JSON Schemas:** Implement strict Kotlin models & validators matching [theme.schema.json](../schemas/theme.schema.json) and [layout.schema.json](../schemas/layout.schema.json) byte-for-byte, including the exact 5 built-in themes (`Default`, `Light`, `OLED Black`, `High Contrast`, `Midnight Blue`) and 5 built-in layouts (`Default`, `Compact`, `Streamer`, `Presenter`, `Multi-device Grid`), adapted for 10-foot TV typography and D-pad focus visibility. Users can export a theme/layout `.json` from Mirror Deck Windows/Linux and import it directly into the TV via the Companion Web UI!
3. **Pinned UxPlay 1.74 Core:**Reuse exact commit `dcbeb072d537521037d9a3f99e9ce00cf0a93b71` (checksum-verified from `FDH2/UxPlay` or existing `.deps/UxPlay`), compiled as `armeabi-v7a`, `arm64-v8a`, and `x86_64` static libs without modifying `.deps/UxPlay` on disk.
4. **Pinned `scrcpy-server` v5.1:** Reuse Genymobile `scrcpy-server` v5.1 (`734,514` bytes, SHA-256 `7ADB82C9634E015DF3B34D7EEF44A2A0FDE4CD2A5D302A886E438E47F15C1739`, Apache-2.0). Verify the binary SHA-256 at build time (staging from `.deps/scrcpy-win64-v5.1/scrcpy-server` or upstream pinned archive in CI) into `app/src/main/assets/scrcpy-server` with full attribution in `THIRD_PARTY_NOTICES_ANDROID.md` so offline/sideloaded TVs can mirror Android phones & VR headsets immediately with zero internet dependency.

---

## §3 Engineering Pitfalls & Mandatory Guards (Read Before Coding)

1. **Dual 32-bit/64-bit ABI Requirement (`armeabi-v7a` + `arm64-v8a`):** Never publish an `arm64-v8a`-only APK. CI MUST verify both `lib/armeabi-v7a/libmirrordeck_airplay.so` and `lib/arm64-v8a/libmirrordeck_airplay.so` exist in the universal APK.
2. **Android 14 `NsdManager` vs UxPlay `mdnsd`:**
   - Primary discovery: Suppress UxPlay's internal raw UDP 5353 `mdnsd` socket by default (via link-time `--wrap=mdnsd_start`, `--wrap=mdnsd_announce`, `--wrap=mdnsd_goodbye` mirroring `src/MirrorDeck.Native/airplay/socket_guard.cpp`), read UxPlay's generated TXTs via `dnssd_get_airplay_txt()` / `dnssd_get_raop_txt()`, and register `_airplay._tcp` and `<MAC>@<Name>._raop._tcp` through Android's system **`NsdManager`** (`API 33+` `NsdServiceInfo.setNetwork(activeNetwork)` for active Ethernet/Wi-Fi). Note: `NsdManager` cannot easily register custom `AAAA`/`A` hostname records if an OEM firmware mangles `<MAC>@<Name>`, so provide a Settings toggle **`Discovery backend: Auto (Android NSD) / Built-in mDNS (MulticastLock)`** that acquires `WifiManager.MulticastLock` and enables UxPlay's built-in `mdnsd` (bound explicitly to the active LAN IPv4 interface) as an instant fallback if a user's router/TV firmware hides `NsdManager` services.
   - Always sanitize `bind` sockets in `socket_guard_android.cpp` so listening sockets never fail with `EADDRINUSE` (`SO_REUSEADDR`) and cleanly respect private IPv4 LAN binding (`--wrap=netutils_init_socket`).
3. **UxPlay `cb_conn_feedback` NULL Dereference:** `.deps/UxPlay/lib/raop.c` invokes `callbacks.conn_feedback` on the 2-second RTSP `/feedback` heartbeat without checking for NULL! Always assign a non-null no-op callback (see `src/MirrorDeck.Native/airplay/airplay_receiver.cpp:84`).
4. **UxPlay Ed25519 Key Persistence Without Touching `.deps/UxPlay`:** Mirror `src/MirrorDeck.Native/airplay/protect-uxplay.cmake`: patch a generated CMake build-dir copy `protected_crypto.c` so `md_load_key()` / `md_save_key()` delegate over JNI to Android **Keystore AES-256-GCM (`EncryptedSharedPreferences` / Keystore-wrapped file)** rather than writing plaintext PEM keys.
5. **Exact AirPlay Audio Codec Extradata & AAC-ELD Decoder Selection:** Match `src/MirrorDeck.Native/audio/audio_engine.cpp:25-33`:
   - `ct = 1`: 44.1 kHz 16-bit stereo LPCM → resample/output directly to `AudioTrack`.
   - `ct = 2`: **ALAC** with 36-byte magic cookie `kAlacMagicCookie` (`{0x00,0x00,0x00,0x24,'a','l','a','c',...}`) → decode via pinned native **Apple ALAC** C/C++ decoder (Android lacks built-in MediaCodec ALAC!).
   - `ct = 4`: **AAC-LC** (`csd-0 = {0x12, 0x10}`) via `MediaCodec("audio/mp4a-latm")`.
   - `ct = 8`: **AAC-ELD** (`csd-0 = {0xf8, 0xe8, 0x50, 0x00}`, AOT 39) via `MediaCodec` explicitly selecting AOSP **`c2.android.aac.decoder`** (or `OMX.google.aac.decoder` fallback) because vendor TV hardware AAC decoders frequently reject or distort AAC-ELD!
6. **AirPlay Annex-B NALUs & Dynamic Orientation (`PORTRAIT` ↔ `LANDSCAPE`):** UxPlay outputs 4-byte start-code Annex-B (`00 00 00 01`) H.264/H.265 VPS/SPS/PPS + slice data via `cb_video_process` and source/display dimensions via `cb_video_set_codec_and_size` (see `.deps/UxPlay/lib/raop_rtp_mirror.c`). Never block UxPlay's socket/decode callbacks; push packets onto a bounded concurrent ring/queue (`DROP_OLDEST_NON_IDR` under backpressure), tag SPS/PPS/VPS packets with `MediaCodec.BUFFER_FLAG_CODEC_CONFIG`, enable `MediaFormat.KEY_LOW_LATENCY = 1` on API 30+, and smoothly resize/re-aspect the `SurfaceView` without tearing down the AirPlay session when an iPhone rotates.
7. **Android 14 Foreground Service Compliance (API 34):** Declare `<uses-permission android:name="android.permission.FOREGROUND_SERVICE" />` and `<uses-permission android:name="android.permission.FOREGROUND_SERVICE_MEDIA_PLAYBACK" />` plus `android:foregroundServiceType="mediaPlayback"` on `ReceiverForegroundService`, and pass `ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PLAYBACK` to `ServiceCompat.startForeground()`.
8. **Multi-Device Grid Hardware Decoder Cap:** TV SoCs often cap concurrent hardware `MediaCodec` instances at 2–6 streams. Inspect `MediaCodecList` `CodecCapabilities.maxSupportedInstances` at runtime, request lower bitrate/resolution profiles (`720p30` or `1080p30`) for background grid tiles, fall back to software decoder (`c2.android.*`) if hardware slots are exhausted, and show a clear user notice rather than crashing.
9. **Local Windows Dev Machine Toolchain vs GitHub Actions:** As of `1b18aa0`, the local Windows host `JAVA_HOME` pointed to an absent GraalVM folder and Android SDK/NDK were not installed. Provide `scripts/setup-android-toolchain.ps1` to bootstrap portable JDK 17 + Android SDK Platform 34 + NDK `27.2.12479018` + CMake `3.22.1` inside `.deps/android/`, AND treat `.github/workflows/android-tv.yml` (`ubuntu-latest`) as the primary automated APK, native, lint, and headless Android TV 14 emulator CI gate.
10. **Android 14 Scoped Storage:** Never request legacy `WRITE_EXTERNAL_STORAGE` on API 34. Save screenshots via `MediaStore.Images.Media` (`Pictures/Mirror Deck`) and MP4 recordings via `MediaStore.Video.Media` (`Movies/Mirror Deck`) with `IS_PENDING = 1` until finalized (`IS_PENDING = 0`), checking free space (`< 200 MB` guard) before and during recording.
11. **Wiki & Version Script Invariants:** Keep desktop `scripts/test-version.ps1` passing cleanly for `1.2.0-beta.1` (Android uses its own Gradle version check `scripts/test-android-version.ps1`), and whenever adding `docs/wiki/Android-TV.md`, register it in `docs/wiki/_Sidebar.md` so `scripts/test-wiki.ps1` always passes.

---

## §4 Ordered Task Plan (`TV-0` → `TV-14`)

Execute tasks strictly in order using the §0 per-task loop. Every task must build cleanly and pass all non-hardware automated checks before moving on.

| ID | Phase | Task | Primary Dependencies |
|---|---|---|---|
| `TV-0` | T0 | Toolchain, Android TV project scaffold & CI workflow | — |
| `TV-1` | T0 | Core Kotlin architecture, settings migration, logging, schemas & VR profiles | `TV-0` |
| `TV-2` | T1 | Native NDK cross-compile (OpenSSL 3.6.5, libplist 2.7.0, ALAC, UxPlay 1.74) & JNI bridge | `TV-0` |
| `TV-3` | T1 | Android 14 discovery (`NsdManager` + `mdnsd`), Ethernet/Wi-Fi monitor & foreground service | `TV-1`, `TV-2` |
| `TV-4` | T1 | Zero-copy 4K60 hardware `MediaCodec` video, multi-codec audio engine & audio-only AirPlay | `TV-3` |
| `TV-5` | T2 | Built-in ADB client (QR/code wireless pairing, USB OTG host, file/APK push, history) | `TV-1`, `TV-2`, `TV-3` |
| `TV-6` | T2 | Native `scrcpy-server` 5.1 client on TV (Android, all 11 VR headsets, camera, virtual display, control, keymap) | `TV-4`, `TV-5` |
| `TV-7` | T3 | Windows/Linux/Browser PC → TV (LAN WebRTC + Direct Stream Receiver) & experimental UVC capture | `TV-3`, `TV-4` |
| `TV-8` | T3 | Mirror Deck Companion Web Bridge & JSON API (`http://<TV-IP>:8766`) | `TV-1`, `TV-6`, `TV-7` |
| `TV-9` | T4 | 10-foot Android TV Compose UI shell, themes/layouts & Access Control overlays | `TV-1`, `TV-4`, `TV-6`, `TV-7`, `TV-8` |
| `TV-10` | T4 | Fullscreen viewer overlay, `PixelCopy` PNG screenshots, `MediaMuxer` MP4 recording, Clean Feed & shortcuts | `TV-9` |
| `TV-11` | T4 | Live concurrent Multi-Device Video Grid on TV (`Auto`, `1×2`, `2×2`, `Focus + Strip`) | `TV-9`, `TV-10` |
| `TV-12` | T4 | TV Fix Connection diagnostics & opt-in GitHub update check | `TV-3`, `TV-5`, `TV-9` |
| `TV-13` | T5 | Automated unit/native/lint/APK checks & headless Android TV 14 emulator CI smoke | `TV-0`..`TV-12` |
| `TV-14` | T5 | Sideload guide, Wiki/README/CHANGELOG/Notices updates & `v1.2.0-beta.2` APK-only release packaging | `TV-13` + Owner TV verification |

---

### Phase T0 — Foundation & Core

#### `TV-0` — Toolchain, Android TV Project Scaffold & CI Workflow
- **Goal:** Establish a reproducible Android TV Gradle + CMake/NDK build locally and on GitHub Actions `ubuntu-latest` without touching desktop builds.
- **Files to create:**
  - `src/MirrorDeck.AndroidTv/` (`settings.gradle.kts`, `build.gradle.kts`, `gradle.properties`, `gradle/libs.versions.toml`, Gradle wrapper `gradlew`/`gradlew.bat`, `app/build.gradle.kts`, `app/proguard-rules.pro`)
  - `src/MirrorDeck.AndroidTv/app/src/main/AndroidManifest.xml` with:
    - `<uses-feature android:name="android.software.leanback" android:required="false" />`
    - `<uses-feature android:name="android.hardware.touchscreen" android:required="false" />`
    - `<uses-feature android:name="android.hardware.usb.host" android:required="false" />`
    - `<application android:banner="@drawable/tv_banner" android:icon="@mipmap/ic_launcher" android:allowBackup="false" android:usesCleartextTraffic="false" android:networkSecurityConfig="@xml/network_security_config">` (cleartext strictly restricted to RFC1918 LAN if needed for local companion web UI, never public internet!)
    - Both `android.intent.category.LEANBACK_LAUNCHER` and `android.intent.category.LAUNCHER`
    - Android 14 permissions (`INTERNET`, `ACCESS_NETWORK_STATE`, `ACCESS_WIFI_STATE`, `CHANGE_WIFI_MULTICAST_STATE`, `WAKE_LOCK`, `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_MEDIA_PLAYBACK`, `POST_NOTIFICATIONS`, `RECEIVE_BOOT_COMPLETED`)
  - Vector/PNG `320×180` TV banner (`drawable/tv_banner.xml`) and launcher icon matching Mirror Deck branding.
  - Gradle copy task pulling `src/MirrorDeck.Core/Profiles/*.json` into `app/build/generated/assets/profiles/`.
  - `scripts/setup-android-toolchain.ps1` (installs pinned JDK 17 + Android SDK 34 + NDK `27.2.12479018` + CMake `3.22.1` under `.deps/android/` on Windows; idempotent).
  - `scripts/verify-android-apk.sh` (verifies `armeabi-v7a` + `arm64-v8a` `.so` presence, Leanback launcher category, `android:banner`, `targetSdkVersion=34`, `foregroundServiceType="mediaPlayback"`, and `1.2.0-beta.2` version metadata).
  - `scripts/test-android-version.ps1` (verifies `1.2.0-beta.2` / `1020002` parity across Gradle, docs, and workflow).
  - `.github/workflows/android-tv.yml` (runs on `dev/1.2-beta` pushes touching Android TV paths, PRs, manual dispatch, and `v1.2.0-beta.2` tag).
- **Acceptance & Verify:** `./gradlew :app:assembleDebug :app:testDebugUnitTest :app:lintDebug` succeeds cleanly; `verify-android-apk.sh` passes on the debug APK; existing `scripts/test-version.ps1` still passes for desktop `1.2.0-beta.1`.

#### `TV-1` — Core Kotlin Architecture (`core/`)
- **Goal:** Port Mirror Deck's battle-tested Core domain layer cleanly to Kotlin (`core/`), preserving full schema/privacy parity with desktop 1.2.
- **Modules to implement:**
  - `SessionManager` & immutable `SessionSnapshot` (tracks AirPlay, Android Wireless, Android USB, VR Deck, PC WebRTC, PC Direct Stream, UVC Capture; enforces duplicate-device guards & run-ID isolation).
  - `SettingsStore` (`schemaVersion = 2`, atomic temp+fsync writes, unknown JSON property preservation, `sha256(mode + "|" + id)` hashed `devices` per-device settings: rotation, scale mode Fit/Fill/Stretch/1:1, zoom %, audio mute, preset override; receiver name normalized 1–63 chars; `QualityPreset`: `Performance`/`Balanced`/`Quality`/`Ultra`/`Custom`; `AccessPolicy`; clean feed options; `AutoCheckUpdates` defaulting `false`).
  - `TrustStore` + `SecureStorage` backed by Android Keystore AES-256-GCM (never plain `SharedPreferences` for Ed25519 keys, fixed access password, ADB RSA keys, or companion auth tokens).
  - `AppLog` (1 MiB rotating log in `filesDir/logs/`, max 3 archives, regex scrubbing of IPv4, IPv6, MAC, 64-hex hashes, file paths, emails, PINs, passwords, device names/ESNs, newline injection).
  - `ThemeDocument`, `LayoutDocument`, `KeyMappingProfile` + `CustomizePresets` (exact 5 themes + 5 layouts matching `docs/schemas/theme.schema.json` & `layout.schema.json`, WCAG AA contrast calculator, remote URL / `..` traversal / symlink / size rejection).
  - `VrProfileCatalog` (loads & parses all 11 profiles from `assets/profiles/*.json`, implements `Headset.detect(model)` normalization & `validCrop()`).
  - `MediaPaths` & `HotkeyRegistry` (Android TV `KeyEvent` bindings with control-mode passthrough & conflict detection).
- **Acceptance & Verify:** Full JUnit 5 unit tests covering migration, unknown-version preservation, redaction, theme/layout validation, VR profile loading (asserting all 11 profiles load), and 32-thread `SessionManager` concurrency stress tests pass in `:app:testDebugUnitTest`.

---

### Phase T1 — Native AirPlay 4K60 Engine (iPhone / iPad / Mac → TV)

#### `TV-2` — Native NDK Cross-Compile & UxPlay 1.74 JNI Bridge
- **Goal:** Cross-compile pinned native dependencies and build `libmirrordeck_airplay.so` cleanly for `armeabi-v7a`, `arm64-v8a`, and `x86_64`.
- **Implementation:**
  - `scripts/build-android-native-deps.sh`: Fetches (with mandatory SHA-256 checks) and cross-compiles for `armeabi-v7a`, `arm64-v8a`, and `x86_64` (Android API 26+):
    - **OpenSSL 3.6.5** (`no-shared no-tests no-ui-console`)
    - **libplist 2.7.0** (static `.a`, `--without-cython`)
    - **Apple ALAC** reference decoder (`Apache-2.0`, static `.a`, SHA-256 pinned)
    - **UxPlay 1.74** (`dcbeb072d537521037d9a3f99e9ce00cf0a93b71`) cloned/reused under `.deps/UxPlay`
  - CMake NDK project (`app/src/main/cpp/CMakeLists.txt`):
    - Links UxPlay static libs (`airplay`, `playfair`, `fairplay_v2`, `llhttp`, `dnssd`/mdnsd) with generated `protected_crypto.c` delegating Ed25519 key load/save via JNI to Android Keystore.
    - Adds `socket_guard_android.cpp` (`--wrap=netutils_init_socket`, `--wrap=mdnsd_start`, `--wrap=mdnsd_announce`, `--wrap=mdnsd_goodbye`) enforcing LAN IPv4 binding and allowing runtime toggle between Android `NsdManager` and fallback UxPlay `mdnsd`.
    - Builds `airplay_bridge.cpp` & `airplay_jni.cpp` exposing start/stop, feature bits (mirroring, H.265 bit 42, audio), dynamic advertised display width/height/FPS, password/PIN/allowlist/block callbacks, H.264/HEVC NALU queue, audio packet queue, client dB volume, metadata/cover-art callbacks, and sanitized UxPlay logging (no PIN/password leakage).
    - Builds `alac_decoder_jni.cpp` for lossless ALAC (`ct=2`) decode to 16-bit/44.1kHz PCM.
- **Acceptance & Verify:** NDK builds zero errors across all 3 ABIs (`armeabi-v7a`, `arm64-v8a`, `x86_64`); host/emulator C++ unit test verifies TXT parsing, ALAC magic cookie decoding, password/PIN mode config, and zero crash on `cb_conn_feedback`.

#### `TV-3` — Android 14 Discovery, Networking & Foreground Service
- **Goal:** Reliable discoverability on iPhone/iPad/Mac over both Ethernet and Wi-Fi on Haier Android TV 14.
- **Implementation:**
  - `NetworkMonitor`: Uses `ConnectivityManager.NetworkCallback` preferring private RFC 1918 IPv4 across `TRANSPORT_ETHERNET` and `TRANSPORT_WIFI`, exposing active `Network` handle and LAN IPv4 address.
  - `AirPlayDiscoveryPublisher`:
    - Primary: Publishes `_airplay._tcp` and `<MAC>@<Name>._raop._tcp` TXT records from native UxPlay (`dnssd_get_airplay_txt`/`dnssd_get_raop_txt`) via Android 14 `NsdManager` bound to the active LAN `Network` (with strict 10-second registration timeout and clean unregister on stop/rename).
    - Fallback: Acquires `WifiManager.MulticastLock` + starts UxPlay native `mdnsd` when `discoveryBackend == MDNSD_FALLBACK`.
    - Auto-restarts registration cleanly on Ethernet/Wi-Fi network transitions and live Display Name / Audio-Only / H.265 changes.
  - `ReceiverForegroundService`: Android 14 `foregroundServiceType="mediaPlayback"` service holding partial wake lock while active, notification with Stop button (graceful `POST_NOTIFICATIONS` request on API 33+ if desired, never blocking startup if denied on TV), optional `BOOT_COMPLETED` receiver (strictly off by default in Settings).
- **Acceptance & Verify:** Unit tests verify TXT byte-buffer parsing (`key=value`), RFC 1918 vs public/VPN interface filtering, and service state machine (`Off → Starting → Ready → Connected → Error`); emulator CI confirms service starts cleanly on API 34 without `ForegroundServiceType` exceptions and advertises `_airplay._tcp` / `_raop._tcp`.

#### `TV-4` — Zero-Copy 4K60 Hardware Video & Multi-Codec Audio Pipeline
- **Goal:** Silky-smooth hardware 4K60 H.264/H.265 mirroring and lip-synced audio on Haier Android TV 14.
- **Implementation:**
  - `DisplayCapabilityProbe`: Reads active TV `Display.Mode` width/height/refresh (clamped to `3840×2160@60`) and `MediaCodecList(REGULAR_CODECS)` H.264/HEVC decoders to set default advertised receiver resolution cleanly.
  - `HardwareVideoDecoder`: Configures `MediaCodec` (`video/avc` or `video/hevc`) directly on a `SurfaceView` `Surface` with `KEY_LOW_LATENCY = 1` (API 30+), `KEY_OPERATING_RATE`, Annex-B `BUFFER_FLAG_CODEC_CONFIG` handling, non-blocking bounded packet queue, clean teardown/reconfigure on portrait↔landscape size changes, `FLAG_KEEP_SCREEN_ON` (`KeepAwakeController`) during active playback, and automatic fallback to software decoder (`c2.android.*`) if hardware initialization fails.
  - `AirPlayAudioEngine`: Handles all 4 AirPlay codecs cleanly:
    - `ct=1` LPCM, `ct=2` native ALAC decoder, `ct=4` AAC-LC (`csd-0 = 0x12 0x10`), `ct=8` AAC-ELD (`csd-0 = 0xF8 0xE8 0x50 0x00`) explicitly preferring `c2.android.aac.decoder` to avoid vendor TV HAL AAC-ELD bugs.
    - Plays through `AudioTrack` (`USAGE_MEDIA`, `CONTENT_TYPE_MOVIE` or `MUSIC`) with configurable `AirPlayAudioBufferMs` adaptive jitter playout buffer, smooth A/V PTS pacing, and native AirPlay dB volume (`[-30, 0] dB` + mute).
    - **Audio-Only AirPlay Mode:** Independent toggle turning off screen-mirroring feature bit 7 while keeping RAOP active and showing a 10-foot ambient "Now Playing" TV screen with track title, artist, album, and cover art (`audio_set_metadata` / `audio_set_coverart`).
- **Acceptance & Verify:** Unit tests validate extradata constants, dB-to-linear volume curve, adaptive buffer clamping, and A/V sync offset math; emulator test runs native H.264/HEVC replay feed through JNI → `MediaCodec` without deadlock/ANR.

---

### Phase T2 — Android Devices & VR Deck Receiver ON TV

#### `TV-5` — Built-in ADB Protocol Client on TV (QR Pairing + Code + USB OTG)
- **Goal:** Allow the Haier TV itself to pair and connect directly to Android phones, tablets, and standalone VR headsets (Meta Quest / Pico / Vive) without needing a PC!
- **Implementation:**
  - `adb/` module implemented in Kotlin + native OpenSSL JNI crypto:
    - Persistent Android Keystore-protected ADB RSA-2048 vendor keypair (`adbkey` / `adbkey.pub`).
    - **Android 11+ Wireless QR Pairing (`WIFI:T:ADB;S:<service>;P:<password>;;`):** Generates a high-contrast 10-foot QR code on the TV screen (`ZXing` core Apache-2.0) and simultaneously listens via `NsdManager` for `_adb-tls-pairing._tcp` so users can point their Android phone's **Developer Options → Wireless debugging → Pair device with QR code** camera right at the TV screen!
    - **6-Digit Code Pairing:** Manual TV remote D-pad or Companion Web UI entry of `IP:port` + 6-digit PIN, running native ADB SPAKE2 + TLSv1.3 pairing (`adb-tls-pairing`).
    - **ADB over TLS / TCP (`_adb-tls-connect._tcp`)** + **USB OTG Host (`UsbManager`)** fallback for plugging a phone/headset directly into the Haier TV's USB port (handles Android USB permission prompt cleanly).
    - Helper commands: `shell` execution, device model/battery readout (for VR headsets), clipboard get/set, `/sdcard/Download/` file push, and `.apk` install stream (`pm install`) triggered via Companion Web Bridge (`TV-8`).
    - Persistent **Connection History** (sanitized device model/alias) + opt-in **Auto-reconnect known Android/VR devices** when detected online on LAN/USB.
- **Acceptance & Verify:** JVM unit tests verify ADB packet framing (`CNXN`/`AUTH`/`OPEN`/`WRTE`/`OKAY`/`CLSE`), `WIFI:T:ADB` QR payload format, TLS pairing handshake state machine against a local mock ADB server, and sanitized model extraction.

#### `TV-6` — Native `scrcpy-server` 5.1 Client on TV (Android + VR Deck + Extras)
- **Goal:** Stream Android phones & VR headsets directly to the Haier TV using Genymobile's pinned `scrcpy-server` 5.1 (Apache-2.0), matching every desktop Android & VR Deck capability.
- **Implementation:**
  - Verify `assets/scrcpy-server` SHA-256 (`7ADB82C9634E015DF3B34D7EEF44A2A0FDE4CD2A5D302A886E438E47F15C1739`), push to `/data/local/tmp/scrcpy-server.jar` over `TV-5` ADB client, launch via `CLASSPATH=/data/local/tmp/scrcpy-server.jar app_process / com.genymobile.scrcpy.Server 5.1 ...`, and connect forward/reverse tunnel sockets (`video`, `audio`, `control`).
  - Hardware `MediaCodec` decode directly to `SurfaceView` (`H.264`, `HEVC`, `AV1` auto/fallback) + `AudioTrack` (`Opus` / `AAC` / `RAW`) with Quality Presets (`Low Latency`, `Balanced`, `Quality`, `Ultra`).
  - **Full Feature Parity with Desktop `CastRequest` (`src/MirrorDeck.Core/Casting.cs`):**
    - **VR Deck (all 11 profiles from `assets/profiles/*.json`):** Auto-detect headset by device model, apply `Left` / `Right` / `Both` normalized eye crop via GL/render crop or `scrcpy` `--crop`, force view-only (`control=false`), and poll headset battery % badge on header/tile.
    - **Audio routing:** Device output, `--audio-dup` (Android 11+ phone + TV), `--audio-source=mic`, or muted.
    - **Screen & power:** `--turn-screen-off`, `--stay-awake`, orientation lock/rotate.
    - **Bidirectional clipboard** + manual **Send / Fetch clipboard** action.
    - **Virtual display & Launch App:** `--new-display` (default or `WxH/dpi` validated) + `--start-app`.
    - **Android 12+ Camera Mode:** `--video-source=camera` + `--list-cameras` discovery + front/back/external facing/size/fps selectors.
    - **Control & Key Mapping (Opt-in):** View-only by default (`control=false`). When enabled with USB/Bluetooth mouse, keyboard, gamepad, or TV remote cursor mode, inject `scrcpy` touch/scroll/key control packets + optional JSON keymap profiles (off by default, with fair-play/game-ban warning).
- **Acceptance & Verify:** Unit tests verify `scrcpy-server` SHA-256 verification, binary protocol header parsing (`deviceName`, codec meta, PTS flags, control clipboard/UHID messages), VR crop bounds, virtual display spec validator, and `scrcpy-server` argument builder across all flags.

---

### Phase T3 — Windows PC → TV & Companion App Connections

#### `TV-7` — Windows / Linux / Browser PC → TV Receiver & Experimental USB/UVC Capture
- **Goal:** Let any Windows PC, Mac, Linux desktop, or browser cast its screen + system audio directly to the Haier TV with low latency, plus optional USB HDMI/UVC dongle support.
- **Implementation:**
  - **Mode A — Zero-Install LAN Browser WebRTC Receiver (`https://<TV-IP>:8765`):**
    - Embedded local HTTPS + WSS server with TV-generated self-signed TLS cert (SHA-256 fingerprint & quick LAN URL/QR shown right on the TV!).
    - Any desktop browser (Edge / Chrome / Firefox on Windows, Linux, or macOS — **zero software install required on the PC**) opens the local URL, enters the on-screen TV 4-digit PIN (or waits for TV remote Approve), clicks **Share Screen / Window / Tab (with System Audio)** (`navigator.mediaDevices.getDisplayMedia({ video: { frameRate: 60 }, audio: true })`), and streams H.264/VP8/Opus directly over local LAN ICE-host candidates (no STUN/TURN internet servers!) into the TV's `HardwareVideoDecoder` + `AudioTrack`.
  - **Mode B — Direct Low-Latency LAN Stream Receiver (`_mirrordeck-tv._tcp`):**
    - Lightweight authenticated TLS TCP/UDP stream listener (`H.264` / `HEVC` Annex-B + `AAC` / `Opus`) discoverable by future Mirror Deck desktop "Send to TV" or OBS/FFmpeg LAN scripts, guarded by PIN/Trusted-Device approval.
  - **Mode C — Experimental USB HDMI / UVC Capture (`Camera2` `LENS_FACING_EXTERNAL`):**
    - Probes external UVC/HDMI-to-USB capture dongles plugged into the Haier TV's USB port via `CameraManager` (`EXTERNAL`) + `AudioManager` USB audio input, displaying live feed inside the same Mirror Deck viewer/grid shell. Marked honestly as `Experimental (requires USB UVC support in TV firmware)`.
- **Acceptance & Verify:** Unit tests verify local self-signed cert generation, PIN/session token auth on WebSocket upgrade, SDP host-candidate LAN-only filter, and stream framing parser; emulator smoke starts Mode A & B servers cleanly and validates HTTPS/WSS PIN rejection + approval handshake.

#### `TV-8` — Mirror Deck Companion Web Bridge & App-to-TV API
- **Goal:** Make typing passwords, configuring themes/layouts/keymaps, transferring files/APKs to connected phones, and grabbing TV screenshots/recordings effortless from any phone or PC on the same LAN (solving TV remote text-entry friction!).
- **Implementation:**
  - Opt-in local LAN server (`http://<TV-IP>:8766` + mDNS `_mirrordeck-companion._tcp`), protected by a short-lived 6-digit TV-screen pairing code / bearer token stored only on paired browser/client session and **disabled or rate-limited on wrong PIN**.
  - Built-in responsive web UI + REST/WebSocket API allowing paired phone/PC browsers to:
    - Toggle TV receivers (`AirPlay`, `Audio-only AirPlay`, `PC Receiver`, `Companion`) and change display name / quality preset / resolution cap / access policy / fixed password.
    - View & manage Trusted/Blocked devices and open Connection History.
    - Upload & apply custom **Theme JSON**, **Layout JSON**, or **Keymap JSON** (passing full `TV-1` strict schema validation) or download current presets.
    - Browse & download saved TV PNG screenshots (`Pictures/Mirror Deck`) and MP4 recordings (`Movies/Mirror Deck`), or push a file/APK through the TV to a connected Android phone (`TV-5`).
    - Start Android Wireless QR/Code pairing or PC → TV cast directly from the Companion dashboard.
- **Acceptance & Verify:** Unit tests verify PIN rate-limiting, unauthenticated `401` rejection, schema-invalid JSON `400` rejection, path-traversal download protection, and API round-trips via Ktor `testApplication`.

---

### Phase T4 — 10-Foot TV UI, Viewer Tools, Recording, Live Multi-Device Grid & Diagnostics

#### `TV-9` — 10-Foot Android TV Compose UI Shell & Access Control Overlays
- **Goal:** Responsive, cinema-clean 10-foot Android TV interface 100% operable by remote D-pad and matching Mirror Deck's theme & layout tokens.
- **Implementation:**
  - `ui/` module using Compose for TV (`tv-material`, `tv-foundation`) consuming live `ThemeTokens` & `LayoutDocument` state:
    - 5% overscan safe padding (`48dp` H / `27dp` V), clear 3dp focus outline + subtle scale/elevation focus cues, zero unfocusable dead-ends.
    - Navigation rail / top bar (respecting `LayoutDocument.sidebar.position` left/right/hidden): **Home (Receivers & PC)**, **Android & VR Deck**, **Multi-Device Grid**, **Customize**, **Fix Connection**, **Settings & About**.
    - **Home Screen:** Large live status pills (`Off` / `Starting` / `Ready` / `Connected` / `Error`), one-click Start/Stop toggles (AirPlay, Audio-only AirPlay, PC Receiver, Companion), live LAN IP & Companion QR card, Recent Devices row, Quick Actions (Start Grid, Audio-Only, Fix Connection).
    - **Android & VR Screen:** Discovered wireless/USB devices, **Pair via QR / 6-Digit Code** flow, VR Headset profile picker (11 presets + `Left`/`Right`/`Both`), Show More options (Quality preset, Audio mode, Rotation, Turn Screen Off, Stay Awake, Virtual Display, App Launch, Camera Mode, Control & Keymap).
    - **Customize Screen:** Theme & Layout preset selector (5 themes + 5 layouts), live miniature TV preview, WCAG contrast badge, Import via Companion / Reset, live switching across the entire app without restarting receivers!
    - **Access Control Overlays (Highest Focus Priority):** Incoming Connection modal (`Allow once`, `Always allow`, `Deny`, `Block device`), large TV-readable 4-digit **PIN Overlay**, Fixed Access Password settings, Trusted & Blocked device manager.
    - **Settings & About:** Receiver Name, Max Resolution/FPS, Access Control, Quality Preset, Discovery Backend (NSD vs mDNS fallback), Audio Playout Buffer, Clean Feed chroma/res, Hotkeys, Keep Awake, Autostart on TV Boot (default off), Opt-in Update Check, **What's New in 1.2.0-beta.2**, and **Features** drawer.
- **Acceptance & Verify:** Compose UI tests + Focus-traversal tests confirm every screen is cleanly navigable via D-pad key events (`DPAD_DOWN`/`RIGHT`/`CENTER`/`BACK`) with valid theme contrast tokens; emulator CI launches and navigates primary destinations without crash.

#### `TV-10` — Fullscreen Viewer Overlay, Screenshots, MP4 Recording, Clean Feed & Shortcuts
- **Goal:** Full desktop viewer parity adapted for 10-foot TV fullscreen use.
- **Implementation:**
  - **Auto-Hide TV Viewer Overlay:** Pressing `OK`/`DPAD_CENTER` or `MENU` (or moving mouse) reveals translucent themed HUD bar (auto-hides after 4 s idle); `BACK` returns cleanly. Controls: **Rotate 90° L/R**, **Zoom 50%–400%**, **Fit / Fill / Stretch / 1:1**, **Audio Mute**, **Clean Feed toggle**, **Stats HUD** (codec, res, fps, latency, bitrate, HW/SW decode), **Screenshot**, **Record**, **Disconnect**.
  - **Screenshots (`PixelCopy`):** Captures the live `SurfaceView` frame cleanly to `Pictures/Mirror Deck/<Device>_YYYY-MM-DD_HH-mm-ss.png` via Android 14 `MediaStore.Images`, showing a 3-second TV toast.
  - **Zero-Reencode MP4 Recording (`MediaMuxer`):** Feeds raw H.264/H.265 video track + decoded/re-encoded AAC audio directly into Android `MediaMuxer` writing to `Movies/Mirror Deck/<Device>_YYYY-MM-DD_HH-mm-ss.mp4` via `MediaStore.Video` (`IS_PENDING` safe finalization on disconnect or `< 200 MB` low storage). Displays subtle red `● REC mm:ss` corner indicator while recording.
  - **Clean Feed Mode:** Borderless video-only full-screen view with zero HUD/cursor/toast and configurable Black / Chroma Green (`#00FF00`) / Chroma Blue (`#0000FF`) background (ideal when TV HDMI output feeds a capture card / OBS).
  - **Rebindable Shortcut Registry:** Supports TV remote color/media keys + Bluetooth keyboard shortcuts (`S` screenshot, `R` record, `F` scale cycle, `L/Right` rotate, `M` mute, `D` stats, `Esc`/`Back` exit) respecting Android control-mode pass-through.
- **Acceptance & Verify:** Unit tests verify `<Device>_YYYY-MM-DD_HH-mm-ss` filename sanitization/collision prevention, low-storage abort guard, `MediaMuxer` sample timestamp monotonicity, and hotkey conflict resolution.

#### `TV-11` — Live Concurrent Multi-Device Video Grid ON TV
- **Goal:** Go even further than desktop M2 by rendering **live concurrent hardware-decoded video tiles** simultaneously on the 4K Haier TV screen (e.g., iPhone AirPlay + Samsung Android + Quest VR + Windows PC side-by-side).
- **Implementation:**
  - Multi-surface Compose grid hosting simultaneous `SurfaceView` tiles (`Auto`, `1×2`, `2×2`, `Focus + Strip` presets from `LayoutDocument`).
  - Queries `MediaCodecList` `maxSupportedInstances` and gracefully scales per-tile bitrate/resolution caps (e.g., requesting `1080p30` / `720p30` on `scrcpy` or lowering AirPlay capability when adding concurrent tiles) with clear status banner if SoC hardware codec limit is reached.
  - D-pad navigation highlights active tile with glowing accent frame:
    - `CENTER`: Expand tile to fullscreen (keeps other sessions alive or pauses background video cleanly per policy)
    - `MENU`: Per-tile quick menu (Solo Audio / Mute, Preset Override, Rotate 90°, Screenshot, Record independently, Disconnect this device).
  - Audio Focus Rule: Single focused audio source by default (`Solo Focused Tile`) or `Mix All Active` toggle in Grid bar.
- **Acceptance & Verify:** Unit tests validate `GridLayoutMath` bounds across 1–4 tiles (`auto`, `1x2`, `2x2`, `focusStrip`), audio solo state transitions, and codec-cap admission guard without leaking decoders on tile disconnect.

#### `TV-12` — TV Fix Connection Diagnostics & Opt-In GitHub Update Check
- **Goal:** One-click, plain-language troubleshooting tailored for Haier Android TV 14 networks and OEM firmware restrictions, plus opt-in update checks.
- **Implementation:**
  - **TV Fix Connection Screen:** Runs all checks asynchronously with `≤ 8 s` bounded timeouts and renders ✓ / ⚠ / ✕ cards:
    1. **Active LAN Interface:** Reports Ethernet / Wi-Fi / No private RFC 1918 LAN IPv4 (no raw IP leaked in exported report).
    2. **VPN / Tunnel Guard:** Warns if active `TRANSPORT_VPN` is routing local traffic away from LAN.
    3. **mDNS / AirPlay Discovery Health:** Verifies `NsdManager` registration acknowledged + `WifiManager.MulticastLock` status + live local resolve check; offers 1-click switch to **`Built-in mDNS (mdnsd)`** fallback if system NSD fails.
    4. **Receiver Port Availability:** Verifies AirPlay RTSP/mirror/UDP, ADB, PC WebRTC (`8765`), and Companion (`8766`) sockets bind cleanly.
    5. **Hardware Decoder Probe:** Lists real TV `H.264` / `HEVC (4K60)` / `AV1` / `c2.android.aac.decoder` capabilities and max concurrent instances.
    6. **Android 14 Background & Sleep Status:** Checks foreground service state and battery optimization (`PowerManager.isIgnoringBatteryOptimizations`), offering a direct deep-link button to **Open TV App Battery Settings** so Haier Android TV doesn't kill the receiver!
    7. **Client / AP Isolation Guidance:** Explains guest Wi-Fi isolation & suggests Ethernet / hotspot sanity check.
    8. **Export Redacted Report:** Generates QR + Companion download of fully redacted diagnostics text (zero IPs/MACs/serials/ESNs).
  - **Opt-in Update Check:** Queries `https://api.github.com/repos/egkrypt/Mirror-Deck/releases` **only** when explicitly toggled ON or manually clicked after first-run consent; verifies tag semver & displays APK SHA-256 + GitHub release URL/QR without auto-downloading.
- **Acceptance & Verify:** Unit tests cover all 8 diagnostic checks against mock system probes, full PII/IP/ESN redaction assertions on `BuildRedactedReport()`, and opt-in update parser checks (zero network calls made while opt-in is false).

---

### Phase T5 — Verification, Emulator Smoke & `v1.2.0-beta.2` APK-Only Release

#### `TV-13` — Automated Test Suite, APK Audit & Android TV 14 Emulator CI Smoke
- **Goal:** Exhaustive CI quality gate on `ubuntu-latest` proving the APK installs, launches, passes Leanback & ABI checks, and stays clean of regressions before owner hardware testing.
- **Implementation:**
  - Ensure `:app:testDebugUnitTest`, `:app:lintDebug`, native C++ `CTest` suite (on Linux host), and `./scripts/verify-android-apk.sh` pass with zero errors.
  - Extend `.github/workflows/android-tv.yml` with a **KVM-accelerated headless Android TV API 34 (`google-tv` / `android-tv` `x86_64`) emulator job** (`reactivecircus/android-emulator-runner@v2`):
    - Boots Android TV 14 (`API 34`) emulator (`-no-window -no-audio -gpu swiftshader_indirect`).
    - Installs built `MirrorDeck-1.2.0-beta.2-universal-debug.apk` via `adb install`.
    - Verifies `LEANBACK_LAUNCHER` activity launches cleanly, `ReceiverForegroundService` reaches `Ready` without crash, AirPlay loopback packet decode succeeds via `adb`, dumps `logcat` (checking zero uncaught exceptions or leaked secrets), captures a headless TV screenshot artifact (`emulator-tv-home.png`), and confirms clean shutdown (`0` orphan processes).
  - Run `./scripts/test-version.ps1` and `./scripts/test-wiki.ps1` in CI to prove desktop `1.2.0-beta.1` parity stays 100% green.
- **Acceptance & Verify:** Full `.github/workflows/android-tv.yml` workflow passes on `dev/1.2-beta` and uploads APK + test reports + emulator screenshot artifacts.

#### `TV-14` — Docs, Wiki, Notices & `v1.2.0-beta.2` APK-Only Release Packaging (Owner Hardware Gate!)
- **Goal:** Prepare complete sideloading documentation, third-party license compliance, and tagged APK-only pre-release automation — **only publishing after real Haier Android TV OS 14 testing with the owner**.
- **Files & deliverables:**
  - `docs/ANDROID_TV.md`: Step-by-step sideloading guide for Haier Android TV 14 (`adb install -r` directly from Mirror Deck desktop **Send file / APK** `N3` feature, standard `adb` CLI, and USB flash drive method), permissions & battery optimization setup, Companion Web UI quick start, and FAQ.
  - `docs/wiki/Android-TV.md` + register in `docs/wiki/_Sidebar.md` + update `docs/wiki/Home.md`, `README.md`, `FEATURES.md`, `CHANGELOG.md`, `THIRD-PARTY-NOTICES.md`, `THIRD_PARTY_NOTICES_ANDROID.md`, and `docs/releases/v1.2.0-beta.2.md`.
  - Release workflow job in `.github/workflows/android-tv.yml` triggered **only** by exact tag `v1.2.0-beta.2` (`egkrypt/Mirror-Deck`):
    - Builds signed release universal APK (`MirrorDeck-1.2.0-beta.2-android-tv-universal.apk` bundling `armeabi-v7a` + `arm64-v8a`) and optional per-ABI APKs (`MirrorDeck-1.2.0-beta.2-android-tv-armeabi-v7a.apk`, `MirrorDeck-1.2.0-beta.2-android-tv-arm64-v8a.apk`) using optional GitHub Secrets (`ANDROID_KEYSTORE_BASE64` etc., failing clearly rather than silently shipping a debug-signed release tag unless owner explicitly approves!).
    - Builds verifiable GPL-3.0 `MirrorDeck-1.2.0-beta.2-android-source.zip` (repo checkout + exact pinned third-party source tarballs/patches for UxPlay `dcbeb07`, OpenSSL `3.6.5`, libplist `2.7.0`, Apple ALAC, and `scrcpy-server` `5.1`).
    - Generates `SHA256SUMS.txt` + GitHub build attestation (`actions/attest`), stages draft pre-release with honest notes listing tested/untested hardware matrix, verifies every uploaded asset digest, and preserves all prior releases (`v1.0.0-beta.1`, `v1.2.0-beta.1`).
- **Release gate:** Do **NOT** create tag `v1.2.0-beta.2` or advance `main` until the owner tests the APK on their physical **Haier Android TV DVB (Android TV OS 14)** and explicitly approves release!

---

## §5 Continue Procedure (for Gemini or any AI resuming)

1. Read this file completely (`§0–§5`), then read root [HANDOFF.md](../../HANDOFF.md) and [TEST_CHECKLIST_ANDROID_TV.md](TEST_CHECKLIST_ANDROID_TV.md).
2. Verify the real git state before editing anything:
   ```powershell
   git fetch origin --quiet
   git status -sb
   git branch --show-current
   git log --oneline -20
   git stash list
   ```
   Stay on `dev/1.2-beta` (do not create rogue branches unless instructed).
3. Inspect any uncommitted files or stashes; if coherent with `Resume here`, finish them; otherwise stash safely with a descriptive name and log it in `HANDOFF.md`. Never discard work silently.
4. Once `src/MirrorDeck.AndroidTv/` exists (`TV-0+`), verify the current build passes (`./gradlew :app:assembleDebug :app:testDebugUnitTest :app:lintDebug` locally or check latest `.github/workflows/android-tv.yml` run). If broken, fix the build before starting new tasks.
5. Spot-check the last 1–2 tasks marked `DONE` to confirm code, tests, and statuses agree honestly.
6. Log a short `"Started by Gemini — state found: ..."` entry in `HANDOFF.md`, then execute the next `NOT STARTED` or `PARTIAL` task in exact `TV-0` → `TV-14` order using the §0 per-task loop:
   **implement → build & test → update `HANDOFF.md` & `TEST_CHECKLIST_ANDROID_TV.md` → commit → push `dev/1.2-beta`**.
7. Never log or commit personal TV identifiers (including any ESN, MAC, IP, or keystore secret).
