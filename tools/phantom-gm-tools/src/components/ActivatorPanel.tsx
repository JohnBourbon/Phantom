import { createSignal, onCleanup, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { tr } from '../i18n';
import { FolderOpen, Gamepad2, Play, RefreshCw, ShieldCheck, UserPlus, Zap } from 'lucide-solid';

type ActivatorSettings = {
  gameRoot: string;
  serverIp: string;
  apiBaseUrl: string;
  offlineMode: boolean;
  serverExePath: string;
  serverPort: number;
  remoteCaPem: string;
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

export default function ActivatorPanel(props: {
  onNotify: (msg: string, isError?: boolean) => void;
}) {
  const [status, setStatus] = createSignal<ActivatorStatus | null>(null);
  const [gameRoot, setGameRoot] = createSignal('C:\\NIKKE');
  const [serverIp, setServerIp] = createSignal('127.0.0.1');
  const [serverPort, setServerPort] = createSignal('443');
  const portNum = () => {
    const n = parseInt(serverPort().trim(), 10);
    return n > 0 && n < 65536 ? n : 443;
  };
  const isLoopback = (ip: string) => /^(127\.|localhost$|::1$)/i.test(ip.trim());
  // A remote server on another port is reached through GM Tools' 127.0.0.1:443 forward.
  const apiUrlFor = (ip: string, port: number) =>
    port !== 443 && !isLoopback(ip) ? 'https://127.0.0.1' : `https://${ip.trim()}`;
  let fieldsLoaded = false;
  const [offlineMode, setOfflineMode] = createSignal(false);
  const [serverExe, setServerExe] = createSignal('');
  const [busy, setBusy] = createSignal(false);

  const [email, setEmail] = createSignal('');
  const [password, setPassword] = createSignal('');
  const [remember, setRemember] = createSignal(true);
  const [hasSavedPassword, setHasSavedPassword] = createSignal(false);
  const [playing, setPlaying] = createSignal(false);

  async function refreshStatus(manual = false) {
    try {
      const s = await invoke<ActivatorStatus>('get_activator_status');
      setStatus(s);
      // Fill the fields once (and on a manual refresh) so the 1.5 s poll does not undo typing.
      if (!fieldsLoaded || manual === true) {
        fieldsLoaded = true;
        setGameRoot(s.settings.gameRoot || 'C:\\NIKKE');
        setServerIp(s.settings.serverIp || '127.0.0.1');
        setServerPort(String(s.settings.serverPort || 443));
        setOfflineMode(s.settings.offlineMode);
        setServerExe(s.settings.serverExePath || '');
      }
      if (manual === true) props.onNotify(tr('Estado actualizado.'));
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  onMount(() => {
    refreshStatus();
    invoke<{ email: string; hasPassword: boolean }>('launcher_get_account')
      .then((acc) => {
        if (acc.email) setEmail(acc.email);
        setHasSavedPassword(acc.hasPassword);
      })
      .catch(() => {});
    const timer = setInterval(() => {
      refreshStatus();
    }, 1500);
    onCleanup(() => {
      clearInterval(timer);
    });
  });

  async function pickGameFolder() {
    const picked = await invoke<string | null>('pick_folder', { title: 'Selecciona la carpeta raíz de NIKKE' });
    if (picked) {
      setGameRoot(picked);
      await saveSettingsOnly(picked, serverIp(), offlineMode(), serverExe());
    }
  }

  async function saveSettingsOnly(root: string, ip: string, offline: boolean, exe: string) {
    try {
      await invoke('save_activator_settings', {
        settings: {
          gameRoot: root,
          serverIp: ip,
          apiBaseUrl: apiUrlFor(ip, portNum()),
          offlineMode: offline,
          serverExePath: exe,
          serverPort: portNum(),
          remoteCaPem: status()?.settings.remoteCaPem ?? '',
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
        serverPort: portNum(),
      });
      props.onNotify(msg);
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    } finally {
      setBusy(false);
    }
  }

  async function importRemoteCa() {
    try {
      const msg = await invoke<string | null>('pick_remote_ca', { title: tr('Certificado del servidor remoto') });
      if (msg) props.onNotify(tr(msg));
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
    }
  }

  async function clearRemoteCa() {
    try {
      await invoke('clear_remote_ca');
      props.onNotify(tr('Certificado del servidor remoto quitado.'));
      await refreshStatus();
    } catch (err) {
      props.onNotify(String(err), true);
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

  return (
    <div>
      <div class="mb-5 flex items-end justify-between">
        <div>
          <h2 class="section-title">{tr('Inicio Rápido: Activar Juego')}</h2>
          <p class="section-subtitle">{tr('Paso 1: Activa NIKKE PC · Paso 2: Inicia sesión y juega')}</p>
        </div>
        <button class="quiet-button" onClick={() => refreshStatus(true)}>
          <RefreshCw size={13} /> {tr('Actualizar estado')}
        </button>
      </div>

      <div>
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

            <div class="grid grid-cols-[1fr_7rem] gap-2">
              <label class="field-label">
                {tr('IP del servidor Phantom (local o VPS)')}
                <input
                  class="input-field w-full"
                  value={serverIp()}
                  onInput={(e) => setServerIp(e.currentTarget.value)}
                  placeholder="127.0.0.1"
                />
              </label>
              <label class="field-label">
                {tr('Puerto')}
                <input
                  class="input-field w-full"
                  value={serverPort()}
                  onInput={(e) => setServerPort(e.currentTarget.value.replace(/[^0-9]/g, ''))}
                  placeholder="443"
                />
              </label>
            </div>
            <span class="text-[11px] text-ice-300/80 -mt-1">
              {tr('Servidor en otro equipo (Android, VPS): su IP y su puerto, por ejemplo 8443. Así juegas la misma partida en PC y en el teléfono.')}
            </span>

            <div class="flex flex-wrap items-center gap-2">
              <span class="text-xs text-ice-300">
                {tr('Certificado del servidor remoto')}:{' '}
                <b class={status()?.settings.remoteCaPem ? 'text-emerald-300' : 'text-ice-300/70'}>
                  {status()?.settings.remoteCaPem ? tr('importado') : tr('ninguno')}
                </b>
              </span>
              <button class="secondary-button !py-1 !text-xs" onClick={importRemoteCa}>
                <FolderOpen size={13} /> {tr('Importar')}
              </button>
              <Show when={status()?.settings.remoteCaPem}>
                <button class="secondary-button !py-1 !text-xs" onClick={clearRemoteCa}>
                  {tr('Quitar')}
                </button>
              </Show>
            </div>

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

      </div>

      <section class="surface-card operation-card space-y-4 mt-4">
        <div class="operation-heading">
          <div class="stat-icon gold"><Gamepad2 size={17} /></div>
          <div>
            <h3 class="card-title">{tr('Paso 2 · Jugar')}</h3>
            <p class="card-caption">
              {tr('Launcher integrado: inicia sesión en Phantom y abre NIKKE sin el launcher oficial')}
            </p>
          </div>
          <span class="operation-number">02</span>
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
