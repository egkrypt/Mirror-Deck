# Android & Android TV third-party notices

Mirror Deck for Android TV (`1.2.0-beta.2`) is distributed under [GNU GPL version 3](LICENSE). For any published binary release, a matching GPL-3.0 corresponding source archive (`MirrorDeck-<version>-android-source.zip`) accompanies the release alongside `THIRD-PARTY-NOTICES.md`.

## Native Android libraries (`armeabi-v7a`, `arm64-v8a`)

| Component | Version / Pin | License & distribution |
|---|---|---|
| [UxPlay](https://github.com/FDH2/UxPlay/tree/dcbeb072d537521037d9a3f99e9ce00cf0a93b71) | `1.74` (`dcbeb072d537521037d9a3f99e9ce00cf0a93b71`) | GNU GPL v3.0 (plus LGPL, `mdnsd`, and MIT `llhttp` sections). Linked into `libmirrordeck_airplay.so` without modifying `.deps/UxPlay`; `crypto.c` Ed25519 key storage is bridged via CMake copy to Android Keystore. |
| [OpenSSL](https://openssl-library.org/source/license/index.html) | `3.6.5` (SHA-256 `a2157c2830efdec3788939b00c9b0638306d3f0bbb76dc4832ee503bb397df98`) | Apache License 2.0. Built from official source via `scripts/build-android-native-deps.sh`. |
| [libplist](https://github.com/libimobiledevice/libplist/releases/tag/2.7.0) | `2.7.0` (SHA-256 `7ac42301e896b1ebe3c654634780c82baa7cb70df8554e683ff89f7c2643eb8b`) | GNU LGPL v2.1 or later, dynamically linked as `libplist-2.0.so`. |
| [Apple ALAC Reference Codec](https://github.com/macosforge/alac/tree/c38887c5c5e64a4b31108733bd79ca9b2496d987) | `c38887c5` (SHA-256 `98635ece42fb1c3fceb75eaa4b5164d866e09f0195b3e7ec4085f1123c5e272f`) | Apache License 2.0. Used for AirPlay lossless (`ct=2`) ALAC audio decoding. |
| [scrcpy (`scrcpy-server`)](https://github.com/Genymobile/scrcpy/releases/tag/v5.1) | `5.1` (`734,514` bytes, SHA-256 `7adb82c9634e015df3b34d7eef44a2a0fde4cd2a5d302a886e438e47f15c1739`) | Apache License 2.0. The APK includes the server asset. The Android source ZIP contains both the pinned binary and upstream v5.1 sources in `third_party/`. Playback is incomplete. |

## Kotlin & AndroidX libraries

- AndroidX Core KTX, Activity Compose, Lifecycle Runtime, Jetpack Compose UI/Foundation/Material 3, Jetpack Compose for TV (`androidx.tv:tv-material`), and Kotlin / `kotlinx.coroutines` / `kotlinx.serialization`: Apache License 2.0.
