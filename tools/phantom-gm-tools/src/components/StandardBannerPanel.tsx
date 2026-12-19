import { createMemo, createSignal, For, onMount, Show } from 'solid-js';

type Rate = { characterId: number; percent: number };
type DraftRate = { characterId: number; percent: string };
type BannerData = {
  rates: Rate[];
  ssrPercent: number;
  candidates: { id: number; name: string }[];
  pool: { id: number; name: string; rarity: string; basePercent: number; effectivePercent: number }[];
};

export default function StandardBannerPanel(props: {
  api: <T>(method: string, path: string, body?: unknown) => Promise<T>;
}) {
  const [data, setData] = createSignal<BannerData>();
  const [draft, setDraft] = createSignal<DraftRate[]>([]);
  const [candidate, setCandidate] = createSignal('');
  const [search, setSearch] = createSignal('');
  const [status, setStatus] = createSignal('');
  const [error, setError] = createSignal(false);
  const [busy, setBusy] = createSignal(false);
  const [stale, setStale] = createSignal(false);
  const endpoint = '/adminapi/standard-banner';
  const format = (value: number) => new Intl.NumberFormat(undefined, { maximumFractionDigits: 8 }).format(value);
  const names = createMemo(() => new Map(data()?.candidates.map(row => [row.id, row.name])));
  const available = createMemo(() => data()?.candidates.filter(row => !draft().some(rate => rate.characterId === row.id)) ?? []);
  const pool = createMemo(() => {
    const term = search().trim().toLowerCase();
    return data()?.pool.filter(row => `${row.name} ${row.id} ${row.rarity}`.toLowerCase().includes(term)) ?? [];
  });

  function edit(rows: DraftRate[]) {
    setDraft(rows);
    setStale(true);
    setStatus('');
  }

  async function request(action: 'load' | 'preview' | 'save') {
    setBusy(true);
    setStatus('');
    setError(false);
    try {
      const rates = draft().map(row => ({ characterId: row.characterId, percent: Number(row.percent) }));
      if (action !== 'load' && rates.some(row => !Number.isFinite(row.percent) || row.percent <= 0)) {
        throw new Error('Enter a positive percentage for each featured Nikke.');
      }
      const result = action === 'load'
        ? await props.api<BannerData>('GET', endpoint)
        : await props.api<BannerData>(action === 'preview' ? 'POST' : 'PUT',
            action === 'preview' ? `${endpoint}/preview` : endpoint, rates);
      setData(result);
      if (action === 'load') {
        setDraft(result.rates.map(row => ({ ...row, percent: String(row.percent) })));
        setCandidate('');
      }
      setStale(false);
      setStatus(action === 'save' ? 'Server settings saved.' : action === 'preview' ? 'Preview only. Save to apply.' : '');
    } catch (err) {
      setStatus(String(err));
      setError(true);
    } finally {
      setBusy(false);
    }
  }

  onMount(() => void request('load'));

  return (
    <div class="space-y-4">
      <div>
        <h2 class="section-title">Standard Recruit</h2>
        <p class="section-subtitle">Configure featured SSR Nikkes for all accounts on this server.</p>
      </div>
      <section class="surface-card p-5 space-y-3">
        <Show when={data()}>
          <p>SSR budget: <strong>{format(data()!.ssrPercent)}%</strong> per pull.</p>
          <p>Featured rates share this budget. An empty list restores the standard recruit rules.</p>
          <p>The override takes priority over Wishlist and Sick Pulls for Standard Recruit. The game client can still display its original rates.</p>
          <div class="flex flex-wrap gap-2">
            <select aria-label="Nikke to feature" class="input-field flex-1" value={candidate()}
              disabled={busy()} onChange={event => setCandidate(event.currentTarget.value)}>
              <option value="">Select a Nikke</option>
              <For each={available()}>{row => <option value={row.id}>{row.name} ({row.id})</option>}</For>
            </select>
            <button class="secondary-button" disabled={busy() || !candidate()} onClick={() => {
              const id = Number(candidate());
              if (available().some(row => row.id === id)) edit([...draft(), { characterId: id, percent: '' }]);
              setCandidate('');
            }}>Add featured Nikke</button>
          </div>
          <For each={draft().map(row => row.characterId)}>{id => (
            <div class="flex flex-wrap items-center gap-2">
              <label class="flex-1" for={`banner-rate-${id}`}>{names().get(id) ?? id}</label>
              <input id={`banner-rate-${id}`} class="input-field w-32" type="number" min="0" step="any"
                disabled={busy()} value={draft().find(row => row.characterId === id)?.percent ?? ''}
                onInput={event => edit(draft().map(row => row.characterId === id
                  ? { ...row, percent: event.currentTarget.value } : row))} />
              <span>% per pull</span>
              <button class="secondary-button" disabled={busy()}
                onClick={() => edit(draft().filter(row => row.characterId !== id))}>Remove</button>
            </div>
          )}</For>
        </Show>
        <div class="flex flex-wrap gap-2">
          <button class="secondary-button" disabled={busy()} onClick={() => void request('load')}>Reload saved settings</button>
          <button class="secondary-button" disabled={busy() || !data()} onClick={() => void request('preview')}>Preview rates</button>
          <button class="primary-button" disabled={busy() || !data()} onClick={() => void request('save')}>Save settings</button>
        </div>
        <Show when={status()}><p role={error() ? 'alert' : 'status'}>{status()}</p></Show>
      </section>
      <Show when={data()}>
        <section class="surface-card p-5 space-y-3">
          <h3 class="section-title">Recruit pool</h3>
          <p>Base rates show the standard pool before Wishlist filters.</p>
          <Show when={stale()}><p>Preview to refresh the rates after editing.</p></Show>
          <input aria-label="Filter recruit pool" class="input-field w-full" placeholder="Filter by name, rarity, or ID"
            value={search()} onInput={event => setSearch(event.currentTarget.value)} />
          <div class="max-h-[520px] overflow-auto">
            <table class="w-full text-left">
              <thead><tr><th>Nikke</th><th>Rarity</th><th>Base rate</th><th>Configured rate</th></tr></thead>
              <tbody>
                <For each={pool()}>{row => (
                  <tr><td>{row.name} ({row.id})</td><td>{row.rarity}</td>
                    <td>{format(row.basePercent)}%</td><td>{format(row.effectivePercent)}%</td></tr>
                )}</For>
              </tbody>
            </table>
          </div>
        </section>
      </Show>
    </div>
  );
}
