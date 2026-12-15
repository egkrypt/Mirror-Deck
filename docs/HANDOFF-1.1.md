# Mirror Deck 1.1.0-beta.1 handoff

**Current state on 15 December 2026** — Windows developer preview built and exercised locally. Linux x64 cross-published. The owner still needs to try the app. No push, tag, GitHub draft or publication has been performed for 1.1. The old release is preserved.

Read [the requested scope](Codex-1.1-PROMPT.md), [decisions](DECISIONS.md), [audit](AUDIT.md), [verification matrix](TEST-REPORT-1.1.md), [release notes](RELEASE-NOTES-1.1.0-beta.1.md) and the current source. Inspect `git status -sb` and `git log -8 --oneline` before editing. Continue on `release/1.1.0-beta`. Preserve changes made by others.

## What came from earlier work

- bd58690 was the clean starting point. The published Windows baseline is 1.0.0-beta.1. The native receiver, existing WPF windows, AirPlay/UxPlay, Miracast, FFmpeg, playback, WASAPI controls, capture, trust protection, original Android path, tray, settings and test media predate this port.
- Historical records are in the original root HANDOFF.md below its current pointer, docs/history/MirrorDeck-Next-Steps.txt and docs/TESTING.md. They can refer to earlier paths and release procedures.
- The prior working version and experimental outputs are preserved under ignored `artifacts/archive-1.0`. The old release package set is under `release-bb13058338b14475a09e9f9562b7d7d6/files` there. `bd58690-source.zip` is a snapshot of the tracked tree. Keep the full former release source archive for third-party sources.

## Work on this branch

| Phase | Changes |
|---|---|
| 0 · c7a1c6f | Saved the brief, audited Windows and native boundaries and recorded the plan and baseline |
| 1 · d427459 | .NET 10 solution, portable Core, platform projects and tests. Moved old WPF application to MirrorDeck.Receiver. Avalonia app launches a Windows host, waits and reloads settings |
| 2 · 9abb179 | Devices, shared drawer, themes, performance menu, remembered actions, history and settings |
| 3 · 445716e | VR Deck and Android, profile data, scrcpy and adb process boundaries, pairing and recovery, shared wizard, custom Windows title bar |
| 4 · c11746c | Linux native decorations, XDG paths, tool discovery and checked install, autostart, optional narrowly scoped Quest rule, unavailable states |
| 5 · latest local commits | Manual update channel and verified setup download, version and runtime pins, packaging scripts, draft automation, notices, test and release documentation. Additional title bar polish, theme-aware Windows receiver, safer target retention, preset retention and regression coverage |

## Where to work

- `src/MirrorDeck.App` holds Avalonia desktop code. Start with Shell.cs and ShellModel.cs. WindowChrome.cs owns the Windows title row and uses the square crop of the existing logo sheet. Design.cs and Strings.json hold theme and copy. Devices.cs, Preferences.cs, UpdatePanel.cs, Casting.cs and Sessions.cs own the respective workflows. Linux leaves decorations to the OS.
- `src/MirrorDeck.Core` owns data models, compatible settings, session history, headset profiles, validated arguments, discovery, process execution, adaptation and release selection. USB or TLS endpoint identifiers are hashed for display records. Approval still comes from the device. USB and wireless identifiers may differ.
- `src/MirrorDeck.Platform.Windows` retains DPAPI trust, network checks and original Windows tool integration. `src/MirrorDeck.Platform.Linux` has XDG preferences, local labels, signals, optional desktop autostart and the permission helper. Platform checks share interfaces where implemented. Some shell behavior still branches on platform.
- `src/MirrorDeck.Receiver` remains WPF. It owns advanced receiver options, audio, tray, approval, player, compatible Smart View and HDMI. New code hides the desktop while it runs. Close the receiver to return. Engine, Interop, Native and Miracast stay Windows-specific. This is a staged port. Full replacement of every WPF dialog and live feature parity remain open.
- No local application settings are part of the repository. Development SDK, dependencies and caches live in `.dotnet` and `.deps`. Builds, temp, logs, fixtures and historical output live in `artifacts`. Preserve `phase0`, `replay-fixtures`, `engine`, `upstream` and `native-x64` there. They support the local suite and source inspection. Avoid broad cleanup. User data at runtime follows per-user Windows or XDG paths in [privacy](../PRIVACY.md).

## Reproduce locally

Use PowerShell 7 from this checkout on the prepared D drive. Close the preview before replacing its files.

```powershell
. ./scripts/dev-env.ps1
dotnet build MirrorDeck.sln -c Release
$env:MD_SCRCPY_TEST = (Resolve-Path .deps/scrcpy-win64-v5.1/scrcpy.exe).Path
./scripts/run-all-tests.ps1
dotnet list MirrorDeck.sln package --vulnerable --include-transitive
dotnet publish src/MirrorDeck.App -c Release -r linux-x64 --self-contained true -o artifacts/1.1/linux-preview
```

The scrcpy test variable is optional for a new checkout. See [build prerequisites](BUILD.md). The full suite builds and stages `artifacts/1.1/preview/MirrorDeck.App.exe`. Keep the entire preview folder together. For a faster desktop iteration use `./scripts/stage-preview.ps1 -SkipNative` only with a current native build. The old package-portable script is for historical receiver experiments. Distribution uses CI only.

For manual use, close 1.0 including the tray. Back up %LOCALAPPDATA%\MirrorDeck first because both versions read the same settings. Double-click the staged desktop executable. Smoke mode uses a separate test model. It does not grant hardware approval. The Linux publish directory is an unpackaged cross-build and may need executable permissions after transfer.

## Next work in order

1. Test with the owner. Start with the title bar, small window, light and dark, Windows AirPlay and Samsung USB. Follow every row in the [manual matrix](TEST-REPORT-1.1.md). Record evidence and reproduce failures before changes. Verify that settings and trust survive transitions between the shell and receiver. Confirm network listeners only run as intended when opening advanced settings or capture. Inspect real Windows caption, snapping, maximize work area, keyboard, screen reader and scale behavior. Finish moving remaining hardcoded copy, units, errors and legacy strings into resources.
2. Verify Android with two authorized devices, pairing-code Wi-Fi, changed IP addresses, viewer shutdown and recording finalization. Verify the portable controls against actual scrcpy output. Reconnect only recognizes an available matching identifier. It does not silently cast. Investigate persistent, authenticated headset identity for reconnect after reboot. A stored network address alone is insufficient.
3. Validate Quest model aliases, exact per-eye coordinates, USB IDs and firmware on each model before changing profile JSON. Test audio separately. Keep audio hidden and proximity commands absent until verified and safely reversible. Never grant official status on mock results. Test PICO, Vive, Vision Pro and Discord. Legacy headset TCP can be unencrypted and interrupted shutdown can leave it enabled. Use an isolated LAN, return to USB or restart the headset. See [security](../SECURITY.md).
4. Run real Linux sessions. Check display backend, scaling and whether Wayland uses XWayland. Check the optional udev ID against lsusb before consent, user privileges and clean removal. No Linux receiver or HDMI listener is enabled. Avahi, firewall guidance and V4L2 are future work if those methods are added.
5. Review packaging on clean hosted runners after approval. Verify exact installed source versions and license material, especially native Skia, HarfBuzz, AppImage runtime and LGPL source. The Windows tagged source archive adds matching native dependency sources from a pinned previous archive. Recheck those files each time a native dependency changes. If a moving upstream digest or libplist version changes, inspect and repin deliberately. Do not bypass integrity failures.
6. Review publisher signing. No private key is stored here. CI optionally uses WINDOWS_SIGN_PFX and WINDOWS_SIGN_PASSWORD only for a tagged draft run. A SignPath Foundation project still needs enrollment and integration. Without signing, Windows may show an unknown publisher warning. Check a clean install, upgrade, uninstall and opt-in update path on a disposable Windows machine.
7. Before public distribution coordinate the separate website repository. Its installer filter currently recognizes MirrorDeck-Setup-<version>.exe. Add MirrorDeck-<version>-Setup.exe too, preserving older downloads and the intended pre-release policy. No website modification belongs in this checkout.
8. After joint testing and explicit approval, push the reviewed branch and verify the Windows and Linux matrix. Ensure the manual workflow exists on the default branch and the approved commit. Get tag approval, create and push `v1.1.0-beta.1` at that commit, then run the approved manual workflow **on that tag** with draft enabled. Confirm six assets plus SHA256SUMS.txt, provenance, source, signatures, licenses and release notes. Run a final package smoke test. Leave the pre-release as a draft for the owner. No automatic publication.
