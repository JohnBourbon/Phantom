#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]

use reqwest::{Client, Method};
use serde_json::{json, Value};
use tauri::State;
use url::Url;

mod activator;
mod android;
mod android_noroot;
mod cert_bundle;
mod gamepatch;
mod launcher;
mod offline_net;
mod updater;
mod selfupdate;
mod certs;

const GM_TOKEN_TARGET: &str = "Phantom.GMTools.AdminToken";

#[cfg(windows)]
mod credential_store {
    use std::{ffi::c_void, mem::zeroed, ptr};

    #[repr(C)]
    struct FileTime {
        low: u32,
        high: u32,
    }

    #[repr(C)]
    struct CredentialW {
        flags: u32,
        kind: u32,
        target_name: *mut u16,
        comment: *mut u16,
        last_written: FileTime,
        credential_blob_size: u32,
        credential_blob: *mut u8,
        persist: u32,
        attribute_count: u32,
        attributes: *mut c_void,
        target_alias: *mut u16,
        user_name: *mut u16,
    }

    #[link(name = "Advapi32")]
    unsafe extern "system" {
        fn CredWriteW(credential: *const CredentialW, flags: u32) -> i32;
        fn CredReadW(
            target: *const u16,
            kind: u32,
            flags: u32,
            credential: *mut *mut CredentialW,
        ) -> i32;
        fn CredDeleteW(target: *const u16, kind: u32, flags: u32) -> i32;
        fn CredFree(buffer: *mut c_void);
    }

    fn wide(value: &str) -> Vec<u16> {
        value.encode_utf16().chain(Some(0)).collect()
    }

    pub fn write(target: &str, secret: &[u8]) -> Result<(), String> {
        let target_name = wide(target);
        let user_name = wide("Phantom GM Tools");
        let credential = CredentialW {
            flags: 0,
            kind: 1,
            target_name: target_name.as_ptr() as *mut u16,
            comment: ptr::null_mut(),
            last_written: unsafe { zeroed() },
            credential_blob_size: secret.len() as u32,
            credential_blob: secret.as_ptr() as *mut u8,
            persist: 2,
            attribute_count: 0,
            attributes: ptr::null_mut(),
            target_alias: ptr::null_mut(),
            user_name: user_name.as_ptr() as *mut u16,
        };
        if unsafe { CredWriteW(&credential, 0) } == 0 {
            return Err("Windows no pudo guardar el token.".to_string());
        }
        Ok(())
    }

    pub fn read(target: &str) -> Result<Option<Vec<u8>>, String> {
        let target_name = wide(target);
        let mut credential = ptr::null_mut();
        if unsafe { CredReadW(target_name.as_ptr(), 1, 0, &mut credential) } == 0 {
            let err = std::io::Error::last_os_error();
            if err.raw_os_error() == Some(1168) {
                return Ok(None);
            }
            return Err("Windows no pudo leer el token guardado.".to_string());
        }
        let bytes = unsafe {
            let cred = &*credential;
            let slice =
                std::slice::from_raw_parts(cred.credential_blob, cred.credential_blob_size as usize);
            let copy = slice.to_vec();
            CredFree(credential as *mut c_void);
            copy
        };
        Ok(Some(bytes))
    }

    pub fn delete(target: &str) -> Result<(), String> {
        let target_name = wide(target);
        let _ = unsafe { CredDeleteW(target_name.as_ptr(), 1, 0) };
        Ok(())
    }
}

#[cfg(not(windows))]
mod credential_store {
    pub fn write(_target: &str, _secret: &[u8]) -> Result<(), String> {
        Ok(())
    }
    pub fn read(_target: &str) -> Result<Option<Vec<u8>>, String> {
        Ok(None)
    }
    pub fn delete(_target: &str) -> Result<(), String> {
        Ok(())
    }
}

struct HttpState {
    client: Client,
}

#[tauri::command]
fn save_gm_token(token: String) -> Result<(), String> {
    credential_store::write(GM_TOKEN_TARGET, token.trim().as_bytes())
}

#[tauri::command]
fn load_saved_gm_token() -> Result<Option<String>, String> {
    credential_store::read(GM_TOKEN_TARGET)?
        .map(|bytes| String::from_utf8(bytes).map_err(|_| "Token guardado inválido.".to_string()))
        .transpose()
}

#[tauri::command]
fn clear_gm_token() -> Result<(), String> {
    credential_store::delete(GM_TOKEN_TARGET)
}

#[tauri::command]
async fn phantom_api_request(
    state: State<'_, HttpState>,
    base_url: String,
    method: String,
    path: String,
    token: Option<String>,
    body: Option<Value>,
) -> Result<Value, String> {
    let base = Url::parse(base_url.trim().trim_end_matches('/'))
        .map_err(|e| format!("URL de servidor inválida: {e}"))?;
    let clean_path = if path.starts_with('/') {
        path
    } else {
        format!("/{path}")
    };
    let full_url = format!("{}{}", base.as_str().trim_end_matches('/'), clean_path);
    let http_method = Method::from_bytes(method.to_uppercase().as_bytes())
        .map_err(|_| format!("Método HTTP inválido: {method}"))?;

    let mut req = state.client.request(http_method, &full_url);
    if let Some(tok) = token.filter(|t| !t.trim().is_empty()) {
        req = req.header("Authorization", format!("Bearer {}", tok.trim()));
    }
    if let Some(payload) = body {
        req = req.json(&payload);
    }

    let resp = req
        .send()
        .await
        .map_err(|e| format!("No se pudo conectar con {full_url}: {e}"))?;
    let status = resp.status();
    let text = resp.text().await.unwrap_or_default();

    let parsed: Value = serde_json::from_str(&text).unwrap_or_else(|_| json!({ "raw": text }));
    if !status.is_success() {
        let msg = parsed
            .get("error")
            .or_else(|| parsed.get("message"))
            .and_then(|v| v.as_str())
            .unwrap_or(&text);
        return Err(format!("HTTP {}: {}", status.as_u16(), msg));
    }

    Ok(parsed)
}

#[tauri::command]
fn get_activator_status(
    proc_state: State<'_, activator::ServerProcessState>,
) -> activator::ActivatorStatus {
    activator::check_status(&proc_state)
}

#[tauri::command]
fn save_activator_settings(settings: activator::ActivatorSettings) -> Result<(), String> {
    activator::save_settings(&settings)
}

#[tauri::command]
fn apply_game_switch(
    use_official: bool,
    game_root: String,
    server_ip: String,
    offline_mode: bool,
    server_port: Option<u16>,
) -> Result<String, String> {
    activator::apply_switch(use_official, game_root, server_ip, offline_mode, server_port.unwrap_or(443))
}

#[tauri::command]
fn pick_remote_ca(title: String) -> Result<Option<String>, String> {
    let Some(path) = rfd::FileDialog::new()
        .set_title(&title)
        .add_filter("Certificate", &["pem", "crt", "cer", "0"])
        .add_filter("All", &["*"])
        .pick_file()
    else {
        return Ok(None);
    };
    activator::import_remote_ca(&path.to_string_lossy()).map(Some)
}

#[tauri::command]
fn clear_remote_ca() -> Result<(), String> {
    activator::clear_remote_ca()
}

#[derive(serde::Serialize)]
#[serde(rename_all = "camelCase")]
struct AccountInfo {
    email: String,
    has_password: bool,
}

#[tauri::command]
fn launcher_get_account() -> AccountInfo {
    let acc = launcher::load_account();
    AccountInfo {
        has_password: !acc.password_md5.is_empty(),
        email: acc.email,
    }
}

/// Opens the admin panel session with the account remembered by the Play card, so the user does
/// not have to log in twice. Saves the token like a manual login and returns it.
#[tauri::command]
async fn launcher_admin_login(
    state: State<'_, HttpState>,
    base_url: String,
) -> Result<Option<String>, String> {
    let acc = launcher::load_account();
    if acc.email.is_empty() || acc.password_md5.is_empty() {
        return Ok(None);
    }
    let url = format!("{}/adminapi/login", base_url.trim().trim_end_matches('/'));
    let resp = state
        .client
        .post(&url)
        .json(&json!({ "username": acc.email, "password": "", "passwordHash": acc.password_md5 }))
        .send()
        .await
        .map_err(|e| format!("No se pudo conectar con Phantom.Server: {e}"))?;
    let body: Value = resp.json().await.map_err(|e| e.to_string())?;
    let ok = body.get("ok").or_else(|| body.get("OK")).and_then(Value::as_bool).unwrap_or(false);
    let token = body
        .get("token")
        .or_else(|| body.get("Token"))
        .and_then(Value::as_str)
        .unwrap_or("")
        .to_string();
    if !ok || token.is_empty() {
        let msg = body
            .get("message")
            .or_else(|| body.get("Message"))
            .and_then(Value::as_str)
            .unwrap_or("Credenciales inválidas");
        return Err(format!("Panel admin: {msg}"));
    }
    credential_store::write(GM_TOKEN_TARGET, token.as_bytes())?;
    Ok(Some(token))
}

#[tauri::command]
async fn gm_self_update_check() -> Result<selfupdate::SelfUpdateInfo, String> {
    selfupdate::check().await
}

#[tauri::command]
async fn gm_self_update_apply(app: tauri::AppHandle) -> Result<(), String> {
    selfupdate::apply().await?;
    app.exit(0);
    Ok(())
}

#[tauri::command]
fn launcher_forget_account() -> Result<(), String> {
    launcher::forget_account()
}

/// Resolves the password to send: the typed one, or the remembered hash for the same email.
fn resolve_password_md5(email: &str, password: &str) -> Result<String, String> {
    if !password.is_empty() {
        return Ok(launcher::md5_hex(password));
    }
    let saved = launcher::load_account();
    if !saved.password_md5.is_empty() && saved.email.eq_ignore_ascii_case(email.trim()) {
        Ok(saved.password_md5)
    } else {
        Err("Escribe la contraseña.".to_string())
    }
}

fn remember_account(email: &str, password_md5: &str, remember: bool) -> Result<(), String> {
    let account = launcher::SavedAccount {
        email: email.trim().to_string(),
        password_md5: if remember { password_md5.to_string() } else { String::new() },
    };
    launcher::save_account(&account)
}

#[tauri::command]
async fn launcher_register(
    server_ip: String,
    email: String,
    password: String,
    remember: bool,
) -> Result<String, String> {
    if password.is_empty() {
        return Err("Escribe una contraseña para la cuenta nueva.".to_string());
    }
    let hash = launcher::md5_hex(&password);
    launcher::register(&server_ip, &email, &hash).await?;
    remember_account(&email, &hash, remember)?;
    Ok(format!("Cuenta {} creada en Phantom.", email.trim()))
}

#[tauri::command]
async fn launcher_play(
    game_root: String,
    server_ip: String,
    email: String,
    password: String,
    remember: bool,
) -> Result<String, String> {
    let hash = resolve_password_md5(&email, &password)?;
    activator::ensure_applied()?;
    let (mut session, mut info) = launcher::login(&server_ip, &email, &hash).await?;
    remember_account(&email, &hash, remember)?;
    if gamepatch::update_if_needed(&game_root).await?.is_some() {
        activator::reapply()?;
        // The download can outlast the session.
        (session, info) = launcher::login(&server_ip, &email, &hash).await?;
    }
    launcher::launch(&game_root, &session)?;
    let name = if info.user_name.is_empty() { info.email.clone() } else { info.user_name.clone() };
    Ok(format!("Sesión iniciada como {name}. Abriendo NIKKE..."))
}

/// Progress of the game update started by `launcher_play`, if there is one.
#[tauri::command]
fn game_update_progress() -> Option<gamepatch::Progress> {
    gamepatch::progress()
}

#[tauri::command]
fn start_local_server(
    exe_path: String,
    proc_state: State<'_, activator::ServerProcessState>,
) -> Result<(), String> {
    activator::start_local_server(&exe_path, &proc_state)
}

#[tauri::command]
fn stop_local_server(
    proc_state: State<'_, activator::ServerProcessState>,
) -> Result<(), String> {
    activator::stop_local_server(&proc_state)
}

#[tauri::command]
async fn updater_status(state: State<'_, updater::UpdaterState>) -> Result<updater::UpdateStatus, String> {
    Ok(updater::status(&state).await)
}

#[tauri::command]
async fn updater_update(
    state: State<'_, updater::UpdaterState>,
    proc_state: State<'_, activator::ServerProcessState>,
) -> Result<String, String> {
    let previous = activator::load_settings().server_exe_path;
    let previous = (!previous.trim().is_empty()).then(|| std::path::PathBuf::from(previous.trim()));
    updater::update(&state, &proc_state, previous).await
}

#[tauri::command]
fn updater_log(state: State<'_, updater::UpdaterState>) -> Vec<String> {
    updater::log_lines(&state)
}

#[tauri::command]
fn updater_open_folder() -> Result<(), String> {
    let dir = updater::server_dir();
    std::fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    std::process::Command::new("explorer").arg(&dir).spawn().map_err(|e| e.to_string())?;
    Ok(())
}

#[tauri::command]
fn get_server_logs(proc_state: State<'_, activator::ServerProcessState>) -> Vec<String> {
    proc_state
        .logs
        .lock()
        .map(|l| l.clone())
        .unwrap_or_default()
}

#[tauri::command]
fn pick_folder(title: String) -> Option<String> {
    rfd::FileDialog::new()
        .set_title(&title)
        .pick_folder()
        .map(|p| p.to_string_lossy().to_string())
}

#[tauri::command]
fn pick_server_exe(title: String) -> Option<String> {
    rfd::FileDialog::new()
        .set_title(&title)
        .add_filter("Executable", &["exe"])
        .pick_file()
        .map(|p| p.to_string_lossy().to_string())
}

#[tauri::command]
fn save_ordinary_recruit_preset(json: String, title: String) -> Result<bool, String> {
    let Some(path) = rfd::FileDialog::new()
        .set_title(&title)
        .add_filter("JSON", &["json"])
        .set_file_name("ordinary-recruit.json")
        .save_file()
    else {
        return Ok(false);
    };

    std::fs::write(path, json).map_err(|error| error.to_string())?;
    Ok(true)
}

#[tauri::command]
fn pick_json_file(title: String) -> Option<String> {
    rfd::FileDialog::new()
        .set_title(&title)
        .add_filter("JSON", &["json"])
        .pick_file()
        .map(|p| p.to_string_lossy().to_string())
}

#[tauri::command]
fn android_status(
    adb_path: Option<String>,
    serial: Option<String>,
) -> android::AndroidStatus {
    android::get_status(adb_path.as_deref(), serial.as_deref())
}

#[tauri::command]
fn android_install_module(
    adb_path: Option<String>,
    serial: String,
    server_ip: String,
    port: u16,
    remote_ip: String,
    patch_sodium: bool,
) -> Result<String, String> {
    android::install_module(
        adb_path.as_deref(),
        &serial,
        &server_ip,
        port,
        &remote_ip,
        patch_sodium,
    )
}

#[tauri::command]
fn android_patch_sodium(adb_path: Option<String>, serial: String) -> Result<String, String> {
    android::patch_device_sodium_cmd(adb_path.as_deref(), &serial)
}

#[tauri::command]
fn android_restore_sodium(adb_path: Option<String>, serial: String) -> Result<String, String> {
    android::restore_sodium(adb_path.as_deref(), &serial)
}

#[tauri::command]
fn android_uninstall_module(adb_path: Option<String>, serial: String) -> Result<String, String> {
    android::uninstall_module(adb_path.as_deref(), &serial)
}

/// Progress of the phone server setup (shown in the Android panel).
#[derive(Default)]
struct PhoneJob(updater::UpdaterState);

/// One button: builds the server for Android, installs Termux if missing, sets up Debian,
/// installs and starts the server on the phone, and points the module at it (127.0.0.1).
#[tauri::command]
async fn android_setup_phone_server(
    job: State<'_, PhoneJob>,
    adb_path: Option<String>,
    serial: String,
) -> Result<String, String> {
    use std::sync::atomic::Ordering;
    let st = &job.0;
    if st.busy.swap(true, Ordering::SeqCst) {
        return Err("Ya hay una instalación en curso.".to_string());
    }
    if let Ok(mut l) = st.log.lock() {
        l.clear();
    }
    let result = async {
        let build = updater::build_android_server(st).await?;
        let (a, sr) = (adb_path.clone(), serial.clone());
        let has_termux = tauri::async_runtime::spawn_blocking(move || android::termux_installed(a.as_deref(), &sr))
            .await
            .map_err(|e| e.to_string())?;
        if !has_termux {
            let apk = updater::download_termux_apk(st).await?;
            st.push("• Instalando Termux en el teléfono...");
            let (a, sr) = (adb_path.clone(), serial.clone());
            tauri::async_runtime::spawn_blocking(move || android::install_apk(a.as_deref(), &sr, &apk))
                .await
                .map_err(|e| e.to_string())??;
        }
        let key = updater::game_key_path();
        if key.is_none() {
            st.push("⚠ Este PC no tiene gamecommon.json: el servidor del teléfono lo buscará solo.");
        }
        let log = std::sync::Arc::clone(&st.log);
        let (a, sr) = (adb_path.clone(), serial.clone());
        let msg = tauri::async_runtime::spawn_blocking(move || {
            let push = |line: String| {
                if let Ok(mut l) = log.lock() {
                    l.push(line);
                }
            };
            android::setup_phone_server(a.as_deref(), &sr, &build, key.as_deref(), &push)
        })
        .await
        .map_err(|e| e.to_string())??;
        st.push(format!("✔ {msg}"));
        st.push("• Conectando el módulo de NIKKE al servidor del teléfono...");
        let (a, sr) = (adb_path.clone(), serial.clone());
        let m = tauri::async_runtime::spawn_blocking(move || android::install_module(a.as_deref(), &sr, "127.0.0.1", 8443, "", true))
            .await
            .map_err(|e| e.to_string())??;
        Ok::<String, String>(format!("{msg} {m}"))
    }
    .await;
    match &result {
        Ok(_) => st.push("✔ Listo: abre NIKKE en el teléfono."),
        Err(e) => st.push(format!("✖ {e}")),
    }
    st.busy.store(false, Ordering::SeqCst);
    result
}

#[tauri::command]
fn pick_apk_file(title: String) -> Option<String> {
    rfd::FileDialog::new()
        .set_title(&title)
        .add_filter("APK", &["apk"])
        .pick_file()
        .map(|p| p.to_string_lossy().to_string())
}

#[tauri::command(async)]
fn android_noroot_status(adb_path: Option<String>, serial: String) -> Result<android_noroot::NoRootStatus, String> {
    android_noroot::status(adb_path.as_deref(), &serial)
}

#[tauri::command(async)]
fn android_noroot_open(adb_path: Option<String>, serial: String) -> Result<(), String> {
    android_noroot::open(adb_path.as_deref(), &serial)
}

#[tauri::command(async)]
fn android_noroot_save_copy(adb_path: Option<String>, serial: String) -> Result<String, String> {
    android_noroot::save_copy(adb_path.as_deref(), &serial)
}

/// Installs the player's Phantom APK (phones without root). Progress goes to the phone log.
#[tauri::command(async)]
fn android_noroot_install(
    job: State<'_, PhoneJob>,
    adb_path: Option<String>,
    serial: String,
    apk: String,
) -> Result<String, String> {
    use std::sync::atomic::Ordering;
    let st = &job.0;
    if st.busy.swap(true, Ordering::SeqCst) {
        return Err("Ya hay una instalación en curso.".to_string());
    }
    if let Ok(mut l) = st.log.lock() {
        l.clear();
    }
    let result = android_noroot::install(adb_path.as_deref(), &serial, std::path::Path::new(&apk), &|line| st.push(line));
    st.busy.store(false, Ordering::SeqCst);
    result.map(str::to_string)
}

/// Downloads the Phantom APK published on Cloudflare R2, joins its parts and checks its SHA-256.
#[tauri::command]
async fn android_noroot_download(job: State<'_, PhoneJob>) -> Result<android_noroot::DownloadInfo, String> {
    use std::sync::atomic::Ordering;
    let st = &job.0;
    if st.busy.swap(true, Ordering::SeqCst) {
        return Err("Ya hay una instalación en curso.".to_string());
    }
    if let Ok(mut l) = st.log.lock() {
        l.clear();
    }
    let result = android_noroot::download(st).await;
    st.busy.store(false, Ordering::SeqCst);
    result
}

#[tauri::command]
fn android_phone_log(job: State<'_, PhoneJob>) -> Vec<String> {
    updater::log_lines(&job.0)
}

#[tauri::command]
fn android_start_termux_server(
    adb_path: Option<String>,
    serial: String,
    port: u16,
) -> Result<String, String> {
    android::start_termux_server(adb_path.as_deref(), &serial, port)
}

#[tauri::command]
fn android_stop_termux_server(adb_path: Option<String>, serial: String) -> Result<String, String> {
    android::stop_termux_server(adb_path.as_deref(), &serial)
}

#[tauri::command]
fn android_termux_logs(adb_path: Option<String>, serial: String) -> Result<Vec<String>, String> {
    android::get_termux_logs(adb_path.as_deref(), &serial)
}

fn main() {
    selfupdate::cleanup();
    // Port 443 is only forwarded to a remote server while GM Tools is open: drop any forward left
    // by an earlier run, then add it back if the saved settings point at a remote server, so the
    // game can still be opened from its own launcher. It is removed again when GM Tools closes.
    activator::remove_forward();
    let _ = activator::ensure_forward(&activator::load_settings());
    let client = Client::builder()
        .danger_accept_invalid_certs(true)
        .build()
        .expect("failed to build HTTP client");

    tauri::Builder::default()
        .manage(HttpState { client })
        .manage(activator::ServerProcessState::default())
        .manage(updater::UpdaterState::default())
        .manage(PhoneJob::default())
        .invoke_handler(tauri::generate_handler![
            save_gm_token,
            gm_self_update_check,
            gm_self_update_apply,
            load_saved_gm_token,
            clear_gm_token,
            phantom_api_request,
            get_activator_status,
            save_activator_settings,
            apply_game_switch,
            launcher_get_account,
            launcher_forget_account,
            launcher_register,
            launcher_play,
            game_update_progress,
            launcher_admin_login,
            updater_status,
            updater_update,
            updater_log,
            updater_open_folder,
            start_local_server,
            stop_local_server,
            get_server_logs,
            pick_folder,
            pick_server_exe,
            save_ordinary_recruit_preset,
            pick_json_file,
            pick_remote_ca,
            clear_remote_ca,
            android_status,
            android_install_module,
            android_patch_sodium,
            android_restore_sodium,
            android_uninstall_module,
            android_setup_phone_server,
            android_phone_log,
            pick_apk_file,
            android_noroot_status,
            android_noroot_open,
            android_noroot_save_copy,
            android_noroot_install,
            android_noroot_download,
            android_start_termux_server,
            android_stop_termux_server,
            android_termux_logs,
        ])
        .build(tauri::generate_context!())
        .expect("error while building Phantom GM Tools")
        .run(|_, event| {
            if let tauri::RunEvent::Exit = event {
                activator::remove_forward();
            }
        });
}
