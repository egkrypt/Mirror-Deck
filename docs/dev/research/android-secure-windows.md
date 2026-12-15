# Android `FLAG_SECURE` & Protected Window Research Spike (Z3)

## Policy & Recommendation

**Research Status: DONE** · **Implementation: NOT IMPLEMENTED (by policy)**

Mirror Deck **never** attempts to bypass DRM (`Widevine` L1/L3, `PlayReady`, encrypted video streams) or weaken Android security protections. On stock Android 12+ devices, `FLAG_SECURE` windows (banking apps, password managers, DRM video players) legitimately blank out or black-screen during screen capture by design of the Android `SurfaceFlinger` compositor.

## Technical Analysis

1. **Android 12+ `SurfaceControl` Restrictions (`scrcpy` Behavior)**:
   - Prior to Android 12, `SurfaceControl.createDisplay(..., secure: true)` under shell UID (`2000`, ADB) could capture non-DRM `FLAG_SECURE` surfaces on some ROMs.
   - Starting in **Android 12 (API 31)** and tightened further in **Android 13/14/15**, `SurfaceFlinger` rejects `secure: true` display creation from non-system UIDs (`shell`), causing `FLAG_SECURE` windows to render black frames in `scrcpy` and screenshots.

2. **Why Root Modules Are Not Shipped or Recommended in 1.2**:
   - Capturing `FLAG_SECURE` windows on Android 12+ requires system-privileged modifications (e.g., Xposed / LSPosed / Magisk system framework hooks altering `WindowManagerService` or `SurfaceFlinger`).
   - Doing so weakens OS protections meant to guard banking PINs, TOTP authenticators, and password managers from background capture, and creates high false-positive / tamper-detection risks (banking apps refusing to launch, Play Integrity failures).
   - Mirror Deck intentionally does **not** ship root injection payloads, Frida/LSPosed hooks, or system-binary patches.

3. **Recommended User Guidance**:
   - Document clearly in Troubleshooting / FAQ why DRM video and `FLAG_SECURE` banking apps show black screens during Android or AirPlay mirroring, and advise users to view sensitive/protected content directly on the device screen.
