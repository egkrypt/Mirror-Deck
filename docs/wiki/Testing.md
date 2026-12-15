# Testing

## Full Automated Suite (Windows)
Run from the repository root after `. ./scripts/dev-env.ps1`:
```powershell
./scripts/run-all-tests.ps1
```
This builds native (`MirrorDeck.NativeTests.exe`), runs C++ decoder/recorder/A-V sync/fuzz checks, builds x64 & ARM64 .NET projects, runs `MirrorDeck.Tests`, `MirrorDeck.WindowTests`, headless UI smoke (`--smoke`), embedded `AndroidViewer` fixture (`--test-viewer`), isolated 4K60 H.264/H.265 decode tests, live Engine crash-recovery test, and stages `artifacts/1.2/preview/`.

## Core & App Tests
```powershell
dotnet run --project tests/MirrorDeck.Core.Tests -c Release
dotnet run --project tests/MirrorDeck.App.Tests -c Release
```
Covers settings migration, themes/layouts, hotkey conflicts, tray formatting, connection diagnostics, multi-session concurrency & grid math, Android extras, QR encoding, key mapping, and camera flags.

## Manual Hardware Matrix
Simulated CI checks never substitute for real devices. Every hardware, multi-phone, Wi-Fi pairing, recording playback, and OBS test lives in `docs/dev/TEST_CHECKLIST.md`.
