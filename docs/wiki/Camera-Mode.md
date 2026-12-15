# Camera Mode (Android 12+)

Use your Android phone's high-quality rear or front camera directly over USB or Wi-Fi without showing the phone's home screen or notifications (`scrcpy --video-source=camera`).

## How to Use
1. Connect an **Android 12 or newer** device via USB or Wireless Debugging.
2. Open **Android → Show more** and enable **Camera mode instead of screen (`--video-source=camera`)**.
3. Click **Scan cameras** (`scrcpy --list-cameras`) to populate exact camera IDs and supported resolutions/FPS reported by your phone, or leave **Default** and choose **Camera facing** (**Front**, **Back**, **External**) and **Camera resolution**.
4. Click **Start mirroring**.
- Note: Touch/keyboard device control is disabled automatically in Camera Mode.

## Using Android Camera as a PC Webcam
Combine **Camera mode** with **Clean feed mode** and follow [[Streaming with OBS|Streaming-with-OBS]] to feed your phone camera into Zoom, Microsoft Teams, or Discord via **OBS Virtual Camera**.
