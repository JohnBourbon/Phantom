import { createEffect, createSignal, For, on, onCleanup, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { Download, FolderOpen, Play, Save, Smartphone, Upload } from 'lucide-solid';
import { tr, trMsg } from '../i18n';

type NoRootStatus = {
  app: 'none' | 'official' | 'phantom';
  version: string;
  serverRunning: boolean;
  saveCopy: boolean;
};

type DownloadInfo = {
  apk: string;
  gameVersion: string;
  size: number;
};

/** Phones without root: installs and updates the player's own Phantom APK over USB. */
export default function NoRootPanel(props: {
  adbPath: string;
  serial: string;
  onNotify: (msg: string, isError?: boolean) => void;
}) {
  const [status, setStatus] = createSignal<NoRootStatus | null>(null);
  const [apk, setApk] = createSignal(localStorage.getItem('phantom_noroot_apk') ?? '');
  const [log, setLog] = createSignal<string[]>([]);
  const [busy, setBusy] = createSignal(false);

  const device = () => ({ adbPath: props.adbPath.trim() || null, serial: props.serial });

  async function refresh() {
    if (!props.serial) return setStatus(null);
    try {
      setStatus(await invoke<NoRootStatus>('android_noroot_status', device()));
    } catch {
      setStatus(null);
    }
  }

  createEffect(on(() => [props.serial, props.adbPath], () => { void refresh(); }));
  const timer = setInterval(() => { if (!busy()) void refresh(); }, 5000);
  onCleanup(() => clearInterval(timer));

  async function pickApk() {
    const picked = await invoke<string | null>('pick_apk_file', { title: tr('Selecciona el APK de Phantom sin root') });
    if (!picked) return;
    setApk(picked);
    localStorage.setItem('phantom_noroot_apk', picked);
  }

  async function run(job: () => Promise<string>) {
    if (!props.serial) return props.onNotify(tr('Conecta un teléfono Android primero.'), true);
    setBusy(true);
    try {
      props.onNotify(await job());
    } catch (err) {
      props.onNotify(trMsg(String(err)), true);
    } finally {
      setBusy(false);
      await refresh();
    }
  }

  const readLog = async () => {
    try { setLog(await invoke<string[]>('android_phone_log')); } catch { /* ignore */ }
  };

  async function withLog<T>(job: () => Promise<T>): Promise<T> {
    setLog([]);
    const poll = setInterval(readLog, 1500);
    try {
      return await job();
    } finally {
      clearInterval(poll);
      await readLog();
    }
  }

  function installed(result: string) {
    return result === 'copied'
      ? tr('El APK está en Descargas del teléfono (Phantom-NIKKE.apk). Ábrelo allí e instálalo encima, sin desinstalar nada.')
      : tr('Phantom instalado. Tu partida y los datos del juego se conservan.');
  }

  const install = () => run(async () =>
    installed(await withLog(() => invoke<string>('android_noroot_install', { ...device(), apk: apk() }))));

  const downloadInstall = () => run(async () => {
    const info = await withLog(() => invoke<DownloadInfo>('android_noroot_download'));
    setApk(info.apk);
    localStorage.setItem('phantom_noroot_apk', info.apk);
    return installed(await withLog(() => invoke<string>('android_noroot_install', { ...device(), apk: info.apk })));
  });

  const open = () => run(async () => {
    await invoke('android_noroot_open', device());
    return tr('Phantom abierto en el teléfono.');
  });

  const saveCopy = () => run(async () =>
    tr('Copia guardada en {path}', { path: await invoke<string>('android_noroot_save_copy', device()) }));

  const phantom = () => status()?.app === 'phantom';

  return (
    <section class="surface-card operation-card space-y-4">
      <div class="operation-heading">
        <div class="stat-icon gold"><Smartphone size={17} /></div>
        <div>
          <h3 class="card-title">{tr('Phantom en un teléfono sin root')}</h3>
          <p class="card-caption">{tr('Una sola app con el juego, el servidor y GM Tools. No usa Termux ni módulos.')}</p>
        </div>
      </div>

      <div class="grid grid-cols-2 md:grid-cols-4 gap-2.5">
        <div class="metric-tile">
          <span>{tr('APP PHANTOM')}</span>
          <b class={phantom() ? '!text-mint-300' : status()?.app === 'official' ? '!text-rust-300' : '!text-ice-500'}>
            {phantom() ? tr('INSTALADO') : status()?.app === 'official' ? tr('NIKKE OFICIAL') : tr('NO')}
          </b>
        </div>
        <div class="metric-tile">
          <span>{tr('VERSIÓN DEL JUEGO')}</span>
          <b>{status()?.version || '—'}</b>
        </div>
        <div class="metric-tile">
          <span>{tr('SERVER TELÉFONO')}</span>
          <b class={status()?.serverRunning ? '!text-mint-300' : '!text-ice-500'}>
            {status()?.serverRunning ? tr('ONLINE') : tr('APAGADO')}
          </b>
        </div>
        <div class="metric-tile">
          <span>{tr('COPIA DE LA PARTIDA')}</span>
          <b class={status()?.saveCopy ? '!text-mint-300' : '!text-ice-500'}>{status()?.saveCopy ? 'OK' : tr('NO')}</b>
        </div>
      </div>

      <Show when={status()?.app === 'official'}>
        <p class="text-xs text-rust-300 leading-relaxed">
          {tr('El teléfono tiene el NIKKE oficial y los dos no pueden estar a la vez. Desinstálalo tú en el teléfono y vuelve a intentarlo.')}
        </p>
      </Show>

      <div class="grid grid-cols-[1fr_auto] items-end gap-2.5">
        <label class="field-label">
          {tr('APK de Phantom en este PC')}
          <input class="input-field" value={apk()} readOnly placeholder={tr('Elige el archivo .apk')} />
        </label>
        <button class="secondary-button" disabled={busy()} onClick={pickApk}>
          <FolderOpen size={14} /> {tr('Elegir APK')}
        </button>
      </div>

      <p class="text-[11px] text-ice-500 leading-relaxed">
        {tr('Se instala encima y conserva tu cuenta y los datos descargados. Dentro de la app puedes jugar sin internet y actualizar el servidor desde GitHub.')}
      </p>
      <p class="text-[11px] text-ice-500 leading-relaxed">
        {tr('El APK se descarga del servidor de Phantom, se unen sus partes y se comprueba su SHA-256 antes de instalarlo.')}
      </p>

      <div class="flex flex-wrap gap-2 pt-2 border-t border-white/[0.06]">
        <button class="primary-button" disabled={busy() || !props.serial || status()?.app === 'official'} onClick={downloadInstall}>
          <Download size={14} /> {phantom() ? tr('Actualizar Phantom') : tr('Descargar e instalar')}
        </button>
        <button class="secondary-button" disabled={busy() || !props.serial || !apk() || status()?.app === 'official'} onClick={install}>
          <Upload size={14} /> {phantom() ? tr('Actualizar en el teléfono') : tr('Instalar en el teléfono')}
        </button>
        <button class="secondary-button" disabled={busy() || !phantom()} onClick={open}>
          <Play size={14} /> {tr('Abrir Phantom')}
        </button>
        <button class="secondary-button" disabled={busy() || !status()?.saveCopy} onClick={saveCopy}>
          <Save size={14} /> {tr('Guardar la partida en el PC')}
        </button>
      </div>

      <Show when={log().length > 0}>
        <pre class="command-output"><For each={log()}>{(line) => `${trMsg(line)}\n`}</For></pre>
      </Show>
    </section>
  );
}
