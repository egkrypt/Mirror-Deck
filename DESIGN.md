# Mirror Deck desktop design for 1.1

See src/MirrorDeck.App/Design.cs for the Avalonia palette, 8 px spacing, 12 px cards and type sizes. Strings.json holds shell copy. Dark is the default. Light covers the entire shell and sidebar. Keep grouped methods, a single primary action, explicit status text, keyboard focus, scrollable content and the 840 × 540 minimum. Check both themes at desktop and minimum sizes.

Windows uses WindowChrome.cs with a 40 px title row, square 24 px brand, 46 px caption targets and a dedicated drag region. Keep minimize, maximize or restore and close aligned, unboxed and accessible by name. Keep the drag area clear of actions. Windows receiver dialogs keep their system controls. Linux uses native decorations. Validate custom chrome with high contrast, scales above 100%, keyboard and multi-monitor use before release.

## Previous Windows receiver design

# Mirror Deck design

The WPF shell uses Devices, History and Settings. App.xaml holds the shared styles and theme resources. ThemeManager applies the selected palette. Keep keyboard access, high contrast, reduced motion and existing theme choices when extending the interface. The scrcpy viewer runs in its own window.

## First connection

Open **Devices**. Show whether receiving is on, the name to look for on the phone, and one clear action for the selected connection method. Guide a first-time user through the steps on both screens. Let them dismiss the guide and reopen it from Settings.

Keep **Devices**, **History** and **Settings** in the sidebar. Devices shows the live session first, followed by available and remembered devices. Each entry shows its name, type, status and last connection, with rename and forget actions. History is local, clearable and free of screen previews. Explain what forgetting a device does.

| Situation | Message or action |
|---|---|
| No saved devices | Choose AirPlay, Smart View, Android USB or HDMI capture. Only show usable actions. |
| Searching | Show the exact action on the sender, the receiver name, a cancel action and troubleshooting after a timeout. |
| Approval | Identify the request and the protocol. Separate allowing this session from remembering the device. Provide Deny and show a real protocol code where supported. |
| Connected | Identify the active device, transport, audio state and any control or recording session. Keep Disconnect visible. |
| Switching | Clear the previous picture immediately. Show progress until the next device produces its own frame. Never use a stale preview. |
| Private network required | Explain why listening stopped. Offer a network settings link. Never change the network silently. |
| Smart View unavailable | Give the Windows capability result in plain language. Offer Android USB once implemented, or HDMI capture for a phone with video output and the right hardware. |
| Audio unavailable | Identify the failed output, offer a working alternative and indicate where sound is playing. |

## Appearance

Use the supplied overlapping-screen logo concept and the name **Mirror Deck**. Keep a compact mark in the sidebar. Use one WPF theme resource dictionary for colors, strokes, spacing, corner radii, type and control state styles. Reference those resources from all windows and programmatically created controls.

| Role | Value |
|---|---|
| Navigation panel | Matches the active theme panel, white in light mode and `#252332` in dark mode |
| Video overlay | `#1C1A27` |
| Main button, active tab and links | `#5B3FA6` |
| Selected or hovered surface | `#EFEBF8` |
| Page background | `#F7F7F8` |
| Panel | `#FFFFFF` |
| Border | `#E3E3E8` |
| Main text | `#18181B` |
| Secondary text | `#5F6068` |
| Success | `#2E7D5B` |
| Warning | `#A66A00` |
| Error | `#B42318` |

- Use flat colors without gradients or glows. Keep purple below about 10% of the screen. Use white text on dark and accent fills.
- Use Segoe UI or Inter, regular and semibold. Use an 8 px spacing grid with 4 px tight gaps and 6 px corners. Use WPF device-independent units and verify scaling.
- Keep ordinary text at 4.5:1 contrast or better. Amber on white measures about 4.48:1. Use amber for a warning symbol with dark text. Pair every status color with a label. Give small controls a visible focus outline.
- Test keyboard navigation, screen reader labels, high contrast, reduced motion, long device names, high DPI and window sizes from 960 × 600 up. Wrap or scroll gracefully and keep the main action reachable.

## Player

- In view-only mode, a single click on the picture toggles the name header. Preserve double-click fullscreen. Drag the header to move it within the picture, clamp it on resize and restore its position on reconnect.
- In Android control mode, send picture clicks to the phone. Provide a header button and H shortcut, with a way to type H when entering text. Show **PC is controlling this device** and one-click **Disconnect** while control is active.
- For iPhone and iPad, hide input controls and show **Control is not available on iOS**. Treat capture cards as view-only. Label computer audio controls by what they actually change.
- Provide Pin, Fullscreen, Screenshot, Record, Rotate, Mute and Disconnect. Retain Fit/Fill and Stats. Make local recording explicit with a visible indicator and stop action. Enable only implemented actions.
- Restore Pin after switching apps, minimizing, restoring and reconnecting. Explain that other topmost windows, exclusive fullscreen and Windows security prompts can cover the player.
