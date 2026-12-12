#!/system/bin/sh
# NIKKE -> Phantom server on the local network (rooted phone, NIKKE in the Magisk DenyList).
# The DenyList hides module files from NIKKE, so hosts and the Phantom CA are injected into
# NIKKE's own mount namespace with nsenter, and port 443 is redirected to the server's port.
MODDIR=${0%/*}
SERVER=192.168.100.56   # Phantom server (Pixel on the LAN)
PORT=8443               # its HTTPS port
DNS_PORT=5300           # its DNS (NIKKE domains -> SERVER, the rest forwarded)
CA="$MODDIR/system/etc/security/cacerts/eeb98093.0"
CERT_DIR=/apex/com.android.conscrypt/cacerts
while [ "$(getprop sys.boot_completed)" != "1" ]; do sleep 2; done

sed "s/SERVER_IP/$SERVER/" "$MODDIR/system/etc/hosts.tmpl" > /data/local/nk_hosts
chmod 644 /data/local/nk_hosts; chcon u:object_r:system_file:s0 /data/local/nk_hosts
rm -rf /data/local/nk_cacerts; mkdir -p /data/local/nk_cacerts
cp -af "$CERT_DIR"/. /data/local/nk_cacerts/ 2>/dev/null
cp -f "$CA" /data/local/nk_cacerts/; chmod 644 /data/local/nk_cacerts/*
chcon -R u:object_r:system_file:s0 /data/local/nk_cacerts

iptables -t nat -C OUTPUT -p tcp -d $SERVER --dport 443 -j DNAT --to-destination $SERVER:$PORT 2>/dev/null || \
  iptables -t nat -A OUTPUT -p tcp -d $SERVER --dport 443 -j DNAT --to-destination $SERVER:$PORT

# Android resolves names in netd, not inside the app, so the phone's DNS goes to the server's DNS.
settings put global private_dns_mode off
for p in udp tcp; do
  iptables -t nat -C OUTPUT -p $p --dport 53 -j DNAT --to-destination $SERVER:$DNS_PORT 2>/dev/null || \
    iptables -t nat -A OUTPUT -p $p --dport 53 -j DNAT --to-destination $SERVER:$DNS_PORT
done
# drop names already cached with the official addresses
for n in $(seq 99 200); do
  ndc resolver flushnet "$n" >/dev/null 2>&1
done

inject_nikke() {
  T="$1"
  nsenter -t "$T" -m -- grep -q "nk_hosts" /proc/self/mountinfo 2>/dev/null || \
    nsenter -t "$T" -m -- mount --bind /data/local/nk_hosts /system/etc/hosts 2>/dev/null
  for D in /system/etc/security/cacerts "$CERT_DIR"; do
    nsenter -t "$T" -m -- test -r "$D/eeb98093.0" 2>/dev/null && continue
    nsenter -t "$T" -m -- mount -t tmpfs -o mode=755,context=u:object_r:system_file:s0 tmpfs "$D" 2>/dev/null || return 1
    nsenter -t "$T" -m -- cp -af /data/local/nk_cacerts/. "$D"/ 2>/dev/null
  done
  return 0
}
DONE=""
while true; do
  for T in $(pidof com.proximabeta.nikke 2>/dev/null); do
    case " $DONE " in *" $T "*) continue;; esac
    inject_nikke "$T" && DONE="$DONE $T"
  done
  sleep 0.3
done
