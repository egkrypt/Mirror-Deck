# 1.1 decisions

- Keep C# and .NET 10. Avalonia (MIT) lets us keep the receiver, codecs, settings and controller logic while sharing UI across desktops. A Rust rewrite would discard that investment. Tauri introduces a web view and egui needs additional accessibility work. No stack change.
- Use the existing Windows receiver in a separate process for HWND, WinRT, tray, approval, advanced audio and capture workflows. A single foreground session owns settings while that process runs. A full conversion of the secondary WPF windows remains separate work. Linux has explicit unavailable states for those features.
- All development files, temporary build files and caches go under this checkout. Keep previous packages as local history, outside the Git index. Distribution data still uses the OS per-user directories required by the prompt.
- A passing build is insufficient for official headset status. Hardware-dependent acceptance stays open. No blind crop values, proximity broadcasts, silent firewall changes or silent installations.
- Do not push, tag or create a GitHub release during local development. Draft automation requires later authorization after joint testing.

- Keep the mandatory Windows 1.0 baseline available while testing 1.1. Keep that code in the WPF host until hardware parity is demonstrated. The observed public baseline is 1.0.0-beta.1. Also check a non-beta 1.0.0 installation if one is available.
- Windows gets a compact custom title bar. Keep native controls on secondary receiver windows, with theme colors where supported. Linux uses the window manager.
- Require explicit device selection after a mismatch. Use stored device identifiers for matching only. Never reconnect silently to an old port 5555 address. Legacy wireless mode requires a fresh authorized USB connection. Calibration and audio claims wait for actual hardware.
- Linux AirPlay and HDMI remain unavailable in the UI pending reliable implementations. Windows Smart View is capability-gated. The network section gives advice without changing firewall rules. Do not add Linux inbound rules for disabled receivers.
- Select explicit updates. Get the Windows digest from the GitHub release API and let the user run the verified download. Package in CI only, with optional signing if credentials exist. Use the existing GPL license and corresponding-source approach.
