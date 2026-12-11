# NIKKE en Android (con root) → Phantom

Estado: **funciona** desde el 2026-11-05. NIKKE entra al lobby en un teléfono Android con root con la cuenta del servidor Phantom. El juego es el APK oficial, **sin modificar**.

## Cómo funciona (3 piezas)

| Problema | Causa | Solución |
|---|---|---|
| "Failed to load" en Server Sync, y en el servidor `[DECF] AEAD failed` | El `libsodium.so` original calcula la llave de sesión (`crypto_kx_client_session_keys`) con la **llave pública del servidor oficial**. En PC el launcher cambia `sodium.dll` por una versión parchada; en Android nadie lo hacía. | `libsodium.so` parchado: 2 instrucciones + la llave pública de Phantom (`JsonDb.ServerPublicKey`). Se reemplaza el archivo dentro de la carpeta `lib/arm64` del juego. El APK no se toca, así que la firma sigue intacta. |
| El juego se cierra a los ~40 s (`Invalid address passed to free` / `Bus error`) | NIKKE **no estaba en la DenyList**: el anti-cheat (ACE) veía los montajes de Magisk. | `magisk --denylist add com.proximabeta.nikke` (todos sus procesos). Shamiko oculta el root. |
| "Error de red" en el login | Con la DenyList, Magisk ya no le aplica a NIKKE los archivos del módulo (hosts y certificado). | `service.sh` del módulo `00_nikke_launcher_route`: el DNS de todo el teléfono va al `dnsmasq` de la VPS (iptables). Además, un bucle inyecta `hosts` y el certificado de Phantom dentro de NIKKE con `nsenter`, tanto en `/system/etc/security/cacerts` (lo usa el SDK de login) como en `/apex/com.android.conscrypt/cacerts`. |

Archivos en esta carpeta:
- `patch_libsodium.py`: parchea cualquier versión de `libsodium.so`. Encuentra la función por su símbolo; no depende de direcciones fijas.
- `install.sh`: saca la librería del teléfono, la parchea y la instala de forma segura.
- `00_nikke_launcher_route.service.sh`: copia del `service.sh` del módulo Magisk (en el teléfono está en `/data/adb/modules/00_nikke_launcher_route/service.sh`).
- `libsodium_orig.so` / `libsodium_phantom.so`: versión 153.6.10.

En el teléfono: `/data/adb/nikke_sodium/` (librería original y parchada), `/data/local/nk_hosts`, `/data/local/nk_cacerts/`.

---

## Cuando se actualiza el JUEGO

Una actualización reinstala NIKKE y **vuelve a poner el `libsodium.so` original**. Los síntomas son "Failed to load" y `[DECF] AEAD failed` en el log de Phantom. La DenyList, el módulo y el DNS se mantienen.

```bash
cd android
./install.sh
```

- Si `patch_libsodium.py` dice "No 'mov xN, x4' found", la función cambió. Mira el desensamblado que imprime y busca dónde se copia el 5.º argumento (`x4` = server_pk).
- Si `mv` responde "Permission denied", la instalación quedó en **incfs** (instalaciones desde Play). Reinstala desde los APK que ya están en el teléfono para que se extraigan normal (se conservan los datos) y vuelve a correr el script:
  ```bash
  adb shell "su -c 'B=\$(dirname \$(ls -d /data/app/*/com.proximabeta.nikke-*/lib)); mkdir -p /data/local/tmp/nk; cp \$B/*.apk /data/local/tmp/nk/; S=\$(pm install-create -r | grep -o \"[0-9]*\"); for f in /data/local/tmp/nk/*.apk; do pm install-write -S \$(stat -c %s \$f) \$S \$(basename \$f) \$f; done; pm install-commit \$S; rm -rf /data/local/tmp/nk'"
  ```
- **Nunca hagas `rm` del `libsodium.so` antes de tener el nuevo copiado en la misma carpeta.**
- Si la actualización cambia el nombre de los procesos de NIKKE, vuelve a correr `magisk --denylist add com.proximabeta.nikke <proceso>`.

## Cuando se actualiza el SERVIDOR (Phantom)

- **Si cambia la llave del servidor** (`JsonDb.ServerPublicKey`/`ServerPrivateKey` en `Phantom/Database/JsonDb.cs`): hay que regenerar el parche con la llave nueva, en PC (`sodium.dll`) y en Android: `python -I patch_libsodium.py libsodium_orig.so libsodium_phantom.so <pubkey_base64>` y luego instalarlo (paso 3 del script). Mientras no cambie, no hay que hacer nada.
- **Si cambia la IP de la VPS:**
  1. `service.sh` del módulo: variable `VPS=`.
  2. `/data/adb/modules/00_nikke_launcher_route/system/etc/hosts` (el script lo copia a `/data/local/nk_hosts` al arrancar).
  3. En la VPS: `/etc/dnsmasq.d/*.conf` (las líneas `address=/…/IP`) y `sudo systemctl restart dnsmasq`.
  4. Firewall de GCP: puerto 53 udp/tcp abierto para la IP de la casa.
  5. Reinicia el teléfono.
- **Si cambia el certificado de Phantom (myCA):** reemplaza `system/etc/security/cacerts/a157f8bd.0` en el módulo, con el nombre `hash_subject_old.0`, y reinicia.
- El log de diagnóstico de `PacketDecryption.cs` (`[DECOK]`/`[DECF]`) sirve para verificar: todo debe salir como `DECOK matched=embeddedRead+std`.

## Verificación rápida

```bash
adb shell "su -c 'magisk --denylist ls | grep nikke; iptables -t nat -S OUTPUT | grep 53; sha256sum /data/app/*/com.proximabeta.nikke-*/lib/arm64/libsodium.so /data/adb/nikke_sodium/libsodium_phantom.so'"
```
Con NIKKE abierto: `grep -c magisk /proc/$(pidof com.proximabeta.nikke)/mountinfo` debe dar **0**, y en tmux `phantom` deben salir `[DECOK]`.

⚠️ **Seguridad de la cuenta:** si el DNS o el `hosts` no se aplican, el juego se conecta a los **servidores oficiales con tu cuenta real**. Antes de jugar, confirma en el log de Phantom que aparece `auth/enterserver` con tu userId (738511378).
