# Windows receiver and installer notices

Mirror Deck · Krypt Technologies and contributors · [GNU GPL version 3](LICENSE).

This distribution includes GPL components. For the application and its dependencies, choose the matching `MirrorDeck-<version>-source.zip` on the [Releases page](https://github.com/egkrypt/Mirror-Deck/releases). GitHub's automatic source archives contain only the repository.

The 1.2 release workflow archives the tagged project, including its [build instructions](docs/BUILD.md). It copies only the `third_party_sources/` entries from a SHA-256 verified copy of the [historical 1.0 source bundle](https://github.com/egkrypt/Mirror-Deck/releases/download/v1.0.0-beta.1/MirrorDeck-1.0.0-beta.1-source.zip). These entries provide the pinned UxPlay tree, FFmpeg, libplist, OpenSSL and MSYS2 package recipes. See the [desktop notices](THIRD-PARTY-NOTICES.md) for shared components.

| Component | License and distribution |
|---|---|
| [UxPlay](https://github.com/FDH2/UxPlay/tree/dcbeb072d537521037d9a3f99e9ce00cf0a93b71) | GPLv3 including playfair. Also includes LGPL sections, mdnsd and MIT llhttp by Fedor Indutny. Preserve upstream headers. Mirror Deck modifies key storage during compilation using the scripts in src/MirrorDeck.Native/airplay. |
| [FFmpeg 7.1.6](https://ffmpeg.org/legal.html) | Uses shared FFmpeg libraries under LGPL 2.1 or later. The build disables GPL, nonfree, network protocols and unused modules. See spikes/ffmpeg-build.sh for options. |
| [libplist 2.7.0](https://github.com/libimobiledevice/libplist) | LGPL 2.1 or later, dynamically linked. |
| [OpenSSL 3.6.5](https://openssl-library.org/source/license/index.html) | Apache 2.0. Copyright The OpenSSL Project Authors. |
| [GCC 16.2](https://gcc.gnu.org/releases.html) and [MinGW-w64](https://www.mingw-w64.org/) | MSYS2 UCRT64 libstdc++ and libgcc with GPLv3 GCC Runtime Library Exception 3.1. libwinpthread includes MIT and BSD-style notices. |
| [.NET and Windows Desktop 10.0.16](https://github.com/dotnet/runtime) | Microsoft and .NET Foundation contributors. MIT and component-specific notices in the packaged runtime license and third-party notice files. Includes ProtectedData for Windows. |
| [Windows SDK .NET projection 10.0.19041.57](https://learn.microsoft.com/en-us/legal/windows-sdk/redist#microsoftwindowssdknetref) | Microsoft.Windows.SDK.NET.dll distributed under [Windows SDK terms](https://aka.ms/WinSDKLicenseURL). WinRT.Runtime.dll uses [CsWinRT MIT terms](https://github.com/microsoft/CsWinRT/blob/master/LICENSE). |
| [Inno Setup](https://jrsoftware.org/) | Setup built with Inno Setup 7.1.1, copyright Jordan Russell and Martijn Laan. Compiler excluded. |

The binary archives include license texts in the `licenses` directory. You may replace the compatible shared LGPL libraries and debug your changes. Preserve the applicable notices on redistribution.

[scrcpy](https://github.com/Genymobile/scrcpy/releases/tag/v5.1) and its Android platform tools are optional, downloaded separately from Genymobile on request and subject to their own terms. No Apple Bonjour installer, Android debugging tools or third-party device drivers are bundled. Apple, Samsung, Android and Windows names belong to their respective owners. This is an independent project.
