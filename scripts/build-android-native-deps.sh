#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
NATIVE_DEPS="$REPO_ROOT/.deps/android-native"
SRC_DIR="$NATIVE_DEPS/src"
BUILD_DIR="$NATIVE_DEPS/build"
INSTALL_DIR="$NATIVE_DEPS/install"

OPENSSL_VERSION="3.6.5"
OPENSSL_URL="https://github.com/openssl/openssl/releases/download/openssl-${OPENSSL_VERSION}/openssl-${OPENSSL_VERSION}.tar.gz"
OPENSSL_SHA256="a2157c2830efdec3788939b00c9b0638306d3f0bbb76dc4832ee503bb397df98"

LIBPLIST_VERSION="2.7.0"
LIBPLIST_URL="https://github.com/libimobiledevice/libplist/releases/download/${LIBPLIST_VERSION}/libplist-${LIBPLIST_VERSION}.tar.bz2"
LIBPLIST_SHA256="7ac42301e896b1ebe3c654634780c82baa7cb70df8554e683ff89f7c2643eb8b"

ALAC_COMMIT="c38887c5c5e64a4b31108733bd79ca9b2496d987"
ALAC_URL="https://github.com/macosforge/alac/archive/${ALAC_COMMIT}.tar.gz"
ALAC_SHA256="98635ece42fb1c3fceb75eaa4b5164d866e09f0195b3e7ec4085f1123c5e272f"

UXPLAY_COMMIT="dcbeb072d537521037d9a3f99e9ce00cf0a93b71"
UXPLAY_URL="https://github.com/FDH2/UxPlay.git"

SCRCPY_SERVER_VERSION="5.1"
SCRCPY_SERVER_URL="https://github.com/Genymobile/scrcpy/releases/download/v${SCRCPY_SERVER_VERSION}/scrcpy-server-v${SCRCPY_SERVER_VERSION}"
SCRCPY_SERVER_SHA256="7adb82c9634e015df3b34d7eef44a2a0fde4cd2a5d302a886e438e47f15c1739"

mkdir -p "$SRC_DIR" "$BUILD_DIR" "$INSTALL_DIR"

resolve_ndk() {
  for candidate in \
    "${ANDROID_HOME:-}/ndk/27.2.12479018" \
    "${ANDROID_NDK_HOME:-}" \
    "${ANDROID_NDK_ROOT:-}" \
    "$REPO_ROOT/.deps/android/sdk/ndk/27.2.12479018"; do
    if [[ -n "$candidate" && -d "$candidate/toolchains/llvm/prebuilt" ]]; then
      echo "$candidate"
      return 0
    fi
  done
  echo "Android NDK 27.2.12479018 not found. Set ANDROID_NDK_ROOT or run scripts/setup-android-toolchain.ps1." >&2
  return 1
}

NDK_DIR="$(resolve_ndk)"
if command -v cygpath >/dev/null 2>&1; then
  NDK_DIR="$(cygpath -u "$NDK_DIR")"
fi

case "$(uname -s)" in
  MINGW*|MSYS*|CYGWIN*) NDK_HOST="windows-x86_64" ;;
  Darwin*)              NDK_HOST="darwin-x86_64" ;;
  *)                    NDK_HOST="linux-x86_64" ;;
esac

TOOLCHAIN_BIN="$NDK_DIR/toolchains/llvm/prebuilt/$NDK_HOST/bin"
if [[ ! -d "$TOOLCHAIN_BIN" ]]; then
  echo "NDK LLVM toolchain dir not found: $TOOLCHAIN_BIN" >&2
  exit 1
fi

export ANDROID_NDK_ROOT="$NDK_DIR"
export ANDROID_NDK_HOME="$NDK_DIR"
export PATH="$TOOLCHAIN_BIN:$PATH"

fetch_verified() {
  local url="$1"
  local dest="$2"
  local expected_sha="$3"
  if [[ -f "$dest" ]]; then
    local actual
    actual="$(sha256sum "$dest" | awk '{print $1}')"
    if [[ "$actual" == "$expected_sha" ]]; then
      return 0
    fi
    rm -f "$dest"
  fi
  echo "Downloading $(basename "$dest")..."
  curl --retry 3 -fsSL -L "$url" -o "$dest"
  echo "${expected_sha}  ${dest}" | sha256sum -c -
}

# 1. Pinned UxPlay 1.74 checkout
UXPLAY_DIR="$REPO_ROOT/.deps/UxPlay"
if [[ ! -f "$UXPLAY_DIR/lib/raop.c" ]]; then
  echo "Cloning pinned UxPlay 1.74 ($UXPLAY_COMMIT)..."
  git clone "$UXPLAY_URL" "$UXPLAY_DIR"
  git -C "$UXPLAY_DIR" checkout "$UXPLAY_COMMIT"
fi
actual_uxplay="$(git -C "$UXPLAY_DIR" rev-parse HEAD)"
if [[ "$actual_uxplay" != "$UXPLAY_COMMIT" ]]; then
  echo "UxPlay HEAD ($actual_uxplay) != pinned commit ($UXPLAY_COMMIT)" >&2
  exit 1
fi

# 2. Pinned libplist 2.7.0 source (compiled directly by NDK CMake as LGPL libplist-2.0.so)
LIBPLIST_TAR="$SRC_DIR/libplist-${LIBPLIST_VERSION}.tar.bz2"
LIBPLIST_OUT="$SRC_DIR/libplist-${LIBPLIST_VERSION}"
fetch_verified "$LIBPLIST_URL" "$LIBPLIST_TAR" "$LIBPLIST_SHA256"
if [[ ! -f "$LIBPLIST_OUT/src/plist.c" ]]; then
  rm -rf "$LIBPLIST_OUT"
  tar -xjf "$LIBPLIST_TAR" -C "$SRC_DIR"
fi

# 3. Pinned Apple ALAC reference codec (Apache-2.0)
ALAC_TAR="$SRC_DIR/alac.tar.gz"
ALAC_OUT="$SRC_DIR/alac"
fetch_verified "$ALAC_URL" "$ALAC_TAR" "$ALAC_SHA256"
if [[ ! -f "$ALAC_OUT/codec/ALACDecoder.cpp" ]]; then
  rm -rf "$ALAC_OUT" "$SRC_DIR/alac-${ALAC_COMMIT}"
  tar -xzf "$ALAC_TAR" -C "$SRC_DIR"
  mv "$SRC_DIR/alac-${ALAC_COMMIT}" "$ALAC_OUT"
fi

# 4. Pinned OpenSSL 3.6.5 source & per-ABI static cross-compile
OPENSSL_TAR="$SRC_DIR/openssl-${OPENSSL_VERSION}.tar.gz"
OPENSSL_SRC="$SRC_DIR/openssl-${OPENSSL_VERSION}"
fetch_verified "$OPENSSL_URL" "$OPENSSL_TAR" "$OPENSSL_SHA256"
if [[ ! -f "$OPENSSL_SRC/Configure" ]]; then
  rm -rf "$OPENSSL_SRC"
  tar -xzf "$OPENSSL_TAR" -C "$SRC_DIR"
fi

if [[ $# -gt 0 ]]; then
  ABIS=("$@")
else
  ABIS=("armeabi-v7a" "arm64-v8a" "x86_64")
fi

CPU_JOBS="$(nproc 2>/dev/null || echo 4)"

build_openssl_abi() {
  local abi="$1"
  local target=""
  case "$abi" in
    armeabi-v7a) target="android-arm" ;;
    arm64-v8a)   target="android-arm64" ;;
    x86)         target="android-x86" ;;
    x86_64)      target="android-x86_64" ;;
    *)
      echo "Unsupported ABI: $abi" >&2
      exit 1
      ;;
  esac

  local prefix="$INSTALL_DIR/$abi"
  if [[ -f "$prefix/lib/libcrypto.a" && -f "$prefix/lib/libssl.a" && -f "$prefix/include/openssl/evp.h" ]]; then
    echo "OpenSSL ${OPENSSL_VERSION} ($abi) already staged at $prefix"
    return 0
  fi

  local work="/tmp/mirrordeck-openssl-$abi"
  local stage_prefix="/tmp/mirrordeck-openssl-out-$abi"
  rm -rf "$work" "$stage_prefix" "$prefix"
  mkdir -p "$work" "$stage_prefix" "$prefix"

  echo "Building OpenSSL ${OPENSSL_VERSION} for Android $abi ($target, API 26)..."
  tar -xzf "$OPENSSL_TAR" -C "$work"
  (
    cd "$work/openssl-${OPENSSL_VERSION}"
    perl ./Configure "$target" \
      -D__ANDROID_API__=26 \
      --libdir=lib \
      no-shared \
      no-tests \
      no-ui-console \
      no-dso \
      --prefix="$stage_prefix" \
      --openssldir="$stage_prefix/ssl"
    make -j"$CPU_JOBS" build_libs
    make install_dev
  )
  cp -a "$stage_prefix"/. "$prefix"/
  rm -rf "$work" "$stage_prefix"
}

for abi in "${ABIS[@]}"; do
  build_openssl_abi "$abi"
done

# 5. Pinned Genymobile scrcpy-server 5.1 asset (Apache-2.0)
ASSETS_DIR="$NATIVE_DEPS/assets"
SCRCPY_SERVER_DEST="$ASSETS_DIR/scrcpy-server"
SCRCPY_LOCAL_CACHE="$REPO_ROOT/.deps/scrcpy-win64-v${SCRCPY_SERVER_VERSION}/scrcpy-server"
mkdir -p "$ASSETS_DIR"
if [[ -f "$SCRCPY_LOCAL_CACHE" ]]; then
  actual_local="$(sha256sum "$SCRCPY_LOCAL_CACHE" | awk '{print $1}')"
  if [[ "$actual_local" == "$SCRCPY_SERVER_SHA256" ]]; then
    cp -f "$SCRCPY_LOCAL_CACHE" "$SCRCPY_SERVER_DEST"
  fi
fi
fetch_verified "$SCRCPY_SERVER_URL" "$SCRCPY_SERVER_DEST" "$SCRCPY_SERVER_SHA256"

echo "Android native dependencies staged cleanly under $NATIVE_DEPS"
