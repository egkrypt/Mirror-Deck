# Key Mapping (Beta)

> **Important warning:** Key mapping is **OFF by default**. Some competitive mobile games prohibit third-party keyboard-to-touch tools and may restrict accounts if detected. Use only in apps/games where allowed.

## Overview
Key Mapping lets you bind PC keyboard keys to normalized screen tap coordinates `(x, y)` inside Android **Control mode** when using **Custom viewer (Windows)**, stored as per-app JSON profiles under `<DataPath>\keymaps\`.

## Creating & Enabling a Profile
1. Open **Android → Key mapping (Beta)**.
2. Click **New profile**, enter a profile name and optional target Android package (e.g. `com.example.app`).
3. Click **Rotate canvas** to match portrait or landscape orientation.
4. Click anywhere on the canvas where the on-screen touch button sits, enter a key (e.g. `W`, `Space`, `J`) and optional label, then click **Place / update key**. (Click an existing key pill to remove it.)
5. Click **Save & apply** and turn on **Enable key mapping during Android control mode**.

## Notes
- Viewer shortcuts (like `F11` fullscreen, `Ctrl+M`, `Ctrl+W`) always take priority over mapped touch keys.
- Modifier combinations (`Ctrl+...`, `Alt+...`, `Shift+...`) pass through untouched; mapped keys trigger when pressed unmodified (`KeyModifiers.None`) while the embedded **Custom viewer** window has keyboard focus.
- On connect, Mirror Deck queries `adb shell wm size` to translate normalized coordinates accurately to your phone's active pixel resolution.
