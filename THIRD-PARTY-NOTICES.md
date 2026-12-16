# Mirror Deck third-party notices

Mirror Deck remains licensed under [GNU GPL version 3](LICENSE). Keep the [native license inventory](THIRD_PARTY_NOTICES.md) alongside this file, and see the [Android TV third-party notices](THIRD_PARTY_NOTICES_ANDROID.md) for the Android TV APK native libraries and bundled `scrcpy-server`. For a published build, choose the matching `MirrorDeck-<version>-source.zip` (or `MirrorDeck-<version>-android-source.zip` for Android TV) on the [Releases page](https://github.com/egkrypt/Mirror-Deck/releases). The Windows inventory describes the receiver components. Linux builds use the desktop components and external tools described below.

## Desktop

- [Avalonia](https://github.com/AvaloniaUI/Avalonia) 12.2.1 and its Desktop, Fluent theme, rendering and platform modules. MIT. Copyright 2013–2026 The AvaloniaUI Project. Avalonia.BuildServices 12.0.0 is build tooling with assets excluded.
- [MicroCom.Runtime](https://github.com/kekekeks/MicroCom) 0.11.7, copyright 2021 Nikita Tsukanov. [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) 0.94.1, copyright Tom Deseyn. Both MIT.
- [SkiaSharp](https://github.com/mono/SkiaSharp) 3.119.4 and HarfBuzzSharp 8.3.1.3 including native packages. MIT, Xamarin and Microsoft. See the package license files. Native [Skia](https://skia.googlesource.com/skia/+/main/LICENSE) uses BSD terms and [HarfBuzz](https://github.com/harfbuzz/harfbuzz/blob/main/COPYING) uses permissive terms with individual authors' notices.
- Windows ANGLE 2.1.27548.20260419 under BSD terms. See the [upstream license](https://chromium.googlesource.com/angle/angle/+/main/LICENSE) and packaged ANGLE notice.
- .NET 10.0.16, Windows Desktop, ProtectedData and CsWinRT use MIT and component notices. The Windows SDK projection has separate redistribution terms. Keep the runtime notices and see the Windows inventory for details.

## Tools and platform components

- Windows receiver dependencies include UxPlay (GPLv3), FFmpeg and libplist (LGPL), OpenSSL (Apache 2.0), MinGW-w64 runtimes and GCC runtime exception components. See the linked inventory for exact versions, embedded libraries, license conditions and source locations. Inno Setup 7.1.1 is used to build setup under its own terms.
- [scrcpy](https://github.com/Genymobile/scrcpy/tree/v5.1) 5.1 by Genymobile is Apache 2.0. It and adb run separately. User-installed upstream archives contain additional components under their own licenses. Neither tool nor Apple's Bonjour is bundled by Mirror Deck.
- [appimagetool](https://github.com/AppImage/appimagetool/blob/main/LICENSE) is MIT build tooling. The AppImage embeds the [type 2 runtime](https://github.com/AppImage/type2-runtime/blob/main/LICENSE), copyright 2004–23 probonopd, MIT. Its component terms include musl, libfuse (LGPL), squashfuse, zstd and zlib. Review the linked component notices and corresponding source for the exact runtime before distribution.

## MIT terms for the components identified above

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
