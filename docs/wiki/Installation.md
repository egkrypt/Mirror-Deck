# Installation

These are the intended 1.2 package names. Only download assets actually listed on the release page.

## Windows x64 (10 20H1 / 19041+ and Windows 11)

1. Download **Setup EXE** (`MirrorDeck-<version>-Setup.exe`) or the **portable ZIP** (`MirrorDeck-<version>-win-x64.zip`) from [GitHub Releases](https://github.com/egkrypt/Mirror-Deck/releases).
2. Both packages are self-contained with the .NET 10 runtime and bundled native dependencies (`MirrorDeck.Native.dll`, FFmpeg 7.1.6 LGPL, UxPlay 1.74).
3. Verify the downloaded SHA-256 checksum against `SHA256SUMS.txt`:
   ```powershell
   Get-FileHash .\MirrorDeck-1.2.0-beta.1-Setup.exe -Algorithm SHA256
   ```
4. **Windows SmartScreen** may warn about unsigned builds. Verify the project, version and checksum. If you cannot verify a download, stop.

## Android Tools (`adb` and `scrcpy`)

- AirPlay needs a supported Windows installation, a trusted LAN and working discovery.
- Android and VR Deck require `adb` and `scrcpy 5.1`. Click **Install Android tools** in the **Android** page (downloads official release archives verified by SHA-256) or set custom paths in **Settings → Tools**.

## Linux x64 (Experimental Preview)

- Extract `MirrorDeck-<version>-linux-x64.tar.gz` (or use `.AppImage` / `.deb`).
- The experimental Linux build targets **Android** and **VR Deck** (`adb` + `scrcpy`), Customizer themes/layouts, Multi-Device grid, and OBS Clean Feed (`--window-borderless`). AirPlay and Windows Capture/Miracast require Windows.
