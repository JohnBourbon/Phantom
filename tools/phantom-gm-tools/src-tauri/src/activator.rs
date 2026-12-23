use serde::{Deserialize, Serialize};
use std::fs;
use std::io::{BufRead, BufReader};
use std::path::{Path, PathBuf};
use std::process::{Child, Command, Stdio};
use std::sync::{Arc, Mutex};

use crate::cert_bundle::{
    append_ca_to_bundle, ensure_launcher_cert, strip_ca_from_bundle, CA_MARKER,
};

const SODIUM_DLL: &[u8] = include_bytes!("../resources/sodium.dll");

const HOSTS_START: &str = "# begin Phantom entries";
const HOSTS_END: &str = "# end Phantom entries";
const LEGACY_HOSTS_START: &str = "# begin ServerSelector entries";
const LEGACY_HOSTS_END: &str = "# end ServerSelector entries";

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivatorSettings {
    pub game_root: String,
    pub server_ip: String,
    pub api_base_url: String,
    pub offline_mode: bool,
    pub server_exe_path: String,
    /// HTTPS port of the Phantom server. Not 443 (e.g. 8443 on an Android or VPS server):
    /// the game is pointed at 127.0.0.1 and Windows forwards 127.0.0.1:443 to server_ip:port.
    #[serde(default = "default_port")]
    pub server_port: u16,
    /// CA that issued a remote server's certificate (PEM), trusted by the game besides this PC's.
    #[serde(default)]
    pub remote_ca_pem: String,
}

fn default_port() -> u16 {
    443
}

fn is_loopback(ip: &str) -> bool {
    let ip = ip.trim();
    ip.eq_ignore_ascii_case("localhost") || ip.starts_with("127.") || ip == "::1"
}

/// True when the game reaches the server through the 127.0.0.1:443 port forward.
pub fn uses_forward(settings: &ActivatorSettings) -> bool {
    settings.server_port != 443 && !is_loopback(&settings.server_ip)
}

/// Address GM Tools and the game connect to on port 443 for the configured server.
pub fn connect_host(settings: &ActivatorSettings) -> String {
    if uses_forward(settings) {
        "127.0.0.1".to_string()
    } else {
        settings.server_ip.trim().to_string()
    }
}

fn hidden(cmd: &mut Command) {
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x08000000);
    }
    let _ = cmd;
}

fn netsh(args: &[&str]) -> std::io::Result<std::process::Output> {
    let mut cmd = Command::new("netsh");
    cmd.args(args);
    hidden(&mut cmd);
    cmd.output()
}

/// Creates the 127.0.0.1:443 forward when the saved settings use a remote server on another
/// port, so Play and Create account work even if Activate Phantom was not pressed again.
pub fn ensure_forward(settings: &ActivatorSettings) -> Result<(), String> {
    if !uses_forward(settings) {
        return Ok(());
    }
    let wanted = format!("{}", settings.server_port);
    let current = netsh(&["interface", "portproxy", "show", "v4tov4"])
        .map(|o| String::from_utf8_lossy(&o.stdout).to_string())
        .unwrap_or_default();
    let present = current.lines().any(|l| {
        let f: Vec<&str> = l.split_whitespace().collect();
        f.len() >= 4 && f[0] == "127.0.0.1" && f[1] == "443" && f[2] == settings.server_ip.trim() && f[3] == wanted
    });
    if present {
        return Ok(());
    }
    if !server_pids().is_empty() {
        return Err("Detén el servidor local (Paso 2) antes de usar un servidor remoto: los dos usan el puerto 443 de este PC.".to_string());
    }
    add_forward(&settings.server_ip, settings.server_port)
}

/// Removes GM Tools' 127.0.0.1:443 forward, if any. Run when GM Tools starts and closes, so the
/// port is free for other local servers; Play and Create account add it back when needed.
pub fn remove_forward() {
    let _ = netsh(&["interface", "portproxy", "delete", "v4tov4", "listenaddress=127.0.0.1", "listenport=443"]);
}

/// Where Windows forwards 127.0.0.1:443, as (address, port), if it does.
fn current_forward() -> Option<(String, u16)> {
    let out = netsh(&["interface", "portproxy", "show", "v4tov4"]).ok()?;
    parse_forward(&String::from_utf8_lossy(&out.stdout))
}

fn parse_forward(table: &str) -> Option<(String, u16)> {
    table.lines().find_map(|line| {
        let cols: Vec<&str> = line.split_whitespace().collect();
        match cols[..] {
            ["127.0.0.1", "443", ip, port] => Some((ip.to_string(), port.parse().ok()?)),
            _ => None,
        }
    })
}

/// Applies the saved settings if the PC is still set up for something else, e.g. the fields were
/// changed from a remote server to 127.0.0.1 without pressing Activate.
pub fn ensure_applied() -> Result<(), String> {
    let settings = load_settings();
    let wanted_forward = uses_forward(&settings)
        .then(|| (settings.server_ip.trim().to_string(), settings.server_port));
    let entries = build_hosts_entries(&connect_host(&settings), settings.offline_mode);
    let hosts = fs::read_to_string(hosts_file_path()).unwrap_or_default();
    let hosts_ok = hosts.replace("\r\n", "\n").contains(&entries.replace("\r\n", "\n"));
    let sodium_ok = resolve_nikke_paths(&settings.game_root)
        .ok()
        .and_then(|p| fs::read(p.sodium_path).ok())
        .map(|b| is_phantom_sodium(&b))
        .unwrap_or(false);
    let network_ok = !settings.offline_mode || crate::offline_net::is_ready();
    if hosts_ok && sodium_ok && network_ok && current_forward() == wanted_forward {
        return Ok(());
    }
    reapply()
}

/// Applies the saved settings again, e.g. after an update replaced the patched game files.
pub fn reapply() -> Result<(), String> {
    let settings = load_settings();
    apply_switch(
        false,
        settings.game_root.clone(),
        settings.server_ip.clone(),
        settings.offline_mode,
        settings.server_port,
    )
    .map(|_| ())
}

/// Forwards 127.0.0.1:443 to the remote server (Windows' built-in portproxy, kept across reboots).
fn add_forward(ip: &str, port: u16) -> Result<(), String> {
    remove_forward();
    // portproxy needs the IP Helper service.
    let mut sc = Command::new("sc");
    sc.args(["start", "iphlpsvc"]);
    hidden(&mut sc);
    let _ = sc.output();
    let connect_address = format!("connectaddress={}", ip.trim());
    let connect_port = format!("connectport={port}");
    let out = netsh(&[
        "interface", "portproxy", "add", "v4tov4",
        "listenaddress=127.0.0.1", "listenport=443",
        &connect_address, &connect_port,
    ])
    .map_err(|e| format!("No se pudo ejecutar netsh: {e}"))?;
    if !out.status.success() {
        return Err(format!(
            "No se pudo redirigir el puerto 443 a {}:{port} (ejecuta GM Tools como Administrador): {}",
            ip.trim(),
            String::from_utf8_lossy(&out.stdout).trim()
        ));
    }
    Ok(())
}

fn base64_encode(bytes: &[u8]) -> String {
    const T: &[u8; 64] = b"ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    let mut out = String::new();
    for chunk in bytes.chunks(3) {
        let b = [chunk[0], *chunk.get(1).unwrap_or(&0), *chunk.get(2).unwrap_or(&0)];
        let n = ((b[0] as u32) << 16) | ((b[1] as u32) << 8) | b[2] as u32;
        out.push(T[(n >> 18) as usize & 63] as char);
        out.push(T[(n >> 12) as usize & 63] as char);
        out.push(if chunk.len() > 1 { T[(n >> 6) as usize & 63] as char } else { '=' });
        out.push(if chunk.len() > 2 { T[n as usize & 63] as char } else { '=' });
    }
    out
}

impl Default for ActivatorSettings {
    fn default() -> Self {
        let default_exe = std::env::current_exe()
            .ok()
            .and_then(|p| p.parent().map(|d| d.join("Phantom.Server.exe")))
            .filter(|p| p.exists())
            .map(|p| p.to_string_lossy().to_string())
            .unwrap_or_default();

        Self {
            game_root: r"C:\NIKKE".to_string(),
            server_ip: "127.0.0.1".to_string(),
            api_base_url: "https://127.0.0.1".to_string(),
            offline_mode: false,
            server_exe_path: default_exe,
            server_port: 443,
            remote_ca_pem: String::new(),
        }
    }
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct ActivatorStatus {
    pub mode: String,
    pub offline_mode: bool,
    pub game_path_valid: bool,
    pub game_path_error: Option<String>,
    pub launcher_exists: bool,
    pub integrity: String,
    pub server_running: bool,
    pub offline: OfflineStatus,
    pub settings: ActivatorSettings,
}

/// What the local server has saved for playing without internet. The server writes it to
/// cache/offline-status.json every time it starts.
#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all(serialize = "camelCase", deserialize = "PascalCase"), default)]
pub struct OfflineStatus {
    pub ready: bool,
    pub version: String,
    pub missing: Vec<String>,
}

fn offline_status(settings: &ActivatorSettings) -> OfflineStatus {
    Path::new(settings.server_exe_path.trim())
        .parent()
        .and_then(|dir| fs::read(dir.join("cache").join("offline-status.json")).ok())
        .and_then(|bytes| serde_json::from_slice(&bytes).ok())
        .unwrap_or_default()
}

pub struct ServerProcessState {
    pub child: Mutex<Option<Child>>,
    pub logs: Arc<Mutex<Vec<String>>>,
}

impl Default for ServerProcessState {
    fn default() -> Self {
        Self {
            child: Mutex::new(None),
            logs: Arc::new(Mutex::new(Vec::new())),
        }
    }
}

fn settings_file_path() -> PathBuf {
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            return dir.join("phantom_gm_settings.json");
        }
    }
    PathBuf::from("phantom_gm_settings.json")
}

pub fn load_settings() -> ActivatorSettings {
    let path = settings_file_path();
    fs::read_to_string(path)
        .ok()
        .and_then(|raw| serde_json::from_str::<ActivatorSettings>(&raw).ok())
        .unwrap_or_default()
}

pub fn save_settings(settings: &ActivatorSettings) -> Result<(), String> {
    let path = settings_file_path();
    let json = serde_json::to_string_pretty(settings).map_err(|e| e.to_string())?;
    fs::write(path, json).map_err(|e| format!("No se pudo guardar la configuración: {e}"))
}

fn hosts_file_path() -> PathBuf {
    #[cfg(windows)]
    {
        let windir = std::env::var("SystemRoot").unwrap_or_else(|_| r"C:\Windows".to_string());
        PathBuf::from(windir)
            .join("System32")
            .join("drivers")
            .join("etc")
            .join("hosts")
    }
    #[cfg(not(windows))]
    {
        PathBuf::from("/etc/hosts")
    }
}

/// Phantom's patched libsodium (this build's copy, or an older one carrying the Phantom name).
fn is_phantom_sodium(bytes: &[u8]) -> bool {
    if bytes == SODIUM_DLL {
        return true;
    }
    let text = String::from_utf8_lossy(bytes).to_lowercase();
    text.contains("phantom")
}

struct NikkePaths {
    game_plugins_dir: PathBuf,
    game_cert: PathBuf,
    launcher_exe: Option<PathBuf>,
    launcher_cert: Option<PathBuf>,
    sodium_path: PathBuf,
    sodium_backup: PathBuf,
}

fn resolve_nikke_paths(base_path: &str) -> Result<NikkePaths, String> {
    let root = Path::new(base_path.trim());
    let game_base = root.join("NIKKE").join("game");
    if !game_base.is_dir() {
        return Err(format!("No existe la carpeta \"{}\"", game_base.display()));
    }

    let plugins = game_base.join("nikke_Data").join("Plugins").join("x86_64");
    let mut game_cert = plugins.join("intl_cacert.pem");
    if !game_cert.exists() {
        game_cert = plugins.join("cacert.pem");
    }
    if !game_cert.exists() {
        return Err(format!(
            "No se encontró el certificado del juego en \"{}\"",
            plugins.display()
        ));
    }

    let launcher_dir = root.join("Launcher");
    let (launcher_exe, launcher_cert) = if launcher_dir.is_dir() {
        let exe = launcher_dir.join("nikke_launcher.exe");
        let cert = launcher_dir.join("intl_service").join("intl_cacert.pem");
        (
            exe.exists().then_some(exe),
            cert.parent().map_or(false, |d| d.is_dir()).then_some(cert),
        )
    } else {
        (None, None)
    };

    Ok(NikkePaths {
        sodium_path: plugins.join("sodium.dll"),
        sodium_backup: plugins.join("sodium.dll.bak"),
        game_plugins_dir: plugins,
        game_cert,
        launcher_exe,
        launcher_cert,
    })
}

fn strip_hosts_block(content: &str, start_marker: &str, end_marker: &str) -> String {
    let mut result = content.to_string();
    while let Some(start) = result.find(start_marker) {
        if let Some(rel_end) = result[start..].find(end_marker) {
            let end = start + rel_end + end_marker.len();
            let trim_start = if start > 0 && result.as_bytes()[start - 1] == b'\n' {
                if start > 1 && result.as_bytes()[start - 2] == b'\r' {
                    start - 2
                } else {
                    start - 1
                }
            } else {
                start
            };
            result.replace_range(trim_start..end, "");
        } else {
            break;
        }
    }
    result
}

fn revert_hosts(path: &Path) -> Result<(), String> {
    let content = fs::read_to_string(path)
        .map_err(|e| format!("No se pudo leer hosts ({}): {e}", path.display()))?;
    let cleaned = strip_hosts_block(&content, HOSTS_START, HOSTS_END);
    let cleaned = strip_hosts_block(&cleaned, LEGACY_HOSTS_START, LEGACY_HOSTS_END);
    fs::write(path, cleaned).map_err(|e| {
        format!(
            "No se pudo escribir hosts ({}). Ejecuta Phantom GM Tools como Administrador: {e}",
            path.display()
        )
    })
}

fn build_hosts_entries(ip: &str, offline_mode: bool) -> String {
    let mut lines = vec![
        HOSTS_START.to_string(),
        format!("{ip} global-lobby.nikke-kr.com"),
    ];
    if offline_mode {
        lines.push(format!("{ip} cloud.nikke-kr.com"));
    }
    lines.extend([
        format!("{ip} jp-lobby.nikke-kr.com"),
        format!("{ip} us-lobby.nikke-kr.com"),
        format!("{ip} kr-lobby.nikke-kr.com"),
        format!("{ip} sea-lobby.nikke-kr.com"),
        format!("{ip} hmt-lobby.nikke-kr.com"),
        format!("{ip} aws-na-dr.intlgame.com"),
        format!("{ip} sg-vas.intlgame.com"),
        format!("{ip} aws-na.intlgame.com"),
        format!("{ip} na-community.playerinfinite.com"),
        format!("{ip} common-web.intlgame.com"),
        format!("{ip} li-sg.intlgame.com"),
        "255.255.221.21 na.fleetlogd.com".to_string(),
        format!("{ip} www.jupiterlauncher.com"),
        format!("{ip} data-aws-na.intlgame.com"),
        "255.255.221.21 sentry.io".to_string(),
        HOSTS_END.to_string(),
    ]);
    lines.join("\r\n")
}


/// Process IDs of every running Phantom.Server.exe, including ones GM Tools did not start
/// (left running by an earlier GM Tools session, an update, or started by hand).
pub fn server_pids() -> Vec<u32> {
    pids_of("Phantom.Server.exe")
}

#[cfg(windows)]
pub fn pids_of(exe: &str) -> Vec<u32> {
    use windows_sys::Win32::Foundation::{CloseHandle, INVALID_HANDLE_VALUE};
    use windows_sys::Win32::System::Diagnostics::ToolHelp::{
        CreateToolhelp32Snapshot, Process32FirstW, Process32NextW, PROCESSENTRY32W, TH32CS_SNAPPROCESS,
    };
    let mut pids = Vec::new();
    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE {
            return pids;
        }
        let mut entry: PROCESSENTRY32W = std::mem::zeroed();
        entry.dwSize = std::mem::size_of::<PROCESSENTRY32W>() as u32;
        let mut ok = Process32FirstW(snap, &mut entry) != 0;
        while ok {
            let len = entry.szExeFile.iter().position(|&c| c == 0).unwrap_or(entry.szExeFile.len());
            let name = String::from_utf16_lossy(&entry.szExeFile[..len]);
            if name.eq_ignore_ascii_case(exe) {
                pids.push(entry.th32ProcessID);
            }
            ok = Process32NextW(snap, &mut entry) != 0;
        }
        CloseHandle(snap);
    }
    pids
}

#[cfg(not(windows))]
pub fn pids_of(_exe: &str) -> Vec<u32> {
    Vec::new()
}

#[cfg(windows)]
fn kill_pid(pid: u32) {
    use windows_sys::Win32::Foundation::CloseHandle;
    use windows_sys::Win32::System::Threading::{OpenProcess, TerminateProcess, PROCESS_TERMINATE};
    unsafe {
        let h = OpenProcess(PROCESS_TERMINATE, 0, pid);
        if !h.is_null() {
            TerminateProcess(h, 1);
            CloseHandle(h);
        }
    }
}

#[cfg(not(windows))]
fn kill_pid(_pid: u32) {}

pub fn hosts_redirects(host: &str) -> bool {
    fs::read_to_string(hosts_file_path()).map(|t| t.contains(host)).unwrap_or(false)
}

fn hosts_points_to_phantom() -> bool {
    fs::read_to_string(hosts_file_path())
        .map(|t| t.contains(HOSTS_START))
        .unwrap_or(false)
}

/// Reads a CA certificate file (PEM, or DER like Android's eeb98093.0) and stores it as PEM.
pub fn import_remote_ca(path: &str) -> Result<String, String> {
    let bytes = fs::read(path.trim()).map_err(|e| format!("No se pudo leer {path}: {e}"))?;
    let text = String::from_utf8_lossy(&bytes);
    let pem = if let Some(start) = text.find("-----BEGIN CERTIFICATE-----") {
        let end_marker = "-----END CERTIFICATE-----";
        let end = text[start..]
            .find(end_marker)
            .map(|e| start + e + end_marker.len())
            .ok_or("El archivo PEM está incompleto.")?;
        text[start..end].replace("\r\n", "\n")
    } else if bytes.first() == Some(&0x30) {
        let b64 = base64_encode(&bytes);
        let lines: Vec<String> = b64
            .as_bytes()
            .chunks(64)
            .map(|c| String::from_utf8_lossy(c).to_string())
            .collect();
        format!("-----BEGIN CERTIFICATE-----\n{}\n-----END CERTIFICATE-----", lines.join("\n"))
    } else {
        return Err("El archivo no es un certificado (PEM o DER).".to_string());
    };
    let mut settings = load_settings();
    settings.remote_ca_pem = pem;
    save_settings(&settings)?;
    Ok("Certificado del servidor importado. Pulsa Activar Phantom para aplicarlo.".to_string())
}

pub fn clear_remote_ca() -> Result<(), String> {
    let mut settings = load_settings();
    settings.remote_ca_pem.clear();
    save_settings(&settings)
}

pub fn check_status(state: &ServerProcessState) -> ActivatorStatus {
    let settings = load_settings();
    let hosts_text = fs::read_to_string(hosts_file_path()).unwrap_or_default();
    let using_local = hosts_text.contains("global-lobby.nikke-kr.com");
    let offline = hosts_text.contains("cloud.nikke-kr.com");

    let mut running = false;
    if let Ok(mut guard) = state.child.lock() {
        if let Some(child) = guard.as_mut() {
            match child.try_wait() {
                Ok(None) => running = true,
                _ => *guard = None,
            }
        }
    }

    if !running {
        running = !server_pids().is_empty();
    }

    let offline_state = offline_status(&settings);
    match resolve_nikke_paths(&settings.game_root) {
        Ok(paths) => {
            let integrity = if !using_local {
                "Official server".to_string()
            } else {
                let game_ok = fs::read_to_string(&paths.game_cert)
                    .map(|c| c.contains(CA_MARKER))
                    .unwrap_or(false);
                let launcher_ok = paths
                    .launcher_cert
                    .as_ref()
                    .map(|p| crate::cert_bundle::launcher_bundle_state(p))
                    .map(|state| state == crate::cert_bundle::LauncherBundleState::Pristine)
                    .unwrap_or(true);
                if !launcher_ok {
                    "Launcher cert must stay pristine".to_string()
                } else if !game_ok {
                    "SSL Cert Patch missing (Game)".to_string()
                } else if !paths.sodium_path.exists() {
                    "sodium.dll missing".to_string()
                } else {
                    "OK".to_string()
                }
            };

            ActivatorStatus {
                mode: if using_local { "local" } else { "official" }.to_string(),
                offline_mode: offline,
                game_path_valid: true,
                game_path_error: None,
                launcher_exists: paths.launcher_exe.is_some(),
                integrity,
                server_running: running,
                offline: offline_state,
                settings,
            }
        }
        Err(err) => ActivatorStatus {
            mode: if using_local { "local" } else { "official" }.to_string(),
            offline_mode: offline,
            game_path_valid: false,
            game_path_error: Some(err),
            launcher_exists: false,
            integrity: "Game path not configured".to_string(),
            server_running: running,
            offline: offline_state,
            settings,
        },
    }
}

pub fn apply_switch(
    use_official: bool,
    game_root: String,
    server_ip: String,
    offline_mode: bool,
    server_port: u16,
) -> Result<String, String> {
    let mut settings = load_settings();
    settings.game_root = game_root.trim().to_string();
    settings.server_ip = server_ip.trim().to_string();
    settings.offline_mode = offline_mode;
    settings.server_port = if server_port == 0 { 443 } else { server_port };
    settings.api_base_url = format!("https://{}", connect_host(&settings));
    save_settings(&settings)?;

    let paths = resolve_nikke_paths(&settings.game_root)?;
    let hosts_path = hosts_file_path();

    if use_official {
        revert_hosts(&hosts_path)?;
        remove_forward();
        crate::offline_net::remove();
        if paths.sodium_backup.exists() {
            fs::copy(&paths.sodium_backup, &paths.sodium_path)
                .map_err(|e| format!("No se pudo restaurar sodium.dll: {e}"))?;
        }
        // The original libsodium is under 300 KB; the patched one is larger. If the patched copy
        // is still there (no backup was kept), the official server rejects every request.
        let still_patched = fs::read(&paths.sodium_path)
            .map(|b| is_phantom_sodium(&b))
            .unwrap_or(false);
        if still_patched {
            return Err("sodium.dll sigue parcheado y no hay copia original. Abre el launcher oficial y usa \"Herramienta de verificación\" o reparar archivos para que lo vuelva a descargar.".to_string());
        }
        if let Some(lc) = &paths.launcher_cert {
            ensure_launcher_cert(lc, None)?;
        }
        strip_ca_from_bundle(&paths.game_cert)?;
        Ok("Modo Oficial restaurado correctamente.".to_string())
    } else {
        if settings.server_ip.is_empty() {
            return Err("Debes ingresar una IP de servidor válida.".to_string());
        }
        if offline_mode && !is_loopback(&settings.server_ip) {
            return Err("El modo offline necesita el servidor en este PC: pon 127.0.0.1 y el puerto 443.".to_string());
        }
        if uses_forward(&settings) {
            if !server_pids().is_empty() {
                return Err("Detén el servidor local (Paso 2) antes de usar un servidor remoto: los dos usan el puerto 443 de este PC.".to_string());
            }
            add_forward(&settings.server_ip, settings.server_port)?;
        } else {
            remove_forward();
        }
        if offline_mode {
            crate::offline_net::ensure()?;
        } else {
            crate::offline_net::remove();
        }
        revert_hosts(&hosts_path)?;
        let current = fs::read_to_string(&hosts_path).unwrap_or_default();
        let entries = build_hosts_entries(&connect_host(&settings), offline_mode);
        let new_hosts = format!("{}\r\n{}\r\n", current.trim_end(), entries);
        fs::write(&hosts_path, new_hosts).map_err(|e| {
            format!(
                "No se pudo modificar hosts. Ejecuta Phantom GM Tools como Administrador: {e}"
            )
        })?;

        crate::certs::install_ca_in_windows()?;
        crate::certs::install_remote_ca_in_windows(&settings.remote_ca_pem)?;

        if !paths.sodium_path.exists() {
            return Err(format!(
                "No se encontró sodium.dll en {}",
                paths.game_plugins_dir.display()
            ));
        }
        let orig_bytes = fs::read(&paths.sodium_path).map_err(|e| e.to_string())?;
        // Back up whatever the game has unless it is already Phantom's copy, so Restore Official
        // always has the real file to put back.
        if !is_phantom_sodium(&orig_bytes) {
            fs::write(&paths.sodium_backup, &orig_bytes)
                .map_err(|e| format!("No se pudo crear respaldo de sodium.dll: {e}"))?;
        }
        fs::write(&paths.sodium_path, SODIUM_DLL)
            .map_err(|e| format!("No se pudo parchear sodium.dll (cierra el juego primero): {e}"))?;

        // The 4th Anniversary launcher compares intl_cacert.pem as a whole file and shows
        // "Error de verificación de archivos (0 2)" for any change — appending the CA included
        // (verified live on 2026-12-10). Its intl_service links mbedTLS, so it only trusts that
        // bundle and ignores the Windows Root store, which is why login then fails with
        // "Error de red 4/60". The official launcher therefore cannot talk to Phantom; Phantom
        // hits the same wall and ships its own launcher instead. Keep the file vendor-pristine and
        // heal any leftovers from older builds.
        if let Some(lc) = &paths.launcher_cert {
            ensure_launcher_cert(lc, None)?;
        }
        let mut ca = crate::certs::ca_pem_text()?;
        let remote_ca = settings.remote_ca_pem.trim();
        if !remote_ca.is_empty() && !ca.contains(remote_ca) {
            ca = format!("{}\n{}", ca.trim_end(), remote_ca);
        }
        append_ca_to_bundle(&paths.game_cert, &ca)?;

        Ok(if uses_forward(&settings) {
            format!(
                "Servidor Phantom activado ({}:{}) y parches aplicados.",
                settings.server_ip, settings.server_port
            )
        } else {
            format!("Servidor Phantom activado ({}) y parches aplicados.", settings.server_ip)
        })
    }
}

pub fn start_local_server(exe_path: &str, state: &ServerProcessState) -> Result<(), String> {
    let exe = Path::new(exe_path.trim());
    if !exe.is_file() {
        return Err(format!("No existe el ejecutable: {}", exe.display()));
    }

    let mut guard = state.child.lock().map_err(|_| "Lock error".to_string())?;
    if let Some(existing) = guard.as_mut() {
        if existing.try_wait().ok().flatten().is_none() {
            return Err("Phantom.Server ya está en ejecución.".to_string());
        }
    }
    if !server_pids().is_empty() {
        return Err("Phantom.Server ya está en ejecución (en segundo plano). Pulsa Detener para pararlo.".to_string());
    }
    if uses_forward(&load_settings()) && hosts_points_to_phantom() {
        return Err("Phantom está activado con un servidor remoto. Para usar el servidor local, pon 127.0.0.1 y el puerto 443 en el Paso 1 y pulsa Activar Phantom.".to_string());
    }

    // A forward left from a remote server would take 127.0.0.1:443 away from the local one.
    if current_forward().is_some() {
        remove_forward();
    }

    if let Ok(mut logs) = state.logs.lock() {
        logs.clear();
        logs.push(format!("[Phantom GM] Iniciando {}...", exe.display()));
    }

    // The server's HTTPS certificate is issued by this PC's own CA.
    crate::certs::deploy_site_cert(exe.parent().unwrap_or_else(|| Path::new(".")))?;

    let mut cmd = Command::new(exe);
    cmd.arg("--headless")
        .current_dir(exe.parent().unwrap_or_else(|| Path::new(".")))
        // Lets the server read the installed game's version and save what offline mode needs.
        .env("PHANTOM_GAME_ROOT", load_settings().game_root.trim())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x08000000);
    }
    let mut child = cmd
        .spawn()
        .map_err(|e| format!("No se pudo iniciar Phantom.Server: {e}"))?;

    if let Some(stdout) = child.stdout.take() {
        let logs = Arc::clone(&state.logs);
        std::thread::spawn(move || {
            for line in BufReader::new(stdout).lines().map_while(Result::ok) {
                if let Ok(mut l) = logs.lock() {
                    l.push(line);
                    if l.len() > 300 {
                        let excess = l.len() - 300;
                        l.drain(0..excess);
                    }
                }
            }
        });
    }
    if let Some(stderr) = child.stderr.take() {
        let logs = Arc::clone(&state.logs);
        std::thread::spawn(move || {
            for line in BufReader::new(stderr).lines().map_while(Result::ok) {
                if let Ok(mut l) = logs.lock() {
                    l.push(format!("[ERR] {line}"));
                    if l.len() > 300 {
                        let excess = l.len() - 300;
                        l.drain(0..excess);
                    }
                }
            }
        });
    }

    *guard = Some(child);
    Ok(())
}

pub fn stop_local_server(state: &ServerProcessState) -> Result<(), String> {
    let mut guard = state.child.lock().map_err(|_| "Lock error".to_string())?;
    let mut stopped = false;
    if let Some(mut child) = guard.take() {
        let _ = child.kill();
        let _ = child.wait();
        stopped = true;
    }
    // Also stop a server GM Tools did not start itself (e.g. left running in the background).
    for pid in server_pids() {
        kill_pid(pid);
        stopped = true;
    }
    if stopped {
        if let Ok(mut logs) = state.logs.lock() {
            logs.push("[Phantom GM] Servidor detenido.".to_string());
        }
    }
    Ok(())
}

#[cfg(test)]
mod offline_tests {
    use super::*;

    #[test]
    fn reads_the_status_the_server_writes() {
        let s: OfflineStatus =
            serde_json::from_str(r#"{"Ready":true,"Version":"659","Missing":[]}"#).unwrap();
        assert!(s.ready && s.version == "659" && s.missing.is_empty());
        let ui = serde_json::to_value(&s).unwrap();
        assert_eq!(ui["ready"], true);
    }

    #[test]
    fn finds_the_port_forward() {
        let table = "\r\nDireccion Puerto Direccion Puerto\r\n--------- ------\r\n127.0.0.1       443         10.0.0.5  8443\r\n";
        assert_eq!(parse_forward(table), Some(("10.0.0.5".to_string(), 8443)));
        assert_eq!(parse_forward("127.0.0.1  80  10.0.0.5  8443"), None);
    }

    #[test]
    fn offline_mode_redirects_the_resource_cdn() {
        assert!(build_hosts_entries("127.0.0.1", true).contains("127.0.0.1 cloud.nikke-kr.com"));
        assert!(!build_hosts_entries("127.0.0.1", false).contains("cloud.nikke-kr.com"));
    }
}
