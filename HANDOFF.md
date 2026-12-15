# Mirror Deck 1.2 — AI Handoff Log
Last updated: 2026-12-15 17:03 Kuwait by Codex
Branch: dev/1.2-beta · Last commit: 0adc0e5 Phase 5, 1.1 beta packaging (before this log)

## Resume here
- Current task: B1 — AirPlay lifecycle and IPC — NOT STARTED
- Exact next step: Reproduce Shell.Receive → WindowsPlatform.OpenAsync on the unchanged 1.1 preview and inspect process ownership.
- Uncommitted or stashed work: none

## Project facts
- Stack / UI toolkit: C# .NET 10.0.404, Avalonia 12.2.1 desktop and Windows WPF receiver, native C++ and FFmpeg 7.1.6. Read [roadmap](docs/dev/ROADMAP_1.2.md) and [1.1 history](docs/HANDOFF-1.1.md). Older root notes preserved under docs/history.
- AirPlay engine (+version): UxPlay 1.74 dcbeb07 linked in MirrorDeck.Native via Engine. Android engine (+version): external scrcpy 5.1 and adb 1.0.41 (Windows reference 37.0.4).
- Build: PowerShell 7, `. ./scripts/dev-env.ps1`, `dotnet build MirrorDeck.sln -c Release`, `./scripts/stage-preview.ps1`. Run: artifacts/1.1/preview/MirrorDeck.App.exe at baseline. Tests: `./scripts/run-all-tests.ps1` plus tests/MirrorDeck.Core.Tests and tests/MirrorDeck.App.Tests via dotnet run.
- App data / settings location: %LOCALAPPDATA%\MirrorDeck\settings.json, Windows DPAPI pairing records. Linux XDG config and data under MirrorDeck. Keep build tools and outputs in .deps, .dotnet and artifacts.

## Task status
| ID | Task | Status | Notes / key files |
|----|------|--------|-------------------|
| B1 | AirPlay lifecycle and IPC | NOT STARTED | |
| B2 | Connection reliability | NOT STARTED | |
| B3 | Device window | NOT STARTED | |
| A1 | Session manager | NOT STARTED | |
| A2 | Settings migration | NOT STARTED | |
| A3 | Theme tokens | NOT STARTED | |
| A4 | Private logs | NOT STARTED | |
| A5 | Shortcut registry | NOT STARTED | |
| T1 | Tray and jump list | NOT STARTED | |
| F1 | Fix connection | NOT STARTED | |
| V1 | Viewer toolbar | NOT STARTED | |
| V2 | Screenshots | NOT STARTED | |
| V3 | Recording | NOT STARTED | |
| V4 | Clean feed | NOT STARTED | |
| V5 | Quality presets | NOT STARTED | |
| R1 | Keep awake | NOT STARTED | |
| R2 | Audio-only AirPlay | NOT STARTED | |
| R3 | Advertised size and refresh | NOT STARTED | |
| R4 | Receiver name | NOT STARTED | |
| R5 | Access control | NOT STARTED | |
| R6 | Audio routing | NOT STARTED | |
| R7 | Startup | NOT STARTED | |
| R8 | Monitor selection | NOT STARTED | |
| R9 | Update consent | NOT STARTED | |
| C1 | Theme schema | NOT STARTED | |
| C2 | Layout schema | NOT STARTED | |
| C3 | Presets | NOT STARTED | |
| C4 | Editor | NOT STARTED | |
| C5 | Import and reload | NOT STARTED | |
| C6 | Live application | NOT STARTED | |
| M1 | Concurrent devices | NOT STARTED | |
| M2 | Grid | NOT STARTED | |
| M3 | Per-session options | NOT STARTED | |
| N1 | History and reconnect | NOT STARTED | |
| N2 | Wireless pairing and QR | NOT STARTED | |
| N3 | Files and APKs | NOT STARTED | |
| N4 | Clipboard | NOT STARTED | |
| N5 | Screen and power | NOT STARTED | |
| N6 | Virtual display | NOT STARTED | |
| N7 | Key mapping | NOT STARTED | |
| W1 | Android camera | NOT STARTED | |
| W2 | Virtual camera | NOT STARTED | |
| X1 | AirPlay video | NOT STARTED | |
| Z1 | Cast research | NOT STARTED | |
| Z2 | Miracast | NOT STARTED | |
| Z3 | Secure screens | NOT STARTED | |
| Z4 | Audio return research | NOT STARTED | |
| D1 | Features | NOT STARTED | |
| D2 | Wiki | NOT STARTED | |
| D3 | Release | NOT STARTED | |

## Decisions (what, why, source)
- The new brief supersedes the previous development branch and authorizes development pushes. Started at origin/main bd58690 then fast-forwarded the new branch to local 0adc0e5 to keep 1.1. Preserve main, old tags and release assets. Existing approval and hardware evidence still matter for release quality.
- Versions checked in .deps/UxPlay/uxplay.cpp, the scrcpy distribution and src project files. Use portable code and preserve Linux.

## Known issues / bugs found
- Owner reports the shell returning after closing AirPlay. Reproduce before editing.
## Needs the user (hardware tests, manual steps, confirmations)
- iPhone, iPad, Android, VR and capture tests are pending. No remote 1.1 tag at start. gh absent from PATH.
## Session log (newest first)
### 2026-12-15 — Codex
- Did: Inspected branch, build files, source structure, 1.1 notes and saved the brief.
- Not done / left: B1 through D3.
- Verified how: clean status, no stashes, git history, ls-remote, version output.
