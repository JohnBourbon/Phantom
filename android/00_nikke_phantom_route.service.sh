#!/system/bin/sh
# NIKKE -> Phantom server on the local network (rooted phone, NIKKE in the Magisk DenyList).
# The DenyList hides module files from NIKKE, so hosts and the Phantom CA are injected into
# NIKKE's own mount namespace with nsenter, and port 443 is redirected to the server's port.
MODDIR=${0%/*}
SERVER=                 # REQUIRED: your Phantom server's LAN IP, e.g. 192.168.1.50
PORT=8443               # its HTTPS port
DNS_PORT=5300           # its DNS (NIKKE domains -> SERVER, the rest forwarded)
REMOTE=                 # optional: public IP of your relay for mobile data (its 8443 tunnels to SERVER)
CA="$MODDIR/system/etc/security/cacerts/eeb98093.0"
CERT_DIR=/apex/com.android.conscrypt/cacerts
while [ "$(getprop sys.boot_completed)" != "1" ]; do sleep 2; done
if ! echo "$SERVER" | grep -qE '^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$'; then
  echo "$(date) SERVER is not set: edit $MODDIR/service.sh" >> /data/local/tmp/nikke_phantom_route.log
  exit 0
fi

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
  # Wi-Fi (home): the server's own DNS.
  iptables -t nat -C OUTPUT -o wlan0 -p $p --dport 53 -j DNAT --to-destination $SERVER:$DNS_PORT 2>/dev/null || \
    iptables -t nat -A OUTPUT -o wlan0 -p $p --dport 53 -j DNAT --to-destination $SERVER:$DNS_PORT
done
# IPv6 DNS servers would bypass these IPv4 redirects and there is no IPv6 NAT table, so IPv6 DNS
# is refused and Android falls back to the IPv4 servers: all of it on Wi-Fi, NIKKE's names on mobile data.
for p in udp tcp; do
  ip6tables -C OUTPUT -o wlan0 -p $p --dport 53 -j REJECT 2>/dev/null || ip6tables -A OUTPUT -o wlan0 -p $p --dport 53 -j REJECT
done
if [ -n "$REMOTE" ]; then
  # Mobile data: the relay's port 53 only answers the home IP, so NIKKE's names are answered on the phone
  # (busybox dnsd) and only DNS queries for those exact names go to it; everything else resolves normally.
  NAMES="aws-na-dr.intlgame.com aws-na.intlgame.com common-web.intlgame.com data-aws-na.intlgame.com li-sg.intlgame.com sg-vas.intlgame.com global-lobby.nikke-kr.com hmt-lobby.nikke-kr.com jp-lobby.nikke-kr.com kr-lobby.nikke-kr.com sea-lobby.nikke-kr.com us-lobby.nikke-kr.com na-community.playerinfinite.com www.jupiterlauncher.com"
  : > /data/local/nk_dnsd.conf
  for n in $NAMES; do echo "$n $REMOTE" >> /data/local/nk_dnsd.conf; done
  pkill -f "busybox dnsd" 2>/dev/null
  /data/adb/magisk/busybox dnsd -d -i 127.0.0.1 -p 5300 -t 60 -c /data/local/nk_dnsd.conf
  for h in '|096177732d6e612d647208696e746c67616d6503636f6d00|' '|066177732d6e6108696e746c67616d6503636f6d00|' '|0a636f6d6d6f6e2d77656208696e746c67616d6503636f6d00|' '|0b646174612d6177732d6e6108696e746c67616d6503636f6d00|' '|056c692d736708696e746c67616d6503636f6d00|' '|0673672d76617308696e746c67616d6503636f6d00|' '|0c676c6f62616c2d6c6f626279086e696b6b652d6b7203636f6d00|' '|09686d742d6c6f626279086e696b6b652d6b7203636f6d00|' '|086a702d6c6f626279086e696b6b652d6b7203636f6d00|' '|086b722d6c6f626279086e696b6b652d6b7203636f6d00|' '|097365612d6c6f626279086e696b6b652d6b7203636f6d00|' '|0875732d6c6f626279086e696b6b652d6b7203636f6d00|' '|0c6e612d636f6d6d756e6974790e706c61796572696e66696e69746503636f6d00|' '|037777770f6a7570697465726c61756e6368657203636f6d00|'; do
    iptables -t nat -C OUTPUT ! -o wlan0 -p udp --dport 53 -m string --algo bm --hex-string "$h" -j DNAT --to-destination 127.0.0.1:5300 2>/dev/null || \
      iptables -t nat -A OUTPUT ! -o wlan0 -p udp --dport 53 -m string --algo bm --hex-string "$h" -j DNAT --to-destination 127.0.0.1:5300
    ip6tables -C OUTPUT ! -o wlan0 -p udp --dport 53 -m string --algo bm --hex-string "$h" -j REJECT 2>/dev/null || \
      ip6tables -A OUTPUT ! -o wlan0 -p udp --dport 53 -m string --algo bm --hex-string "$h" -j REJECT
  done
  iptables -t nat -C OUTPUT -p tcp -d $REMOTE --dport 443 -j DNAT --to-destination $REMOTE:$PORT 2>/dev/null || \
    iptables -t nat -A OUTPUT -p tcp -d $REMOTE --dport 443 -j DNAT --to-destination $REMOTE:$PORT
fi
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
