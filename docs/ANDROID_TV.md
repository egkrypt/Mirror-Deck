# Mirror Deck for Android TV · 1.2.0-beta.3 (Preview)

**Follow-up Android TV OS 14 preview (`com.krypttechnologies.mirrordeck.tv`, `versionCode = 1020003`) fixing physical Haier Android TV 14 issues found in `1.2.0-beta.2`.** The universal APK bundles ARM 32-bit (`armeabi-v7a`) and ARM 64-bit (`arm64-v8a`). Physical Haier TV re-testing for `1.2.0-beta.3` is pending.

## Install from USB

1. Download [the TV APK](https://github.com/egkrypt/Mirror-Deck/releases/download/v1.2.0-beta.2/MirrorDeck-1.2.0-beta.2-android-tv-universal.apk) and [SHA256SUMS.txt](https://github.com/egkrypt/Mirror-Deck/releases/download/v1.2.0-beta.2/SHA256SUMS.txt) on your computer. In PowerShell, run `Get-FileHash .\MirrorDeck-1.2.0-beta.2-android-tv-universal.apk -Algorithm SHA256` in the download folder and compare the result with the APK line. Stop if they differ.
2. Copy the APK to a USB drive. Plug it into the TV and open the APK with the TV's file manager. A PC HDMI output cannot install apps.
3. If prompted, allow **Install unknown apps** only for that file manager. Choose **Install**, revoke that permission afterwards, then open Mirror Deck from Apps.

If Android says signatures conflict, check whether a debug build is installed. Removing it erases saved settings and device approvals. Keep the release build for future signed updates.

## Install from a computer with ADB

If the TV offers wireless debugging, enable it temporarily. Pair on a trusted LAN using the pairing address and port shown by the TV. Enter the code at the prompt. Connect with the separate debugging address and port. Replace the placeholders below.

```sh
adb pair TV_ADDRESS:PAIRING_PORT
adb connect TV_ADDRESS:DEBUG_PORT
adb devices
adb -s TV_ADDRESS:DEBUG_PORT install -r MirrorDeck-1.2.0-beta.2-android-tv-universal.apk
adb disconnect TV_ADDRESS:DEBUG_PORT
```

Turn debugging off afterwards. If your desktop version can send APKs to an already authorized TV session, select this same verified APK and confirm the install on the TV. That route is untested.

## First cast

- Put both devices on one trusted LAN. TV Ethernet and phone Wi-Fi can work together if the router allows multicast between them. Avoid guest isolation.
- Open **Home**, enable **AirPlay** and look for the advertised name under **Screen Mirroring** on iPhone, iPad or Mac. Approve the sender on the TV (or directly from the **Companion Remote** site). For a picture, leave **Audio-Only** off.
- **Viewer controls are in Companion (`http://<TV_LAN_IP>:8766`):** Open the Companion URL or scan the TV Home QR code from your phone, tablet, or laptop. Use **Fit UI** mode for a full-screen TV remote (`Fit`/`Fill`/`Stretch`/`1:1`, `Rotate`, `Zoom`, `VR Left/Right/2D`, `Mute`, `Screenshot`, `Record MP4`, `Clean Feed`, `Stats`). PIN is optional (**OFF** by default on home Wi-Fi; toggleable anytime in Settings).
- **Zero-Developer-Options Cast (PC / Samsung DeX / Meta Quest Browser):** Ensure **PC Browser Cast** is ON (default), open `https://<TV_LAN_IP>:8765` in Chrome, Edge, Samsung Internet (DeX), or Meta Quest Browser, and share screen + audio, camera, or a local video file. (Note: On Meta Quest you can also cast to your TV's built-in Chromecast; Android 14 blocks third-party apps from receiving Wi-Fi Direct Miracast Smart View without system firmware keys.)
- **Full Device / DeX Virtual Desktop / VR Mirroring (ADB Wireless):** Pair once via QR or 6-digit code in **Android & VR** (or Companion **Android/VR** tab), then tap **Mirror Phone**, **DeX Desktop** (`1920x1080` virtual desktop), or **Mirror VR**.

## Frequently asked questions

**Which permissions do I need?** The receiver needs local network access. If Android asks for notifications, allow them to see the running service. AirPlay does not require camera permission or USB debugging. Keep boot autostart off until you have checked receiver behavior.

**The TV disappears after standby.** Try **Home → Start / Refresh** first. Check the current network in **Fix Connection**. If the TV limits background activity, **TV Battery Settings** opens the system settings when supported. Review the setting for Mirror Deck alone and restore its previous value if it makes no difference.

**My iPhone can't see the TV.** Confirm both devices are on the same home network without guest isolation. Try **Fix Connection → Switch to Built-in mDNS** and retry discovery. Switch back to Auto NSD if needed.

**How do I use the Companion Remote & WebCast without a PIN?** Both Companion (`:8766`) and Instant WebCast (`:8765`) have PIN **OFF** by default for trusted home Wi-Fi and persist tokens cleanly in `localStorage` so browser refreshes don't glitch. Turn **Companion PIN** or **WebCast PIN** back **ON** in TV Settings or Companion Settings anytime on shared networks.

## Limits and privacy

Use one video sender at a time. Companion on port `8766` uses local HTTP on your LAN (optional PIN; turn off or enable PIN on untrusted networks). PC/DeX/VR WebCast (`8765`) and Direct LAN (`8764`) use local TLS. Updates are opt-in and off by default. Physical Haier Android TV 14 validation for `1.2.0-beta.3` (AirPlay video, DeX/VR casting, MP4 audio, live multi-grid, UVC capture) is pending. Keep diagnostic identifiers, IP addresses and PINs private when [reporting issues](https://github.com/egkrypt/Mirror-Deck/issues).

[v1.2.0-beta.3 notes](releases/v1.2.0-beta.3.md) · [TV hardware checklist](dev/TEST_CHECKLIST_ANDROID_TV.md) · [Third-party notices](../THIRD_PARTY_NOTICES_ANDROID.md)
