# 1.1.0-beta.1 verification

Local Windows x64 run on 15 December 2026. Build evidence applies to this branch. Earlier user reports about 1.0 are useful context only. No actual phone, headset, external capture card, clean Windows installation or Linux desktop was used for these checks.

## Reproducible checks

| Check | Outcome |
|---|---|
| 1.0 baseline before edits | Passed the existing developer suite at bd58690 |
| .NET release build | MirrorDeck.sln built with zero warnings and errors. Windows receiver managed x64 and ARM64 compiled. Only x64 native and desktop preview tested |
| Core tests | Settings migration, ordering, discovery, presets, 11 profiles, model recognition, crop bounds, argument separation, pairing code on stdin, error mapping, fake USB restore and Wi-Fi bitrate reduction with recording guard passed |
| scrcpy | Local Windows scrcpy 5.1 help checked via MD_SCRCPY_TEST. No physical transport test |
| View model | Exclusive receiver access, settings reload, remembered selection and missing target regression passed. No automatic selection of a substitute |
| Updates | Stable, beta, invalid tag and draft selection passed against fixtures. No real future installer download tested |
| Receiver | Existing managed and native tests passed. Fuzz smoke completed 20,000 malformed TXT and 2,000 Annex-B cases without a crash. Loopback recovery restarted the engine and restored AirPlay |
| Window | Existing player checks including pin, restore and header persistence passed. Desktop opened Devices, Settings, History, VR and Android. Smoke activated maximize, restore, minimize and close. Checked light 840 × 540 and dark 1080 × 780 renders. VR preset persistence and Vision Pro transport visibility passed |
| Playback | Local 3840 × 2160 H.264 and HEVC on D3D11VA each presented 240/240 frames in about four seconds. Missing-file and worker-termination failures were deliberate and correctly reported. This does not measure wireless latency or audio quality |
| Self-contained preview | App and receiver smoke, recovery and playback repeated against the staged Windows files. Version 1.1.0.0, product 1.1.0-beta.1, Krypt Technologies. No bundled adb, scrcpy, debug symbols, private keys or user settings matched the inventory filter |
| Smart View | Receiver capability probe returned 1, unavailable on this PC. No successful Miracast connection claimed |
| Linux | Self-contained linux-x64 publish with .NET 10.0.16 succeeded. Linux layout smoke ran on Windows. No Linux execution |
| Static checks | NuGet audit including transitive packages returned no known vulnerable packages for all 12 projects. Gitleaks reported no findings in the new branch commits and staged changes. PowerShell parsing, Bash syntax and actionlint 1.7.12 passed. These checks do not cover native advisories or the behavior of a hosted runner |

See ignored `artifacts/1.1/verified.log`, `solution.log`, `publish-linux.log`, `preview-recovery.txt`, `audit.log`, `Devices.png`, `Small.png` and `VR.png`. The two deliberate playback errors are expected. Do not attach raw output without reviewing for identifiers.

## Owner and hardware matrix

Record OS, app commit, model, firmware, transport, expected and observed result. Avoid PINs, addresses and names. Mark each result individually and retest affected rows after fixes.

| Test | Acceptance | Result |
|---|---|---|
| Title bar | In both themes drag by logo, name and blank space. Double-click to maximize and restore. Test buttons, Alt+F4, taskbar restore, resizing, drawer open, monitor change and saved position | Click simulation passed. Physical interaction pending |
| Accessibility | Keyboard traversal, visible focus, Narrator, high contrast, 125–200% DPI, scroll at minimum size and narrow panels | Pending |
| Windows upgrade | Back up data, install over 1.0.0-beta.1 and 1.0.0 if available. Verify remembered trust, custom settings, history, player placement, autostart, shortcuts and uninstall. Repeat on a fresh Windows account with no SDK | Pending |
| iPad then iPhone | Start AirPlay, approve, play spoken audio for ten minutes, switch outputs, adjust volume and buffer, disconnect, then connect the second device. Watch for frozen frames, stutter, stale approval or a second active session | Pending |
| Samsung | Verify unsupported Smart View explanation. Test USB data cable, authorize, start view-only, opt into control, Back/Home/Recent, keyboard and disconnect. Test Smart View separately on a compatible PC | Pending |
| Android Wi-Fi | Pair using the current code, reject an incorrect code, select the intended device, reconnect, revoke approval, check that control resets after removal | Pending |
| HDMI | Use an actual USB capture device. Try video, audio, resize, cable removal, reconnect, recording and return to Devices | Pending |
| First run with no tools | Verify offline instructions, failed download, invalid hash rejection, verified install, custom paths including spaces, denied USB authorization, missing executables | No-tool page rendered. Actual install and error paths pending |
| Quest 2, 3, 3S, Pro | Per model, USB, developer authorization, detection, battery, both eyes, worn headset, black screen recovery, manual left/right bounds, FPS, screenshot and recording | Pending. No calibrated crops, Quest audio or proximity toggle |
| Quest Wi-Fi | Isolated test LAN only. Verify identity, Wi-Fi cast, adaptive mode, normal USB restore, loss of Wi-Fi, restart device after interrupted session and reconnect by USB | Fake restore and adaptation passed. Hardware pending. No automatic TCP reconnect after reboot |
| Discord | Select the named cast window. Check aspect ratio, borderless mode, always on top, focus and audio separately | Pending |
| Other profiles | Vision Pro through Windows AirPlay. PICO and Vive via USB. Generic Android headset with manually selected model | Pending, all experimental |
| Linux | Ubuntu 24.04 LTS and current Fedora, x64, each on X11 and Wayland. Check all three package formats, system and downloaded tools, missing pkexec, denied permissions, matching USB ID, autostart, USB and Wi-Fi Android and Quest, exit, recording and reopen | Pending. AirPlay, Smart View and HDMI unavailable |
| Release pipeline | Hosted matrix, negative digest checks, signing availability, attestation, exact source and notices, checksums, upgrade, uninstall, verified download and draft inventory | Pending owner approval and CI |

The release is blocked on hardware acceptance, hosted builds and packaging review. Leave unverified headset models experimental.
