//! Certificate-bundle helpers for the NIKKE Launcher and the game client.
//!
//! How the official 4th Anniversary launcher treats `intl_service/intl_cacert.pem` (the same rules
//! the upstream Phantom `ServerSelector` follows when it runs the official launcher in local mode):
//!
//! * the vendor bundle has to keep its exact bytes at the start of the file — 129 certificates with
//!   CRLF line endings, 212549 bytes,
//!   sha256 921b28ebf4a2e5efd9aab1fbe9107e557db7396ab2ed27409eb4ff28553b099d;
//! * rewriting those line endings (LF) or trimming a byte makes the launcher show
//!   "Error de verificación de archivos (0 2)";
//! * appending Phantom's CA after the vendor bundle is accepted, and `intl_service.exe` needs it
//!   there to trust the local server — without it login fails with "Error de red 4/60".
//!
//! So the launcher bundle is patched while local mode is active and restored to the vendor bytes
//! when switching back to the official server. The *game* bundle is patched the same way.

use std::fs;
use std::path::Path;

/// Pristine NIKKE Launcher `intl_service/intl_cacert.pem`: the vendor bundle exactly as installed.
pub const LAUNCHER_CACERT: &[u8] = include_bytes!("../resources/launcher_intl_cacert.pem");

/// Marker line that starts the appended Phantom CA block.
pub const CA_MARKER: &str = "Good SSL Ca";

/// What the launcher bundle currently looks like on disk.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum LauncherBundleState {
    /// The file is not there (no launcher installed, or the path could not be read).
    Missing,
    /// Exactly the vendor bytes, ready for the official server.
    Pristine,
    /// The vendor bytes with Phantom's CA block appended (or appended to a newer bundle).
    Patched,
    /// Our bundle, but its prefix is no longer byte-identical to the vendor copy: line endings
    /// rewritten, tail truncated, … The launcher rejects it with "0 2".
    Damaged,
    /// A bundle we do not recognise, e.g. shipped by a launcher update. Never rewritten.
    Foreign,
}

/// Rewrite every line ending as CRLF, leaving all other bytes untouched.
pub fn to_crlf(bytes: &[u8]) -> Vec<u8> {
    let mut out = Vec::with_capacity(bytes.len() + bytes.len() / 24 + 2);
    let mut i = 0;
    while i < bytes.len() {
        match bytes[i] {
            b'\r' => {
                out.push(b'\r');
                out.push(b'\n');
                if i + 1 < bytes.len() && bytes[i + 1] == b'\n' {
                    i += 1;
                }
            }
            b'\n' => {
                out.push(b'\r');
                out.push(b'\n');
            }
            other => out.push(other),
        }
        i += 1;
    }
    out
}

/// Classify a launcher bundle on disk.
pub fn launcher_bundle_state(path: &Path) -> LauncherBundleState {
    let bytes = match fs::read(path) {
        Ok(bytes) => bytes,
        Err(_) => return LauncherBundleState::Missing,
    };
    if bytes.is_empty() {
        return LauncherBundleState::Damaged;
    }
    if bytes == LAUNCHER_CACERT {
        return LauncherBundleState::Pristine;
    }
    if String::from_utf8_lossy(&bytes).contains(CA_MARKER) {
        return LauncherBundleState::Patched;
    }
    let normalized = to_crlf(&bytes);
    if normalized == LAUNCHER_CACERT {
        // Same certificates, same order, line endings rewritten: the classic "0 2" cause.
        return LauncherBundleState::Damaged;
    }
    // A truncated/edited copy of our bundle still shares its head with the vendor file.
    let head_len = 2048.min(normalized.len()).min(LAUNCHER_CACERT.len());
    if head_len > 0 && normalized[..head_len] == LAUNCHER_CACERT[..head_len] {
        return LauncherBundleState::Damaged;
    }
    LauncherBundleState::Foreign
}

/// Remove the appended Phantom CA block, restoring the bytes that preceded it exactly.
pub fn strip_ca_from_bundle(path: &Path) -> Result<(), String> {
    if !path.exists() {
        return Ok(());
    }
    let bytes = fs::read(path).map_err(|e| e.to_string())?;
    let content = String::from_utf8_lossy(&bytes);
    let Some(idx) = content.find(CA_MARKER) else {
        return Ok(());
    };
    // append_ca_to_bundle writes "<bundle>\n<marker>...", so drop exactly that separator and
    // nothing else; leaving a stray newline here is what made older builds fail the "0 2" check.
    let cut = if idx >= 1 && bytes[idx - 1] == b'\n' {
        idx - 1
    } else {
        idx
    };
    fs::write(path, &bytes[..cut]).map_err(|e| {
        format!(
            "No se pudo restaurar {} (ejecuta como Administrador): {e}",
            path.display()
        )
    })
}

/// Append this PC's CA block to a bundle, without touching the bytes that precede it. A block
/// from another CA (an older build's shared one, or a regenerated CA) is replaced.
pub fn append_ca_to_bundle(path: &Path, ca_pem: &str) -> Result<(), String> {
    if !path.exists() {
        return Ok(());
    }
    let ca_text = ca_pem.trim_end_matches(['\r', '\n']);
    let current = fs::read(path).map_err(|e| e.to_string())?;
    let current_text = String::from_utf8_lossy(&current);
    if let Some(idx) = current_text.find(CA_MARKER) {
        if current_text[idx..].contains(ca_text) {
            return Ok(());
        }
        strip_ca_from_bundle(path)?;
    }
    let bytes = fs::read(path).map_err(|e| e.to_string())?;
    let ca_text = ca_text.to_string();
    let ca_text = ca_text.trim_end_matches(['\r', '\n']);
    let mut updated = bytes;
    updated.extend_from_slice(b"\nGood SSL Ca\n===============================\n");
    updated.extend_from_slice(ca_text.as_bytes());
    updated.extend_from_slice(b"\n");
    fs::write(path, updated).map_err(|e| e.to_string())
}

/// Bring the launcher bundle to the state the current mode needs.
///
/// `patched` is true while Phantom's local server is selected (the CA has to be in the file before
/// `intl_service.exe` starts) and false for the official server. A damaged file is rebuilt from the
/// embedded vendor bytes first; a foreign bundle is left with its own bytes and only gets the CA
/// block appended, the way Phantom does after a launcher update.
pub fn ensure_launcher_cert(path: &Path, ca: Option<&str>) -> Result<(), String> {
    let patched = ca.is_some();
    match launcher_bundle_state(path) {
        LauncherBundleState::Missing => Ok(()),
        LauncherBundleState::Pristine | LauncherBundleState::Foreign => {
            if let Some(ca) = ca {
                append_ca_to_bundle(path, ca)
            } else {
                Ok(())
            }
        }
        LauncherBundleState::Patched => {
            if patched {
                Ok(())
            } else {
                strip_ca_from_bundle(path)
            }
        }
        LauncherBundleState::Damaged => {
            fs::write(path, LAUNCHER_CACERT).map_err(|e| {
                format!(
                    "No se pudo reparar {} (ejecuta Phantom GM Tools como Administrador): {e}",
                    path.display()
                )
            })?;
            if let Some(ca) = ca {
                append_ca_to_bundle(path, ca)
            } else {
                Ok(())
            }
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    const TEST_CA: &str = "-----BEGIN CERTIFICATE-----\nTESTCA\n-----END CERTIFICATE-----\n";
    use std::path::PathBuf;

    fn temp_bundle(tag: &str, bytes: &[u8]) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("phantom-cert-{tag}-{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);
        fs::create_dir_all(&dir).unwrap();
        let path = dir.join("intl_cacert.pem");
        fs::write(&path, bytes).unwrap();
        path
    }

    fn cert_count(bytes: &[u8]) -> usize {
        String::from_utf8_lossy(bytes).matches("BEGIN CERTIFICATE").count()
    }

    fn lf_variant() -> Vec<u8> {
        LAUNCHER_CACERT
            .iter()
            .copied()
            .filter(|byte| *byte != b'\r')
            .collect()
    }

    const FOREIGN: &[u8] =
        b"##\r\n## Some other bundle\r\n-----BEGIN CERTIFICATE-----\r\nAAAA\r\n-----END CERTIFICATE-----\r\n";

    #[test]
    fn embedded_bundle_is_the_vendor_bytes() {
        assert_eq!(LAUNCHER_CACERT.len(), 212_549);
        assert_eq!(cert_count(LAUNCHER_CACERT), 129);
        assert!(LAUNCHER_CACERT.starts_with(b"##\r\n## Bundle of CA Root Certificates\r\n"));
        assert!(LAUNCHER_CACERT.ends_with(b"-----END CERTIFICATE-----\r\n"));
        assert_eq!(to_crlf(LAUNCHER_CACERT), LAUNCHER_CACERT);
    }

    #[test]
    fn state_detection() {
        let missing = std::env::temp_dir().join("phantom-cert-state-missing/does-not-exist.pem");
        assert_eq!(launcher_bundle_state(&missing), LauncherBundleState::Missing);

        let pristine = temp_bundle("state-pristine", LAUNCHER_CACERT);
        assert_eq!(launcher_bundle_state(&pristine), LauncherBundleState::Pristine);

        let lf = temp_bundle("state-lf", &lf_variant());
        assert_eq!(launcher_bundle_state(&lf), LauncherBundleState::Damaged);

        let truncated = temp_bundle("state-truncated", &LAUNCHER_CACERT[..LAUNCHER_CACERT.len() - 7]);
        assert_eq!(launcher_bundle_state(&truncated), LauncherBundleState::Damaged);

        let foreign = temp_bundle("state-foreign", FOREIGN);
        assert_eq!(launcher_bundle_state(&foreign), LauncherBundleState::Foreign);

        let patched = temp_bundle("state-patched", LAUNCHER_CACERT);
        append_ca_to_bundle(&patched, TEST_CA).unwrap();
        assert_eq!(launcher_bundle_state(&patched), LauncherBundleState::Patched);
    }

    #[test]
    fn local_mode_appends_ca_and_keeps_vendor_prefix() {
        let path = temp_bundle("local", LAUNCHER_CACERT);
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();

        let patched = fs::read(&path).unwrap();
        assert!(patched.starts_with(LAUNCHER_CACERT));
        assert!(String::from_utf8_lossy(&patched).contains(CA_MARKER));
        assert_eq!(cert_count(&patched), 130);
        assert!(patched.ends_with(b"\n"));
        assert_eq!(launcher_bundle_state(&path), LauncherBundleState::Patched);

        // Idempotent: activating again must not duplicate the block.
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();
        assert_eq!(fs::read(&path).unwrap(), patched);
    }

    #[test]
    fn official_mode_restores_the_vendor_bytes_exactly() {
        let path = temp_bundle("official", LAUNCHER_CACERT);
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();
        ensure_launcher_cert(&path, None).unwrap();
        assert_eq!(fs::read(&path).unwrap(), LAUNCHER_CACERT);
    }

    #[test]
    fn damaged_line_endings_are_repaired_then_patched() {
        let path = temp_bundle("damaged-lf", &lf_variant());
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();

        let bytes = fs::read(&path).unwrap();
        assert!(bytes.starts_with(LAUNCHER_CACERT));
        assert!(String::from_utf8_lossy(&bytes).contains(CA_MARKER));

        ensure_launcher_cert(&path, None).unwrap();
        assert_eq!(fs::read(&path).unwrap(), LAUNCHER_CACERT);
    }

    #[test]
    fn truncated_bundle_is_rebuilt_before_patching() {
        let path = temp_bundle("damaged-truncated", &LAUNCHER_CACERT[..200_000]);
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();
        let bytes = fs::read(&path).unwrap();
        assert!(bytes.starts_with(LAUNCHER_CACERT));
        assert_eq!(cert_count(&bytes), 130);
    }

    #[test]
    fn legacy_lf_append_block_is_detected_and_stripped() {
        // Format written by older Phantom/Phantom builds: "\nGood SSL Ca\n..." after the bundle.
        let mut legacy = LAUNCHER_CACERT.to_vec();
        legacy.extend_from_slice(b"\nGood SSL Ca\n===============================\n");
        legacy.extend_from_slice(TEST_CA.as_bytes());
        let path = temp_bundle("legacy", &legacy);

        assert_eq!(launcher_bundle_state(&path), LauncherBundleState::Patched);
        ensure_launcher_cert(&path, None).unwrap();
        assert_eq!(fs::read(&path).unwrap(), LAUNCHER_CACERT);
    }

    #[test]
    fn foreign_bundles_keep_their_bytes() {
        let path = temp_bundle("foreign", FOREIGN);
        ensure_launcher_cert(&path, Some(TEST_CA)).unwrap();

        let patched = fs::read(&path).unwrap();
        assert!(patched.starts_with(FOREIGN));
        assert!(String::from_utf8_lossy(&patched).contains(CA_MARKER));

        ensure_launcher_cert(&path, None).unwrap();
        assert_eq!(fs::read(&path).unwrap(), FOREIGN);
    }
}
