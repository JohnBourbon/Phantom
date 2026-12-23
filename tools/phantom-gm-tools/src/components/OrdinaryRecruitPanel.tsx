import { createMemo, createSignal, For, onMount, Show } from 'solid-js';
import englishNames from '../assets/ordinary-recruit-names.en.json';

const rarities = ['ssr', 'sr', 'r'] as const;
type Rarity = typeof rarities[number];
type CharacterRate = { characterId: number; percent: number | null };
type Tier = { percent: number; equalize: boolean; characters: CharacterRate[] };
type Config = Record<Rarity, Tier>;
type DraftTier = { percent: string; equalize: boolean; characters: { characterId: number; percent: string }[] };
type Draft = Record<Rarity, DraftTier>;
type Candidate = { id: number; name: string; rarity: 'SSR' | 'SR' | 'R'; basePercent: number; effectivePercent: number };
type Account = { id: number; nickname: string; playerName: string; email: string; characterCount: number };
type BannerData = { config: Config; defaults: Config; enabled: boolean; presets: Record<string, Config>; candidates: Candidate[]; warning?: string };
type AdminApi = <T>(method: string, path: string, body?: unknown) => Promise<T>;

const formatter = new Intl.NumberFormat(undefined, { maximumFractionDigits: 8 });
const format = (value: number) => formatter.format(value);
const nameFallback: Record<string, string> = englishNames;

function displayName(row: Candidate): string {
  const name = row.name?.trim();
  if (name && !/^(?:Nikke\s*#?\s*|Character[:_ ]+)?\d+$/i.test(name) && !name.startsWith('Locale_'))
    return name;
  return nameFallback[String(row.id)] ?? 'Unknown Nikke';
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
    if (row.percent === '') throw new Error(`Enter the ${key.toUpperCase()} total.`);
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
  api: AdminApi; accounts: Account[]; initialAccountId: number | null; language: string; refreshAccounts: () => void;
}) {
  const [selectedId, setSelectedId] = createSignal(props.initialAccountId);
  const [accountSearch, setAccountSearch] = createSignal('');
  const selected = createMemo(() => props.accounts.find(account => account.id === selectedId()) ?? props.accounts[0]);
  const accounts = createMemo(() => {
    const query = accountSearch().trim().toLowerCase();
    return props.accounts.filter(account => `${account.nickname} ${account.playerName} ${account.email} ${account.id}`.toLowerCase().includes(query));
  });

  return (
    <div class="space-y-4">
      <div class="flex items-start justify-between gap-3">
        <div>
          <h2 class="section-title">Ordinary Recruit</h2>
          <p class="section-subtitle">Choose an account to edit rates, preview the pool or switch presets.</p>
        </div>
        <button type="button" class="quiet-button" onClick={props.refreshAccounts}>Refresh accounts</button>
      </div>
      <div class="grid grid-cols-1 gap-4 xl:grid-cols-[minmax(210px,0.65fr)_minmax(0,1.8fr)]">
        <section class="surface-card overflow-hidden">
          <div class="border-b border-white/[0.06] p-4">
            <input class="input-field w-full" aria-label="Search accounts" placeholder="Search by nickname, email or UID"
              value={accountSearch()} onInput={event => setAccountSearch(event.currentTarget.value)} />
          </div>
          <div class="max-h-[600px] overflow-auto">
            <For each={accounts()}>{account => (
              <button type="button" class={`account-row ${selected()?.id === account.id ? 'selected' : ''}`}
                onClick={() => setSelectedId(account.id)}>
                <span class="avatar">{String(account.id).slice(-2)}</span>
                <span class="min-w-0 flex-1">
                  <b class="block truncate text-xs">{account.nickname || account.playerName}</b>
                  <small class="block truncate text-[10px] text-ice-500">{account.email} · UID {account.id}</small>
                </span>
                <small class="text-ice-500">{account.characterCount} Nikkes</small>
              </button>
            )}</For>
          </div>
        </section>
        <Show when={selected()?.id} keyed fallback={<p class="surface-card p-5">No account selected.</p>}>
          {id => <BannerEditor api={props.api} accountId={id} nickname={selected()?.nickname || selected()?.playerName || String(id)}
            language={props.language} />}
        </Show>
      </div>
    </div>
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
  const byId = createMemo(() => new Map(data()?.candidates.map(row => [row.id, displayName(row)])));
  const total = createMemo(() => rarities.reduce((sum, key) => sum + Number(draft()?.[key].percent ?? 0), 0));
  const tierRows = createMemo(() => {
    const term = query().trim().toLowerCase();
    return data()?.candidates.filter(row => row.rarity === rarity().toUpperCase() &&
      (row.basePercent > 0 || row.effectivePercent > 0 || term !== '') &&
      `${displayName(row)} ${row.id}`.toLowerCase().includes(term))
      .sort((left, right) => right.effectivePercent - left.effectivePercent || displayName(left).localeCompare(displayName(right))) ?? [];
  });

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
      setStatus(save ? 'Account banner saved.' : 'Preview updated.');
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
      setStatus('Preset saved.');
    });
  }

  function deletePreset() {
    return run(async () => {
      const result = await props.api<Pick<BannerData, 'presets'>>('DELETE',
        `${endpoint}/presets?name=${encodeURIComponent(preset())}`);
      setData(previous => previous && ({ ...previous, presets: result.presets }));
      setPreset('');
      setStatus('Preset deleted.');
    });
  }

  onMount(() => void load());

  return (
    <div class="min-w-0 space-y-4">
      <section class="surface-card space-y-4 p-5">
        <div class="flex flex-wrap items-center justify-between gap-2">
          <h3 class="section-title">{props.nickname}</h3>
          <Show when={data()}><span class="tiny-chip">Override {data()!.enabled ? 'active' : 'inactive'}</span></Show>
        </div>
        <p class="text-xs text-ice-500">Turn on Custom Ordinary Recruit in this account’s Gameplay Options. While active, this pool takes priority over the Wishlist and Sick Pulls.</p>
        <Show when={draft() && data()} fallback={<button type="button" class="secondary-button" disabled={busy()} onClick={load}>Load rates</button>}>
          <fieldset class="space-y-4" disabled={busy()}>
            <div class="grid gap-3 sm:grid-cols-3">
              <For each={rarities}>{key => (
                <div class="space-y-2">
                  <label class="block" for={`ordinary-${key}`}>{key.toUpperCase()} total (%)</label>
                  <input id={`ordinary-${key}`} class="input-field w-full" type="number" min="0" max="100" step="any"
                    value={draft()![key].percent} onInput={event => changeTier(key, row => ({ ...row, percent: event.currentTarget.value }))} />
                  <button type="button" class="secondary-button w-full" onClick={() => changeTier(key, row => ({
                    ...row, equalize: true, characters: row.characters.map(character => ({ ...character, percent: '' })),
                  }))}>Equalize {key.toUpperCase()}</button>
                  <Show when={draft()![key].equalize}>
                    <button type="button" class="quiet-button" onClick={() => changeTier(key, row => ({ ...row, equalize: false }))}>Use base weights</button>
                  </Show>
                </div>
              )}</For>
            </div>
            <p>Total <strong>{format(total())}% / 100%</strong></p>
            <div class="flex flex-wrap gap-2">
              <button type="button" class="primary-button" onClick={() => void showRates(true)}>Save account rates</button>
              <button type="button" class="secondary-button" onClick={() => void showRates(false)}>Preview</button>
              <button type="button" class="secondary-button" onClick={load}>Reload saved rates</button>
              <button type="button" class="secondary-button" onClick={() => loadDraft(data()!.defaults)}>Load default rates</button>
            </div>
            <div class="space-y-2 border-t border-white/[0.06] pt-3">
              <h4 class="font-bold">Presets</h4>
              <div class="flex flex-wrap gap-2">
                <input class="input-field flex-1" aria-label="Preset name" placeholder="Preset name" maxLength={60}
                  value={presetName()} onInput={event => setPresetName(event.currentTarget.value)} />
                <button type="button" class="secondary-button" disabled={!presetName().trim()} onClick={savePreset}>Save draft as preset</button>
              </div>
              <div class="flex flex-wrap gap-2">
                <select class="input-field flex-1" aria-label="Saved preset" value={preset()}
                  onChange={event => { setPreset(event.currentTarget.value); setPresetName(event.currentTarget.value); }}>
                  <option value="">Select a preset</option>
                  <For each={Object.keys(data()!.presets).sort()}>{name => <option value={name}>{name}</option>}</For>
                </select>
                <button type="button" class="secondary-button" disabled={!preset()} onClick={() => loadDraft(data()!.presets[preset()])}>Load into editor</button>
                <button type="button" class="primary-button" disabled={!preset()} onClick={() => void showRates(true, data()!.presets[preset()])}>Apply preset</button>
                <button type="button" class="danger-button" disabled={!preset()} onClick={deletePreset}>Delete preset</button>
              </div>
            </div>
          </fieldset>
        </Show>
        <Show when={status()}><p role={failed() ? 'alert' : 'status'} class={failed() ? 'text-red-300' : 'text-ice-300'}>{status()}</p></Show>
      </section>

      <Show when={draft() && data()}>
        <section class="surface-card space-y-3 p-5">
          <h3 class="section-title">Probability Info</h3>
          <p class="text-xs text-ice-500">Rates are percentages per pull. Fixed character rates use part of the rarity total. The rest is distributed among automatic entries. The game’s own Probability Info uses its original tables.</p>
          <fieldset class="space-y-3" disabled={busy()}>
            <div class="flex gap-2">
              <For each={rarities}>{key => <button type="button" class={rarity() === key ? 'primary-button' : 'secondary-button'}
                onClick={() => { setRarity(key); setQuery(''); }}>{key.toUpperCase()}</button>}</For>
            </div>
            <For each={draft()![rarity()].characters.map(row => row.characterId)}>{id => (
              <div class="flex flex-wrap items-center gap-2">
                <label for={`ordinary-character-${id}`} class="min-w-32 flex-1">{byId().get(id) ?? nameFallback[String(id)] ?? `Nikke #${id}`}</label>
                <input id={`ordinary-character-${id}`} class="input-field w-28" type="number" min="0" max="100" step="any"
                  placeholder="Automatic" value={draft()![rarity()].characters.find(row => row.characterId === id)?.percent ?? ''}
                  onInput={event => changeTier(rarity(), row => ({ ...row, characters: row.characters.map(character =>
                    character.characterId === id ? { ...character, percent: event.currentTarget.value } : character) }))} />
                <span>%</span>
                <button type="button" class="secondary-button" onClick={() => changeTier(rarity(), row => ({
                  ...row, characters: row.characters.filter(character => character.characterId !== id),
                }))}>Remove</button>
              </div>
            )}</For>
            <input class="input-field w-full" aria-label="Search for a Nikke" placeholder="Search all recruitable Nikkes by name or ID"
              value={query()} onInput={event => setQuery(event.currentTarget.value)} />
            <Show when={stale()}><p class="text-xs text-gold-300">Preview the draft to refresh these rates.</p></Show>
            <div class="max-h-[420px] overflow-auto">
              <table class="w-full text-left text-xs">
                <thead><tr><th scope="col">Nikke</th><th scope="col">Base</th><th scope="col">Custom</th><th scope="col"><span class="sr-only">Add to editor</span></th></tr></thead>
                <tbody><For each={tierRows()}>{row => (
                  <tr class="border-b border-white/[0.06]">
                    <td class="py-2 pr-2">{displayName(row)} <small class="text-ice-500">#{row.id}</small></td>
                    <td>{format(row.basePercent)}%</td>
                    <td>{format(row.effectivePercent)}%</td>
                    <td class="text-right"><button type="button" class="quiet-button"
                      disabled={draft()![rarity()].characters.some(character => character.characterId === row.id)}
                      aria-label={`Add ${displayName(row)} to the rate editor`}
                      onClick={() => changeTier(rarity(), tier => ({ ...tier, characters: [...tier.characters, { characterId: row.id, percent: '' }] }))}>ADD</button></td>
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
