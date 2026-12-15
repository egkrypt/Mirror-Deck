# 1.1 work plan

1. Preserve bd58690 and the release assets. Isolate Windows dependencies, preserve settings and player, add the Avalonia entry point, test Windows receiver launch and failure handling.
2. Add shared theme, accessible actions, remembered devices, history and performance controls. Check small windows, scaling, keyboard use and modal focus.
3. Share validated adb/scrcpy operations. Test using fake tools before attaching real headsets. Do not assume model crops, protection state or audio.
4. Cross-build Linux and check missing capabilities. Exercise Ubuntu and Fedora on both display systems before claiming support.
5. Prepare release packaging, conditional signing, updates, notices, test records and handoff. Keep every release action gated by owner approval.

Risks include concurrent trust-file writes, duplicate receivers, stale sessions, untrusted tool paths, headset identity on Wi-Fi, missing system libraries and incomplete GPL source. Keep the legacy Windows path reachable, serialize sessions, prefer paired TLS and avoid persistent device changes. Physical-device signoff and remote CI remain gates even if development can continue in isolation.
