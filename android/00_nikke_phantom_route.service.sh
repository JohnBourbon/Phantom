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

# Playing with no internet, with the server on this same phone:
# - With no network Android asks no DNS at all, but its resolver (netd) still reads the hosts
#   file: give it NIKKE's names there. That includes the resource CDN, whose version list and
#   catalogs the server keeps a copy of.
# - NIKKE asks Android whether there is a network before talking to the server. Android's own
#   Ethernet service turns any eth* interface into a network, so with no Wi-Fi or data it gets a
#   virtual cable (eth77) to a tiny DHCP server in its own namespace. It leads nowhere.
# The virtual cable needs the phone's server running and no real network. It comes up when the
# server is started with the "phantom" command (10 minutes to open NIKKE) or when NIKKE is opened,
# and goes away when NIKKE or the server is closed. Android prefers
# Ethernet to a Wi-Fi it has not verified yet, so it must never be up next to a real network:
# it would keep the whole phone without internet.
NET=/data/local/nk_net
netd_ns() { nsenter -t "$(pidof netd | cut -d' ' -f1)" -m -- "$@" 2>/dev/null; }
net_down() {
  ip link del eth77 2>/dev/null
  pkill -f "udhcpd $NET/dhcp.conf"
  [ -f $NET/ns ] && kill "$(cat $NET/ns)" 2>/dev/null
  rm -rf $NET
}
net_up() {
  net_down; mkdir -p $NET; : > $NET/leases
  BB=/data/adb/magisk/busybox; [ -x $BB ] || BB=/data/adb/ksu/bin/busybox
  printf '%s\n' "start 10.77.253.2" "end 10.77.253.2" "max_leases 1" "interface nkpeer" \
    "lease_file $NET/leases" "pidfile $NET/pid" "opt subnet 255.255.255.252" \
    "opt router 10.77.253.1" "opt dns 10.77.253.1" "opt lease 8640000" > $NET/dhcp.conf
  setsid $BB unshare -n $BB sh -c "echo \$\$ > $NET/ns; exec sleep 2000000000" </dev/null >/dev/null 2>&1 &
  sleep 0.5; N=$(cat $NET/ns 2>/dev/null); [ -n "$N" ] || return 1
  ip link add nkpeer type veth peer name eth77 && ip link set nkpeer netns "$N" || return 1
  nsenter -t "$N" -n -- ip addr add 10.77.253.1/30 dev nkpeer
  nsenter -t "$N" -n -- ip link set nkpeer up
  nsenter -t "$N" -n -- $BB udhcpd $NET/dhcp.conf >/dev/null 2>&1
  ip link set eth77 up
}
# Any Wi-Fi or mobile data network Android has connected, even if eth77 is the preferred one.
# (0x1ffff: normal network; 0x5ffff: one kept in reserve behind the preferred one; the operator's
# own networks for calls use 0xdffff and do not count.)
real_net() { ip rule | grep -E "fwmark 0x[0-9a-f]+/0x[15]ffff iif lo lookup " | grep -qE "lookup (wlan|rmnet|ccmni|eth[0-9]( |$)|usb|rndis|bt-pan)"; }
game_open() { pidof com.proximabeta.nikke >/dev/null 2>&1; }
WANT=/data/local/nk_net_wanted   # touched by "phantom iniciar" and "phantom termux"
net_wanted() {
  pgrep -f '[r]un_phantom.sh' >/dev/null || { rm -f $WANT; return 1; }
  # Once NIKKE has been open, closing it is what ends the virtual network.
  if game_open; then rm -f $WANT; return 0; fi
  [ -n "$(find $WANT -mmin -10 2>/dev/null)" ]
}
OFFLINE=0
LAST_DEV=""
NO_NET=0
update_offline() {
  [ "$SERVER" = "127.0.0.1" ] || return
  # First of all, give the phone its network back.
  if [ -d /sys/class/net/eth77 ] && { real_net || ! net_wanted; }; then net_down; sleep 1; fi
  DEV=$(ip route get 1.1.1.1 2>/dev/null | sed -n 's/.* dev \([^ ]*\).*/\1/p' | head -1)
  NOW_OFF=0
  if [ -z "$DEV" ]; then
    # Two checks in a row (~6 s): a Wi-Fi blip is not being offline.
    NO_NET=$((NO_NET+1)); [ $NO_NET -lt 2 ] && return
    NOW_OFF=1
    # Up already but Android has not taken it yet: wait before starting over.
    if ! real_net && net_wanted && { [ ! -d /sys/class/net/eth77 ] || [ $((NO_NET % 20)) = 0 ]; }; then net_up; fi
  else
    NO_NET=0
    if [ "$DEV" = eth77 ]; then NOW_OFF=1
    else
      # A Wi-Fi without internet. Checked when the network changes and then every minute or so.
      [ "$DEV" = "$LAST_DEV" ] && [ $((TICK % 200)) != 0 ] && return
      ping -c1 -W1 1.1.1.1 >/dev/null 2>&1 || ping -c1 -W1 8.8.8.8 >/dev/null 2>&1 || NOW_OFF=1
    fi
  fi
  LAST_DEV=$DEV
  [ "$NOW_OFF" = "$OFFLINE" ] && return
  if [ "$NOW_OFF" = 1 ]; then
    netd_ns grep -q nk_hosts /proc/self/mountinfo || netd_ns mount --bind /data/local/nk_hosts /system/etc/hosts || return
  else
    netd_ns umount /system/etc/hosts
  fi
  OFFLINE=$NOW_OFF
  echo "$(date) offline mode: $OFFLINE" >> /data/local/tmp/nikke_phantom_route.log
}
# A previous run of this script may have left these in place.
netd_ns grep -q nk_hosts /proc/self/mountinfo && netd_ns umount /system/etc/hosts
net_down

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
    [ "$OFFLINE" = 1 ] && update_offline
    inject_nikke "$T" && DONE="$DONE $T"
  done
  sleep 0.3
done
