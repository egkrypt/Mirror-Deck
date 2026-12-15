# Windows Miracast (`MiracastReceiver`) Evaluation (Z2)

## Summary

Mirror Deck already integrates `Windows.Media.Miracast.MiracastReceiver` in `src/MirrorDeck.Miracast/MiracastController.cs` (supporting Samsung Smart View and Wi-Fi Direct Miracast reception on compatible Windows hardware).

## Verified Architecture & Findings (`MiracastController.cs`)

1. **Hardware & Conflict Probe (`InspectCapability()`)**:
   - Calls `new MiracastReceiver().GetStatus()` and checks `NetworkInterfaceType.Wireless80211`.
   - Detects conflicts with the Windows built-in **"Wireless Display"** / *"Project to this PC"* optional feature (`MiracastReceiverListeningStatus.Listening` or `DisabledByPolicy`), which holds exclusive OS ownership of Wi-Fi Direct sink advertising.
   - Ethernet-only desktops and virtual Wi-Fi adapters report `MiracastNotSupported` or missing Wi-Fi adapters.

2. **MSIX Package Identity & Runtime Diagnostic (`RunSessionDiagnosticAsync()`)**:
   - Explicitly checks `Package.Current.Id.FullName` vs `APPMODEL_ERROR_NO_PACKAGE` (`0x80073D54`) and tests `MiracastReceiver.CreateSessionAsync(null)` → `StartAsync()`.
   - When the optional Windows "Wireless Display" feature is active or the Wi-Fi driver lacks Wi-Fi Direct Go / Miracast sink support, `StartAsync()` returns a failure status or `ExtendedError`.

3. **Video Frame Delivery (`SharedD3DSurface` + `MediaPlayer`)**:
   - `MiracastController` uses `Windows.Media.Playback.MediaPlayer` (`IsVideoFrameServerEnabled`) copying Direct3D 11 frames to `SharedD3DSurface` (`nint` shared handle) consumed by `MirrorDeck.Native` / `MirrorDeck.Receiver` `PlayerWindow`, preserving custom theming (`C6`), recording (`V3`), and Clean Feed (`V4`) support.

4. **Windows Optional Feature Guidance**:
   - If `InspectCapability()` reports `HasExternalConflict`, users must either pause Windows *Projecting to this PC* in **Settings → System → Projecting to this PC** (switching from *Available everywhere* to *Always Off* while Mirror Deck listens) or keep Mirror Deck's Wireless Display conflict toggle disabled.
   - Real-device Smart View casting on a Miracast-capable Wi-Fi adapter remains listed in [TEST_CHECKLIST.md](../TEST_CHECKLIST.md).
