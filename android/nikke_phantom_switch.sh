#!/system/bin/sh
# Turns the Phantom route on and off live, following the Magisk switch of 00_nikke_phantom_route.
# Module on  -> Phantom's libsodium in NIKKE and the module's route (DNS, 443 redirect, CA).
# Module off -> NIKKE's original libsodium and no route, so the official servers work again.
# Lives in /data/adb/service.d because Magisk does not run a disabled module's scripts.
MOD=/data/adb/modules/00_nikke_phantom_route
SOD=/data/adb/nikke_sodium
LOG=/data/local/tmp/nikke_phantom_switch.log

until [ "$(getprop sys.boot_completed)" = 1 ]; do sleep 2; done
sleep 20

enabled() { [ -d "$MOD" ] && [ ! -f "$MOD/disable" ] && [ ! -f "$MOD/remove" ]; }
libdir() { ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -1; }
sha() { sha256sum "$1" 2>/dev/null | cut -d' ' -f1; }

put_lib() {  # $1 = file to install as NIKKE's libsodium.so (never rm first)
  D=$(libdir); [ -n "$D" ] || return
  [ "$(sha "$D/libsodium.so")" = "$(sha "$1")" ] && return
  cp "$1" "$D/.s.new" && chown system:system "$D/.s.new" && chmod 755 "$D/.s.new" &&
    chcon u:object_r:apk_data_file:s0 "$D/.s.new" && mv -f "$D/.s.new" "$D/libsodium.so"
}

# Android keeps resolved names per network and no longer offers a command to clear them,
# so after a switch the active network is reconnected (a few seconds) to drop old addresses.
reconnect() {
  if [ "$(settings get global wifi_on)" = 1 ]; then svc wifi disable; sleep 2; svc wifi enable
  elif [ "$(settings get global mobile_data)" = 1 ]; then svc data disable; sleep 2; svc data enable; fi
}

turn_on() {
  D=$(libdir); CUR=$(sha "$D/libsodium.so")
  if [ "$CUR" = "$(sha $SOD/libsodium_orig.so)" ] || [ "$CUR" = "$(sha $SOD/libsodium_phantom.so)" ]; then
    put_lib $SOD/libsodium_phantom.so
  else
    echo "$(date) NIKKE was updated: run android/install.sh to patch its new libsodium" >> $LOG
  fi
  if ! pgrep -f "$MOD/service.sh" >/dev/null; then
    (setsid sh "$MOD/service.sh" </dev/null >/dev/null 2>&1 &)
  fi
  sleep 3; [ -n "$STATE" ] && reconnect
  echo "$(date) Phantom ON" >> $LOG
}

turn_off() {
  pkill -f "00_nikke_phantom_route/service.sh"
  pkill -f "busybox dnsd"
  pkill -f "nkdns /data/local/nk_dnsd.conf"
  S=$(grep -o '^SERVER=[0-9.]*' "$MOD/service.sh" | cut -d= -f2)
  R=$(grep -o '^REMOTE=[0-9.]*' "$MOD/service.sh" | cut -d= -f2)
  iptables -t nat -S OUTPUT | grep -F -e "${S:-x.x}" -e "${R:-x.x}" -e "127.0.0.1:5300" | sed 's/^-A/-D/' |
    while read -r r; do eval iptables -t nat $r; done
  ip6tables -S OUTPUT | grep -e "--dport 53" | grep REJECT | sed 's/^-A/-D/' |
    while read -r r; do eval ip6tables $r; done
  N=$(pidof netd | cut -d' ' -f1)
  nsenter -t "$N" -m -- grep -q nk_hosts /proc/self/mountinfo 2>/dev/null && nsenter -t "$N" -m -- umount /system/etc/hosts
  ip link del eth77 2>/dev/null; pkill -f "udhcpd /data/local/nk_net/dhcp.conf"
  [ -f /data/local/nk_net/ns ] && kill "$(cat /data/local/nk_net/ns)" 2>/dev/null; rm -rf /data/local/nk_net
  D=$(libdir); [ "$(sha "$D/libsodium.so")" = "$(sha $SOD/libsodium_phantom.so)" ] && put_lib $SOD/libsodium_orig.so
  [ -n "$STATE" ] && reconnect
  echo "$(date) Phantom OFF (official)" >> $LOG
}

STATE=""
while true; do
  if enabled; then NEW=on; else NEW=off; fi
  if [ "$NEW" != "$STATE" ]; then
    [ "$NEW" = on ] && turn_on || turn_off
    STATE=$NEW
  # The "phantom" command stops the module to change its server: start it again with the new one.
  elif [ "$NEW" = on ] && ! pgrep -f "$MOD/service.sh" >/dev/null; then
    (setsid sh "$MOD/service.sh" </dev/null >/dev/null 2>&1 &)
  fi
  sleep 3
done
