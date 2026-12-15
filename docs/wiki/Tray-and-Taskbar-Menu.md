# Tray & Taskbar Menu

## System Tray Icon
Mirror Deck runs a single tray icon shared across Windows and Linux:
- **Header status line & Tooltip:** Shows `Mirror Deck — AirPlay: Ready · N device(s) · ● REC` without leaking private IP addresses or device names in hover tooltips (always <= 127 characters for Win32).
- **Devices:** When sessions are running, shows **Open session grid** plus a dedicated submenu for **every active session** (Show/Hide, Fullscreen, Screenshot, Record/Stop, Clean feed, Disconnect).
- **Receivers:** Toggle **AirPlay**, **Audio-only AirPlay**, or jump to **Android Wireless**.
- **Tools:** Open **Fix connection**, **Open recordings folder**, or **Open screenshots folder**.
- **Appearance:** Live switch between System/Dark/Light and any preset or custom Theme (`Display`) or Layout (`Layout`) without restarting.

## Choosing a player

Open the device submenu for the cast you want to change. On Windows this includes HDMI capture. After a reconnect, reopen the menu to target the new session. **Disconnect** ends one cast. **Disconnect all** in the session grid ends all current casts.

When scrcpy owns its own window, use its native window controls. Mirror Deck disables unavailable actions. The separate Windows clean feed is for AirPlay and Miracast.

Choose **Check for updates** to contact GitHub once. This leaves your startup check preference unchanged.

## Closing Main Window
- By default (`CloseToTray = true`), clicking the main window **✕** minimizes Mirror Deck to the tray (with a one-time notice drawer). Change to **Quit when main window closes** in **Settings → Closing main window**.

## Windows Taskbar Jump List
Right-click Mirror Deck's Windows taskbar button for instant actions forwarded via single-instance IPC:
- **Toggle AirPlay**
- **Fix connection**
- **Open recordings**
- **Settings**
