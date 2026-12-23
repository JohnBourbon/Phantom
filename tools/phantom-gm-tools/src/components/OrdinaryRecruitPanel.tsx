import { createMemo, createSignal, For, onMount, Show } from 'solid-js';
import englishNames from '../assets/ordinary-recruit-names.en.json';
import { lang, tr } from '../i18n';

const rarities = ['ssr', 'sr', 'r'] as const;
type Rarity = typeof rarities[number];
type CharacterRate = { characterId: number; percent: number | null };
type Tier = { percent: number; equalize: boolean; characters: CharacterRate[] };
type Config = Record<Rarity, Tier>;
type DraftTier = { percent: string; equalize: boolean; characters: { characterId: number; percent: string }[] };
type Draft = Record<Rarity, DraftTier>;
type Candidate = { id: number; name: string; rarity: 'SSR' | 'SR' | 'R'; basePercent: number; effectivePercent: number };
type Account = { id: number; nickname: string; playerName: string };
type BannerData = { config: Config; defaults: Config; enabled: boolean; presets: Record<string, Config>; candidates: Candidate[]; warning?: string };
type AdminApi = <T>(method: string, path: string, body?: unknown) => Promise<T>;

const numberLocales = { es: 'es', en: 'en', ja: 'ja', zh: 'zh-CN' };
const format = (value: number) => new Intl.NumberFormat(numberLocales[lang()], { maximumFractionDigits: 8 }).format(value);
const nameFallback: Record<string, string> = englishNames;

function displayName(row: Candidate): string {
  const name = row.name?.trim();
  if (name && !/^(?:Nikke\s*#?\s*|Character[:_ ]+)?\d+$/i.test(name) && !name.startsWith('Locale_'))
    return name;
  return nameFallback[String(row.id)] ?? tr("Nikke desconocida");
}

function draftFrom(config: Config): Draft {
  const tier = (key: Rarity): DraftTier => ({
    percent: String(config[key].percent),
    equalize: config[key].equalize,
    characters: config[key].characters.map(row => ({ characterId: row.characterId, percent: String(row.percent ?? '') })),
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
  return { ssr: tier('ssr'), sr: tier('sr'), r: tier('r') };
}

export default function OrdinaryRecruitPanel(props: {
  api: AdminApi; account: Account | null; language: string;
}) {
  return (
    <Show when={props.account?.id} keyed
      fallback={<p class="surface-card p-5">{tr("Selecciona una cuenta en \"Cuentas y Monedas\"")}</p>}>
      {id => <BannerEditor api={props.api} accountId={id}
        nickname={props.account?.nickname || props.account?.playerName || String(id)} language={props.language} />}
    </Show>
  );
}

function BannerEditor(props: { api: AdminApi; accountId: number; nickname: string; language: string }) {
  const [data, setData] = createSignal<BannerData>();
  const [draft, setDraft] = createSignal<Draft>();
  const [rarity, setRarity] = createSignal<Rarity>('ssr');
  const [query, setQuery] = createSignal('');
  const [presetName, setPresetName] = createSignal('');
  const [preset, setPreset] = createSignal('');
  const [status, setStatus] = createSignal('');
  const [failed, setFailed] = createSignal(false);
  const [busy, setBusy] = createSignal(false);
  const [stale, setStale] = createSignal(false);
  const endpoint = `/adminapi/users/${props.accountId}/ordinary-recruit`;
  const localized = (path = '') => `${endpoint}${path}?lang=${encodeURIComponent(props.language)}`;
  const byId = createMemo(() => new Map(data()?.candidates.map(row => [row.id, row])));
  const total = createMemo(() => rarities.reduce((sum, key) => sum + Number(draft()?.[key].percent ?? 0), 0));
  const selectedRates = createMemo(() => draft()?.[rarity()].characters ?? []);
  const selectedIds = createMemo(() => new Set(selectedRates().map(row => row.characterId)));
  let nikkeSearch: HTMLInputElement | undefined;
  const tierRows = createMemo(() => {
    const term = query().trim().toLowerCase();
    return data()?.candidates.filter(row => row.rarity === rarity().toUpperCase() &&
      !selectedIds().has(row.id) &&
      (row.basePercent > 0 || row.effectivePercent > 0 || term !== '') &&
      `${displayName(row)} ${row.id}`.toLowerCase().includes(term))
      .sort((left, right) => right.effectivePercent - left.effectivePercent || displayName(left).localeCompare(displayName(right))) ?? [];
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
    setStale(true);
    setStatus('');
  }

  function loadDraft(config: Config) {
    setDraft(draftFrom(config));
    setStale(true);
    setStatus('');
  }

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setStatus('');
    setFailed(false);
    try { await action(); }
    catch (error) { setFailed(true); setStatus(String(error)); }
    finally { setBusy(false); }
  }

  function load() {
    return run(async () => {
      const result = await props.api<BannerData>('GET', localized());
      setData(result);
      setDraft(draftFrom(result.config));
      setStale(!!result.warning);
      if (result.warning) {
        setFailed(true);
        setStatus(result.warning);
      }
    });
  }

  function showRates(save: boolean, fromPreset?: Config) {
    return run(async () => {
      const config = fromPreset ?? configFrom(draft()!);
      const result = await props.api<BannerData>(save ? 'PUT' : 'POST', localized(save ? '' : '/preview'), config);
      setData(result);
      if (save) setDraft(draftFrom(result.config));
      setStale(false);
      setStatus(save ? "Reclutamiento de la cuenta guardado." : "Vista previa actualizada.");
    });
  }

  function savePreset() {
    return run(async () => {
      const name = presetName().trim();
      const result = await props.api<Pick<BannerData, 'presets'>>('PUT', `${endpoint}/presets`, {
        name, config: configFrom(draft()!),
      });
      setData(previous => previous && ({ ...previous, presets: result.presets }));
      setPreset(name);
      setStatus("Ajuste guardado correctamente.");
    });
  }

  function deletePreset() {
    return run(async () => {
      const result = await props.api<Pick<BannerData, 'presets'>>('DELETE',
        `${endpoint}/presets?name=${encodeURIComponent(preset())}`);
      setData(previous => previous && ({ ...previous, presets: result.presets }));
      setPreset('');
      setStatus("Ajuste eliminado.");
    });
  }

  onMount(() => void load());

  return (
    <div class="min-w-0 space-y-4">
      <section class="surface-card space-y-4 p-5">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h3 class="section-title">{props.nickname}</h3>
          <Show when={data()}><span class="tiny-chip">{data()!.enabled ? tr("Personalización activa") : tr("Personalización inactiva")}</span></Show>
        </div>
        <p class="text-xs text-ice-500">{tr("Activa el reclutamiento ordinario personalizado en las opciones de juego de esta cuenta. Mientras esté activo, tiene prioridad sobre la lista de deseos y Sick Pulls.")}</p>
        <Show when={draft() && data()} fallback={<button type="button" class="secondary-button" disabled={busy()} onClick={load}>{tr("Cargar probabilidades")}</button>}>
          <fieldset class="space-y-4" disabled={busy()}>
            <div class="grid gap-3 sm:grid-cols-3">
              <For each={rarities}>{key => (
                <div class="space-y-2">
                  <label class="block" for={`ordinary-${key}`}>{tr("Total de {tier} (%)", { tier: key.toUpperCase() })}</label>
                  <input id={`ordinary-${key}`} class="input-field w-full" type="number" min="0" max="100" step="any"
                    value={draft()![key].percent} onInput={event => changeTier(key, row => ({ ...row, percent: event.currentTarget.value }))} />
                  <button type="button" class="secondary-button w-full" onClick={() => changeTier(key, row => ({
                    ...row, equalize: true, characters: row.characters.map(character => ({ ...character, percent: '' })),
                  }))}>{tr("Igualar {tier}", { tier: key.toUpperCase() })}</button>
                  <Show when={draft()![key].equalize}>
                    <button type="button" class="quiet-button" onClick={() => changeTier(key, row => ({ ...row, equalize: false }))}>{tr("Usar la distribución original")}</button>
                  </Show>
                </div>
              )}</For>
            </div>
            <p>{tr("Total")} <strong>{format(total())}% / 100%</strong></p>
            <div class="flex flex-wrap gap-2">
              <button type="button" class="primary-button" onClick={() => void showRates(true)}>{tr("Guardar probabilidades de la cuenta")}</button>
              <button type="button" class="secondary-button" onClick={() => void showRates(false)}>{tr("Vista previa")}</button>
              <button type="button" class="secondary-button" onClick={load}>{tr("Volver a cargar probabilidades guardadas")}</button>
              <button type="button" class="secondary-button" onClick={() => loadDraft(data()!.defaults)}>{tr("Cargar probabilidades predeterminadas")}</button>
            </div>
            <div class="space-y-2 border-t border-white/[0.06] pt-3">
              <h4 class="font-bold">{tr("Ajustes preestablecidos")}</h4>
              <div class="flex flex-wrap gap-2">
                <input class="input-field flex-1" aria-label={tr("Nombre del ajuste")} placeholder={tr("Nombre del ajuste")} maxLength={60}
                  value={presetName()} onInput={event => setPresetName(event.currentTarget.value)} />
                <button type="button" class="secondary-button" disabled={!presetName().trim()} onClick={savePreset}>{tr("Guardar borrador como ajuste")}</button>
              </div>
              <div class="flex flex-wrap gap-2">
                <select class="input-field flex-1" aria-label={tr("Ajuste guardado")} value={preset()}
                  onChange={event => { setPreset(event.currentTarget.value); setPresetName(event.currentTarget.value); }}>
                  <option value="">{tr("Selecciona un ajuste")}</option>
                  <For each={Object.keys(data()!.presets).sort()}>{name => <option value={name}>{name}</option>}</For>
                </select>
                <button type="button" class="secondary-button" disabled={!preset()} onClick={() => loadDraft(data()!.presets[preset()])}>{tr("Cargar en el editor")}</button>
                <button type="button" class="primary-button" disabled={!preset()} onClick={() => void showRates(true, data()!.presets[preset()])}>{tr("Aplicar ajuste")}</button>
                <button type="button" class="danger-button" disabled={!preset()} onClick={deletePreset}>{tr("Eliminar ajuste")}</button>
              </div>
            </div>
          </fieldset>
        </Show>
        <Show when={status()}><p role={failed() ? 'alert' : 'status'} class={failed() ? 'text-red-300' : 'text-ice-300'}>{failed() ? `${tr("El servidor no pudo completar la solicitud.")} ${status()}` : tr(status())}</p></Show>
      </section>

      <Show when={draft() && data()}>
        <section class="surface-card space-y-3 p-5">
          <h3 class="section-title">{tr("Información de probabilidades")}</h3>
          <p class="text-xs text-ice-500">{tr("Los porcentajes se aplican a cada reclutamiento. Las probabilidades fijas consumen parte del total de su rareza. El resto se reparte entre las entradas automáticas. El juego muestra las probabilidades de sus tablas originales.")}</p>
          <fieldset class="space-y-3" disabled={busy()}>
            <div class="flex gap-2">
              <For each={rarities}>{key => <button type="button" class={rarity() === key ? 'primary-button' : 'secondary-button'}
                onClick={() => { setRarity(key); setQuery(''); }}>{key.toUpperCase()}</button>}</For>
            </div>
            <h4 class="font-bold">{tr("Nikkes seleccionadas ({count})", { count: selectedRates().length })}</h4>
            <div class="h-[23rem] space-y-2 overflow-auto [scrollbar-gutter:stable]">
              <For each={selectedRates().map(row => row.characterId)} fallback={<p class="text-xs text-ice-500">{tr("Añade Nikkes para editar sus probabilidades.")}</p>}>{id => (
                <div class="flex flex-wrap items-center gap-2">
                  <label for={`ordinary-character-${id}`} class="min-w-32 flex-1">{byId().has(id) ? displayName(byId().get(id)!) : nameFallback[String(id)] ?? `Nikke #${id}`}</label>
                  <input id={`ordinary-character-${id}`} class="input-field w-28" type="number" min="0" max="100" step="any"
                    placeholder={tr("Automático")} value={selectedRates().find(row => row.characterId === id)?.percent ?? ''}
                    onInput={event => changeTier(rarity(), row => ({ ...row, characters: row.characters.map(character =>
                      character.characterId === id ? { ...character, percent: event.currentTarget.value } : character) }))} />
                  <span>%</span>
                  <Show when={!stale()}>
                    <small class="text-ice-500">{tr("Probabilidad efectiva: {rate}%", { rate: format(byId().get(id)?.effectivePercent ?? 0) })}</small>
                  </Show>
                  <button type="button" class="secondary-button" onClick={() => changeTier(rarity(), row => ({
                    ...row, characters: row.characters.filter(character => character.characterId !== id),
                  }))}>{tr("Quitar")}</button>
                </div>
              )}</For>
            </div>
            <input ref={nikkeSearch} class="input-field w-full" aria-label={tr("Buscar una Nikke")} placeholder={tr("Busca por nombre o ID entre todas las Nikkes reclutables")}
              value={query()} onInput={event => setQuery(event.currentTarget.value)} />
            <p class="text-xs text-gold-300" classList={{ invisible: !stale() }}>{tr("Abre la vista previa del borrador para actualizar las probabilidades.")}</p>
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
