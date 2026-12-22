//! Keeps Windows' name resolution working for NIKKE with the Wi-Fi off and no cable plugged in.
//!
//! The game resolves its servers with `AI_ADDRCONFIG`. With no connected network, Windows then
//! refuses every name, even those in the hosts file ("NameResolutionFailure", stuck at 3/7).
//! Windows' own loopback adapter (netloop.inf, no download needed) with a private address and no
//! gateway counts as a network, so names in hosts resolve. It carries no traffic.

use std::net::UdpSocket;
use std::process::Command;

const ADAPTER_NAME: &str = "Phantom Offline";
const ADDRESS: &str = "10.77.254.1";

/// True when the adapter is up: Windows only lets a socket use an address the PC has.
pub fn is_ready() -> bool {
    UdpSocket::bind((ADDRESS, 0)).is_ok()
}

fn powershell(script: &str) -> Result<String, String> {
    let mut cmd = Command::new("powershell.exe");
    cmd.args(["-NoProfile", "-NonInteractive", "-Command", script]);
    #[cfg(windows)]
    {
        use std::os::windows::process::CommandExt;
        cmd.creation_flags(0x08000000);
    }
    let out = cmd.output().map_err(|e| format!("No se pudo ejecutar PowerShell: {e}"))?;
    if out.status.success() {
        Ok(String::from_utf8_lossy(&out.stdout).trim().to_string())
    } else {
        Err(String::from_utf8_lossy(&out.stderr).trim().to_string())
    }
}

/// Creates the adapter if needed and gives it its address.
pub fn ensure() -> Result<(), String> {
    if is_ready() {
        return Ok(());
    }
    let exists = powershell(&format!(
        "if (Get-NetAdapter -Name '{ADAPTER_NAME}' -ErrorAction SilentlyContinue) {{ 'yes' }}"
    ))? == "yes";
    let before = if exists { String::new() } else { loopback_adapters()? };
    if !exists {
        create_adapter()?;
    }
    // Only the adapter created just now is renamed: the PC may have other loopback adapters.
    let script = format!(
        r#"$ErrorActionPreference='Stop'
$known = '{before}' -split ','
$a = $null
for ($i = 0; $i -lt 40 -and -not $a; $i++) {{
  $a = Get-NetAdapter -Name '{ADAPTER_NAME}' -ErrorAction SilentlyContinue
  if (-not $a) {{ $a = Get-NetAdapter | Where-Object {{ $_.ComponentID -eq '*msloop' -and $known -notcontains $_.InterfaceGuid }} | Select-Object -First 1 }}
  if (-not $a) {{ Start-Sleep -Milliseconds 250 }}
}}
if (-not $a) {{ throw 'adapter not found' }}
if ($a.Name -ne '{ADAPTER_NAME}') {{ $a | Rename-NetAdapter -NewName '{ADAPTER_NAME}' }}
if ($a.Status -eq 'Disabled') {{ Enable-NetAdapter -Name '{ADAPTER_NAME}' -Confirm:$false }}
$n = $a.ifIndex
Disable-NetAdapterBinding -Name '{ADAPTER_NAME}' -ComponentID ms_tcpip6 -ErrorAction SilentlyContinue
Set-NetIPInterface -InterfaceIndex $n -AddressFamily IPv4 -Dhcp Disabled -InterfaceMetric 9000
if (-not (Get-NetIPAddress -InterfaceIndex $n -IPAddress '{ADDRESS}' -ErrorAction SilentlyContinue)) {{
  New-NetIPAddress -InterfaceIndex $n -IPAddress '{ADDRESS}' -PrefixLength 30 | Out-Null
}}
Set-DnsClient -InterfaceIndex $n -RegisterThisConnectionsAddress $false -ErrorAction SilentlyContinue"#
    );
    powershell(&script).map_err(|e| {
        format!("No se pudo preparar el adaptador de red del modo offline (ejecuta GM Tools como Administrador): {e}")
    })?;
    // The address needs a moment (duplicate address detection) before Windows counts it.
    for _ in 0..40 {
        if is_ready() {
            return Ok(());
        }
        std::thread::sleep(std::time::Duration::from_millis(250));
    }
    Err("El adaptador de red del modo offline no quedó activo.".to_string())
}

/// Removes the adapter. Does nothing if GM Tools never created it.
pub fn remove() {
    if !is_ready() {
        return;
    }
    let _ = powershell(&format!(
        "$a = Get-NetAdapter -Name '{ADAPTER_NAME}' -ErrorAction SilentlyContinue; \
         if ($a -and $a.ComponentID -eq '*msloop') {{ pnputil /remove-device $a.PnPDeviceID | Out-Null }}"
    ));
}

fn loopback_adapters() -> Result<String, String> {
    powershell("(Get-NetAdapter | Where-Object ComponentID -eq '*msloop').InterfaceGuid -join ','")
}

#[cfg(windows)]
fn create_adapter() -> Result<(), String> {
    use windows_sys::core::GUID;
    use windows_sys::Win32::Devices::DeviceAndDriverInstallation::*;

    const NET_CLASS: GUID = GUID::from_u128(0x4d36e972_e325_11ce_bfc1_08002be10318);
    let wide = |s: &str| s.encode_utf16().chain(std::iter::once(0)).collect::<Vec<u16>>();
    let fail = |step: &str| {
        format!(
            "No se pudo crear el adaptador de red del modo offline ({step}): {}",
            std::io::Error::last_os_error()
        )
    };
    let class_name = wide("NET");
    // REG_MULTI_SZ: ends with two zeros.
    let mut hardware_ids = wide("*msloop");
    hardware_ids.push(0);
    let hardware_id = wide("*msloop");
    let windows = std::env::var("SystemRoot").unwrap_or_else(|_| "C:\\Windows".to_string());
    let inf = wide(&format!("{windows}\\INF\\netloop.inf"));

    unsafe {
        let set = SetupDiCreateDeviceInfoList(&NET_CLASS, std::ptr::null_mut());
        if set == -1 {
            return Err(fail("lista"));
        }
        let mut info: SP_DEVINFO_DATA = std::mem::zeroed();
        info.cbSize = std::mem::size_of::<SP_DEVINFO_DATA>() as u32;
        let mut result = Ok(());
        if SetupDiCreateDeviceInfoW(
            set, class_name.as_ptr(), &NET_CLASS, std::ptr::null(), std::ptr::null_mut(),
            DICD_GENERATE_ID, &mut info,
        ) == 0
        {
            result = Err(fail("dispositivo"));
        } else if SetupDiSetDeviceRegistryPropertyW(
            set, &mut info, SPDRP_HARDWAREID, hardware_ids.as_ptr() as *const u8,
            (hardware_ids.len() * 2) as u32,
        ) == 0
        {
            result = Err(fail("identificador"));
        } else if SetupDiCallClassInstaller(DIF_REGISTERDEVICE, set, &info) == 0 {
            result = Err(fail("registro"));
        } else {
            let mut reboot = 0;
            if UpdateDriverForPlugAndPlayDevicesW(
                std::ptr::null_mut(), hardware_id.as_ptr(), inf.as_ptr(), 0, &mut reboot,
            ) == 0
            {
                result = Err(fail("controlador"));
                SetupDiCallClassInstaller(DIF_REMOVE, set, &info);
            }
        }
        SetupDiDestroyDeviceInfoList(set);
        result
    }
}

#[cfg(not(windows))]
fn create_adapter() -> Result<(), String> {
    Err("El modo offline solo existe en Windows.".to_string())
}

#[cfg(test)]
mod tests {
    /// Changes this PC's adapters: run by hand with `--ignored`, as Administrator.
    #[test]
    #[ignore]
    fn adapter_create() {
        super::ensure().expect("create");
        assert!(super::is_ready());
        super::ensure().expect("second call changes nothing");
    }

    #[test]
    #[ignore]
    fn adapter_remove() {
        super::remove();
        std::thread::sleep(std::time::Duration::from_secs(2));
        assert!(!super::is_ready());
    }
}
