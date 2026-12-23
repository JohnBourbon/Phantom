//! Built-in game launcher, ported from Phantom Launcher (PhantomLauncher + LauncherUtility).
//!
//! The official 4th Anniversary NIKKE launcher cannot be used against Phantom: it integrity-checks
//! `intl_service/intl_cacert.pem` ("Error de verificación de archivos (0 2)") while its login also
//! needs the Phantom CA in that same file ("Error de red 4/60"). Phantom avoids the official
//! launcher entirely, and so do we:
//!
//! 1. Log in (or register) against Phantom ourselves: `/account/login` then `/v2/auth/login`.
//! 2. Start `nikke.exe` the way the official launcher does, through the Sail API: publish the game
//!    id and the folder of Phantom' `sail_api_impl64.dll` in the shared memory block
//!    `Sail.SharedMemory.29080`, and serve the resource path + session JSON on `\\.\pipe\goodpipe`.
//!    The game loads that DLL, reads the session from the pipe and logs straight into Phantom.

use serde::{Deserialize, Serialize};
use serde_json::{json, Value};
use std::net::{SocketAddr, ToSocketAddrs};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

/// Phantom' Sail API implementation (reads the session from `\\.\pipe\goodpipe`).
const SAIL_DLL: &[u8] = include_bytes!("../resources/sail_api_impl64.dll");

const GAME_ID: u64 = 29080;
const ACCOUNT_HOST: &str = "li-sg.intlgame.com";
const INTL_HOST: &str = "aws-na.intlgame.com";
/// ACCOUNT_SDK_KEY / SDK_KEY from INTLConfig.ini, used for the request signature.
const ACCOUNT_SDK_KEY: &str = "fbdb256e459ddcb8cd2acfe1b62d63ed";
const SDK_KEY: &str = "3d0ef5272bf6bc22fd484c18d96be5c0";
const APP_ID: &str = "09af79d65d6e4fdf2d2569f0d365739d";

static GAME_RUNNING: AtomicBool = AtomicBool::new(false);

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct LoginResult {
    pub uid: String,
    pub email: String,
    pub user_name: String,
}

pub fn md5_hex(input: &str) -> String {
    format!("{:x}", md5::compute(input.as_bytes()))
}

fn server_addr(server_ip: &str) -> Result<SocketAddr, String> {
    // A remote server on another port is reached through GM Tools' 127.0.0.1:443 forward.
    let mut settings = crate::activator::load_settings();
    settings.server_ip = server_ip.trim().to_string();
    crate::activator::ensure_forward(&settings)?;
    let host = crate::activator::connect_host(&settings);
    let ip = host.as_str();
    if ip.is_empty() {
        return Err("Configura la IP del servidor Phantom primero.".to_string());
    }
    (ip, 443)
        .to_socket_addrs()
        .map_err(|e| format!("IP del servidor no válida ({ip}): {e}"))?
        .next()
        .ok_or_else(|| format!("No se pudo resolver {ip}"))
}

/// HTTP client that sends the official host names (so Phantom routes and the cert SANs match)
/// straight to the configured Phantom server, without depending on the hosts file.
fn client(server_ip: &str) -> Result<reqwest::Client, String> {
    let addr = server_addr(server_ip)?;
    reqwest::Client::builder()
        .danger_accept_invalid_certs(true)
        .resolve(ACCOUNT_HOST, addr)
        .resolve(INTL_HOST, addr)
        .timeout(Duration::from_secs(15))
        .build()
        .map_err(|e| e.to_string())
}

/// POST like Phantom' BaseClient.SendRequest: adds seq/sdk params and the MD5 signature.
async fn send(
    http: &reqwest::Client,
    host: &str,
    path_and_query: &str,
    body: &Value,
    level_infinite: bool,
) -> Result<Value, String> {
    let ts = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0);
    let mut url = path_and_query.to_string();
    if level_infinite {
        url.push_str("&sdk_version=1.24.00.873");
    }
    url.push_str(&format!("&seq=29080-3fb18098-0d92-4fad-8c98-8063a121acb2-{ts}-10"));
    if level_infinite {
        url.push_str(&format!("&source=&ts={ts}"));
    }
    let content = body.to_string();
    let key = if level_infinite { SDK_KEY } else { ACCOUNT_SDK_KEY };
    url.push_str(&format!("&sig={}", md5_hex(&format!("{url}{content}{key}"))));

    let resp = http
        .post(format!("https://{host}{url}"))
        .header("Content-Type", "application/json; charset=UTF-8")
        .header("Accept", "/*")
        .header("Accept-Encoding", "identity")
        .body(content)
        .send()
        .await
        .map_err(|e| {
            format!("No se pudo conectar con Phantom ({e}). ¿Está el servidor encendido?")
        })?;
    let status = resp.status();
    let text = resp.text().await.map_err(|e| e.to_string())?;
    let value: Value = serde_json::from_str(&text)
        .map_err(|_| format!("Respuesta inesperada del servidor (HTTP {status}): {text}"))?;
    let ret = value.get("ret").and_then(Value::as_i64).unwrap_or(-1);
    if ret != 0 {
        let msg = value.get("msg").and_then(Value::as_str).unwrap_or("error desconocido");
        return Err(format!("El servidor respondió: {msg} (código {ret})"));
    }
    Ok(value)
}

fn device_info() -> Value {
    json!({ "lang_type": "en", "app_version": "0.0.6.566(0.0.6.566)" })
}

pub async fn register(server_ip: &str, email: &str, password_md5: &str) -> Result<(), String> {
    let email = email.trim();
    if email.is_empty() || password_md5.is_empty() {
        return Err("Escribe correo y contraseña.".to_string());
    }
    let http = client(server_ip)?;
    let body = json!({
        "device_info": device_info(),
        "verify_code": "000000",
        "account": email,
        "account_type": 1,
        "phone_area_code": "",
        "password": password_md5,
        "user_name": "",
        "birthday": "1970-01",
        "region": "724",
        "user_lang_type": "en",
        "extra_json": "",
    });
    let query = format!(
        "/account/register?account_plat_type=131&app_id={APP_ID}&lang_type=en&os=5"
    );
    send(&http, ACCOUNT_HOST, &query, &body, false)
        .await
        .map_err(|e| {
            if e.contains("2112") {
                format!("Ya existe una cuenta con el correo {email}.")
            } else {
                e
            }
        })?;
    Ok(())
}

fn str_field(v: &Value, key: &str) -> String {
    match v.get(key) {
        Some(Value::String(s)) => s.clone(),
        Some(Value::Null) | None => String::new(),
        Some(other) => other.to_string(),
    }
}

fn int_field(v: &Value, key: &str) -> i64 {
    match v.get(key) {
        Some(Value::Number(n)) => n.as_i64().unwrap_or(0),
        Some(Value::String(s)) => s.parse().unwrap_or(0),
        _ => 0,
    }
}

/// Language the player last chose inside the game (Unity PlayerPrefs "selected-locale" in
/// HKCU\Software\com.proximabeta\NIKKE). It is handed back to the game at login so the
/// session does not reset it to English.
fn game_language() -> String {
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        if let Ok(out) = std::process::Command::new("reg")
            .args(["query", r"HKCU\Software\com.proximabeta\NIKKE"])
            .creation_flags(0x0800_0000)
            .output()
        {
            let text = String::from_utf8_lossy(&out.stdout);
            for line in text.lines() {
                let line = line.trim();
                if !line.starts_with("selected-locale_h") {
                    continue;
                }
                if let Some(hex) = line.split_whitespace().last() {
                    let bytes: Vec<u8> = (0..hex.len() / 2)
                        .filter_map(|i| u8::from_str_radix(&hex[i * 2..i * 2 + 2], 16).ok())
                        .take_while(|&b| b != 0)
                        .collect();
                    let lang = String::from_utf8_lossy(&bytes).trim().to_string();
                    if !lang.is_empty() && lang.len() <= 10 && lang.chars().all(|c| c.is_ascii_alphanumeric() || c == '-' || c == '_') {
                        return lang;
                    }
                }
            }
        }
    }
    "en".to_string()
}

/// Session JSON handed to the game, field for field like Phantom' LoggedInView.Play_Click.
fn build_auth_data(auth: &Value) -> String {
    let ci = auth.get("channel_info").cloned().unwrap_or(Value::Null);
    let channel_info = json!({
        "openid": str_field(&ci, "openid"),
        "token": str_field(&ci, "token"),
        "account_type": int_field(&ci, "account_type"),
        "account": str_field(&ci, "account"),
        "phone_area_code": str_field(&ci, "phone_area_code"),
        "account_plat_type": int_field(&ci, "account_plat_type"),
        // The server always answers "en"; keep the language chosen in the game instead.
        "lang_type": game_language(),
        "is_login": ci.get("is_login").and_then(Value::as_bool).unwrap_or(false),
        "account_uid": str_field(&ci, "account_uid"),
        "account_token": str_field(&ci, "account_token"),
    });
    // Phantom stores del_account_info JSON-escaped (JsonEncodedText, relaxed) inside the string.
    let del_raw = str_field(auth, "del_account_info");
    let del_escaped = serde_json::to_string(&del_raw).unwrap_or_default();
    let del_escaped = del_escaped
        .strip_prefix('"')
        .and_then(|s| s.strip_suffix('"'))
        .unwrap_or("")
        .to_string();

    json!({
        "ret": 0,
        "msg": "",
        "method_id": 0,
        "ret_code": 0,
        "ret_msg": "",
        "extra_json": "{}",
        "openid": str_field(auth, "openid"),
        "token_expire_time": int_field(auth, "token_expire_time"),
        "first_login": int_field(auth, "first_login"),
        "reg_channel_dis": "Windows",
        "user_name": str_field(auth, "user_name"),
        "picture_url": str_field(auth, "picture_url"),
        "need_name_auth": auth.get("need_name_auth").and_then(Value::as_bool).unwrap_or(false),
        "channel_info": channel_info.to_string(),
        "bind_list": "",
        "confirm_code": "",
        "confirm_code_expire_time": 0,
        "channelid": 131,
        "token": str_field(auth, "token"),
        "gender": int_field(auth, "gender"),
        "birthday": str_field(auth, "birthday"),
        "pf": str_field(auth, "pf"),
        "pf_key": str_field(auth, "pf_key"),
        "legal_doc": "",
        "email": str_field(auth, "email"),
        "del_account_status": int_field(auth, "del_account_status"),
        "del_account_info": del_escaped,
        "del_li_account_status": -1,
        "transfer_code": "",
        "transfer_code_expire_time": 0,
        "channel": "LevelInfinite",
        "link_li_token": "",
        "link_li_uid": "",
        "oauth_code": "",
        "user_status": -1,
    })
    .to_string()
}

/// Logs in against Phantom and returns (session JSON for the game, summary for the UI).
pub async fn login(
    server_ip: &str,
    email: &str,
    password_md5: &str,
) -> Result<(String, LoginResult), String> {
    let email = email.trim();
    if email.is_empty() || password_md5.is_empty() {
        return Err("Escribe correo y contraseña.".to_string());
    }
    let http = client(server_ip)?;

    let login_body = json!({
        "account": email,
        "account_type": 1,
        "device_info": device_info(),
        "extra_json": "",
        "password": password_md5,
    });
    let query = format!("/account/login?account_plat_type=131&app_id={APP_ID}&lang_type={}&os=5", game_language());
    let account = send(&http, ACCOUNT_HOST, &query, &login_body, false)
        .await
        .map_err(|e| {
            if e.contains("2002") {
                "Correo o contraseña incorrectos.".to_string()
            } else {
                e
            }
        })?;
    let uid = str_field(&account, "uid");
    let token = str_field(&account, "token");

    let lang = game_language();
    let auth_body = json!({
        "channel_dis": "Windows",
        "login_extra_info": "{}",
        "lang_type": lang,
        "device_info": device_info(),
        "channel_info": {
            "openid": uid,
            "token": token,
            "account_type": 1,
            "account": email,
            "phone_area_code": "",
            "account_plat_type": 131,
            "lang_type": lang,
            "is_login": true,
            "account_uid": uid,
            "account_token": token,
        },
    });
    let auth = send(
        &http,
        INTL_HOST,
        "/v2/auth/login?channelid=131&gameid=29080&os=5",
        &auth_body,
        true,
    )
    .await?;

    let summary = LoginResult {
        uid: str_field(&auth, "openid"),
        email: str_field(&auth, "email"),
        user_name: str_field(&auth, "user_name"),
    };
    Ok((build_auth_data(&auth), summary))
}

/// Account remembered by GM Tools (email + MD5 of the password, which is what the server stores).
#[derive(Debug, Clone, Default, Serialize, Deserialize)]
pub struct SavedAccount {
    pub email: String,
    pub password_md5: String,
}

fn account_file() -> PathBuf {
    data_dir().join("account.json")
}

pub fn load_account() -> SavedAccount {
    std::fs::read_to_string(account_file())
        .ok()
        .and_then(|t| serde_json::from_str(&t).ok())
        .unwrap_or_default()
}

pub fn save_account(account: &SavedAccount) -> Result<(), String> {
    let path = account_file();
    if let Some(dir) = path.parent() {
        std::fs::create_dir_all(dir).map_err(|e| e.to_string())?;
    }
    let text = serde_json::to_string_pretty(account).map_err(|e| e.to_string())?;
    std::fs::write(&path, text).map_err(|e| e.to_string())
}

pub fn forget_account() -> Result<(), String> {
    let path = account_file();
    if path.exists() {
        std::fs::remove_file(&path).map_err(|e| e.to_string())?;
    }
    Ok(())
}

pub fn data_dir() -> PathBuf {
    std::env::var_os("LOCALAPPDATA")
        .map(PathBuf::from)
        .unwrap_or_else(std::env::temp_dir)
        .join("PhantomGMTools")
}

/// Folder holding Phantom' sail_api_impl64.dll; the game loads the DLL from here.
fn ensure_sail_dir() -> Result<PathBuf, String> {
    let dir = data_dir().join("sail");
    std::fs::create_dir_all(&dir).map_err(|e| format!("No se pudo crear {}: {e}", dir.display()))?;
    let dll = dir.join("sail_api_impl64.dll");
    let up_to_date = std::fs::read(&dll).map(|b| b == SAIL_DLL).unwrap_or(false);
    if !up_to_date {
        std::fs::write(&dll, SAIL_DLL)
            .map_err(|e| format!("No se pudo escribir {}: {e}", dll.display()))?;
    }
    Ok(dir)
}

/// Resource folder the official launcher gives the game (<NIKKE>\Unity\com_proximabeta_NIKKE).
/// Phantom uses the same one, so the official server and Phantom share one copy of the
/// downloaded resources instead of each needing ~28 GB of its own.
fn resource_path(game_root: &str) -> PathBuf {
    Path::new(game_root.trim()).join("Unity").join("com_proximabeta_NIKKE")
}

/// Folder older Phantom versions used (%USERPROFILE%\AppData\LocalLow\Unity).
fn legacy_resource_path() -> PathBuf {
    let appdata = std::env::var("APPDATA").unwrap_or_default();
    PathBuf::from(appdata.replace("Roaming", "LocalLow")).join("Unity")
}

/// Moves resources downloaded into the old Phantom folder into the shared one. Same drive moves
/// are just renames, so this is quick. Files the shared folder already has are kept.
fn migrate_resources(dest_root: &Path) {
    let src = legacy_resource_path().join("com.shiftup.patch");
    if !src.is_dir() {
        return;
    }
    let dest = dest_root.join("com.shiftup.patch");
    let _ = std::fs::create_dir_all(&dest);
    merge_move(&src, &dest);
    let _ = std::fs::remove_dir(&src);
}

fn merge_move(src: &Path, dest: &Path) {
    let Ok(entries) = std::fs::read_dir(src) else { return };
    for entry in entries.flatten() {
        let from = entry.path();
        let to = dest.join(entry.file_name());
        if !to.exists() {
            if std::fs::rename(&from, &to).is_ok() {
                continue;
            }
        }
        if from.is_dir() {
            let _ = std::fs::create_dir_all(&to);
            merge_move(&from, &to);
            let _ = std::fs::remove_dir(&from);
        } else if to.exists() {
            let _ = std::fs::remove_file(&from);
        }
    }
}

pub fn game_exe(game_root: &str) -> PathBuf {
    Path::new(game_root.trim()).join("NIKKE").join("game").join("nikke.exe")
}

/// Starts nikke.exe with the given session, like Phantom' LauncherUtility.
pub fn launch(game_root: &str, auth_json: &str) -> Result<(), String> {
    let exe = game_exe(game_root);
    if !exe.is_file() {
        return Err(format!("No existe {}", exe.display()));
    }
    if GAME_RUNNING.load(Ordering::SeqCst) {
        return Err("El juego ya se está ejecutando desde Phantom GM Tools.".to_string());
    }
    let sail_dir = ensure_sail_dir()?;
    let resource_path = resource_path(game_root);
    let _ = std::fs::create_dir_all(&resource_path);
    migrate_resources(&resource_path);

    // Pipe payload: [0] resource path [0] session json [0], then one more 0 (as LauncherUtility).
    let mut payload = vec![0u8];
    payload.extend_from_slice(resource_path.to_string_lossy().as_bytes());
    payload.push(0);
    payload.extend_from_slice(auth_json.as_bytes());
    payload.push(0);
    payload.push(0);

    let mut sail_dir_str = sail_dir.to_string_lossy().to_string();
    if !sail_dir_str.ends_with('\\') {
        sail_dir_str.push('\\');
    }

    sail::start(&exe, &sail_dir_str, payload)
}

#[cfg(windows)]
mod sail {
    use super::{GAME_ID, GAME_RUNNING};
    use std::path::Path;
    use std::process::Command;
    use std::sync::atomic::Ordering;
    use windows_sys::Win32::Foundation::{
        CloseHandle, GetLastError, ERROR_PIPE_CONNECTED, HANDLE, INVALID_HANDLE_VALUE,
    };
    use windows_sys::Win32::Storage::FileSystem::{
        FlushFileBuffers, WriteFile, PIPE_ACCESS_DUPLEX,
    };
    use windows_sys::Win32::System::Memory::{
        CreateFileMappingW, MapViewOfFile, UnmapViewOfFile, FILE_MAP_ALL_ACCESS,
        MEMORY_MAPPED_VIEW_ADDRESS, PAGE_READWRITE,
    };
    use windows_sys::Win32::System::Pipes::{
        ConnectNamedPipe, CreateNamedPipeW, PIPE_READMODE_BYTE, PIPE_TYPE_BYTE, PIPE_WAIT,
    };

    const MAP_SIZE: usize = 0x1000;

    fn wide(s: &str) -> Vec<u16> {
        s.encode_utf16().chain(std::iter::once(0)).collect()
    }

    /// Owned Win32 handle that can cross threads.
    struct Handle(HANDLE);
    unsafe impl Send for Handle {}
    impl Drop for Handle {
        fn drop(&mut self) {
            if !self.0.is_null() && self.0 != INVALID_HANDLE_VALUE {
                unsafe { CloseHandle(self.0) };
            }
        }
    }

    pub fn start(exe: &Path, sail_dir: &str, payload: Vec<u8>) -> Result<(), String> {
        unsafe {
            // Shared memory: u64 game id, then the DLL folder as UTF-16, null terminated.
            let map_name = wide(&format!("Sail.SharedMemory.{GAME_ID}"));
            let mapping = CreateFileMappingW(
                INVALID_HANDLE_VALUE,
                std::ptr::null(),
                PAGE_READWRITE,
                0,
                MAP_SIZE as u32,
                map_name.as_ptr(),
            );
            if mapping.is_null() {
                return Err(format!("CreateFileMapping falló (error {})", GetLastError()));
            }
            let mapping = Handle(mapping);
            let view: MEMORY_MAPPED_VIEW_ADDRESS =
                MapViewOfFile(mapping.0, FILE_MAP_ALL_ACCESS, 0, 0, MAP_SIZE);
            if view.Value.is_null() {
                return Err(format!("MapViewOfFile falló (error {})", GetLastError()));
            }
            let base = view.Value as *mut u8;
            std::ptr::write_bytes(base, 0, MAP_SIZE);
            std::ptr::copy_nonoverlapping(GAME_ID.to_le_bytes().as_ptr(), base, 8);
            let path_units: Vec<u16> = sail_dir.encode_utf16().collect();
            let max_units = (MAP_SIZE - 8) / 2 - 1;
            for (i, unit) in path_units.iter().take(max_units).enumerate() {
                std::ptr::copy_nonoverlapping(unit.to_le_bytes().as_ptr(), base.add(8 + i * 2), 2);
            }
            UnmapViewOfFile(view);

            // Named pipe the Sail DLL inside the game connects to for the session data.
            let pipe_name = wide(r"\\.\pipe\goodpipe");
            let pipe = CreateNamedPipeW(
                pipe_name.as_ptr(),
                PIPE_ACCESS_DUPLEX,
                PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT,
                1,
                64 * 1024,
                64 * 1024,
                0,
                std::ptr::null(),
            );
            if pipe == INVALID_HANDLE_VALUE {
                return Err(format!(
                    "No se pudo crear la tubería goodpipe (error {}). Cierra otros launchers de Phantom.",
                    GetLastError()
                ));
            }
            let pipe = Handle(pipe);

            let mut child = Command::new(exe)
                .current_dir(exe.parent().unwrap_or_else(|| Path::new(".")))
                .spawn()
                .map_err(|e| format!("No se pudo iniciar nikke.exe: {e}"))?;

            GAME_RUNNING.store(true, Ordering::SeqCst);

            std::thread::spawn(move || {
                let pipe = pipe;
                let connected = ConnectNamedPipe(pipe.0, std::ptr::null_mut()) != 0
                    || GetLastError() == ERROR_PIPE_CONNECTED;
                if connected {
                    let mut written: u32 = 0;
                    let mut offset = 0usize;
                    while offset < payload.len() {
                        let chunk = &payload[offset..];
                        let ok = WriteFile(
                            pipe.0,
                            chunk.as_ptr(),
                            chunk.len() as u32,
                            &mut written,
                            std::ptr::null_mut(),
                        );
                        if ok == 0 || written == 0 {
                            break;
                        }
                        offset += written as usize;
                    }
                    FlushFileBuffers(pipe.0);
                }
                drop(pipe);
            });

            // Keep the shared memory alive while the game runs, then clean up.
            std::thread::spawn(move || {
                let mapping = mapping;
                let _ = child.wait();
                drop(mapping);
                GAME_RUNNING.store(false, Ordering::SeqCst);
            });
        }
        Ok(())
    }
}

#[cfg(not(windows))]
mod sail {
    use std::path::Path;
    pub fn start(_exe: &Path, _sail_dir: &str, _payload: Vec<u8>) -> Result<(), String> {
        Err("El lanzador integrado solo funciona en Windows.".to_string())
    }
}

