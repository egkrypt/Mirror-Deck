# Third-Party Open Source Notices

MirrorDeck is licensed under the **GNU General Public License v3.0 (GPL-3.0)** (see `LICENSE`).
Corresponding source code for MirrorDeck and all linked libraries is provided in this repository and pinned dependency references.

| Component | Version / Pin | License | Notes |
|---|---|---|---|
| **UxPlay** (`lib/`) | Commit `dcbeb072d537521037d9a3f99e9ce00cf0a93b71` | GPL-3.0 / LGPL-2.1+ | AirPlay/RAOP protocol core (`https://github.com/FDH2/UxPlay`) |
| **FFmpeg** (`libavcodec`, `libavformat`, `libavutil`, `libswresample`) | 7.1.6 | LGPL-2.1+ | Configured with `--disable-gpl --disable-nonfree`; hardware D3D11VA + software decode; no fdk-aac |
| **OpenSSL** | 3.6.5 | Apache-2.0 | Cryptographic primitives used by UxPlay |
| **libplist** | 2.7.0 | LGPL-2.1+ | Apple binary/XML property list parser used by UxPlay |
| **MinGW-w64 / GCC Runtime** (`libstdc++`, `libgcc`, `libwinpthread`) | MSYS2 UCRT64 | GPL-3.0 with GCC Runtime Library Exception / MIT | Native C/C++ runtime DLLs |
| **.NET 10 / Windows SDK Projections** | .NET 10.0.404 | MIT | WPF UI, Core, Interop, Miracast WinRT projection |

Trademarks such as Apple, AirPlay, iPhone, iPad, Mac, Samsung, Smart View, Android, Windows, and Miracast belong to their respective owners and are used descriptively only.
