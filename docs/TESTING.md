# Beta 1 test report · December 13, 2026

## Passed on the development PC

- .NET 10 Release builds for x64 and ARM64. Native engine and release artifacts target x64 only.
- Managed settings, protected device records, profile policy, diagnostics redaction, protocol framing and local history. Native private key storage and migration used throwaway keys.
- Synthetic stereo gain, mono and balance, burst buffering and underrun recovery, output enumeration, loopback AirPlay startup, discovery tests and parser smoke tests with 22,000 malformed inputs.
- Recorded H.264 replay, rotation, software fallback, PNG and video-only MP4. Two short isolated 4K60 clips using D3D11VA presented 240/240 frames each for H.264 and HEVC. These are file playback results.
- WPF startup, crash recovery, light and dark sidebars, 960 × 600 and wider layouts, pin restore, name visibility, zoom limits, Fit/Fill/Stretch switching and percentage volume events. The corner-grip test resized the actual child video surface from 946 × 586 to 726 × 511 and kept the chosen size across a simulated orientation change.
- The Windows x64 installer and portable ZIP both started using the bundled .NET runtime on the development PC. Engine crash recovery passed in each copy. The installer registered Krypt Technologies, added a Start menu shortcut and removed the installed folder, shortcut and uninstall entry on uninstall. This PC already had a development toolchain.
- The verified x64 scrcpy download and device enumeration ran with no Android device attached.

## Still untested or unsupported

| Area | What to try | Status |
|---|---|---|
| iPad | Play five minutes of local speech or music at 220 and 350 ms. Try both endpoints, mute, low volume, balance and mono. Check lip sync. | Earlier sessions had underruns. Live improvement unverified. Dual speakers depend on iPadOS. |
| iPhone | Connect fresh and after the iPad. Dismiss Control Center, play a local clip for 90 seconds, rotate, pause, resume and reconnect. | Earlier trace reached decode then pause and inactivity timeout. Original failure unresolved. |
| Samsung Smart View | Approve, decline, reconnect and switch from iPad. Check for a stale picture or sound. | Development PC reports no compatible Wi-Fi adapter. Needs a Miracast receiver PC. |
| Samsung USB and Wi-Fi | Test a data cable, debugging approval, view-only, control, gestures, typing, navigation, recording, pairing and unplugging. | Needs real hardware. |
| HDMI | Select capture video and audio, unplug, reconnect and measure delay. | Needs a USB capture card and compatible adapter. iOS remote control is unsupported. |
| Window | Drag an edge and the corner while playing. Try narrow portrait, multiple monitors, DPI scaling, keyboard navigation, fullscreen and other topmost windows. | Automated geometry checks only. Live interaction and accessibility review pending. |
| Security | Denial and timeout on real senders, network transitions, listener shutdown, actual firewall rollback and packet inspection. | No independent security review. See [remaining risks](../SECURITY.md). |
| Deployment | Clean Windows 10 and Windows 11 without preinstalled .NET, non-English paths, upgrades and uninstall. | No clean PC or VM available. Native ARM64, trusted signing and SmartScreen reputation remain open. |

For a useful [bug report](https://github.com/egkrypt/Mirror-Deck/issues/new), include Windows version, phone model and OS, connection method, steps and expected versus actual behavior. For audio include buffer and output type. Do not post names, PINs, raw logs, addresses or personal screen content.
