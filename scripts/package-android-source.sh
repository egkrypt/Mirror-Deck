#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-1.2.0-beta.2}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUT_DIR="${2:-$REPO_ROOT/artifacts/1.2/android-tv}"
[[ "$VERSION" =~ ^[0-9][a-zA-Z0-9.-]*$ ]] || exit 2

NATIVE_DEPS="$REPO_ROOT/.deps/android-native"
UXPLAY_DIR="$REPO_ROOT/.deps/UxPlay"

mkdir -p "$OUT_DIR"
OUT_DIR="$(cd "$OUT_DIR" && pwd)"
OUT_ZIP="$OUT_DIR/MirrorDeck-${VERSION}-android-source.zip"

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

PKG_NAME="MirrorDeck-${VERSION}-android-source"
STAGE="$WORK_DIR/$PKG_NAME"
TP_STAGE="$STAGE/third_party"
mkdir -p "$STAGE" "$TP_STAGE"

git -C "$REPO_ROOT" archive --format=tar HEAD | tar -xf - -C "$STAGE"

if [[ "$(git -C "$UXPLAY_DIR" rev-parse HEAD)" == dcbeb072d537521037d9a3f99e9ce00cf0a93b71 ]]; then
  mkdir -p "$TP_STAGE/UxPlay"
  git -C "$UXPLAY_DIR" archive --format=tar HEAD | tar -xf - -C "$TP_STAGE/UxPlay"
else
  echo "Error: missing pinned UxPlay checkout at $UXPLAY_DIR" >&2
  exit 1
fi

SCRCPY_SRC="$NATIVE_DEPS/src/scrcpy-5.1.tar.gz"
if [[ ! -f "$SCRCPY_SRC" ]]; then
  curl --proto '=https' --proto-redir '=https' --fail --location --retry 3 \
    https://codeload.github.com/Genymobile/scrcpy/tar.gz/refs/tags/v5.1 -o "$WORK_DIR/scrcpy-5.1.tar.gz"
  SCRCPY_SRC="$WORK_DIR/scrcpy-5.1.tar.gz"
fi

for archive in \
  "$SCRCPY_SRC" \
  "$NATIVE_DEPS/src/openssl-3.6.5.tar.gz" \
  "$NATIVE_DEPS/src/libplist-2.7.0.tar.bz2" \
  "$NATIVE_DEPS/src/alac.tar.gz" \
  "$NATIVE_DEPS/assets/scrcpy-server"; do
  if [[ -f "$archive" ]]; then
    cp -f "$archive" "$TP_STAGE/"
  else
    echo "Error: missing pinned dependency artifact: $archive" >&2
    exit 1
  fi
done

(cd "$TP_STAGE" && sha256sum --check <<'SUMS'
af919613f5676cd5310e5b0a4a9bbf58f8f34dd35ff34f00d3ba5f2d93958763  scrcpy-5.1.tar.gz
7adb82c9634e015df3b34d7eef44a2a0fde4cd2a5d302a886e438e47f15c1739  scrcpy-server
a2157c2830efdec3788939b00c9b0638306d3f0bbb76dc4832ee503bb397df98  openssl-3.6.5.tar.gz
7ac42301e896b1ebe3c654634780c82baa7cb70df8554e683ff89f7c2643eb8b  libplist-2.7.0.tar.bz2
98635ece42fb1c3fceb75eaa4b5164d866e09f0195b3e7ec4085f1123c5e272f  alac.tar.gz
SUMS
)

rm -f "$OUT_ZIP"
if command -v zip >/dev/null 2>&1; then
  (cd "$WORK_DIR" && zip -qr "$OUT_ZIP" "$PKG_NAME")
elif command -v python3 >/dev/null 2>&1; then
  python3 - "$WORK_DIR" "$PKG_NAME" "$OUT_ZIP" <<'PY'
import os, sys, zipfile
work_dir, pkg_name, out_zip = sys.argv[1], sys.argv[2], sys.argv[3]
root = os.path.join(work_dir, pkg_name)
with zipfile.ZipFile(out_zip, "w", compression=zipfile.ZIP_DEFLATED) as zf:
    for dirpath, _, filenames in os.walk(root):
        for fn in filenames:
            full = os.path.join(dirpath, fn)
            rel = os.path.relpath(full, work_dir)
            zf.write(full, rel)
PY
else
  echo "Neither zip nor python3 is installed to package $OUT_ZIP" >&2
  exit 1
fi

echo "Created Android TV source bundle: $OUT_ZIP"
