import { createSignal, For, onCleanup, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { tr } from '../i18n';
import { Download, FolderOpen, Gamepad2, Play, RefreshCw, ShieldCheck, Square, Terminal, UserPlus, Zap } from 'lucide-solid';

type ActivatorSettings = {
  gameRoot: string;
  serverIp: string;
  apiBaseUrl: string;
  offlineMode: boolean;
  serverExePath: string;
};

type ActivatorStatus = {
  mode: string;
  offlineMode: boolean;
  gamePathValid: boolean;
  gamePathError: string | null;
  launcherExists: boolean;
  integrity: string;
  serverRunning: boolean;
  settings: ActivatorSettings;
};

const UPDATE_REPOSITORY_KEY = 'phantom-gm.updateRepository';
const UPDATE_BRANCH_KEY = 'phantom-gm.updateBranch';

export default function ActivatorPanel(props: {
  onNotify: (msg: string, isError?: boolean) => void;
  onSyncApiUrl: (url: string) => void;
  onAccountReady?: () => void;
}) {
  const [status, setStatus] = createSignal<ActivatorStatus | null>(null);
  const [gameRoot, setGameRoot] = createSignal('C:\\NIKKE');
  const [serverIp, setServerIp] = createSignal('127.0.0.1');
  const [offlineMode, setOfflineMode] = createSignal(false);
  const [serverExe, setServerExe] = createSignal('');
  const [busy, setBusy] = createSignal(false);
  const [logs, setLogs] = createSignal<string[]>([]);

  type VersionInfo = { commit: string; message: string; date: string };
  type UpdateStatus = {
    repo: string;
    branch: string;
    installed: VersionInfo | null;
    latest: VersionInfo | null;
    updateAvailable: boolean;
    repoEmpty: boolean;
    checkError: string | null;
    serverDir: string;
    serverInstalled: boolean;
    hasGameKey: boolean;
    busy: boolean;
  };
  const [upd, setUpd] = createSignal<UpdateStatus | null>(null);
  const [updLog, setUpdLog] = createSignal<string[]>([]);
  const [updating, setUpdating] = createSignal(false);
  const [checking, setChecking] = createSignal(false);
  const [source, setSource] = createSignal({
    repository: localStorage.getItem(UPDATE_REPOSITORY_KEY) ?? 'https://github.com/jhon1466/Phantom.git',
    branch: localStorage.getItem(UPDATE_BRANCH_KEY) ?? 'main',
  });
  const [repository, setRepository] = createSignal(source().repository);
  const [branch, setBranch] = createSignal(source().branch);
  const sourceEdited = () => repository().trim() !== source().repository || branch().trim() !== source().branch;
  const [autoUpdate, setAutoUpdateSignal] = createSignal(localStorage.getItem('phantom-gm.autoUpdate') !== '0');
  const setAutoUpdate = (v: boolean) => {
    setAutoUpdateSignal(v);
    localStorage.setItem('phantom-gm.autoUpdate', v ? '1' : '0');
  };
  const short = (v?: VersionInfo | null) => (v ? v.commit.slice(0, 7) : '—');

  async function checkUpdates(allowAuto = false, manual = false) {
    if (checking() || updating()) return;
    const requested = manual ? { repository: repository().trim(), branch: branch().trim() } : source();
    let shouldUpdate = false;
    setChecking(true);
    try {
      const st = await invoke<UpdateStatus>('updater_status', { source: requested });
      setUpd(st);
      if (manual) {
        setSource(requested);
        localStorage.setItem(UPDATE_REPOSITORY_KEY, requested.repository);
        localStorage.setItem(UPDATE_BRANCH_KEY, requested.branch);
        if (st.checkError) props.onNotify(tr(st.checkError), true);
        else if (st.repoEmpty || !st.latest) props.onNotify(tr('Todavía no hay versiones publicadas.'));
        else if (!st.serverInstalled) props.onNotify(tr('Hay una versión disponible: instala el servidor.'));
        else if (st.updateAvailable) props.onNotify(tr('Hay una actualización del servidor disponible.'));
        else props.onNotify(tr('El servidor está al día.'));
      }
      shouldUpdate = allowAuto && autoUpdate() && st.updateAvailable && !st.busy && !sourceEdited();
    } catch (err) {
      props.onNotify(tr(String(err)), true);
    } finally {
      setChecking(false);
    }
    if (shouldUpdate) await runUpdate();
  }

  async function runUpdate() {
    if (checking() || updating() || sourceEdited()) return;
    setUpdating(true);
    const poll = setInterval(async () => {
      try {
        setUpdLog(await invoke<string[]>('updater_log'));
      } catch {}
    }, 800);
    try {
      const msg = await invoke<string>('updater_update', { source: source() });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(tr(String(err)), true);
    } finally {
      clearInterval(poll);
      try {
        setUpdLog(await invoke<string[]>('updater_log'));
      } catch {}
      setUpdating(false);
      await checkUpdates();
    }
  }

  const [email, setEmail] = createSignal('');
  const [password, setPassword] = createSignal('');
  const [remember, setRemember] = createSignal(true);
  const [hasSavedPassword, setHasSavedPassword] = createSignal(false);
  const [playing, setPlaying] = createSignal(false);

  async function refreshStatus(manual = false) {
    try {
      const s = await invoke<ActivatorStatus>('get_activator_status');
      setStatus(s);
      setGameRoot(s.settings.gameRoot || 'C:\\NIKKE');
      setServerIp(s.settings.serverIp || '127.0.0.1');
      setOfflineMode(s.settings.offlineMode);
      setServerExe(s.settings.serverExePath || '');
      if (manual === true) props.onNotify(tr('Estado actualizado.'));
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  async function refreshLogs() {
    try {
      const lines = await invoke<string[]>('get_server_logs');
      setLogs(lines);
    } catch {}
  }

  onMount(() => {
    refreshStatus();
    refreshLogs();
    invoke<{ email: string; hasPassword: boolean }>('launcher_get_account')
      .then((acc) => {
        if (acc.email) setEmail(acc.email);
        setHasSavedPassword(acc.hasPassword);
      })
      .catch(() => {});
    const timer = setInterval(() => {
      refreshStatus();
      refreshLogs();
    }, 1500);
    // Look for new commits now and every 15 minutes.
    checkUpdates(true);
    const updTimer = setInterval(() => checkUpdates(true), 15 * 60 * 1000);
    onCleanup(() => {
      clearInterval(timer);
      clearInterval(updTimer);
    });
  });

  async function pickGameFolder() {
    const picked = await invoke<string | null>('pick_folder', { title: 'Selecciona la carpeta raíz de NIKKE' });
    if (picked) {
      setGameRoot(picked);
      await saveSettingsOnly(picked, serverIp(), offlineMode(), serverExe());
    }
  }

  async function pickServerExe() {
    const picked = await invoke<string | null>('pick_server_exe', { title: 'Selecciona Phantom.Server.exe' });
    if (picked) {
      setServerExe(picked);
      await saveSettingsOnly(gameRoot(), serverIp(), offlineMode(), picked);
    }
  }

  async function saveSettingsOnly(root: string, ip: string, offline: boolean, exe: string) {
    try {
      await invoke('save_activator_settings', {
        settings: {
          gameRoot: root,
          serverIp: ip,
          apiBaseUrl: `https://${ip}`,
          offlineMode: offline,
          serverExePath: exe,
        },
      });
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  async function applyMode(useOfficial: boolean) {
    setBusy(true);
    try {
      const msg = await invoke<string>('apply_game_switch', {
        useOfficial,
        gameRoot: gameRoot(),
        serverIp: serverIp(),
        offlineMode: offlineMode(),
      });
      if (!useOfficial && serverIp().trim()) {
        props.onSyncApiUrl(`https://${serverIp().trim()}`);
      }
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function createAccount() {
    setPlaying(true);
    try {
      const msg = await invoke<string>('launcher_register', {
        serverIp: serverIp(),
        email: email(),
        password: password(),
        remember: remember(),
      });
      setHasSavedPassword(remember());
      setPassword('');
      props.onNotify(msg);
      props.onAccountReady?.();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setPlaying(false);
    }
  }

  async function play() {
    setPlaying(true);
    try {
      await saveSettingsOnly(gameRoot(), serverIp(), offlineMode(), serverExe());
      const msg = await invoke<string>('launcher_play', {
        gameRoot: gameRoot(),
        serverIp: serverIp(),
        email: email(),
        password: password(),
        remember: remember(),
      });
      setHasSavedPassword(remember());
      setPassword('');
      props.onNotify(msg);
      props.onAccountReady?.();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setPlaying(false);
    }
  }

  async function forgetAccount() {
    try {
      await invoke('launcher_forget_account');
      setHasSavedPassword(false);
      setPassword('');
      props.onNotify('Cuenta olvidada en este equipo.');
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  async function startServer() {
    setBusy(true);
    try {
      await saveSettingsOnly(gameRoot(), serverIp(), offlineMode(), serverExe());
      await invoke('start_local_server', { exePath: serverExe() });
      props.onNotify('Phantom.Server iniciado en segundo plano.');
      await refreshStatus();
      await refreshLogs();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function stopServer() {
    setBusy(true);
    try {
      await invoke('stop_local_server');
      props.onNotify('Phantom.Server detenido.');
      await refreshStatus();
      await refreshLogs();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div>
      <div class="mb-5 flex items-end justify-between">
        <div>
          <h2 class="section-title">{tr('Inicio Rápido: Activar Juego y Servidor')}</h2>
          <p class="section-subtitle">{tr('Paso 1: Activa NIKKE PC · Paso 2: Enciende Phantom.Server (si juegas local) · Paso 3: Inicia sesión y juega')}</p>
        </div>
        <button class="quiet-button" onClick={() => refreshStatus(true)}>
          <RefreshCw size={13} /> {tr('Actualizar estado')}
        </button>
      </div>

      <section class="surface-card operation-card space-y-4 mb-4">
        <div class="operation-heading">
          <div class="stat-icon gold"><Download size={17} /></div>
          <div>
            <h3 class="card-title">{tr('Servidor · Actualizaciones')}</h3>
            <p class="card-caption">
              {tr('GM Tools descarga, compila e instala Phantom.Server desde GitHub. No necesitas instalar .NET ni nada más.')}
            </p>
          </div>
          <span class={`tiny-chip ml-auto ${upd()?.updateAvailable ? '' : 'muted-chip'}`}>
            {upd()?.checkError
              ? tr('Error de consulta')
              : upd()?.updateAvailable
                ? tr('Actualización disponible')
                : upd()?.serverInstalled
                  ? tr('Al día')
                  : tr('No instalado')}
          </span>
        </div>

        <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
          <label class="field-label md:col-span-2">
            {tr('URL del repositorio de GitHub')}
            <input
              class="input-field w-full"
              value={repository()}
              onInput={(e) => setRepository(e.currentTarget.value)}
              disabled={checking() || updating()}
              placeholder="https://github.com/owner/repository.git"
            />
          </label>
          <label class="field-label">
            {tr('Rama')}
            <input
              class="input-field w-full"
              value={branch()}
              onInput={(e) => setBranch(e.currentTarget.value)}
              disabled={checking() || updating()}
              placeholder="main"
            />
          </label>
        </div>

        <div class="grid grid-cols-1 md:grid-cols-3 gap-3">
          <div class="metric-tile">
            <span>{tr('INSTALADA')}</span>
            <b class="!text-ice-100 truncate" title={upd()?.installed?.message}>{short(upd()?.installed)}</b>
          </div>
          <div class="metric-tile">
            <span>{tr('ÚLTIMA EN GITHUB')}</span>
            <b class="!text-ice-100 truncate" title={upd()?.latest?.message}>
              {upd()?.repoEmpty ? tr('Sin versiones aún') : short(upd()?.latest)}
            </b>
          </div>
          <div class="metric-tile">
            <span>{tr('REPOSITORIO')}</span>
            <b class="!text-ice-100 truncate" title={upd() ? `${upd()!.repo} · ${upd()!.branch}` : undefined}>
              {upd() ? `${upd()!.repo} · ${upd()!.branch}` : '—'}
            </b>
          </div>
        </div>

        <Show when={upd()?.latest && upd()?.updateAvailable}>
          <p class="text-xs text-ice-300">
            {tr('Novedad')}: <span class="text-ice-100">{upd()!.latest!.message}</span>
          </p>
        </Show>
        <Show when={upd()?.checkError}>
          <p class="text-xs text-red-300">{tr(upd()!.checkError!)}</p>
        </Show>
        <Show when={upd()?.serverInstalled && !upd()?.hasGameKey}>
          <p class="text-xs text-gold-300">
            {tr('No se encontró gamecommon.json (la clave de datos del juego) en este PC. Sin él el servidor no arranca.')}
          </p>
        </Show>

        <label class="flex items-center gap-2 text-xs text-ice-300 cursor-pointer select-none">
          <input
            type="checkbox"
            checked={autoUpdate()}
            onChange={(e) => setAutoUpdate(e.currentTarget.checked)}
            class="accent-[#e5b94c] w-4 h-4"
          />
          {tr('Actualizar automáticamente cuando haya un commit nuevo')}
        </label>

        <div class="flex flex-wrap gap-2 pt-2 border-t border-white/[0.06]">
          <button
            class="primary-button"
            disabled={checking() || updating() || sourceEdited() || !upd()?.latest || (upd()?.serverInstalled && !upd()?.updateAvailable)}
            onClick={runUpdate}
          >
            <Download size={14} />{' '}
            {updating()
              ? tr('Actualizando...')
              : !upd()?.serverInstalled
                ? tr('Instalar servidor')
                : upd()?.updateAvailable
                  ? tr('Actualizar servidor')
                  : tr('Servidor al día')}
          </button>
          <button class="secondary-button" disabled={checking() || updating()} onClick={() => checkUpdates(false, true)}>
            <RefreshCw size={14} /> {checking() ? tr('Buscando...') : sourceEdited() ? tr('Guardar y buscar actualizaciones') : tr('Buscar actualizaciones')}
          </button>
          <button class="quiet-button ml-auto" onClick={() => invoke('updater_open_folder')}>
            <FolderOpen size={13} /> {tr('Abrir carpeta')}
          </button>
        </div>

        <Show when={updLog().length > 0}>
          <pre class="command-output max-h-56 overflow-auto">
            <For each={updLog()}>{(line) => `${line}\n`}</For>
          </pre>
        </Show>
      </section>

      <div class="grid grid-cols-1 lg:grid-cols-2 gap-4">
        {/* Game Activator Card */}
        <section class="surface-card operation-card space-y-4">
          <div class="operation-heading">
            <div class="stat-icon gold"><ShieldCheck size={17} /></div>
            <div>
              <h3 class="card-title">{tr('Paso 1 · Activador NIKKE PC')}</h3>
              <p class="card-caption">{tr('Conecta el juego al servidor (hosts, SSL y sodium.dll)')}</p>
            </div>
            <span class="operation-number">01</span>
          </div>

          <div class="grid grid-cols-2 gap-3">
            <div class="metric-tile">
              <span>{tr('MODO ACTUAL')}</span>
              <b class={status()?.mode === 'local' ? '!text-mint-300' : '!text-ice-300'}>
                {status()?.mode === 'local' ? 'PHANTOM' : tr('OFICIAL')}
              </b>
            </div>
            <div class="metric-tile">
              <span>{tr('INTEGRIDAD')}</span>
              <b class="!text-ice-100 truncate">{status()?.integrity ?? '—'}</b>
            </div>
          </div>

          <div class="space-y-3">
            <label class="field-label">
              {tr('Carpeta raíz de NIKKE')}
              <div class="flex gap-2">
                <input
                  class="input-field flex-1"
                  value={gameRoot()}
                  onInput={(e) => setGameRoot(e.currentTarget.value)}
                  placeholder="C:\NIKKE"
                />
                <button class="secondary-button" onClick={pickGameFolder}>
                  <FolderOpen size={14} /> {tr('Buscar')}
                </button>
              </div>
              <Show when={status()?.gamePathError}>
                <span class="text-[11px] normal-case tracking-normal text-rust-300">{status()?.gamePathError}</span>
              </Show>
            </label>

            <label class="field-label">
              {tr('IP del servidor Phantom (local o VPS)')}
              <input
                class="input-field w-full"
                value={serverIp()}
                onInput={(e) => setServerIp(e.currentTarget.value)}
                placeholder="127.0.0.1"
              />
            </label>

            <label class="flex items-center gap-2 text-xs text-ice-300 cursor-pointer select-none pt-1">
              <input
                type="checkbox"
                checked={offlineMode()}
                onChange={(e) => setOfflineMode(e.currentTarget.checked)}
                class="accent-[#e5b94c] w-4 h-4"
              />
              {tr('Activar modo offline (redirige cloud.nikke-kr.com)')}
            </label>
          </div>

          <div class="flex flex-wrap gap-2 pt-2 border-t border-white/[0.06]">
            <button class="primary-button" disabled={busy()} onClick={() => applyMode(false)}>
              <Zap size={14} /> {tr('Activar Phantom')}
            </button>
            <button class="secondary-button" disabled={busy()} onClick={() => applyMode(true)}>
              {tr('Restaurar Oficial')}
            </button>
          </div>
        </section>

        {/* Local Server Runner Card */}
        <section class="surface-card operation-card flex flex-col gap-4">
          <div class="operation-heading !mb-0">
            <div class="stat-icon steel"><Terminal size={17} /></div>
            <div>
              <h3 class="card-title">{tr('Paso 2 · Encender Servidor (PC Local)')}</h3>
              <p class="card-caption">{tr('Déjalo apagado si ya tienes Phantom corriendo en un VPS')}</p>
            </div>
            <span class={`tiny-chip ml-auto ${status()?.serverRunning ? '' : 'muted-chip'}`}>
              <i class={`status-dot ${status()?.serverRunning ? 'online' : ''}`} />
              {status()?.serverRunning ? 'ONLINE' : 'STOPPED'}
            </span>
          </div>

          <label class="field-label">
            {tr('Ejecutable Phantom.Server.exe')}
            <div class="flex gap-2">
              <input
                class="input-field flex-1"
                value={serverExe()}
                onInput={(e) => setServerExe(e.currentTarget.value)}
                placeholder="...\Phantom.Server.exe"
              />
              <button class="secondary-button" onClick={pickServerExe}>
                <FolderOpen size={14} /> {tr('Elegir')}
              </button>
            </div>
          </label>

          <div class="flex gap-2">
            <button
              class="primary-button"
              disabled={busy() || status()?.serverRunning || !serverExe()}
              onClick={startServer}
            >
              <Play size={14} /> {tr('Iniciar')}
            </button>
            <button
              class="danger-button"
              disabled={busy() || !status()?.serverRunning}
              onClick={stopServer}
            >
              <Square size={13} /> {tr('Detener')}
            </button>
            <button class="quiet-button ml-auto" onClick={refreshLogs}>
              {tr('Refrescar logs')}
            </button>
          </div>

          <pre class="command-output flex-1">
            <Show when={logs().length > 0} fallback="Sin salida del servidor local aún.">
              <For each={logs()}>{(line) => `${line}\n`}</For>
            </Show>
          </pre>
        </section>
      </div>

      <section class="surface-card operation-card space-y-4 mt-4">
        <div class="operation-heading">
          <div class="stat-icon gold"><Gamepad2 size={17} /></div>
          <div>
            <h3 class="card-title">{tr('Paso 3 · Jugar')}</h3>
            <p class="card-caption">
              {tr('Launcher integrado: inicia sesión en Phantom y abre NIKKE sin el launcher oficial')}
            </p>
          </div>
          <span class="operation-number">03</span>
        </div>

        <div class="grid grid-cols-1 md:grid-cols-2 gap-3">
          <label class="field-label">
            {tr('Correo de la cuenta')}
            <input
              class="input-field w-full"
              type="email"
              value={email()}
              onInput={(e) => setEmail(e.currentTarget.value)}
              placeholder="tu@correo.com"
              autocomplete="username"
            />
          </label>
          <label class="field-label">
            {tr('Contraseña')}
            <input
              class="input-field w-full"
              type="password"
              value={password()}
              onInput={(e) => setPassword(e.currentTarget.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter' && !playing()) play();
              }}
              placeholder={hasSavedPassword() ? tr('Guardada (deja vacío para usarla)') : tr('Contraseña')}
              autocomplete="current-password"
            />
          </label>
        </div>

        <label class="flex items-center gap-2 text-xs text-ice-300 cursor-pointer select-none">
          <input
            type="checkbox"
            checked={remember()}
            onChange={(e) => setRemember(e.currentTarget.checked)}
            class="accent-[#e5b94c] w-4 h-4"
          />
          {tr('Recordar cuenta en este equipo')}
        </label>

        <div class="flex flex-wrap gap-2 pt-2 border-t border-white/[0.06]">
          <button class="primary-button" disabled={playing() || !email()} onClick={play}>
            <Play size={14} /> {playing() ? tr('Conectando...') : tr('Jugar')}
          </button>
          <button class="secondary-button" disabled={playing() || !email() || !password()} onClick={createAccount}>
            <UserPlus size={14} /> {tr('Crear cuenta')}
          </button>
          <Show when={hasSavedPassword()}>
            <button class="quiet-button ml-auto" onClick={forgetAccount}>
              {tr('Olvidar cuenta')}
            </button>
          </Show>
        </div>
      </section>
    </div>
  );
}
