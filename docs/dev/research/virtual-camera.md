# Virtual Camera Evaluation & Webcam Integration (W2)

## Summary

Mirror Deck supports using either an **Android phone camera** (via W1 Camera Mode) or **screen mirror** (via AirPlay or Android) as a webcam input for **Zoom**, **Microsoft Teams**, **Discord**, and browsers using **Mirror Deck Clean Feed (V4)** paired with **OBS Virtual Camera**.

Native in-app Media Foundation virtual camera creation (`MFCreateVirtualCamera`) was evaluated and **deferred** for v1.2.0-beta.1 in favor of the OBS Clean Feed workflow, because OBS Virtual Camera works consistently across Windows 10, Windows 11, and Linux without admin-elevated COM server registration.

## Platform & Windows Version Matrix

| Method | Supported OS Versions | Privileges Required | Works with Mirror Deck 1.2? |
| --- | --- | --- | --- |
| **OBS Virtual Camera + Mirror Deck Clean Feed** | Windows 10 (build 19041+), Windows 11 (22000+), Linux (via `v4l2loopback`) | Standard user (after OBS install) | **Yes — Recommended** |
| **`MFCreateVirtualCamera` (Windows Media Foundation)** | Windows 11 (build 22000+) **only** (does not exist on Windows 10) | HKLM COM server registration (`IMFMediaSource` / FrameServer DLL) or MSIX package capability; admin/installer elevation required | Evaluated / Deferred |

## Technical Evaluation: `MFCreateVirtualCamera` vs Clean Feed + OBS

1. **OS Floor Constraint**: `MFCreateVirtualCamera` (declared in `mfvirtualcamera.h`) requires **Windows 11 Build 22000+**, whereas Mirror Deck targets `net10.0-windows10.0.19041.0` (supporting Windows 10 20H1 and up).
2. **FrameServer COM Source Requirement**: `MFCreateVirtualCamera` does not accept a simple in-memory push buffer on its own — Windows Frame Server (`FrameServer.dll`) instantiates an out-of-process COM media source (`IMFActivate` / `IMFMediaSourceEx`) registered system-wide (`CLSID` under `HKEY_LOCAL_MACHINE`) and typically IPC-fed via shared DXGI textures or named shared memory from the desktop app.
3. **Clean Feed Already Exists (`V4`)**: Mirror Deck already outputs a dedicated borderless, telemetry-free window (`Mirror Deck Clean Feed – <device>`) backed by either a secondary D3D11 DXGI swapchain (AirPlay/Miracast) or borderless scrcpy (`CleanFeedOptions`), including chosen aspect/resolution and black/green/blue chroma fill.

## Step-by-Step: Using Mirror Deck as a Webcam (Zoom / Teams / Discord)

1. Start **Android Camera Mode** (or standard Android / AirPlay mirroring) with **Clean feed** enabled.
   - This opens the dedicated `Mirror Deck Clean Feed – <device>` window (1280×720 or custom resolution set in Settings).
2. Open **OBS Studio** (v28+ includes Virtual Camera built in on Windows; Linux requires `v4l2loopback`).
3. Add a **Window Capture** source targeting `[MirrorDeck.*] Mirror Deck Clean Feed – <device>` (set Capture Method to **Windows 10 (1903 and up)** / WGC if black frames appear).
4. Click **Start Virtual Camera** in OBS Controls.
5. In **Zoom**, **Microsoft Teams**, or **Discord** settings → **Video / Camera**, select **OBS Virtual Camera**.
