# Building Mirror Deck

## 1.2 development branch

Use PowerShell 7. For a fresh clone install the pinned SDK or provide the local .dotnet directory first. From a configured Windows checkout run the following.

```powershell
. ./scripts/dev-env.ps1
dotnet build MirrorDeck.sln -c Release
dotnet run --project tests/MirrorDeck.Core.Tests -c Release
dotnet run --project tests/MirrorDeck.App.Tests -c Release
```

To exercise live video, prepare the native dependencies below. Run ./scripts/stage-preview.ps1 and launch artifacts/1.2/preview/MirrorDeck.App.exe. Keep the whole preview directory. Close all previous versions first and back up %LOCALAPPDATA%\MirrorDeck since versions share settings. The historical paths below describe 1.1. See [current handoff](../HANDOFF.md) and [verification](dev/TEST_CHECKLIST.md).

## Windows native prerequisites

Use an x64 Windows development machine with PowerShell 7, Git, CMake, .NET SDK 10.0.404 and a Windows SDK. The full desktop suite requires an interactive Windows desktop, D3D11, Media Features, WASAPI and local test fixtures. Build commands below run at the repository root.

1. Use `spikes/setup-dotnet.ps1` or install the pinned SDK. The local SDK path is .dotnet. Use MSYS2 UCRT64 with GCC, pkgconf, Ninja, NASM, libplist, OpenSSL 3, make and diffutils as in [.github/workflows/ci.yml](https://github.com/egkrypt/Mirror-Deck/blob/main/.github/workflows/ci.yml).
2. Extract third_party_sources/UxPlay-dcbeb07.zip into .deps and ffmpeg-7.1.6.tar.xz there. For a Git checkout use the upstream pin and SHA-256 in the workflow. From MSYS2 UCRT64 run `bash spikes/ffmpeg-build.sh .deps/ffmpeg-7.1.6 .deps/ffmpeg-install`. Use a path without spaces if required by configure.
3. The Windows workflow uses MSYS2 packages mingw-w64-ucrt-x86_64-openssl 3.6.5-1, libplist 2.7.0-4, libwinpthread 14.0.0.r777.g38da246f8-2 and GCC runtimes 16.2.0-7. CI verifies the OpenSSL and libwinpthread package hashes and checks the libplist revision. Before native tests, it puts the pinned libwinpthread DLL next to the executables. Setup and the Windows ZIP use that same DLL and its matching license. The release source ZIP includes MSYS2 recipes and patches. To rebuild these dependencies, use their PKGBUILD files with makepkg-mingw in a clean MSYS2 UCRT64 environment. Review the recipes first. OpenSSL and libplist archives are included and checksummed by those recipes. MinGW-w64 and GCC use their runtime exceptions or permissive terms.
4. Put MSYS2 under .deps/msys64, or pass the UCRT64 prefix to build-native.ps1. CMake generates a modified crypto.c from the pinned source at configure time. This integrates Windows DPAPI without changing the upstream checkout.

```powershell
. ./scripts/dev-env.ps1
dotnet build MirrorDeck.sln -c Release
dotnet run --project tests/MirrorDeck.Core.Tests -c Release
dotnet run --project tests/MirrorDeck.App.Tests -c Release
./scripts/build-native.ps1
dotnet run --project tests/MirrorDeck.Tests -c Release
dotnet run --project tests/MirrorDeck.WindowTests -c Release
./artifacts/native-x64/MirrorDeck.NativeTests.exe
./artifacts/native-x64/MirrorDeck.FuzzSmoke.exe
```

For the developer playback and recovery suite run `./scripts/run-all-tests.ps1`. The local replay media and binary fixture tools are excluded from Git. The native replay section requires the replay-fixtures directory. See [test coverage](TESTING.md).

## Historical 1.1 desktop preview

On the configured Windows workstation run `./scripts/stage-preview.ps1` and launch `artifacts/1.1/preview/MirrorDeck.App.exe`. Keep that directory intact. `-SkipNative` reuses the existing native x64 build. The solution alone does not stage the receiver DLLs. Close previous versions and back up your local settings before running a preview. See [handoff](HANDOFF-1.1.md) for paths and [test report](TEST-REPORT-1.1.md) for evidence.

On Linux use the pinned .NET SDK and build only the desktop and portable tests. Run `dotnet publish src/MirrorDeck.App -r linux-x64 -c Release --self-contained true -o artifacts/1.1/linux-preview` followed by `./artifacts/1.1/linux-preview/MirrorDeck.App --smoke` from a desktop session. Repeat without --smoke for device tests. Use [the tools guide](TOOLS.md). Windows-only solution projects need a Windows build host.

## Distribution

See [CI](../.github/workflows/ci.yml). Windows and Linux packaging run in fresh GitHub Actions workspaces. Build-release.ps1 and package-linux.sh expect CI and produce self-contained x64 assets. Packaging loads the pinned compiler, sources and notices. Inspect hashes against trusted upstream releases before rotating pins. Rebuild when the pinned runtime receives security updates.

The owner approved publication of `v1.2.0-beta.1` as a pre-release with hardware checks open. Pushing this exact tag starts the release job. It checks the archives, generates checksums and attestations, creates a new draft, verifies GitHub asset digests and publishes the beta. The first tagged archive attempt failed because the PowerShell source path shadowed the Source switch. The retry checks out exactly `8b73e16` and substitutes only the fixed `scripts/build-release.ps1` from the next main commit. To recreate that ZIP use the corrected archive step with the original release tag. A manual dispatch with `draft=true` leaves a draft. A pre-existing release or draft stops creation. See the [live handoff](../HANDOFF.md) for results.
