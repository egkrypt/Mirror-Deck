# MirrorDeck

MirrorDeck is a free, open-source (GPL-3.0) Windows wireless-display receiver for **Apple AirPlay** (iPhone, iPad, Mac) and **Android Miracast** (Samsung Smart View and other Miracast-capable phones) — with **no app installed on the phone**.

- **Apple · AirPlay:** works over Wi-Fi or wired Ethernet on the same local network, up to 4K60 (H.265) / 1080p60 (H.264), with hardware D3D11VA decoding, audio, and approval/PIN protection.
- **Android · Cast (Miracast):** works over Wi-Fi Direct with built-in Samsung Smart View on PCs with a Miracast-capable Wi-Fi adapter.

See [docs/SETUP-AND-COMPATIBILITY.md](docs/SETUP-AND-COMPATIBILITY.md) for setup, device compatibility, and troubleshooting, and [docs/PROJECT-PLAN.md](docs/PROJECT-PLAN.md) for the v2 architecture.

## Build & test from source

From the repository root in PowerShell:

```powershell
.\spikes\setup-dotnet.ps1
.\scripts\run-all-tests.ps1
.\scripts\package-portable.ps1
```

To build only the WPF app and isolated engine:
```powershell
.\.dotnet\dotnet.exe build .\src\MirrorDeck.App\MirrorDeck.App.csproj -c Release -a x64
.\.dotnet\dotnet.exe build .\src\MirrorDeck.App\MirrorDeck.App.csproj -c Release -a arm64
.\scripts\build-native.ps1
```

See [HANDOFF.md](HANDOFF.md) and [MirrorDeck-Next-Steps.txt](MirrorDeck-Next-Steps.txt) for current verification status and remaining hardware/release items.
