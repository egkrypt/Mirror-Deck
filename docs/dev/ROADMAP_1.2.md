# Mirror Deck → v1.2.0-beta.1 — Master Build Prompt

You are a senior Windows desktop engineer working autonomously in the **Mirror Deck** repository (open-source Windows app that mirrors iPhone/iPad via AirPlay and Android via USB/Wi-Fi). Take the app from its current version to **1.2.0-beta.1**, implement everything below, and keep the repo in a state where any other AI or human can continue at any moment.

## 0. Ground rules (read before touching code)

1. **Save this prompt first.** Save this entire document verbatim as `docs/dev/ROADMAP_1.2.md`, create `HANDOFF.md` at repo root from the template in §18, and commit: `docs: add 1.2 roadmap and handoff log`. If `docs/dev/ROADMAP_1.2.md` already exists, you are not the first agent: follow §19 (Continue procedure) instead.
2. **Inspect before changing.** Read README, build files, project structure, `git log`. Record in HANDOFF.md → "Project facts": language/framework, UI toolkit, how AirPlay is provided (e.g. UxPlay binary/library + version), how Android is provided (e.g. scrcpy/adb + version), build/run/test commands, settings/app-data location. Adapt every instruction to the real stack. Do NOT rewrite the app in another framework.
3. **Branch:** work on `dev/1.2-beta` (create from the default branch). Never force-push, never rewrite default-branch history, never delete tags/releases.
4. **Per-task loop:** implement → build → verify what you can → update HANDOFF.md → commit (conventional messages, e.g. `fix(airplay): ...`) → push the branch. Never keep more than ~1 hour of work uncommitted.
5. **Honest statuses only:** `DONE (verified)`, `DONE (not tested on real device)`, `PARTIAL`, `BLOCKED`, `NOT STARTED`, `SKIPPED (reason)`. Never mark DONE if it doesn't build. If you can't test with a real iPhone/Android, say so and add the case to `docs/dev/TEST_CHECKLIST.md`.
6. **Don't break what works.** Existing features keep working; migrate old settings instead of resetting them.
7. **No guessing.** If unsure how a library flag or Windows API behaves, read its docs/source (including vendored copies). Record sources in HANDOFF.md → "Decisions".
8. **Security & privacy:** no telemetry; no network calls except local discovery/mirroring and an optional, opt-in GitHub update check. Theme/layout/keymap files are data only — never executed. Any system change (firewall rule, service start, network profile) needs explicit user confirmation, shows exactly what changes, elevates (UAC) only for that single action, and is reversible.
9. **Licences:** respect bundled tools' licences (UxPlay GPL-3.0, scrcpy Apache-2.0, etc.). Update third-party notices when adding dependencies. Prefer existing dependencies.
10. **Running low on context/tokens:** stop starting new tasks. Finish or cleanly park the current one, write the exact next step in HANDOFF.md → "Resume here", commit, push.

## 1. Order of work
P1 Critical bugs & device window → P2 Foundations → P3 Tray/taskbar → P4 Fix connection → P5 Viewer tools → P6 Receiver options & security → P7 Customize → P8 Multi-device → P9 Android extras → P10 Camera → P11 AirPlay video → P12 Research-heavy → P13 Features list → P14 Docs & Wiki → P15 Version, changelog, releases.
Do tasks in order; if a dependency forces a different order, log why.

Task IDs (put ALL of them in the HANDOFF.md status table at the start): B1–B3, A1–A5, T1, F1, V1–V5, R1–R9, C1–C6, M1–M3, N1–N7, W1–W2, X1, Z1–Z4, D1–D3.

## 2. P1 — Critical bugs & the device window (top priority)

### B1 — AirPlay toggle "restarts" the app and resurrects the old instance
Now: turning AirPlay on opens a new copy of the program and closes the old one (like a restart); when the user closes the app, the old one comes back.
Required:
- Reproduce first; write repro steps + root cause in HANDOFF.md. Suspects: self-relaunch (possibly elevated) to apply firewall/Bonjour changes; launcher/updater/watchdog; `RegisterApplicationRestart`; receiver child process not tied to the parent; second instance not detecting the first.
- Toggling AirPlay starts/stops the receiver **inside the running instance**. The main process never restarts.
- Single instance: named mutex (or framework equivalent) + IPC; launching the exe again (or from the jump list) forwards arguments to the running instance and focuses it.
- All child processes (UxPlay, adb, scrcpy, ffmpeg…) go into a Windows Job Object with `JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE` → no orphans, nothing relaunches after quit or crash.
- If elevation is truly needed (e.g. a firewall rule), run one elevated helper command that does only that and exits — never relaunch the app elevated.
- Acceptance: toggle AirPlay on/off 10× → exactly one Mirror Deck process throughout (`Get-Process`); after Quit → zero Mirror Deck/UxPlay/adb/scrcpy processes and nothing comes back.

### B2 — Connecting must actually work (the main thing)
- Audit the full connect path: AirPlay discovery + connect, Android USB, Android wireless. Fix anything that blocks discovery or connection.
- "Checking availability…" must never hang: every check has a timeout (≤10 s) and ends in a clear state with a reason and a "Fix connection…" button (→ F1).
- Per-receiver status in UI: Off · Starting · Ready (discoverable as "<name>") · Connected (<device>) · Error (plain-language reason).
- Acceptance: cold start → AirPlay Ready in ~10 s on a normal private network; iPhone sees and connects; Android USB connects; failures show a reason, never an endless spinner.

### B3 — Movable device window with its own header
The window showing the device video currently can't be moved. Build proper chrome:
- **Header bar** (top, ~32 px, themeable): **left** = device icon + device name (+ small badge AirPlay/USB/Wi-Fi, recording dot when recording). **Right** = **Minimize** (—), **Hide** (eye-off icon: hides the window, session keeps running, restore from tray/main window), **Close** (✕: ends this device's connection and closes its window — never quits the app).
- Drag header to move; works across monitors and with Windows Snap (Win+Arrows). Double-click header = maximize/restore. Edge resize keeps aspect ratio (letterbox if needed).
- Header clicks never reach the device in control mode.
- **Fullscreen** (F11, double-click video, or toolbar button): header removed entirely so the video fills the screen (aspect preserved). Esc/F11 exits. In fullscreen, Minimize hides the window and Close ends only that connection — available via shortcuts (Ctrl+M minimize/hide, Ctrl+H hide, Ctrl+W close connection) and an optional auto-hide overlay that appears only when the mouse rests at the top edge, overlays the video, takes no space (setting "Show controls on hover in fullscreen", default ON).
- Remember position, size, monitor and fullscreen state per device.
- Tooltips on all buttons; keyboard accessible; uses theme tokens (A3).
- Acceptance: move, snap, resize, minimize, hide/restore, close-connection and fullscreen all work for both AirPlay and Android windows.

## 3. P2 — Foundations (build once, use everywhere)
- **A1 Session manager:** one `Session` per connected device (id, type, name, state, window, recorder, per-session settings). Window, recording, clean feed and toolbar state hang off the session. Single-device behaviour stays identical.
- **A2 Settings store:** versioned settings file with migration from the old format; global + per-device sections.
- **A3 Theme tokens:** replace hard-coded colors/fonts/radii/spacing with named tokens from the active theme. The Default theme must look exactly like today.
- **A4 Logging:** rotating log file in app data, "Open logs folder" in Settings, no personal data.
- **A5 Hotkey manager:** central shortcut registry, rebindable in Settings.

## 4. P3 — Tray icon & taskbar menu (T1)
Make it clearer and more useful:
- Tray left-click: show/hide main window. Tooltip e.g. "Mirror Deck — AirPlay: Ready · 1 device".
- Right-click menu, grouped with separators, icons and check marks:
  - Disabled header line: "Mirror Deck 1.2 beta — <status>"
  - **Devices:** one submenu per connected device → Show/Hide, Fullscreen, Screenshot, Start/Stop recording, Clean feed window, Disconnect. "No devices connected" when empty.
  - **Receivers:** ✓ AirPlay (with state), ✓ Audio-only AirPlay, ✓ Android wireless.
  - **Tools:** Fix connection…, Open recordings folder, Open screenshots folder.
  - **Appearance:** quick theme switch, quick layout switch.
  - Settings…, Check for updates…, About & Features, Quit Mirror Deck.
- Unusable items are disabled with the reason in the label, e.g. "Record (connect a device first)".
- Taskbar jump list tasks: Toggle AirPlay, Fix connection, Open recordings, Settings — launch the exe with arguments forwarded to the running instance (B1 IPC).
- Main window ✕: setting "Closing main window: minimize to tray (default) / quit", with a one-time notice.

## 5. P4 — Fix connection tool (F1)
"Fix connection" page (reachable from tray, error states and stuck checks). Each check shows ✓/⚠/✕ in plain language, with a "Fix" button only where a safe fix exists:
- Bonjour/mDNS (or the app's discovery mechanism) installed and running.
- Windows Firewall inbound rules for receiver executables/ports on private networks.
- Network profile Public vs Private (open the Windows setting, or switch with consent).
- Active VPN or virtual adapters (Hyper-V, VirtualBox, WSL) that break discovery; which IP/interface is advertised.
- Same-subnet hint; guest Wi-Fi / client isolation hint (not reliably detectable — explain how to recognise it, suggest the phone-hotspot test).
- ADB present, device authorized, USB/wireless debugging state.
- Required ports free / another AirPlay receiver already running.
- "Copy report" → redacted text report for GitHub issues.
Every fix: shows what it changes, asks confirmation, UAC only for that action, undoable.

## 6. P5 — Viewer tools
- **V1 In-window toolbar** (auto-hide, themeable, position from layout): rotate left/right (view only), zoom slider with %, Fit / Fill / 1:1, Always on top, Screenshot, Record, Fullscreen, Clean feed.
- **V2 Screenshots:** PNG to `Pictures\Mirror Deck` (configurable), hotkey, toast with "Open folder", optional copy to clipboard.
- **V3 Recording:** MP4 (H.264 + AAC) with audio, per session, hotkey, red dot in header + tray, elapsed time, folder setting, name `<Device>_YYYY-MM-DD_HH-mm-ss.mp4`. Prefer engine features first (scrcpy `--record`, UxPlay's recording option if the bundled version has it) before writing a muxer. Finalize the file correctly on disconnect or disk-full.
- **V4 Clean feed window** (for OBS): separate borderless window, video only (no UI, cursor or header), chosen resolution, optional chroma background, title "Mirror Deck Clean Feed – <device>". If the repo has a VR Deck streaming mode or similar, share one component instead of duplicating.
- **V5 Quality presets:** Low latency (gaming) / Balanced / Quality (presentation) → mapped to engine flags (bitrate, max fps, buffering).

## 7. P6 — Receiver options & security
- R1 Keep PC awake during sessions (`SetThreadExecutionState`), toggle.
- R2 Audio-only AirPlay receiver toggle, independent of mirroring.
- R3 Advertised receiver resolution/refresh (default: monitor the window is on).
- R4 Receiver name (what the iPhone sees).
- R5 Access control: optional on-screen PIN or fixed password, remembered trusted devices, allow/block list (use UxPlay's PIN/password/registration options if the bundled version supports them — check its docs).
- R6 Audio: choose output device; Android "play on phone and PC" (scrcpy `--audio-dup`) and "phone mic as source" (`--audio-source=mic`) where supported.
- R7 Start with Windows (default off) + start minimized to tray.
- R8 Choose which monitor device windows open on.
- R9 Optional GitHub Releases update check (default off, asks on first run); never downloads without consent.

## 8. P7 — Customize: themes & layouts (C1–C6)
New **Customize** page where people make and share their own themes and layouts without coding.
- **C1 Theme format (JSON):** `schemaVersion`, `name`, `author`, `version`, `base` (dark/light); tokens: colors (background, surface, surfaceAlt, border, text, textMuted, accent, accentText, success, warning, danger, headerBackground, headerText, videoBackground), typography (font family + fallback, base size, weight), shape (corner radius, border width), density (compact/comfortable/spacious), effects (shadow; Mica/Acrylic only where supported, otherwise ignored), device-window header (height, badge on/off, button style), optional local background image (size-limited). Write `docs/schemas/theme.schema.json`.
- **C2 Layout format (JSON):** `schemaVersion`, `name`; main-window sidebar (left/right/hidden, width), device list style (list/cards/grid), section order + visibility (Devices, Receivers, Quick actions, Recent devices), viewer toolbar position (top/bottom/left/right/floating/hidden), device-window header (standard/compact), multi-device grid preset (auto, 1×2, 2×2, focus + strip). Write `docs/schemas/layout.schema.json`.
- **C3 Built-in presets** (read-only, can be duplicated). Themes: Default (exact current look), Light, OLED Black, High Contrast (WCAG AA), Midnight Blue. Layouts: Default, Compact, Streamer, Presenter, Multi-device Grid.
- **C4 Editor:** pick preset → "Duplicate & edit" → live preview of main window + sample device window; color pickers with hex input, sliders, dropdowns; contrast warnings; Undo, Reset, Save, Rename, Delete; separate Theme and Layout tabs.
- **C5 Files & sharing:** stored in the app-data folder under `themes\` and `layouts\` (match the existing folder name); Import/Export `.json`, "Open folder", hot-reload on file change, schema validation with friendly errors; broken file → fall back to Default and show which field is wrong. Data only: no scripts, no remote URLs.
- **C6 Apply everywhere without restart:** main window, device windows, toolbars, tray-opened windows, Fix connection page, dialogs.

## 9. P8 — Multi-device (M1–M3)
- M1 Several devices at once via A1 (Android: multiple adb serials; AirPlay: UxPlay serves one client per instance — investigate multiple instances with distinct names/ports; document findings).
- M2 Grid window with all sessions as tiles (presets from C2) plus optional separate windows.
- M3 Per-session settings (quality, audio, rotation) and per-session recording.

## 10. P9 — Android extras (N1–N7)
N1 Connection history + auto-reconnect to known devices. N2 Wireless pairing for Android 11+ (pairing code) and QR pairing — verify QR works with adb's pairing flow; if not feasible, document why. N3 Drag & drop files (→ `/sdcard/Download`) and APKs (install) with progress/result. N4 Clipboard sync both ways (if missing). N5 Turn phone screen off while mirroring; stay awake while plugged in. N6 Virtual display / start an app on a new display (scrcpy `--new-display`, `--start-app`) where supported. N7 Keyboard-to-touch key mapping in control mode: visual editor to place keys on screen, per-app profiles (JSON), off by default, note that some games forbid it.

## 11. P10 — Camera (W1–W2)
W1 Android camera mode (scrcpy `--video-source=camera`, choose camera/resolution). W2 Virtual camera so the clean feed/camera appears as a webcam in Zoom/Teams/Discord: on Windows 11 evaluate Media Foundation `MFCreateVirtualCamera`; otherwise document the OBS Virtual Camera route using the clean feed. State supported Windows versions clearly.

## 12. P11 — AirPlay video (X1)
Support AirPlay video casting (AirPlay button in YouTube/apps) if the bundled UxPlay supports it (check its HLS/video options/version). Otherwise upgrade only if licence and build allow; else document.

## 13. P12 — Research-heavy (time-boxed spike → `docs/dev/research/<topic>.md`; implement only if feasible and legal)
- Z1 Google Cast receiver: official Cast senders require device authentication — document what open implementations can/can't do.
- Z2 Miracast receiver: evaluate the Windows `Windows.Media.Miracast` (MiracastReceiver) API and the "Wireless Display" optional feature; implement if usable from this app.
- Z3 Secure-window mirroring on rooted Android: opt-in, off by default, rooted only, clear warning; never attempt to defeat DRM (Widevine etc.).
- Z4 PC audio/mic → phone: research only.

## 14. P13 — Features list (D1)
After implementation:
- **README:** intro, screenshot/GIF placeholders, **Features** grouped by category (AirPlay, Android, Viewer, Recording & Streaming, Customize, Tools) with one-line "what it does", Download, Quick start, "Is it safe?" (open source; SmartScreen may warn because unsigned; verify SHA-256 from the release), link to Wiki.
- **FEATURES.md:** table Feature | What it does | How to use | Status (Stable/Beta/Experimental/Planned).
- **In-app:** "What's new in 1.2" dialog on first launch after update + About → Features page.
List only what really works; label beta/experimental honestly.

## 15. P14 — Documentation & GitHub Wiki (D2)
Source of truth: `docs/wiki/` (GitHub-wiki Markdown, links like `[[Page Name]]`), plus `_Sidebar.md`, `_Footer.md`.
- **User:** Home, Installation, Quick Start, Mirroring iPhone/iPad (AirPlay), Mirroring Android (USB), Android Wireless & Pairing, The Device Window (header, fullscreen, shortcuts), Tray & Taskbar Menu, Recording & Screenshots, Streaming with OBS (clean feed, virtual camera), Multiple Devices, Camera Mode, Key Mapping, Settings Reference, Keyboard Shortcuts, Fix Connection & Troubleshooting (every error message + what to do), FAQ, Privacy & Security.
- **Customize:** Customize Overview, Creating a Theme (step-by-step with a full example file), Theme Reference (every token: type, default, example), Creating a Layout (step-by-step), Layout Reference, Sharing Themes & Layouts, Schema Versions & Migration.
- **Development:** Architecture (Mermaid diagram: session manager, receivers, recorder, clean feed, diagnostics, theming), Building from Source, Project Structure, Coding Guidelines, Adding a Theme Token, Adding a Setting, Adding a Receiver/Engine, Testing (manual checklist), Releasing (version bump, changelog, tag, checksums), Contributing & AI Handoff (how HANDOFF.md works), Third-Party Components & Licences.
- **Publish:** add `scripts/publish-wiki.ps1` that clones `https://github.com/<owner>/<repo>.wiki.git`, copies `docs/wiki/*`, commits, pushes. Run it. If cloning fails because the wiki has no pages yet, log in HANDOFF.md → "Needs the user": open the repo's Wiki tab → "Create the first page" → Save, then rerun the script.

## 16. P15 — Version, changelog, releases (D3)
- Bump version to `1.2.0-beta.1` everywhere (project file, manifest/assembly info, installer, About). Follow the repo's existing tag style (e.g. `v1.1.0` vs `1.1`).
- `CHANGELOG.md` (Keep a Changelog): 1.0 (if missing), 1.1, 1.2.0-beta.1 — from git history + this roadmap; Added/Changed/Fixed/Known issues.
- Releases via `gh` (check `gh auth status`; if not authenticated, write notes to `docs/releases/` and put exact commands in HANDOFF.md for the user):
  - **1.1:** if the release exists, edit notes only (`gh release edit`), don't touch assets. If only the tag exists, create the release from it. If no tag exists, find the 1.1 version-bump commit; if unsure, create as **draft** and ask the user to confirm in HANDOFF.md.
  - **1.2.0-beta.1:** merge `dev/1.2-beta` into the default branch following repo convention (PR if that's how it's done), tag, build artifacts, generate `SHA256SUMS.txt`, create as **pre-release** with notes (highlights, full changes, known issues, upgrade notes, checksums, Wiki link). If build or smoke test fails, create as draft and log why.
- Never delete or overwrite existing releases or assets.

## 17. Definition of done
Clean build from a fresh clone with documented steps; B1–B3 acceptance passes; every task has an honest status; README, FEATURES.md, CHANGELOG.md, Wiki and releases updated; no orphan processes after quit; no telemetry. Finish with a final report in chat: feature list with statuses, what needs real-device testing, what needs the user (wiki first page, gh auth, confirmations), release links.

## 18. HANDOFF.md template (update after EVERY task)
```
# Mirror Deck 1.2 — AI Handoff Log
Last updated: <date time> by <agent/model>
Branch: dev/1.2-beta · Last commit: <hash> <message>

## Resume here
- Current task: <ID — name> — <status>
- Exact next step: <file / function / what to do>
- Uncommitted or stashed work: none | <describe + stash name>

## Project facts
- Stack / UI toolkit:
- AirPlay engine (+version):        Android engine (+version):
- Build:            Run:            Tests:
- App data / settings location:

## Task status
| ID | Task | Status | Notes / key files |
|----|------|--------|-------------------|
| B1 | AirPlay toggle restart bug | NOT STARTED | |
| ... every ID from §1 ... |

## Decisions (what, why, source)
## Known issues / bugs found
## Needs the user (hardware tests, manual steps, confirmations)
## Session log (newest first)
### <date> — <agent/model>
- Did:
- Not done / left:
- Verified how:
```

## 19. Continue procedure (for any agent that finds this roadmap already saved)
1. Read this file fully (§0 rules apply), then HANDOFF.md.
2. Check reality, don't trust the log: `git status`, `git branch --show-current`, `git log --oneline -20`, `git stash list`; switch to `dev/1.2-beta` (fetch/pull first).
3. Uncommitted changes: read the diff. If it matches "Current task" and is coherent, finish it; otherwise `git stash push -m "wip-<task>-<date>"` and log it. Never silently discard work.
4. Build. If broken, fixing the build is the first task.
5. Spot-check the last 1–2 tasks marked DONE (code exists, builds, behaves as described); correct statuses if wrong.
6. Add a session-log entry ("Started by <model>, state found: …"), commit.
7. Continue from "Resume here", then the next NOT STARTED/PARTIAL task in §1 order, using the per-task loop.
