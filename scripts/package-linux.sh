#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
[[ "${GITHUB_ACTIONS:-}" == true ]] || { echo 'CI packaging only'; exit 1; }
version=1.2.0-beta.1
out="$PWD/artifacts/packages"
app="$PWD/artifacts/AppDir"
dest="$app/usr/lib/mirrordeck"
mkdir -p "$out" "$dest/licenses" "$dest/docs"
dotnet publish src/MirrorDeck.App -c Release -r linux-x64 --self-contained true -o "$dest"
chmod +x "$dest/MirrorDeck.App"
cp LICENSE README.md PRIVACY.md SECURITY.md CHANGELOG.md THIRD{_PARTY_NOTICES,-PARTY-NOTICES}.md "$dest/"
cp docs/TOOLS.md docs/releases/v1.2.0-beta.1.md docs/dev/TEST_CHECKLIST.md "$dest/docs/"
cp .deps/nuget/microsoft.netcore.app.runtime.linux-x64/10.0.16/{LICENSE,THIRD-PARTY-NOTICES}.TXT "$dest/licenses/"
cp .deps/nuget/skiasharp/*/LICENSE.txt "$dest/licenses/SkiaSharp.txt"
cp .deps/nuget/harfbuzzsharp/*/LICENSE.txt "$dest/licenses/HarfBuzzSharp.txt"
cp installer/linux/mirrordeck.{desktop,svg} "$app/"
cat > "$app/AppRun" <<'RUN'
#!/bin/sh
exec "$(dirname "$0")/usr/lib/mirrordeck/MirrorDeck.App" "$@"
RUN
chmod +x "$app/AppRun"
tar -czf "$out/MirrorDeck-$version-linux-x64.tar.gz" -C "$dest" .
deb=artifacts/debian
mkdir -p "$deb/DEBIAN" "$deb/usr/"{bin,lib,share/applications,share/icons/hicolor/scalable/apps}
cp -a "$dest" "$deb/usr/lib/"
ln -s ../lib/mirrordeck/MirrorDeck.App "$deb/usr/bin/MirrorDeck.App"
cp "$app/mirrordeck.desktop" "$deb/usr/share/applications/"
cp "$app/mirrordeck.svg" "$deb/usr/share/icons/hicolor/scalable/apps/"
cat > "$deb/DEBIAN/control" <<'CONTROL'
Package: mirrordeck
Version: 1.2.0~beta.1
Architecture: amd64
Maintainer: Krypt Technologies <egkrypt@users.noreply.github.com>
Depends: libc6, libstdc++6, libfontconfig1, libx11-6, libice6, libsm6, libxrender1, libxrandr2, libxi6, libxext6, libxfixes3, libxcursor1
Description: Local Android and VR headset mirroring
CONTROL
dpkg-deb --root-owner-group --build "$deb" "$out/mirrordeck_1.2.0~beta.1_amd64.deb"
curl -fsSL --retry 3 https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage -o .deps/appimagetool
curl -fsSL --retry 3 https://github.com/AppImage/type2-runtime/releases/download/continuous/runtime-x86_64 -o .deps/runtime
echo "e8c1169c4af66c3184d7ee110713d4be04befe671fa358e2c1591ee840553b03  .deps/appimagetool" | sha256sum -c -
echo "617aa77314d57c8b8e4fae9c3f0b35af7b30d5529cb69e98f64f92510ed98a46  .deps/runtime" | sha256sum -c -
chmod +x .deps/appimagetool
ARCH=x86_64 .deps/appimagetool --appimage-extract-and-run --runtime-file .deps/runtime "$app" "$out/MirrorDeck-$version-linux-x64.AppImage"
