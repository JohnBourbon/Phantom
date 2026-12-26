//! Phones without root: the player's own Phantom APK carries the game, the server and its menu.
//! This installs or updates it over USB. It never uninstalls anything, because that deletes the save.

use super::android::{find_adb, run_adb};
use crate::updater::UpdaterState;
use serde::Serialize;
use sha2::{Digest, Sha256};
use std::fs;
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::time::Duration;

const PACKAGE: &str = "com.proximabeta.nikke";
const PHONE_APK: &str = "/sdcard/Download/Phantom-NIKKE.apk";
const PHONE_COPIES: &str = "/sdcard/Download/Phantom";
const MANIFEST: &str = "manifest.json";

#[derive(Debug, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct NoRootStatus {
    /// "none", "official" (NIKKE from the store) or "phantom".
    pub app: String,
    pub version: String,
    pub server_running: bool,
    /// The app keeps a copy of the save in the phone's Downloads.
    pub save_copy: bool,
}

fn value(text: &str, key: &str) -> String {
    text.lines()
        .find_map(|l| l.trim().strip_prefix(key))
        .unwrap_or("")
        .trim()
        .to_string()
}

fn parse_status(out: &str) -> NoRootStatus {
    let app = if value(out, "PATH=").is_empty() {
        "none"
    } else if value(out, "MENU=").parse::<u32>().unwrap_or(0) > 0 {
        "phantom"
    } else {
        "official"
    };
    NoRootStatus {
        app: app.to_string(),
        version: value(out, "VERSION="),
        server_running: app == "phantom" && !value(out, "LISTEN=").is_empty(),
        save_copy: !value(out, "COPY=").is_empty(),
    }
}

fn read_status(adb: &Path, serial: &str) -> Result<NoRootStatus, String> {
    // 24E3 is port 9443, the one the app's server listens on; 0A means "listening".
    let script = format!(
        concat!(
            "echo PATH=$(pm path {p} 2>/dev/null | head -n1);",
            "echo MENU=$(dumpsys package {p} 2>/dev/null | grep -c com.nikke.launcher);",
            "echo VERSION=$(dumpsys package {p} 2>/dev/null | grep -m1 versionName= | cut -d= -f2);",
            "echo LISTEN=$(cat /proc/net/tcp /proc/net/tcp6 2>/dev/null | grep -m1 ':24E3 [0-9A-F]*:0000 0A');",
            "echo COPY=$(ls {c}/*.zip 2>/dev/null | head -n1)"
        ),
        p = PACKAGE,
        c = PHONE_COPIES
    );
    run_adb(adb, Some(serial), &["shell", &script]).map(|o| parse_status(&o))
}

pub fn status(custom_adb: Option<&str>, serial: &str) -> Result<NoRootStatus, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    read_status(&adb, serial)
}

/// A Phantom APK carries the server besides the game.
fn check_apk(apk: &Path) -> Result<u64, String> {
    const BAD: &str = "Ese archivo no es el APK de Phantom sin root: no lleva el servidor dentro.";
    let file = fs::File::open(apk).map_err(|_| "No se pudo abrir el APK.".to_string())?;
    let size = file.metadata().map_err(|e| e.to_string())?.len();
    let mut zip = zip::ZipArchive::new(file).map_err(|_| BAD.to_string())?;
    for name in ["AndroidManifest.xml", "assets/server.tgz", "assets/rootfs.tgz"] {
        zip.by_name(name).map_err(|_| BAD.to_string())?;
    }
    Ok(size)
}

fn free_bytes(df: &str) -> Option<u64> {
    let line = df.lines().filter(|l| !l.trim().is_empty()).last()?;
    line.split_whitespace().nth(3)?.parse::<u64>().ok().map(|k| k * 1024)
}

/// What to do after `adb install` failed.
#[derive(Debug, PartialEq)]
enum Failure {
    /// The phone does not allow installs over USB (Xiaomi and others): the player installs by hand.
    ByHand,
    Stop(&'static str),
    Other,
}

fn explain(error: &str) -> Failure {
    let has = |s: &str| error.contains(s);
    if has("USER_RESTRICTED") || has("INSTALL_FAILED_ABORTED") || has("VERIFICATION_FAILURE") {
        Failure::ByHand
    } else if has("UPDATE_INCOMPATIBLE") || has("signatures do not match") {
        Failure::Stop("El teléfono tiene un Phantom firmado con otra clave y no se puede actualizar encima. No se borró nada. Guarda una copia de tu partida antes de desinstalarlo.")
    } else if has("VERSION_DOWNGRADE") {
        Failure::Stop("El teléfono ya tiene una versión más nueva. No se cambió nada.")
    } else if has("INSUFFICIENT_STORAGE") {
        Failure::Stop("Falta espacio en el teléfono. No se cambió nada.")
    } else if has("NO_MATCHING_ABIS") || has("OLDER_SDK") {
        Failure::Stop("Este teléfono no es compatible con ese APK.")
    } else {
        Failure::Other
    }
}

fn copies_dir() -> Result<PathBuf, String> {
    let base = std::env::var("LOCALAPPDATA").map_err(|e| e.to_string())?;
    Ok(PathBuf::from(base).join("Phantom").join("copias-android"))
}

fn pull_copies(adb: &Path, serial: &str) -> Result<PathBuf, String> {
    let stamp = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs())
        .unwrap_or(0);
    let dir = copies_dir()?.join(stamp.to_string());
    fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    run_adb(adb, Some(serial), &["pull", PHONE_COPIES, &dir.to_string_lossy()])?;
    Ok(dir)
}

/// Copies the save copies of the phone to this PC and returns the folder.
pub fn save_copy(custom_adb: Option<&str>, serial: &str) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    if !read_status(&adb, serial)?.save_copy {
        return Err("Todavía no hay ninguna copia en el teléfono. Enciende y apaga el servidor en la app una vez.".to_string());
    }
    pull_copies(&adb, serial).map(|d| d.to_string_lossy().to_string())
}

pub fn open(custom_adb: Option<&str>, serial: &str) -> Result<(), String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    let cmd = format!(
        "am start -n $(cmd package resolve-activity --brief -c android.intent.category.LAUNCHER {PACKAGE} | tail -n1)"
    );
    let out = run_adb(&adb, Some(serial), &["shell", &cmd])?;
    if out.contains("Starting") {
        Ok(())
    } else {
        Err("No se pudo abrir la app en el teléfono.".to_string())
    }
}

/// Installs the APK over the current one. Returns "installed" or, when the phone only allows
/// installing by hand, "copied" (it is in Downloads).
pub fn install(custom_adb: Option<&str>, serial: &str, apk: &Path, log: &dyn Fn(&str)) -> Result<&'static str, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    log("• Comprobando el APK...");
    let size = check_apk(apk)?;
    let now = read_status(&adb, serial)?;
    if now.app == "official" {
        return Err("El teléfono tiene el NIKKE oficial y los dos no pueden estar a la vez. Desinstálalo tú en el teléfono y vuelve a intentarlo.".to_string());
    }
    // Room for the package and for what Android unpacks from it.
    let df = run_adb(&adb, Some(serial), &["shell", "df -k /data"])?;
    if free_bytes(&df).is_some_and(|free| free < size * 2) {
        return Err("Falta espacio en el teléfono. No se cambió nada.".to_string());
    }
    if now.save_copy {
        log("• Guardando en el PC la copia de tu partida...");
        pull_copies(&adb, serial)?;
    }
    log("• Instalando en el teléfono. Tarda varios minutos; no desconectes el cable...");
    let error = match run_adb(&adb, Some(serial), &["install", "-r", &apk.to_string_lossy()]) {
        Ok(_) => return Ok("installed"),
        Err(e) => e,
    };
    match explain(&error) {
        Failure::Stop(m) => Err(m.to_string()),
        Failure::Other => Err(error),
        Failure::ByHand => {
            log("• El teléfono no permite instalar por USB. Copiando el APK a Descargas...");
            run_adb(&adb, Some(serial), &["push", &apk.to_string_lossy(), PHONE_APK])?;
            let there = run_adb(&adb, Some(serial), &["shell", &format!("stat -c %s {PHONE_APK}")])?;
            if there.trim() != size.to_string() {
                return Err("La copia quedó incompleta. Vuelve a intentarlo.".to_string());
            }
            let _ = run_adb(
                &adb,
                Some(serial),
                &["shell", &format!("am broadcast -a android.intent.action.MEDIA_SCANNER_SCAN_FILE -d file://{PHONE_APK}")],
            );
            Ok("copied")
        }
    }
}

/// What the download found and where the ready APK was saved.
#[derive(Debug, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct DownloadInfo {
    pub apk: String,
    pub game_version: String,
    pub size: u64,
}

struct Part {
    file: String,
    size: u64,
    sha: String,
    url: String,
}

struct Plan {
    game_version: String,
    apk_file: String,
    apk_size: u64,
    apk_sha: String,
    parts: Vec<Part>,
}

fn hex(data: &[u8]) -> String {
    let mut s = String::with_capacity(data.len() * 2);
    for b in data {
        s.push_str(&format!("{:02x}", b));
    }
    s
}

fn sha256_file(path: &Path) -> Result<String, String> {
    let mut f = fs::File::open(path).map_err(|e| e.to_string())?;
    let mut h = Sha256::new();
    let mut buf = vec![0u8; 1 << 20];
    loop {
        let n = f.read(&mut buf).map_err(|e| e.to_string())?;
        if n == 0 {
            break;
        }
        h.update(&buf[..n]);
    }
    Ok(hex(h.finalize().as_ref()))
}

fn apks_dir() -> Result<PathBuf, String> {
    let base = std::env::var("LOCALAPPDATA").map_err(|e| e.to_string())?;
    Ok(PathBuf::from(base).join("Phantom").join("apk"))
}

fn pc_free(path: &Path) -> Option<u64> {
    #[cfg(windows)]
    {
        use std::os::windows::ffi::OsStrExt;
        let wide: Vec<u16> = path.as_os_str().encode_wide().chain(Some(0)).collect();
        let mut free = 0u64;
        let ok = unsafe {
            windows_sys::Win32::Storage::FileSystem::GetDiskFreeSpaceExW(
                wide.as_ptr(),
                &mut free,
                std::ptr::null_mut(),
                std::ptr::null_mut(),
            )
        };
        return (ok != 0).then_some(free);
    }
    #[cfg(not(windows))]
    {
        let _ = path;
        None
    }
}

fn safe_name(name: &str) -> bool {
    Path::new(name)
        .file_name()
        .and_then(|s| s.to_str())
        .is_some_and(|s| s == name)
}

fn http() -> Result<reqwest::Client, String> {
    reqwest::Client::builder()
        .user_agent("PhantomGMTools")
        .connect_timeout(Duration::from_secs(20))
        .timeout(Duration::from_secs(2 * 3600))
        .build()
        .map_err(|e| format!("No se pudo preparar la descarga: {e}"))
}

/// Finds the newest GitHub release that carries a Phantom APK: `manifest.json` plus its parts.
async fn fetch_plan(client: &reqwest::Client) -> Result<Plan, String> {
    let url = format!(
        "https://api.github.com/repos/{}/releases?per_page=100",
        crate::updater::REPO
    );
    let resp = client
        .get(url)
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
        .map_err(|_| "No se pudo consultar GitHub. Vuelve a intentarlo.".to_string())?;
    if resp.status().as_u16() == 403 {
        return Err("GitHub limitó las consultas. Vuelve a intentarlo más tarde.".to_string());
    }
    if !resp.status().is_success() {
        return Err("No se pudo consultar GitHub. Vuelve a intentarlo.".to_string());
    }
    let releases: Vec<serde_json::Value> = resp
        .json()
        .await
        .map_err(|_| "No se pudo consultar GitHub. Vuelve a intentarlo.".to_string())?;
    for release in releases {
        let Some(assets) = release["assets"].as_array() else {
            continue;
        };
        let asset_url = |name: &str| -> Option<String> {
            assets
                .iter()
                .find(|a| a["name"].as_str() == Some(name))
                .and_then(|a| a["browser_download_url"].as_str())
                .map(str::to_string)
        };
        let Some(manifest_url) = asset_url(MANIFEST) else {
            continue;
        };
        let Ok(resp) = client.get(manifest_url).send().await else {
            continue;
        };
        if !resp.status().is_success() {
            continue;
        }
        let Ok(text) = resp.text().await else {
            continue;
        };
        let Ok(manifest) = serde_json::from_str::<serde_json::Value>(&text) else {
            continue;
        };
        if manifest["package"].as_str().is_some_and(|p| p != PACKAGE) {
            continue;
        }
        let Some(apk_file) = manifest["apk"]["fileName"].as_str() else {
            continue;
        };
        let Some(apk_size) = manifest["apk"]["size"].as_u64() else {
            continue;
        };
        let Some(apk_sha) = manifest["apk"]["sha256"].as_str() else {
            continue;
        };
        let Some(parts) = manifest["parts"].as_array() else {
            continue;
        };
        if parts.is_empty() || !safe_name(apk_file) {
            continue;
        }
        let mut list = Vec::new();
        let mut ok = true;
        for p in parts {
            let (Some(file), Some(size), Some(sha)) = (
                p["fileName"].as_str(),
                p["size"].as_u64(),
                p["sha256"].as_str(),
            ) else {
                ok = false;
                break;
            };
            if !safe_name(file) {
                ok = false;
                break;
            }
            let Some(url) = asset_url(file) else {
                ok = false;
                break;
            };
            list.push(Part {
                file: file.to_string(),
                size,
                sha: sha.to_string(),
                url,
            });
        }
        if !ok || list.iter().map(|p| p.size).sum::<u64>() != apk_size {
            continue;
        }
        return Ok(Plan {
            game_version: manifest["gameVersion"].as_str().unwrap_or("?").to_string(),
            apk_file: apk_file.to_string(),
            apk_size,
            apk_sha: apk_sha.to_string(),
            parts: list,
        });
    }
    Err("No hay ningún APK de Phantom sin root publicado en GitHub.".to_string())
}

fn report(state: &UpdaterState, plan: &Plan, done: u64, total: u64, next: &mut u64) {
    if total == 0 {
        return;
    }
    let pct = (done.saturating_mul(100) / total).min(100);
    if pct >= *next {
        state.push(format!(
            "• Descargando Phantom ({}): {}% ({} MB de {} MB)",
            plan.game_version,
            pct,
            done / 1_048_576,
            total / 1_048_576
        ));
        *next = pct + 1;
    }
}

/// Downloads the Phantom APK published on GitHub, joins its parts and checks its SHA-256.
pub async fn download(state: &UpdaterState) -> Result<DownloadInfo, String> {
    state.push("• Buscando la última versión de Phantom en GitHub...");
    let client = http()?;
    let plan = fetch_plan(&client).await?;
    let dir = apks_dir()?;
    fs::create_dir_all(&dir).map_err(|e| format!("No se pudo crear la carpeta del APK: {e}"))?;
    let done_path = dir.join(&plan.apk_file);
    let marker = dir.join(format!("{}.sha256", plan.apk_file));
    let marker_ok = fs::read_to_string(&marker)
        .map(|s| s.trim() == plan.apk_sha)
        .unwrap_or(false);
    if done_path.is_file()
        && fs::metadata(&done_path).map(|m| m.len()).unwrap_or(0) == plan.apk_size
        && (marker_ok || sha256_file(&done_path).ok().as_deref() == Some(plan.apk_sha.as_str()))
        && check_apk(&done_path).is_ok()
    {
        if !marker_ok {
            let _ = fs::write(&marker, format!("{}\n", plan.apk_sha));
        }
        state.push("• El APK ya está descargado y es válido.");
        return Ok(DownloadInfo {
            apk: done_path.to_string_lossy().to_string(),
            game_version: plan.game_version,
            size: plan.apk_size,
        });
    }
    let _ = fs::remove_file(&done_path);
    let _ = fs::remove_file(&marker);
    if pc_free(&dir).is_some_and(|free| free < plan.apk_size + 300 * 1024 * 1024) {
        return Err("Falta espacio en este PC para descargar el APK.".to_string());
    }
    let tmp = dir.join(format!("{}.download", plan.apk_file));
    let _ = fs::remove_file(&tmp);
    let mut out = fs::File::create(&tmp).map_err(|e| {
        format!("No se pudo crear el APK en este PC: {e}")
    })?;
    let total: u64 = plan.parts.iter().map(|p| p.size).sum();
    let mut completed = 0u64;
    let mut next = 1u64;
    let mut full = Sha256::new();
    for part in &plan.parts {
        let part_tmp = dir.join(format!("{}.download", part.file));
        let existing = fs::metadata(&part_tmp).map(|m| m.len()).unwrap_or(0);
        let reuse = existing == part.size
            && sha256_file(&part_tmp).ok().as_deref() == Some(part.sha.as_str());
        if !reuse {
            let _ = fs::remove_file(&part_tmp);
            let mut resp = client
                .get(&part.url)
                .send()
                .await
                .map_err(|_| "No se pudo descargar el APK. Vuelve a intentarlo.".to_string())?;
            if !resp.status().is_success() {
                let _ = fs::remove_file(&part_tmp);
                return Err("No se pudo descargar el APK. Vuelve a intentarlo.".to_string());
            }
            let mut file = fs::File::create(&part_tmp).map_err(|e| e.to_string())?;
            let mut hasher = Sha256::new();
            while let Some(chunk) = resp
                .chunk()
                .await
                .map_err(|_| "La descarga se cortó. Vuelve a intentarlo.".to_string())?
            {
                file.write_all(&chunk).map_err(|e| e.to_string())?;
                hasher.update(&chunk);
                completed += chunk.len() as u64;
                report(state, &plan, completed, total, &mut next);
            }
            drop(file);
            if fs::metadata(&part_tmp).map(|m| m.len()).unwrap_or(0) != part.size {
                let _ = fs::remove_file(&part_tmp);
                return Err("La descarga quedó incompleta. Vuelve a intentarlo.".to_string());
            }
            if hex(hasher.finalize().as_ref()) != part.sha {
                let _ = fs::remove_file(&part_tmp);
                return Err("La descarga llegó dañada. Vuelve a intentarlo.".to_string());
            }
        }
        let mut part_file = fs::File::open(&part_tmp).map_err(|e| e.to_string())?;
        let mut buf = vec![0u8; 1 << 20];
        loop {
            let n = part_file.read(&mut buf).map_err(|e| e.to_string())?;
            if n == 0 {
                break;
            }
            out.write_all(&buf[..n]).map_err(|e| e.to_string())?;
            full.update(&buf[..n]);
        }
        drop(part_file);
        let _ = fs::remove_file(&part_tmp);
        if reuse {
            completed += part.size;
            report(state, &plan, completed, total, &mut next);
        }
    }
    report(state, &plan, total, total, &mut next);
    out.sync_all().ok();
    drop(out);
    if fs::metadata(&tmp).map(|m| m.len()).unwrap_or(0) != plan.apk_size {
        let _ = fs::remove_file(&tmp);
        return Err("La descarga quedó incompleta. Vuelve a intentarlo.".to_string());
    }
    state.push("• Uniendo y comprobando las partes...");
    if hex(full.finalize().as_ref()) != plan.apk_sha {
        let _ = fs::remove_file(&tmp);
        return Err("La descarga llegó dañada. Vuelve a intentarlo.".to_string());
    }
    if let Err(e) = check_apk(&tmp) {
        let _ = fs::remove_file(&tmp);
        return Err(e);
    }
    fs::rename(&tmp, &done_path).map_err(|e| format!("No se pudo guardar el APK: {e}"))?;
    let _ = fs::write(&marker, format!("{}\n", plan.apk_sha));
    state.push("• APK de Phantom listo.");
    Ok(DownloadInfo {
        apk: done_path.to_string_lossy().to_string(),
        game_version: plan.game_version,
        size: plan.apk_size,
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn tells_the_official_game_from_phantom() {
        let s = |menu| parse_status(&format!("PATH=package:/data/app/x\r\nMENU={menu}\r\nVERSION=154.8.6\r\nLISTEN=1: 00\r\nCOPY=\r\n"));
        assert_eq!((s(0).app.as_str(), s(0).server_running), ("official", false));
        assert_eq!((s(9).app.as_str(), s(9).server_running), ("phantom", true));
        assert_eq!(s(9).version, "154.8.6");
        assert!(!s(9).save_copy);
        assert_eq!(parse_status("PATH=\nMENU=0\n").app, "none");
    }

    #[test]
    fn explains_install_errors() {
        assert_eq!(explain("Failure [INSTALL_FAILED_USER_RESTRICTED: Install canceled by user]"), Failure::ByHand);
        assert!(matches!(explain("INSTALL_FAILED_UPDATE_INCOMPATIBLE: signatures"), Failure::Stop(_)));
        assert_eq!(explain("device offline"), Failure::Other);
    }

    #[test]
    fn reads_free_space() {
        let df = "Filesystem 1K-blocks Used Available Use% Mounted on\n/dev/block/sda32 116000000 94000000 21000000 82% /data/user/0\n";
        assert_eq!(free_bytes(df), Some(21000000 * 1024));
    }

    /// Manual check: PHANTOM_APK=<file> cargo test noroot_real_apk -- --ignored
    #[test]
    #[ignore]
    fn noroot_real_apk() {
        assert!(check_apk(Path::new(&std::env::var("PHANTOM_APK").unwrap())).unwrap() > 1 << 30);
    }

    /// Manual check with a phone: PHANTOM_SERIAL=<serial> cargo test noroot_device -- --ignored --nocapture
    #[test]
    #[ignore]
    fn noroot_device() {
        println!("{:?}", status(None, &std::env::var("PHANTOM_SERIAL").unwrap()));
    }

    /// Manual check: put the APK parts as *.download in %LOCALAPPDATA%\Phantom\apk and run
    /// cargo test --bin phantom-gm-tools noroot_download_real -- --ignored --nocapture
    #[test]
    #[ignore]
    fn noroot_download_real() {
        let state = UpdaterState::default();
        let info = tauri::async_runtime::block_on(download(&state)).unwrap();
        println!("{info:?}");
        assert!(check_apk(Path::new(&info.apk)).unwrap() > 1 << 30);
    }
}
