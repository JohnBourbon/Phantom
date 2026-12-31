<div align="center">

<img src="assets/logo.png" alt="Phantom" width="160" />

# Phantom

**NIKKE（PC）私服，附带 GM Tools、内置启动器和 Android 支持**

[![Release](https://img.shields.io/github/v/release/jhon1466/Phantom?style=for-the-badge&color=7c3aed&label=release)](https://github.com/jhon1466/Phantom/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/Phantom/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/Phantom/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/Phantom?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/Phantom/commits)

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)
![Android](https://img.shields.io/badge/Android-client-3DDC84?style=for-the-badge&logo=android&logoColor=white)

<a href="https://github.com/jhon1466/Phantom/releases/latest"><img src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD%20Phantom%20GM%20Tools-7c3aed?style=for-the-badge&logo=github&logoColor=white" alt="下载 Phantom GM Tools" /></a>
<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/%E5%8A%A0%E5%85%A5%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/%E5%9C%A8%20Ko--fi%20%E6%94%AF%E6%8C%81%E6%88%91-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="在 Ko-fi 支持我" /></a>

[Español](README.md) · [English](README.en.md) · **中文** · [日本語](README.ja.md)

</div>

<div align="center">

<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord-%E5%8A%A0%E5%85%A5%20Discord-5865F2?style=for-the-badge&logo=discord&logoColor=white&labelColor=404EED" alt="Discord" height="40" /></a>

有疑问、发现错误或有想法？欢迎加入 **Discord 服务器**：这里会发布更新公告、反馈问题并提供安装帮助。

</div>

> **Phantom 免费且禁止商用。** 如果有人把它卖给你（闲鱼、淘宝或其他店铺），你被骗了：请申请退款并举报卖家。唯一的官方下载渠道是本仓库。

---

适用于 **NIKKE** PC 客户端 **155.6.11** 的私服，使用 C#（.NET 10）和 SQLite 数据库编写；另附 **Phantom GM Tools**，一款负责安装、更新和管理一切的桌面应用（Tauri + Rust + SolidJS）。

> 本项目为非营利项目，仅用于学习与保存目的。与 SHIFT UP 及 Level Infinite 无任何关联，且**不包含任何游戏文件**：你需要自行安装 PC 客户端。

---

## 推荐方式：Phantom GM Tools

**无需安装 .NET，也无需自己编译。** Phantom GM Tools 会下载本仓库的源代码，自带便携版 .NET，编译服务器并安装到 `%LOCALAPPDATA%\PhantomGMTools\server`，每有新提交就自动更新，且不会改动你的存档。

1. 从 [Releases](https://github.com/jhon1466/Phantom/releases) 下载 `Phantom-GM-Tools.exe`，并**以管理员身份**运行。之后每次启动时，如有新版本，会**自动更新自身**。
2. 在 **服务器 · 更新** 中点击 **安装服务器**（第一次需要几分钟）。
3. **第 1 步：** 选择 NIKKE 文件夹并点击 **激活 Phantom**。
4. **第 2 步：** 点击 **启动** 开启服务器。
5. **第 3 步 · 开始游戏：** 输入邮箱和密码，第一次点击 **创建账号**，之后点击 **开始游戏**。

游戏数据密钥（`gamecommon.json`）由 GM Tools 自动处理，无需自己寻找。

内置启动器会登录 Phantom 并直接打开 NIKKE，无需官方启动器。第一个创建的账号是管理员，GM Tools 会自动用它登录管理面板。

要回到官方服务器，点击 **恢复官方**：GM Tools 会把游戏恢复原样。Phantom 与官方启动器共用同一个资源文件夹，无需重新下载游戏。

---

## Phantom GM Tools

| 页面 | 用途 |
|---|---|
| **激活器与服务器** | 在游戏中启用/停用 Phantom，启动服务器，用内置启动器打开 NIKKE，并安装服务器更新 |
| **概览** | 服务器状态、账号与动态 |
| **账号与货币** | 创建和编辑账号，发放货币、钻石和道具 |
| **角色** | 添加角色、服装和装备；提升等级、技能、好感和核心 |
| **操作** | GM 命令：完成剧情、活动、教程、塔和关卡 |
| **活动** | 开启活动、Solo Raid 和博物馆 |
| **消息** | BlaBla 消息与邮件 |

支持 **西班牙语、英语、日语和中文**。

---

## 状态

### 已实现
- [x] 登录、注册与本地账号
- [x] 主线、支线、塔、Lost Sector 与 Simulation Room
- [x] 角色、服装、装备、核心、好感与 Counsel Logs
- [x] 抽卡、商店、通行证、邮件、每日任务与成就
- [x] 前哨基地、竞技场、Solo Raid、活动与小游戏
- [x] BlaBla Messenger、好友、公会与排行榜
- [x] 单一 SQLite 数据库（`phantom.db`），可自动从 `db.json` 迁移
- [x] 从 GitHub 自动更新服务器，并备份存档
- [x] 每次提交都会在 Releases 中发布编译版本
- [x] ID 搜索显示游戏中的真实名称（英文、日文和中文）
- [x] 会记住你在游戏中选择的语言
- [x] Phantom GM Tools 会从最新 Release 自动更新自身
- [x] GM Tools 中显示 Nikke 及其服装的立绘
- [x] 服务器可运行在未 root 的 Android（Termux）上，并可在已 root 的 Android（Magisk）上游玩
- [x] 在 PC 和 Android 上离线游玩

### 待完成
- [ ] 更多近期活动内容

---

## Android

`android/` 中包含在 Android 上游玩所需的一切：服务器可以运行在**未 root** 的 Android（Termux）上，用来玩游戏的手机（已 root、装有 Magisk）使用 `00_nikke_phantom_route` 模块，通过自带的 DNS 把 NIKKE 指向服务器。

### 服务器和游戏在同一部手机上，无需联网

1. 用 USB 把手机（已 root）连接到电脑。在 GM Tools 的 **Android** 选项卡中点击 **Instalar servidor en el teléfono**（在手机上安装服务器）。
2. 联网打开一次 NIKKE。
3. 拔掉数据线即可游玩。之后不再需要电脑、Wi-Fi 或移动数据：服务器会自动启动。

可以在 Termux 中用以下命令控制：

| 命令 | 作用 |
|---|---|
| `phantom iniciar` | 启动手机上的服务器 |
| `phantom cerrar` | 关闭手机上的服务器 |
| `phantom estado` | 显示 NIKKE 正在使用哪个服务器 |
| `phantom actualizar` | 更新服务器（连接 Wi-Fi 时也会自动更新） |
| `phantom termux` | 使用这部手机的服务器游玩 |
| `phantom remoto` | 使用其他服务器游玩（你的电脑或朋友的服务器） |
| `phantom oficial` | 在官方服务器游玩 |

完整指南（西班牙语）见 [`android/README.md`](android/README.md)。

---

## 手动编译

仅开发时需要。

| 要求 | 说明 |
|---|---|
| 系统 | Windows 10/11 x64 |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | 服务器 |
| [Node.js](https://nodejs.org) 20+ 和 [Rust](https://rustup.rs) | GM Tools |
| `gamecommon.json` | 游戏数据密钥，放在 `Phantom.Server.exe` 旁边。GM Tools 会自动生成；手动编译时可从 GM Tools 安装的服务器中复制 |

```powershell
# 服务器
dotnet publish src/Phantom.Server/Phantom.Server.csproj -c Release -r win-x64 --self-contained

# GM Tools
cd tools/phantom-gm-tools
npm install
npm run tauri:build
```

### 目录结构

| 路径 | 内容 |
|---|---|
| `src/Phantom.Server` | ASP.NET Core 服务器与 GM API（`/adminapi/*`） |
| `src/Phantom.Analyzers` | 游戏数据的源代码生成器 |
| `src/Phantom.Selector` | 服务器选择器 |
| `tools/phantom-gm-tools` | Phantom GM Tools（Tauri v2 + Astro + SolidJS） |
| `tools/phantom-gm-tools/sail-api` | 游戏与内置启动器之间的桥接（`sail_api_impl64.dll`，Rust） |
| `android` | Android 工具 |
| `.github/workflows` | Windows 与 Linux 编译，并发布到 Releases |

---

## 致谢

- Phantom 服务器的部分代码基于 [EpinelPS](https://github.com/EpinelPS/EpinelPS)。感谢 EpinelPS 团队及其贡献者。

## 许可证

- **Phantom 服务器** — [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE)
- **Phantom GM Tools** — [PolyForm Noncommercial License 1.0.0](tools/phantom-gm-tools/LICENSE)
