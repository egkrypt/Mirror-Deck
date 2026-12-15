# Building from Source

## Prerequisites (Windows x64)
- Git, Windows SDK, CMake and MSYS2 UCRT64 with GCC and Ninja, .NET 10 SDK (or pinned `.dotnet` toolchain configured by `scripts/dev-env.ps1`).
- Native dependencies under `.deps/` (FFmpeg 7.1.6 LGPL dev kit, pinned UxPlay 1.74 checkout, OpenSSL 3 for native unit tests). See [BUILD.md](https://github.com/egkrypt/Mirror-Deck/blob/dev/1.2-beta/docs/BUILD.md) for offline setup details.

## Build & Run Commands (PowerShell 7)
```powershell
. ./scripts/dev-env.ps1
./scripts/build-native.ps1
dotnet build MirrorDeck.sln -c Release --nologo
./scripts/stage-preview.ps1
```
Run staged Windows desktop preview:
```powershell
.\artifacts\1.2\preview\MirrorDeck.App.exe
```

## Cross-Publish Linux x64 Preview
```powershell
. ./scripts/dev-env.ps1
dotnet publish src/MirrorDeck.App -c Release -r linux-x64 --self-contained true -o artifacts/1.2/linux-preview --nologo
```
Note: Cross-publishing from Windows validates C# compilation only (`LINUX` preprocessor guards); Linux runtime testing requires executing on a Linux desktop with X11/Wayland, `adb`, and `scrcpy`.
