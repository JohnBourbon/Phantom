#!/usr/bin/env bash
# Re-apply the NIKKE -> Phantom fix on a rooted Android phone after a GAME UPDATE.
# Run from Git Bash on the PC with the phone connected over ADB.
#   ./install.sh            pull the new libsodium, patch it, install it
#   ./install.sh --restore  put the original libsodium back
set -euo pipefail
export MSYS_NO_PATHCONV=1
ADB="${ADB:-adb}"
DEV="${DEV:-}"  # adb serial; empty = the only connected device
HERE="$(cd "$(dirname "$0")" && pwd)"
# adb and python on Windows need a Windows path, not /e/...
command -v cygpath >/dev/null 2>&1 && HERE="$(cygpath -m "$HERE")"
a() { if [ -n "$DEV" ]; then "$ADB" -s "$DEV" "$@"; else "$ADB" "$@"; fi; }
LIBDIR_CMD='ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64'

a shell "su -c 'am force-stop com.proximabeta.nikke'"

if [ "${1:-}" = "--restore" ]; then
  SRC=/data/adb/nikke_sodium/libsodium_orig.so
else
  # 1) pull the stock lib of the currently installed version
  a shell "su -c 'cp \$($LIBDIR_CMD)/libsodium.so /data/local/tmp/ls.so; chmod 644 /data/local/tmp/ls.so'"
  a pull /data/local/tmp/ls.so "$HERE/libsodium_orig.so"
  # 2) patch it on the PC
  python -I "$HERE/patch_libsodium.py" "$HERE/libsodium_orig.so" "$HERE/libsodium_phantom.so"
  a push "$HERE/libsodium_orig.so"   /data/local/tmp/libsodium_orig.so
  a push "$HERE/libsodium_phantom.so" /data/local/tmp/libsodium_phantom.so
  a shell "su -c 'mkdir -p /data/adb/nikke_sodium; cp /data/local/tmp/libsodium_orig.so /data/local/tmp/libsodium_phantom.so /data/adb/nikke_sodium/; cp /data/adb/nikke_sodium/libsodium_phantom.so /data/adb/nikke_sodium/libsodium.so'"
  SRC=/data/adb/nikke_sodium/libsodium_phantom.so
fi

# 3) swap it in SAFELY: copy next to it first, then rename over it (NEVER rm first —
#    on an incfs install rm works but creating a file fails, leaving the game with no lib).
a shell "su -mm -c 'D=\$($LIBDIR_CMD); cp $SRC \$D/.s.new && chown system:system \$D/.s.new && chmod 755 \$D/.s.new && chcon u:object_r:apk_data_file:s0 \$D/.s.new && mv -f \$D/.s.new \$D/libsodium.so && sha256sum \$D/libsodium.so'"
echo "Done. If it said 'Permission denied' the install is on incfs: see README (reinstall section)."
