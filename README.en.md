<div align="center">

<img src="assets/logo.png" alt="Phantom" width="160" />

# Phantom

**Private NIKKE (PC) server with GM Tools, a built-in launcher and Android support**

[![Release](https://img.shields.io/github/v/release/jhon1466/Phantom?style=for-the-badge&color=7c3aed&label=release)](https://github.com/jhon1466/Phantom/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/Phantom/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/Phantom/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/Phantom?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/Phantom/commits)

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)
![Android](https://img.shields.io/badge/Android-client-3DDC84?style=for-the-badge&logo=android&logoColor=white)

<a href="https://github.com/jhon1466/Phantom/releases/latest"><img src="https://img.shields.io/badge/Download%20Phantom%20GM%20Tools-7c3aed?style=for-the-badge&logo=github&logoColor=white" alt="Download Phantom GM Tools" /></a>
<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Join%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Support%20me%20on%20Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Support me on Ko-fi" /></a>

[Español](README.md) · **English** · [中文](README.zh.md) · [日本語](README.ja.md)

</div>

<div align="center">

<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord-Join%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white&labelColor=404EED" alt="Discord" height="40" /></a>

Questions, bugs or ideas? Join the **Discord server**: news are announced there, bugs get reported and you can get help installing.

</div>

> **Phantom is free and noncommercial.** If someone sold it to you, you were scammed: ask for a refund and report the seller. The only official download is this repository.

---

A private **NIKKE** server for the PC client **154.8.6**, written in C# (.NET 10) with an SQLite database, plus **Phantom GM Tools**, a desktop app (Tauri + Rust + SolidJS) that installs, updates and manages everything.

> Nonprofit project made for educational and preservation purposes. It is not affiliated with SHIFT UP or Level Infinite and **does not include any game files**: you need your own PC client installed.

---

## Recommended: Phantom GM Tools

**No need to install .NET or build anything.** Phantom GM Tools downloads this repository's source, brings its own portable .NET, builds the server, installs it into `%LOCALAPPDATA%\PhantomGMTools\server` and keeps it updated with every new commit, without touching your save.

1. Download `Phantom-GM-Tools.exe` from [Releases](https://github.com/jhon1466/Phantom/releases) and run it **as administrator**. After that it **updates itself** on start whenever a new version is out.
2. In **Server · Updates**, click **Install server** (the first time takes a few minutes).
3. **Step 1:** choose the NIKKE folder and click **Activate Phantom**.
4. **Step 2:** click **Start** to turn the server on.
5. **Step 3 · Play:** enter your email and password, click **Create account** the first time, then **Play**.

GM Tools sets up the game data key (`gamecommon.json`) by itself; you do not need to find it.

The built-in launcher signs in to Phantom and opens NIKKE directly, without the official launcher. The first account created is the administrator, and GM Tools signs in to the panel with it automatically.

To go back to the official servers, click **Restore Official**: GM Tools leaves the game as it was. Phantom and the official launcher share the same resource folder, so the game does not need to be downloaded again.

---

## Phantom GM Tools

| Section | What it does |
|---|---|
| **Activator & Server** | Turns Phantom on/off in the game, starts the server, opens NIKKE with the built-in launcher and installs server updates |
| **Overview** | Server status, accounts and activity |
| **Accounts & Currency** | Create and edit accounts, give currency, gems and items |
| **Characters** | Add characters, costumes and gear; raise level, skills, bond and core |
| **Operations** | GM commands: complete story, events, tutorials, towers and stages |
| **Events** | Enable events, Solo Raid and the Museum |
| **Messenger** | BlaBla messages and mail |

Available in **Spanish, English, Japanese and Chinese**.

---

## Status

### Working
- [x] Login, registration and local accounts
- [x] Story, side quests, towers, Lost Sector and Simulation Room
- [x] Characters, costumes, gear, core, bond and Counsel Logs
- [x] Gacha, shop, pass, mail, daily missions and achievements
- [x] Outpost, Arena, Solo Raid, events and minigames
- [x] BlaBla Messenger, friends, union and rankings
- [x] Single SQLite database (`phantom.db`) with automatic migration from `db.json`
- [x] Automatic server updates from GitHub with a backup of your save
- [x] Builds published in Releases with every commit
- [x] ID search with the real game names (English, Japanese and Chinese)
- [x] The language you pick in the game is remembered between sessions
- [x] Phantom GM Tools updates itself from the latest Release
- [x] Nikke and costume portraits in GM Tools
- [x] Server on a non-rooted Android (Termux) and playing from a rooted Android (Magisk)
- [x] Playing without internet, on PC and Android

### To do
- [ ] More content from recent events

---

## Android

`android/` has everything to play from Android: the server can run on a **non-rooted** Android with Termux, and the phone you play on (rooted, with Magisk) uses the `00_nikke_phantom_route` module, which routes NIKKE to the server with its own DNS.

### Server and game on the same phone, also without internet

1. Connect the (rooted) phone to the PC over USB. In GM Tools, **Android** tab, press **Instalar servidor en el teléfono** (install the server on the phone).
2. Open NIKKE once with internet.
3. Unplug the cable and play. You no longer need the PC, Wi-Fi or mobile data: the server starts by itself.

You can control it from Termux with these commands:

| Command | What it does |
|---|---|
| `phantom iniciar` | Starts the phone's server |
| `phantom cerrar` | Stops the phone's server |
| `phantom estado` | Shows which server NIKKE uses |
| `phantom actualizar` | Updates the server (on Wi-Fi it also updates by itself) |
| `phantom termux` | Play on this phone's server |
| `phantom remoto` | Play on another server (your PC or a friend's) |
| `phantom oficial` | Play on the official server |

The full guide (in Spanish) is in [`android/README.md`](android/README.md).

---

## Building manually

Only needed for development.

| Requirement | Details |
|---|---|
| System | Windows 10/11 x64 |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | server |
| [Node.js](https://nodejs.org) 20+ and [Rust](https://rustup.rs) | GM Tools |
| `gamecommon.json` | game data key, next to `Phantom.Server.exe`. GM Tools creates it; by hand, copy it from the server GM Tools installs |

```powershell
# Server
dotnet publish src/Phantom.Server/Phantom.Server.csproj -c Release -r win-x64 --self-contained

# GM Tools
cd tools/phantom-gm-tools
npm install
npm run tauri:build
```

### Layout

| Path | Contents |
|---|---|
| `src/Phantom.Server` | ASP.NET Core server and GM API (`/adminapi/*`) |
| `src/Phantom.Analyzers` | Source generator for game data |
| `src/Phantom.Selector` | Server selector |
| `tools/phantom-gm-tools` | Phantom GM Tools (Tauri v2 + Astro + SolidJS) |
| `tools/phantom-gm-tools/sail-api` | Bridge between the game and the built-in launcher (`sail_api_impl64.dll`, Rust) |
| `android` | Android tooling |
| `.github/workflows` | Windows and Linux builds, published to Releases |

---

## License

Phantom is released under the **PolyForm Noncommercial License 1.0.0** (see [`LICENSE`](LICENSE)).

Personal use, research, hobby projects and any other noncommercial purpose are allowed. **Any commercial use** (selling the software, bundling it into a paid product or running it as part of a paid service) requires a written license from the author.
