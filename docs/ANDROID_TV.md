# Mirror Deck for Android TV · 1.2.0-beta.2

**Untested on physical TVs.** This preview targets Android TV 14. The signed APK includes ARM 32-bit and ARM 64-bit. The emulator check uses a separate x86 debug build.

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
- Open **Home**, enable **AirPlay** and look for the advertised name under **Screen Mirroring** on iPhone, iPad or Mac. Approve the sender on the TV. For a picture, leave **Audio-Only** off.
- Use the remote to open **Open Viewer** if needed. Try Fit first, then zoom. Back returns to the app. **Stop All** stops receiving. Use **Fix Connection** to investigate network or discovery failures.
- To try a PC instead, enable **PC Browser Cast**, open the displayed HTTPS address in a browser with WebCodecs and use the TV PIN. Verify the TV's identity before sharing. If certificate trust cannot be established, stop. Never disable browser security. Open the viewer on the TV and choose a non-sensitive window to share.

## Frequently asked questions

**Which permissions do I need?** The receiver needs local network access. If Android asks for notifications, allow them to see the running service. AirPlay does not require camera permission or USB debugging. Keep boot autostart off until you have checked receiver behavior.

**The TV disappears after standby.** Try **Home → Start / Refresh** first. Check the current network in **Fix Connection**. If the TV limits background activity, **TV Battery Settings** opens the system settings when supported. Review the setting for Mirror Deck alone and restore its previous value if it makes no difference.

**My iPhone can't see the TV.** Confirm both devices are on the same home network without guest isolation. Try **Fix Connection → Switch to Built-in mDNS** and retry discovery. Switch back to Auto NSD if needed.

**How do I try the optional remote?** Only on a trusted private LAN, select **Home → Companion**. Open the address shown on the TV from your phone, enter the six-digit pairing PIN and choose **Connect**. Turn Companion off when finished. Do not use this feature if anyone on the network might intercept or change the traffic.

## Limits and privacy

Use one sender at a time. PC video and AirPlay share a decoder. This beta has no working phone or headset stream launch, live multi-device tiles or USB capture path. QR and grid controls are previews. Screenshots and MP4 video need device testing. Do not rely on recorded audio, protected video or 4K60.

Companion on port 8766 uses unencrypted HTTP even with a PIN. Leave it disabled on shared networks. PC casting uses HTTPS/WSS on 8765 and a compatible direct sender can use TLS on 8764. Do not forward ports. Updates are opt-in. Keep diagnostic identifiers, IP addresses and PINs private when [reporting issues](https://github.com/egkrypt/Mirror-Deck/issues).

[Release](https://github.com/egkrypt/Mirror-Deck/releases/tag/v1.2.0-beta.2) · [TV hardware checklist](dev/TEST_CHECKLIST_ANDROID_TV.md) · [Third-party notices](../THIRD_PARTY_NOTICES_ANDROID.md)
