# Building Mirror Deck

Use an x64 Windows development machine with PowerShell 7, Git, CMake, .NET SDK 10.0.404 and a Windows SDK. The full desktop suite requires an interactive Windows desktop, D3D11, Media Features, WASAPI and local test fixtures. Build commands below run at the repository root.

1. Use `spikes/setup-dotnet.ps1` or install the pinned SDK. The local SDK path is .dotnet. Use MSYS2 UCRT64 with GCC, pkgconf, Ninja, NASM, libplist, OpenSSL 3, make and diffutils as in [.github/workflows/ci.yml](https://github.com/egkrypt/Mirror-Deck/blob/main/.github/workflows/ci.yml).
2. Extract third_party_sources/UxPlay-dcbeb07.zip into .deps and ffmpeg-7.1.6.tar.xz there. For a Git checkout use the upstream pin and SHA-256 in the workflow. From MSYS2 UCRT64 run `bash spikes/ffmpeg-build.sh .deps/ffmpeg-7.1.6 .deps/ffmpeg-install`. Use a path without spaces if required by configure.
3. The beta used MSYS2 packages mingw-w64-ucrt-x86_64-openssl 3.6.5-1, libplist 2.7.0-4, libwinpthread 14.0.0.r777.g38da246f8-2 and GCC runtimes 16.2.0-7. Matching MSYS2 recipes and patches are in the release source ZIP. To rebuild these dependencies, use their PKGBUILD files with makepkg-mingw in a clean MSYS2 UCRT64 environment. Review the recipes first. OpenSSL and libplist archives are included and checksummed by those recipes. MinGW-w64 and GCC use their runtime exceptions or permissive terms.
4. Put MSYS2 under .deps/msys64, or pass the UCRT64 prefix to build-native.ps1. CMake generates a modified crypto.c from the pinned source at configure time. This integrates Windows DPAPI without changing the upstream checkout.

```powershell
dotnet build src/MirrorDeck.App/MirrorDeck.App.csproj -c Release -a x64
./scripts/build-native.ps1
dotnet run --project tests/MirrorDeck.Tests -c Release
dotnet run --project tests/MirrorDeck.WindowTests -c Release
./artifacts/native-x64/MirrorDeck.NativeTests.exe
./artifacts/native-x64/MirrorDeck.FuzzSmoke.exe
```

For the developer playback and recovery suite run `./scripts/run-all-tests.ps1`. The local replay media and binary fixture tools are excluded from Git. The native replay section requires the replay-fixtures directory. See [test coverage](TESTING.md).

## Packaging

Use `scripts/build-release.ps1` from a clean checkout of the desired commit after building native x64. Use `-SkipSource` when working from an extracted archive without Git. Supply the dependency trees above. Place the exact source archives and MSYS2 recipe folders from third_party_sources in artifacts/upstream when generating the full archive.

- Extract the signed [Tools.InnoSetup 7.1.1 NuGet package](https://www.nuget.org/packages/Tools.InnoSetup/7.1.1) under .deps/InnoTool. Verify with `dotnet nuget verify`. The release script checks the compiler signature.
- Save the [CsWinRT license](https://raw.githubusercontent.com/microsoft/CsWinRT/master/LICENSE) to .deps/CsWinRT-LICENSE.
- Save the [x64 .NET runtime](https://builds.dotnet.microsoft.com/dotnet/Runtime/10.0.16/dotnet-runtime-10.0.16-win-x64.zip) and [x64 Windows Desktop runtime](https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/10.0.16/windowsdesktop-runtime-10.0.16-win-x64.zip) as .deps/dotnet-runtime-win-x64.zip and .deps/windowsdesktop-runtime-win-x64.zip. The script checks both SHA-512 hashes before extraction.
- Output goes into a new directory beneath artifacts. Check SHA256SUMS.txt, run the archive and installed app, verify uninstall and review [SECURITY.md](../SECURITY.md) before distribution. The beta uses app-relative runtime search. Rebuild to pick up future runtime security fixes.
