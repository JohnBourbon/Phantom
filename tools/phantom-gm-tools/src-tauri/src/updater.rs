//! Keeps Phantom.Server up to date from the GitHub repository, with nothing installed on the PC.
//!
//! For every update GM Tools downloads the source of the latest commit, a portable .NET SDK (once,
//! inside its own data folder), builds a self-contained server and installs it into
//! `%LOCALAPPDATA%\PhantomGMTools\server`, never touching the player data that lives there
//! (database, gamecommon.json, downloaded game data, logs).

use crate::activator::{self, ServerProcessState};
use phantom_gm_tools::update_source::GitHubSource;
pub use phantom_gm_tools::update_source::UpdateSource;
use serde::{Deserialize, Serialize};
use std::fs;
use std::io::{self, BufRead, BufReader, Write};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Arc, Mutex};

pub const REPO: &str = "jhon1466/Phantom";
const USER_AGENT: &str = "PhantomGMTools-Updater";
/// Always the latest .NET 10 SDK for Windows x64 (Microsoft's official redirect).
const DOTNET_SDK_URL: &str = "https://aka.ms/dotnet/10.0/dotnet-sdk-win-x64.zip";
const DOTNET_MAJOR: &str = "10.";
const SERVER_PROJECT: &str = "src/Phantom.Server/Phantom.Server.csproj";
const VERSION_FILE: &str = "phantom-version.json";

/// Files and folders of the installed server that belong to the player, not to the build.
const PRESERVED_FILES: [&str; 6] =
    ["phantom.db", "phantom.db-wal", "phantom.db-shm", "gamecommon.json", "site.crt", "site.key"];
const PRESERVED_DIRS: [&str; 4] = ["cache", "logs", "backups", "forensics"];

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct VersionInfo {
    pub commit: String,
    pub message: String,
    pub date: String,
}

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct UpdateStatus {
    pub repo: String,
    pub branch: String,
    pub installed: Option<VersionInfo>,
    pub latest: Option<VersionInfo>,
    pub update_available: bool,
    pub repo_empty: bool,
    pub check_error: Option<String>,
    pub server_dir: String,
    pub server_installed: bool,
    pub has_game_key: bool,
    pub busy: bool,
}

#[derive(Default)]
pub struct UpdaterState {
    pub busy: AtomicBool,
    pub log: Arc<Mutex<Vec<String>>>,
}

impl UpdaterState {
    pub fn push(&self, line: impl Into<String>) {
        if let Ok(mut l) = self.log.lock() {
            l.push(line.into());
            if l.len() > 400 {
                let excess = l.len() - 400;
                l.drain(0..excess);
            }
        }
    }
}

pub fn data_dir() -> PathBuf {
    std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(std::env::temp_dir)
        .join("PhantomGMTools")
}

pub fn server_dir() -> PathBuf {
    data_dir().join("server")
}

pub fn server_exe() -> PathBuf {
    server_dir().join("Phantom.Server.exe")
}

fn dotnet_dir() -> PathBuf {
    data_dir().join("dotnet")
}

/// Kept short on purpose: the server's generated sources nest deeply and Windows tools
/// still trip over paths longer than 260 characters.
fn build_dir() -> PathBuf {
    data_dir().join("b")
}

fn installed_version() -> Option<VersionInfo> {
    let text = fs::read_to_string(server_dir().join(VERSION_FILE)).ok()?;
    serde_json::from_str(&text).ok()
}

fn http() -> Result<reqwest::Client, String> {
    reqwest::Client::builder()
        .user_agent(USER_AGENT)
        .timeout(std::time::Duration::from_secs(60 * 30))
        .connect_timeout(std::time::Duration::from_secs(20))
        .build()
        .map_err(|e| e.to_string())
}

/// Latest commit of the branch, or None when the repository has no commits yet.
async fn latest_commit(source: &GitHubSource) -> Result<Option<VersionInfo>, String> {
    let resp = http()?
        .get(source.branch_url())
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
        .map_err(|e| format!("No se pudo consultar GitHub: {e}"))?;
    let status = resp.status().as_u16();
    if status == 409 {
        return Ok(None);
    }
    if status == 404 || status == 422 {
        return Err("GitHub no encontró el repositorio público o la rama indicada.".to_string());
    }
    if status == 403 || status == 429 {
        return Err("GitHub limitó las consultas; se volverá a intentar más tarde.".to_string());
    }
    if !resp.status().is_success() {
        return Err(format!("GitHub respondió HTTP {status}"));
    }
    let response: serde_json::Value = resp.json().await.map_err(|e| e.to_string())?;
    let v = &response["commit"];
    let commit = v["sha"].as_str().unwrap_or_default().to_string();
    if commit.len() != 40 || !commit.bytes().all(|c| c.is_ascii_hexdigit()) {
        return Err("GitHub no devolvió un commit válido para la rama indicada.".to_string());
    }
    let message = v["commit"]["message"]
        .as_str()
        .unwrap_or_default()
        .lines()
        .next()
        .unwrap_or_default()
        .to_string();
    let date = v["commit"]["committer"]["date"].as_str().unwrap_or_default().to_string();
    Ok(Some(VersionInfo { commit, message, date }))
}

/// A valid key file: JSON with a base64 "SmallNumber" of 64 bytes.
fn is_game_key(path: &Path) -> bool {
    let Ok(text) = fs::read_to_string(path) else { return false };
    let Ok(v) = serde_json::from_str::<serde_json::Value>(&text) else { return false };
    v["SmallNumber"].as_str().map(|s| s.len() == 88 && s.ends_with("==")).unwrap_or(false)
}

fn find_key_in(dir: &Path, depth: u32, found: &mut Option<PathBuf>) {
    if found.is_some() || depth == 0 {
        return;
    }
    let Ok(entries) = fs::read_dir(dir) else { return };
    let mut subdirs = Vec::new();
    for entry in entries.flatten() {
        let path = entry.path();
        if path.is_dir() {
            let name = entry.file_name().to_string_lossy().to_ascii_lowercase();
            if !matches!(name.as_str(), "node_modules" | ".git" | "obj" | "target" | "appdata") {
                subdirs.push(path);
            }
        } else if entry.file_name().eq_ignore_ascii_case("gamecommon.json") && is_game_key(&path) {
            *found = Some(path);
            return;
        }
    }
    for d in subdirs {
        find_key_in(&d, depth - 1, found);
    }
}

/// The game's static-data password (the same for every player). It is already public, e.g. in
/// github.com/Hiro420/NikkeTools (StaticData/Program.cs). Used when no copy exists on the PC.
const PUBLIC_GAME_KEY: &str =
    "y8Icb/P1B/UFusrUmCiEH/DROMdh39bmZJqFEz4aagxoDivE33L4xlXkexQ2GDun0SCBItGpGIRlEwvtowDl2Q==";

/// GM Tools' own copy of the key, outside the server folder, so it survives reinstalls.
fn key_backup() -> PathBuf {
    data_dir().join("gamecommon.json")
}

/// Makes sure the managed server has gamecommon.json, finding it on this PC by itself:
/// GM Tools' own copy, the server it used before, server builds of a Phantom checkout,
/// and the user's Downloads, Desktop and Documents.
pub fn ensure_game_key(previous_exe: Option<&Path>) -> bool {
    let dest = server_dir().join("gamecommon.json");
    let backup = key_backup();
    if is_game_key(&dest) {
        if !is_game_key(&backup) {
            let _ = fs::copy(&dest, &backup);
        }
        return true;
    }
    let mut candidates: Vec<PathBuf> = vec![backup.clone()];
    if let Some(dir) = previous_exe.and_then(Path::parent) {
        candidates.push(dir.join("gamecommon.json"));
    }
    // Server builds next to this GM Tools (…/Phantom/tools/phantom-gm-tools/src-tauri/target/…).
    if let Ok(exe) = std::env::current_exe() {
        for anc in exe.ancestors() {
            let bin = anc.join("src").join("Phantom.Server").join("bin");
            for cfg in ["Release", "Debug"] {
                candidates.push(bin.join(cfg).join("net10.0").join("win-x64").join("gamecommon.json"));
                candidates.push(bin.join(cfg).join("net10.0").join("gamecommon.json"));
            }
        }
    }
    let mut found = candidates.into_iter().find(|p| is_game_key(p));
    if found.is_none() {
        if let Some(home) = std::env::var_os("USERPROFILE").map(PathBuf::from) {
            for sub in ["Downloads", "Desktop", "Documents"] {
                find_key_in(&home.join(sub), 4, &mut found);
                if found.is_some() {
                    break;
                }
            }
        }
    }
    if fs::create_dir_all(server_dir()).is_err() {
        return false;
    }
    let Some(src) = found else {
        let json = format!("{{\"SmallNumber\":\"{PUBLIC_GAME_KEY}\"}}");
        return fs::write(&dest, &json).is_ok() && {
            let _ = fs::write(&backup, &json);
            is_game_key(&dest)
        };
    };
    if fs::copy(&src, &dest).is_err() {
        return false;
    }
    if !is_game_key(&backup) {
        let _ = fs::copy(&src, &backup);
    }
    true
}

pub async fn status(state: &UpdaterState, source: UpdateSource) -> Result<UpdateStatus, String> {
    let source = source.github()?;
    let previous = activator::load_settings().server_exe_path;
    let previous = PathBuf::from(previous.trim());
    let _ = tauri::async_runtime::spawn_blocking(move || ensure_game_key(Some(&previous))).await;
    let installed = installed_version();
    let (latest, repo_empty, check_error) = match latest_commit(&source).await {
        Ok(Some(v)) => (Some(v), false, None),
        Ok(None) => (None, true, None),
        Err(e) => (None, false, Some(e)),
    };
    let update_available = match (&installed, &latest) {
        (Some(i), Some(l)) => i.commit != l.commit,
        (None, Some(_)) => true,
        _ => false,
    };
    Ok(UpdateStatus {
        repo: source.repo,
        branch: source.branch,
        update_available,
        repo_empty,
        check_error,
        server_dir: server_dir().display().to_string(),
        server_installed: server_exe().is_file(),
        has_game_key: server_dir().join("gamecommon.json").is_file(),
        busy: state.busy.load(Ordering::SeqCst),
        installed,
        latest,
    })
}

/// Downloads `url` to `dest`, reporting progress every 10%.
async fn download(state: &UpdaterState, url: &str, dest: &Path, label: &str) -> Result<(), String> {
    let mut resp = http()?
        .get(url)
        .send()
        .await
        .map_err(|e| format!("No se pudo descargar {label}: {e}"))?;
    if !resp.status().is_success() {
        return Err(format!("No se pudo descargar {label}: HTTP {}", resp.status().as_u16()));
    }
    let total = resp.content_length().unwrap_or(0);
    if let Some(parent) = dest.parent() {
        fs::create_dir_all(parent).map_err(|e| e.to_string())?;
    }
    let tmp = dest.with_extension("part");
    let mut file = fs::File::create(&tmp).map_err(|e| e.to_string())?;
    let mut done: u64 = 0;
    let mut next_report = 10;
    while let Some(chunk) = resp
        .chunk()
        .await
        .map_err(|e| format!("Descarga de {label} interrumpida: {e}"))?
    {
        file.write_all(&chunk).map_err(|e| e.to_string())?;
        done += chunk.len() as u64;
        if total > 0 {
            let pct = done * 100 / total;
            if pct >= next_report {
                state.push(format!("  {label}: {pct}% ({} MB)", done / 1_048_576));
                next_report = pct - pct % 10 + 10;
            }
        }
    }
    drop(file);
    fs::rename(&tmp, dest).map_err(|e| e.to_string())?;
    Ok(())
}

/// Extracts a zip. With `strip_top`, the archive's single top-level folder is removed.
fn extract_zip(archive: &Path, dest: &Path, strip_top: bool) -> Result<(), String> {
    let file = fs::File::open(archive).map_err(|e| e.to_string())?;
    let mut zip = zip::ZipArchive::new(file).map_err(|e| format!("Archivo zip inválido: {e}"))?;
    for i in 0..zip.len() {
        let mut entry = zip.by_index(i).map_err(|e| e.to_string())?;
        let Some(rel) = entry.enclosed_name() else { continue };
        let rel: PathBuf = if strip_top {
            let mut parts = rel.components();
            parts.next();
            parts.as_path().to_path_buf()
        } else {
            rel.to_path_buf()
        };
        if rel.as_os_str().is_empty() {
            continue;
        }
        let out = dest.join(rel);
        if entry.is_dir() {
            fs::create_dir_all(&out).map_err(|e| e.to_string())?;
        } else {
            if let Some(parent) = out.parent() {
                fs::create_dir_all(parent).map_err(|e| e.to_string())?;
            }
            let mut f = fs::File::create(&out).map_err(|e| format!("{}: {e}", out.display()))?;
            io::copy(&mut entry, &mut f).map_err(|e| e.to_string())?;
        }
    }
    Ok(())
}

fn hidden(cmd: &mut Command) -> &mut Command {
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x0800_0000); // CREATE_NO_WINDOW
    }
    cmd
}

/// Environment for the portable SDK: nothing from (or into) a system-wide .NET install.
fn dotnet_command(args: &[&str]) -> Command {
    let root = dotnet_dir();
    let mut cmd = Command::new(root.join("dotnet.exe"));
    cmd.args(args)
        .env("DOTNET_ROOT", &root)
        .env("DOTNET_MULTILEVEL_LOOKUP", "0")
        .env("DOTNET_CLI_HOME", data_dir().join("dotnet-home"))
        .env("NUGET_PACKAGES", data_dir().join("nuget"))
        .env("DOTNET_NOLOGO", "1")
        .env("DOTNET_CLI_TELEMETRY_OPTOUT", "1")
        .env("DOTNET_SKIP_FIRST_TIME_EXPERIENCE", "1")
        .env("DOTNET_GENERATE_ASPNET_CERTIFICATE", "0")
        .env("MSBUILDDISABLENODEREUSE", "1");
    hidden(&mut cmd);
    cmd
}

fn has_portable_sdk() -> bool {
    if !dotnet_dir().join("dotnet.exe").is_file() {
        return false;
    }
    dotnet_command(&["--list-sdks"])
        .output()
        .map(|o| String::from_utf8_lossy(&o.stdout).lines().any(|l| l.starts_with(DOTNET_MAJOR)))
        .unwrap_or(false)
}

async fn ensure_dotnet(state: &UpdaterState) -> Result<(), String> {
    if has_portable_sdk() {
        state.push("• .NET 10 portátil ya está listo.");
        return Ok(());
    }
    state.push("• Descargando .NET 10 portátil (solo la primera vez, ~280 MB)...");
    let zip = build_dir().join("dotnet-sdk.zip");
    download(state, DOTNET_SDK_URL, &zip, ".NET SDK").await?;
    state.push("• Descomprimiendo .NET...");
    let _ = fs::remove_dir_all(dotnet_dir());
    let zip2 = zip.clone();
    let dest = dotnet_dir();
    tauri::async_runtime::spawn_blocking(move || extract_zip(&zip2, &dest, false))
        .await
        .map_err(|e| e.to_string())??;
    let _ = fs::remove_file(&zip);
    if !has_portable_sdk() {
        return Err("El .NET descargado no funciona.".to_string());
    }
    state.push("• .NET 10 listo.");
    Ok(())
}

/// Runs `dotnet publish`, streaming its output into the update log.
fn publish(state: &UpdaterState, source: &Path, out: &Path, commit: &str) -> Result<(), String> {
    publish_rid(state, source, out, commit, "win-x64")
}

/// `dotnet publish` for one runtime: win-x64 for this PC, linux-arm64 for a phone (single file).
fn publish_rid(state: &UpdaterState, source: &Path, out: &Path, commit: &str, rid: &str) -> Result<(), String> {
    let project = source.join(SERVER_PROJECT);
    if !project.is_file() {
        return Err(format!("El código descargado no contiene {SERVER_PROJECT}."));
    }
    let project_s = project.display().to_string();
    let out_s = out.display().to_string();
    let rev = format!("-p:SourceRevisionId={commit}");
    let mut child = dotnet_command(&[
        "publish",
        &project_s,
        "-c",
        "Release",
        "-r",
        rid,
        "--self-contained",
        "true",
        "-p:PublishSingleFile=true",
        "-o",
        &out_s,
        &rev,
        // Generated sources are only for debugging and create very long paths.
        "-p:EmitCompilerGeneratedFiles=false",
        "-nologo",
        "-clp:NoSummary;ErrorsOnly",
    ])
    .current_dir(source)
    .stdout(Stdio::piped())
    .stderr(Stdio::piped())
    .spawn()
    .map_err(|e| format!("No se pudo iniciar la compilación: {e}"))?;

    let log = Arc::clone(&state.log);
    let stderr = child.stderr.take();
    let err_thread = std::thread::spawn(move || {
        if let Some(s) = stderr {
            for line in BufReader::new(s).lines().map_while(Result::ok) {
                if let Ok(mut l) = log.lock() {
                    l.push(format!("  [ERR] {line}"));
                }
            }
        }
    });
    if let Some(s) = child.stdout.take() {
        for line in BufReader::new(s).lines().map_while(Result::ok) {
            let t = line.trim();
            if !t.is_empty() {
                state.push(format!("  {t}"));
            }
        }
    }
    let _ = err_thread.join();
    let status = child.wait().map_err(|e| e.to_string())?;
    if !status.success() {
        return Err("La compilación del servidor falló (revisa el registro).".to_string());
    }
    let exe = if rid.starts_with("win") { "Phantom.Server.exe" } else { "Phantom.Server" };
    if !out.join(exe).is_file() {
        return Err(format!("La compilación terminó sin generar {exe}."));
    }
    Ok(())
}

fn copy_tree(from: &Path, to: &Path) -> io::Result<()> {
    fs::create_dir_all(to)?;
    for entry in fs::read_dir(from)? {
        let entry = entry?;
        let target = to.join(entry.file_name());
        if entry.file_type()?.is_dir() {
            copy_tree(&entry.path(), &target)?;
        } else {
            fs::copy(entry.path(), &target)?;
        }
    }
    Ok(())
}

fn is_preserved(name: &str) -> bool {
    let lower = name.to_ascii_lowercase();
    PRESERVED_FILES.contains(&lower.as_str())
        || PRESERVED_DIRS.contains(&lower.as_str())
        || lower == VERSION_FILE
        || lower.starts_with("db.json")
}

/// Brings the player data of a server that was running from another folder (first install).
fn import_existing_data(state: &UpdaterState, from_dir: &Path) {
    let dest = server_dir();
    if from_dir == dest || !from_dir.is_dir() {
        return;
    }
    let mut copied = 0;
    if let Ok(entries) = fs::read_dir(from_dir) {
        for entry in entries.flatten() {
            let name = entry.file_name().to_string_lossy().to_string();
            if !is_preserved(&name) || name.eq_ignore_ascii_case(VERSION_FILE) {
                continue;
            }
            let target = dest.join(&name);
            if target.exists() {
                continue;
            }
            let ok = if entry.path().is_dir() {
                copy_tree(&entry.path(), &target).is_ok()
            } else {
                fs::copy(entry.path(), &target).is_ok()
            };
            if ok {
                copied += 1;
            }
        }
    }
    if copied > 0 {
        state.push(format!("• Datos del servidor anterior copiados ({copied} elementos) desde {}", from_dir.display()));
    }
}

fn backup_database(state: &UpdaterState, label: &str) {
    let dir = server_dir();
    if !dir.join("phantom.db").is_file() {
        return;
    }
    let stamp = chrono_like_stamp();
    let dest = dir.join("backups").join(format!("pre-update-{label}-{stamp}"));
    if fs::create_dir_all(&dest).is_err() {
        return;
    }
    for name in ["phantom.db", "phantom.db-wal", "phantom.db-shm"] {
        let src = dir.join(name);
        if src.is_file() {
            let _ = fs::copy(&src, dest.join(name));
        }
    }
    state.push(format!("• Copia de seguridad de la partida: {}", dest.display()));
}

fn chrono_like_stamp() -> String {
    let secs = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0);
    secs.to_string()
}

/// Stops every Phantom.Server (also one GM Tools did not start) so its files can be replaced.
/// Returns whether one was running, or an error if it would not stop.
fn stop_servers(proc_state: &ServerProcessState) -> Result<bool, String> {
    let was_running = !activator::server_pids().is_empty();
    if !was_running {
        return Ok(false);
    }
    let _ = activator::stop_local_server(proc_state);
    for _ in 0..40 {
        if activator::server_pids().is_empty() {
            // Give Windows a moment to release the files.
            std::thread::sleep(std::time::Duration::from_millis(800));
            return Ok(true);
        }
        std::thread::sleep(std::time::Duration::from_millis(250));
    }
    Err("No se pudo detener Phantom.Server para actualizarlo. Ciérralo o abre GM Tools como administrador.".to_string())
}

fn install_build(out: &Path) -> Result<(), String> {
    let dest = server_dir();
    fs::create_dir_all(&dest).map_err(|e| e.to_string())?;
    for entry in fs::read_dir(out).map_err(|e| e.to_string())? {
        let entry = entry.map_err(|e| e.to_string())?;
        let name = entry.file_name().to_string_lossy().to_string();
        let target = dest.join(&name);
        // Never overwrite player data that already exists in the installed server.
        if is_preserved(&name) && target.exists() {
            continue;
        }
        if entry.path().is_dir() {
            if target.is_dir() {
                fs::remove_dir_all(&target).map_err(|e| format!("{}: {e}", target.display()))?;
            }
            copy_tree(&entry.path(), &target).map_err(|e| format!("{}: {e}", target.display()))?;
        } else {
            fs::copy(entry.path(), &target).map_err(|e| format!("{}: {e}", target.display()))?;
        }
    }
    Ok(())
}

/// Full update: download, build and install the latest commit. `previous_exe` is the server the
/// user ran until now, so its database and game key are carried over on the first install.
pub async fn update(
    state: &UpdaterState,
    proc_state: &ServerProcessState,
    previous_exe: Option<PathBuf>,
    source: UpdateSource,
) -> Result<String, String> {
    let source = source.github()?;
    if state.busy.swap(true, Ordering::SeqCst) {
        return Err("Ya hay una actualización en curso.".to_string());
    }
    if let Ok(mut l) = state.log.lock() {
        l.clear();
    }
    let result = run_update(state, proc_state, previous_exe, &source).await;
    match &result {
        Ok(msg) => state.push(format!("✔ {msg}")),
        Err(e) => state.push(format!("✖ {e}")),
    }
    state.busy.store(false, Ordering::SeqCst);
    result
}

async fn run_update(
    state: &UpdaterState,
    proc_state: &ServerProcessState,
    previous_exe: Option<PathBuf>,
    update_source: &GitHubSource,
) -> Result<String, String> {
    state.push(format!(
        "• Buscando la última versión en github.com/{} ({})...",
        update_source.repo, update_source.branch
    ));
    let latest = latest_commit(update_source)
        .await?
        .ok_or_else(|| "El repositorio todavía no tiene versiones publicadas.".to_string())?;
    let short = &latest.commit[..latest.commit.len().min(7)];
    state.push(format!("• Versión {short}: {}", latest.message));

    ensure_dotnet(state).await?;

    let work = build_dir();
    let source = work.join("s");
    let out = work.join("o");
    let _ = fs::remove_dir_all(&source);
    let _ = fs::remove_dir_all(&out);

    state.push("• Descargando el código del servidor...");
    let src_zip = work.join(format!("phantom-{short}.zip"));
    let url = update_source.archive_url(&latest.commit);
    download(state, &url, &src_zip, "código").await?;
    {
        let (z, d) = (src_zip.clone(), source.clone());
        tauri::async_runtime::spawn_blocking(move || extract_zip(&z, &d, true))
            .await
            .map_err(|e| e.to_string())??;
    }
    let _ = fs::remove_file(&src_zip);

    state.push("• Compilando el servidor (la primera vez tarda unos minutos)...");
    {
        let log = Arc::clone(&state.log);
        let (s, o, c) = (source.clone(), out.clone(), latest.commit.clone());
        let builder = UpdaterState { busy: AtomicBool::new(true), log };
        tauri::async_runtime::spawn_blocking(move || publish(&builder, &s, &o, &c))
            .await
            .map_err(|e| e.to_string())??;
    }
    state.push("• Compilación terminada.");

    let was_running = stop_servers(proc_state)?;
    if was_running {
        state.push("• Servidor detenido para actualizarlo.");
    }

    fs::create_dir_all(server_dir()).map_err(|e| e.to_string())?;
    if let Some(prev) = previous_exe.as_ref().and_then(|p| p.parent().map(Path::to_path_buf)) {
        import_existing_data(state, &prev);
    }
    backup_database(state, short);

    state.push("• Instalando la nueva versión...");
    install_build(&out)?;
    fs::write(
        server_dir().join(VERSION_FILE),
        serde_json::to_string_pretty(&latest).map_err(|e| e.to_string())?,
    )
    .map_err(|e| e.to_string())?;

    let _ = fs::remove_dir_all(&source);
    let _ = fs::remove_dir_all(&out);

    // From now on GM Tools starts the managed server.
    let mut settings = activator::load_settings();
    settings.server_exe_path = server_exe().display().to_string();
    activator::save_settings(&settings)?;

    if !ensure_game_key(previous_exe.as_deref()) {
        state.push("⚠ No se encontró gamecommon.json (la clave de datos del juego) en este PC.");
    }

    if was_running {
        activator::start_local_server(&settings.server_exe_path, proc_state)?;
        state.push("• Servidor encendido de nuevo.");
    }
    Ok(format!("Servidor actualizado a la versión {short}."))
}

pub fn log_lines(state: &UpdaterState) -> Vec<String> {
    state.log.lock().map(|l| l.clone()).unwrap_or_default()
}


/// Builds the server for an Android phone (linux-arm64, runs inside Termux's Debian) from the
/// latest commit. Reuses the build when that commit was already built.
pub async fn build_android_server(state: &UpdaterState) -> Result<PathBuf, String> {
    let update_source = GitHubSource {
        repo: REPO.to_string(),
        branch: "main".to_string(),
    };
    state.push(format!("• Buscando la última versión en github.com/{REPO}..."));
    let latest = latest_commit(&update_source)
        .await?
        .ok_or_else(|| "El repositorio todavía no tiene versiones publicadas.".to_string())?;
    let short = latest.commit[..latest.commit.len().min(7)].to_string();
    let out = build_dir().join(format!("arm64-{short}"));
    if out.join("Phantom.Server").is_file() {
        state.push(format!("• Servidor para Android {short} ya compilado."));
        let _ = fs::write(out.join("version.txt"), format!("{} {}\n", latest.commit, latest.date));
        return Ok(out);
    }
    ensure_dotnet(state).await?;
    let work = build_dir();
    let source = work.join("sa");
    let _ = fs::remove_dir_all(&source);
    state.push("• Descargando el código del servidor...");
    let src_zip = work.join(format!("phantom-{short}-arm64.zip"));
    let url = update_source.archive_url(&latest.commit);
    download(state, &url, &src_zip, "código").await?;
    {
        let (z, d) = (src_zip.clone(), source.clone());
        tauri::async_runtime::spawn_blocking(move || extract_zip(&z, &d, true))
            .await
            .map_err(|e| e.to_string())??;
    }
    let _ = fs::remove_file(&src_zip);
    // Only one Android build is kept.
    if let Ok(entries) = fs::read_dir(&work) {
        for e in entries.flatten() {
            if e.file_name().to_string_lossy().starts_with("arm64-") {
                let _ = fs::remove_dir_all(e.path());
            }
        }
    }
    state.push("• Compilando el servidor para Android (tarda unos minutos)...");
    {
        let log = Arc::clone(&state.log);
        let (s, o, c) = (source.clone(), out.clone(), latest.commit.clone());
        let builder = UpdaterState { busy: AtomicBool::new(true), log };
        tauri::async_runtime::spawn_blocking(move || publish_rid(&builder, &s, &o, &c, "linux-arm64"))
            .await
            .map_err(|e| e.to_string())??;
    }
    let _ = fs::remove_dir_all(&source);
    let _ = fs::write(out.join("version.txt"), format!("{} {}\n", latest.commit, latest.date));
    state.push("• Compilación para Android terminada.");
    Ok(out)
}

/// Downloads the official Termux app (GitHub release of termux/termux-app, arm64 build).
pub async fn download_termux_apk(state: &UpdaterState) -> Result<PathBuf, String> {
    let v: serde_json::Value = http()?
        .get("https://api.github.com/repos/termux/termux-app/releases/latest")
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
        .map_err(|e| format!("No se pudo consultar Termux en GitHub: {e}"))?
        .json()
        .await
        .map_err(|e| e.to_string())?;
    let asset = v["assets"]
        .as_array()
        .and_then(|a| {
            a.iter().find(|x| {
                let n = x["name"].as_str().unwrap_or_default();
                n.contains("arm64-v8a") && n.ends_with(".apk")
            })
        })
        .ok_or("No se encontró el APK de Termux para arm64.")?;
    let url = asset["browser_download_url"].as_str().unwrap_or_default().to_string();
    let dest = build_dir().join("termux.apk");
    state.push("• Descargando Termux (app oficial)...");
    download(state, &url, &dest, "Termux").await?;
    Ok(dest)
}

/// gamecommon.json (the game data key) of this PC's server, if it has one.
pub fn game_key_path() -> Option<PathBuf> {
    let p = server_dir().join("gamecommon.json");
    if p.is_file() {
        return Some(p);
    }
    ensure_game_key(None);
    p.is_file().then_some(p)
}
