# 1.1 decisions

- Keep C# and .NET 10. Avalonia (MIT) lets us keep the receiver, codecs, settings and controller logic while sharing UI across desktops. A Rust rewrite would discard that investment. Tauri introduces a web view and egui needs additional accessibility work. No stack change.
- Use the existing Windows receiver in a separate process for HWND, WinRT, tray, approval, advanced audio and capture workflows. A single foreground session owns settings while that process runs. A full conversion of the secondary WPF windows remains separate work. Linux has explicit unavailable states for those features.
- All development files, temporary build files and caches go under this checkout. Keep previous packages as local history, outside the Git index. Distribution data still uses the OS per-user directories required by the prompt.
- A passing build is insufficient for official headset status. Hardware-dependent acceptance stays open. No blind crop values, proximity broadcasts, silent firewall changes or silent installations.
- Do not push, tag or create a GitHub release during local development. Draft automation requires later authorization after joint testing.
