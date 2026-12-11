//! Phantom's launcher bridge for NIKKE (loaded by the game as `sail_api_impl64.dll`).
//!
//! The game asks this DLL for the login session, the resource folder and the language. GM Tools
//! sends the first two through the named pipe `\\.\pipe\goodpipe`: one format byte, then the
//! resource path and the login JSON as NUL-terminated strings.
//!
//! The language the player picks in the game is saved to
//! `%LOCALAPPDATA%\PhantomGMTools\game_language.txt` and handed back on the next start, so the
//! choice survives restarts.
//!
//! The objects returned to the game must match the C++ (MSVC, x64) layout it expects: a pointer to
//! a table of functions first, and every method takes the object (`this`) as its first argument.

#![allow(clippy::missing_safety_doc)]

use std::ffi::{c_char, c_void, CStr};
use std::io::Read;
use std::path::PathBuf;
use std::sync::OnceLock;

use windows_sys::Win32::System::Memory::{GetProcessHeap, HeapReAlloc};

/// String object owned by the game: function table, then the heap buffer holding the text.
#[repr(C)]
pub struct GameString {
    vtable: *const c_void,
    text: *mut c_char,
}

struct LaunchData {
    resource_path: String,
    login_json: String,
}

static LAUNCH: OnceLock<LaunchData> = OnceLock::new();

const DEFAULT_LANGUAGE: &str = "English";

fn language_file() -> Option<PathBuf> {
    std::env::var_os("LOCALAPPDATA").map(|d| PathBuf::from(d).join("PhantomGMTools").join("game_language.txt"))
}

fn saved_language() -> String {
    language_file()
        .and_then(|p| std::fs::read_to_string(p).ok())
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty() && s.len() < 64 && s.chars().all(|c| c.is_ascii_alphanumeric() || " -_()".contains(c)))
        .unwrap_or_else(|| DEFAULT_LANGUAGE.to_string())
}

/// Replaces the text of a game string, growing its buffer on the process heap like the game does.
unsafe fn write_string(target: *mut GameString, value: &str) {
    if target.is_null() {
        return;
    }
    let bytes = value.as_bytes();
    let new_mem = HeapReAlloc(GetProcessHeap(), 0, (*target).text as *const c_void, bytes.len() + 1) as *mut u8;
    if new_mem.is_null() {
        return;
    }
    std::ptr::copy_nonoverlapping(bytes.as_ptr(), new_mem, bytes.len());
    *new_mem.add(bytes.len()) = 0;
    (*target).text = new_mem as *mut c_char;
}

unsafe fn read_string(source: *const GameString) -> Option<String> {
    if source.is_null() || (*source).text.is_null() {
        return None;
    }
    Some(CStr::from_ptr((*source).text).to_string_lossy().into_owned())
}

// ---- Player: login data and compliance region -------------------------------------------

#[repr(C)]
struct Player {
    vtable: &'static PlayerVtable,
}

#[repr(C)]
struct PlayerVtable {
    unused0: unsafe extern "system" fn(*mut Player),
    get_login_data: unsafe extern "system" fn(*mut Player, *mut GameString) -> i32,
    get_compliance_region: unsafe extern "system" fn(*mut Player, *mut GameString) -> i32,
}

unsafe extern "system" fn player_unused(_this: *mut Player) {}

unsafe extern "system" fn get_login_data(_this: *mut Player, out: *mut GameString) -> i32 {
    let json = LAUNCH.get().map(|l| l.login_json.as_str()).unwrap_or("{}");
    write_string(out, json);
    0
}

unsafe extern "system" fn get_compliance_region(_this: *mut Player, out: *mut GameString) -> i32 {
    write_string(out, DEFAULT_LANGUAGE);
    0
}

static PLAYER_VTABLE: PlayerVtable = PlayerVtable {
    unused0: player_unused,
    get_login_data,
    get_compliance_region,
};

// ---- Game: language and resource path ------------------------------------------------------

#[repr(C)]
struct Game {
    vtable: &'static GameVtable,
}

#[repr(C)]
struct GameVtable {
    destructor: unsafe extern "system" fn(*mut Game, u32) -> *mut Game,
    unused1: unsafe extern "system" fn(*mut Game) -> i32,
    get_language: unsafe extern "system" fn(*mut Game, i32, *mut GameString) -> i32,
    set_language: unsafe extern "system" fn(*mut Game, i32, *mut GameString) -> i32,
    unused3: unsafe extern "system" fn(*mut Game) -> i32,
    unused4: unsafe extern "system" fn(*mut Game) -> i32,
    unused5: unsafe extern "system" fn(*mut Game) -> i32,
    unused6: unsafe extern "system" fn(*mut Game) -> i32,
    unused7: unsafe extern "system" fn(*mut Game) -> i32,
    unused8: unsafe extern "system" fn(*mut Game) -> i32,
    get_resource_path: unsafe extern "system" fn(*mut Game, *mut GameString) -> i32,
}

/// The objects live for the whole process, so "deleting" one does nothing.
unsafe extern "system" fn game_destructor(this: *mut Game, _flags: u32) -> *mut Game {
    this
}

unsafe extern "system" fn game_unused(_this: *mut Game) -> i32 {
    0
}

unsafe extern "system" fn get_language(_this: *mut Game, _kind: i32, out: *mut GameString) -> i32 {
    write_string(out, &saved_language());
    0
}

unsafe extern "system" fn set_language(_this: *mut Game, _kind: i32, value: *mut GameString) -> i32 {
    if let (Some(lang), Some(path)) = (read_string(value), language_file()) {
        let lang = lang.trim();
        if !lang.is_empty() {
            if let Some(dir) = path.parent() {
                let _ = std::fs::create_dir_all(dir);
            }
            let _ = std::fs::write(path, lang);
        }
    }
    0
}

unsafe extern "system" fn get_resource_path(_this: *mut Game, out: *mut GameString) -> i32 {
    let path = LAUNCH.get().map(|l| l.resource_path.as_str()).unwrap_or("");
    write_string(out, path);
    0
}

static GAME_VTABLE: GameVtable = GameVtable {
    destructor: game_destructor,
    unused1: game_unused,
    get_language,
    set_language,
    unused3: game_unused,
    unused4: game_unused,
    unused5: game_unused,
    unused6: game_unused,
    unused7: game_unused,
    unused8: game_unused,
    get_resource_path,
};

// ---- Factory ---------------------------------------------------------------------------------

#[repr(C)]
pub struct Factory {
    vtable: &'static FactoryVtable,
    player: *mut Player,
    game: *mut Game,
}

#[repr(C)]
struct FactoryVtable {
    get_player: unsafe extern "system" fn(*mut Factory) -> *mut Player,
    get_game: unsafe extern "system" fn(*mut Factory) -> *mut Game,
}

unsafe extern "system" fn get_player(this: *mut Factory) -> *mut Player {
    (*this).player
}

unsafe extern "system" fn get_game(this: *mut Factory) -> *mut Game {
    (*this).game
}

static FACTORY_VTABLE: FactoryVtable = FactoryVtable { get_player, get_game };

struct FactoryPtr(*mut Factory);
unsafe impl Send for FactoryPtr {}
unsafe impl Sync for FactoryPtr {}
static FACTORY: OnceLock<FactoryPtr> = OnceLock::new();

// ---- Exports ---------------------------------------------------------------------------------

fn read_launch_data() -> Result<LaunchData, i32> {
    let mut pipe = std::fs::File::open(r"\\.\pipe\goodpipe").map_err(|_| 1)?;
    let mut buffer = Vec::new();
    let _ = pipe.read_to_end(&mut buffer);
    if buffer.is_empty() {
        return Err(-1);
    }
    if buffer[0] > 1 {
        return Err(-2);
    }
    let mut parts = buffer[1..].split(|&b| b == 0).map(|s| String::from_utf8_lossy(s).into_owned());
    let resource_path = parts.next().unwrap_or_default();
    let login_json = parts.next().unwrap_or_default();
    Ok(LaunchData { resource_path, login_json })
}

#[no_mangle]
pub extern "C" fn SailInitialize(_game_id: i32, _b: i32, _c: i32) -> i32 {
    match read_launch_data() {
        Ok(data) => {
            let _ = LAUNCH.set(data);
            0
        }
        Err(code) => code,
    }
}

#[no_mangle]
pub extern "C" fn SailFactory() -> *mut Factory {
    FACTORY
        .get_or_init(|| {
            let player = Box::into_raw(Box::new(Player { vtable: &PLAYER_VTABLE }));
            let game = Box::into_raw(Box::new(Game { vtable: &GAME_VTABLE }));
            FactoryPtr(Box::into_raw(Box::new(Factory { vtable: &FACTORY_VTABLE, player, game })))
        })
        .0
}
