# Mirror Deck 1.1.0-beta.1: Master Build Prompt for Codex

Save this file in the repo as `docs/Codex-1.1-PROMPT.md`, then tell Codex:

"Read docs/Codex-1.1-PROMPT.md and execute it phase by phase."

---

## 0. How to work

- Read the whole codebase before changing anything. Do Phase 0 first.
- Work on a branch named `release/1.1.0-beta`. One commit (or a few) per phase, with clear messages.
- Never break 1.0 features: AirPlay receiving, Android (USB and Wi-Fi, view-only or control), HDMI capture, remembered devices, history, settings.
- Keep the product promise: **free, secure, minimalist, no accounts, no telemetry, no ads**.
- Ask me a question only if you are truly blocked. Otherwise pick the most reasonable option, write it in `docs/DECISIONS.md`, and continue.
- Do NOT push, tag, publish a release, delete anything outside the repo, change the license, or add a paid dependency without asking me first.
- Keep a `CHANGELOG.md` entry for everything user-visible.

## 1. Context

Mirror Deck is a Windows app (.NET 10, version 1.0.0) that shares device screens to a PC. It currently supports AirPlay receiving (iPhone, iPad, Mac), Android over USB data cable or Wi-Fi pairing (view-only or control with mouse and keyboard), and HDMI capture with a USB capture card. Samsung Smart View shows as unavailable on Windows. The UI is dark with a purple accent: a left sidebar (Devices, History, Settings), a Devices page with cards, a remembered-devices list, a "Connection guide" button, and a bottom-left status line ("Local network · Balanced · 1080p · 60 fps").

Releases on GitHub contain three files: an installer (Setup), a program ZIP, and a source ZIP.

Goals for 1.1.0-beta.1:

1. New feature **VR Deck** (casting VR headsets to the PC; Meta Quest officially supported).
2. UI redesign, implemented in code.
3. Windows **and** Linux support.
4. More headsets (experimental where unverified).
5. A complete GitHub pre-release with all assets.

## 2. Stack decision (already made; do not reopen without evidence)

**Keep C# / .NET 10. Move the UI to Avalonia UI (MIT). Do not rewrite in Rust.**

Why:

- 1.0 just shipped and works. A full Rust rewrite (AirPlay receiver, Android handling, capture, settings, installer) would stall every goal above.
- Tauri uses the system web view. On Linux that is WebKitGTK, which is inconsistent for low-latency video and hardware decoding. egui makes a polished, accessible, "intuitive" UI much harder than Avalonia.
- Avalonia runs the same C# code on Windows and Linux (X11 and Wayland), looks like a modern dark Fluent app, and supports themes, styles and compiled bindings.
- Rust can still be used later for one isolated native helper if profiling proves it is needed. Not in this release.

Record this in `docs/DECISIONS.md` (short ADR). If Phase 0 finds a real blocker (for example a Windows-only native dependency with no cross-platform alternative), stop and report the blocker with options. Do not silently switch stacks.

### Target solution layout

```
MirrorDeck.sln
src/MirrorDeck.Core            # no UI, no OS-specific APIs; models, services, presets, VR Deck logic
src/MirrorDeck.Platform.Windows
src/MirrorDeck.Platform.Linux
src/MirrorDeck.App             # Avalonia UI, view models, themes, localization-ready strings
tests/MirrorDeck.Core.Tests
tests/MirrorDeck.App.Tests     # view-model tests
```

OS-specific things go behind interfaces in Core and are implemented per platform: `IToolLocator` (adb/scrcpy), `IProcessRunner`, `IDeviceDiscovery`, `ICaptureSource` (HDMI), `IAirPlayHost` (if feasible), `ISettingsStore` (per-OS paths), `IAutoStart`, `IFirewallAdvisor`, `IUpdateService`, `IWindowChrome`.

## 3. Phase 0: Audit and plan (no feature changes yet)

Produce `docs/AUDIT.md` and `docs/PLAN-1.1.md` containing:

- projects, UI framework used today, and how each feature works (AirPlay, Android, HDMI capture, history, settings, installer, update check);
- every Windows-only API or native dependency, and the cross-platform replacement for each;
- every third-party dependency with its license (and whether the license affects ours);
- build and test baseline (does it build, do tests pass);
- risks and the order of work.

Then continue to Phase 1 unless there is a blocker.

## 4. Phase 1: Core refactor and Avalonia port (Windows parity first)

- Extract logic from UI code into `MirrorDeck.Core`. Add unit tests for the extracted logic.
- Port the UI to Avalonia with **feature parity on Windows** before adding anything new.
- Keep the settings file format backward compatible. Migrate old settings and remembered devices automatically.
- Gate: Windows build runs, all 1.0 features work, tests pass.

## 5. Phase 2: Redesign (implement in code)

Design language: keep the identity (dark, calm, purple accent) but make it consistent and calm.

**Design tokens** (one place): colors extracted from the current theme, 8-px spacing grid, 12-px card radius, a small type scale, focus rings, text contrast of at least 4.5:1. Dark by default; follow the system theme only if it is cheap.

**Window chrome:** Windows: dark custom title bar matching the app background (no loud purple bar). Linux: use native decorations (works best on Wayland); do not draw a custom title bar there.

**Components:**

- `DeviceCard`: icon, name, one-line description, **status chip**, one primary action. Same layout for every card.
- `StatusChip`: Ready / Off / Checking (with timeout, then Unavailable plus "Retry") / Unavailable / Error. Never rely on color alone: always icon plus text.
- Unavailable methods (for example Samsung Smart View on Windows) collapse into a single "Not available on this PC" section with a "Why?" link. They must not take a prime card slot.
- One shared "Connection details" panel (drawer) instead of an expander on every card.
- `RememberedDeviceRow`: device-type icon, online devices first, relative last-connected time ("2 days ago", full date on hover), one main button labeled **Reconnect** (not "Switch"), and a "⋯" overflow menu holding Rename and Remove.
- `PerformanceFlyout`: the bottom-left status line becomes clickable and opens a quick preset menu (Low latency, Balanced, Quality, Custom). The same preset model is shared by AirPlay, Android and VR Deck.
- `SetupWizard`: a reusable multi-step component (used by VR Deck and the Connection guide).

**Devices page layout:** two groups: **Receive wirelessly** (AirPlay, Smart View when available) and **Connect a device** (Android, VR Deck, HDMI capture). Move "AirPlay audio" into the AirPlay card details or Settings.

**Buttons and text:** one primary action per card, and it is the only filled purple button on that card; all other actions are outlined or text buttons. Status text is small and shown in the chip, never as bold heading-style text.

**Empty state:** when no devices are remembered, show a "Start here" card that points to the Connection guide and the most relevant connection method.

**Later (do not block this release):** light theme, right-to-left layout and Arabic translation. Keep every user-visible string in resource files so these can be added without code changes.

**Sidebar:** Devices, VR Deck (with a "Beta" tag), History, Settings. **Settings:** Performance, Network, Receiver name, Updates (with an opt-in beta channel), Advanced (tool paths), About and licenses.

**Quality bar:** full keyboard navigation, screen-reader names on all controls, high-DPI correct, window remembers size and position, no layout jumps when status changes, and content scrolls instead of being clipped at the bottom or at small window sizes (set a sensible minimum window size).

## 6. Phase 3: VR Deck

### 6.1 User experience

One main screen. The goal is: **open, see the headset, click Start Cast.**

- Headset card: name, model, connection (USB or Wi-Fi, auto-detected), battery if available.
- Big **Start Cast** button.
- View: Left eye / Right eye / Both.
- Preset chips: Low latency / Balanced (default) / Quality / Custom.
- **Streaming mode** toggle: clean borderless 16:9 window titled "VR Deck – Cast" so it is easy to pick in Discord's "Share Your Screen → Window". There is no official Discord API to start sharing automatically, so show a short "Share on Discord" guide only. Do not promise automation.
- Live readout: FPS and the configured bitrate; show latency only if it can be measured honestly.
- "Go wireless" button (see 6.3) and "Fix connection" button (restart adb, re-check device, reconnect).

### 6.2 First-run wizard (Quest)

1. Enable Developer Mode (Meta Horizon phone app; developer account needed). Short, clear steps and room for screenshots.
2. Plug in the headset by USB, put it on, tap **Allow USB debugging**. The app detects the device and shows a live "waiting / unauthorized / ready" state.
3. Optional: **Go wireless** (`adb tcpip 5555`, then `adb connect <ip>:5555`). Remember the headset for next time and reconnect automatically.
4. Test cast, with a "No picture?" checklist: headset must be worn or its proximity sensor covered (see 6.5), try another USB cable or port, close other apps using adb.

### 6.3 Cast engine

- `ICastEngine` with `ScrcpyCastEngine`. Build arguments with an argument list (never string concatenation). Pin a tested scrcpy version and verify flags against `scrcpy --help` at startup.
- Use scrcpy's window options for streaming mode: `--window-title`, `--window-borderless`, `--always-on-top`. This is cross-platform and needs no OS window hacks.
- Map settings to flags: resolution limit (`-m`), FPS (`--max-fps`), bitrate (`-b`), codec (`--video-codec`), buffer (`--video-buffer`), crop (`--crop`), audio on/off, and `--no-control` by default for VR (mirror-only).
- Parse stderr and exit codes into friendly messages (unauthorized, offline, no device, device busy). Restart on failure with backoff. Stop cleanly and always restore any device state the app changed.
- **Auto mode:** lower bitrate or FPS when the stream stutters on Wi-Fi; show a tip ("use 5 GHz Wi-Fi", "connect the PC by Ethernet").
- Screenshots and recording using scrcpy's recording support.

### 6.4 Headset profiles (data-driven)

Each headset is one embedded JSON profile (id, display name, vendor, transport, support level, default crop per eye, default preset, wizard steps, known issues). Adding a headset must need a new profile plus tests, not new code.

| Headset | Transport | Support level | Notes |
|---|---|---|---|
| Meta Quest 2, 3, 3S, Pro | ADB + scrcpy (USB or Wi-Fi) | **Official** | Crop values differ per model. Calibrate on real devices; keep them in the profile, never hardcoded. |
| Apple Vision Pro | AirPlay "Mirror My View" to the existing AirPlay receiver (up to 1080p, same Wi-Fi) | Experimental | Mostly a labeled entry plus a guide. Protected video shows black. Test with the current receiver. |
| Pico 4, Pico 4 Ultra | ADB + scrcpy | Experimental | Verify on a real device. Pico also has its own cast tools. |
| HTC Vive Focus 3, Focus Vision, XR Elite | ADB + scrcpy | Experimental | Windows only: add a guide for HTC's Miracast route (Windows "Projecting to this PC" feature). Do not build a Miracast receiver. |
| Generic Android headset | ADB + scrcpy | Experimental | User chooses crop and preset manually. |

Official vs Experimental is shown clearly in the UI. Experimental profiles show a "Tell us if it works" link that opens a prefilled GitHub issue (`.github/ISSUE_TEMPLATE/headset-report.yml`: model, firmware, connection type, result).

### 6.5 Quest specifics (verify on a real headset)

- The headset must be worn or its proximity sensor covered, or the stream stays black. Offer an optional "Keep headset awake while casting" toggle. If implemented with the proximity broadcast commands, it must be clearly labeled as temporary, restore the original state on stop and on crash/exit, and be off by default. Verify the exact commands against the current Horizon OS before shipping.
- Meta's documented wired mirroring has no audio; scrcpy audio on Quest is unverified. Test it. If it does not work, hide the audio option for Quest and note it under known issues.
- Mirror-only by default. The app must never debloat, disable packages or change system settings on a headset.

### 6.6 Tool management

- Do NOT bundle adb/scrcpy inside the installer. On first use, offer to download the pinned official scrcpy release (which includes adb on Windows) from GitHub, verify its **SHA-256** against a pinned value, and store it in the per-user data folder.
- Always allow "use my own adb/scrcpy path" (Settings → Advanced) and an offline instructions page.
- On Linux, prefer system-installed tools if found, otherwise offer the same verified download.
- Ship `THIRD-PARTY-NOTICES.md` with licenses for every dependency.

## 7. Phase 4: Linux support

- Targets: Ubuntu 24.04 LTS and latest Fedora, x64, X11 and Wayland.
- **Android and VR Deck:** same engine (adb + scrcpy). Add udev rules for USB access. Quest's USB vendor ID is believed to be `2833`: verify, then offer a "Fix USB permissions" button that installs the rule through `pkexec` after explaining what it does.
- **HDMI capture:** implement through V4L2 (choose the smallest dependency: ffmpeg or GStreamer). If it cannot be done reliably in this release, hide the card on Linux with "Not available yet" and list it under known issues. Do not block the release.
- **AirPlay receiving:** requires mDNS (Avahi) and open firewall ports. Provide a `IFirewallAdvisor` that shows the needed ports and commands for `ufw` and `firewalld`. Never change firewall rules without explicit consent. If a clean cross-platform receiver is not feasible in this release, mark AirPlay as "Not available on Linux yet".
- Show a per-OS capability matrix in the UI (cards unavailable on this OS go into the "Not available on this PC" section with a clear reason).
- Settings and data in `~/.config/MirrorDeck` and `~/.local/share/MirrorDeck`; add a desktop entry, icons, and optional autostart.
- Gate: app launches, Android and VR Deck work on both OSes, nothing crashes on missing tools or missing permissions (it explains the problem instead).

## 8. Phase 5: Release 1.1.0-beta.1

**Versioning:** tag `v1.1.0-beta.1`. AssemblyVersion/file version `1.1.0.0`; InformationalVersion `1.1.0-beta.1`. The installer version stays numeric (`1.1.0.0`) while displaying the beta text.

**Release assets (same as 1.0, plus Linux and checksums):**

- `MirrorDeck-1.1.0-beta.1-Setup.exe` (Windows installer; upgrades 1.0.0 in place and keeps settings and remembered devices)
- `MirrorDeck-1.1.0-beta.1-win-x64.zip` (Windows program ZIP)
- `MirrorDeck-1.1.0-beta.1-source.zip` (created with `git archive` from the tag)
- `MirrorDeck-1.1.0-beta.1-linux-x64.AppImage`
- `MirrorDeck-1.1.0-beta.1-linux-x64.tar.gz`
- `mirrordeck_1.1.0~beta.1_amd64.deb` (if feasible)
- `SHA256SUMS.txt` covering every file above

Use self-contained publishing so users do not need the .NET runtime. Avoid trimming unless the result is tested.

**CI (GitHub Actions):** matrix on `windows-latest` and `ubuntu-latest`: restore, build, test, publish, package, checksums, upload to a **draft** pre-release. Build releases in CI, not on a developer PC. Add artifact attestations. Add code signing steps that run only if signing secrets exist (SignPath Foundation for open source is the preferred free route).

**Updates:** in-app update check against the GitHub Releases API. The stable channel ignores pre-releases; the beta channel is opt-in. Never install silently. Verify SHA-256 before running an installer. On Linux, just notify and open the release page.

**Release notes** (`docs/RELEASE-NOTES-1.1.0-beta.1.md`): what's new, supported headsets (official vs experimental), Linux status per feature, known issues (audio, Discord, any hidden Linux cards), upgrade notes, how to report problems, checksum and VirusTotal info.

Create the GitHub release as a **draft marked "Set as a pre-release"** and stop there. I will publish it myself.

## 9. Security and privacy rules (apply everywhere)

- No telemetry, accounts or ads. All video stays local. Say so in `PRIVACY.md`.
- Add `SECURITY.md` (how to report vulnerabilities) and a clear `LICENSE`.
- Request admin rights only when truly needed.
- Verify every download by checksum. No secrets in the repo.
- Build external process calls safely (argument lists, no shell string building).

## 10. Testing and definition of done

- Unit tests for Core (presets, profile loading, argument building, error mapping, settings migration) using a **fake adb/scrcpy** so VR Deck logic is tested without hardware.
- CI green on Windows and Linux.
- Manual test matrix (record results in `docs/TEST-REPORT-1.1.md`): upgrade from 1.0.0; AirPlay unchanged on Windows; Android USB and Wi-Fi; HDMI capture; Quest USB; Quest Wi-Fi and reconnect after reboot; Discord sharing of the cast window; first-run wizard with no tools installed; missing-permission handling on Linux.
- Done = all phases complete, docs written, draft pre-release prepared with every asset and checksums, and a final summary from you listing what works, what is experimental, what is hidden on Linux, and anything you could not verify without real hardware.

## 11. Things to verify rather than assume

Quest crop values per model, the proximity-sensor commands on the current Horizon OS, scrcpy audio on Quest, the Quest USB vendor ID for udev, the Vision Pro AirPlay path with the current receiver, and Pico and Vive behavior via scrcpy. When something cannot be verified without hardware, mark it Experimental and say so in the release notes.

After doing all that make sure to leave notes of what you did and what you need to do in full details so others know what should be done and when ever i told you to do something look in the files to see what you want and what was developed not by you!

then after finishing everything and polishing and testing with me then release on github.
