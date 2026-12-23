#!/usr/bin/env bash
# Instala o APK num Android virtual, abre cada aba e falha se o aplicativo quebrar.
set -euo pipefail
mkdir -p telas
adb install -r android/app/build/outputs/apk/debug/app-debug.apk
adb logcat -c
for aba in 0 1 2; do
  adb shell am force-stop br.oplmanager
  adb shell am start -W -n br.oplmanager/.MainActivity --ei aba "$aba"
  sleep 8
  adb exec-out screencap -p > "telas/aba-$aba.png"
  adb shell pidof br.oplmanager
done
adb logcat -d > telas/logcat.txt
if grep -A20 "FATAL EXCEPTION" telas/logcat.txt; then
  exit 1
fi
