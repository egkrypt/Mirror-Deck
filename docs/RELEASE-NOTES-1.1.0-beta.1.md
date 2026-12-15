# Mirror Deck 1.1.0-beta.1

**Development preview.** We're testing a new desktop app and VR Deck. Try USB first. Keep your working 1.0 build until you've tried your devices. No Mirror Deck account, ads or telemetry.

## What's new

- One Devices screen for wireless receivers, Android, VR Deck and HDMI. The sidebar has performance presets, history and settings.
- On Windows the title bar follows the theme, with a compact logo and separate minimize, maximize or restore, and close buttons. Drag the title area to move the app.
- VR Deck can use a local scrcpy viewer, show its reported FPS and configured bitrate, take full-device screenshots and record locally. Select Streaming mode and choose **VR Deck – Cast** in Discord's window picker. Sharing is manual. The requested window is 1280 × 720. The source aspect ratio and window manager can affect the result.
- Settings offers manual update checks. Stable skips pre-releases. Enable beta updates to include them. Windows can save a setup file after checking its GitHub SHA-256 digest. Linux opens the release page. Installation is always your choice.

## Device status

| Method | Windows x64 | Linux x64 |
|---|---|---|
| iPhone, iPad, Mac AirPlay | Existing Windows receiver | Unavailable |
| Smart View | Requires a compatible Windows receiver and Wi-Fi adapter | Unavailable |
| HDMI | Requires a USB capture card | Unavailable |
| Android USB and paired Wi-Fi | Preview, control optional. Previous Android controls also available | Experimental |
| VR Deck via adb | Experimental | Experimental |
| Vision Pro | Experimental AirPlay guide | Unavailable |

Linux is cross-built. Real Ubuntu 24.04 and Fedora tests under X11 and Wayland are pending. Linux has no AirPlay listener and needs no AirPlay firewall change. See [offline tool setup](TOOLS.md) for scrcpy 5.1 and adb. The packages exclude both tools.

**Official headset support is pending hardware tests.** Meta Quest 2, 3, 3S and Pro are the first targets. All four are experimental today. PICO 4 and 4 Ultra, Vive Focus 3, Focus Vision and XR Elite, Apple Vision Pro and generic Android headsets are experimental too.

## Before you cast

1. Open VR Deck and the connection guide. On Quest, enable Developer Mode with a Meta developer account and use a USB data cable. Wear the headset and approve debugging only on a PC you trust.
2. Select the correct model and USB device. Start with Both eyes and Balanced. Single-eye crops require your own verified width, height and offsets. There are no calibrated presets yet. Quest audio and sensor overrides are disabled. Keep the headset awake. Protected content may stay black.
3. Start Cast. If it fails, check authorization, change USB ports, and close competing adb tools. Fix connection restarts the local adb server and can interrupt other apps. Stop before unplugging, especially during recording.

Prefer USB. Optional headset Wi-Fi uses legacy adb on port 5555 and can expose unencrypted traffic. Use only an isolated trusted LAN. Return to USB before leaving. If interrupted, reboot the headset and check that wireless debugging is off. Reconnect after reboot by USB. No unattended legacy Wi-Fi reconnect. Android phones can use pairing-code wireless debugging instead.

## Upgrading and checks

The Windows installer targets the existing per-user install and data folders. Exit the app and its tray receiver first. Back up your local MirrorDeck data before trying a beta. The upgrade and uninstall still need testing. The receiver opens a separate Windows window. Exit it to return to the desktop. No direct iOS control.

Only install files from [GitHub Releases](https://github.com/egkrypt/Mirror-Deck/releases). When assets are available, compare `Get-FileHash .\MirrorDeck-1.1.0-beta.1-Setup.exe -Algorithm SHA256` with the same filename in `SHA256SUMS.txt`. On Linux run `sha256sum --check --ignore-missing SHA256SUMS.txt` in the download directory. Check the exact file hash on [VirusTotal](https://www.virustotal.com/gui/home/search) if desired. No scan or code signature is claimed. Unsigned Windows builds can show SmartScreen warnings. A matching hash alone cannot establish who built a file.

See the [test matrix](TEST-REPORT-1.1.md). For headset feedback use [the report form](https://github.com/egkrypt/Mirror-Deck/issues/new?template=headset-report.yml). Include the model, firmware, OS, transport and result. Leave out names, addresses, device identifiers, PINs and private media.
