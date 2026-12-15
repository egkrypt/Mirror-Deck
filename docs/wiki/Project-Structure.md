# Project Structure

```text
Mirror-Deck/
├── src/
│   ├── MirrorDeck.Core/             # Pure cross-platform models, stores, codecs math, QR, schemas
│   ├── MirrorDeck.Interop/          # P/Invoke signatures & IPC EngineProtocol DTOs
│   ├── MirrorDeck.Native/           # C++20 native DLL: UxPlay, D3D11VA/DXGI, WASAPI, MF recorder
│   ├── MirrorDeck.Engine/           # Isolated host exe running MirrorDeck.Native
│   ├── MirrorDeck.Miracast/         # WinRT Windows.Media.Miracast & WiredCaptureSession
│   ├── MirrorDeck.Receiver/         # Windows WPF PlayerWindow, CleanFeedWindow, DesktopReceiver
│   ├── MirrorDeck.Platform.Windows/ # DPAPI TrustStore, Firewall, MonitorEnumerator, Job objects
│   ├── MirrorDeck.Platform.Linux/   # Linux x64 paths, autostart desktop file, udev rules
│   └── MirrorDeck.App/              # Avalonia desktop shell, Tray, Customizer, Grid, KeyMapEditor
├── tests/
│   ├── native/native_tests.cpp      # Native C++ unit & fuzz tests
│   ├── MirrorDeck.Core.Tests/       # Core unit tests (Settings, Theme, Customize, MultiDevice, Android)
│   ├── MirrorDeck.App.Tests/        # Windows job termination & ShellModel tests
│   ├── MirrorDeck.Tests/            # Security, IPC & network diagnostics tests
│   └── MirrorDeck.WindowTests/      # WPF PlayerWindow & ThemeManager resource tests
├── docs/
│   ├── schemas/                     # JSON schemas (theme.schema.json, layout.schema.json)
│   ├── dev/                         # ROADMAP_1.2.md, TEST_CHECKLIST.md, research/
│   ├── releases/                    # Versioned release notes
│   └── wiki/                        # GitHub Wiki source Markdown files
├── installer/                       # Inno Setup, MSIX, WiX, Linux desktop/udev definitions
└── scripts/                         # dev-env.ps1, build-native.ps1, run-all-tests.ps1, publish-wiki.ps1
```
