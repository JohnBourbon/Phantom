import { createMemo, createSignal, For, onMount, Show } from 'solid-js';
import { invoke } from '@tauri-apps/api/core';
import { CircleAlert } from 'lucide-solid';
import englishNames from '../assets/ordinary-recruit-names.en.json';
import { lang, tr } from '../i18n';

const rarities = ['ssr', 'sr', 'r'] as const;
type Rarity = typeof rarities[number];
type CharacterRate = { characterId: number; percent: number | null };
type Tier = { percent: number; equalize: boolean; characters: CharacterRate[] };
type Config = Record<Rarity, Tier> & { selectedOnly?: boolean };
type DraftTier = { percent: string; equalize: boolean; characters: { characterId: number; percent: string }[] };
type Draft = Record<Rarity, DraftTier>;
type Candidate = { id: number; name: string; rarity: 'SSR' | 'SR' | 'R' };
type Account = { id: number; nickname: string; playerName: string };
type BannerData = { config: Config; enabled: boolean; presets?: Record<string, Config>; candidates: Candidate[]; supportsSelectedOnly?: boolean };
type PresetLibrary = { presets: Record<string, Config>; migratedAccounts: string[] };
type AdminApi = <T>(method: string, path: string, body?: unknown) => Promise<T>;

const numberLocales = { es: 'es', en: 'en', ja: 'ja', zh: 'zh-CN' };
const format = (value: number) => new Intl.NumberFormat(numberLocales[lang()], { maximumFractionDigits: 8 }).format(value);
const inputRate = new Intl.NumberFormat('en-US', { useGrouping: false, maximumFractionDigits: 20 });
const nameFallback: Record<string, string> = englishNames;
const presetStorageKey = 'phantom-gm.ordinaryRecruitPresets';

function readPresetLibrary(): PresetLibrary {
  const json = localStorage.getItem(presetStorageKey);
  const library = json ? JSON.parse(json) as PresetLibrary : { presets: {}, migratedAccounts: [] };
  return { ...library, presets: Object.assign(Object.create(null), library.presets) };
}

function savePresetLibrary(library: PresetLibrary) {
  localStorage.setItem(presetStorageKey, JSON.stringify(library));
}

function loadPresetLibrary(accountKey: string, legacyPresets: Record<string, Config>) {
  const library = readPresetLibrary();
  const entries = Object.entries(legacyPresets);
  if (!entries.length || library.migratedAccounts.includes(accountKey)) return library;

  for (const [name, config] of entries) {
    let label = name;
    for (let index = 2; Object.hasOwn(library.presets, label); index++) {
      if (JSON.stringify(library.presets[label]) === JSON.stringify(config)) break;
      const suffix = ` (${index})`;
      label = name.slice(0, 60 - suffix.length) + suffix;
    }
    library.presets[label] = config;
  }
  library.migratedAccounts.push(accountKey);
  savePresetLibrary(library);
  return library;
}

function displayName(row: Candidate): string {
  const name = row.name?.trim();
  if (name && !/^(?:Nikke\s*#?\s*|Character[:_ ]+)?\d+$/i.test(name) && !name.startsWith('Locale_'))
    return name;
  return nameFallback[String(row.id)] ?? tr("Nikke desconocida");
}

function draftFrom(config: Config): Draft {
  const tier = (key: Rarity): DraftTier => ({
    percent: inputRate.format(config[key].percent),
    equalize: config[key].equalize,
    characters: config[key].characters.map(row => ({
      characterId: row.characterId, percent: row.percent === null ? '' : inputRate.format(row.percent),
    })),
  });
  return { ssr: tier('ssr'), sr: tier('sr'), r: tier('r') };
}

function configFrom(draft: Draft): Config {
  const tier = (key: Rarity): Tier => {
    const row = draft[key];
    if (row.percent === '') throw new Error(tr("Introduce el total de {tier}.", { tier: key.toUpperCase() }));
    return {
      percent: Number(row.percent),
      equalize: row.equalize,
      characters: row.characters.map(rate => ({
        characterId: rate.characterId,
        percent: rate.percent === '' ? null : Number(rate.percent),
      })),
    };
  };
  return { ssr: tier('ssr'), sr: tier('sr'), r: tier('r'), selectedOnly: true };
}

function readPreset(value: unknown): Config {
  if (!value || typeof value !== 'object') throw new Error(tr("El archivo no es un ajuste válido."));
  const config = value as Partial<Config>;
  for (const key of rarities) {
    const tier = config[key];
    if (!tier || typeof tier.percent !== 'number' || typeof tier.equalize !== 'boolean' ||
      !Array.isArray(tier.characters) || tier.characters.some(row => !row || !Number.isSafeInteger(row.characterId) ||
        (row.percent !== null && typeof row.percent !== 'number'))) {
      throw new Error(tr("El archivo no es un ajuste válido."));
    }
  }
  return config as Config;
}

const rateScale = 100_000_000;

function rateUnits(text: string): number | undefined {
  if (!/^(?:\d+(?:\.\d{0,8})?|\.\d{1,8})$/.test(text)) return;
  const value = Number(text);
  if (value <= 100) return Math.round(value * rateScale);
}

function inspectTier(key: Rarity, tier: DraftTier, candidates: ReadonlyMap<number, Candidate>) {
  const name = key.toUpperCase();
  const total = rateUnits(tier.percent);
  const rates = new Map<number, number>();
  const result = { total, rates };
  if (total === undefined) return { ...result, error: tr("Introduce un total válido para {tier}.", { tier: name }) };

  const seen = new Set<number>();
  const automatic: number[] = [];
  let fixed = 0;
  for (const row of tier.characters) {
    if (seen.has(row.characterId) || candidates.get(row.characterId)?.rarity !== name)
      return { ...result, error: tr("Hay Nikkes repetidas o no disponibles en {tier}.", { tier: name }) };
    seen.add(row.characterId);
    if (row.percent === '') {
      automatic.push(row.characterId);
      continue;
    }
    const units = rateUnits(row.percent);
    if (units === undefined) return { ...result, error: tr("Introduce probabilidades válidas para {tier}.", { tier: name }) };
    rates.set(row.characterId, units / rateScale);
    fixed += units;
  }

  if (fixed > total)
    return { ...result, error: tr("Las probabilidades de {tier} superan su total.", { tier: name }) };
  if (!seen.size && total > 0)
    return { ...result, error: tr("Añade al menos una Nikke de {tier} o pon el total en 0%.", { tier: name }) };
  if (fixed < total && !automatic.length)
    return { ...result, error: tr("Completa el total de {tier} o deja un campo vacío para repartir el resto.", { tier: name }) };

  for (const id of automatic) rates.set(id, (total - fixed) / rateScale / automatic.length);
  return { ...result, error: undefined };
}

export default function OrdinaryRecruitPanel(props: {
  api: AdminApi; account: Account | null; language: string; server: string;
}) {
  return (
    <Show when={props.account?.id} keyed
      fallback={<p class="surface-card p-5">{tr("Selecciona una cuenta en \"Cuentas y Monedas\"")}</p>}>
      {id => <BannerEditor api={props.api} accountId={id} server={props.server}
        nickname={props.account?.nickname || props.account?.playerName || String(id)} language={props.language} />}
    </Show>
  );
}

function BannerEditor(props: { api: AdminApi; accountId: number; nickname: string; language: string; server: string }) {
  const [data, setData] = createSignal<BannerData>();
  const [draft, setDraft] = createSignal<Draft>();
  const [rarity, setRarity] = createSignal<Rarity>('ssr');
  const [query, setQuery] = createSignal('');
  const [presets, setPresets] = createSignal<Record<string, Config>>({});
  const [preset, setPreset] = createSignal('');
  const [presetName, setPresetName] = createSignal('');
  const [status, setStatus] = createSignal('');
  const [failed, setFailed] = createSignal(false);
  const [busy, setBusy] = createSignal(false);
  const endpoint = `/adminapi/users/${props.accountId}/ordinary-recruit`;
  const localized = () => `${endpoint}?lang=${encodeURIComponent(props.language)}`;
  const presetNames = createMemo(() => Object.keys(presets()).sort((left, right) => left.localeCompare(right)));
  const canApply = () => valid() && !!data()?.supportsSelectedOnly;
  const canSavePreset = () => valid() && !!presetName().trim();
  const byId = createMemo(() => new Map(data()?.candidates.map(row => [row.id, row])));
  const tierInfo = createMemo(() => {
    const current = draft();
    if (!current) return;
    return {
      ssr: inspectTier('ssr', current.ssr, byId()),
      sr: inspectTier('sr', current.sr, byId()),
      r: inspectTier('r', current.r, byId()),
    };
  });
  const total = createMemo(() => rarities.reduce((sum, key) => sum + (tierInfo()?.[key].total ?? 0), 0));
  const valid = () => !!tierInfo() && total() === 100 * rateScale && rarities.every(key => !tierInfo()?.[key].error);
  const selectedRates = createMemo(() => draft()?.[rarity()].characters ?? []);
  const selectedIds = createMemo(() => new Set(selectedRates().map(row => row.characterId)));
  let nikkeSearch: HTMLInputElement | undefined;
  let presetFile: HTMLInputElement | undefined;
  const tierRows = createMemo(() => {
    const term = query().trim().toLowerCase();
    return data()?.candidates.filter(row => row.rarity === rarity().toUpperCase() &&
      !selectedIds().has(row.id) &&
      `${displayName(row)} ${row.id}`.toLowerCase().includes(term))
      .sort((left, right) => displayName(left).localeCompare(displayName(right))) ?? [];
  });

  function addNikke(id: number, button: HTMLButtonElement) {
    const rows = tierRows();
    const index = rows.findIndex(row => row.id === id);
    if (index < 0) return;
    const neighbor = rows[index + 1] ?? rows[index - 1];
    const keyboardFocus = document.activeElement === button;
    changeTier(rarity(), tier => ({ ...tier, characters: [...tier.characters, { characterId: id, percent: '' }] }));
    if (keyboardFocus) {
      const next = neighbor && document.getElementById(`ordinary-add-${neighbor.id}`);
      (next || nikkeSearch)?.focus({ preventScroll: true });
    }
  }

  function changeTier(key: Rarity, update: (tier: DraftTier) => DraftTier) {
    setDraft(current => current && ({ ...current, [key]: update(current[key]) }));
    setStatus('');
  }

  function loadDraft(config: Config) {
    setDraft(draftFrom(config));
    setStatus('');
  }

  function selectPreset(name: string) {
    setPreset(name);
    setPresetName(name);
    loadDraft(name ? presets()[name] : data()!.config);
  }

  async function run(action: () => Promise<void>) {
    if (busy()) return;
    setBusy(true);
    setStatus('');
    setFailed(false);
    try { await action(); }
    catch (error) { setFailed(true); setStatus(String(error)); }
    finally { setBusy(false); }
  }

  function load(showStatus = false) {
    return run(async () => {
      const accountKey = JSON.stringify([props.server.trim().replace(/\/+$/, ''), props.accountId]);
      const result = await props.api<BannerData>('GET', localized());
      setData(result);
      selectPreset('');
      setPresets(loadPresetLibrary(accountKey, result.presets ?? {}).presets);
      if (showStatus) setStatus("Probabilidades guardadas de la cuenta recargadas.");
    });
  }

  function applyPreset() {
    return run(async () => {
      if (!canApply()) return;
      const result = await props.api<BannerData>('PUT', localized(), configFrom(draft()!));
      setData(result);
      selectPreset('');
      setStatus("Reclutamiento de la cuenta guardado.");
    });
  }

  function savePreset() {
    return run(async () => {
      if (!canSavePreset()) return;
      const name = presetName().trim();
      const library = readPresetLibrary();
      library.presets[name] = configFrom(draft()!);
      savePresetLibrary(library);
      setPresets(library.presets);
      selectPreset(name);
      setStatus("Ajuste guardado correctamente.");
    });
  }

  function deletePreset() {
    const name = preset();
    if (!name || !window.confirm(tr("¿Eliminar el ajuste «{name}»?", { name }))) return;
    return run(async () => {
      const library = readPresetLibrary();
      delete library.presets[name];
      savePresetLibrary(library);
      setPresets(library.presets);
      setPreset('');
      setPresetName('');
      setStatus("Ajuste eliminado.");
    });
  }

  function importPreset(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    return run(async () => {
      if (file.size > 128_000) throw new Error(tr("El archivo no es un ajuste válido."));
      let value: unknown;
      try { value = JSON.parse((await file.text()).replace(/^\uFEFF/, '')); }
      catch { throw new Error(tr("El archivo no es un ajuste válido.")); }
      loadDraft(readPreset(value));
      setPreset('');
      setPresetName('');
      setStatus("Ajuste importado. Pulsa Aplicar para guardarlo en la cuenta.");
    });
  }

  function exportPreset() {
    return run(async () => {
      if (!valid()) return;
      const saved = await invoke<boolean>('save_ordinary_recruit_preset', {
        json: JSON.stringify(configFrom(draft()!), null, 2),
        title: tr("Exportar JSON"),
      });
      if (saved) setStatus("Ajuste exportado.");
    });
  }

  onMount(() => void load());

  return (
    <div class="min-w-0 space-y-4">
      <section class="surface-card space-y-4 p-5">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h3 class="section-title">{props.nickname}</h3>
          <div class="flex flex-wrap items-center gap-2">
            <Show when={data()}><span class="tiny-chip">{data()!.enabled ? tr("Personalización activa") : tr("Personalización inactiva")}</span></Show>
            <button type="button" class="secondary-button" disabled={busy()} onClick={() => void load(true)}>
              {data() ? tr("Volver a cargar probabilidades guardadas") : tr("Cargar probabilidades")}
            </button>
          </div>
        </div>
        <p class="text-xs text-ice-500">{tr("Activa el reclutamiento ordinario personalizado en las opciones de juego de esta cuenta. Mientras esté activo, tiene prioridad sobre la lista de deseos y Sick Pulls.")}</p>
        <Show when={draft() && data()}>
          <fieldset class="space-y-4" disabled={busy()}>
            <div class="grid gap-3 sm:grid-cols-3">
              <For each={rarities}>{key => (
                <div class="space-y-2">
                  <label class="block" for={`ordinary-${key}`}>{tr("Total de {tier} (%)", { tier: key.toUpperCase() })}</label>
                  <input id={`ordinary-${key}`} class="input-field w-full" type="number" min="0" max="100" step="any"
                    value={draft()![key].percent} onInput={event => changeTier(key, row => ({ ...row, percent: event.currentTarget.value }))} />
                  <Show when={tierInfo()?.[key].error}>{error => (
                    <p id={`ordinary-${key}-error`} class="text-xs text-red-300" role="alert">{error()}</p>
                  )}</Show>
                </div>
              )}</For>
            </div>
            <p classList={{ 'text-red-300': total() !== 100 * rateScale }}>
              {tr("Total")} <strong>{format(total() / rateScale)}% / 100%</strong>
            </p>
            <Show when={!data()?.supportsSelectedOnly}>
              <p class="text-xs text-red-300" role="alert">{tr("Actualiza el servidor para aplicar este ajuste.")}</p>
            </Show>
            <Show when={data()?.config.selectedOnly === false && rarities.some(key => data()!.config[key].characters.length)}>
              <p class="text-xs text-gold-300">{tr("Al aplicar, el reclutamiento personalizado usará solo las Nikkes seleccionadas.")}</p>
            </Show>
            <div class="flex flex-wrap gap-2">
              <button type="button" class="primary-button" disabled={!canApply()} onClick={applyPreset}>{tr("Aplicar")}</button>
              <button type="button" class="secondary-button" onClick={() => presetFile?.click()}>{tr("Importar JSON")}</button>
              <button type="button" class="secondary-button" disabled={!valid()} onClick={exportPreset}>{tr("Exportar JSON")}</button>
              <input ref={presetFile} type="file" accept=".json,.txt,application/json,text/plain" hidden
                onChange={event => void importPreset(event.currentTarget)} />
            </div>
            <div class="space-y-2 border-t border-white/10 pt-3">
              <h4 class="font-bold">{tr("Ajustes compartidos de GM Tools")}</h4>
              <div class="flex flex-wrap items-center gap-2">
                <Show when={presetNames().length}>
                  <select class="input-field max-w-full" aria-label={tr("Ajuste guardado")} onChange={event => selectPreset(event.currentTarget.value)}>
                    <option value="" selected={!preset()}>{tr("Selecciona un ajuste")}</option>
                    <For each={presetNames()}>{name => <option value={name} selected={preset() === name}>{name}</option>}</For>
                  </select>
                  <button type="button" class="secondary-button" disabled={!preset()} onClick={deletePreset}>{tr("Eliminar ajuste")}</button>
                </Show>
                <input class="input-field min-w-0" aria-label={tr("Nombre del ajuste")} placeholder={tr("Nombre del ajuste")} maxlength={60}
                  value={presetName()} onInput={event => setPresetName(event.currentTarget.value)} />
                <button type="button" class="secondary-button" disabled={!canSavePreset()} onClick={savePreset}>
                  {Object.hasOwn(presets(), presetName().trim()) ? tr("Actualizar ajuste") : tr("Guardar borrador como ajuste")}
                </button>
              </div>
            </div>
          </fieldset>
        </Show>
        <Show when={status()}><p role={failed() ? 'alert' : 'status'} class={failed() ? 'text-red-300' : 'text-ice-300'}>{failed() ? status() : tr(status())}</p></Show>
      </section>

      <Show when={draft() && data()}>
        <section class="surface-card space-y-3 p-5">
          <h3 class="section-title">{tr("Información de probabilidades")}</h3>
          <p class="text-xs text-ice-500">{tr("Solo pueden salir las Nikkes seleccionadas. Deja campos vacíos para repartir la probabilidad restante entre ellas.")}</p>
          <fieldset class="space-y-3" disabled={busy()}>
            <div class="flex flex-wrap gap-2">
              <For each={rarities}>{key => <button type="button" class={rarity() === key ? 'primary-button' : 'secondary-button'}
                aria-pressed={rarity() === key}
                aria-describedby={tierInfo()?.[key].error ? `ordinary-${key}-error` : undefined}
                onClick={() => { setRarity(key); setQuery(''); }}>
                {key.toUpperCase()}
                <Show when={tierInfo()?.[key].error}>
                  <CircleAlert class="size-5 shrink-0 rounded-full bg-red-950 p-0.5 text-red-200" aria-hidden="true" />
                </Show>
              </button>}</For>
            </div>
            <h4 class="font-bold">{tr("Nikkes seleccionadas ({count})", { count: selectedRates().length })}</h4>
            <div class="h-[23rem] space-y-2 overflow-auto [scrollbar-gutter:stable]">
              <For each={selectedRates().map(row => row.characterId)} fallback={<p class="text-xs text-ice-500">{tr("Añade Nikkes para editar sus probabilidades.")}</p>}>{id => (
                <div class="flex flex-wrap items-center gap-2">
                  <label for={`ordinary-character-${id}`} class="min-w-32 flex-1">{byId().has(id) ? displayName(byId().get(id)!) : nameFallback[String(id)] ?? `Nikke #${id}`}</label>
                  <input id={`ordinary-character-${id}`} class="input-field w-32" type="number" min="0" max="100" step="any"
                    classList={{ '!border-red-400': !!tierInfo()?.[rarity()].error }}
                    aria-invalid={!!tierInfo()?.[rarity()].error}
                    placeholder={tierInfo()?.[rarity()].error ? '' : format(tierInfo()?.[rarity()].rates.get(id) ?? 0)}
                    value={selectedRates().find(row => row.characterId === id)?.percent ?? ''}
                    onInput={event => changeTier(rarity(), row => ({ ...row, characters: row.characters.map(character =>
                      character.characterId === id ? { ...character, percent: event.currentTarget.value } : character) }))} />
                  <span>%</span>
                  <button type="button" class="secondary-button" onClick={() => changeTier(rarity(), row => ({
                    ...row, characters: row.characters.filter(character => character.characterId !== id),
                  }))}>{tr("Quitar")}</button>
                </div>
              )}</For>
            </div>
            <input ref={nikkeSearch} class="input-field w-full" aria-label={tr("Buscar una Nikke")} placeholder={tr("Busca por nombre o ID entre todas las Nikkes reclutables")}
              value={query()} onInput={event => setQuery(event.currentTarget.value)} />
            <div class="h-72 overflow-auto [overflow-anchor:none] [scrollbar-gutter:stable]">
              <table class="w-full table-fixed text-left text-xs">
                <thead><tr><th scope="col">{tr("Nikke")}</th><th scope="col" class="w-24"><span class="sr-only">{tr("Añadir al editor")}</span></th></tr></thead>
                <tbody><For each={tierRows()} fallback={<tr><td colspan="2" class="py-3 text-ice-500">{tr("No hay Nikkes disponibles.")}</td></tr>}>{row => (
                  <tr class="border-b border-white/[0.06]">
                    <td class="truncate py-2 pr-2" title={displayName(row)}>{displayName(row)} <small class="text-ice-500">#{row.id}</small></td>
                    <td class="text-right"><button type="button" class="quiet-button" id={`ordinary-add-${row.id}`}
                      aria-label={tr("Añadir a {name} al editor de probabilidades", { name: displayName(row) })}
                      onClick={event => addNikke(row.id, event.currentTarget)}>{tr("AÑADIR")}</button></td>
                  </tr>
                )}</For></tbody>
              </table>
            </div>
          </fieldset>
        </section>
      </Show>
    </div>
  );
}
