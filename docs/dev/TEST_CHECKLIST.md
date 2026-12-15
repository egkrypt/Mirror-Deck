# 1.2 validation

Record the exact revision, platform, source model, connection type and observed result. Keep keys, IP addresses, account names, raw traces and screen content private. The [1.1 matrix](../TEST-REPORT-1.1.md) remains relevant for regressions.

## B1

- [x] Reproduce the original visibility sequence on 0adc0e5 with an isolated copy.
- [x] Run the desktop with --airplay-loopback-test on Windows. The test uses temporary data, suppresses discovery, checks a forwarded --settings launch and performs ten on/off cycles while sampling processes.
- [x] App.Tests launches an owned test child, forcibly ends its parent and checks that Windows ends the child.
- [ ] On a private LAN, toggle AirPlay ten times. Verify one desktop process throughout. Start a second copy, confirm focus and state retention. Quit with a connected phone, leave for 30 seconds, check for remaining app-owned helpers. Repeat with adb and scrcpy and observe any existing unrelated adb service separately.
- [ ] Verify the separate Windows settings and HDMI controls, including manual firewall consent and undo for the new app executable. Test transient network failure, player close and settings persistence.

## B2

- [x] On this Windows private LAN, run --airplay-loopback-test --discovery in a complete developer build. This mode actually advertises a temporary receiver and always asks for approval. DNS-SD registration and native startup reported Ready after 2.126 seconds and Off after 2.426 seconds in the latest test. External visibility still needs a phone.
- [x] Native suite including DNS-SD registration and replay passed. Core tests reject non-private wireless discovery and raw TCP targets and accept an authorized TLS service name.

- [ ] Time startup with receiving enabled on private Ethernet and private Wi-Fi. Verify the advertised name appears on iPhone and iPad. Complete PIN and approval and play audio and video. Reject a second sender and check the old player.
- [ ] Verify public/mixed network, missing mDNS, guest network, port collision and VPN error states and recovery. Check no listener remains after stop.
- [ ] Test Samsung USB authorization, rejection and reconnect. Pair on Android 11+ via code, verify discovery and retry with wireless debugging disabled, and unplug during connection.
- [ ] Test missing tools and a process that hangs. All availability checks should have a time bound and a useful next step.

## B3

- [ ] Test AirPlay and Android with mixed DPI screens. Drag the header, use Win+arrows, double-click to maximize and restore, resize all edges, minimize, hide and restore. Confirm controls never interact with the phone.
- [ ] Check F11, Esc, video double-click, Ctrl+M, Ctrl+H and Ctrl+W. Verify fullscreen content is unobscured, preserves aspect and restores to the previous monitor. Disconnect while recording.
