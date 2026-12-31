<div align="center">

<img src="assets/logo.png" alt="Phantom" width="160" />

# Phantom

**Servidor privado de NIKKE (PC) con GM Tools, launcher integrado y soporte para Android**

[![Release](https://img.shields.io/github/v/release/jhon1466/Phantom?style=for-the-badge&color=7c3aed&label=release)](https://github.com/jhon1466/Phantom/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/Phantom/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/Phantom/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/Phantom?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/Phantom/commits)

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)
![Android](https://img.shields.io/badge/Android-client-3DDC84?style=for-the-badge&logo=android&logoColor=white)

<a href="https://github.com/jhon1466/Phantom/releases/latest"><img src="https://img.shields.io/badge/Descargar%20Phantom%20GM%20Tools-7c3aed?style=for-the-badge&logo=github&logoColor=white" alt="Descargar Phantom GM Tools" /></a>
<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/%C3%9Anete%20a%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Ap%C3%B3yame%20en%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Apóyame en Ko-fi" /></a>

**Español** · [English](README.en.md) · [中文](README.zh.md) · [日本語](README.ja.md)

</div>

<div align="center">

<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord-%C3%9Anete%20a%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white&labelColor=404EED" alt="Discord" height="40" /></a>

¿Dudas, errores o ideas? Únete al **servidor de Discord**: ahí se anuncian las novedades, se reportan fallos y se ayuda con la instalación.

</div>

> **Phantom es gratuito y no comercial.** Si alguien te lo vendió, te estafaron: pide el reembolso y denuncia al vendedor. La única descarga oficial es este repositorio.

---

Servidor privado de **NIKKE** para el cliente de PC **155.6.11**, escrito en C# (.NET 10) con base de datos SQLite, y **Phantom GM Tools**, una app de escritorio (Tauri + Rust + SolidJS) que instala, actualiza y administra todo.

> Proyecto sin ánimo de lucro, hecho con fines educativos y de preservación. No está afiliado a SHIFT UP ni a Level Infinite y **no incluye archivos del juego**: necesitas tu propio cliente de PC instalado.

---

## Forma recomendada: Phantom GM Tools

**No hace falta instalar .NET ni compilar nada.** Phantom GM Tools descarga el código de este repositorio, trae su propio .NET portátil, compila el servidor, lo instala en `%LOCALAPPDATA%\PhantomGMTools\server` y lo mantiene actualizado con cada commit nuevo, sin tocar tu partida.

1. Descarga `Phantom-GM-Tools.exe` de [Releases](https://github.com/jhon1466/Phantom/releases) y ábrelo **como administrador**. Después **se actualiza solo** al abrirse cuando sale una versión nueva.
2. En **Servidor · Actualizaciones**, pulsa **Instalar servidor** (la primera vez tarda unos minutos).
3. **Paso 1:** elige la carpeta de NIKKE y pulsa **Activar Phantom**.
4. **Paso 2:** pulsa **Iniciar** para encender el servidor.
5. **Paso 3 · Jugar:** pon tu correo y contraseña, pulsa **Crear cuenta** la primera vez y luego **Jugar**.

La clave de datos del juego (`gamecommon.json`) la pone GM Tools solo; no tienes que buscarla.

El launcher integrado inicia sesión en Phantom y abre NIKKE directamente, sin el launcher oficial. La primera cuenta que se crea es la de administrador, y GM Tools entra solo al panel con ella.

Para volver a los servidores oficiales, pulsa **Restaurar Oficial**: GM Tools deja el juego como estaba. Phantom y el launcher oficial comparten la misma carpeta de recursos, así que no hay que volver a descargar el juego.

---

## Phantom GM Tools

| Sección | Para qué sirve |
|---|---|
| **Activador y Servidor** | Activa/desactiva Phantom en el juego, enciende el servidor, abre NIKKE con el launcher integrado e instala las actualizaciones del servidor |
| **Resumen** | Estado del servidor, cuentas y actividad |
| **Cuentas y Monedas** | Crear y editar cuentas, dar monedas, gemas y objetos |
| **Personajes** | Añadir personajes, trajes y equipo; subir nivel, habilidades, vínculo y núcleo |
| **Operaciones** | Comandos GM: completar historia, eventos, tutoriales, torres y fases |
| **Eventos** | Activar eventos, Solo Raid y Museo |
| **Mensajería** | Mensajes de BlaBla y correo |

Disponible en **español, inglés, japonés y chino**.

---

## Estado

### Funciona
- [x] Inicio de sesión, registro y cuentas locales
- [x] Historia, misiones secundarias, torres, Lost Sector y Simulation Room
- [x] Personajes, trajes, equipo, núcleo, vínculo y Counsel Logs
- [x] Gacha, tienda, pase, correo, misiones diarias y logros
- [x] Avanzadilla (Outpost), Arena, Solo Raid, eventos y minijuegos
- [x] BlaBla Messenger, amigos, gremio y rankings
- [x] Base de datos SQLite única (`phantom.db`) con migración automática desde `db.json`
- [x] Actualización automática del servidor desde GitHub con copia de seguridad de la partida
- [x] Compilaciones publicadas en Releases con cada commit
- [x] Buscador de IDs con los nombres reales del juego (inglés, japonés y chino)
- [x] El idioma que eliges en el juego se recuerda entre partidas
- [x] Phantom GM Tools se actualiza solo desde la última Release
- [x] Retratos de las Nikkes y de sus trajes en GM Tools
- [x] Servidor en Android sin root (Termux) y juego desde Android con root (Magisk)
- [x] Jugar sin internet, en PC y en Android

### Pendiente
- [ ] Más contenido de eventos recientes

---

## Android

En `android/` está todo para jugar desde Android: el servidor puede correr en un Android **sin root** con Termux, y el teléfono donde juegas (con root y Magisk) usa el módulo `00_nikke_phantom_route`, que redirige NIKKE al servidor con un DNS propio.

### Servidor y juego en el mismo teléfono, también sin internet

1. Conecta el teléfono (con root) al PC por USB. En GM Tools, pestaña **Android**, pulsa **Instalar servidor en el teléfono**.
2. Entra una vez a NIKKE con internet.
3. Desconecta el cable y juega. Ya no necesitas el PC, ni wifi ni datos: el servidor se enciende solo.

Desde Termux puedes controlarlo con estos comandos:

| Comando | Para qué sirve |
|---|---|
| `phantom iniciar` | Enciende el servidor del teléfono |
| `phantom cerrar` | Cierra el servidor del teléfono |
| `phantom estado` | Dice qué servidor usa NIKKE |
| `phantom actualizar` | Actualiza el servidor (con wifi también se actualiza solo) |
| `phantom termux` | Jugar con el servidor de este teléfono |
| `phantom remoto` | Jugar con otro servidor (tu PC o el de un amigo) |
| `phantom oficial` | Jugar en el servidor oficial |

La guía completa está en [`android/README.md`](android/README.md).

---

## Compilar a mano

Solo hace falta si quieres desarrollar.

| Requisito | Detalle |
|---|---|
| Sistema | Windows 10/11 x64 |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | servidor |
| [Node.js](https://nodejs.org) 20+ y [Rust](https://rustup.rs) | GM Tools |
| `gamecommon.json` | clave de datos del juego, junto a `Phantom.Server.exe`. GM Tools la crea sola; a mano, cópiala del servidor que instala GM Tools |

```powershell
# Servidor
dotnet publish src/Phantom.Server/Phantom.Server.csproj -c Release -r win-x64 --self-contained

# GM Tools
cd tools/phantom-gm-tools
npm install
npm run tauri:build
```

### Estructura

| Ruta | Contenido |
|---|---|
| `src/Phantom.Server` | Servidor ASP.NET Core y API GM (`/adminapi/*`) |
| `src/Phantom.Analyzers` | Generador de código para los datos del juego |
| `src/Phantom.Selector` | Selector de servidor |
| `tools/phantom-gm-tools` | Phantom GM Tools (Tauri v2 + Astro + SolidJS) |
| `tools/phantom-gm-tools/sail-api` | Puente entre el juego y el launcher integrado (`sail_api_impl64.dll`, Rust) |
| `android` | Herramientas para Android |
| `.github/workflows` | Compilación para Windows y Linux y publicación en Releases |

---

## Créditos

- El servidor de Phantom se basa en parte en el código de [EpinelPS](https://github.com/EpinelPS/EpinelPS). Gracias al equipo de EpinelPS y a sus colaboradores.

## Licencias

- **Servidor Phantom** — [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE)
- **Phantom GM Tools** — [PolyForm Noncommercial License 1.0.0](tools/phantom-gm-tools/LICENSE)
