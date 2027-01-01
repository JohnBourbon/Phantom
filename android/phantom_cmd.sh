#!/system/bin/sh
# "phantom" command: changes the server NIKKE uses from the phone itself (root).
# Installed by Phantom GM Tools as /data/adb/phantom_cmd.sh, with a "phantom" launcher in Termux.
if [ "$(id -u)" != 0 ]; then echo "Hace falta root: acepta el permiso para Termux."; exit 1; fi
# Same view of the system as the module, whatever app asked for root.
if [ -z "$NK_GLOBAL" ]; then
  export NK_GLOBAL=1
  exec nsenter -t 1 -m -- sh /data/adb/phantom_cmd.sh "$@"
fi
MOD=/data/adb/modules/00_nikke_phantom_route
CONF=/data/adb/phantom_remote.conf      # SERVER, PORT and REMOTE of the other server
OFF=/data/adb/phantom_server_off
H=/data/data/com.termux/files/home
VER=/data/adb/phantom_server_version    # commit and its date (UTC) of the installed server
BAD=/data/adb/phantom_server_bad        # release that did not start here: not tried again by itself
CHECKED=/data/adb/phantom_update_checked
WANT=/data/local/nk_net_wanted          # the module may set up its offline network (10 minutes)
LOCK=/dev/phantom_update.pid            # /dev is emptied on reboot
REPO=jhon1466/Phantom
[ -f $MOD/service.sh ] || { echo "El módulo de NIKKE no está instalado. Instálalo desde GM Tools."; exit 1; }

value() { grep -m1 "^$1=" "$2" 2>/dev/null | cut -d= -f2 | awk '{print $1}'; }
is_ip() { echo "$1" | grep -qE '^[0-9]{1,3}(\.[0-9]{1,3}){3}$'; }
server_up() { [ "$(curl -sk -m3 -o /dev/null -w '%{http_code}' -X POST https://127.0.0.1:8443/v1/getserverinfo)" = 200 ]; }
resolved() { ping -c1 -W1 global-lobby.nikke-kr.com 2>/dev/null | head -1 | grep -o '([0-9.]*)' | head -1 | tr -d '()'; }

# Asks the Termux app to run the server in the background.
ask_termux() {
  am start-foreground-service --user 0 -n com.termux/com.termux.app.RunCommandService -a com.termux.RUN_COMMAND \
    --es com.termux.RUN_COMMAND_PATH /data/data/com.termux/files/usr/bin/bash \
    --esa com.termux.RUN_COMMAND_ARGUMENTS $H/phantom_start.sh \
    --es com.termux.RUN_COMMAND_WORKDIR $H --ez com.termux.RUN_COMMAND_BACKGROUND true >/dev/null 2>&1
}
server_start() {
  [ -f $H/phantom_start.sh ] || { echo "El servidor no está instalado en este teléfono. Instálalo desde GM Tools."; return 1; }
  rm -f $OFF
  if ! server_up; then
    echo "Iniciando el servidor..."
    # Termux sometimes ignores the first request (seen right after an update), so it is repeated
    # until the server is running. phantom_start.sh does nothing when it already is.
    i=0; until server_up; do
      [ $((i % 8)) = 0 ] && ! pgrep -f '[r]un_phantom.sh' >/dev/null && ask_termux
      i=$((i+1)); [ $i -ge 60 ] && { echo "El servidor no respondió. Mira ~/phantom_server.log"; return 1; }; sleep 2; done
  fi
  echo "Servidor de Termux encendido."
}
server_stop() {
  touch $OFF; rm -f $WANT
  pkill -f '[r]un_phantom.sh'; pkill -f '[P]hantom.Server --HttpsPort'
  echo "Servidor de Termux cerrado."
}

# Someone is playing: NIKKE is open here, or another device is connected to this server.
in_use() {
  pidof com.proximabeta.nikke >/dev/null && return 0
  cat /proc/net/tcp /proc/net/tcp6 2>/dev/null | awk '$2 ~ /:20FB$/ && $4 == "01" { f=1 } END { exit !f }'
}
on_wifi() { ip route get 1.1.1.1 2>/dev/null | grep -qE 'dev (wlan|eth)[0-9]' && ! ip route get 1.1.1.1 | grep -q 'dev eth77'; }
updating() { [ -f $LOCK ] && kill -0 "$(cat $LOCK)" 2>/dev/null; }
# Stops the server and waits until it is really gone (the database is safe to copy then).
server_halt() {
  pkill -f '[r]un_phantom.sh'; pkill -f '[P]hantom.Server --HttpsPort'
  i=0; while pgrep -f '[P]hantom.Server --HttpsPort' >/dev/null; do
    i=$((i+1)); [ $i -eq 20 ] && pkill -9 -f '[P]hantom.Server --HttpsPort'; [ $i -ge 25 ] && return 1; sleep 1; done
}

# Installs the latest GitHub release of the server. The player's data is kept, and if the new
# version does not start, the previous one and its database come back.
# "auto" (from the boot script) only acts on Wi-Fi, with nobody playing, every 6 hours.
update() {
  AUTO=$1
  R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/debian/rootfs
  [ -d $R/root ] || R=/data/data/com.termux/files/usr/var/lib/proot-distro/installed-rootfs/debian
  D=$R/root/phantom_server; T=/data/local/phantom_update
  [ -f $D/Phantom.Server ] || { echo "El servidor no está instalado en este teléfono. Instálalo desde GM Tools."; return 1; }
  updating && { echo "Ya hay una actualización en curso."; return 1; }
  if [ -n "$AUTO" ]; then
    [ -f $OFF ] && return 0
    [ -n "$(find $CHECKED -mmin -360 2>/dev/null)" ] && return 0
    on_wifi || return 0; in_use && return 0
  elif in_use; then
    echo "Hay alguien jugando en este servidor. Cierra NIKKE, espera unos segundos y repite el comando."; return 1
  fi
  echo $$ > $LOCK; trap 'rm -rf $LOCK $T' EXIT
  touch $CHECKED; rm -rf $T; mkdir -p $T || return 1
  echo "Buscando la última versión..."
  curl -sSfL -m 30 -H 'Accept: application/vnd.github+json' -o $T/r.json https://api.github.com/repos/$REPO/releases/latest 2>/dev/null ||
    { echo "No se pudo consultar GitHub. Revisa que el teléfono tenga internet."; return 1; }
  # Release commit and date, then the hash and address of the Android server.
  tr ',' '\n' < $T/r.json | sed 's/[{}]//g' | awk -F'"' '
    $2=="target_commitish" { c=$4 } $2=="created_at" && !d { d=$4 }
    $2=="name" { on = ($4=="Phantom-Server-linux-arm64.zip") }
    on && $2=="digest" { h=$4 } on && $2=="browser_download_url" { u=$4 }
    END { sub("sha256:","",h); print c, d, h, u }' > $T/info
  read -r NEW DATE HASH URL < $T/info
  [ -n "$URL" ] && [ ${#HASH} = 64 ] || { echo "La última versión no trae el servidor para Android. Prueba más tarde."; return 1; }
  CUR=-; CURDATE=0; [ -f $VER ] && read -r CUR CURDATE < $VER
  # Also when this phone has a newer build than the last release: never go back.
  if [ "$CUR" = "$NEW" ] || ! printf '%s\n%s\n' "$DATE" "$CURDATE" | sort | tail -1 | grep -qxF "$DATE" || [ "$DATE" = "$CURDATE" ]; then
    echo "El servidor ya está al día."; return 0; fi
  [ -n "$AUTO" ] && [ "$(cat $BAD 2>/dev/null)" = "$NEW" ] && return 0
  [ "$(df -k /data | tail -1 | awk '{print $4}')" -gt 1000000 ] || { echo "Falta espacio: libera 1 GB en el teléfono."; return 1; }
  echo "Descargando la versión del $(echo $DATE | cut -c1-10) (unos 60 MB)..."
  curl -sSfL --retry 3 -m 1800 -o $T/s.zip "$URL" 2>/dev/null || { echo "Se cortó la descarga. No se cambió nada; repite el comando."; return 1; }
  [ "$(sha256sum $T/s.zip | cut -d' ' -f1)" = "$HASH" ] || { echo "La descarga llegó dañada. No se cambió nada; repite el comando."; return 1; }
  FILES="Phantom.Server appsettings.json log4net.config gameversion.json"
  unzip -oq $T/s.zip $FILES -d $T/new && rm -f $T/s.zip || { echo "No se pudo abrir la descarga. No se cambió nada."; return 1; }
  for f in $FILES; do [ -s $T/new/$f ] || { echo "La descarga está incompleta. No se cambió nada."; return 1; }; done
  # Somebody may have started playing during the download.
  if in_use; then [ -n "$AUTO" ] && rm -f $CHECKED; echo "Alguien empezó a jugar. No se cambió nada; se hará después."; return 1; fi

  echo "Instalando (tu partida se conserva)..."
  WAS_CLOSED=0; [ -f $OFF ] && WAS_CLOSED=1
  U=$(stat -c %u /data/data/com.termux); B=$D/backups/antes-de-actualizar
  server_halt || { echo "No se pudo cerrar el servidor. No se cambió nada."; return 1; }
  rm -rf $B.new; mkdir -p $B.new && for f in $FILES phantom.db phantom.db-wal phantom.db-shm; do
    [ -f $D/$f ] || continue; cp -p $D/$f $B.new/ || { rm -rf $B.new; echo "No se pudo hacer la copia de seguridad. No se cambió nada."; [ $WAS_CLOSED = 1 ] || server_start; return 1; }; done
  rm -rf $B; mv $B.new $B
  OKC=1; for f in $FILES; do cp $T/new/$f $D/.$f.new && mv -f $D/.$f.new $D/$f || OKC=0; done
  chmod 755 $D/Phantom.Server; chown -R $U:$U $D/backups; for f in $FILES; do chown $U:$U $D/$f; done
  # A slow phone may need a second wait before calling it a failure.
  if [ $OKC = 1 ] && { server_start || server_start; }; then
    echo "$NEW $DATE" > $VER; rm -f $BAD
    [ $WAS_CLOSED = 1 ] && server_stop
    echo "Listo: servidor actualizado."; return 0
  fi
  echo "La versión nueva no arrancó. Vuelvo a la anterior..."
  echo "$NEW" > $BAD; server_halt
  rm -f $D/phantom.db-wal $D/phantom.db-shm
  for f in $B/*; do cp -p $f $D/; done; chown $U:$U $D/phantom.db* 2>/dev/null
  server_start; [ $WAS_CLOSED = 1 ] && server_stop
  echo "Sigues con la versión anterior y tu partida está intacta."; return 1
}

# Points the module at SERVER:PORT (REMOTE away from home) and restarts it.
route() {
  am force-stop com.proximabeta.nikke
  OLD_S=$(value SERVER $MOD/service.sh); OLD_R=$(value REMOTE $MOD/service.sh)
  sed -e "s/^SERVER=.*/SERVER=$1/" -e "s/^PORT=.*/PORT=$2/" -e "s/^REMOTE=.*/REMOTE=$3/" $MOD/service.sh > $MOD/.service.new &&
    grep -q "^SERVER=$1\$" $MOD/.service.new && chmod 755 $MOD/.service.new && mv -f $MOD/.service.new $MOD/service.sh || { echo "No se pudo cambiar el módulo."; exit 1; }
  # The switch script (started by Magisk/KernelSU, not by Termux) starts it again in seconds.
  pkill -f '[0]0_nikke_phantom_route/service.sh'
  iptables -t nat -S OUTPUT | grep -F -e "-d ${OLD_S:-x.x}/32" -e "-d ${OLD_R:-x.x}/32" | sed 's/^-A/-D/' |
    while read -r r; do eval iptables -t nat $r; done
  WAS_OFF=0; [ -f $MOD/disable ] && WAS_OFF=1; rm -f $MOD/disable
  echo "Cambiando el módulo (puede tardar un minuto)..."
  i=0
  while [ $i -lt 45 ]; do
    i=$((i+1)); sleep 2; pgrep -f '[0]0_nikke_phantom_route/service.sh' >/dev/null || continue
    N=$(resolved)
    case "$1" in 127.0.0.1) [ "$N" = 127.0.0.1 ] && return 0;; *) [ "$N" = "$1" ] && return 0; [ -n "$3" ] && [ "$N" = "$3" ] && return 0;; esac
  done
  echo "El módulo ya está cambiado, pero el teléfono aún recuerda la dirección anterior. Espera un minuto antes de abrir NIKKE."
}

status() {
  S=$(value SERVER $MOD/service.sh)
  if [ -f $MOD/disable ]; then echo "NIKKE usa: servidor oficial (módulo apagado)"
  elif [ "$S" = 127.0.0.1 ]; then echo "NIKKE usa: Termux (este teléfono)"
  else echo "NIKKE usa: el otro servidor ($S)"; fi
  if server_up; then echo "Servidor de Termux: encendido"; else echo "Servidor de Termux: cerrado"; fi
  [ -f $VER ] && echo "Versión del servidor: $(cut -d' ' -f2 $VER | cut -c1-10) ($(cut -c1-7 $VER))"
  if grep -q '"Ready":true' /data/data/com.termux/files/usr/var/lib/proot-distro/*/debian*/root/phantom_server/cache/offline-status.json \
      /data/data/com.termux/files/usr/var/lib/proot-distro/containers/debian/rootfs/root/phantom_server/cache/offline-status.json 2>/dev/null; then
    echo "Jugar sin internet: listo"; else echo "Jugar sin internet: entra una vez con internet en modo termux"; fi
}

case "$1" in
  termux|local)
    server_start || exit 1
    touch $WANT
    route 127.0.0.1 8443 "" && echo "Listo: NIKKE usa el servidor de este teléfono. Ya puedes abrirlo.";;
  remoto)
    if [ -n "$2" ]; then
      P=${3:-8443}
      if ! is_ip "$2" || ! echo "$P" | grep -qE '^[0-9]{1,5}$' || { [ -n "$4" ] && ! is_ip "$4"; }; then echo "Uso: phantom remoto IP [PUERTO] [IP_VPS]"; exit 1; fi
      printf 'SERVER=%s\nPORT=%s\nREMOTE=%s\n' "$2" "$P" "$4" > $CONF
    fi
    S=$(value SERVER $CONF); is_ip "$S" || { echo "Aún no sé la IP del otro servidor. Escribe: phantom remoto IP 8443 [IP_VPS]"; exit 1; }
    route "$S" "$(value PORT $CONF)" "$(value REMOTE $CONF)" && echo "Listo: NIKKE usa el otro servidor ($S). Ya puedes abrirlo.";;
  oficial)
    am force-stop com.proximabeta.nikke; touch $MOD/disable
    i=0; while pgrep -f '[0]0_nikke_phantom_route/service.sh' >/dev/null && [ $i -lt 15 ]; do i=$((i+1)); sleep 1; done
    sleep 6; echo "Listo: NIKKE usa el servidor oficial. Para volver: phantom termux o phantom remoto";;
  iniciar)
    server_start || exit 1
    if [ "$(value SERVER $MOD/service.sh)" = 127.0.0.1 ]; then
      touch $WANT; ip route get 1.1.1.1 >/dev/null 2>&1 || echo "Sin internet: espera unos segundos y abre NIKKE (tienes 10 minutos)."
    fi;;
  cerrar) server_stop;;
  estado) status;;
  actualizar) update "$2";;
  actualizando) updating;;
  *) echo "phantom termux    jugar con el servidor de este teléfono (con o sin internet)"
     echo "phantom remoto    jugar con otro servidor (tu PC, otro teléfono o el de un amigo)"
     echo "phantom oficial   jugar en el servidor oficial"
     echo "phantom iniciar   encender el servidor de Termux"
     echo "phantom cerrar    cerrar el servidor de Termux"
     echo "phantom actualizar  poner la última versión del servidor de Termux"
     echo "phantom estado    ver qué está usando NIKKE";;
esac
