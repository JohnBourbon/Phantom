import { createSignal, For, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import {
  FolderOpen, Play, RefreshCw, ShieldCheck, Smartphone, Square, Terminal, Trash2, Upload, Wrench, Zap,
} from 'lucide-solid';

type AndroidDevice = {
  serial: string;
  model: string;
  state: string;
};

type AndroidStatus = {
  adbFound: boolean;
  adbPath: string;
  devices: AndroidDevice[];
  selectedSerial: string;
  rootOk: boolean;
  rootVersion: string;
  nikkeInstalled: boolean;
  moduleInstalled: boolean;
  moduleServer: string;
  modulePort: string;
  sodiumPatched: boolean;
  termuxInstalled: boolean;
  serverDeployed: boolean;
  serverRunning: boolean;
};

export default function AndroidPanel(props: {
  onNotify: (msg: string, isError?: boolean) => void;
}) {
  const [status, setStatus] = createSignal<AndroidStatus | null>(null);
  const [adbPath, setAdbPath] = createSignal('');
  const [serial, setSerial] = createSignal('');
  const [mode, setMode] = createSignal<'termux' | 'lan'>('termux');
  const [serverIp, setServerIp] = createSignal('127.0.0.1');
  const [serverPort, setServerPort] = createSignal(8443);
  const [remoteIp, setRemoteIp] = createSignal('');
  const [patchSodium, setPatchSodium] = createSignal(true);
  const [arm64Dir, setArm64Dir] = createSignal('');
  const [gameCommonPath, setGameCommonPath] = createSignal('');
  const [logs, setLogs] = createSignal<string[]>([]);
  const [busy, setBusy] = createSignal(false);

  async function refreshStatus() {
    try {
      const st = await invoke<AndroidStatus>('android_status', {
        adbPath: adbPath().trim() || null,
        serial: serial().trim() || null,
      });
      setStatus(st);
      if (st.adbPath && !adbPath()) setAdbPath(st.adbPath);
      if (st.selectedSerial) setSerial(st.selectedSerial);
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  async function refreshLogs() {
    if (!serial()) return;
    try {
      const lines = await invoke<string[]>('android_termux_logs', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      setLogs(lines);
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  onMount(() => {
    refreshStatus();
  });

  function switchMode(next: 'termux' | 'lan') {
    setMode(next);
    if (next === 'termux') {
      setServerIp('127.0.0.1');
      setServerPort(8443);
    } else if (serverIp() === '127.0.0.1') {
      setServerIp('192.168.1.50');
      setServerPort(8443);
    }
  }

  async function pickAdbExe() {
    const picked = await invoke<string | null>('pick_server_exe', { title: 'Selecciona adb.exe' });
    if (picked) {
      setAdbPath(picked);
      await refreshStatus();
    }
  }

  async function pickArm64Folder() {
    const picked = await invoke<string | null>('pick_folder', {
      title: 'Selecciona la carpeta con Phantom.Server (linux-arm64)',
    });
    if (picked) setArm64Dir(picked);
  }

  async function pickGameCommon() {
    const picked = await invoke<string | null>('pick_json_file', {
      title: 'Selecciona gamecommon.json',
    });
    if (picked) setGameCommonPath(picked);
  }

  async function installModule() {
    if (!serial()) return props.onNotify('Conecta un teléfono Android con depuración USB.', true);
    setBusy(true);
    try {
      const msg = await invoke<string>('android_install_module', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
        serverIp: serverIp().trim(),
        port: Number(serverPort()) || 8443,
        remoteIp: remoteIp().trim(),
        patchSodium: patchSodium(),
      });
      props.onNotify(msg);
      await refreshStatus();
      await refreshLogs();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function onlyPatchSodium() {
    if (!serial()) return props.onNotify('Conecta un teléfono Android primero.', true);
    setBusy(true);
    try {
      const msg = await invoke<string>('android_patch_sodium', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function restoreSodium() {
    if (!serial()) return props.onNotify('Conecta un teléfono Android primero.', true);
    setBusy(true);
    try {
      const msg = await invoke<string>('android_restore_sodium', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function uninstallModule() {
    if (!serial()) return;
    if (!confirm('¿Desinstalar el módulo 00_nikke_phantom_route del teléfono?')) return;
    setBusy(true);
    try {
      const msg = await invoke<string>('android_uninstall_module', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function deployServer() {
    if (!serial()) return props.onNotify('Conecta un teléfono Android primero.', true);
    if (!arm64Dir().trim()) return props.onNotify('Selecciona la carpeta del build linux-arm64.', true);
    setBusy(true);
    try {
      const msg = await invoke<string>('android_deploy_termux_server', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
        arm64Dir: arm64Dir().trim(),
        gamecommonPath: gameCommonPath().trim() || null,
        port: Number(serverPort()) || 8443,
      });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function startServer() {
    if (!serial()) return props.onNotify('Conecta un teléfono Android primero.', true);
    setBusy(true);
    try {
      const msg = await invoke<string>('android_start_termux_server', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
        port: Number(serverPort()) || 8443,
      });
      props.onNotify(msg);
      await refreshStatus();
      setTimeout(() => refreshLogs(), 1500);
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function stopServer() {
    if (!serial()) return;
    setBusy(true);
    try {
      const msg = await invoke<string>('android_stop_termux_server', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      props.onNotify(msg);
      await refreshStatus();
      await refreshLogs();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  const ready = () => Boolean(status()?.selectedSerial && status()?.rootOk);

  return (
    <div class="space-y-4">
      <div class="mb-4 flex items-end justify-between">
        <div>
          <h2 class="section-title">Android Root (ADB + Módulo + Termux)</h2>
          <p class="section-subtitle">
            Instala el módulo Magisk/KernelSU configurado, parchea libsodium.so y arranca Phantom.Server en el teléfono por USB
          </p>
        </div>
        <button class="quiet-button" onClick={refreshStatus}>
          <RefreshCw size={13} /> Detectar USB
        </button>
      </div>

      {/* Device Status Strip */}
      <section class="surface-card p-4 space-y-3">
        <div class="flex flex-wrap items-center gap-3">
          <div class="stat-icon gold"><Smartphone size={17} /></div>
          <div class="flex-1 min-w-[200px]">
            <div class="text-xs font-bold text-ice-100">
              {status()?.selectedSerial
                ? `${status()?.devices.find((d) => d.serial === serial())?.model ?? serial()} (${serial()})`
                : status()?.adbFound
                  ? 'Sin teléfono conectado por USB (activa Depuración USB)'
                  : 'adb.exe no encontrado'}
            </div>
            <div class="text-[11px] text-ice-500">
              {status()?.rootOk
                ? `Root detectado: ${status()?.rootVersion}`
                : status()?.selectedSerial
                  ? 'Sin acceso root (concede permiso su a Shell en Magisk/KernelSU)'
                  : 'Conecta tu teléfono por USB y acepta la huella ADB'}
            </div>
          </div>
          <Show when={(status()?.devices.length ?? 0) > 1}>
            <select class="input-field" value={serial()} onChange={(e) => { setSerial(e.currentTarget.value); refreshStatus(); }}>
              <For each={status()?.devices ?? []}>
                {(d) => <option value={d.serial}>{d.model} ({d.serial}) [{d.state}]</option>}
              </For>
            </select>
          </Show>
          <Show when={!status()?.adbFound}>
            <button class="secondary-button" onClick={pickAdbExe}>
              <FolderOpen size={14} /> Elegir adb.exe
            </button>
          </Show>
        </div>

        <div class="grid grid-cols-2 md:grid-cols-5 gap-2.5">
          <div class="metric-tile">
            <span>ROOT</span>
            <b class={status()?.rootOk ? '!text-mint-300' : '!text-rust-300'}>
              {status()?.rootOk ? 'OK' : 'NO'}
            </b>
          </div>
          <div class="metric-tile">
            <span>NIKKE APK</span>
            <b class={status()?.nikkeInstalled ? '!text-mint-300' : '!text-ice-500'}>
              {status()?.nikkeInstalled ? 'INSTALADO' : 'NO'}
            </b>
          </div>
          <div class="metric-tile">
            <span>MÓDULO ROUTE</span>
            <b class={status()?.moduleInstalled ? '!text-gold-300' : '!text-ice-500'}>
              {status()?.moduleInstalled ? `${status()?.moduleServer || '?'}:${status()?.modulePort || '?'}` : 'NO'}
            </b>
          </div>
          <div class="metric-tile">
            <span>LIBSODIUM.SO</span>
            <b class={status()?.sodiumPatched ? '!text-mint-300' : '!text-ice-300'}>
              {status()?.sodiumPatched ? 'PARCHEADO' : 'ORIGINAL'}
            </b>
          </div>
          <div class="metric-tile">
            <span>SERVER TELÉFONO</span>
            <b class={status()?.serverRunning ? '!text-mint-300' : '!text-ice-500'}>
              {status()?.serverRunning ? 'ONLINE' : status()?.serverDeployed ? 'LISTO' : 'NO INST.'}
            </b>
          </div>
        </div>
      </section>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {/* Card 01: Module + libsodium */}
        <section class="surface-card operation-card space-y-4">
          <div class="operation-heading">
            <div class="stat-icon gold"><ShieldCheck size={17} /></div>
            <div>
              <h3 class="card-title">Paso 1 · Módulo Magisk/KernelSU y libsodium</h3>
              <p class="card-caption">Instala nkdns, hosts, certificado CA y parchea libsodium.so por ADB</p>
            </div>
            <span class="operation-number">01</span>
          </div>

          <div class="flex gap-2">
            <button
              class={mode() === 'termux' ? 'primary-button flex-1' : 'secondary-button flex-1'}
              onClick={() => switchMode('termux')}
            >
              Servidor en Teléfono (Termux)
            </button>
            <button
              class={mode() === 'lan' ? 'primary-button flex-1' : 'secondary-button flex-1'}
              onClick={() => switchMode('lan')}
            >
              Servidor en PC / VPS
            </button>
          </div>

          <div class="grid grid-cols-[1fr_110px] gap-2.5">
            <label class="field-label">
              IP del servidor Phantom
              <input
                class="input-field"
                value={serverIp()}
                onInput={(e) => setServerIp(e.currentTarget.value)}
                placeholder="127.0.0.1 o 192.168.1.50"
              />
            </label>
            <label class="field-label">
              Puerto HTTPS
              <input
                type="number"
                class="input-field"
                value={serverPort()}
                onInput={(e) => setServerPort(Number(e.currentTarget.value))}
              />
            </label>
          </div>

          <Show when={mode() === 'lan'}>
            <label class="field-label">
              IP Relay remota (opcional, para datos móviles)
              <input
                class="input-field"
                value={remoteIp()}
                onInput={(e) => setRemoteIp(e.currentTarget.value)}
                placeholder="Vacío si solo juegas en Wi-Fi"
              />
            </label>
          </Show>

          <label class="flex items-center gap-2 text-xs text-ice-300 cursor-pointer select-none">
            <input
              type="checkbox"
              class="accent-[#e5b94c] w-4 h-4"
              checked={patchSodium()}
              onChange={(e) => setPatchSodium(e.currentTarget.checked)}
            />
            Parchear libsodium.so de NIKKE automáticamente (crea respaldo original)
          </label>

          <div class="flex flex-wrap gap-2 pt-2 border-t border-white/[0.06]">
            <button class="primary-button" disabled={busy() || !ready()} onClick={installModule}>
              <Zap size={14} /> Instalar Módulo Configurado
            </button>
            <button class="secondary-button" disabled={busy() || !ready()} onClick={onlyPatchSodium}>
              <Wrench size={13} /> Solo libsodium
            </button>
            <button class="quiet-button" disabled={busy() || !ready()} onClick={restoreSodium}>
              Restaurar libsodium
            </button>
            <button class="danger-button ml-auto" disabled={busy() || !ready()} onClick={uninstallModule}>
              <Trash2 size={13} /> Quitar Módulo
            </button>
          </div>
        </section>

        {/* Card 02: Termux / On-device Server */}
        <section class="surface-card operation-card flex flex-col gap-3.5">
          <div class="operation-heading !mb-0">
            <div class="stat-icon steel"><Terminal size={17} /></div>
            <div>
              <h3 class="card-title">Paso 2 · Servidor Phantom en Termux</h3>
              <p class="card-caption">Sube Phantom.Server ARM64, crea ~/start_phantom.sh y arráncalo automático</p>
            </div>
            <span class={`tiny-chip ml-auto ${status()?.serverRunning ? '' : 'muted-chip'}`}>
              <i class={`status-dot ${status()?.serverRunning ? 'online' : ''}`} />
              {status()?.serverRunning ? 'ONLINE' : 'STOPPED'}
            </span>
          </div>

          <label class="field-label">
            Carpeta Phantom.Server (linux-arm64)
            <div class="flex gap-2">
              <input
                class="input-field flex-1"
                value={arm64Dir()}
                onInput={(e) => setArm64Dir(e.currentTarget.value)}
                placeholder="Carpeta que contiene el binario Phantom.Server (ARM64)"
              />
              <button class="secondary-button" onClick={pickArm64Folder}>
                <FolderOpen size={14} /> Buscar
              </button>
            </div>
          </label>

          <label class="field-label">
            gamecommon.json (opcional si ya está en la carpeta)
            <div class="flex gap-2">
              <input
                class="input-field flex-1"
                value={gameCommonPath()}
                onInput={(e) => setGameCommonPath(e.currentTarget.value)}
                placeholder="E:\Documentos\Phantom\gamecommon.json"
              />
              <button class="secondary-button" onClick={pickGameCommon}>
                <FolderOpen size={14} /> Elegir
              </button>
            </div>
          </label>

          <div class="flex flex-wrap gap-2">
            <button class="secondary-button" disabled={busy() || !ready() || !arm64Dir()} onClick={deployServer}>
              <Upload size={14} /> Instalar Server en Teléfono
            </button>
            <button class="primary-button" disabled={busy() || !ready() || !status()?.serverDeployed} onClick={startServer}>
              <Play size={14} /> Arrancar en Termux
            </button>
            <button class="danger-button" disabled={busy() || !ready() || !status()?.serverRunning} onClick={stopServer}>
              <Square size={13} /> Detener
            </button>
            <button class="quiet-button ml-auto" disabled={!ready()} onClick={refreshLogs}>
              Logs
            </button>
          </div>

          <pre class="command-output flex-1">
            <Show when={logs().length > 0} fallback="Sin logs del teléfono aún. Pulsa 'Logs' o arranca el servidor.">
              <For each={logs()}>{(line) => `${line}\n`}</For>
            </Show>
          </pre>
        </section>
      </div>
    </div>
  );
}
