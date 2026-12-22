#!/system/bin/sh
# NIKKE -> Phantom server on the local network (rooted phone, NIKKE in the Magisk DenyList).
# The DenyList hides module files from NIKKE, so hosts and the Phantom CA are injected into
# NIKKE's own mount namespace with nsenter, and port 443 is redirected to the server's port.
MODDIR=${0%/*}
SERVER=                 # REQUIRED: your Phantom server's LAN IP, e.g. 192.168.1.50
PORT=8443               # its HTTPS port
DNS_PORT=5300           # its DNS (used by the README setup; the module answers NIKKE names itself)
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
cp -f "$MODDIR"/system/etc/security/cacerts/*.[0-9] /data/local/nk_cacerts/; chmod 644 /data/local/nk_cacerts/*
chcon -R u:object_r:system_file:s0 /data/local/nk_cacerts

iptables -t nat -C OUTPUT -p tcp -d $SERVER --dport 443 -j DNAT --to-destination $SERVER:$PORT 2>/dev/null || \
  iptables -t nat -A OUTPUT -p tcp -d $SERVER --dport 443 -j DNAT --to-destination $SERVER:$PORT

# Android resolves names in netd, not inside the app. Only DNS queries for NIKKE's own names are
# redirected, to a tiny DNS on the phone (nkdns), so every other name resolves normally on
# any network (home Wi-Fi, other Wi-Fi, mobile data). Those names point to SERVER at home and to
# REMOTE (the relay) anywhere else.
settings put global private_dns_mode off
NAMES="aws-na-dr.intlgame.com aws-na.intlgame.com common-web.intlgame.com data-aws-na.intlgame.com li-sg.intlgame.com sg-vas.intlgame.com global-lobby.nikke-kr.com hmt-lobby.nikke-kr.com jp-lobby.nikke-kr.com kr-lobby.nikke-kr.com sea-lobby.nikke-kr.com us-lobby.nikke-kr.com na-community.playerinfinite.com www.jupiterlauncher.com"
for h in '|096177732d6e612d647208696e746c67616d6503636f6d00|' '|066177732d6e6108696e746c67616d6503636f6d00|' '|0a636f6d6d6f6e2d77656208696e746c67616d6503636f6d00|' '|0b646174612d6177732d6e6108696e746c67616d6503636f6d00|' '|056c692d736708696e746c67616d6503636f6d00|' '|0673672d76617308696e746c67616d6503636f6d00|' '|0c676c6f62616c2d6c6f626279086e696b6b652d6b7203636f6d00|' '|09686d742d6c6f626279086e696b6b652d6b7203636f6d00|' '|086a702d6c6f626279086e696b6b652d6b7203636f6d00|' '|086b722d6c6f626279086e696b6b652d6b7203636f6d00|' '|097365612d6c6f626279086e696b6b652d6b7203636f6d00|' '|0875732d6c6f626279086e696b6b652d6b7203636f6d00|' '|0c6e612d636f6d6d756e6974790e706c61796572696e66696e69746503636f6d00|' '|037777770f6a7570697465726c61756e6368657203636f6d00|'; do
  iptables -t nat -C OUTPUT -p udp --dport 53 -m string --algo bm --hex-string "$h" -j DNAT --to-destination 127.0.0.1:5300 2>/dev/null || \
    iptables -t nat -A OUTPUT -p udp --dport 53 -m string --algo bm --hex-string "$h" -j DNAT --to-destination 127.0.0.1:5300
  # IPv6 DNS would bypass the IPv4 redirect (no IPv6 NAT table): refuse it only for these names.
  ip6tables -C OUTPUT -p udp --dport 53 -m string --algo bm --hex-string "$h" -j REJECT 2>/dev/null || \
    ip6tables -A OUTPUT -p udp --dport 53 -m string --algo bm --hex-string "$h" -j REJECT
done
if [ -n "$REMOTE" ]; then
  iptables -t nat -C OUTPUT -p tcp -d $REMOTE --dport 443 -j DNAT --to-destination $REMOTE:$PORT 2>/dev/null || \
    iptables -t nat -A OUTPUT -p tcp -d $REMOTE --dport 443 -j DNAT --to-destination $REMOTE:$PORT
fi

# At home when SERVER is on the Wi-Fi's own subnet (reached directly, not through a gateway).
# Prints nothing while there is no network at all (Wi-Fi reconnecting): keep the current route then.
target() {
  # Server running on this same phone: always local.
  [ "$SERVER" = "127.0.0.1" ] && { echo "$SERVER"; return; }
  if ip route get "$SERVER" 2>/dev/null | grep -q "dev wlan0" && ! ip route get "$SERVER" 2>/dev/null | grep -q " via "; then
    echo "$SERVER"
  elif ip route get 1.1.1.1 >/dev/null 2>&1; then
    echo "$REMOTE"
  fi
}
TARGET=none
PENDING=""
PENDING_COUNT=0
update_dns() {
  NEW=$(target)
  [ -z "$NEW" ] && return
  [ "$NEW" = "$TARGET" ] && { PENDING=""; return; }
  # Switching while NIKKE runs breaks its session (it caches the addresses it got): wait until it closes.
  # A Wi-Fi blip is not a move either: the new network must hold for 3 checks (~9 s) in a row.
  if [ "$TARGET" != "none" ]; then
    pidof com.proximabeta.nikke >/dev/null 2>&1 && { PENDING=""; return; }
    if [ "$NEW" = "$PENDING" ]; then PENDING_COUNT=$((PENDING_COUNT+1)); else PENDING=$NEW; PENDING_COUNT=1; fi
    [ "$PENDING_COUNT" -lt 3 ] && return
  fi
  PENDING=""
  TARGET=$NEW
  : > /data/local/nk_dnsd.conf
  if [ -n "$TARGET" ]; then
    for n in $NAMES; do echo "$n $TARGET" >> /data/local/nk_dnsd.conf; done
  fi
  pkill -f "busybox dnsd" 2>/dev/null; pkill -f "nkdns /data/local/nk_dnsd.conf" 2>/dev/null
  # nkdns answers IPv6 (AAAA) lookups with "no address" instead of an error: busybox dnsd
  # does the latter, and on networks with IPv6 Android then fails the whole lookup.
  if [ -x "$MODDIR/nkdns" ]; then
    "$MODDIR/nkdns" /data/local/nk_dnsd.conf 5300 >/dev/null 2>&1 &
  else
    BB=/data/adb/magisk/busybox; [ -x $BB ] || BB=/data/adb/ksu/bin/busybox
    $BB dnsd -d -i 127.0.0.1 -p 5300 -t 60 -c /data/local/nk_dnsd.conf
  fi
  echo "$(date) NIKKE -> ${TARGET:-none (not home and no REMOTE)}" >> /data/local/tmp/nikke_phantom_route.log
}
update_dns

# Playing with no internet, with the server on this same phone. With no network Android asks no
# DNS at all, but its resolver (netd) still reads the hosts file: give it NIKKE's names there.
# That includes the resource CDN, whose version list and catalogs the server keeps a copy of.
# With internet the file is taken away and everything works as usual.
netd_ns() { nsenter -t "$(pidof netd | cut -d' ' -f1)" -m -- "$@" 2>/dev/null; }
OFFLINE=0
update_offline() {
  [ "$SERVER" = "127.0.0.1" ] || return
  NOW_OFF=0
  if ! ip route get 1.1.1.1 >/dev/null 2>&1; then NOW_OFF=1
  elif [ $((TICK % 100)) != 0 ]; then return
  # Connected to a Wi-Fi without internet.
  elif ! ping -c1 -W2 1.1.1.1 >/dev/null 2>&1 && ! ping -c1 -W2 8.8.8.8 >/dev/null 2>&1; then NOW_OFF=1; fi
  [ "$NOW_OFF" = "$OFFLINE" ] && return
  if [ "$NOW_OFF" = 1 ]; then
    netd_ns grep -q nk_hosts /proc/self/mountinfo || netd_ns mount --bind /data/local/nk_hosts /system/etc/hosts || return
  else
    netd_ns umount /system/etc/hosts
  fi
  OFFLINE=$NOW_OFF
  echo "$(date) offline mode: $OFFLINE" >> /data/local/tmp/nikke_phantom_route.log
}
# A previous run of this script may have left the file in place.
netd_ns grep -q nk_hosts /proc/self/mountinfo && netd_ns umount /system/etc/hosts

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
    # Magisk: a tmpfs filled with the CAs. KernelSU refuses that mount, but allows binding
    # the prepared folder over the game's one.
    if nsenter -t "$T" -m -- mount -t tmpfs -o mode=755,context=u:object_r:system_file:s0 tmpfs "$D" 2>/dev/null; then
      nsenter -t "$T" -m -- cp -af /data/local/nk_cacerts/. "$D"/ 2>/dev/null
    else
      nsenter -t "$T" -m -- mount --bind /data/local/nk_cacerts "$D" 2>/dev/null || return 1
    fi
    nsenter -t "$T" -m -- test -r "$D/eeb98093.0" 2>/dev/null || return 1
  done
  return 0
}
# Android caches a failed lookup for a while. If one of NIKKE's names ever fails (a network
# change, a moment before the redirect was in place), the game cannot find the server until
# that entry expires. When that happens, reconnect the network to clear the cache.
LAST_HEAL=0
heal_dns() {
  # Away from home with no REMOTE, NIKKE's names have no address on purpose: nothing to repair.
  case "$TARGET" in ""|none) return 0;; esac
  # Never reconnect more than once every 10 minutes, whatever happens.
  NOW=$(date +%s); [ $((NOW - LAST_HEAL)) -lt 600 ] && return 0
  ping -c1 -W1 global-lobby.nikke-kr.com 2>&1 | grep -q "unknown host" || return 0
  # No network at all: nothing to repair.
  ping -c1 -W1 google.com 2>&1 | grep -q "unknown host" && return 0
  echo "$(date) stale DNS cache for NIKKE, reconnecting the network" >> /data/local/tmp/nikke_phantom_route.log
  LAST_HEAL=$NOW
  if ip -4 addr show wlan0 2>/dev/null | grep -q inet; then
    cmd wifi set-wifi-enabled disabled; sleep 2; cmd wifi set-wifi-enabled enabled
  else
    svc data disable; sleep 2; svc data enable
  fi
}

DONE=""
TICK=0
while true; do
  TICK=$((TICK+1)); [ $((TICK % 10)) = 0 ] && { update_dns; update_offline; }
  [ $((TICK % 100)) = 0 ] && [ -z "$(pidof com.proximabeta.nikke)" ] && heal_dns
  for T in $(pidof com.proximabeta.nikke 2>/dev/null); do
    case " $DONE " in *" $T "*) continue;; esac
    heal_dns
    inject_nikke "$T" && DONE="$DONE $T"
  done
  sleep 0.3
done
