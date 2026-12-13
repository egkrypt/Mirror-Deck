# Mirror Deck

Mirror Deck is a free GPL-3.0 Windows app for viewing a phone or tablet on a PC. AirPlay and Smart View use the sender’s built-in mirroring. Android USB and wireless debugging use the optional scrcpy viewer.

**Development build** · Windows x64 with the .NET 10 Desktop Runtime. Extract the entire ZIP and open **MirrorDeck.App.exe**. Use a trusted private network. This unsigned build still needs live device tests and security review. See the [test checklist](docs/PHASES-1-6.md).

| Connection | What you need | Interaction |
|---|---|---|
| Apple AirPlay | iPhone, iPad or Mac on the same trusted LAN | View and PC audio |
| Smart View | Compatible Samsung and Windows Miracast receiver | View |
| Android USB or paired Wi-Fi | Data cable, USB debugging, phone approval and [scrcpy](https://github.com/Genymobile/scrcpy/blob/master/doc/windows.md) | Separate scrcpy window with optional Android control |
| HDMI input | USB capture card and a device with HDMI output. Use USB-C or Lightning HDMI adapters on compatible Apple devices. PC HDMI ports usually send video out. | View only, optional capture audio |

For [Android wireless debugging](https://developer.android.com/tools/adb#connect-to-a-device-over-wi-fi), enable Wireless debugging on Android 11+, choose pairing by code and enter the pairing address and six digits in Mirror Deck. Use Refresh after secure discovery. A network that blocks mDNS may require USB instead. To control a phone, opt in for that session. Click, drag, scroll or type in scrcpy. Use Back, Home and Recent apps in Mirror Deck. Disconnect closes the viewer. To revoke ADB access, forget this PC on the phone.

Select **Connect Android → Get scrcpy** for the optional verified download of scrcpy 5.1 and its ADB tools. Follow the on-screen steps. Only authorize a computer you trust. Revoke USB debugging authorizations in Developer options when finished. A plain cable does not mirror an iPhone or iPad. Live device compatibility and captured audio still need hardware tests.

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
