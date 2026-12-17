# Mirror Deck for Android TV · 1.2.0-beta.3 (Preview)

**Physical Haier TV 14 fixes ready on `dev/1.2-beta`.** Previous signed `v1.2.0-beta.2` remains on [Releases](https://github.com/egkrypt/Mirror-Deck/releases/tag/v1.2.0-beta.2); follow the [Android TV guide](https://github.com/egkrypt/Mirror-Deck/blob/dev/1.2-beta/docs/ANDROID_TV.md) for `1.2.0-beta.3` preview testing.

- **AirPlay Video (`TextureView` + `GopReplayBuffer`):** Separates UxPlay combined `[SPS][PPS][IDR]` packets and retains config + keyframe GOPs until surface attachment so video renders immediately alongside audio.
- **Companion Web Remote (`http://<TV-IP>:8766`):** All viewer controls (`Fit`/`Fill`/`Stretch`/`1:1`, `Rotate`, `Zoom`, `VR Left/Right/2D` eye crop, `Mute`, `Screenshot`, `Record MP4`, `Clean Feed`, `Stats`) now live in the Companion **`Fit UI`** mobile/browser remote with **optional PIN** (`OFF` by default) and `localStorage` session persistence.
- **Instant LAN Cast (`:8765`) & Android / Samsung DeX / VR (`scrcpy`):** Browser WebCast works with optional PIN, real audio, and mobile/VR camera or video file casting with no Developer Options; ADB wireless also launches live Android phone, Samsung DeX Virtual Desktop (`1920x1080`), and 11 VR headset streams end-to-end.

## Related Pages

- [[Home]]
- [[Android Wireless & Pairing|Android-Wireless-and-Pairing]]
- [[Recording & Screenshots|Recording-and-Screenshots]]
- [[Multiple Devices|Multiple-Devices]]
- [[Fix Connection & Troubleshooting|Fix-Connection-and-Troubleshooting]]
- [[Privacy & Security|Privacy-and-Security]]
- [[Third-Party Components & Licences|Third-Party-Components-and-Licences]]
