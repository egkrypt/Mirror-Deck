# Streaming with OBS & Virtual Camera

## Clean Feed Window
Mirror Deck provides a dedicated **borderless, video-only window** named `Mirror Deck Clean Feed – <device>`:
- **AirPlay / Miracast:** Uses a secondary D3D11 DXGI swapchain (`md_attach_clean_feed`) with zero toolbars, cursor, stats overlays, or device header.
- **Android / VR Deck:** Uses a borderless `scrcpy` window sized to your configured Clean Feed resolution.
- **Settings → Clean feed:** Choose target resolution (`1280×720`, `1920×1080`, etc.) and chroma-key letterbox fill (`Black #000000`, `Green #00FF00`, or `Blue #0000FF`).

## Capturing in OBS Studio
1. Toggle **Clean feed** on the AirPlay player toolbar (or Tray submenu), OR check **Clean feed mode** before starting Android/VR mirroring.
2. In OBS Studio add a **Window Capture** source targeting `[MirrorDeck.*] Mirror Deck Clean Feed – <device>`.
   - On Windows 10/11, choose **Windows 10 (1903 and up)** WGC capture if needed.
3. Optional: add a **Chroma Key** or **Color Key** filter matching green/blue if cropping letterbox bars cleanly in overlays.

## Using as a Webcam (Zoom / Microsoft Teams / Discord)
1. Enable **OBS Studio → Start Virtual Camera** while Clean Feed (screen or [[Camera Mode|Camera-Mode]]) is active.
2. Select **OBS Virtual Camera** as your video input in Zoom, Teams, or Discord.
- *Note:* Direct Windows Media Foundation `MFCreateVirtualCamera` was evaluated in `docs/dev/research/virtual-camera.md` and deferred because it requires Windows 11 22000+ with system COM FrameServer registration, whereas OBS Virtual Camera works across Windows 10, Windows 11, and Linux (`v4l2loopback`).
