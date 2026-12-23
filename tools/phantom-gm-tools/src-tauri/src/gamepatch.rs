//! Installs new versions of the PC game, so the official launcher is not needed.
//!
//! The game is published on its CDN as a manifest (every file split into chunks, each with its
//! xxHash64) plus bundles that hold the compressed chunks. An update hashes the installed files,
//! reuses every chunk the PC already has, downloads the rest, and builds the changed files in a
//! folder next to the game. Only when all of them are complete and verified are they swapped in;
//! the replaced files are kept until the swap ends, so a failure or a power cut can be undone.

use serde::{Deserialize, Serialize};
use serde_json::Value;
use std::collections::{HashMap, HashSet, VecDeque};
use std::fs::{self, File, OpenOptions};
use std::io::Read;
use std::os::windows::fs::FileExt;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicU64, Ordering};
use std::sync::{Arc, Mutex};
use std::time::Duration;
use twox_hash::XxHash64;

const SOURCE: &str = "https://raw.githubusercontent.com/jhon1466/Phantom/main/src/Phantom.Server";
const CDN_HOST: &str = "cloud.nikke-kr.com";
const CDN: &str = "https://cloud.nikke-kr.com/";
/// Every published manifest is wrapped with this key, which is the same for all of them.
const MANIFEST_KEY: &[u8; 16] = b"3.14159265358979";
const WORK_DIR: &str = ".phantom-update";
const DIRECTORY: u64 = 16;
const DOWNLOADS: usize = 6;
const PLUGINS: &str = r"NIKKE\game\nikke_Data\Plugins\x86_64\";

type Version = (u32, u32, u32);

// ---- progress shown by the Play button ----

#[derive(Debug, Clone, Default, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Progress {
    pub version: String,
    /// "check", "download" or "install".
    pub stage: String,
    pub done: u64,
    pub total: u64,
}

static PROGRESS: Mutex<Option<Progress>> = Mutex::new(None);
static BUSY: AtomicBool = AtomicBool::new(false);

pub fn progress() -> Option<Progress> {
    PROGRESS.lock().ok().and_then(|p| p.clone())
}

fn report(version: &str, stage: &str, done: u64, total: u64) {
    if let Ok(mut p) = PROGRESS.lock() {
        *p = Some(Progress { version: version.into(), stage: stage.into(), done, total });
    }
}

struct ClearProgress;
impl Drop for ClearProgress {
    fn drop(&mut self) {
        if let Ok(mut p) = PROGRESS.lock() {
            *p = None;
        }
    }
}

// ---- published version ----

#[derive(Debug, Clone)]
struct Published {
    version: Version,
    build: u64,
    root: String,
    manifest_url: String,
    manifest_md5: String,
    key: [u8; 16],
}

fn parse_version(text: &str) -> Option<Version> {
    let tail = text.rsplit('_').next()?;
    let mut parts = tail.split('.').map(|p| p.parse::<u32>().ok());
    let v = (parts.next()??, parts.next()??, parts.next()??);
    parts.next().is_none().then_some(v)
}

fn show(v: Version) -> String {
    format!("{}.{}.{}", v.0, v.1, v.2)
}

fn hex16(text: &str) -> Option<[u8; 16]> {
    let mut out = [0u8; 16];
    if text.len() != 32 || !text.is_ascii() {
        return None;
    }
    for (i, b) in out.iter_mut().enumerate() {
        *b = u8::from_str_radix(&text[i * 2..i * 2 + 2], 16).ok()?;
    }
    Some(out)
}

const BAD_FORMAT: &str = "El parche del juego usa un formato que esta versión de GM Tools no conoce. Actualiza GM Tools.";

fn parse_published(json: &Value) -> Result<Published, String> {
    let info = &json["version_info"];
    let list = |field: &str| -> Option<Vec<Value>> { serde_json::from_str(info[field].as_str()?).ok() };
    let game = |v: &Value| v["repository_type"] == "Game";
    let parse = || -> Option<Published> {
        let repo = list("cos_repo_files")?.into_iter().find(game)?;
        let access = list("cos_access_info")?.into_iter().find(game)?;
        if repo["manifest_version"] != 3
            || repo["chunk_encrypt_flag"] != 0
            || access["manifest_encrytion_algorithm_id"] != 6
        {
            return None;
        }
        let file = repo["manifest_files"].as_array()?.first()?;
        let root = repo["cdn_root"].as_str()?.trim_end_matches('/').to_string();
        let path = file["file_url"].as_str()?;
        (root.starts_with(CDN) && path.starts_with('/')).then_some(())?;
        Some(Published {
            version: parse_version(info["version_name"].as_str()?)?,
            build: info["build_id"].as_u64().or_else(|| info["build_id"].as_str()?.parse().ok())?,
            manifest_url: format!("{root}{path}"),
            manifest_md5: file["manifest_md5"].as_str()?.to_lowercase(),
            key: hex16(access["manifest_encrytion_key"].as_str()?)?,
            root,
        })
    };
    parse().ok_or_else(|| BAD_FORMAT.to_string())
}

// ---- manifest ----

#[derive(Debug, Clone, Copy)]
struct Chunk {
    size: u32,
    zsize: u32,
    hash: u64,
    method: u64,
    zhash: u64,
}

#[derive(Debug)]
struct Bundle {
    zsize: u32,
    hash: u64,
    chunks: Vec<Chunk>,
}

#[derive(Debug)]
struct Entry {
    path: String,
    size: u64,
    md5: Vec<u8>,
    dir: bool,
    chunks: Vec<Chunk>,
}

#[derive(Debug)]
struct Manifest {
    bundles: Vec<Bundle>,
    files: Vec<Entry>,
}

enum Field<'a> {
    Num(u64),
    Bytes(&'a [u8]),
}

impl Field<'_> {
    fn num(&self) -> u64 {
        match self {
            Field::Num(n) => *n,
            Field::Bytes(_) => 0,
        }
    }
}

fn varint(b: &[u8], i: &mut usize) -> Option<u64> {
    let mut out = 0u64;
    for shift in (0..70).step_by(7) {
        let c = *b.get(*i)?;
        *i += 1;
        if shift < 64 {
            out |= u64::from(c & 127) << shift;
        }
        if c < 128 {
            return Some(out);
        }
    }
    None
}

fn fields(b: &[u8]) -> Option<Vec<(u64, Field<'_>)>> {
    let mut i = 0;
    let mut out = Vec::new();
    while i < b.len() {
        let tag = varint(b, &mut i)?;
        let value = match tag & 7 {
            0 => Field::Num(varint(b, &mut i)?),
            1 => {
                let v = b.get(i..i.checked_add(8)?)?;
                i += 8;
                Field::Num(u64::from_le_bytes(v.try_into().ok()?))
            }
            2 => {
                let n = usize::try_from(varint(b, &mut i)?).ok()?;
                let v = b.get(i..i.checked_add(n)?)?;
                i += n;
                Field::Bytes(v)
            }
            5 => {
                let v = b.get(i..i.checked_add(4)?)?;
                i += 4;
                Field::Num(u64::from(u32::from_le_bytes(v.try_into().ok()?)))
            }
            _ => return None,
        };
        out.push((tag >> 3, value));
    }
    Some(out)
}

fn parse_chunk(b: &[u8]) -> Option<Chunk> {
    let mut c = Chunk { size: 0, zsize: 0, hash: 0, method: 0, zhash: 0 };
    for (n, v) in fields(b)? {
        match n {
            1 => c.size = u32::try_from(v.num()).ok()?,
            2 => c.zsize = u32::try_from(v.num()).ok()?,
            3 => c.hash = v.num(),
            4 => c.method = v.num(),
            5 => c.zhash = v.num(),
            _ => {}
        }
    }
    Some(c)
}

fn tea_decrypt(block: u64, key: &[u32; 4]) -> u64 {
    const DELTA: u32 = 0x9e37_79b9;
    let (mut y, mut z) = ((block >> 32) as u32, block as u32);
    let mut sum = DELTA.wrapping_mul(16);
    for _ in 0..16 {
        z = z.wrapping_sub((y << 4).wrapping_add(key[2]) ^ y.wrapping_add(sum) ^ (y >> 5).wrapping_add(key[3]));
        y = y.wrapping_sub((z << 4).wrapping_add(key[0]) ^ z.wrapping_add(sum) ^ (z >> 5).wrapping_add(key[1]));
        sum = sum.wrapping_sub(DELTA);
    }
    (u64::from(y) << 32) | u64::from(z)
}

/// Removes the outer wrapping: chained TEA, random padding in front and seven zero bytes behind.
fn unwrap_manifest(data: &[u8]) -> Option<Vec<u8>> {
    if data.len() < 16 || data.len() % 8 != 0 {
        return None;
    }
    let word = |i: usize| u32::from_be_bytes(MANIFEST_KEY[i * 4..i * 4 + 4].try_into().unwrap());
    let key = [word(0), word(1), word(2), word(3)];
    let mut out = Vec::with_capacity(data.len());
    let (mut state, mut previous) = (0u64, 0u64);
    for block in data.chunks_exact(8) {
        let c = u64::from_be_bytes(block.try_into().ok()?);
        state = tea_decrypt(state ^ c, &key);
        out.extend_from_slice(&(state ^ previous).to_be_bytes());
        previous = c;
    }
    let start = 3 + usize::from(out[0] & 7);
    let end = out.len() - 7;
    (start <= end && out[end..].iter().all(|&b| b == 0)).then(|| out[start..end].to_vec())
}

fn aes_cbc_decrypt(data: &[u8], key: &[u8; 16]) -> Option<Vec<u8>> {
    use aes::cipher::{generic_array::GenericArray, BlockDecrypt, KeyInit};
    if data.is_empty() || data.len() % 16 != 0 {
        return None;
    }
    let cipher = aes::Aes128::new(GenericArray::from_slice(key));
    let mut out = Vec::with_capacity(data.len());
    let mut previous = [0u8; 16];
    for block in data.chunks_exact(16) {
        let mut b = GenericArray::clone_from_slice(block);
        cipher.decrypt_block(&mut b);
        out.extend(b.iter().zip(previous).map(|(a, p)| a ^ p));
        previous.copy_from_slice(block);
    }
    let pad = usize::from(*out.last()?);
    if pad == 0 || pad > 16 {
        return None;
    }
    out.truncate(out.len() - pad);
    Some(out)
}

/// A manifest path is only used if it stays inside the game folder.
fn safe_path(path: &str) -> bool {
    (path == "NIKKE" || path.starts_with("NIKKE\\"))
        && !path.contains([':', '/', '\0'])
        && path.split('\\').all(|p| !p.is_empty() && p != "." && p != ".." && p != WORK_DIR)
}

fn parse_manifest(data: &[u8], key: &[u8; 16]) -> Result<Manifest, String> {
    let parse = || -> Option<Manifest> {
        let plain = unwrap_manifest(data)?;
        let (mut size, mut method, mut version, mut body) = (0, 0, 0, &[][..]);
        for (n, v) in fields(&plain)? {
            match (n, v) {
                (1, Field::Bytes(h)) => {
                    for (n, v) in fields(h)? {
                        match n {
                            1 => version = v.num(),
                            2 => size = v.num(),
                            4 => method = v.num(),
                            _ => {}
                        }
                    }
                }
                (2, Field::Bytes(b)) => body = b,
                _ => {}
            }
        }
        if version != 3 || method != 3 || size > 256 << 20 {
            return None;
        }
        let body = zstd::bulk::decompress(body, size as usize).ok()?;
        let (mut bundles, mut files, mut paths) = (Vec::new(), Vec::new(), Vec::new());
        for (n, v) in fields(&body)? {
            let Field::Bytes(b) = v else { continue };
            match n {
                12 => {
                    for (n, v) in fields(&aes_cbc_decrypt(b, key)?)? {
                        if let (1, Field::Bytes(p)) = (n, v) {
                            paths.push(String::from_utf8(p.to_vec()).ok()?);
                        }
                    }
                }
                14 => {
                    let mut bundle = Bundle { zsize: 0, hash: 0, chunks: Vec::new() };
                    for (n, v) in fields(b)? {
                        match (n, &v) {
                            (4, Field::Bytes(c)) => bundle.chunks.push(parse_chunk(c)?),
                            (2, _) => bundle.zsize = u32::try_from(v.num()).ok()?,
                            (3, _) => bundle.hash = v.num(),
                            _ => {}
                        }
                    }
                    bundles.push(bundle);
                }
                15 => {
                    let mut file = Entry { path: String::new(), size: 0, md5: Vec::new(), dir: false, chunks: Vec::new() };
                    for (n, v) in fields(b)? {
                        match (n, &v) {
                            (1, _) => file.size = v.num(),
                            (2, Field::Bytes(m)) => file.md5 = m.to_vec(),
                            (3, _) => file.dir = v.num() & DIRECTORY != 0,
                            (5, Field::Bytes(c)) => file.chunks.push(parse_chunk(c)?),
                            _ => {}
                        }
                    }
                    files.push(file);
                }
                _ => {}
            }
        }
        if files.is_empty() || files.len() != paths.len() {
            return None;
        }
        for (file, path) in files.iter_mut().zip(paths) {
            let total: u64 = file.chunks.iter().map(|c| u64::from(c.size)).sum();
            if !safe_path(&path) || total != file.size {
                return None;
            }
            file.path = path;
        }
        Some(Manifest { bundles, files })
    };
    parse().ok_or_else(|| BAD_FORMAT.to_string())
}

// ---- what is installed ----

/// Version of the installed game ("154.8.6"), from the NKVersion object in resources.assets.
pub fn installed_version(game_root: &Path) -> Option<Version> {
    let file = game_root.join(r"NIKKE\game\nikke_Data\resources.assets");
    let mut file = File::open(file).ok()?;
    let name = b"\x09\0\0\0NKVersion\0\0\0";
    let need = name.len() + 16;
    let mut buffer = vec![0u8; 4 << 20];
    let mut kept = 0;
    loop {
        let read = file.read(&mut buffer[kept..]).ok()?;
        if read == 0 {
            return None;
        }
        let length = kept + read;
        let data = &buffer[..length];
        for at in 0..length.saturating_sub(need - 1) {
            if data[at] == 9 && data[at..].starts_with(name) {
                let int = |i: usize| {
                    let p = at + name.len() + i * 4;
                    u32::from_le_bytes(data[p..p + 4].try_into().unwrap())
                };
                let v = (int(0), int(1), int(2));
                if (1..10_000).contains(&v.0) && v.1 < 1000 && (1..10_000_000).contains(&int(3)) {
                    return Some(v);
                }
            }
        }
        kept = length.min(need - 1);
        buffer.copy_within(length - kept..length, 0);
    }
}

/// Last version checked or installed on this PC. Its manifest (kept next to it) says where the
/// chunks of the installed files are, so the next update downloads much less.
#[derive(Debug, Serialize, Deserialize)]
struct Record {
    game_root: String,
    version: Version,
    build: u64,
    manifest_md5: String,
    key: [u8; 16],
}

fn load_record(data: &Path) -> Option<Record> {
    serde_json::from_slice(&fs::read(data.join("game.json")).ok()?).ok()
}

fn save_record(data: &Path, root: &Path, p: &Published, manifest: &[u8]) -> Result<(), String> {
    let record = Record {
        game_root: root.to_string_lossy().into_owned(),
        version: p.version,
        build: p.build,
        manifest_md5: p.manifest_md5.clone(),
        key: p.key,
    };
    let write = || -> std::io::Result<()> {
        fs::create_dir_all(data)?;
        fs::write(data.join("game.manifest"), manifest)?;
        fs::write(data.join("game.json"), serde_json::to_vec_pretty(&record)?)
    };
    write().map_err(|e| format!("No se pudo guardar la versión instalada: {e}"))
}

// ---- helpers ----

fn hash(b: &[u8]) -> u64 {
    XxHash64::oneshot(0, b)
}

fn read_at(file: &File, offset: u64, size: u32) -> Option<Vec<u8>> {
    let mut out = vec![0u8; size as usize];
    let mut done = 0;
    while done < out.len() {
        match file.seek_read(&mut out[done..], offset + done as u64) {
            Ok(0) | Err(_) => return None,
            Ok(n) => done += n,
        }
    }
    Some(out)
}

fn write_at(file: &File, mut data: &[u8], mut offset: u64) -> std::io::Result<()> {
    while !data.is_empty() {
        let n = file.seek_write(data, offset)?;
        data = &data[n..];
        offset += n as u64;
    }
    Ok(())
}

fn free_space(path: &Path) -> Option<u64> {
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
    (ok != 0).then_some(free)
}

fn disk_error(e: impl std::fmt::Display) -> String {
    format!("No se pudo escribir la actualización en el disco: {e}")
}

// ---- swapping the finished files in ----

#[derive(Debug, Serialize, Deserialize)]
struct Journal {
    /// Files that are replaced, added or removed.
    paths: Vec<String>,
}

/// Puts the previous files back if an earlier swap did not finish.
fn undo_swap(root: &Path) -> Result<(), String> {
    let work = root.join("NIKKE").join(WORK_DIR);
    let journal = work.join("swap.json");
    let Ok(text) = fs::read(&journal) else { return Ok(()) };
    let fail = |e: std::io::Error| {
        format!("No se pudieron devolver los archivos anteriores del juego (ciérralo e inténtalo de nuevo): {e}")
    };
    if let Ok(j) = serde_json::from_slice::<Journal>(&text) {
        for path in j.paths.iter().filter(|p| safe_path(p)) {
            let (target, old, new) = (root.join(path), work.join("old").join(path), work.join("new").join(path));
            if old.exists() {
                if target.exists() {
                    fs::remove_file(&target).map_err(fail)?;
                }
                fs::rename(&old, &target).map_err(fail)?;
            } else if target.exists() && !new.exists() && work.join("added").join(path).exists() {
                fs::remove_file(&target).map_err(fail)?;
            }
        }
    }
    fs::remove_file(&journal).map_err(fail)
}

fn swap_in(root: &Path, changed: &[String], removed: &[String]) -> Result<(), String> {
    let work = root.join("NIKKE").join(WORK_DIR);
    let parent = |p: &Path| fs::create_dir_all(p.parent().unwrap_or(root));
    let run = || -> std::io::Result<()> {
        for path in changed.iter().chain(removed) {
            // Marks the files that did not exist, so undoing the swap deletes them again.
            if !root.join(path).exists() {
                let mark = work.join("added").join(path);
                parent(&mark)?;
                fs::write(mark, b"")?;
            }
        }
        let journal = Journal { paths: changed.iter().chain(removed).cloned().collect() };
        let file = File::create(work.join("swap.json"))?;
        serde_json::to_writer(&file, &journal)?;
        file.sync_all()?;
        for path in changed.iter().chain(removed) {
            let (target, old) = (root.join(path), work.join("old").join(path));
            if target.exists() {
                parent(&old)?;
                fs::rename(&target, &old)?;
            }
        }
        for path in changed {
            let target = root.join(path);
            parent(&target)?;
            fs::rename(work.join("new").join(path), &target)?;
        }
        Ok(())
    };
    if let Err(e) = run() {
        undo_swap(root)?;
        return Err(format!(
            "No se pudieron cambiar los archivos del juego; se dejó la versión anterior. Cierra el juego y su launcher e inténtalo de nuevo: {e}"
        ));
    }
    fs::remove_file(work.join("swap.json")).map_err(disk_error)?;
    let _ = fs::remove_dir_all(&work);
    Ok(())
}

// ---- update ----

struct Need {
    chunk: Chunk,
    /// Where it goes: index of the staged file and offset.
    to: Vec<(usize, u64)>,
}

struct Plan {
    changed: Vec<String>,
    removed: Vec<String>,
    staged: Vec<File>,
    /// Bundle address, and the chunks to take from it with their offset inside the bundle.
    jobs: VecDeque<(String, Vec<(u64, Need)>)>,
    download: u64,
}

/// Phantom changes sodium.dll and the game's certificate on purpose: those differences are not an
/// outdated game. `None` when the file is not one of them.
fn original_of(root: &Path, path: &str) -> Option<PathBuf> {
    match path.strip_prefix(PLUGINS)? {
        "sodium.dll" => Some(root.join(PLUGINS).join("sodium.dll.bak")),
        "intl_cacert.pem" | "cacert.pem" => Some(PathBuf::new()),
        _ => None,
    }
}

fn plan(root: &Path, p: &Published, manifest: &Manifest, old: Option<&Manifest>) -> Result<Plan, String> {
    let version = show(p.version);
    let total: u64 = manifest.files.iter().map(|f| f.size).sum();
    let mut checked = 0;
    let mut local: HashMap<u64, Vec<(PathBuf, u64)>> = HashMap::new();
    let mut outdated: Vec<&Entry> = Vec::new();
    let mut patched: Vec<&Entry> = Vec::new();
    for entry in manifest.files.iter().filter(|f| !f.dir) {
        let path = root.join(&entry.path);
        let mut good = false;
        if let Ok(file) = File::open(&path) {
            good = file.metadata().map(|m| m.len() == entry.size).unwrap_or(false);
            let mut offset = 0;
            for c in &entry.chunks {
                if read_at(&file, offset, c.size).is_some_and(|b| hash(&b) == c.hash) {
                    local.entry(c.hash).or_default().push((path.clone(), offset));
                } else {
                    good = false;
                }
                offset += u64::from(c.size);
            }
        }
        if !good {
            match original_of(root, &entry.path) {
                Some(original) if path.exists() => {
                    let same = |md5: &[u8]| md5 == entry.md5.as_slice();
                    let backup = fs::read(&original).map(|b| same(&md5::compute(b).0)).unwrap_or(false);
                    let unchanged = old
                        .and_then(|m| m.files.iter().find(|f| f.path == entry.path))
                        .is_some_and(|f| same(&f.md5));
                    if !backup && !unchanged {
                        patched.push(entry);
                    }
                }
                _ => outdated.push(entry),
            }
        }
        checked += entry.size;
        report(&version, "check", checked, total);
    }
    // Without the previous manifest there is no telling whether these two changed; they go along
    // with the rest of an update but are never a reason for one.
    if old.is_some() || !outdated.is_empty() {
        outdated.append(&mut patched);
    }

    let mut removed = Vec::new();
    if let Some(old) = old {
        for entry in old.files.iter().filter(|f| !f.dir) {
            let mut offset = 0;
            for c in &entry.chunks {
                local.entry(c.hash).or_default().push((root.join(&entry.path), offset));
                offset += u64::from(c.size);
            }
        }
        let current: HashSet<String> = manifest.files.iter().map(|f| f.path.to_lowercase()).collect();
        removed = old
            .files
            .iter()
            .filter(|f| !f.dir && !current.contains(&f.path.to_lowercase()) && root.join(&f.path).is_file())
            .map(|f| f.path.clone())
            .collect();
    }

    let mut result = Plan {
        changed: outdated.iter().map(|f| f.path.clone()).collect(),
        removed,
        staged: Vec::new(),
        jobs: VecDeque::new(),
        download: 0,
    };
    if result.changed.is_empty() && result.removed.is_empty() {
        return Ok(result);
    }

    // The folder is only kept to carry on with the same version.
    let work = root.join("NIKKE").join(WORK_DIR);
    let tag = work.join("version");
    if fs::read_to_string(&tag).ok().as_deref() != Some(p.manifest_md5.as_str()) {
        if work.exists() {
            fs::remove_dir_all(&work).map_err(disk_error)?;
        }
        fs::create_dir_all(&work).map_err(disk_error)?;
        fs::write(&tag, &p.manifest_md5).map_err(disk_error)?;
    }
    let new = work.join("new");
    let staged_size = |f: &Entry| new.join(&f.path).metadata().map(|m| m.len()).unwrap_or(0);
    let space: u64 = outdated.iter().map(|f| f.size.saturating_sub(staged_size(f))).sum::<u64>() + (200 << 20);
    if free_space(&work).is_some_and(|free| free < space) {
        return Err(format!("Falta espacio en el disco del juego: se necesitan {} MB libres para actualizar.", space >> 20));
    }

    let mut needs: HashMap<u64, Need> = HashMap::new();
    for (index, entry) in outdated.iter().enumerate() {
        let path = new.join(&entry.path);
        fs::create_dir_all(path.parent().unwrap_or(&new)).map_err(disk_error)?;
        let kept = path.is_file();
        let file = OpenOptions::new().read(true).write(true).create(true).truncate(false).open(&path).map_err(disk_error)?;
        file.set_len(entry.size).map_err(disk_error)?;
        let mut offset = 0;
        for c in &entry.chunks {
            if !(kept && read_at(&file, offset, c.size).is_some_and(|b| hash(&b) == c.hash)) {
                needs.entry(c.hash).or_insert(Need { chunk: *c, to: Vec::new() }).to.push((index, offset));
            }
            offset += u64::from(c.size);
        }
        result.staged.push(file);
    }

    // Chunks this PC already has somewhere in the game.
    let mut open: HashMap<PathBuf, Option<File>> = HashMap::new();
    let mut failed = None;
    needs.retain(|h, need| {
        for (path, offset) in local.get(h).into_iter().flatten() {
            let file = open.entry(path.clone()).or_insert_with(|| File::open(path).ok());
            let Some(data) = file.as_ref().and_then(|f| read_at(f, *offset, need.chunk.size)) else { continue };
            if hash(&data) == *h {
                for (index, at) in &need.to {
                    if let Err(e) = write_at(&result.staged[*index], &data, *at) {
                        failed = Some(e);
                    }
                }
                return false;
            }
        }
        true
    });
    if let Some(e) = failed {
        return Err(disk_error(e));
    }

    for bundle in &manifest.bundles {
        let mut offset = 0;
        let mut take = Vec::new();
        for c in &bundle.chunks {
            if let Some(mut need) = needs.remove(&c.hash) {
                need.chunk = *c;
                take.push((offset, need));
            }
            offset += u64::from(c.zsize);
        }
        if let (Some(first), Some(last)) = (take.first(), take.last()) {
            result.download += last.0 + u64::from(last.1.chunk.zsize) - first.0;
            let name = format!("{:016x}", bundle.hash);
            let url = format!("{}/bundles/{}/{name}{:08x}.bundle", p.root, &name[..2], bundle.zsize);
            result.jobs.push_back((url, take));
        }
    }
    if !needs.is_empty() {
        return Err(BAD_FORMAT.to_string());
    }
    Ok(result)
}

async fn fetch_range(http: &reqwest::Client, url: &str, from: u64, size: u64, done: &AtomicU64, total: u64, version: &str) -> Result<Vec<u8>, String> {
    let mut resp = http
        .get(url)
        .header("Range", format!("bytes={from}-{}", from + size - 1))
        .send()
        .await
        .map_err(|e| e.to_string())?;
    let skip = match resp.status().as_u16() {
        206 => 0,
        200 => from as usize,
        code => return Err(format!("HTTP {code}")),
    };
    let mut data = Vec::with_capacity(size as usize);
    let mut counted = 0u64;
    let result = loop {
        match resp.chunk().await {
            Ok(Some(part)) => {
                data.extend_from_slice(&part);
                let n = (data.len().saturating_sub(skip) as u64).min(size);
                done.fetch_add(n - counted, Ordering::Relaxed);
                counted = n;
                report(version, "download", done.load(Ordering::Relaxed), total);
            }
            Ok(None) => break data.get(skip..skip + size as usize).map(<[u8]>::to_vec).ok_or("descarga incompleta".to_string()),
            Err(e) => break Err(e.to_string()),
        }
    };
    if result.is_err() {
        done.fetch_sub(counted, Ordering::Relaxed);
    }
    result
}

fn store(data: &[u8], from: u64, take: &[(u64, Need)], staged: &[File]) -> Result<(), String> {
    for (offset, need) in take {
        let c = need.chunk;
        let at = (offset - from) as usize;
        let packed = &data[at..at + c.zsize as usize];
        let plain = match c.method {
            0 => packed.to_vec(),
            3 => zstd::bulk::decompress(packed, c.size as usize).map_err(|_| "datos dañados".to_string())?,
            _ => return Err(BAD_FORMAT.to_string()),
        };
        if plain.len() != c.size as usize || hash(&plain) != c.hash || (c.method != 0 && hash(packed) != c.zhash) {
            return Err("datos dañados".to_string());
        }
        for (index, to) in &need.to {
            write_at(&staged[*index], &plain, *to).map_err(disk_error)?;
        }
    }
    Ok(())
}

async fn download(http: &reqwest::Client, version: &str, plan: &mut Plan) -> Result<(), String> {
    let total = plan.download;
    report(version, "download", 0, total);
    let jobs = Arc::new(Mutex::new(std::mem::take(&mut plan.jobs)));
    let staged = Arc::new(std::mem::take(&mut plan.staged));
    let done = Arc::new(AtomicU64::new(0));
    let mut workers = Vec::new();
    for _ in 0..DOWNLOADS {
        let (jobs, staged, done, http, version) = (jobs.clone(), staged.clone(), done.clone(), http.clone(), version.to_string());
        workers.push(tauri::async_runtime::spawn(async move {
            loop {
                let Some((url, take)) = jobs.lock().ok().and_then(|mut j| j.pop_front()) else { return Ok(()) };
                let from = take[0].0;
                let last = &take[take.len() - 1];
                let size = last.0 + u64::from(last.1.chunk.zsize) - from;
                let mut error = String::new();
                for attempt in 0..5u64 {
                    if attempt > 0 {
                        tokio::time::sleep(Duration::from_secs(attempt * 2)).await;
                    }
                    match fetch_range(&http, &url, from, size, &done, total, &version).await {
                        Ok(data) => match store(&data, from, &take, &staged) {
                            Ok(()) => {
                                error.clear();
                                break;
                            }
                            Err(e) => {
                                done.fetch_sub(size, Ordering::Relaxed);
                                error = e;
                            }
                        },
                        Err(e) => error = e,
                    }
                }
                if !error.is_empty() {
                    // The other workers finish what they have and stop.
                    if let Ok(mut j) = jobs.lock() {
                        j.clear();
                    }
                    return Err(error);
                }
            }
        }));
    }
    let mut result = Ok(());
    for worker in workers {
        let outcome = worker.await.map_err(|e| e.to_string()).and_then(|r| r);
        if result.is_ok() {
            result = outcome;
        }
    }
    result.map_err(|e| {
        format!("Se cortó la descarga de la actualización del juego; pulsa Jugar para seguir por donde iba: {e}")
    })
}

fn verify(root: &Path, version: &str, manifest: &Manifest, changed: &[String]) -> Result<(), String> {
    let new = root.join("NIKKE").join(WORK_DIR).join("new");
    let files: Vec<&Entry> = manifest.files.iter().filter(|f| changed.contains(&f.path)).collect();
    let total = files.iter().map(|f| f.size).sum();
    let mut done = 0;
    for entry in files {
        let mut file = File::open(new.join(&entry.path)).map_err(disk_error)?;
        let mut sum = md5::Context::new();
        std::io::copy(&mut file, &mut sum).map_err(disk_error)?;
        if entry.size > 0 && sum.compute().0 != entry.md5.as_slice() {
            return Err(format!("Un archivo de la actualización no coincide; pulsa Jugar para repetirlo: {}", entry.path));
        }
        done += entry.size;
        report(version, "install", done, total);
    }
    Ok(())
}

async fn blocking<T: Send + 'static>(f: impl FnOnce() -> Result<T, String> + Send + 'static) -> Result<T, String> {
    tauri::async_runtime::spawn_blocking(f).await.map_err(|e| e.to_string())?
}

/// Brings the game in `root` to `published`. Returns whether anything changed.
async fn install(root: PathBuf, data: PathBuf, published: Published, bytes: Vec<u8>, http: reqwest::Client) -> Result<bool, String> {
    let version = show(published.version);
    let (r, d, p, b) = (root.clone(), data.clone(), published.clone(), bytes.clone());
    let (manifest, mut plan) = blocking(move || {
        let manifest = parse_manifest(&b, &p.key)?;
        let old = load_record(&d)
            .and_then(|rec| parse_manifest(&fs::read(d.join("game.manifest")).ok()?, &rec.key).ok());
        let plan = plan(&r, &p, &manifest, old.as_ref())?;
        Ok((manifest, plan))
    })
    .await?;
    let changed = !plan.changed.is_empty() || !plan.removed.is_empty();
    if changed {
        download(&http, &version, &mut plan).await?;
        let r = root.clone();
        blocking(move || {
            plan.staged.clear();
            verify(&r, &version, &manifest, &plan.changed)?;
            if !crate::activator::pids_of("nikke.exe").is_empty() {
                return Err("Cierra NIKKE para instalar la actualización del juego.".to_string());
            }
            swap_in(&r, &plan.changed, &plan.removed)?;
            for dir in manifest.files.iter().filter(|f| f.dir) {
                let _ = fs::create_dir_all(r.join(&dir.path));
            }
            Ok(())
        })
        .await?;
    }
    save_record(&data, &root, &published, &bytes)?;
    Ok(changed)
}

// ---- entry point ----

/// The offline mode points the game's CDN at this PC in the hosts file, so its real address is
/// asked to a public DNS server.
async fn cdn_client() -> Result<reqwest::Client, String> {
    let mut builder = reqwest::Client::builder()
        .user_agent("PhantomGMTools")
        .connect_timeout(Duration::from_secs(15))
        .read_timeout(Duration::from_secs(30));
    if crate::activator::hosts_redirects(CDN_HOST) {
        let dns = reqwest::Client::builder().timeout(Duration::from_secs(8)).build().map_err(|e| e.to_string())?;
        for server in ["https://1.1.1.1/dns-query", "https://8.8.8.8/resolve"] {
            let ask = dns.get(format!("{server}?name={CDN_HOST}&type=A")).header("Accept", "application/dns-json");
            let Ok(resp) = ask.send().await else { continue };
            let Ok(text) = resp.text().await else { continue };
            let json: Value = serde_json::from_str(&text).unwrap_or_default();
            let found: Vec<_> = json["Answer"]
                .as_array()
                .into_iter()
                .flatten()
                .filter_map(|a| a["data"].as_str()?.parse::<std::net::Ipv4Addr>().ok())
                .map(|ip| std::net::SocketAddr::from((ip, 443)))
                .collect();
            if !found.is_empty() {
                builder = builder.resolve_to_addrs(CDN_HOST, &found);
                break;
            }
        }
    }
    builder.build().map_err(|e| e.to_string())
}

/// Published version, or None without internet or while the server data for it is not out yet.
async fn published() -> Option<Result<Published, String>> {
    let http = reqwest::Client::builder().timeout(Duration::from_secs(8)).build().ok()?;
    let get = |name: &'static str| {
        let request = http.get(format!("{SOURCE}/{name}"));
        async move {
            let text = request.send().await.ok()?.error_for_status().ok()?.text().await.ok()?;
            serde_json::from_str::<Value>(text.trim_start_matches('\u{feff}')).ok()
        }
    };
    let config = get("gameconfig.json").await?;
    let info = get("gameversion.json").await?;
    let version = parse_version(info["version_info"]["version_name"].as_str()?)?;
    (parse_version(config["TargetVersion"].as_str()?)? == version).then(|| parse_published(&info))
}

/// Installs the new version of the game if there is one. Returns it when something was installed.
pub async fn update_if_needed(game_root: &str) -> Result<Option<String>, String> {
    let root = PathBuf::from(game_root.trim());
    if !crate::launcher::game_exe(game_root).is_file() && !root.join("NIKKE").join(WORK_DIR).join("swap.json").is_file() {
        return Ok(None);
    }
    let _busy = Busy::take()?;
    let _clear = ClearProgress;
    undo_swap(&root)?;
    let Some(installed) = installed_version(&root) else { return Ok(None) };
    let Some(published) = published().await else { return Ok(None) };
    let data = crate::launcher::data_dir();
    let record = load_record(&data).filter(|r| r.version == installed && Path::new(&r.game_root) == root);
    let published = match published {
        Ok(p) => p,
        Err(e) => return Err(e),
    };
    if published.version < installed {
        return Ok(None);
    }
    if let Some(r) = record {
        if r.version == published.version && (r.manifest_md5 == published.manifest_md5 || published.build <= r.build) {
            return Ok(None);
        }
    }
    let version = show(published.version);
    report(&version, "check", 0, 0);
    let http = cdn_client().await?;
    let fetched = async {
        let resp = http.get(&published.manifest_url).send().await.map_err(|e| e.to_string())?;
        let bytes = resp.error_for_status().map_err(|e| e.to_string())?.bytes().await.map_err(|e| e.to_string())?;
        if format!("{:x}", md5::compute(&bytes)) != published.manifest_md5 {
            return Err("datos dañados".to_string());
        }
        Ok::<_, String>(bytes.to_vec())
    };
    let same_version = published.version == installed;
    let bytes = match fetched.await {
        Ok(b) => b,
        // The installed game still works: try again the next time.
        Err(_) if same_version => return Ok(None),
        Err(e) => return Err(format!("Hay una versión nueva del juego ({version}), pero no se pudo descargar: {e}")),
    };
    Ok(install(root, data, published, bytes, http).await?.then_some(version))
}

/// Keeps a second update from starting while one runs.
struct Busy;
impl Busy {
    fn take() -> Result<Self, String> {
        if BUSY.swap(true, Ordering::SeqCst) {
            return Err("El juego ya se está actualizando.".to_string());
        }
        Ok(Busy)
    }
}
impl Drop for Busy {
    fn drop(&mut self) {
        BUSY.store(false, Ordering::SeqCst);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_versions() {
        assert_eq!(parse_version("NIKKE.PC_Offcial_GL_154.8.6"), Some((154, 8, 6)));
        assert_eq!(parse_version("154.8"), None);
        assert!((154, 8, 10) > (154, 8, 6));
    }

    #[test]
    fn reads_the_published_version() {
        let text = include_str!("../../../../src/Phantom.Server/gameversion.json");
        let p = parse_published(&serde_json::from_str(text.trim_start_matches('\u{feff}')).unwrap()).unwrap();
        assert!(p.version >= (154, 8, 6) && p.build > 0 && p.manifest_url.starts_with(CDN));
    }

    #[test]
    fn rejects_paths_outside_the_game() {
        assert!(safe_path(r"NIKKE\game\nikke.exe"));
        for bad in [r"NIKKE\..\x", r"C:\x", r"\\x\y", "NIKKE/../x", r"Windows\x", r"NIKKE\\x", ""] {
            assert!(!safe_path(bad), "{bad}");
        }
    }

    #[test]
    fn undoes_a_failed_swap() {
        let root = std::env::temp_dir().join(format!("phantom-swap-{}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        let put = |p: &str, t: &str| {
            let p = root.join(p);
            fs::create_dir_all(p.parent().unwrap()).unwrap();
            fs::write(p, t).unwrap();
        };
        put(r"NIKKE\a", "old a");
        put(r"NIKKE\gone", "old gone");
        put(r"NIKKE\.phantom-update\new\NIKKE\a", "new a");
        put(r"NIKKE\.phantom-update\new\NIKKE\added", "new added");
        // "missing" was never staged, so the swap fails half way.
        let paths = [r"NIKKE\a", r"NIKKE\added", r"NIKKE\missing"].map(String::from);
        assert!(swap_in(&root, &paths, &[r"NIKKE\gone".to_string()]).is_err());
        assert_eq!(fs::read_to_string(root.join(r"NIKKE\a")).unwrap(), "old a");
        assert_eq!(fs::read_to_string(root.join(r"NIKKE\gone")).unwrap(), "old gone");
        assert!(!root.join(r"NIKKE\added").exists());
        fs::remove_dir_all(&root).unwrap();
    }

    #[test]
    fn reuses_moved_chunks_and_removes_old_files() {
        let root = std::env::temp_dir().join(format!("phantom-plan-{}", std::process::id()));
        let _ = fs::remove_dir_all(&root);
        fs::create_dir_all(root.join("NIKKE")).unwrap();
        fs::write(root.join(r"NIKKE\a"), "xxxxhello").unwrap();
        fs::write(root.join(r"NIKKE\gone"), "bye").unwrap();
        let entry = |path: &str, parts: &[&str]| Entry {
            path: path.into(),
            size: parts.iter().map(|p| p.len() as u64).sum(),
            md5: md5::compute(parts.concat()).0.to_vec(),
            dir: false,
            chunks: parts.iter().map(|p| Chunk { size: p.len() as u32, zsize: 0, hash: hash(p.as_bytes()), method: 3, zhash: 0 }).collect(),
        };
        let old = Manifest { bundles: vec![], files: vec![entry(r"NIKKE\a", &["xxxx", "hello"]), entry(r"NIKKE\gone", &["bye"])] };
        let new = Manifest { bundles: vec![], files: vec![entry(r"NIKKE\a", &["hello"])] };
        let p = Published { version: (1, 0, 0), build: 1, root: String::new(), manifest_url: String::new(), manifest_md5: "m".into(), key: [0; 16] };
        let mut plan = plan(&root, &p, &new, Some(&old)).unwrap();
        assert_eq!((plan.download, plan.jobs.len()), (0, 0));
        assert_eq!(plan.removed, [r"NIKKE\gone"]);
        plan.staged.clear();
        verify(&root, "1", &new, &plan.changed).unwrap();
        swap_in(&root, &plan.changed, &plan.removed).unwrap();
        assert_eq!(fs::read_to_string(root.join(r"NIKKE\a")).unwrap(), "hello");
        assert!(!root.join(r"NIKKE\gone").exists() && !root.join("NIKKE").join(WORK_DIR).exists());
        fs::remove_dir_all(&root).unwrap();
    }

    /// Same path as the Play button, against the published version. Not run by default.
    #[test]
    #[ignore]
    fn play_button_updates_a_copy() {
        let root = std::env::var("PHANTOM_TEST_GAME").unwrap();
        println!("result {:?}", tauri::async_runtime::block_on(update_if_needed(&root)));
        println!("again {:?}", tauri::async_runtime::block_on(update_if_needed(&root)));
    }

    /// Updates the copy of the game in PHANTOM_TEST_GAME with the real CDN. Not run by default.
    #[test]
    #[ignore]
    fn updates_a_copy_of_the_game() {
        let root = PathBuf::from(std::env::var("PHANTOM_TEST_GAME").unwrap());
        let info = fs::read_to_string(std::env::var("PHANTOM_TEST_VERSION").unwrap()).unwrap();
        let data = root.join("data");
        let p = parse_published(&serde_json::from_str(info.trim_start_matches('\u{feff}')).unwrap()).unwrap();
        println!("installed {:?} published {:?}", installed_version(&root), p.version);
        std::thread::spawn(|| loop {
            std::thread::sleep(Duration::from_secs(5));
            println!("{:?}", progress());
        });
        tauri::async_runtime::block_on(async move {
            undo_swap(&root).unwrap();
            let http = cdn_client().await.unwrap();
            let bytes = http.get(&p.manifest_url).send().await.unwrap().bytes().await.unwrap().to_vec();
            let result = install(root, data, p, bytes, http).await;
            println!("result {result:?} last progress {:?}", progress());
        });
    }
}
