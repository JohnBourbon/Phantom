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
[ -f $MOD/service.sh ] || { echo "El módulo de NIKKE no está instalado. Instálalo desde GM Tools."; exit 1; }

value() { grep -m1 "^$1=" "$2" 2>/dev/null | cut -d= -f2 | awk '{print $1}'; }
is_ip() { echo "$1" | grep -qE '^[0-9]{1,3}(\.[0-9]{1,3}){3}$'; }
server_up() { [ "$(curl -sk -m3 -o /dev/null -w '%{http_code}' -X POST https://127.0.0.1:8443/v1/getserverinfo)" = 200 ]; }
resolved() { ping -c1 -W1 global-lobby.nikke-kr.com 2>/dev/null | head -1 | grep -o '([0-9.]*)' | head -1 | tr -d '()'; }

server_start() {
  [ -f $H/phantom_start.sh ] || { echo "El servidor no está instalado en este teléfono. Instálalo desde GM Tools."; return 1; }
  rm -f $OFF
  if ! server_up; then
    echo "Iniciando el servidor..."
    am start-foreground-service --user 0 -n com.termux/com.termux.app.RunCommandService -a com.termux.RUN_COMMAND \
      --es com.termux.RUN_COMMAND_PATH /data/data/com.termux/files/usr/bin/bash \
      --esa com.termux.RUN_COMMAND_ARGUMENTS $H/phantom_start.sh \
      --es com.termux.RUN_COMMAND_WORKDIR $H --ez com.termux.RUN_COMMAND_BACKGROUND true >/dev/null 2>&1
    i=0; until server_up; do i=$((i+1)); [ $i -ge 60 ] && { echo "El servidor no respondió. Mira ~/phantom_server.log"; return 1; }; sleep 2; done
  fi
  echo "Servidor de Termux encendido."
}
server_stop() {
  touch $OFF
  pkill -f '[r]un_phantom.sh'; pkill -f '[P]hantom.Server --HttpsPort'
  echo "Servidor de Termux cerrado."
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
  if grep -q '"Ready":true' /data/data/com.termux/files/usr/var/lib/proot-distro/*/debian*/root/phantom_server/cache/offline-status.json \
      /data/data/com.termux/files/usr/var/lib/proot-distro/containers/debian/rootfs/root/phantom_server/cache/offline-status.json 2>/dev/null; then
    echo "Jugar sin internet: listo"; else echo "Jugar sin internet: entra una vez con internet en modo termux"; fi
}

case "$1" in
  termux|local)
    server_start || exit 1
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
  iniciar) server_start;;
  cerrar) server_stop;;
  estado) status;;
  *) echo "phantom termux    jugar con el servidor de este teléfono (con o sin internet)"
     echo "phantom remoto    jugar con otro servidor (tu PC, otro teléfono o el de un amigo)"
     echo "phantom oficial   jugar en el servidor oficial"
     echo "phantom iniciar   encender el servidor de Termux"
     echo "phantom cerrar    cerrar el servidor de Termux"
     echo "phantom estado    ver qué está usando NIKKE";;
esac
