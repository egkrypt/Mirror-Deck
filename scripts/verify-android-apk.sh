#!/usr/bin/env bash
set -euo pipefail

mode="debug"
if [[ "${1:-}" == "--release" ]]; then
  mode="release"
  shift
fi

apk="${1:-}"
if [[ -z "$apk" || ! -f "$apk" ]]; then
  echo "Usage: bash scripts/verify-android-apk.sh [--release] <path-to-apk>" >&2
  exit 2
fi

list_entries() {
  if command -v jar >/dev/null 2>&1; then
    jar tf "$apk"
  elif command -v unzip >/dev/null 2>&1; then
    unzip -Z1 "$apk"
  else
    echo "Neither jar nor unzip is available to inspect $apk" >&2
    exit 1
  fi
}

entries="$(list_entries | tr -d '\r')"

require_entry() {
  local needle="$1"
  if ! grep -Fxq "$needle" <<<"$entries"; then
    echo "Missing required APK entry: $needle" >&2
    exit 1
  fi
}

require_entry "lib/armeabi-v7a/libmirrordeck_airplay.so"
require_entry "lib/arm64-v8a/libmirrordeck_airplay.so"
require_entry "lib/armeabi-v7a/libplist-2.0.so"
require_entry "lib/arm64-v8a/libplist-2.0.so"
if [[ "$mode" == "debug" ]]; then
  require_entry "lib/x86_64/libmirrordeck_airplay.so"
  require_entry "lib/x86_64/libplist-2.0.so"
fi

profile_count="$(grep -Ec '^assets/profiles/[^/]+\.json$' <<<"$entries" || true)"
if [[ "$profile_count" -lt 11 ]]; then
  echo "Expected at least 11 VR profiles under assets/profiles/, found $profile_count" >&2
  exit 1
fi
require_entry "assets/profiles/quest-3.json"
require_entry "assets/profiles/pico-4.json"
require_entry "assets/scrcpy-server"

aapt2_bin=""
if command -v aapt2 >/dev/null 2>&1; then
  aapt2_bin="$(command -v aapt2)"
elif [[ -n "${ANDROID_HOME:-}" ]]; then
  aapt2_bin="$(find "$ANDROID_HOME/build-tools" -maxdepth 2 \( -name 'aapt2' -o -name 'aapt2.exe' \) 2>/dev/null | sort -V | tail -n 1 || true)"
fi

if [[ -z "$aapt2_bin" || ! -f "$aapt2_bin" ]]; then
  echo "aapt2 not found on PATH or under ANDROID_HOME/build-tools" >&2
  exit 1
fi

badging="$("$aapt2_bin" dump badging "$apk" | tr -d '\r')"
xmltree="$("$aapt2_bin" dump xmltree "$apk" --file AndroidManifest.xml | tr -d '\r')"

grep -Fq "package: name='com.krypttechnologies.mirrordeck.tv'" <<<"$badging" || { echo "Unexpected package name in badging" >&2; exit 1; }
grep -Fq "versionCode='1020003'" <<<"$badging" || { echo "Missing versionCode 1020003 in badging" >&2; exit 1; }
grep -Fq "versionName='1.2.0-beta.3'" <<<"$badging" || { echo "Missing versionName 1.2.0-beta.3 in badging" >&2; exit 1; }
grep -Fq "targetSdkVersion:'34'" <<<"$badging" || { echo "Missing targetSdkVersion 34 in badging" >&2; exit 1; }
grep -Eq "banner='res/" <<<"$badging" || { echo "Missing Android TV banner in badging" >&2; exit 1; }
grep -Fq "leanback-launchable-activity:" <<<"$badging" || { echo "Missing leanback-launchable-activity in badging" >&2; exit 1; }
grep -Fq "android.intent.category.LEANBACK_LAUNCHER" <<<"$xmltree" || { echo "Missing LEANBACK_LAUNCHER in AndroidManifest.xml" >&2; exit 1; }
grep -Fq "uses-feature-not-required: name='android.hardware.touchscreen'" <<<"$badging" || { echo "android.hardware.touchscreen must be required=false" >&2; exit 1; }
grep -Fq "uses-feature-not-required: name='android.hardware.wifi'" <<<"$badging" || { echo "android.hardware.wifi must be required=false" >&2; exit 1; }
grep -Eq 'foregroundServiceType.*=.*(mediaPlayback|0x0*2)' <<<"$xmltree" || { echo "Missing mediaPlayback foregroundServiceType in AndroidManifest.xml" >&2; exit 1; }
if grep -Eq 'usesCleartextTraffic.*=.*true' <<<"$xmltree"; then
  echo "usesCleartextTraffic must not be globally true in AndroidManifest.xml" >&2
  exit 1
fi

echo "Verified Android TV APK ($mode): $apk ($profile_count VR profiles, armeabi-v7a + arm64-v8a + API 34 Leanback OK)"
