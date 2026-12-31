<div align="center">

<img src="assets/logo.png" alt="Phantom" width="160" />

# Phantom

**GM Tools・内蔵ランチャー・Android 対応の NIKKE（PC）プライベートサーバー**

[![Release](https://img.shields.io/github/v/release/jhon1466/Phantom?style=for-the-badge&color=7c3aed&label=release)](https://github.com/jhon1466/Phantom/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/jhon1466/Phantom/total?style=for-the-badge&color=52525b)](https://github.com/jhon1466/Phantom/releases)
[![Last commit](https://img.shields.io/github/last-commit/jhon1466/Phantom?style=for-the-badge&color=a3a3a3)](https://github.com/jhon1466/Phantom/commits)

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)
![C#](https://img.shields.io/badge/C%23-server-239120?style=for-the-badge)
![SQLite](https://img.shields.io/badge/SQLite-database-003B57?style=for-the-badge&logo=sqlite&logoColor=white)
![Rust](https://img.shields.io/badge/Rust-GM%20Tools-B7410E?style=for-the-badge&logo=rust&logoColor=white)
![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=for-the-badge)
![Android](https://img.shields.io/badge/Android-client-3DDC84?style=for-the-badge&logo=android&logoColor=white)

<a href="https://github.com/jhon1466/Phantom/releases/latest"><img src="https://img.shields.io/badge/Phantom%20GM%20Tools%20%E3%82%92%E3%83%80%E3%82%A6%E3%83%B3%E3%83%AD%E3%83%BC%E3%83%89-7c3aed?style=for-the-badge&logo=github&logoColor=white" alt="Phantom GM Tools をダウンロード" /></a>
<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord%20%E3%81%AB%E5%8F%82%E5%8A%A0-5865F2?style=for-the-badge&logo=discord&logoColor=white" alt="Discord" /></a>
<a href="https://ko-fi.com/jhon1466"><img src="https://img.shields.io/badge/Ko--fi%20%E3%81%A7%E6%94%AF%E6%8F%B4-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Ko-fi で支援" /></a>

[Español](README.md) · [English](README.en.md) · [中文](README.zh.md) · **日本語**

</div>

<div align="center">

<a href="https://discord.gg/sfPVdxpv98"><img src="https://img.shields.io/badge/Discord-Discord%20%E3%81%AB%E5%8F%82%E5%8A%A0-5865F2?style=for-the-badge&logo=discord&logoColor=white&labelColor=404EED" alt="Discord" height="40" /></a>

質問・不具合・アイデアがあれば **Discord サーバー**へどうぞ。最新情報のお知らせ、不具合の報告、インストールのサポートを行っています。

</div>

> **Phantom は無料・非商用です。** 誰かから購入した場合は詐欺です。返金を求め、販売者を通報してください。公式の配布元はこのリポジトリだけです。

---

**NIKKE** PC クライアント **155.6.11** 向けのプライベートサーバーです。C#（.NET 10）と SQLite データベースで書かれており、すべてをインストール・更新・管理するデスクトップアプリ **Phantom GM Tools**（Tauri + Rust + SolidJS）が付属します。

> 教育・保存目的の非営利プロジェクトです。SHIFT UP および Level Infinite とは一切関係がなく、**ゲームファイルは含まれていません**。PC クライアントはご自身でインストールしてください。

---

## おすすめ：Phantom GM Tools

**.NET のインストールもビルドも不要です。** Phantom GM Tools がこのリポジトリのソースをダウンロードし、ポータブル版 .NET を使ってサーバーをビルドして `%LOCALAPPDATA%\PhantomGMTools\server` にインストールします。新しいコミットがあるたびにセーブデータに触れずに自動更新します。

1. [Releases](https://github.com/jhon1466/Phantom/releases) から `Phantom-GM-Tools.exe` をダウンロードし、**管理者として**実行します。以降は起動時に新しいバージョンがあれば**自動で更新**されます。
2. **サーバー · アップデート** で **サーバーをインストール** を押します（初回は数分かかります）。
3. **ステップ 1：** NIKKE のフォルダーを選び、**Phantom を有効化** を押します。
4. **ステップ 2：** **起動** を押してサーバーを起動します。
5. **ステップ 3 · プレイ：** メールアドレスとパスワードを入力し、初回は **アカウント作成**、その後 **プレイ** を押します。

ゲームデータの鍵（`gamecommon.json`）は GM Tools が自動で用意するので、探す必要はありません。

内蔵ランチャーが Phantom にログインし、公式ランチャーを使わずに NIKKE を直接起動します。最初に作成したアカウントが管理者になり、GM Tools はそのアカウントで自動的に管理パネルにログインします。

公式サーバーに戻すには **公式に戻す** を押してください。GM Tools がゲームを元の状態に戻します。Phantom と公式ランチャーは同じリソースフォルダーを共有するため、ゲームを再ダウンロードする必要はありません。

---

## Phantom GM Tools

| 画面 | 内容 |
|---|---|
| **アクティベーターとサーバー** | ゲームでの Phantom の有効化/無効化、サーバーの起動、内蔵ランチャーでの NIKKE 起動、サーバーの更新 |
| **概要** | サーバーの状態、アカウント、アクティビティ |
| **アカウントと通貨** | アカウントの作成・編集、通貨・ジュエル・アイテムの付与 |
| **キャラクター** | キャラクター・衣装・装備の追加、レベル・スキル・好感度・コアの強化 |
| **操作** | GM コマンド：ストーリー・イベント・チュートリアル・タワー・ステージの完了 |
| **イベント** | イベント、Solo Raid、ミュージアムの有効化 |
| **メッセンジャー** | BlaBla メッセージとメール |

**スペイン語・英語・日本語・中国語** に対応しています。

---

## 状況

### 動作するもの
- [x] ログイン、登録、ローカルアカウント
- [x] メインストーリー、サブクエスト、タワー、Lost Sector、Simulation Room
- [x] キャラクター、衣装、装備、コア、好感度、Counsel Logs
- [x] ガチャ、ショップ、パス、メール、デイリーミッション、実績
- [x] 前哨基地、アリーナ、Solo Raid、イベント、ミニゲーム
- [x] BlaBla Messenger、フレンド、ユニオン、ランキング
- [x] 単一の SQLite データベース（`phantom.db`）、`db.json` からの自動移行
- [x] GitHub からのサーバー自動更新とセーブデータのバックアップ
- [x] コミットごとに Releases でビルドを公開
- [x] ID 検索でゲーム内の実際の名前を表示（英語・日本語・中国語）
- [x] ゲーム内で選んだ言語を次回も保持
- [x] Phantom GM Tools が最新の Release から自動更新
- [x] GM Tools に Nikke とコスチュームの立ち絵を表示
- [x] root 化していない Android（Termux）でサーバーを動かし、root 化した Android（Magisk）でプレイ
- [x] PC と Android でのオフラインプレイ

### 今後の予定
- [ ] 最近のイベントのコンテンツ追加

---

## Android

`android/` には Android で遊ぶためのものが揃っています。サーバーは **root 化していない** Android（Termux）で動かせ、プレイ用の端末（root 化・Magisk）は `00_nikke_phantom_route` モジュールを使い、独自の DNS で NIKKE をサーバーへ向けます。

### 同じ端末でサーバーとゲームを動かす（インターネット不要）

1. root 化した端末を USB で PC に接続し、GM Tools の **Android** タブで **Instalar servidor en el teléfono**（端末にサーバーをインストール）を押します。
2. インターネットにつないだ状態で NIKKE を一度開きます。
3. ケーブルを外してプレイします。以降は PC も Wi-Fi もモバイルデータも不要で、サーバーは自動で起動します。

Termux では次のコマンドで操作できます。

| コマンド | 内容 |
|---|---|
| `phantom iniciar` | 端末のサーバーを起動 |
| `phantom cerrar` | 端末のサーバーを停止 |
| `phantom estado` | NIKKE が使っているサーバーを表示 |
| `phantom actualizar` | サーバーを更新（Wi-Fi 接続時は自動でも更新） |
| `phantom termux` | この端末のサーバーでプレイ |
| `phantom remoto` | 別のサーバー（自分の PC や友達のサーバー）でプレイ |
| `phantom oficial` | 公式サーバーでプレイ |

詳しいガイド（スペイン語）は [`android/README.md`](android/README.md) にあります。

---

## 手動ビルド

開発する場合のみ必要です。

| 必要なもの | 詳細 |
|---|---|
| システム | Windows 10/11 x64 |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | サーバー |
| [Node.js](https://nodejs.org) 20+ と [Rust](https://rustup.rs) | GM Tools |
| `gamecommon.json` | ゲームデータの鍵。`Phantom.Server.exe` と同じ場所に置きます。GM Tools が自動で作成します。手動の場合は GM Tools がインストールしたサーバーからコピーしてください |

```powershell
# サーバー
dotnet publish src/Phantom.Server/Phantom.Server.csproj -c Release -r win-x64 --self-contained

# GM Tools
cd tools/phantom-gm-tools
npm install
npm run tauri:build
```

### 構成

| パス | 内容 |
|---|---|
| `src/Phantom.Server` | ASP.NET Core サーバーと GM API（`/adminapi/*`） |
| `src/Phantom.Analyzers` | ゲームデータ用のソースジェネレーター |
| `src/Phantom.Selector` | サーバーセレクター |
| `tools/phantom-gm-tools` | Phantom GM Tools（Tauri v2 + Astro + SolidJS） |
| `tools/phantom-gm-tools/sail-api` | ゲームと内蔵ランチャーの橋渡し（`sail_api_impl64.dll`、Rust） |
| `android` | Android 用ツール |
| `.github/workflows` | Windows と Linux のビルド、Releases への公開 |

---

## クレジット

- Phantom のサーバーは、[EpinelPS](https://github.com/EpinelPS/EpinelPS) のコードを一部ベースにしています。EpinelPS の開発チームとコントリビューターの皆さんに感謝します。

## ライセンス

- **Phantom サーバー** — [GNU Affero General Public License v3.0 (AGPL-3.0)](LICENSE)
- **Phantom GM Tools** — [PolyForm Noncommercial License 1.0.0](tools/phantom-gm-tools/LICENSE)
