# Settings Reference

## General & Display
- **Display name:** Network name advertised by AirPlay and Miracast (1–63 characters, updates live without restart).
- **Theme / Display:** System, Dark, Light, or custom theme selected in [[Customize Overview|Customize-Overview]].
- **Toolbar position:** `Bottom`, `Top`, `Left`, `Right`, `Floating`, or `Hidden`.
- **Closing main window:** Minimize to system tray (default) vs quit app.
- **Fullscreen top hover:** Reveal header/toolbar when pointer reaches top of screen in fullscreen.
- **Keep PC awake:** Prevent Windows sleep & display timeout during active sessions (`SetThreadExecutionState`).
- **Match AirPlay resolution:** Advertise chosen monitor's width/height/refresh rate (clamped to 4K/60).
- **Preferred monitor:** Display on which newly launched AirPlay and Android windows center (unless the device has saved manual placement).
- **Start with Windows / Start minimized:** Optional Windows Run registry entry launching directly to tray.
- **Auto-reconnect known Android devices:** Automatically start mirroring once when a trusted Android serial connects.

## Quality & Performance
- **Low latency (`Performance`):** 720p30 · 6 Mbps · 0 ms video buffer · Bilinear · 150 ms AirPlay audio buffer.
- **Balanced:** 1080p60 · 12 Mbps · 50 ms video buffer · Bicubic · 220 ms audio buffer.
- **Quality (`Presentation`):** 1440p60 · 24 Mbps · 90 ms video buffer · H.265 allowed · Lanczos · 260 ms audio buffer.
- **Ultra:** 4K60 · 40 Mbps · 120 ms video buffer · H.265 allowed · Lanczos · 300 ms audio buffer.
- **Custom:** User-defined bitrate, resolution, FPS, buffer, and H.264/H.265 preference.

## Audio & Clean Feed
- **Audio output device:** Individual Windows WASAPI playback device selector.
- **Clean feed resolution & chroma:** Default Clean Feed window size and Black/Green/Blue chroma key background.

## Access Control (Windows AirPlay)
- **PIN / Verification mode:** `FirstTime`, `EveryTime` (random PIN), or `Password` (fixed DPAPI-encrypted password).
- **Allow-list only:** Only previously trusted devices may connect without rejection.
- Remembered devices can be **Renamed**, **Blocked/Unblocked**, or **Removed** from **Devices**.

## Media, Updates & Logs
- **Screenshots / Recordings folders & Copy screenshot to clipboard**
- **Updates:** Off by default (`AutoCheckUpdates = false`), optional GitHub Releases check, beta opt-in toggle, manual Check Now button.
- **Logs → Open logs folder:** Opens bounded, redacted diagnostic logs (`1 MiB` rotation).
