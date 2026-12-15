# Third-Party Components & Licences

Mirror Deck (`GPL-3.0`) packages and interoperates with the following open-source projects (full license texts & attributions live in `THIRD-PARTY-NOTICES.md` and `THIRD_PARTY_NOTICES.md`):

- **UxPlay (v1.74):** Core AirPlay / RAOP / FairPlay protocol library (`GPL-3.0`), compiled into `MirrorDeck.Native.dll` without GStreamer.
- **FFmpeg (v7.1.6 LGPL build):** `libavcodec`, `libavformat`, `libavutil`, `libswresample` (`LGPL-2.1`) for H.264/H.265 decoding and audio resampling.
- **Avalonia UI (`12.2.1`) & SkiaSharp / HarfBuzzSharp:** MIT cross-platform desktop UI rendering.
- Windows SDK projections have separate redistribution terms. See the [component inventory](https://github.com/egkrypt/Mirror-Deck/blob/dev/1.2-beta/THIRD-PARTY-NOTICES.md).
- **OpenSSL 3 / libplist:** Native cryptographic & property-list support (Apache-2.0 / LGPL-2.1).
- **.NET 10 Runtime & WPF:** MIT license bundled in self-contained builds.
- **External optional Android tools:** Android Platform Tools (`adb`, Apache-2.0) and `scrcpy 5.1` (`Apache-2.0`), downloaded cleanly with pinned SHA-256 verification on user request.
