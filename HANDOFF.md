# Mirror Deck 1.2.0-beta.2 (Android TV APK) — AI Handoff Log
Last updated: 2026-12-16 16:52 by Antigravity
Branch: dev/1.2-beta · Last commit: d6ea7ef feat(android-tv): implement TV-5 built-in ADB client, SPAKE2 pairing, QR, and USB OTG (before this entry)
Archived 1.2.0-beta.1 handoff: [docs/HANDOFF-1.2-beta.1.md](docs/HANDOFF-1.2-beta.1.md)

## Resume here
- Current task: TV-7 — Windows/Linux/Browser PC → TV receiver (LAN HTTPS/WSS + Direct LAN Stream `_mirrordeck-tv._tcp`) & experimental USB HDMI/UVC Camera2 capture — NOT STARTED
- Exact next step: Add optional `CAMERA` permission/features to `AndroidManifest.xml`, implement `pccast/` (`LocalTlsIdentity`, `WebSocketFrameCodec`, `LanSdpFilter`, `PcCastProtocol`, `PcBrowserCastServer` + `assets/pccast/index.html`, `DirectLanStreamServer`) & `uvc/ExternalCaptureController.kt` + `PcCastAndProtocolTest`, verify build/tests/lint/APK checks, update `HANDOFF.md` & `TEST_CHECKLIST_ANDROID_TV.md`, commit, and push.
- Uncommitted or stashed work: none

## Start here if you are taking over

1. Read [docs/dev/ROADMAP_1.2_ANDROID_TV.md](docs/dev/ROADMAP_1.2_ANDROID_TV.md) (§0–§5), [AGENTS.md](AGENTS.md), and [docs/dev/TEST_CHECKLIST_ANDROID_TV.md](docs/dev/TEST_CHECKLIST_ANDROID_TV.md). Desktop `1.2.0-beta.1` history is preserved in [docs/HANDOFF-1.2-beta.1.md](docs/HANDOFF-1.2-beta.1.md).
2. Always check reality in Git before editing (note: `HEAD` in commit headers always points to this log's parent):
```powershell
git fetch origin --quiet
git status -sb
git branch --show-current
git log -10 --oneline
git stash list
```
3. Keep desktop `1.2.0-beta.1` code, `src/Directory.Build.props`, `.github/workflows/ci.yml`, `scripts/test-version.ps1`, and existing tags (`v1.0.0-beta.1`, `v1.2.0-beta.1`) completely intact. Verify invariants whenever touching docs/scripts:
```powershell
./scripts/test-version.ps1
pwsh -File ./scripts/test-wiki.ps1
```
4. Once `src/MirrorDeck.AndroidTv/` exists (`TV-0+`), build and verify locally (after `. ./scripts/setup-android-toolchain.ps1` on Windows) or on GitHub Actions `.github/workflows/android-tv.yml`:
```bash
cd src/MirrorDeck.AndroidTv
./gradlew :app:assembleDebug :app:testDebugUnitTest :app:lintDebug
cd ../..
bash scripts/verify-android-apk.sh src/MirrorDeck.AndroidTv/app/build/outputs/apk/debug/*.apk
```
5. After each task (`TV-0` → `TV-14`): update the **Task status** table, **Resume here**, **Session log**, and [TEST_CHECKLIST_ANDROID_TV.md](docs/dev/TEST_CHECKLIST_ANDROID_TV.md), commit with a conventional message, and push `dev/1.2-beta`.

## Project facts
- **Desktop baseline (`1.2.0-beta.1`, shipped pre-release):** C# .NET 10.0.404, Avalonia 12.2.1 desktop + Windows WPF receiver + native C++ (`MirrorDeck.Native`) with FFmpeg 7.1.6, UxPlay 1.74 (`dcbeb07`), and optional scrcpy 5.1 / adb 1.0.41. Public pre-release live at tag `v1.2.0-beta.1` (`8b73e16`). Do NOT break desktop packages or `src/Directory.Build.props`.
- **Android TV APK (`1.2.0-beta.2`, active work):** `src/MirrorDeck.AndroidTv/`, Application ID `com.krypttechnologies.mirrordeck.tv`, Gradle 8.x (Kotlin DSL), Kotlin 2.0+, Jetpack Compose for TV (`tv-material`, `tv-foundation`), Android NDK r27 (`27.2.12479018`) + CMake 3.22+ (`C++20`), `minSdk = 26`, `compileSdk = 34`, `targetSdk = 34`.
- **Target hardware (redacted — never log TV ESNs/serials):** `Haier Android TV DVB` (`Living Room TV`), 4K RefPlus Android TV platform, **Android TV OS 14 (API 34)**, Build `UKNV.260408.001`, Security patch `May 1, 2026`, Kernel `5.15.180+`. **Mandatory ABIs:** `armeabi-v7a` + `arm64-v8a` in release universal APK (`+ x86_64` in debug/CI emulator builds).
- **Pinned native & shared assets reused from repo:**
  - AirPlay engine: `.deps/UxPlay` (UxPlay 1.74 `dcbeb072d537521037d9a3f99e9ce00cf0a93b71`, GPL-3.0) + cross-compiled OpenSSL 3.6.5 + libplist 2.7.0 + Apple ALAC decoder (Apache-2.0) — built in CMake with key-storage wrapper without modifying `.deps/UxPlay`.
  - Android/VR casting engine: pinned Genymobile `scrcpy-server` v5.1 (`734,514` bytes, SHA-256 `7ADB82C9634E015DF3B34D7EEF44A2A0FDE4CD2A5D302A886E438E47F15C1739`, Apache-2.0) driven by a built-in Kotlin + OpenSSL ADB client over Wireless TLS (`_adb-tls-pairing._tcp` / `_adb-tls-connect._tcp`) and USB OTG (`UsbManager`).
  - VR Headset profiles: single-source copy from `src/MirrorDeck.Core/Profiles/*.json` (all 11 headsets) at build time.
  - Theme & layout compatibility: strict JSON parity with [docs/schemas/theme.schema.json](docs/schemas/theme.schema.json) and [docs/schemas/layout.schema.json](docs/schemas/layout.schema.json).
- **Local Windows environment note (checked 2026-12-16):** `scripts/setup-android-toolchain.ps1` bootstraps portable Temurin JDK 17, Gradle 8.9, Android cmdline-tools, `platforms;android-34`, `build-tools;34.0.0`, `ndk;27.2.12479018`, and `cmake;3.22.1` cleanly under gitignored `.deps/android/`. Source `. ./scripts/setup-android-toolchain.ps1 -SkipDownload` before running Gradle/APK checks locally. Hosted builds also run on `.github/workflows/android-tv.yml` (`ubuntu-latest`).
- **Android data / storage locations:** App private `filesDir` (`settings.json` v2, redacted rotating `logs/`), Android Keystore AES-256-GCM (`trust.enc`, Ed25519 key, ADB RSA key, fixed password, companion token), and Android 14 `MediaStore` (`Pictures/Mirror Deck` screenshots, `Movies/Mirror Deck` MP4 recordings).

## Task status

| ID | Task | Status | Notes / key files |
|----|------|--------|-------------------|
| TV-0 | Toolchain, Android TV scaffold & CI workflow | DONE (verified) | `src/MirrorDeck.AndroidTv/`, `scripts/setup-android-toolchain.ps1`, `scripts/verify-android-apk.sh`, `scripts/test-android-version.ps1`, `.github/workflows/android-tv.yml` |
| TV-1 | Core Kotlin architecture, schemas & VR profiles | DONE (verified) | `core/` (`SessionManager`, `SettingsStore`, `SecureStorage`/`TrustStore`, `AppLog`, `Customization`, `VrProfileCatalog`, `MediaPaths`, `HotkeyRegistry`, `GridLayoutMath`) + 5 unit test suites (`15/15` passing) |
| TV-2 | Native NDK deps (OpenSSL/libplist/ALAC/UxPlay) & JNI bridge | DONE (not tested on real device) | `scripts/build-android-native-deps.sh/.ps1`, `app/src/main/cpp/` (`CMakeLists.txt`, `socket_guard_android.cpp`, `android_key_bridge.cpp`, `airplay_bridge.cpp`, `alac_decoder_jni.cpp`, `airplay_jni.cpp`), `NativeBridge.kt`, `AirPlayNativeModels.kt`, `DnsSdTxtAndBridgeTest.kt`, `THIRD_PARTY_NOTICES_ANDROID.md` |
| TV-3 | Android 14 discovery (`NsdManager`+`mdnsd`), LAN monitor & foreground service | DONE (not tested on real device) | `network/NetworkMonitor.kt`, `airplay/AirPlayDiscoveryPublisher.kt`, `ReceiverForegroundService.kt`, `BootReceiver`, `NetworkAndDiscoveryTest.kt` (`2/2`) |
| TV-4 | Zero-copy 4K60 `HardwareVideoDecoder` & `AirPlayAudioEngine` + Audio-only | DONE (not tested on real device) | `media/DisplayCapabilityProbe.kt`, `media/HardwareVideoDecoder.kt`, `media/AirPlayAudioEngine.kt`, `media/KeepAwakeController.kt`, `ReceiverForegroundService.kt`, `MediaPipelineTest.kt` (`5/5`) |
| TV-5 | Built-in ADB client (QR + 6-digit pairing, USB OTG, push/APK, history) | DONE (not tested on real device) | `core/QrCodeGenerator.kt` (ISO 18004 V4-M), `cpp/tls_crypto_jni.cpp` (OpenSSL TLSv1.3 + `SSL_export_keying_material` + X.509 self-signed), `adb/` (`AdbProtocol`, `AdbKeyManager`, `AdbSpake2`, `AdbPairing`, `AdbMdnsDiscovery`, `AdbUsbTransport`, `AdbClient`, `AndroidSessionHistory`), `AdbClientAndQrTest` (`6/6`) |
| TV-6 | Native `scrcpy-server` 5.1 client (Android, 11 VR headsets, camera, control, keymap) | DONE (not tested on real device) | `scripts/build-android-native-deps.sh` & `app/build.gradle.kts` (`assets/scrcpy-server` SHA-256 verified), `HardwareVideoDecoder.kt` (AV1), `scrcpy/` (`ScrcpyLaunchConfig`, `ScrcpyProtocol`, `ScrcpyAudioDecoder`, `ScrcpyClientSession`), `ScrcpyProtocolAndConfigTest` (`3/3`) |
| TV-7 | Windows/Linux/Browser PC → TV & experimental UVC capture | NOT STARTED | LAN WebRTC HTTPS/WSS (`:8765`), Direct LAN Stream (`_mirrordeck-tv._tcp`), Camera2 `LENS_FACING_EXTERNAL` USB HDMI/UVC probe |
| TV-8 | Mirror Deck Companion Web Bridge & API | NOT STARTED | LAN PIN-paired Ktor web + REST/WS server (`:8766`, `_mirrordeck-companion._tcp`) for settings, trust/block, JSON import/export, media downloads, remote Android/VR/PC cast control |
| TV-9 | 10-foot Compose TV UI shell, themes/layouts & Access Control overlays | NOT STARTED | `ui/` (5% overscan, D-pad focus choreography, 6 nav destinations, Approve/Remember/Deny/Block modal, 4-digit PIN overlay, Fixed Password, What's New & Features) |
| TV-10 | Fullscreen viewer overlay, `PixelCopy` screenshots, `MediaMuxer` recording & Clean Feed | NOT STARTED | Viewer HUD, Rotate/Zoom/Fit/Fill/Stretch/1:1, `MediaStore` PNG & zero-reencode MP4 (`IS_PENDING` + `<200 MB` guard), Clean Feed chroma, hotkeys |
| TV-11 | Live concurrent Multi-Device Video Grid on TV | NOT STARTED | Concurrent hardware `MediaCodec` tile grid (`Auto`, `1×2`, `2×2`, `Focus + Strip`), per-tile solo audio/rotate/record/disconnect, `maxSupportedInstances` guard |
| TV-12 | TV Fix Connection diagnostics & opt-in GitHub update check | NOT STARTED | Ethernet/Wi-Fi/VPN/NSD+mDNS/Port/Codec/Battery-opt checks, redacted diagnostic QR/export, opt-in update check (default off) |
| TV-13 | Automated tests, APK audit & Android TV 14 emulator CI smoke | NOT STARTED | Full `:app:testDebugUnitTest`, `:app:lintDebug`, native tests, `verify-android-apk.sh`, headless API 34 Android TV emulator CI job |
| TV-14 | Docs, Wiki, Notices & `v1.2.0-beta.2` APK-only release packaging | NOT STARTED | `docs/ANDROID_TV.md`, `docs/wiki/Android-TV.md` (`_Sidebar.md`), `README.md`, `FEATURES.md`, `CHANGELOG.md`, `THIRD_PARTY_NOTICES_ANDROID.md`, `docs/releases/v1.2.0-beta.2.md` (requires owner Haier TV validation!) |

## Decisions (what, why, source)
- **Standalone native Kotlin + Compose for TV + NDK C++ engine (`src/MirrorDeck.AndroidTv/`):** Chosen over porting Avalonia/.NET to Android because Android TV requires zero-copy hardware `MediaCodec → SurfaceView` decoding for 4K60 AirPlay & concurrent Multi-Device Grid tiles, native 10-foot D-pad focus choreography (`androidx.tv`), compact universal APK size (~15–25 MB), and direct Android 14 `NsdManager`/`AudioTrack`/`MediaMuxer`/`PixelCopy`/`UsbManager`/Keystore APIs without touching the shipped desktop solution.
- **Mandatory dual native ABIs (`armeabi-v7a` + `arm64-v8a`):** Many RefPlus 4K Android TV boards run a 32-bit `armeabi-v7a` userland atop a 64-bit Linux kernel (`5.15.180+` observed on owner's Haier Android TV DVB). Release universal APK MUST contain both ABIs (plus `x86_64` in debug/CI for emulator testing).
- **`1.2.0-beta.2` APK-only milestone preserving `1.2.0-beta.1`:** Owner requested a new `1.2` Android APK update (`v1.2.0-beta.2`, `versionCode = 1020002`) with all current features adapted natively to run on Haier Android TV 14 while keeping Windows/Linux `1.2.0-beta.1` packages, version scripts, and tags (`v1.0.0-beta.1`, `v1.2.0-beta.1`) intact.
- **mDNS discovery strategy on Android 14:** Suppress UxPlay raw UDP 5353 `mdnsd` by default and publish UxPlay's exact `_airplay._tcp` / `_raop._tcp` TXTs via Android 14 `NsdManager` bound to the active Ethernet/Wi-Fi `Network`, while retaining a one-toggle **`Built-in mDNS (MulticastLock + mdnsd)`** fallback in Settings/Fix Connection in case OEM TV firmware restricts `NsdManager` `_raop._tcp` names.
- **Audio codec strategy matching desktop `audio_engine.cpp`:** Use native C Apple ALAC (`Apache-2.0`) for `ct=2` ALAC and AOSP `c2.android.aac.decoder` preference for `ct=8` AAC-ELD (`csd-0 = 0xF8 0xE8 0x50 0x00`) to avoid vendor TV HAL AAC-ELD rejection.
- **Windows/PC & Companion connections without requiring desktop updates:** Use zero-install LAN Browser WebRTC (`https://<TV-IP>:8765`) + Direct LAN Stream (`_mirrordeck-tv._tcp`) + PIN-paired Companion Web Bridge (`http://<TV-IP>:8766`) so Windows/Linux/macOS PCs and phones can cast and control TV settings/themes/media out of the box.

## Known issues / bugs found
- Desktop `1.2.0-beta.1` physical hardware checks remain open in [docs/dev/TEST_CHECKLIST.md](docs/dev/TEST_CHECKLIST.md) (preserved intact).
- Local Windows dev host currently has no Java/Android SDK/NDK installed (`JAVA_HOME` points to missing GraalVM path). Gemini should implement `TV-0` (`scripts/setup-android-toolchain.ps1` + `.github/workflows/android-tv.yml`) first so both local and hosted builds work cleanly.

## Needs the user (hardware tests, manual steps, confirmations)
- **Before testing APKs on Haier TV (`TV-4+`):** Enable Developer Options / ADB Debugging (or **Install unknown apps** for USB sideloading) on the `Living Room TV`.
- **Before creating the public `v1.2.0-beta.2` release tag (`TV-14`):** Decide whether to configure a persistent Android release signing keystore in GitHub Actions Secrets (`ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`) so future 1.2.x APK updates install seamlessly over `1.2.0-beta.2` without uninstalling app data/trust store.
- **Release Gate:** Physical validation on the owner's **Haier Android TV DVB (OS 14)** following [docs/dev/TEST_CHECKLIST_ANDROID_TV.md](docs/dev/TEST_CHECKLIST_ANDROID_TV.md) before any tag/release promotion.

## Session log (newest first)
### 2026-12-16 16:52 — Antigravity
- Did: Implemented **TV-6** native `scrcpy-server` 5.1 client on TV: updated `scripts/build-android-native-deps.sh`, `app/build.gradle.kts` (`syncScrcpyServer` task), `scripts/verify-android-apk.sh`, and `THIRD_PARTY_NOTICES_ANDROID.md` to bundle SHA-256-verified Genymobile `scrcpy-server` 5.1 (`7adb82c9...c1739`, Apache-2.0) into `assets/scrcpy-server`; extended `HardwareVideoDecoder.kt` for AV1 + explicit frame metadata; implemented `scrcpy/` (`ScrcpyLaunchConfig.kt` with full desktop `CastRequest` parity, VR Deck 11 profiles & Left/Right/Both crop, audio modes, Camera Mode, Virtual Display, Launch App, and view-only default + `KeyMapTranslator` opt-in control; `ScrcpyProtocol.kt` exact 5.1 dummy/codec/`PACKET_FLAG_SESSION`/`PACKET_FLAG_CONFIG`/`PACKET_FLAG_KEY_FRAME` & control messages; `ScrcpyAudioDecoder.kt` Opus/AAC/RAW; `ScrcpyClientSession.kt` push/launch/`localabstract:scrcpy_<scid>`/VR battery polling) plus `ScrcpyProtocolAndConfigTest.kt`. Phase T2 (`TV-5`–`TV-6`) is now complete!
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleRelease` passed (`34/34` JUnit 5 tests across 11 suites including `3/3` in `ScrcpyProtocolAndConfigTest`, `0` skipped, `0` lint errors); `verify-android-apk.sh` verified `assets/scrcpy-server` in both debug and release APKs; `test-android-version.ps1` and `test-version.ps1` passed.
- Not done / left: Live Android phone & standalone VR headset mirroring tests on physical Haier TV (`TEST_CHECKLIST_ANDROID_TV.md`). Next task is `TV-7` (Phase T3: PC → TV & experimental UVC capture).

### 2026-12-16 16:42 — Antigravity
- Did: Implemented **TV-5** built-in ADB protocol client on TV: ported `core/QrCodeGenerator.kt` (zero-dependency ISO 18004 Version 4-M `33×33` encoder from desktop `QrCodeGenerator.cs`), added `cpp/tls_crypto_jni.cpp` (OpenSSL 3.6.5 TLSv1.3 client + `SSL_export_keying_material("adb-label")` + RSA-2048 X.509 self-signed cert JNI wrappers in `NativeBridge.kt` & `CMakeLists.txt`), and implemented `adb/` (`AdbProtocol.kt` with TCP + STLS TLS upgrade, `AdbKeyManager.kt` with TrustStore-persisted RSA-2048 ADB public key & raw DigestInfo signing, `AdbSpake2.kt` BoringSSL-compatible Ed25519 SPAKE2 + HKDF-SHA256 + AES-128-GCM matching AOSP `pairing_auth.cpp`/`aes_128_gcm.cpp`, `AdbPairing.kt` QR/6-digit wireless pairing, `AdbMdnsDiscovery.kt` RFC 1918 NSD browser, `AdbUsbTransport.kt` USB OTG host helper, `AdbClient.kt` multiplexed streams/`shell`/`syncPush`/battery/clipboard/`/sdcard/Download/` push/`pm install`, and `AndroidSessionHistory.kt` + single-shot `AutoReconnectTracker`) plus `AdbClientAndQrTest.kt`.
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleRelease` passed (`31/31` JUnit 5 tests across 10 suites including `6/6` in `AdbClientAndQrTest`, `0` skipped, `0` lint errors, all 3 NDK ABIs compiled cleanly); `verify-android-apk.sh` verified both debug & release APKs; `test-android-version.ps1` and `test-version.ps1` passed.
- Not done / left: Live wireless QR/6-digit pairing & USB OTG test against a real phone/headset on Haier TV (`TEST_CHECKLIST_ANDROID_TV.md`). Next task is `TV-6` (Native `scrcpy-server` 5.1 client + VR Deck).

### 2026-12-16 16:17 — Antigravity
- Did: Implemented **TV-4** zero-copy 4K60 video & multi-codec AirPlay audio pipeline: `media/DisplayCapabilityProbe.kt` (Display.Mode + `MediaCodecList` H.264/HEVC/AV1/instance-cap probe & 4K60 clamping math), `media/HardwareVideoDecoder.kt` (keyframe-preserving bounded queue, zero-copy `MediaCodec` -> `SurfaceView` `Surface`, `KEY_LOW_LATENCY`, Annex-B CSD tracking, mid-stream resize/codec switch, SW fallback, muxer sample tap), `media/AirPlayAudioEngine.kt` (LPCM, native ALAC via `NativeBridge.alac*`, AAC-LC, AAC-ELD preferring `c2.android.aac.decoder`, adaptive playout buffer, dB volume, DMAP metadata + cover art for Audio-only AirPlay, PCM tap), `media/KeepAwakeController.kt`, wired into `ReceiverForegroundService.kt` + `ReceiverController`, and `MediaPipelineTest.kt`. Phase T1 (`TV-2`–`TV-4`, Native AirPlay 4K60 Engine) is now implemented!
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleRelease` passed (`25/25` JUnit 5 tests across 9 suites, `0` skipped, `0` lint errors); `verify-android-apk.sh` verified both debug & release APKs; `test-android-version.ps1` and `test-version.ps1` passed cleanly.
- Not done / left: Live AirPlay 4K60 & Audio-only physical TV test (`TEST_CHECKLIST_ANDROID_TV.md`). Next task is `TV-5` (Phase T2: ADB Client + `scrcpy-server` 5.1 on TV).

### 2026-12-16 16:12 — Antigravity
- Did: Implemented **TV-3** Android 14 networking, discovery, and foreground service: `network/NetworkMonitor.kt` (`TRANSPORT_ETHERNET` + `TRANSPORT_WIFI` + VPN detection, preferring Ethernet & RFC 1918 IPv4), `airplay/AirPlayDiscoveryPublisher.kt` (`NsdManager` API 33+ `setNetwork()` primary with 10s registration timeout + `WifiManager.MulticastLock` / native `mdnsd` fallback), full `ReceiverForegroundService.kt` + `ReceiverController` (wiring Keystore Ed25519 bridge, `AccessPolicy` approval/block/trusted-keys, partial WakeLock, API 34 `mediaPlayback` notification with Stop action) + `BootReceiver` (declared in `AndroidManifest.xml`, off by default), and `NetworkAndDiscoveryTest.kt`.
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug` passed (`20/20` JUnit 5 tests across 8 suites, `0` skipped, `0` lint errors); `verify-android-apk.sh` verified the debug APK.
- Not done / left: Live `NsdManager` + Haier TV Ethernet/Wi-Fi discovery (`TEST_CHECKLIST_ANDROID_TV.md`) and API 34 emulator service smoke (`TV-13`). Next task is `TV-4`.

### 2026-12-16 16:07 — Antigravity
- Did: Implemented **TV-2** NDK cross-compile & UxPlay 1.74 JNI bridge: added `scripts/build-android-native-deps.sh` & `.ps1` (bootstrapped MSYS2 Perl into `.deps/msys64`, built static OpenSSL `3.6.5` in `/tmp` for `armeabi-v7a`/`arm64-v8a`/`x86_64`, verified SHA-256 for OpenSSL `3.6.5`, libplist `2.7.0`, Apple ALAC `c38887c`, and pinned UxPlay `1.74` `dcbeb07`), wired `CMakeLists.txt` (shared LGPL `libplist-2.0.so` + static `alac_static` + UxPlay 1.74 with Keystore-bridged `protected_crypto.c` + shared `libmirrordeck_airplay.so`), implemented `socket_guard_android.cpp`, `android_key_bridge.cpp`, `airplay_bridge.cpp`, `alac_decoder_jni.cpp`, `airplay_jni.cpp`, `AirPlayNativeModels.kt` + `NativeBridge.kt` + `DnsSdTxtAndBridgeTest.kt`, created `THIRD_PARTY_NOTICES_ANDROID.md`, and updated `verify-android-apk.sh` + `.github/workflows/android-tv.yml`.
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleRelease` passed (`18/18` JUnit 5 tests across 7 suites, `0` skipped, `0` lint errors, all 3 NDK ABIs compiled); `verify-android-apk.sh` verified both `libmirrordeck_airplay.so` and `libplist-2.0.so` inside both debug & release APKs; `actionlint`, `test-android-version.ps1`, and desktop `test-version.ps1` passed.
- Not done / left: Live JNI/UxPlay execution on Android TV emulator & physical Haier TV (`TV-3`, `TV-4`, `TV-13`). Next task is `TV-3`.

### 2026-12-16 15:48 — Antigravity
- Did: Implemented **TV-1** Core Kotlin architecture under `src/MirrorDeck.AndroidTv/app/src/main/java/com/krypttechnologies/mirrordeck/tv/core/` (`SessionManager.kt`, `SettingsStore.kt`, `SecureStorage.kt`, `AppLog.kt`, `Customization.kt`, `VrProfileCatalog.kt`, `MediaPaths.kt`, `HotkeyRegistry.kt`, `GridLayoutMath.kt`) with full desktop schema/redaction/preset parity and 5 JUnit 5 test suites (`SessionManagerTest`, `SettingsAndTrustStoreTest`, `AppLogTest`, `CustomizationTest`, `VrMediaHotkeyGridTest`).
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug` passed (`15/15` JUnit 5 tests across 6 suites, `0` skipped, `0` lint errors); `verify-android-apk.sh`, `test-android-version.ps1`, and desktop `test-version.ps1` passed cleanly. Note: `AndroidKeystoreCipher` uses OS KeyStore at runtime and is covered in JVM tests via `SoftwareAesGcmCipher`; Android instrumentation tests on TV/emulator will cover KeyStore hardware integration in `TV-13`.
- Not done / left: `TV-2` (Native NDK cross-compile & UxPlay 1.74 JNI bridge) is next.

### 2026-12-16 15:42 — Antigravity
- Started & completed TV-0 on `dev/1.2-beta` (parent `b637116`, clean working tree, no stashes).
- Did: Updated `.gitignore` for Android/Gradle build & keystore exclusions; created `scripts/setup-android-toolchain.ps1` (portable Temurin JDK 17, Gradle 8.9, Android SDK 34, NDK `27.2.12479018`, CMake `3.22.1` under `.deps/android/`); scaffolded `src/MirrorDeck.AndroidTv/` with Gradle 8.9 wrapper, `app/build.gradle.kts` (`versionName = 1.2.0-beta.2`, `versionCode = 1020002`, dual `armeabi-v7a` + `arm64-v8a` release ABIs + `x86_64` debug, `syncVrProfiles` copying all 11 profiles from `src/MirrorDeck.Core/Profiles/`), API 34 `AndroidManifest.xml` (`LEANBACK_LAUNCHER`, `android.hardware.wifi/touchscreen/usb.host` `required=false`, `data_extraction_rules.xml`, `network_security_config.xml`, `mediaPlayback` foreground service), adaptive icons + `320×180` TV banner, NDK C++20 `libmirrordeck_airplay.so` stub (`native_stub.cpp`), `NativeBridge.kt`, `ReceiverForegroundService.kt`, Compose `MainActivity.kt`, and `AppScaffoldTest.kt`; added `scripts/verify-android-apk.sh`, `scripts/test-android-version.ps1`, and `.github/workflows/android-tv.yml`.
- Verified how: `.\gradlew.bat :app:testDebugUnitTest :app:lintDebug :app:assembleDebug :app:assembleRelease` succeeded (`0` errors); `verify-android-apk.sh` passed for both `app-debug.apk` (`armeabi-v7a`, `arm64-v8a`, `x86_64`, 11 VR profiles, Leanback + API 34 manifest) and `app-release-unsigned.apk` (`armeabi-v7a`, `arm64-v8a`, 11 VR profiles); `test-android-version.ps1`, desktop `test-version.ps1` (`1.2.0-beta.1`), and `actionlint` passed cleanly.
- Not done / left: `TV-1` (Core Kotlin architecture & unit tests) is next. CI `android-tv.yml` run will execute on push (`test-wiki.ps1` awaits `pwsh` in CI). Physical Haier Android TV 14 testing begins once `TV-4+` APKs are built.

### 2026-12-16 15:05 — Claude (Plan Mode Handoff)
- Did: Read `1.2.0-beta.1` state at `1b18aa0` (`dev/1.2-beta`), audited `.deps/UxPlay`, `THIRD-PARTY-NOTICES*.md`, `FEATURES.md`, `Core` schemas/profiles, `.github/workflows/ci.yml`, and local Windows Java/Android SDK availability. Archived the complete `1.2.0-beta.1` Codex+Gemini handoff verbatim to `docs/HANDOFF-1.2-beta.1.md`, created the full `TV-0` → `TV-14` specification in `docs/dev/ROADMAP_1.2_ANDROID_TV.md`, created `docs/dev/TEST_CHECKLIST_ANDROID_TV.md`, updated `AGENTS.md`, and reset root `HANDOFF.md` for `1.2.0-beta.2` Android TV APK execution without exposing any private TV identifier/ESN.
- Verified how: Confirmed `git status -sb` clean on `dev/1.2-beta` (`1b18aa0`), scanned created/edited docs for private TV ESN leakage (0 matches), verified desktop invariants (`scripts/test-version.ps1` and `scripts/test-wiki.ps1`), and checked Markdown relative links.
- Not done / left: Implementation starts at **TV-0** (`src/MirrorDeck.AndroidTv/`, `scripts/setup-android-toolchain.ps1`, `scripts/verify-android-apk.sh`, `.github/workflows/android-tv.yml`). Existing Windows/Linux `1.2.0-beta.1` source and tags remain untouched.
