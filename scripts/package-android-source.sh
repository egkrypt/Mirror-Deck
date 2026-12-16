#!/usr/bin/env bash
set -euo pipefail

VERSION="${1:-1.2.0-beta.2}"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
OUT_DIR="${2:-$REPO_ROOT/artifacts/1.2/android-tv}"
OUT_ZIP="$OUT_DIR/MirrorDeck-${VERSION}-android-source.zip"

NATIVE_DEPS="$REPO_ROOT/.deps/android-native"
UXPLAY_DIR="$REPO_ROOT/.deps/UxPlay"

mkdir -p "$OUT_DIR"

WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

PKG_NAME="MirrorDeck-${VERSION}-android-source"
STAGE="$WORK_DIR/$PKG_NAME"
TP_STAGE="$STAGE/third_party"
mkdir -p "$STAGE" "$TP_STAGE"

git -C "$REPO_ROOT" archive --format=tar HEAD | tar -xf - -C "$STAGE"

if [[ -d "$UXPLAY_DIR/.git" ]]; then
  mkdir -p "$TP_STAGE/UxPlay"
  git -C "$UXPLAY_DIR" archive --format=tar HEAD | tar -xf - -C "$TP_STAGE/UxPlay"
else
  echo "Error: missing pinned UxPlay checkout at $UXPLAY_DIR" >&2
  exit 1
fi

for archive in \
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

cp -f "$REPO_ROOT/LICENSE" "$STAGE/LICENSE"
cp -f "$REPO_ROOT/THIRD_PARTY_NOTICES_ANDROID.md" "$STAGE/THIRD_PARTY_NOTICES_ANDROID.md"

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
