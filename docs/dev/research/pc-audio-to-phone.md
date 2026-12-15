# PC Audio & Microphone to Android Phone Research Spike (Z4)

## Scope & Verdict

**Status: DONE (research only per Roadmap §13)**

- **PC audio → Android speakers (playback on phone)**: Feasible only via an extra transport/companion app (companion Android `AudioTrack` receiver over `adb reverse` TCP, WebRTC/Snapcast, or Bluetooth A2DP Sink where supported) — NOT built in.
- **PC microphone → Android voice/call microphone input**: Blocked on stock non-rooted Android. Android provides no public API or ADB command for a third-party app to inject virtual microphone frames into the system telephony/recorder HAL (`AudioRecord` / `VOICE_COMMUNICATION`).

## Analysis by Approach

1. **Companion Android App (`adb reverse` + `AudioTrack`)**:
   - Mirror Deck on PC captures WASAPI loopback audio (48 kHz stereo PCM) and streams frames over `adb reverse tcp:PORT tcp:PORT` to a small Android app playing back through `AudioTrack`.
   - Limitations: Only plays through the phone's speaker/media output stream; adds an Android APK install requirement; does **not** feed the phone's microphone input for voice calls or chat apps.

2. **Bluetooth Profiles (A2DP Sink / HFP)**:
   - Windows 10/11 natively supports A2DP **Source** (PC → Bluetooth speakers/headphones) and A2DP **Sink** (receiving audio from a phone), whereas standard Android phones act as A2DP Sources and do not expose an A2DP Sink speaker mode without custom ROM settings.
   - Bidirectional headset calls require acting as an HFP Hands-Free Unit / Audio Gateway with Bluetooth stack coordination outside ADB/AirPlay scope.

3. **USB Audio / Android Open Accessory (AOA)**:
   - Legacy AOA audio routing was deprecated in Android 8.0 (API 26) and removed in newer releases in favor of standard USB Audio Class (`UAC1`/`UAC2`) hardware adapters.
   - Standard Android devices act as a USB **Host** (feeding an external USB DAC) rather than enumerating the PC as a virtual USB microphone gadget unless the kernel USB Gadget (`ConfigFS` UAC2) is unlocked with root privileges.
