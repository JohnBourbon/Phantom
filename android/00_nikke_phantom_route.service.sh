#!/system/bin/sh
# NIKKE -> Phantom (rooted Android, NIKKE in Magisk DenyList so ACE can't see root).
# DenyList unmounts module files for NIKKE, so routing is done without module mounts:
#  1) DNS of the whole phone -> VPS dnsmasq (lobby/intlgame -> Phantom). Global iptables,
#     no race: NIKKE can never resolve the official login servers.
#  2) hosts (cloud.nikke-kr.com etc.) + Phantom CA injected into NIKKE's own namespace.
#  libsodium.so in the app lib dir is replaced in place with the Phantom-key build
#  (/data/adb/nikke_sodium/libsodium.so; original: libsodium_orig.so) - redo after game updates.
MODDIR=${0%/*}
VPS=YOUR_RELAY_IP
CA="$MODDIR/system/etc/security/cacerts/a157f8bd.0"
CERT_DIR=/apex/com.android.conscrypt/cacerts
while [ "$(getprop sys.boot_completed)" != "1" ]; do sleep 2; done
cp -f "$MODDIR/system/etc/hosts" /data/local/nk_hosts; chmod 644 /data/local/nk_hosts
chcon u:object_r:system_file:s0 /data/local/nk_hosts
# stock system CAs + Phantom CA (copied before NIKKE's namespace loses the module mount)
rm -rf /data/local/nk_cacerts; mkdir -p /data/local/nk_cacerts
cp -af /apex/com.android.conscrypt/cacerts/. /data/local/nk_cacerts/ 2>/dev/null
cp -f "$CA" /data/local/nk_cacerts/a157f8bd.0; chmod 644 /data/local/nk_cacerts/*
chcon -R u:object_r:system_file:s0 /data/local/nk_cacerts

dns_redirect() {
  for p in udp tcp; do
    iptables -t nat -C OUTPUT -p $p --dport 53 -j DNAT --to-destination $VPS:53 2>/dev/null || \
    iptables -t nat -A OUTPUT -p $p --dport 53 -j DNAT --to-destination $VPS:53
  done
}
dns_redirect

inject_nikke() {
  T="$1"
  nsenter -t "$T" -m -- grep -q "nk_hosts" /proc/self/mountinfo 2>/dev/null || \
    nsenter -t "$T" -m -- mount --bind /data/local/nk_hosts /system/etc/hosts 2>/dev/null
  for D in /system/etc/security/cacerts "$CERT_DIR"; do
    nsenter -t "$T" -m -- test -r "$D/a157f8bd.0" 2>/dev/null && continue
    nsenter -t "$T" -m -- mount -t tmpfs -o mode=755,context=u:object_r:system_file:s0 tmpfs "$D" 2>/dev/null || return 1
    nsenter -t "$T" -m -- cp -af /data/local/nk_cacerts/. "$D"/ 2>/dev/null
  done
  return 0
}

settings put global private_dns_mode off
dns_redirect
# flush netd's DNS cache so the redirect applies immediately
ndc resolver flushdefaultif >/dev/null 2>&1; svc wifi disable; sleep 2; svc wifi enable
DONE=""
while true; do
  for T in $(pidof com.proximabeta.nikke 2>/dev/null); do
    case " $DONE " in *" $T "*) continue;; esac
    inject_nikke "$T" && DONE="$DONE $T"
  done
  sleep 0.3
done
