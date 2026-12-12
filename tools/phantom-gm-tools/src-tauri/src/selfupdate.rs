//! GM Tools updates itself from the repository's latest GitHub Release.
//!
//! The commit a build comes from is embedded at compile time (GITHUB_SHA, set by GitHub Actions).
//! Local builds have none and never self-update. When the latest Release was built from another
//! commit, its Phantom-GM-Tools.exe is downloaded, swapped in for the running exe and started.

use serde::Serialize;
use std::fs;
use std::path::PathBuf;

const REPO: &str = crate::updater::REPO;
const ASSET: &str = "Phantom-GM-Tools.exe";

/// Commit this exe was built from, or None for a local build.
pub fn build_commit() -> Option<&'static str> {
    option_env!("GITHUB_SHA").filter(|s| !s.is_empty())
}

#[derive(Serialize, Clone)]
pub struct SelfUpdateInfo {
    pub current: Option<String>,
    pub latest: Option<String>,
    pub name: String,
    pub available: bool,
}

fn http() -> Result<reqwest::Client, String> {
    reqwest::Client::builder()
        .user_agent("PhantomGMTools-SelfUpdate")
        .timeout(std::time::Duration::from_secs(600))
        .connect_timeout(std::time::Duration::from_secs(20))
        .build()
        .map_err(|e| e.to_string())
}

async fn latest_release() -> Result<Option<(String, String, String)>, String> {
    let resp = http()?
        .get(format!("https://api.github.com/repos/{REPO}/releases/latest"))
        .header("Accept", "application/vnd.github+json")
        .send()
        .await
        .map_err(|e| format!("No se pudo consultar GitHub: {e}"))?;
    if resp.status().as_u16() == 404 {
        return Ok(None);
    }
    if !resp.status().is_success() {
        return Err(format!("GitHub respondió HTTP {}", resp.status().as_u16()));
    }
    let v: serde_json::Value = resp.json().await.map_err(|e| e.to_string())?;
    let commit = v["target_commitish"].as_str().unwrap_or_default().to_string();
    let name = v["name"].as_str().unwrap_or_default().to_string();
    let url = v["assets"]
        .as_array()
        .and_then(|a| a.iter().find(|x| x["name"].as_str() == Some(ASSET)))
        .and_then(|x| x["browser_download_url"].as_str())
        .unwrap_or_default()
        .to_string();
    if commit.is_empty() || url.is_empty() {
        return Ok(None);
    }
    Ok(Some((commit, name, url)))
}

pub async fn check() -> Result<SelfUpdateInfo, String> {
    let current = build_commit().map(str::to_string);
    let latest = latest_release().await?;
    let available = match (&current, &latest) {
        (Some(c), Some((l, _, _))) => !c.eq_ignore_ascii_case(l),
        _ => false,
    };
    Ok(SelfUpdateInfo {
        current,
        latest: latest.as_ref().map(|l| l.0.clone()),
        name: latest.map(|l| l.1).unwrap_or_default(),
        available,
    })
}

fn old_path(exe: &PathBuf) -> PathBuf {
    exe.with_extension("exe.old")
}

/// Removes the copy left by the previous self-update.
pub fn cleanup() {
    if let Ok(exe) = std::env::current_exe() {
        let _ = fs::remove_file(old_path(&exe));
    }
}

/// Downloads the latest exe, swaps it in and starts it. On success the caller should exit.
pub async fn apply() -> Result<(), String> {
    let Some((_, _, url)) = latest_release().await? else {
        return Err("No hay ninguna versión publicada.".to_string());
    };
    let exe = std::env::current_exe().map_err(|e| e.to_string())?;
    let new = exe.with_extension("exe.new");
    let resp = http()?.get(&url).send().await.map_err(|e| format!("No se pudo descargar GM Tools: {e}"))?;
    if !resp.status().is_success() {
        return Err(format!("No se pudo descargar GM Tools: HTTP {}", resp.status().as_u16()));
    }
    let bytes = resp.bytes().await.map_err(|e| e.to_string())?;
    // A Windows exe starts with "MZ"; anything else is an error page, not the program.
    if bytes.len() < 1_000_000 || &bytes[..2] != b"MZ" {
        return Err("La descarga de GM Tools no es válida.".to_string());
    }
    fs::write(&new, &bytes).map_err(|e| format!("No se pudo guardar la nueva versión: {e}"))?;

    // A running exe cannot be overwritten on Windows, but it can be renamed.
    let old = old_path(&exe);
    let _ = fs::remove_file(&old);
    fs::rename(&exe, &old).map_err(|e| format!("No se pudo reemplazar GM Tools: {e}"))?;
    if let Err(e) = fs::rename(&new, &exe) {
        let _ = fs::rename(&old, &exe);
        return Err(format!("No se pudo reemplazar GM Tools: {e}"));
    }
    std::process::Command::new(&exe)
        .spawn()
        .map_err(|e| format!("No se pudo abrir la nueva versión: {e}"))?;
    Ok(())
}
