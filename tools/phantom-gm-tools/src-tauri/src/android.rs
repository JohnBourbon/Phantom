use serde::Serialize;
use std::fs;
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

const NKDNS_BIN: &[u8] = include_bytes!("../resources/android/nkdns");
const HOSTS_TMPL: &[u8] = include_bytes!("../resources/android/hosts.tmpl");
const MODULE_PROP: &[u8] = include_bytes!("../resources/android/module.prop");
// The same module files as android/ in the repo (the ones tested on real phones).
const SERVICE_SH_TMPL: &str = include_str!("../../../../android/00_nikke_phantom_route.service.sh");
const SWITCH_SH: &str = include_str!("../../../../android/nikke_phantom_switch.sh");
const PHANTOM_CMD_SH: &str = include_str!("../../../../android/phantom_cmd.sh");
const FALLBACK_LIBSODIUM: &[u8] = include_bytes!("../resources/android/libsodium_phantom.so");

/// Decoded 32-byte Phantom server public key ("04hFDd1e/BOEF2h4b0MdkX2h6W5REeqyW+0r9+eSeh0=").
const PHANTOM_SERVER_PK: [u8; 32] = [
    0xd3, 0x88, 0x45, 0x0d, 0xdd, 0x5e, 0xfc, 0x13,
    0x84, 0x17, 0x68, 0x78, 0x6f, 0x43, 0x1d, 0x91,
    0x7d, 0xa1, 0xe9, 0x6e, 0x51, 0x11, 0xea, 0xb2,
    0x5b, 0xed, 0x2b, 0xf7, 0xe7, 0x92, 0x7a, 0x1d,
];

/// Stops the module's processes. Must run as a command of its own (see install_module).
const STOP_MODULE: &str = "pkill -f '[0]0_nikke_phantom_route/service.sh'; pkill -f '[n]ikke_phantom_switch.sh'; pkill -f '[n]kdns /data/local/nk_dnsd.conf'; exit 0";

const MODULE_DIR: &str = "/data/adb/modules/00_nikke_phantom_route";
const ROUTE_LOG_ANDROID: &str = "/data/local/tmp/nikke_phantom_route.log";

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AndroidDevice {
    pub serial: String,
    pub model: String,
    pub state: String,
}

#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct AndroidStatus {
    pub adb_found: bool,
    pub adb_path: String,
    pub devices: Vec<AndroidDevice>,
    pub selected_serial: String,
    pub root_ok: bool,
    pub root_version: String,
    pub nikke_installed: bool,
    pub module_installed: bool,
    pub module_server: String,
    pub module_port: String,
    pub sodium_patched: bool,
    pub termux_installed: bool,
    pub server_deployed: bool,
    pub server_running: bool,
    /// The phone's server has everything NIKKE asks for at startup: it opens with no internet.
    pub offline_ready: bool,
}

fn new_cmd(program: &str) -> Command {
    let mut cmd = Command::new(program);
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x08000000);
    }
    cmd
}

pub fn find_adb(custom_path: Option<&str>) -> Option<PathBuf> {
    if let Some(p) = custom_path.map(str::trim).filter(|s| !s.is_empty()) {
        let pb = PathBuf::from(p);
        if pb.is_file() {
            return Some(pb);
        }
    }
    if let Ok(out) = new_cmd("adb").arg("version").stdout(Stdio::null()).stderr(Stdio::null()).status() {
        if out.success() {
            return Some(PathBuf::from("adb"));
        }
    }
    let mut candidates: Vec<PathBuf> = Vec::new();
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            candidates.push(dir.join("adb.exe"));
            candidates.push(dir.join("platform-tools").join("adb.exe"));
        }
    }
    if let Ok(local) = std::env::var("LOCALAPPDATA") {
        candidates.push(
            PathBuf::from(local)
                .join("Android")
                .join("Sdk")
                .join("platform-tools")
                .join("adb.exe"),
        );
    }
    candidates.push(PathBuf::from(r"C:\platform-tools\adb.exe"));
    candidates.push(PathBuf::from(r"E:\platform-tools\adb.exe"));
    candidates.into_iter().find(|p| p.is_file())
}

pub fn run_adb(adb: &Path, serial: Option<&str>, args: &[&str]) -> Result<String, String> {
    let mut cmd = new_cmd(&adb.to_string_lossy());
    if let Some(s) = serial.filter(|s| !s.trim().is_empty()) {
        cmd.args(["-s", s]);
    }
    cmd.args(args);
    let out = cmd
        .output()
        .map_err(|e| format!("Error ejecutando adb: {e}"))?;
    let stdout = String::from_utf8_lossy(&out.stdout).to_string();
    let stderr = String::from_utf8_lossy(&out.stderr).to_string();
    if !out.status.success() {
        let detail = if !stderr.trim().is_empty() {
            stderr.trim()
        } else {
            stdout.trim()
        };
        return Err(format!("adb {} falló: {}", args.join(" "), detail));
    }
    Ok(stdout)
}

fn run_su(adb: &Path, serial: &str, shell_cmd: &str) -> Result<String, String> {
    let escaped = shell_cmd.replace('\'', "'\\''");
    run_adb(adb, Some(serial), &["shell", &format!("su -c '{escaped}'")])
}

/// Like run_su, in the global mount namespace (needed to replace files inside /data/app).
fn run_su_mm(adb: &Path, serial: &str, shell_cmd: &str) -> Result<String, String> {
    let escaped = shell_cmd.replace('\'', "'\\''");
    run_adb(adb, Some(serial), &["shell", &format!("su -mm -c '{escaped}'")])
}

fn list_devices(adb: &Path) -> Vec<AndroidDevice> {
    let Ok(out) = run_adb(adb, None, &["devices", "-l"]) else {
        return Vec::new();
    };
    let mut devices = Vec::new();
    for line in out.lines().skip(1) {
        let line = line.trim();
        if line.is_empty() {
            continue;
        }
        let mut parts = line.split_whitespace();
        let Some(serial) = parts.next() else { continue };
        let Some(state) = parts.next() else { continue };
        let mut model = serial.to_string();
        for token in parts {
            if let Some(m) = token.strip_prefix("model:") {
                model = m.replace('_', " ");
            }
        }
        devices.push(AndroidDevice {
            serial: serial.to_string(),
            model,
            state: state.to_string(),
        });
    }
    devices
}

pub fn get_status(custom_adb: Option<&str>, preferred_serial: Option<&str>) -> AndroidStatus {
    let Some(adb) = find_adb(custom_adb) else {
        return AndroidStatus {
            adb_found: false,
            adb_path: String::new(),
            devices: Vec::new(),
            selected_serial: String::new(),
            root_ok: false,
            root_version: String::new(),
            nikke_installed: false,
            module_installed: false,
            module_server: String::new(),
            module_port: String::new(),
            sodium_patched: false,
            termux_installed: false,
            server_deployed: false,
            server_running: false,
            offline_ready: false,
        };
    };

    let devices = list_devices(&adb);
    let selected = preferred_serial
        .filter(|s| devices.iter().any(|d| d.serial == *s && d.state == "device"))
        .map(str::to_string)
        .or_else(|| {
            devices
                .iter()
                .find(|d| d.state == "device")
                .map(|d| d.serial.clone())
        })
        .unwrap_or_default();

    if selected.is_empty() {
        return AndroidStatus {
            adb_found: true,
            adb_path: adb.to_string_lossy().to_string(),
            devices,
            selected_serial: String::new(),
            root_ok: false,
            root_version: String::new(),
            nikke_installed: false,
            module_installed: false,
            module_server: String::new(),
            module_port: String::new(),
            sodium_patched: false,
            termux_installed: false,
            server_deployed: false,
            server_running: false,
            offline_ready: false,
        };
    }

    let root_ver = run_adb(&adb, Some(&selected), &["shell", "su -v"])
        .unwrap_or_default()
        .trim()
        .to_string();
    let root_ok = !root_ver.is_empty() && !root_ver.to_lowercase().contains("not found");

    let probe = if root_ok {
        run_su(
            &adb,
            &selected,
            &format!(
                concat!(
                    "echo NIKKE=$(pm path com.proximabeta.nikke 2>/dev/null | head -n1);",
                    "echo TERMUX=$(pm path com.termux 2>/dev/null | head -n1);",
                    "echo MOD=$([ -f {m}/service.sh ] && echo 1 || echo 0);",
                    "echo MOD_SERVER=$(grep -m1 '^SERVER=' {m}/service.sh 2>/dev/null | cut -d= -f2 | awk '{{print $1}}');",
                    "echo MOD_PORT=$(grep -m1 '^PORT=' {m}/service.sh 2>/dev/null | cut -d= -f2 | awk '{{print $1}}');",
                    "{rf}echo SRV_BIN=$([ -x $R/root/phantom_server/Phantom.Server ] && echo 1 || echo 0);",
                    "echo SRV_RUN=$(pgrep -f '[P]hantom.Server --HttpsPort' | head -n1);",
                    "echo OFFLINE=$(grep -c '\"Ready\":true' $R/root/phantom_server/cache/offline-status.json 2>/dev/null);",
                    "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1);",
                    "if [ -n \"$D\" ] && [ -f /data/adb/nikke_sodium/libsodium_phantom.so ]; then ",
                    "  H1=$(sha256sum \"$D/libsodium.so\" 2>/dev/null | awk '{{print $1}}');",
                    "  H2=$(sha256sum /data/adb/nikke_sodium/libsodium_phantom.so 2>/dev/null | awk '{{print $1}}');",
                    "  [ -n \"$H1\" ] && [ \"$H1\" = \"$H2\" ] && echo SODIUM=1 || echo SODIUM=0;",
                    "else echo SODIUM=0; fi"
                ),
                m = MODULE_DIR,
                rf = FIND_ROOTFS
            ),
        )
        .unwrap_or_default()
    } else {
        String::new()
    };

    let kv = |key: &str| -> String {
        probe
            .lines()
            .find_map(|l| l.trim().strip_prefix(&format!("{key}=")))
            .unwrap_or("")
            .trim()
            .to_string()
    };

    AndroidStatus {
        adb_found: true,
        adb_path: adb.to_string_lossy().to_string(),
        devices,
        selected_serial: selected,
        root_ok,
        root_version: root_ver,
        nikke_installed: !kv("NIKKE").is_empty(),
        module_installed: kv("MOD") == "1",
        module_server: kv("MOD_SERVER"),
        module_port: kv("MOD_PORT"),
        sodium_patched: kv("SODIUM") == "1",
        termux_installed: !kv("TERMUX").is_empty(),
        server_deployed: kv("SRV_BIN") == "1",
        server_running: !kv("SRV_RUN").is_empty(),
        offline_ready: kv("OFFLINE") == "1",
    }
}

/// Computes OpenSSL `subject_hash_old` (8 lowercase hex chars) from a PEM certificate.
/// Used by Android's Conscrypt `/apex/com.android.conscrypt/cacerts/<hash>.0`.
fn pem_subject_hash_old(pem: &str) -> Option<String> {
    let der = pem_to_der(pem)?;
    let (_, cert_body) = der_read_tlv(&der)?;
    let (_, tbs_body) = der_read_tlv(cert_body)?;
    let mut rest = tbs_body;
    // Optional [0] EXPLICIT version
    if rest.first() == Some(&0xA0) {
        let (next, _) = der_read_tlv(rest)?;
        rest = next;
    }
    // serialNumber, signature, issuer, validity -> 4 elements before subject
    for _ in 0..4 {
        let (next, _) = der_read_tlv(rest)?;
        rest = next;
    }
    // Next TLV is the subject SEQUENCE (include its tag+length+value for subject_hash_old)
    let (after_subject, _) = der_read_tlv(rest)?;
    let subject_len = rest.len() - after_subject.len();
    let subject_der = &rest[..subject_len];
    let digest = md5::compute(subject_der);
    let hash = u32::from_le_bytes([digest[0], digest[1], digest[2], digest[3]]);
    Some(format!("{hash:08x}"))
}

fn der_read_tlv(input: &[u8]) -> Option<(&[u8], &[u8])> {
    if input.len() < 2 {
        return None;
    }
    let len_byte = input[1];
    let (header_len, val_len) = if len_byte & 0x80 == 0 {
        (2usize, len_byte as usize)
    } else {
        let count = (len_byte & 0x7f) as usize;
        if count == 0 || count > 4 || input.len() < 2 + count {
            return None;
        }
        let mut v = 0usize;
        for &b in &input[2..2 + count] {
            v = (v << 8) | (b as usize);
        }
        (2 + count, v)
    };
    if input.len() < header_len + val_len {
        return None;
    }
    let val = &input[header_len..header_len + val_len];
    let rest = &input[header_len + val_len..];
    Some((rest, val))
}

fn pem_to_der(pem: &str) -> Option<Vec<u8>> {
    let mut b64 = String::new();
    let mut inside = false;
    for line in pem.lines() {
        let t = line.trim();
        if t.starts_with("-----BEGIN CERTIFICATE-----") {
            inside = true;
            continue;
        }
        if t.starts_with("-----END CERTIFICATE-----") {
            break;
        }
        if inside {
            b64.push_str(t);
        }
    }
    b64_decode(&b64)
}

fn b64_decode(s: &str) -> Option<Vec<u8>> {
    let mut out = Vec::with_capacity(s.len() * 3 / 4);
    let mut buf: u32 = 0;
    let mut bits: u32 = 0;
    for b in s.bytes() {
        let val = match b {
            b'A'..=b'Z' => b - b'A',
            b'a'..=b'z' => b - b'a' + 26,
            b'0'..=b'9' => b - b'0' + 52,
            b'+' => 62,
            b'/' => 63,
            b'=' | b'\r' | b'\n' | b' ' => continue,
            _ => return None,
        };
        buf = (buf << 6) | (val as u32);
        bits += 6;
        if bits >= 8 {
            bits -= 8;
            out.push(((buf >> bits) & 0xFF) as u8);
        }
    }
    Some(out)
}

/// Pure-Rust ARM64 ELF64 patcher for NIKKE Android's `libsodium.so`.
/// Equivalent to `android/patch_libsodium.py` without needing Python, pyelftools, or capstone.
fn patch_libsodium_elf(input: &[u8]) -> Result<Vec<u8>, String> {
    if input.windows(32).any(|w| w == PHANTOM_SERVER_PK) {
        return Ok(input.to_vec());
    }
    if input.len() < 64 || &input[0..4] != b"\x7fELF" || input[4] != 2 || input[5] != 1 {
        return Err("libsodium.so no es un ELF64 little-endian válido.".to_string());
    }

    let u16_le = |off: usize| -> Result<u16, String> {
        let s: [u8; 2] = input.get(off..off + 2).ok_or("ELF truncado")?.try_into().unwrap();
        Ok(u16::from_le_bytes(s))
    };
    let u32_le = |off: usize| -> Result<u32, String> {
        let s: [u8; 4] = input.get(off..off + 4).ok_or("ELF truncado")?.try_into().unwrap();
        Ok(u32::from_le_bytes(s))
    };
    let u64_le = |off: usize| -> Result<u64, String> {
        let s: [u8; 8] = input.get(off..off + 8).ok_or("ELF truncado")?.try_into().unwrap();
        Ok(u64::from_le_bytes(s))
    };

    let e_phoff = u64_le(32)? as usize;
    let e_shoff = u64_le(40)? as usize;
    let e_phentsize = u16_le(54)? as usize;
    let e_phnum = u16_le(56)? as usize;
    let e_shentsize = u16_le(58)? as usize;
    let e_shnum = u16_le(60)? as usize;
    let e_shstrndx = u16_le(62)? as usize;

    // Collect PT_LOAD segments
    let mut loads: Vec<(u64, u64, u64)> = Vec::new(); // (p_vaddr, p_offset, p_filesz)
    for i in 0..e_phnum {
        let base = e_phoff + i * e_phentsize;
        let p_type = u32_le(base)?;
        if p_type == 1 {
            let p_offset = u64_le(base + 8)?;
            let p_vaddr = u64_le(base + 16)?;
            let p_filesz = u64_le(base + 32)?;
            loads.push((p_vaddr, p_offset, p_filesz));
        }
    }
    if loads.is_empty() {
        return Err("No se encontraron segmentos PT_LOAD en libsodium.so.".to_string());
    }

    let v2o = |va: u64| -> Option<usize> {
        for &(p_vaddr, p_offset, p_filesz) in &loads {
            if va >= p_vaddr && va < p_vaddr + p_filesz {
                return Some((va - p_vaddr + p_offset) as usize);
            }
        }
        None
    };

    // Read section header string table
    let shstr_base = e_shoff + e_shstrndx * e_shentsize;
    let shstr_off = u64_le(shstr_base + 24)? as usize;
    let read_cstr = |table_off: usize, name_idx: usize| -> String {
        let start = table_off + name_idx;
        if start >= input.len() {
            return String::new();
        }
        let end = input[start..].iter().position(|&b| b == 0).unwrap_or(0);
        String::from_utf8_lossy(&input[start..start + end]).to_string()
    };

    let mut dynsym: Option<(usize, usize, usize)> = None; // (off, size, entsize)
    let mut dynstr_off: Option<usize> = None;
    let mut note_off: Option<usize> = None;

    for i in 0..e_shnum {
        let base = e_shoff + i * e_shentsize;
        let sh_name = u32_le(base)? as usize;
        let sh_offset = u64_le(base + 24)? as usize;
        let sh_size = u64_le(base + 32)? as usize;
        let sh_entsize = u64_le(base + 56)? as usize;
        let name = read_cstr(shstr_off, sh_name);
        if name == ".dynsym" {
            dynsym = Some((sh_offset, sh_size, sh_entsize.max(24)));
        } else if name == ".dynstr" {
            dynstr_off = Some(sh_offset);
        } else if name == ".note.android.ident" {
            note_off = Some(sh_offset);
        }
    }

    let (sym_off, sym_size, sym_entsize) = dynsym.ok_or("Falta sección .dynsym en libsodium.so")?;
    let str_off = dynstr_off.ok_or("Falta sección .dynstr en libsodium.so")?;

    let mut fn_va: Option<u64> = None;
    let count = sym_size / sym_entsize;
    for i in 0..count {
        let base = sym_off + i * sym_entsize;
        let st_name = u32_le(base)? as usize;
        let st_value = u64_le(base + 8)?;
        if read_cstr(str_off, st_name) == "crypto_kx_client_session_keys" {
            fn_va = Some(st_value);
            break;
        }
    }
    let fn_va = fn_va.ok_or("No se encontró crypto_kx_client_session_keys en .dynsym")?;
    let fn_off = v2o(fn_va).ok_or("No se pudo mapear VA de crypto_kx_client_session_keys")?;

    // Find all `mov xN, x4` (ORR xN, xzr, x4 == 0xAA0403E0 | rd) in the first 0x100 bytes
    let mut movs: Vec<(u64, usize, u32)> = Vec::new(); // (va, file_off, rd)
    for step in 0..64usize {
        let off = fn_off + step * 4;
        if off + 4 > input.len() {
            break;
        }
        let insn = u32_le(off)?;
        if (insn & 0xFFFFFFE0) == 0xAA0403E0 {
            let rd = insn & 0x1F;
            movs.push((fn_va + (step * 4) as u64, off, rd));
        }
    }
    if movs.is_empty() {
        return Err("No se encontró 'mov xN, x4' en crypto_kx_client_session_keys".to_string());
    }

    // Find 48+ zero-byte cave in first PT_LOAD segment after headers / .note.android.ident
    let first_filesz = loads[0].2 as usize;
    let mut search_start = e_phoff + e_phnum * e_phentsize;
    if let Some(n) = note_off {
        search_start = search_start.max(n);
    }
    let first_va_anchor = movs[0].0 as i64;
    let mut cave: Option<usize> = None;
    let mut run_start: Option<usize> = None;
    for idx in search_start..first_filesz.min(input.len()) {
        if input[idx] == 0 {
            if run_start.is_none() {
                run_start = Some(idx);
            }
            let rs = run_start.unwrap();
            if idx - rs + 1 >= 48 {
                let aligned = (rs + 15) & !15;
                if aligned + 32 <= idx + 1 && (first_va_anchor - aligned as i64).abs() < 0xFFF00 {
                    cave = Some(aligned);
                    break;
                }
            }
        } else {
            run_start = None;
        }
    }
    let cave = cave.ok_or("No se encontró espacio libre (cave) de 32 bytes dentro de ±1MB")?;

    let mut data = input.to_vec();
    data[cave..cave + 32].copy_from_slice(&PHANTOM_SERVER_PK);

    let (va0, off0, r0) = movs[0];
    let imm = ((cave as i64 - va0 as i64) as u64) & 0x1FFFFF;
    let adr: u32 = 0x10000000 | (((imm & 3) as u32) << 29) | (((imm >> 2) as u32) << 5) | r0;
    data[off0..off0 + 4].copy_from_slice(&adr.to_le_bytes());

    for &(_, off_i, rb) in &movs[1..] {
        let mov_r0: u32 = 0xAA0003E0 | (r0 << 16) | rb;
        data[off_i..off_i + 4].copy_from_slice(&mov_r0.to_le_bytes());
    }

    Ok(data)
}

pub fn install_module(
    custom_adb: Option<&str>,
    serial: &str,
    server_ip: &str,
    port: u16,
    remote_ip: &str,
    patch_sodium: bool,
) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe. Instala Android platform-tools o elige adb.exe.")?;
    let ip = server_ip.trim();
    if ip.is_empty() {
        return Err("Debes ingresar una IP de servidor válida (ej: 192.168.1.50 o 127.0.0.1).".to_string());
    }

    // Ensure PC CA cert exists and compute its Android subject_hash_old
    let cert_files = crate::certs::ensure_certs()?;
    let ca_pem = fs::read_to_string(&cert_files.ca_pem)
        .map_err(|e| format!("No se pudo leer ca.pem: {e}"))?;
    // The phone must trust whichever CA signed the server it connects to: the PC's own CA
    // (server on this PC or on a phone set up from it) and the imported remote one, if any.
    // Every Phantom CA has the same name, so the same Android hash: they are saved as
    // <hash>.0, <hash>.1, ... (Android checks all of them), never one in place of the other.
    let mut cas: Vec<(String, String)> = Vec::new(); // (file name, pem)
    let remote_ca = crate::activator::load_settings().remote_ca_pem.trim().to_string();
    let mut seen: Vec<String> = Vec::new();
    for pem in [ca_pem.trim().to_string(), remote_ca] {
        if pem.is_empty() || seen.contains(&pem) {
            continue;
        }
        let hash = pem_subject_hash_old(&pem).ok_or("No se pudo leer el certificado de la CA.")?;
        let n = cas.iter().filter(|(f, _)| f.starts_with(&format!("{hash}."))).count();
        cas.push((format!("{hash}.{n}"), pem.clone()));
        seen.push(pem);
    }
    let primary_hash = cas[0].0.split('.').next().unwrap_or_default().to_string();

    let stage = std::env::temp_dir().join("phantom_android_mod");
    let _ = fs::remove_dir_all(&stage);
    fs::create_dir_all(&stage).map_err(|e| e.to_string())?;

    let remote = remote_ip.trim();
    let service_sh: String = SERVICE_SH_TMPL
        .replace("\r\n", "\n")
        .lines()
        .map(|l| {
            if l.starts_with("SERVER=") {
                format!("SERVER={ip}")
            } else if l.starts_with("PORT=") {
                format!("PORT={port}")
            } else if l.starts_with("REMOTE=") {
                format!("REMOTE={remote}")
            } else {
                l.replace("eeb98093", &primary_hash)
            }
        })
        .collect::<Vec<_>>()
        .join("\n")
        + "\n";
    let switch_sh = SWITCH_SH.replace("\r\n", "\n");

    fs::write(stage.join("module.prop"), MODULE_PROP).map_err(|e| e.to_string())?;
    fs::write(stage.join("service.sh"), service_sh.as_bytes()).map_err(|e| e.to_string())?;
    fs::write(stage.join("nkdns"), NKDNS_BIN).map_err(|e| e.to_string())?;
    fs::write(stage.join("hosts.tmpl"), HOSTS_TMPL).map_err(|e| e.to_string())?;
    fs::write(stage.join("nikke_phantom_switch.sh"), switch_sh.as_bytes()).map_err(|e| e.to_string())?;
    for (file, pem) in &cas {
        fs::write(stage.join(file), format!("{}\n", pem.trim_end()).as_bytes()).map_err(|e| e.to_string())?;
    }

    let mut report = Vec::new();
    run_su(
        &adb,
        serial,
        "rm -rf /data/local/tmp/nk_mod_stage && mkdir -p /data/local/tmp/nk_mod_stage && chown shell:shell /data/local/tmp/nk_mod_stage && chmod 777 /data/local/tmp/nk_mod_stage",
    )?;
    let mut files: Vec<String> = ["module.prop", "service.sh", "nkdns", "hosts.tmpl", "nikke_phantom_switch.sh"]
        .iter()
        .map(|s| s.to_string())
        .collect();
    files.extend(cas.iter().map(|(f, _)| f.clone()));
    for fname in &files {
        let local = stage.join(fname);
        run_adb(&adb, Some(serial), &["push", &local.to_string_lossy(), &format!("/data/local/tmp/nk_mod_stage/{fname}")])?;
    }
    let ca_list = cas.iter().map(|(f, _)| f.clone()).collect::<Vec<_>>().join(", ");

    // Patterns start with [x] so pkill never matches this very command line (which would kill
    // the install halfway), and the stop runs alone for the same reason. setsid keeps the service alive after the adb shell closes.
    // Stopped in a call of its own: the install command names these files, so pkill would match it.
    let _ = run_su(&adb, serial, STOP_MODULE);
    let install_cmd = format!(
        concat!(
            "S=/data/local/tmp/nk_mod_stage; ",
            "mkdir -p {m}/system/etc/security/cacerts /data/adb/service.d || exit 2; ",
            "rm -f {m}/disable {m}/remove {m}/system/etc/security/cacerts/*.[0-9]; ",
            "cp -f $S/module.prop $S/service.sh $S/nkdns {m}/ || exit 3; ",
            "cp -f $S/hosts.tmpl {m}/system/etc/hosts.tmpl || exit 3; ",
            "cp -f $S/*.[0-9] {m}/system/etc/security/cacerts/ || exit 3; ",
            "cp -f $S/nikke_phantom_switch.sh /data/adb/service.d/nikke_phantom_switch.sh || exit 3; ",
            "chmod 644 {m}/module.prop {m}/system/etc/hosts.tmpl {m}/system/etc/security/cacerts/*.[0-9]; ",
            "chmod 755 {m}/service.sh {m}/nkdns /data/adb/service.d/nikke_phantom_switch.sh; ",
            "rm -rf $S; ",
            // NIKKE's anti-cheat closes the game when it sees Magisk mounts: hide them from it.
            "if command -v magisk >/dev/null 2>&1; then magisk --denylist enable >/dev/null 2>&1; magisk --denylist add com.proximabeta.nikke >/dev/null 2>&1; fi; ",
            "setsid sh {m}/service.sh </dev/null >/dev/null 2>&1 & ",
            "setsid sh /data/adb/service.d/nikke_phantom_switch.sh </dev/null >/dev/null 2>&1 & ",
            "sleep 1; pgrep -f '[0]0_nikke_phantom_route/service.sh' >/dev/null || exit 4"
        ),
        m = MODULE_DIR
    );
    run_su(&adb, serial, &install_cmd).map_err(|e| format!("No se pudo instalar el módulo: {e}"))?;
    report.push(format!("Módulo instalado en {MODULE_DIR} ({ip}:{port}, CA {ca_list}) y servicio iniciado."));

    // The "phantom" command for Termux remembers the last server that is not this phone.
    if ip != "127.0.0.1" {
        put_text(&adb, serial, &format!("SERVER={ip}\nPORT={port}\nREMOTE={remote}\n"), "/data/adb/phantom_remote.conf", "600", false)?;
    }
    install_phantom_cmd(&adb, serial)?;

    if patch_sodium {
        let sodium_msg = patch_device_sodium(&adb, serial)?;
        report.push(sodium_msg);
    }

    let _ = fs::remove_dir_all(&stage);
    Ok(report.join(" "))
}

pub fn patch_device_sodium_cmd(custom_adb: Option<&str>, serial: &str) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    patch_device_sodium(&adb, serial)
}

fn patch_device_sodium(adb: &Path, serial: &str) -> Result<String, String> {
    let _ = run_su(adb, serial, "am force-stop com.proximabeta.nikke");
    // On incfs installs (Play Store "play while downloading") the libs are not in the lib folder
    // and nothing can be written there: reinstall from the phone's own APKs first.
    let mut reinstalled = false;
    let has_lib = run_su(
        adb,
        serial,
        "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); [ -n \"$D\" ] && [ -f \"$D/libsodium.so\" ] && echo YES",
    )
    .unwrap_or_default();
    if !has_lib.contains("YES") {
        reinstall_from_device_apks(adb, serial)?;
        reinstalled = true;
    }
    run_su(
        adb,
        serial,
        "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); [ -n \"$D\" ] || exit 1; cp \"$D/libsodium.so\" /data/local/tmp/ls_orig.so && chmod 644 /data/local/tmp/ls_orig.so",
    )
    .map_err(|e| format!("No se pudo extraer libsodium.so de NIKKE: {e}"))?;

    let tmp = std::env::temp_dir().join("phantom_sodium");
    let _ = fs::create_dir_all(&tmp);
    let orig_local = tmp.join("libsodium_orig.so");
    let patched_local = tmp.join("libsodium_phantom.so");

    run_adb(adb, Some(serial), &["pull", "/data/local/tmp/ls_orig.so", &orig_local.to_string_lossy()])?;
    let orig_bytes = fs::read(&orig_local).map_err(|e| e.to_string())?;

    // A prebuilt lib only fits the game version it came from: with another one NIKKE shows
    // "Failed to load". Use it only when this is exactly that version's original lib.
    let (patched_bytes, note) = match patch_libsodium_elf(&orig_bytes) {
        Ok(bytes) => (bytes, "parcheado para esta versión"),
        Err(e) if orig_bytes.len() == FALLBACK_LIBSODIUM.len() => {
            let _ = e;
            (FALLBACK_LIBSODIUM.to_vec(), "usando libsodium_phantom.so incluido")
        }
        Err(e) => return Err(format!("No se pudo parchear libsodium.so de esta versión de NIKKE: {e}")),
    };
    fs::write(&patched_local, &patched_bytes).map_err(|e| e.to_string())?;

    run_adb(adb, Some(serial), &["push", &orig_local.to_string_lossy(), "/data/local/tmp/libsodium_orig.so"])?;
    run_adb(adb, Some(serial), &["push", &patched_local.to_string_lossy(), "/data/local/tmp/libsodium_phantom.so"])?;

    run_su_mm(
        adb,
        serial,
        concat!(
            "mkdir -p /data/adb/nikke_sodium; ",
            "[ -f /data/adb/nikke_sodium/libsodium_orig.so ] || cp /data/local/tmp/libsodium_orig.so /data/adb/nikke_sodium/libsodium_orig.so; ",
            "cp /data/local/tmp/libsodium_phantom.so /data/adb/nikke_sodium/libsodium_phantom.so; ",
            "rm -f /data/local/tmp/ls_orig.so /data/local/tmp/libsodium_orig.so /data/local/tmp/libsodium_phantom.so"
        ),
    )?;
    let lib = "/data/adb/nikke_sodium/libsodium_phantom.so";
    if let Err(first) = swap_game_lib(adb, serial, lib) {
        // Play Store installs NIKKE on incfs ("play while downloading"), where no new file can be
        // created in its folder, even as root. Reinstalling from the APKs already on the phone
        // makes a normal install and keeps the game's data.
        if !first.contains("Permission denied") {
            return Err(format!("No se pudo instalar libsodium.so: {first}"));
        }
        reinstall_from_device_apks(adb, serial)?;
        swap_game_lib(adb, serial, lib).map_err(|e| format!("No se pudo instalar libsodium.so tras reinstalar NIKKE: {e}"))?;
        reinstalled = true;
    }

    let _ = fs::remove_dir_all(&tmp);
    Ok(if reinstalled {
        format!("NIKKE estaba instalado en modo incfs: se reinstaló desde sus propios APK (los datos se conservan) y libsodium.so quedó instalado ({note}).")
    } else {
        format!("libsodium.so instalado ({note}).")
    })
}

/// Puts `src` in place of NIKKE's libsodium.so: copy next to it, then rename over it
/// (never rm first: on incfs rm works but creating a file fails, leaving no lib).
fn swap_game_lib(adb: &Path, serial: &str, src: &str) -> Result<String, String> {
    run_su_mm(
        adb,
        serial,
        &format!(
            concat!(
                "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); [ -n \"$D\" ] || exit 1; ",
                "cp {src} \"$D/.s.new\" && ",
                "chown system:system \"$D/.s.new\" && chmod 755 \"$D/.s.new\" && ",
                "chcon u:object_r:apk_data_file:s0 \"$D/.s.new\" && ",
                "mv -f \"$D/.s.new\" \"$D/libsodium.so\""
            ),
            src = src
        ),
    )
}

/// Reinstalls NIKKE from the APKs it already has on the phone, as a normal (not incfs) install.
/// `-r` keeps its data and the downloaded game resources.
fn reinstall_from_device_apks(adb: &Path, serial: &str) -> Result<(), String> {
    let _ = run_su(adb, serial, "am force-stop com.proximabeta.nikke");
    let out = run_su(
        adb,
        serial,
        concat!(
            "B=$(dirname $(ls -d /data/app/*/com.proximabeta.nikke-*/lib)); [ -d \"$B\" ] || exit 1; ",
            "T=/data/local/tmp/nk_apks; rm -rf $T; mkdir -p $T; cp $B/*.apk $T/ || exit 2; ",
            "S=$(pm install-create -r | grep -o '[0-9][0-9]*'); [ -n \"$S\" ] || exit 3; ",
            "for f in $T/*.apk; do pm install-write -S $(stat -c %s $f) $S $(basename $f) $f >/dev/null || exit 4; done; ",
            "R=$(pm install-commit $S); rm -rf $T; echo \"$R\""
        ),
    )
    .map_err(|e| format!("No se pudo reinstalar NIKKE desde sus APK: {e}"))?;
    if !out.contains("Success") {
        return Err(format!("No se pudo reinstalar NIKKE desde sus APK: {}", out.trim()));
    }
    let check = run_su(
        adb,
        serial,
        "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); [ -f \"$D/libsodium.so\" ] && echo YES",
    )
    .unwrap_or_default();
    if !check.contains("YES") {
        return Err("NIKKE se reinstaló, pero sigue sin libsodium.so en su carpeta. Desinstala NIKKE de la Play Store, vuelve a instalarlo y espera a que termine de descargarse antes de abrirlo.".to_string());
    }
    Ok(())
}

pub fn restore_sodium(custom_adb: Option<&str>, serial: &str) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    let _ = run_su(&adb, serial, "am force-stop com.proximabeta.nikke");
    run_su_mm(
        &adb,
        serial,
        concat!(
            "[ -f /data/adb/nikke_sodium/libsodium_orig.so ] || exit 1; ",
            "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); ",
            "cp /data/adb/nikke_sodium/libsodium_orig.so \"$D/.s.new\" && ",
            "chown system:system \"$D/.s.new\" && chmod 755 \"$D/.s.new\" && ",
            "chcon u:object_r:apk_data_file:s0 \"$D/.s.new\" && ",
            "mv -f \"$D/.s.new\" \"$D/libsodium.so\""
        ),
    )?;
    Ok("libsodium.so original restaurado correctamente.".to_string())
}

pub fn uninstall_module(custom_adb: Option<&str>, serial: &str) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    let _ = run_su(&adb, serial, STOP_MODULE);
    run_su(
        &adb,
        serial,
        &format!(
            "N=$(pidof netd | cut -d' ' -f1); nsenter -t $N -m -- grep -q nk_hosts /proc/self/mountinfo && nsenter -t $N -m -- umount /system/etc/hosts; ip link del eth77 2>/dev/null; pkill -f '[u]dhcpd /data/local/nk_net'; [ -f /data/local/nk_net/ns ] && kill $(cat /data/local/nk_net/ns); rm -rf /data/local/nk_net /data/adb/phantom_cmd.sh /data/adb/phantom_remote.conf /data/adb/phantom_server_bad /data/adb/phantom_update_checked /data/data/com.termux/files/usr/bin/phantom {m} /data/adb/service.d/nikke_phantom_switch.sh /data/local/nk_hosts /data/local/nk_cacerts /data/local/nk_dnsd.conf",
            m = MODULE_DIR
        ),
    )
    .map_err(|e| format!("No se pudo borrar el módulo: {e}"))?;
    // Without the module the game has to talk to the official servers again: original lib back.
    let _ = run_su(&adb, serial, "am force-stop com.proximabeta.nikke");
    let _ = run_su_mm(
        &adb,
        serial,
        concat!(
            "[ -f /data/adb/nikke_sodium/libsodium_orig.so ] || exit 0; ",
            "D=$(ls -d /data/app/*/com.proximabeta.nikke-*/lib/arm64 2>/dev/null | head -n1); [ -n \"$D\" ] || exit 0; ",
            "cp /data/adb/nikke_sodium/libsodium_orig.so \"$D/.s.new\" && ",
            "chown system:system \"$D/.s.new\" && chmod 755 \"$D/.s.new\" && ",
            "chcon u:object_r:apk_data_file:s0 \"$D/.s.new\" && ",
            "mv -f \"$D/.s.new\" \"$D/libsodium.so\""
        ),
    );
    Ok("Módulo 00_nikke_phantom_route desinstalado y libsodium.so original restaurado (reinicia el teléfono para limpiar iptables).".to_string())
}

const TERMUX_HOME: &str = "/data/data/com.termux/files/home";
const TERMUX_PREFIX: &str = "/data/data/com.termux/files/usr";
const SERVER_OFF_FLAG: &str = "/data/adb/phantom_server_off";
const KEEPALIVE: &str = "/data/adb/service.d/phantom_server_keepalive.sh";

/// Debian's root folder inside Termux (proot-distro 5 uses containers/, older ones installed-rootfs/).
const FIND_ROOTFS: &str = "R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/debian/rootfs; [ -d $R/root ] || R=/data/data/com.termux/files/usr/var/lib/proot-distro/installed-rootfs/debian; ";

/// Runs the server inside Debian (as on a Linux PC) and restarts it if it stops.
const RUN_PHANTOM_SH: &str = "#!/bin/bash\n# Only one server at a time: a second one cannot use port 8443.\nif (echo > /dev/tcp/127.0.0.1/8443) 2>/dev/null; then echo 'Phantom ya está funcionando en este teléfono (puerto 8443 ocupado). No hace falta arrancarlo otra vez.'; exit 0; fi\nexport DOTNET_gcServer=0\nexport DOTNET_GCHeapHardLimit=0x10000000\ncd /root/phantom_server\nwhile true; do\n  echo \"[$(date '+%F %T')] Iniciando Phantom.Server...\"\n  ./Phantom.Server --HttpsPort=8443 --HttpPort=8080 --headless < /dev/null\n  echo \"[$(date '+%F %T')] Phantom.Server terminó ($?). Reiniciando en 3 s...\"\n  sleep 3\ndone\n";

/// Run by Termux: starts Debian with the server unless it is already running.
const PHANTOM_START_SH: &str = "pgrep -f '[r]un_phantom.sh' >/dev/null && exit 0\nexec proot-distro login debian -- bash /root/run_phantom.sh > $HOME/phantom_server.log 2>&1\n";

/// One-time Termux setup: proot-distro, Debian, and the libraries the server needs.
const SETUP_SH: &str = r#"exec > $HOME/phantom_setup.log 2>&1
export DEBIAN_FRONTEND=noninteractive
echo "• Preparando Termux..."
if ! command -v proot-distro >/dev/null; then
  apt-get update && yes | apt-get -y -o Dpkg::Options::=--force-confnew install proot-distro || { echo SETUP_FAIL proot-distro; echo DONE; exit 1; }
fi
R=$PREFIX/var/lib/proot-distro
if [ ! -d $R/containers/debian/rootfs/root ] && [ ! -d $R/installed-rootfs/debian/root ]; then
  echo "• Instalando Debian..."
  proot-distro install debian || { echo SETUP_FAIL debian; echo DONE; exit 1; }
fi
echo "• Instalando librerías de Debian..."
proot-distro login debian -- bash -c 'export DEBIAN_FRONTEND=noninteractive; dpkg -s ca-certificates >/dev/null 2>&1 && ls /usr/lib/*/libicuuc.so.* >/dev/null 2>&1 && exit 0; apt-get update && apt-get install -y ca-certificates $(apt-cache search --names-only "^libicu[0-9]+$" | cut -d" " -f1 | head -1)' || { echo SETUP_FAIL libs; echo DONE; exit 1; }
echo SETUP_OK
echo DONE
"#;

/// Boot script: keeps the phone's server running (unless it was stopped from GM Tools).
const KEEPALIVE_SH: &str = r#"#!/system/bin/sh
# Keeps Phantom running inside Termux's Debian. Installed by Phantom GM Tools.
until [ "$(getprop sys.boot_completed)" = 1 ]; do sleep 2; done
sleep 30
H=/data/data/com.termux/files/home
C=/data/adb/phantom_cmd.sh
while true; do
  # phantom actualizar has the server closed while it changes the files.
  if [ -f $C ] && sh $C actualizando; then sleep 10; continue; fi
  if [ ! -f /data/adb/phantom_server_off ] && [ -f $H/phantom_start.sh ] && ! pgrep -f '[r]un_phantom.sh' >/dev/null; then
    am start-foreground-service --user 0 -n com.termux/com.termux.app.RunCommandService -a com.termux.RUN_COMMAND \
      --es com.termux.RUN_COMMAND_PATH /data/data/com.termux/files/usr/bin/bash \
      --esa com.termux.RUN_COMMAND_ARGUMENTS $H/phantom_start.sh \
      --es com.termux.RUN_COMMAND_WORKDIR $H --ez com.termux.RUN_COMMAND_BACKGROUND true >/dev/null 2>&1
  fi
  sleep 60
  # New server version: only on Wi-Fi, with nobody playing, every 6 hours.
  [ -f $C ] && sh $C actualizar auto </dev/null >/data/local/tmp/phantom_update.tmp 2>&1
  [ -s /data/local/tmp/phantom_update.tmp ] && { date; cat /data/local/tmp/phantom_update.tmp; } > /data/local/tmp/phantom_update.log
done
"#;

/// Server files that come from the build (the player's data on the phone is never replaced).
const BUILD_FILES: [&str; 4] = ["Phantom.Server", "appsettings.json", "log4net.config", "gameversion.json"];

/// Writes `content` to `dest` on the phone, owned by Termux's user when `termux_owned`.
fn put_text(adb: &Path, serial: &str, content: &str, dest: &str, mode: &str, termux_owned: bool) -> Result<(), String> {
    let name = dest.rsplit('/').next().unwrap_or("f");
    let local = std::env::temp_dir().join(format!("nk_{name}"));
    fs::write(&local, content.replace("\r\n", "\n").as_bytes()).map_err(|e| e.to_string())?;
    let tmp = format!("/data/local/tmp/nk_put_{name}");
    run_adb(adb, Some(serial), &["push", &local.to_string_lossy(), &tmp])?;
    let _ = fs::remove_file(&local);
    let own = if termux_owned { format!("U=$(stat -c %u /data/data/com.termux); chown $U:$U {dest}; ") } else { String::new() };
    run_su(adb, serial, &format!("cp -f {tmp} {dest} && rm -f {tmp} && chmod {mode} {dest}; {own}exit 0"))?;
    Ok(())
}

/// Installs the "phantom" command, to change NIKKE's server from Termux without a PC.
fn install_phantom_cmd(adb: &Path, serial: &str) -> Result<(), String> {
    put_text(adb, serial, PHANTOM_CMD_SH, "/data/adb/phantom_cmd.sh", "700", false)?;
    if run_su(adb, serial, &format!("[ -d {TERMUX_PREFIX}/bin ] && echo YES")).unwrap_or_default().contains("YES") {
        let launcher = format!("#!{TERMUX_PREFIX}/bin/sh\nsu -c true 2>/dev/null || {{ echo 'Termux no tiene permiso de root. Acéptalo en la ventana de Magisk o KernelSU, o actívalo en su lista de superusuario, y repite el comando.'; exit 1; }}\nexec su -c \"sh /data/adb/phantom_cmd.sh $*\"\n");
        put_text(adb, serial, &launcher, &format!("{TERMUX_PREFIX}/bin/phantom"), "755", true)?;
        run_su(adb, serial, &format!("restorecon {TERMUX_PREFIX}/bin/phantom; exit 0"))?;
    }
    Ok(())
}

/// Runs a script inside the Termux app (RUN_COMMAND): only the app itself has network access.
fn termux_run(adb: &Path, serial: &str, script_path: &str) -> Result<(), String> {
    run_su(
        adb,
        serial,
        &format!(
            concat!(
                "P={h}/.termux/termux.properties; mkdir -p {h}/.termux; ",
                "grep -q '^allow-external-apps *= *true' $P 2>/dev/null || echo 'allow-external-apps = true' >> $P; ",
                "U=$(stat -c %u /data/data/com.termux); chown -R $U:$U {h}/.termux; ",
                "am start-foreground-service --user 0 -n com.termux/com.termux.app.RunCommandService -a com.termux.RUN_COMMAND ",
                "--es com.termux.RUN_COMMAND_PATH {p}/bin/bash --esa com.termux.RUN_COMMAND_ARGUMENTS {s} ",
                "--es com.termux.RUN_COMMAND_WORKDIR {h} --ez com.termux.RUN_COMMAND_BACKGROUND true >/dev/null"
            ),
            h = TERMUX_HOME,
            p = TERMUX_PREFIX,
            s = script_path
        ),
    )
    .map(|_| ())
}

pub fn termux_installed(custom_adb: Option<&str>, serial: &str) -> bool {
    find_adb(custom_adb)
        .and_then(|adb| run_adb(&adb, Some(serial), &["shell", "pm path com.termux"]).ok())
        .is_some_and(|o| o.contains("package:"))
}

pub fn install_apk(custom_adb: Option<&str>, serial: &str, apk: &Path) -> Result<(), String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    run_adb(&adb, Some(serial), &["install", "-r", &apk.to_string_lossy()]).map(|_| ())
}

/// Sets up Termux + Debian on the phone, installs the server built in `build_dir` and starts it.
/// `log` receives progress lines.
pub fn setup_phone_server(
    custom_adb: Option<&str>,
    serial: &str,
    build_dir: &Path,
    game_key: Option<&Path>,
    log: &dyn Fn(String),
) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    for f in BUILD_FILES {
        if !build_dir.join(f).is_file() {
            return Err(format!("Falta {f} en la compilación para Android."));
        }
    }

    // 1) Termux sets itself up the first time it is opened.
    log("• Abriendo Termux para que se prepare...".into());
    run_su(&adb, serial, &format!(
        "[ -x {p}/bin/bash ] && exit 0; am start -n com.termux/.app.TermuxActivity >/dev/null 2>&1; for i in $(seq 1 120); do [ -x {p}/bin/bash ] && exit 0; sleep 2; done; exit 1",
        p = TERMUX_PREFIX
    )).map_err(|_| "Termux no terminó de prepararse. Ábrelo una vez en el teléfono, espera a que muestre el símbolo $ y vuelve a intentarlo.".to_string())?;

    // 2) proot-distro, Debian and the server's libraries (downloads, inside the Termux app).
    log("• Instalando Debian en Termux (la primera vez tarda varios minutos)...".into());
    put_text(&adb, serial, SETUP_SH, &format!("{TERMUX_HOME}/phantom_setup.sh"), "700", true)?;
    run_su(&adb, serial, &format!("rm -f {TERMUX_HOME}/phantom_setup.log"))?;
    termux_run(&adb, serial, &format!("{TERMUX_HOME}/phantom_setup.sh"))?;
    let mut shown = 0usize;
    let mut finished = false;
    for _ in 0..600 {
        std::thread::sleep(std::time::Duration::from_secs(2));
        let out = run_su(&adb, serial, &format!("cat {TERMUX_HOME}/phantom_setup.log 2>/dev/null; exit 0")).unwrap_or_default();
        let lines: Vec<&str> = out.lines().collect();
        for l in lines.iter().skip(shown) {
            if l.starts_with('•') {
                log(format!("  {}", l.trim_start_matches('•').trim()));
            }
        }
        shown = lines.len();
        if out.contains("SETUP_FAIL") {
            let tail = lines.iter().rev().take(8).rev().cloned().collect::<Vec<_>>().join(" | ");
            return Err(format!("No se pudo preparar Debian en Termux: {tail}"));
        }
        if out.contains("SETUP_OK") {
            finished = true;
            break;
        }
    }
    if !finished {
        return Err("La instalación de Debian en Termux tardó demasiado. Revisa que el teléfono tenga internet y vuelve a intentarlo.".to_string());
    }

    // 3) Server files into Debian's /root (stop it first; the phone's database is kept).
    log("• Copiando el servidor al teléfono...".into());
    let _ = run_su(&adb, serial, &format!("touch {SERVER_OFF_FLAG}; pkill -f '[r]un_phantom.sh'; pkill -f '[P]hantom.Server --HttpsPort'; exit 0"));
    run_su(&adb, serial, "rm -rf /data/local/tmp/nk_srv && mkdir -p /data/local/tmp/nk_srv && chmod 777 /data/local/tmp/nk_srv")?;
    for f in BUILD_FILES {
        run_adb(&adb, Some(serial), &["push", &build_dir.join(f).to_string_lossy(), &format!("/data/local/tmp/nk_srv/{f}")])?;
    }
    let cert_files = crate::certs::ensure_certs()?;
    run_adb(&adb, Some(serial), &["push", &cert_files.site_crt.to_string_lossy(), "/data/local/tmp/nk_srv/site.crt"])?;
    run_adb(&adb, Some(serial), &["push", &cert_files.site_key.to_string_lossy(), "/data/local/tmp/nk_srv/site.key"])?;
    if let Some(k) = game_key {
        run_adb(&adb, Some(serial), &["push", &k.to_string_lossy(), "/data/local/tmp/nk_srv/gamecommon.json"])?;
    }
    if build_dir.join("gameconfig.json").is_file() {
        run_adb(&adb, Some(serial), &["push", &build_dir.join("gameconfig.json").to_string_lossy(), "/data/local/tmp/nk_srv/gameconfig.default.json"])?;
    }
    run_su(&adb, serial, &format!(
        concat!(
            "{r}U=$(stat -c %u /data/data/com.termux); D=$R/root/phantom_server; mkdir -p $D || exit 1; ",
            "S=/data/local/tmp/nk_srv; cp -f $S/Phantom.Server $S/appsettings.json $S/log4net.config $S/gameversion.json $S/site.crt $S/site.key $D/ || exit 2; ",
            "[ -f $S/gamecommon.json ] && cp -f $S/gamecommon.json $D/; ",
            "[ -f $D/gameconfig.json ] || {{ [ -f $S/gameconfig.default.json ] && cp $S/gameconfig.default.json $D/gameconfig.json; }}; ",
            "chmod 755 $D/Phantom.Server; chown -R $U:$U $D; rm -rf $S"
        ),
        r = FIND_ROOTFS
    ))?;
    put_text(&adb, serial, RUN_PHANTOM_SH, "/data/local/tmp/nk_run_phantom.sh", "755", false)?;
    run_su(&adb, serial, &format!(
        "{FIND_ROOTFS}U=$(stat -c %u /data/data/com.termux); cp -f /data/local/tmp/nk_run_phantom.sh $R/root/run_phantom.sh && chown $U:$U $R/root/run_phantom.sh && chmod 755 $R/root/run_phantom.sh; rm -f /data/local/tmp/nk_run_phantom.sh"
    ))?;
    put_text(&adb, serial, PHANTOM_START_SH, &format!("{TERMUX_HOME}/phantom_start.sh"), "700", true)?;

    install_phantom_cmd(&adb, serial)?;
    // Which version this is, for "phantom actualizar" on the phone.
    let version = fs::read_to_string(build_dir.join("version.txt")).unwrap_or_default();
    if !version.trim().is_empty() {
        put_text(&adb, serial, &version, "/data/adb/phantom_server_version", "600", false)?;
    }

    // 4) Start it, and keep it running after reboots.
    log("• Arrancando el servidor en el teléfono...".into());
    run_su(&adb, serial, "mkdir -p /data/adb/service.d")?;
    put_text(&adb, serial, KEEPALIVE_SH, KEEPALIVE, "755", false)?;
    run_su(&adb, serial, &format!(
        "rm -f {SERVER_OFF_FLAG}; pkill -f '[p]hantom_server_keepalive.sh'; exit 0"
    ))?;
    run_su(&adb, serial, &format!("setsid sh {KEEPALIVE} </dev/null >/dev/null 2>&1 &"))?;
    termux_run(&adb, serial, &format!("{TERMUX_HOME}/phantom_start.sh"))?;
    for _ in 0..60 {
        std::thread::sleep(std::time::Duration::from_secs(4));
        let code = run_adb(&adb, Some(serial), &["shell", "curl -sk -m4 -o /dev/null -w %{http_code} -X POST https://127.0.0.1:8443/v1/getserverinfo"])
            .unwrap_or_default();
        if code.trim() == "200" {
            return Ok("Servidor Phantom instalado y funcionando en el teléfono (Termux + Debian).".to_string());
        }
    }
    let tail = run_su(&adb, serial, &format!("tail -n 6 {TERMUX_HOME}/phantom_server.log 2>/dev/null; exit 0")).unwrap_or_default();
    Err(format!("El servidor se instaló pero no respondió en 4 minutos. Últimas líneas: {}", tail.lines().collect::<Vec<_>>().join(" | ")))
}

pub fn start_termux_server(custom_adb: Option<&str>, serial: &str, _port: u16) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    run_su(&adb, serial, &format!("[ -f {TERMUX_HOME}/phantom_start.sh ] || exit 1; rm -f {SERVER_OFF_FLAG}"))
        .map_err(|_| "Primero instala el servidor en el teléfono.".to_string())?;
    termux_run(&adb, serial, &format!("{TERMUX_HOME}/phantom_start.sh"))?;
    Ok("Servidor iniciándose en el teléfono (tarda unos segundos).".to_string())
}

pub fn stop_termux_server(custom_adb: Option<&str>, serial: &str) -> Result<String, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    let _ = run_su(&adb, serial, &format!("touch {SERVER_OFF_FLAG}; pkill -f '[r]un_phantom.sh'; pkill -f '[P]hantom.Server --HttpsPort'; exit 0"));
    Ok("Servidor detenido en el teléfono (no vuelve a arrancar solo hasta que pulses Arrancar).".to_string())
}

pub fn get_termux_logs(custom_adb: Option<&str>, serial: &str) -> Result<Vec<String>, String> {
    let adb = find_adb(custom_adb).ok_or("No se encontró adb.exe.")?;
    let out = run_su(
        &adb,
        serial,
        &format!(
            "echo '=== MÓDULO ==='; tail -n 15 {r} 2>/dev/null; echo '=== SERVIDOR DEL TELÉFONO ==='; tail -n 120 {h}/phantom_server.log 2>/dev/null; exit 0",
            r = ROUTE_LOG_ANDROID,
            h = TERMUX_HOME
        ),
    )?;
    Ok(out.lines().map(|l| l.to_string()).collect())
}

#[cfg(test)]
mod tests {
    #[test]
    fn patcher_matches_the_tested_lib() {
        let orig = include_bytes!("../../../../android/libsodium_orig.so");
        let want = include_bytes!("../../../../android/libsodium_phantom.so");
        let got = super::patch_libsodium_elf(orig).expect("patch");
        assert_eq!(got.len(), want.len());
        assert!(got == want.to_vec(), "patched lib differs from the tested one");
    }
}

#[cfg(test)]
mod device_tests {
    // Runs the real install on a connected phone: NK_SERIAL=... cargo test -- --ignored device_
    fn env(k: &str) -> String {
        std::env::var(k).unwrap_or_default()
    }
    #[test]
    #[ignore]
    fn device_uninstall() {
        println!("{:?}", super::uninstall_module(None, &env("NK_SERIAL")));
    }
    #[test]
    #[ignore]
    fn device_stop_server() {
        println!("{:?}", super::stop_termux_server(None, &env("NK_SERIAL")));
    }
    #[test]
    #[ignore]
    fn device_phone_server() {
        let st = crate::updater::UpdaterState::default();
        let build = tauri::async_runtime::block_on(crate::updater::build_android_server(&st));
        for l in crate::updater::log_lines(&st) { println!("{l}"); }
        let build = build.expect("build");
        let key = crate::updater::game_key_path();
        let r = super::setup_phone_server(None, &env("NK_SERIAL"), &build, key.as_deref(), &|l| println!("{l}"));
        println!("{r:?}");
        assert!(r.is_ok());
    }
    #[test]
    #[ignore]
    fn device_reinstall_and_swap() {
        let adb = super::find_adb(None).unwrap();
        let serial = env("NK_SERIAL");
        println!("{:?}", super::reinstall_from_device_apks(&adb, &serial));
        println!("{:?}", super::swap_game_lib(&adb, &serial, "/data/adb/nikke_sodium/libsodium_phantom.so"));
    }
    #[test]
    #[ignore]
    fn device_install() {
        let port: u16 = env("NK_PORT").parse().unwrap_or(8443);
        let r = super::install_module(None, &env("NK_SERIAL"), &env("NK_SERVER"), port, &env("NK_REMOTE"), true);
        println!("{r:?}");
        assert!(r.is_ok());
    }
}
