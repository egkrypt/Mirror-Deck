# Mirroring Android (USB)

Android and VR Deck mirroring use `adb` and `scrcpy 5.1`.

## Setup Checklist
1. On your Android device open **Settings → About phone** and tap **Build number** 7 times.
2. Open **Settings → System → Developer options** and enable **USB debugging**.
   - On some Xiaomi/Redmi/OPPO devices, also enable **USB debugging (Security settings)** if you want PC mouse/keyboard **Control** mode.
3. Plug into a USB port using a data-capable cable.
4. Click **Open** on the Android card in Mirror Deck and tap **Allow** on the device's RSA fingerprint dialog.

## Options on the Android Page
- **Control this device:** Lets you click, scroll, type, and use **Back / Home / Recent** navigation keys.
- **Custom viewer (Beta on Windows):** Embeds the `scrcpy` window inside Mirror Deck's themeable borderless chrome with recording timer, drag & drop files/APKs, and key mapping support.
- **Clean feed mode:** Removes borders/headers for OBS capture (`Mirror Deck Clean Feed – <device>`).
- **Show more:**
  - Audio toggle + routing (**Phone → PC**, **Phone + PC (`--audio-dup`)**, **Microphone (`--audio-source=mic`)** on Android 11+)
  - Initial orientation (`0°`, `90°`, `180°`, `270°`) and per-session quality override
  - Clipboard auto-sync toggle (`--no-clipboard-autosync` when disabled)
  - Turn phone screen off (`--turn-screen-off`) & keep awake while plugged in (`--stay-awake`)
  - Virtual display (`--new-display`) & launch app on start (`--start-app`)
  - [[Camera Mode|Camera-Mode]] (`--video-source=camera`)
