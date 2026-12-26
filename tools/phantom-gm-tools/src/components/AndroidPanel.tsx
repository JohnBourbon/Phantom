import { createSignal, For, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { tr } from '../i18n';
import NoRootPanel from './NoRootPanel';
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
  offlineReady: boolean;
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
  const [setupLog, setSetupLog] = createSignal<string[]>([]);
  const [logs, setLogs] = createSignal<string[]>([]);
  const [busy, setBusy] = createSignal(false);
  // Until the user picks one, the phone decides: with root access, the root tools.
  const [picked, setPicked] = createSignal<'root' | 'noroot' | null>(null);
  const kind = () => picked() ?? (status()?.selectedSerial && !status()?.rootOk ? 'noroot' : 'root');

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
    const picked = await invoke<string | null>('pick_server_exe', { title: tr("Selecciona adb.exe") });
    if (picked) {
      setAdbPath(picked);
      await refreshStatus();
    }
  }

  async function installModule() {
    if (!serial()) return props.onNotify(tr("Conecta un teléfono Android con depuración USB."), true);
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
    if (!serial()) return props.onNotify(tr("Conecta un teléfono Android primero."), true);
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
    if (!serial()) return props.onNotify(tr("Conecta un teléfono Android primero."), true);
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
    if (!confirm(tr("¿Desinstalar el módulo 00_nikke_phantom_route del teléfono?"))) return;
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

  async function setupPhoneServer() {
    if (!serial()) return props.onNotify(tr("Conecta un teléfono Android primero."), true);
    setBusy(true);
    setSetupLog([]);
    const timer = setInterval(async () => {
      try {
        setSetupLog(await invoke<string[]>('android_phone_log'));
      } catch { /* ignore */ }
    }, 1500);
    try {
      const msg = await invoke<string>('android_setup_phone_server', {
        adbPath: adbPath().trim() || null,
        serial: serial(),
      });
      props.onNotify(msg);
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      clearInterval(timer);
      try {
        setSetupLog(await invoke<string[]>('android_phone_log'));
      } catch { /* ignore */ }
      setBusy(false);
      await refreshStatus();
    }
  }

  async function startServer() {
    if (!serial()) return props.onNotify(tr("Conecta un teléfono Android primero."), true);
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
          <h2 class="section-title">{tr("NIKKE en Android")}</h2>
          <p class="section-subtitle">
            {tr("Gestiona la conexión USB y el servidor Phantom del teléfono.")}
          </p>
        </div>
        <button class="quiet-button" onClick={refreshStatus}>
          <RefreshCw size={13} /> {tr("Detectar USB")}
        </button>
      </div>

      <div class="flex gap-2">
        <button class={kind() === 'root' ? 'primary-button flex-1' : 'secondary-button flex-1'} disabled={busy()} onClick={() => setPicked('root')}>
          {tr("Con root")}
        </button>
        <button class={kind() === 'noroot' ? 'primary-button flex-1' : 'secondary-button flex-1'} disabled={busy()} onClick={() => setPicked('noroot')}>
          {tr("Sin root")}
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
                  ? tr("Sin teléfono conectado por USB (activa Depuración USB)")
                  : tr("adb.exe no encontrado")}
            </div>
            <div class="text-[11px] text-ice-500">
              {kind() === 'noroot' && status()?.selectedSerial
                ? tr("Conectado por USB")
                : status()?.rootOk
                ? tr("Root detectado: {version}", { version: status()?.rootVersion ?? "" })
                : status()?.selectedSerial
                  ? tr("Sin acceso root (concede permiso su a Shell en Magisk/KernelSU)")
                  : tr("Conecta tu teléfono por USB y acepta la huella ADB")}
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
              <FolderOpen size={14} /> {tr("Elegir adb.exe")}
            </button>
          </Show>
        </div>

        <Show when={kind() === 'root'}>
        <div class="grid grid-cols-2 md:grid-cols-5 gap-2.5">
          <div class="metric-tile">
            <span>ROOT</span>
            <b class={status()?.rootOk ? '!text-mint-300' : '!text-rust-300'}>
              {status()?.rootOk ? 'OK' : tr("NO")}
            </b>
          </div>
          <div class="metric-tile">
            <span>NIKKE APK</span>
            <b class={status()?.nikkeInstalled ? '!text-mint-300' : '!text-ice-500'}>
              {status()?.nikkeInstalled ? tr("INSTALADO") : tr("NO")}
            </b>
          </div>
          <div class="metric-tile">
            <span>{tr('Módulo de conexión')}</span>
            <b class={status()?.moduleInstalled ? '!text-gold-300' : '!text-ice-500'}>
              {status()?.moduleInstalled ? `${status()?.moduleServer || '?'}:${status()?.modulePort || '?'}` : tr("NO")}
            </b>
          </div>
          <div class="metric-tile">
            <span>LIBSODIUM.SO</span>
            <b class={status()?.sodiumPatched ? '!text-mint-300' : '!text-ice-300'}>
              {status()?.sodiumPatched ? 'PARCHEADO' : 'ORIGINAL'}
            </b>
          </div>
          <div class="metric-tile">
            <span>{tr("SERVER TELÉFONO")}</span>
            <b class={status()?.serverRunning ? '!text-mint-300' : '!text-ice-500'}>
              {status()?.serverRunning ? tr("ONLINE") : status()?.serverDeployed ? tr("LISTO") : tr("NO INST.")}
            </b>
          </div>
        </div>
        </Show>
      </section>

      <Show when={kind() === 'root'} fallback={<NoRootPanel adbPath={adbPath()} serial={serial()} onNotify={props.onNotify} />}>
      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {/* Card 01: Module + libsodium */}
        <section class="surface-card operation-card space-y-4">
          <div class="operation-heading">
            <div class="stat-icon gold"><ShieldCheck size={17} /></div>
            <div>
              <h3 class="card-title">{tr('Paso 1 · Configuración de la conexión')}</h3>
              <p class="card-caption">{tr('Configura la conexión del teléfono por USB.')}</p>
            </div>
            <span class="operation-number">01</span>
          </div>

          <div class="flex gap-2">
            <button
              class={mode() === 'termux' ? 'primary-button flex-1' : 'secondary-button flex-1'}
              onClick={() => switchMode('termux')}
            >
              {tr("Servidor en Teléfono (Termux)")}
            </button>
            <button
              class={mode() === 'lan' ? 'primary-button flex-1' : 'secondary-button flex-1'}
              onClick={() => switchMode('lan')}
            >
              {tr("Servidor en PC / VPS")}
            </button>
          </div>

          <div class="grid grid-cols-[1fr_110px] gap-2.5">
            <label class="field-label">
              {tr("IP del servidor Phantom")}
              <input
                class="input-field"
                value={serverIp()}
                onInput={(e) => setServerIp(e.currentTarget.value)}
                placeholder={tr("127.0.0.1 o 192.168.1.50")}
              />
            </label>
            <label class="field-label">
              {tr("Puerto HTTPS")}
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
              {tr("IP Relay remota (opcional, para datos móviles)")}
              <input
                class="input-field"
                value={remoteIp()}
                onInput={(e) => setRemoteIp(e.currentTarget.value)}
                placeholder={tr("Vacío si solo juegas en Wi-Fi")}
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
              <Zap size={14} /> {tr('Instalar módulo')}
            </button>
            <button class="secondary-button" disabled={busy() || !ready()} onClick={onlyPatchSodium}>
              <Wrench size={13} /> {tr('Solo libsodium')}
            </button>
            <button class="quiet-button" disabled={busy() || !ready()} onClick={restoreSodium}>
              Restaurar libsodium
            </button>
            <button class="danger-button ml-auto" disabled={busy() || !ready()} onClick={uninstallModule}>
              <Trash2 size={13} /> {tr("Quitar Módulo")}
            </button>
          </div>
        </section>

        {/* Card 02: Termux / On-device Server */}
        <section class="surface-card operation-card flex flex-col gap-3.5">
          <div class="operation-heading !mb-0">
            <div class="stat-icon steel"><Terminal size={17} /></div>
            <div>
              <h3 class="card-title">{tr("Paso 2 · Servidor Phantom en Termux")}</h3>
              <p class="card-caption">{tr("Termux + Debian en el teléfono, como un servidor en un PC")}</p>
            </div>
            <span class={`tiny-chip ml-auto ${status()?.serverRunning ? '' : 'muted-chip'}`}>
              <i class={`status-dot ${status()?.serverRunning ? 'online' : ''}`} />
              {status()?.serverRunning ? tr("ONLINE") : tr("STOPPED")}
            </span>
          </div>

          <p class="text-[11px] text-ice-500 leading-relaxed">
            {tr("La instalación prepara Termux y Debian, instala Phantom.Server y lo inicia. El servidor vuelve a arrancar al reiniciar el teléfono. La primera instalación necesita internet y puede tardar varios minutos.")}
          </p>

          <Show when={status()?.serverDeployed && status()?.moduleServer === '127.0.0.1'}>
            <p class="text-[11px] text-ice-500 leading-relaxed">
              {status()?.offlineReady
                ? tr("Listo para jugar sin internet: puedes apagar el wifi y los datos.")
                : tr("Para jugar sin internet, entra una vez al juego con internet y el servidor en marcha. Así guarda lo que NIKKE pide al arrancar.")}
            </p>
          </Show>

          <div class="flex flex-wrap gap-2">
            <button class="secondary-button" disabled={busy() || !ready()} onClick={setupPhoneServer}>
              <Upload size={14} /> {tr("Instalar servidor en el teléfono")}
            </button>
            <button class="primary-button" disabled={busy() || !ready() || !status()?.serverDeployed} onClick={startServer}>
              <Play size={14} /> {tr("Arrancar en Termux")}
            </button>
            <button class="danger-button" disabled={busy() || !ready() || !status()?.serverRunning} onClick={stopServer}>
              <Square size={13} /> {tr("Detener")}
            </button>
            <button class="quiet-button ml-auto" disabled={!ready()} onClick={refreshLogs}>
              {tr("Logs")}
            </button>
          </div>

          <Show when={setupLog().length > 0}>
            <pre class="command-output">
              <For each={setupLog()}>{(line) => `${line}\n`}</For>
            </pre>
          </Show>

          <pre class="command-output flex-1">
            <Show when={logs().length > 0} fallback={tr("Sin logs del teléfono aún. Pulsa 'Logs' o arranca el servidor.")}>
              <For each={logs()}>{(line) => `${line}\n`}</For>
            </Show>
          </pre>
        </section>
      </div>
      </Show>
    </div>
  );
}
