//! Per-PC certificates for Phantom.
//!
//! Each PC gets its own certificate authority, created the first time it is needed and kept in
//! `%LOCALAPPDATA%\PhantomGMTools\certs`. Only its public certificate goes into the Windows Root
//! store and the game's CA bundle; its private key never leaves this PC. The server certificate
//! (`site.crt` + `site.key`) is signed by that CA and copied next to Phantom.Server.exe.
//!
//! Older builds shipped one shared CA, with its private key, inside the program. That CA is
//! removed from the Windows Root store whenever Phantom is activated.

use rcgen::{
    BasicConstraints, CertificateParams, DistinguishedName, DnType, ExtendedKeyUsagePurpose, IsCa,
    KeyPair, KeyUsagePurpose, SanType, PKCS_RSA_SHA256,
};
use rsa::pkcs8::{EncodePrivateKey, LineEnding};
use serde::{Deserialize, Serialize};
use std::fs;
use std::path::{Path, PathBuf};
use std::time::{Duration, SystemTime, UNIX_EPOCH};

/// SHA-1 thumbprint of the CA that older builds shipped publicly (its private key was in the repo).
const LEGACY_SHARED_CA_THUMBPRINT: &str = "F11DE199323026C178501575EC02B5343FC2025E";

/// Domains the game talks to; hosts points them at the Phantom server.
const SERVER_DOMAINS: [&str; 5] = [
    "*.nikke-kr.com",
    "*.intlgame.com",
    "*.playerinfinite.com",
    "*.jupiterlauncher.com",
    "*.fleetlogd.com",
];

const DAY: u64 = 24 * 60 * 60;
const CA_DAYS: u64 = 3650;
/// Kept under 825 days, the longest validity many TLS clients accept for a server certificate.
const SITE_DAYS: u64 = 820;
/// Renew the server certificate when fewer days than this are left.
const RENEW_DAYS: u64 = 30;

#[derive(Serialize, Deserialize, Default)]
#[serde(rename_all = "camelCase")]
struct CertInfo {
    site_not_after: u64,
}

pub struct CertFiles {
    pub ca_pem: PathBuf,
    pub site_crt: PathBuf,
    pub site_key: PathBuf,
}

fn certs_dir() -> PathBuf {
    crate::updater::data_dir().join("certs")
}

fn now_secs() -> u64 {
    SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0)
}

fn rsa_key_pair() -> Result<(KeyPair, String), String> {
    let mut rng = rand::thread_rng();
    let key = rsa::RsaPrivateKey::new(&mut rng, 2048).map_err(|e| e.to_string())?;
    let pem = key.to_pkcs8_pem(LineEnding::LF).map_err(|e| e.to_string())?.to_string();
    let pair = KeyPair::from_pkcs8_pem_and_sign_algo(&pem, &PKCS_RSA_SHA256).map_err(|e| e.to_string())?;
    Ok((pair, pem))
}

fn random_serial() -> rcgen::SerialNumber {
    let mut bytes = [0u8; 16];
    rand::RngCore::fill_bytes(&mut rand::thread_rng(), &mut bytes);
    bytes[0] &= 0x7f; // keep it positive
    rcgen::SerialNumber::from_slice(&bytes)
}

fn validity(params: &mut CertificateParams, days: u64) {
    let start = SystemTime::now() - Duration::from_secs(DAY);
    params.not_before = start.into();
    params.not_after = (start + Duration::from_secs(days * DAY)).into();
}

fn ca_params() -> CertificateParams {
    let mut params = CertificateParams::default();
    let mut dn = DistinguishedName::new();
    dn.push(DnType::OrganizationName, "Phantom");
    dn.push(DnType::CommonName, "Phantom Local CA");
    params.distinguished_name = dn;
    params.is_ca = IsCa::Ca(BasicConstraints::Constrained(0));
    // No key usage extension: with CrlSign listed, Windows (Schannel) insists on a revocation
    // check that a local CA cannot satisfy (CRYPT_E_NO_REVOCATION_CHECK).
    params
}

/// Creates the CA of this PC if there is none yet. Returns the CA certificate and key for signing.
fn ensure_ca(dir: &Path) -> Result<(rcgen::Certificate, KeyPair), String> {
    let ca_pem = dir.join("ca.pem");
    let ca_key = dir.join("ca.key");
    if let (Ok(cert_pem), Ok(key_pem)) = (fs::read_to_string(&ca_pem), fs::read_to_string(&ca_key)) {
        if let Ok(key) = KeyPair::from_pkcs8_pem_and_sign_algo(&key_pem, &PKCS_RSA_SHA256) {
            if let Ok(params) = CertificateParams::from_ca_cert_pem(&cert_pem) {
                // Same subject and key as the stored CA: certificates it signs chain to it.
                if let Ok(cert) = params.self_signed(&key) {
                    return Ok((cert, key));
                }
            }
        }
    }
    let (key, key_pem) = rsa_key_pair()?;
    let mut params = ca_params();
    params.serial_number = Some(random_serial());
    validity(&mut params, CA_DAYS);
    let cert = params.self_signed(&key).map_err(|e| e.to_string())?;
    fs::write(&ca_key, key_pem).map_err(|e| e.to_string())?;
    fs::write(&ca_pem, cert.pem()).map_err(|e| e.to_string())?;
    // A new CA invalidates any server certificate signed by an older one.
    let _ = fs::remove_file(dir.join("site.crt"));
    Ok((cert, key))
}

/// Makes sure this PC has its CA and a valid server certificate, creating them when needed.
pub fn ensure_certs() -> Result<CertFiles, String> {
    let dir = certs_dir();
    fs::create_dir_all(&dir).map_err(|e| e.to_string())?;
    let (ca_cert, ca_key) = ensure_ca(&dir)?;

    let files = CertFiles {
        ca_pem: dir.join("ca.pem"),
        site_crt: dir.join("site.crt"),
        site_key: dir.join("site.key"),
    };
    let info_path = dir.join("info.json");
    let info: CertInfo = fs::read_to_string(&info_path)
        .ok()
        .and_then(|t| serde_json::from_str(&t).ok())
        .unwrap_or_default();
    let fresh = files.site_crt.is_file()
        && files.site_key.is_file()
        && info.site_not_after > now_secs() + RENEW_DAYS * DAY;
    if fresh {
        return Ok(files);
    }

    let (key, key_pem) = rsa_key_pair()?;
    let mut params = CertificateParams::default();
    let mut dn = DistinguishedName::new();
    dn.push(DnType::OrganizationName, "Phantom");
    dn.push(DnType::CommonName, "Phantom Server");
    params.distinguished_name = dn;
    let mut sans = Vec::new();
    for d in SERVER_DOMAINS.iter().chain(["localhost"].iter()) {
        sans.push(SanType::DnsName((*d).try_into().map_err(|e| format!("{e:?}"))?));
    }
    sans.push(SanType::IpAddress("127.0.0.1".parse().unwrap()));
    params.subject_alt_names = sans;
    params.is_ca = IsCa::ExplicitNoCa;
    params.key_usages = vec![KeyUsagePurpose::DigitalSignature, KeyUsagePurpose::KeyEncipherment];
    params.extended_key_usages = vec![ExtendedKeyUsagePurpose::ServerAuth];
    params.use_authority_key_identifier_extension = true;
    params.serial_number = Some(random_serial());
    validity(&mut params, SITE_DAYS);
    let cert = params.signed_by(&key, &ca_cert, &ca_key).map_err(|e| e.to_string())?;
    fs::write(&files.site_key, key_pem).map_err(|e| e.to_string())?;
    fs::write(&files.site_crt, cert.pem()).map_err(|e| e.to_string())?;
    let info = CertInfo { site_not_after: now_secs() - DAY + SITE_DAYS * DAY };
    let _ = fs::write(&info_path, serde_json::to_string(&info).unwrap_or_default());
    Ok(files)
}

/// The public certificate of this PC's CA, as PEM text.
pub fn ca_pem_text() -> Result<String, String> {
    let files = ensure_certs()?;
    fs::read_to_string(files.ca_pem).map_err(|e| e.to_string())
}

/// Copies the server certificate next to a Phantom.Server.exe.
pub fn deploy_site_cert(server_dir: &Path) -> Result<(), String> {
    let files = ensure_certs()?;
    fs::create_dir_all(server_dir).map_err(|e| e.to_string())?;
    for (src, name) in [(&files.site_crt, "site.crt"), (&files.site_key, "site.key")] {
        let dest = server_dir.join(name);
        let same = fs::read(&dest).ok() == fs::read(src).ok();
        if !same {
            fs::copy(src, &dest).map_err(|e| format!("{}: {e}", dest.display()))?;
        }
    }
    Ok(())
}

/// Trusts this PC's CA in Windows (public certificate only) and removes the old shared CA.
#[cfg(windows)]
pub fn install_ca_in_windows() -> Result<(), String> {
    use std::os::windows::process::CommandExt;
    use std::process::{Command, Stdio};
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    let files = ensure_certs()?;
    let run = |args: &[&str]| {
        Command::new("certutil")
            .args(args)
            .creation_flags(CREATE_NO_WINDOW)
            .stdout(Stdio::null())
            .stderr(Stdio::null())
            .status()
            .map(|s| s.success())
            .unwrap_or(false)
    };
    run(&["-delstore", "Root", LEGACY_SHARED_CA_THUMBPRINT]);
    let ca = files.ca_pem.display().to_string();
    if !run(&["-f", "-addstore", "Root", &ca]) {
        return Err("No se pudo instalar el certificado de Phantom (ejecuta como Administrador).".to_string());
    }
    Ok(())
}

#[cfg(not(windows))]
pub fn install_ca_in_windows() -> Result<(), String> {
    Ok(())
}

/// Trusts a remote server's CA (imported in Step 1) in Windows too. The game checks some
/// connections against the Windows Root store rather than its own bundle, so without this a
/// remote server signed by another PC's CA fails with "not trusted" (System Error at 3/7).
#[cfg(windows)]
pub fn install_remote_ca_in_windows(pem: &str) -> Result<(), String> {
    use std::os::windows::process::CommandExt;
    use std::process::{Command, Stdio};
    const CREATE_NO_WINDOW: u32 = 0x0800_0000;
    let pem = pem.trim();
    if pem.is_empty() {
        return Ok(());
    }
    let path = std::env::temp_dir().join("phantom_remote_ca.pem");
    std::fs::write(&path, format!("{pem}\n"))
        .map_err(|e| format!("No se pudo preparar el certificado remoto: {e}"))?;
    let ok = Command::new("certutil")
        .args(["-f", "-addstore", "Root", &path.display().to_string()])
        .creation_flags(CREATE_NO_WINDOW)
        .stdout(Stdio::null())
        .stderr(Stdio::null())
        .status()
        .map(|s| s.success())
        .unwrap_or(false);
    let _ = std::fs::remove_file(&path);
    if !ok {
        return Err("No se pudo instalar el certificado del servidor remoto (ejecuta como Administrador).".to_string());
    }
    Ok(())
}

#[cfg(not(windows))]
pub fn install_remote_ca_in_windows(_pem: &str) -> Result<(), String> {
    Ok(())
}

#[cfg(test)]
mod tests {
    #[test]
    #[ignore = "writes this PC's real certificates; run on purpose"]
    fn generate_for_this_pc() {
        let files = super::ensure_certs().unwrap();
        assert!(files.ca_pem.is_file() && files.site_crt.is_file() && files.site_key.is_file());
        let again = super::ensure_certs().unwrap();
        assert_eq!(std::fs::read(&files.site_crt).unwrap(), std::fs::read(&again.site_crt).unwrap());
    }
}
