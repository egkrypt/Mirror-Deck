# Releasing

1. **Verify Hardware & Automated Gates:**
   - Confirm `docs/dev/TEST_CHECKLIST.md` hardware checks are complete with the project owner.
   - Confirm `./scripts/run-all-tests.ps1`, `Core.Tests`, `App.Tests`, and Linux publish pass with 0 warnings and 0 errors.
2. **Version Bump Locations:**
   - `src/Directory.Build.props` (`Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`)
   - `src/MirrorDeck.Core/Updates.cs` (`UpdateService.Current`)
   - `src/MirrorDeck.Receiver/MainWindow.xaml` (footer version label)
   - `installer/MirrorDeck.iss`, `installer/msix/Package.appxmanifest`, `installer/wix/MirrorDeck.wxs`
   - `scripts/build-release.ps1` and `scripts/package-linux.sh`
3. **Changelog & Release Notes:**
   - Update `CHANGELOG.md` following Keep a Changelog format.
   - Write `docs/releases/v<version>.md` with highlights, full changes, known issues, upgrade notes, SHA-256 verification steps, and Wiki link.
4. **Package, Checksums & GitHub Release:**
   - Use the approved release workflow to generate `SHA256SUMS.txt` alongside Windows setup EXE, portable ZIP, Linux tarball / `.deb` / `.AppImage`, and source archive.
   - Never delete or overwrite existing tags/releases.
   - Sync the Wiki after release changes via `./scripts/publish-wiki.ps1`.
