import { createSignal, For, onCleanup, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { Check, X } from 'lucide-solid';
import phantomLogo from '../assets/phantom-logo.png';
import { lang, languages, setLang, tr, trMsg, type Language } from '../i18n';
import ActivatorPanel from './ActivatorPanel';

export default function GMApp() {
  const [toast, setToast] = createSignal<{ msg: string; error: boolean } | null>(null);
  let toastTimer: ReturnType<typeof setTimeout> | undefined;

  function notify(msg: string, error = false) {
    setToast({ msg, error });
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(() => setToast(null), 4500);
  }

  onCleanup(() => {
    if (toastTimer) clearTimeout(toastTimer);
  });

  onMount(async () => {
    try {
      const info = await invoke<{ available: boolean; name: string }>('gm_self_update_check');
      if (!info.available) return;
      notify(tr('Actualizando GM Tools a {name}…', { name: info.name }));
      await invoke('gm_self_update_apply');
    } catch (err) {
      notify(String(err), true);
    }
  });

  return (
    <div class="app-shell flex h-screen min-h-[720px] w-screen min-w-[1080px] overflow-hidden bg-ink-950 text-ice-100">
      <main class="main-canvas relative flex min-w-0 flex-1 flex-col overflow-hidden">
        <header class="topbar flex h-[74px] shrink-0 items-center justify-between border-b border-white/[0.07] px-8">
          <div class="flex items-center gap-3">
            <img src={phantomLogo.src} alt="Phantom" class="brand-mark size-11 rounded-xl border border-white/10 object-cover" />
            <h1 class="text-[18px] font-bold tracking-wide text-ice-100">PHANTOM</h1>
          </div>
          <select class="language-select" value={lang()} onChange={(e) => setLang(e.currentTarget.value as Language)}>
            <For each={languages}>{(l) => <option value={l.value}>{l.label}</option>}</For>
          </select>
        </header>
        <div class="content-scroll flex-1 overflow-y-auto px-8 py-6">
          <ActivatorPanel onNotify={notify} />
        </div>
        <Show when={toast()}>
          <div class={`toast ${toast()!.error ? 'toast-error' : ''}`}>
            <span class="toast-icon">{toast()!.error ? <X size={13} /> : <Check size={13} />}</span>
            <span class="flex-1">{trMsg(toast()!.msg)}</span>
          </div>
        </Show>
      </main>
    </div>
  );
}
