# Changelog

## 1.2.0-beta.1 (in development)

### Changed

- Remembered AirPlay and Miracast devices keep separate zoom, rotation and Fit, Fill or Stretch choices on Windows. Forgetting the device clears its view preferences. The settings screen warns when a newer version owns the file.
- A single session now owns each cast's window and tracks its connection, audio and recording state. While a cast is starting or stopping, a second request cannot claim its slot.

### Fixed

- AirPlay starts and stops in the Windows desktop without replacing the main window. A second launch forwards the requested action. The receiver reports listening and discovery states.
- Windows tracks app-owned helper processes in a kill-on-close job.

- AirPlay registration callbacks retain their state during late completion. Android device checks have a shared deadline and explain blocked wireless connections. Fix connection opens network and USB guidance.

- Reconnecting a remembered Apple device keeps a running receiver on. The shell and embedded Windows receiver share remembered devices and apply revocations to the engine.

### Added

- Added a 1.2 Wiki source tree covering installation, device guides, customization and development.

- Windows receiver device header with a transport badge, recording indicator, minimize, hide and disconnect. Drag the bar to move, double-click it to maximize or restore, and use Alt+drag for the older floating label behavior. Restore hidden sessions from the desktop. Ctrl+M, Ctrl+H and Ctrl+W affect the player.
- Fullscreen fits the picture and hides the header. The optional top-edge controls overlay the video. Remembered devices store fullscreen and placement.
- Android has optional experimental Windows viewer controls. The default scrcpy window remains available. Device hotkeys while scrcpy owns focus and physical-device behavior still need validation.

## 1.1.0-beta.1 (in development)

- New Avalonia shell with a dedicated Windows receiver for existing AirPlay, Smart View, capture, Android and advanced settings. Existing settings and paired devices remain in place.
- Added grouped device cards, a shared details drawer, theme and receiver preferences, a quick performance menu, history and remembered-device actions.
- Updated the Windows title bar, added the VR Deck setup guide, 11 headset profiles, local capture controls, custom tool paths and Android pairing. Hardware validation is pending.
- Added a Linux x64 preview for Android and VR Deck with native decorations, separate configuration and data, optional user autostart and a consent-based Quest USB rule. Windows-only methods show an explanation.
- The Windows title bar uses the square logo and theme colors. Restore and maximize have distinct icons. Caption controls stay usable over the details drawer. Windows 11 receiver windows also request matching caption colors.
- Device selection waits for the chosen device after disconnect. Changing targets clears Android control. Presets preserve cast options. Vision Pro has a separate AirPlay guide.
- Added manual checks for stable and opt-in beta updates and verified Windows installer downloads. Added self-contained packaging for Windows and Linux x64, draft-only CI and versioned notices. Release verification is pending.

## 1.0.0-beta.1 · December 13, 2026

First public Windows x64 testing build from Krypt Technologies.
- AirPlay, compatible Smart View receivers, Android through scrcpy and HDMI capture.
- Approval prompts, remembered devices, local history, private-network checks and Windows-protected pairing data.
- Resizable mirroring window with Fit, Fill, Stretch, zoom, rotation, screenshots, pinning and local recording.
- One-percent volume steps, AirPlay output selection, balance, mono and adjustable buffering with automatic recovery after underruns.
- Devices, History and Settings with light and dark navigation, a connection guide and keyboard shortcuts.
- Per-user installer and portable archive with .NET 10.0.16. See [test coverage](docs/TESTING.md) for hardware limitations and unverified paths.
