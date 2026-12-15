# The Device Window

## Header Bar
- Displays device name, transport badge (`AirPlay`, `Android Cast`, `Wi-Fi` / `USB`, hideable via theme `deviceHeader.showBadge`), and active recording dot/timer (`● MM:SS`).
- **Drag** header bar to move; **double-click** to maximize/restore; **click** the video area briefly to toggle the header (`H`); or `Alt+drag` on AirPlay windows to float the header.
- **Standard vs Compact height:** Controlled live by the active [[Layout Reference|Layout-Reference]] (`deviceHeaderStyle: "standard" | "compact"`).

## Auto-Hiding Viewer Toolbar
Move the pointer near the configured toolbar edge (default **Bottom**, customizable in Settings or Layouts) to reveal:
- **Rotate Left / Rotate 90°** (view-only, preserves saved per-device rotation)
- **Zoom slider & +/-/Reset (50%–400%)** (also `Ctrl + Scroll wheel`)
- **Scaling modes:** `Fit` · `Fill` (crop edges) · `Stretch` · `1:1` native pixels
- **Always on top (Pin)**
- **Screenshot (`Ctrl+S`)** — saves lossless PNG with a toast **Open folder** button
- **Record (`Ctrl+Shift+R`)** — records available media to `.mp4`
- **Clean feed** — opens/closes the borderless OBS Clean Feed window
- **Stats (`Ctrl+I`)** — live FPS, codec (H.264 / HEVC), D3D11VA vs CPU decode, dropped frames
- **Volume / Mute / AirPlay audio route** & **Fullscreen (`F11`)**

## Moving and restoring the viewer

Drag the title bar or use Windows Snap. Minimize keeps the window on the taskbar. Hide leaves the connection running. Restore the player from the session controls or tray. Close ends that connection.

Use F11 to enter fullscreen and Esc or F11 to return. Fullscreen removes the header. If enabled, hover at the top edge to reveal controls. See [[Keyboard Shortcuts|Keyboard-Shortcuts]]. The separate scrcpy window uses its own controls. Test focus and mouse input before using the experimental Android wrapper.
