# 1.1 baseline audit

Inspected the 118 tracked files at bd58690 before feature work. Historical notes describe several older prototypes. Source, the current installer and repeatable tests take precedence. The published predecessor is 1.0.0-beta.1. No production update client was present.

## Current flow and boundaries

| Area | Windows 1.0 implementation | 1.1 boundary and alternative |
|---|---|---|
| App | WPF XAML, Dispatcher, HWND/HwndSource, Win32 user32/gdi32/shell32, taskbar / tray, DWM backdrop, WIC PNG, WPF dialogs, player overlay, Microsoft.Win32 registry Run key | Avalonia desktop shell with separate Windows receiver and existing native player. Linux native decorations and desktop entries. |
| Core | EngineProtocol / PlaybackProtocol, System.Text.Json in LocalApplicationData, atomic settings, last 50 method/time history entries, TrustStore transitions older plain JSON to current-user DPAPI, device placement and keys | Retain formats. Isolate DPAPI and LAN policy. Linux gets XDG config/data and local device labels, never copy Windows keys. |
| AirPlay | App EngineHost starts Engine executable via user-only pipes. Interop C ABI calls Native. UxPlay parses RAOP, PIN and approval callbacks. Winsock, adapter monitor, DnsServiceRegister or optional Bonjour DLL, crypt32 protected keys. IP Helper, NLM COM, SCM and PowerShell firewall guidance. Worker crash recovery. | Retain on Windows. Linux would need Avahi, socket policy, keyring, authorization, renderer and independent tests. No Linux receiver this beta. |
| Video and sound | FFmpeg shared codec, format, util and resampling, D3D11VA or software decode, DXGI, HLSL compiler, WIC, WASAPI/MMDevice, AVRT, COM, MF recording, Win32 events and threads | Keep these in Windows host. scrcpy owns SDL video and audio for Android and headsets on both systems. |
| Smart View | Windows.Media.Miracast, MediaPlayer, Direct3D shared textures, WinRT pairing, Windows Wireless Display feature, Wi-Fi Direct NIC and driver | Probe hardware before offering. Keep existing receiver. No new Miracast implementation. |
| HDMI | WinRT device enumeration, MediaCapture, MediaFrameReader, Direct3D, audio graph. Actual capture card required. | Existing Windows capture UI. Defer Linux V4L2 and audio sync until hardware validation. |
| Android | Windows AndroidTools downloads checked scrcpy and adb, validates devices, TLS wireless pairing, temporary control with explicit approval and external viewer | Share targeting and argument rules, platform tool locations. No silent control. |
| Delivery | .NET 10 SDK 10.0.404, managed x64/ARM64, UCRT64 x64 native CMake/Ninja, Inno per-user AppId, packaged .NET runtime, portable and corresponding-source archive. WiX, MSIX and spikes are historical. | Keep AppId and x64. Cross-publish Linux. Test upgrades on a disposable installation. |

## Licensing and test evidence

The versioned inventory in [the existing notices](../THIRD_PARTY_NOTICES.md) is part of this audit. GPLv3 UxPlay (including playfair, llhttp MIT, mdnsd and LGPL portions) requires corresponding source. FFmpeg 7.1.6 and libplist 2.7.0 are dynamically linked LGPL. OpenSSL 3.6.5 is Apache 2.0. GCC 16.2 runtimes use the GCC exception, MinGW-w64 winpthreads carries MIT/BSD notices. .NET 10.0.16, ProtectedData and CsWinRT are MIT with their respective notices. Windows SDK projection 10.0.19041.57 is under SDK redistribution terms. OS components and optional Bonjour are external. Inno Setup 7.1.1 is build-only under its own terms. scrcpy 5.1 is Apache 2.0, distributed separately with upstream platform tools and bundled libraries subject to their terms. No change to GPL. Do not ship a git-only archive as the sole corresponding source.

Ran `scripts/run-all-tests.ps1` locally at baseline. Both managed builds passed, C# and C++ suites passed, 22,000 malformed inputs passed, WPF smoke passed, 240/240 frames presented each for 4K H.264 and H.265 on D3D11VA. Expected missing-file and dead-worker tests passed. AirPlay loopback recovery passed. Log in ignored `artifacts/1.1/baseline/tests.log`. No physical device or upgrade results implied. No installed WSL or Docker runtime on this workstation.
