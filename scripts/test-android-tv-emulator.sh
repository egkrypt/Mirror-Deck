#!/usr/bin/env bash
set -euo pipefail
package=com.krypttechnologies.mirrordeck.tv
apk_dir="$1/outputs/apk"
test "$(adb shell getprop ro.build.version.sdk | tr -d '\r')" = 34
adb shell pm list features | grep -F 'android.software.leanback'
adb install -r "$apk_dir/debug/app-debug.apk"
adb install -r -t "$apk_dir/androidTest/debug/app-debug-androidTest.apk"
trap 'adb shell am force-stop "$package"' EXIT
adb logcat -c
# am instrument can exit successfully even when a test failed.
adb shell am instrument -w "$package.test/androidx.test.runner.AndroidJUnitRunner" > instrumentation.txt
if ! grep -Eq '^OK \([1-9][0-9]* tests?\)' instrumentation.txt; then
  grep -E '(^FAILURES|Tests run:|^INSTRUMENTATION_|Exception:|AssertionError|Error:)' instrumentation.txt | head -30 || true
  exit 1
fi
grep -E '^OK ' instrumentation.txt
adb shell am start -W -n "$package/.MainActivity"
sleep 5
adb shell pidof "$package" >/dev/null
adb shell dumpsys activity activities | grep -E "(mResumedActivity|topResumedActivity).*mirrordeck.tv/.MainActivity"
adb exec-out screencap -p > emulator-tv-home.png
test -s emulator-tv-home.png
# Keep raw logs local to the temporary emulator.
if adb logcat -d | grep -Ei 'FATAL EXCEPTION|NFANDROID|mirrordeck_tv_master' >/dev/null; then
  echo "Emulator reported a crash or sensitive log output." >&2
  exit 1
fi
adb shell am force-stop "$package"
sleep 1
if adb shell pidof "$package" >/dev/null; then exit 1; fi
