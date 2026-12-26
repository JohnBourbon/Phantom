//! Phones without root: the player's own Phantom APK carries the game, the server and its menu.
//! This installs or updates it over USB. It never uninstalls anything, because that deletes the save.

use super::android::{find_adb, run_adb};
use serde::Serialize;
use std::fs;
use std::path::{Path, PathBuf};

const PACKAGE: &str = "com.proximabeta.nikke";
const PHONE_APK: &str = "/sdcard/Download/Phantom-NIKKE.apk";
const PHONE_COPIES: &str = "/sdcard/Download/Phantom";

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
}
