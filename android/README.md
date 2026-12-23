# NIKKE en Android (con root) → Phantom

NIKKE oficial, **sin modificar el APK**, entra en un servidor Phantom que corre en otro dispositivo de la red local. El montaje probado es:

- **Servidor:** un Android **sin root** con Termux y Debian (`proot-distro`). Corre `Phantom.Server` para ARM64 y un DNS pequeño (`phantom_dns.py`).
- **Teléfono para jugar:** un Android **con root** (Magisk) con NIKKE instalado y el módulo `00_nikke_phantom_route`. Funciona en el wifi de casa y, a través de una VPS, en cualquier otro wifi o con datos móviles. Internet funciona normal en cualquier red.

## Guía rápida: servidor y juego en el mismo teléfono

Es la forma más fácil, y permite jugar **sin internet**. Hace falta root (Magisk o KernelSU), un PC con Phantom GM Tools y un cable USB, solo para instalarlo.

### 1. Instalar (una vez, con internet)

1. Instala NIKKE y descárgalo entero, incluidas las voces.
2. Conecta el teléfono al PC con la depuración USB activada.
3. En GM Tools, pestaña **Android**, pulsa **Instalar servidor en el teléfono** y espera a que termine. Instala Termux, el servidor y el módulo.
4. Abre NIKKE, inicia sesión y espera un minuto. GM Tools dirá **Listo para jugar sin internet**.

Ya puedes desconectar el teléfono del PC.

### 2. Jugar

Abre NIKKE. El servidor se queda encendido en segundo plano y se enciende solo al reiniciar el teléfono. No necesita internet: puedes apagar el wifi y los datos.

Solo hace falta internet otra vez cuando NIKKE se actualiza: descarga la actualización y entra una vez.

### 3. Comandos de Termux

Abre Termux, escribe el comando y pulsa Enter. La primera vez, acepta el permiso de root para Termux; si no aparece la ventana, actívalo en la lista de superusuario de Magisk o KernelSU.

| Comando | Para qué sirve |
|---|---|
| `phantom iniciar` | Enciende el servidor del teléfono |
| `phantom cerrar` | Cierra el servidor del teléfono |
| `phantom estado` | Dice qué servidor usa NIKKE y si está listo para jugar sin internet |
| `phantom actualizar` | Pone la última versión del servidor sin borrar tu partida |
| `phantom termux` | Jugar con el servidor de este teléfono |
| `phantom remoto` | Jugar con otro servidor: tu PC, otro teléfono o el de un amigo |
| `phantom oficial` | Jugar en el servidor oficial |

- Los tres últimos cierran NIKKE para cambiar de servidor. Espera a que diga **Listo** y ábrelo. Cada servidor tiene su propia partida, así que puede que tengas que pulsar **Log out** y volver a entrar.
- `phantom remoto` usa el último servidor que instalaste con GM Tools. Para poner otro: `phantom remoto IP 8443`. Si ese servidor tiene además una VPS para jugar fuera de casa: `phantom remoto IP 8443 IP_VPS`. El teléfono tiene que confiar en el certificado de ese servidor, y eso se instala con GM Tools.

### 4. Actualizar el servidor

**Se actualiza solo.** Cada 6 horas, si hay wifi y nadie está jugando, el teléfono busca una versión nueva y la instala. Con datos móviles no descarga nada (son unos 60 MB).

Para hacerlo al momento, cierra NIKKE y escribe `phantom actualizar`. Eso sí funciona también con datos.

Tu partida se conserva, y antes de cambiar nada se guarda una copia en `backups/antes-de-actualizar`. Si la versión nueva no arranca, vuelve sola la anterior. El módulo y el comando `phantom` se actualizan desde GM Tools, con **Instalar servidor en el teléfono**.

### Si algo falla

| Problema | Solución |
|---|---|
| `phantom` no existe | En GM Tools, pestaña **Android**, pulsa **Instalar Módulo Configurado** |
| "Termux no tiene permiso de root" | Actívalo en la lista de superusuario de Magisk o KernelSU |
| NIKKE no entra | Escribe `phantom iniciar`, luego `phantom estado`, y vuelve a abrir el juego |
| Sin internet sale "Failed to load" | Espera unos 15 segundos y pulsa **Restart**. Si sigue, entra una vez con internet |

**Cómo funciona sin red:** el módulo da a Android los nombres de NIKKE con el archivo hosts y conecta una red Ethernet virtual (`eth77`) que no lleva a ningún sitio, porque el juego comprueba que haya una red antes de hablar con el servidor. La red virtual solo se enciende si el servidor del teléfono está encendido y no hay otra red: al escribir `phantom iniciar` o al abrir NIKKE. Se apaga sola al cerrar el juego, al cerrar el servidor, si pasan 10 minutos sin abrir NIKKE, o en cuanto se conecta el wifi o los datos, aunque ese wifi no tenga internet.

---

## Cómo funciona

| Problema | Solución |
|---|---|
| El juego habla con los servidores oficiales | En Android los nombres los resuelve el sistema (netd), no la app. El módulo desvía **solo** las consultas DNS de los dominios de login y lobby de NIKKE a un DNS pequeño en el propio teléfono (`busybox dnsd` de Magisk en `127.0.0.1:5300`); el resto de nombres se resuelve con el DNS de la red en la que estés, así que internet funciona normal en cualquier wifi o con datos. |
| Jugar fuera de casa | El puerto 8443 del servidor sale a internet por un túnel `frp` en una VPS (`REMOTE=` en `service.sh`). Cada pocos segundos el módulo mira si `SERVER` está en la misma subred del wifi: si lo está (estás en casa), los dominios de NIKKE apuntan a `SERVER`; si no (otro wifi o datos), apuntan a la VPS, cuyo 443 se redirige a su 8443. |
| El servidor sin root no puede usar el puerto 443 | Phantom escucha en el **8443**. El módulo redirige el 443 de la IP del servidor a ese puerto con iptables. |
| El certificado de Phantom no es de confianza | El módulo inyecta la CA de Phantom (`eeb98093.0`) dentro de NIKKE con `nsenter`, en `/system/etc/security/cacerts` y `/apex/com.android.conscrypt/cacerts`. |
| "Failed to load" en Server Sync con `[DECF] AEAD failed` en el servidor | El `libsodium.so` original usa la llave pública del servidor oficial. Se cambia por uno parcheado con la llave de Phantom dentro de `lib/arm64` del juego. |
| El juego se cierra a los ~40 s | El anti-cheat ve los montajes de Magisk. NIKKE tiene que estar en la **DenyList** (`magisk --denylist add com.proximabeta.nikke`). |

## Archivos de esta carpeta

| Archivo | Qué es |
|---|---|
| `00_nikke_phantom_route.service.sh` | `service.sh` del módulo Magisk. Arriba están `SERVER` (IP del servidor en casa), `PORT` (8443), `DNS_PORT` (5300) y `REMOTE` (VPS para jugar fuera de casa). |
| `nkdns/` | DNS mínimo del módulo (`nkdns.c` y el binario para arm64). Responde a los nombres de NIKKE con la IP del servidor, y a las consultas IPv6 con "sin dirección". Con el DNS de busybox, en redes con IPv6 Android daba por fallida la búsqueda y el juego se quedaba en 3/7. Para recompilarlo: `aarch64-linux-android29-clang -O2 -static -s -o nkdns nkdns.c` (NDK de Android). |
| `nikke_phantom_switch.sh` | Interruptor: va en `/data/adb/service.d/`. Sigue el botón del módulo en Magisk en vivo: encendido pone la `libsodium` de Phantom y la ruta; apagado devuelve la `libsodium` original y quita la ruta para jugar en el oficial. Al cambiar reconecta la red unos segundos para borrar la caché DNS. |
| `phantom_cmd.sh` | El comando `phantom` de Termux. GM Tools lo instala en `/data/adb/`. |
| `module.prop`, `hosts.tmpl` | Resto del módulo. `hosts.tmpl` lleva los dominios de NIKKE; `SERVER_IP` se cambia por la IP al arrancar. |
| `phantom_dns.py` | DNS opcional del servidor (puerto 5300), para otros dispositivos de tu red. El módulo ya no lo necesita. Arriba están `SERVER_IP` y la lista de dominios. |
| `patch_libsodium.py` | Parchea cualquier versión de `libsodium.so`; encuentra la función por su símbolo. |
| `install.sh` | Saca la librería del teléfono, la parchea y la instala de forma segura. |
| `libsodium_orig.so` / `libsodium_phantom.so` | Librería original y parcheada de la versión 154.8.6. |

---

## Montar el servidor (Android sin root, Termux)

1. Compila el servidor para ARM64 en el PC (o descarga `Phantom-Server-linux-arm64.zip` de Releases):
   ```bash
   dotnet publish src/Phantom.Server/Phantom.Server.csproj -c Release -r linux-arm64 --self-contained true -o out-arm64
   ```
2. Cópialo dentro de Debian, por ejemplo en `/root/phantom_server`, junto con `gamecommon.json`, `site.crt` y `site.key` (los de `%LOCALAPPDATA%\PhantomGMTools\certs` en el PC) y, si quieres tu partida, `phantom.db`.
3. Arráncalo con los puertos al principio y `--headless` al final (si `--headless` va antes, se come el siguiente parámetro y el servidor intenta abrir el 443):
   ```bash
   cd /root/phantom_server && ./Phantom.Server --HttpsPort=8443 --HttpPort=8080 --headless
   ```
   En el teléfono tarda uno o dos minutos en abrir el puerto. Si un supervisor lo vigila, dale margen antes de reiniciarlo.
4. Arranca el DNS en Termux (fuera de Debian): `python3 phantom_dns.py`. El 5353 suele estar ocupado; por eso usa el 5300.
5. Para que arranque solo: Termux:Boot con un script que lance los dos.

## Instalar en el teléfono para jugar (con root)

1. Copia el módulo a `/data/adb/modules/00_nikke_phantom_route/` con esta estructura y pon la IP **de tu propio servidor** en `SERVER=` de `service.sh` y en `SERVER_IP` de `phantom_dns.py`. Vienen vacías a propósito: si `SERVER=` está vacía, el módulo no hace nada y lo anota en `/data/local/tmp/nikke_phantom_route.log`. `REMOTE=` es opcional; déjala vacía si no tienes VPS:
   ```
   module.prop
   service.sh                                  (00_nikke_phantom_route.service.sh)
   nkdns                                       (nkdns/nkdns, permisos 755)
   system/etc/hosts.tmpl
   system/etc/security/cacerts/eeb98093.0      (ca.pem de PhantomGMTools\certs)
   ```
   El nombre `eeb98093.0` es `openssl x509 -in ca.pem -noout -subject_hash_old` seguido de `.0`. Si tu CA es otra, cámbialo aquí y en `service.sh`.
2. `magisk --denylist enable && magisk --denylist add com.proximabeta.nikke`
3. Parchea la librería del juego: `./install.sh` (desde Git Bash en el PC con el teléfono conectado por adb; con varios dispositivos, `DEV=<serial> ./install.sh`).
4. Instala el interruptor para poder pasar entre Phantom y el oficial desde Magisk:
   ```bash
   adb push nikke_phantom_switch.sh /data/local/tmp/
   adb shell "su -c 'mkdir -p /data/adb/service.d; cp /data/local/tmp/nikke_phantom_switch.sh /data/adb/service.d/; chmod 755 /data/adb/service.d/nikke_phantom_switch.sh'"
   ```
5. Reinicia el teléfono, o arranca el módulo sin reiniciar:
   ```bash
   adb shell "su -c 'setsid sh /data/adb/modules/00_nikke_phantom_route/service.sh </dev/null >/dev/null 2>&1 &'"
   ```

## Pasar entre Phantom y el oficial

En Magisk → Módulos, activa o desactiva **NIKKE → Phantom**. No hace falta reiniciar: en unos segundos el interruptor cambia la `libsodium` y la ruta, y reconecta el wifi o los datos un momento. Después cierra NIKKE del todo y ábrelo. El registro queda en `/data/local/tmp/nikke_phantom_switch.log`.

## Cuando se actualiza el JUEGO

La actualización vuelve a poner el `libsodium.so` original ("Failed to load" y `[DECF] AEAD failed`). La DenyList y el módulo se mantienen. Vuelve a correr `./install.sh`.

- Si `patch_libsodium.py` dice "No 'mov xN, x4' found", la función cambió. Mira el desensamblado que imprime y busca dónde se copia el 5.º argumento (`x4` = server_pk).
- Si `mv` responde "Permission denied", la instalación quedó en **incfs** (instalaciones desde Play). Reinstala desde los APK que ya están en el teléfono (se conservan los datos) y vuelve a correr el script:
  ```bash
  adb shell "su -c 'B=\$(dirname \$(ls -d /data/app/*/com.proximabeta.nikke-*/lib)); mkdir -p /data/local/tmp/nk; cp \$B/*.apk /data/local/tmp/nk/; S=\$(pm install-create -r | grep -o \"[0-9]*\"); for f in /data/local/tmp/nk/*.apk; do pm install-write -S \$(stat -c %s \$f) \$S \$(basename \$f) \$f; done; pm install-commit \$S; rm -rf /data/local/tmp/nk'"
  ```
- **Nunca hagas `rm` del `libsodium.so` antes de tener el nuevo copiado en la misma carpeta.**

## Cuando cambia algo del SERVIDOR

- **Otra IP:** `SERVER=` en `service.sh` del módulo y `SERVER_IP` en `phantom_dns.py`. Reinicia el DNS y el teléfono.
- **VPS para jugar fuera de casa (opcional):** `REMOTE=` en `service.sh`; vacía, NIKKE solo funciona en tu wifi (internet sigue funcionando en cualquier red). La VPS solo tiene que dejar pasar el puerto 8443 (el túnel `frp` del servidor).
- **Otra llave del servidor** (`JsonDb.ServerPublicKey`): `python -I patch_libsodium.py libsodium_orig.so libsodium_phantom.so <pubkey_base64>` y vuelve a instalarlo.
- **Otra CA de Phantom:** cambia `eeb98093.0` en el módulo (nuevo hash) y reinicia.

## Verificación rápida

```bash
adb shell "su -c 'magisk --denylist ls | grep nikke; iptables -t nat -S OUTPUT | grep -E \"dport (53|443)\"; ping -c1 global-lobby.nikke-kr.com | head -1'"
```
`ping` debe mostrar la IP del servidor. Si muestra otra, la caché DNS guardó la dirección oficial: el `service.sh` la vacía al arrancar (`ndc resolver flushnet`).

Con NIKKE abierto, `grep -c magisk /proc/$(pidof com.proximabeta.nikke)/mountinfo` debe dar **0**, y en el log del servidor deben salir `[DECOK]`.

⚠️ **Seguridad de la cuenta:** si el DNS no se aplica, el juego se conecta a los **servidores oficiales con tu cuenta real**. Antes de jugar, confirma en el log de Phantom que aparece `auth/enterserver` con tu cuenta.
