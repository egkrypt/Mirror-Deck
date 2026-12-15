# Recording & Screenshots

## Screenshots (PNG)
- **Shortcut:** `Ctrl+S` (or click **Screenshot** in the AirPlay toolbar or Android card).
- **AirPlay / Miracast:** Captures the decoded frame to `<ScreenshotsFolder>\<Device>_YYYY-MM-DD_HH-mm-ss.png` (default `Pictures\Mirror Deck`), shows an on-screen toast with **Open folder**, and optionally copies the bitmap to your clipboard (**Settings → Media**).
- **Android / VR:** Captures crisp device screenshots via `adb exec-out screencap -p` into your Screenshots folder.

## Video recording (MP4)
- **AirPlay / Miracast:** Native Media Foundation muxer writes video and available audio directly to `<RecordingsFolder>\<Device>_YYYY-MM-DD_HH-mm-ss.mp4` (default `Videos\Mirror Deck`). Header and tray icons display `● REC` with elapsed timer; check audio, duration and playback after disconnect. Disk-full recovery and real-device sync need testing.
- **Android / VR:** Uses `scrcpy --record=<path>` per session. Codecs depend on scrcpy settings and the device. Starting or stopping recording mid-session on Android briefly reconnects only that device's stream while preserving other concurrent devices.
