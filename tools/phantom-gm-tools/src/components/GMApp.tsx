import { createMemo, createSignal, For, onMount, Show } from 'solid-js';
import phantomLogo from '../assets/phantom-logo.png';
import { invoke } from '@tauri-apps/api/core';
import {
  Activity, ArrowRight, Boxes, CalendarDays, Check, Database, Gauge, KeyRound,
  LayoutDashboard, LogOut, Mail, MessageSquare, RefreshCw, Search, Server,
  ShieldCheck, Smartphone, Sparkles, Swords, Trash2, UserPlus, Users, Wifi, Wrench, X,
} from 'lucide-solid';
import { lang, languages, setLang, tr, trMsg, type Language } from '../i18n';

// The game has no Spanish text, so Spanish shows English names.
const gameLang = () => ({ es: 'en', en: 'en', ja: 'ja', zh: 'zh-CN' } as const)[lang()];
import ActivatorPanel from './ActivatorPanel';
import OrdinaryRecruitPanel from './OrdinaryRecruitPanel';
import AndroidPanel from './AndroidPanel';

type Tab = 'activator' | 'android' | 'overview' | 'accounts' | 'characters' | 'operations' | 'events' | 'standard-banner' | 'messenger';

type ServerStatus = {
  serverVersion: string;
  targetVersion: string;
  gitCommit: string;
  uptimeSeconds: number;
  accounts: number;
  jsonUsers: number;
  logLevel: string;
  logLevelValue: number;
  activeEventsCount: number;
  charactersLoaded: number;
};

type UserSummary = {
  id: number;
  email: string;
  playerName: string;
  nickname: string;
  description: string;
  isAdmin: boolean;
  isBanned: boolean;
  sickpulls: boolean;
  ordinaryRecruitEnabled?: boolean;
  unlimitedAdvise?: boolean;
  completeOutpostConstructionOnLoad?: boolean;
  completeLoginStampAttendance?: boolean;
  fixedSocialPointsOnBatchReceive?: boolean;
  characterCount: number;
  lastNormalStageCleared: number;
};

type SoloRaidSeason = { id: number; boss: string };
type CurrencyRow = { type: number; name: string; amount: number };
type CurrencyTypeOption = { value: number; name: string };

type CharacterRow = {
  csn: number;
  tid: number;
  resourceId?: number;
  costumeIndex?: number;
  name: string;
  manufacturer: string;
  level: number;
  isSynchro: boolean;
  skill1: number;
  skill2: number;
  burstSkill: number;
  grade: number;
  rarity: string;
  elementName: string;
  weaponType: string;
  gearCount: number;
};

type GearRow = {
  gearIsn: number;
  gearName: string;
  gearType: string;
  gearLevel: number;
  option1Id: number;
  option2Id: number;
  option3Id: number;
};

type CharacterDetail = {
  csn: number;
  tid: number;
  name: string;
  level: number;
  skill1: number;
  skill2: number;
  burstSkill: number;
  grade: number;
  gears: GearRow[];
  overloadOptions: Record<string, Record<string, number>>;
};

type EventBanner = { id: number; name: string; eventId: number; active: boolean };

const eventTitles: Record<number, string> = {
  40010: 'BOW-WOW PARADISE', 40011: 'CHERRY BLOSSOM', 40012: 'L.T.K. - License to Kill',
  40014: 'BUNNY X 777', 40015: "QUEEN'S ORDER", 40022: 'NYA NYA PARADISE',
  40023: 'GOLDEN SHIP', 40028: 'SCHOOL OF LOCK', 40029: 'DAZZLING CUPID',
  40030: 'A.C.P.U.! FREEZE!', 40033: 'ALONE SURVIVOR', 40036: 'NEW YEAR, NEW SWORD',
  40037: 'LION HEART', 40038: 'DIRTY BACKYARD', 40039: 'PERFECT MAID',
  40040: 'BOOMS DAY', 40043: 'KILL THE LORD', 40044: 'ONE MORE TIME',
  40047: 'D.ARK HERO', 40050: 'CLAY, MORE!', 40053: 'JUVENILE DAYS',
  40054: 'COLORLESS', 40058: 'JINX PLAYER', 40059: 'PHANTOM THIEF VS DETECTIVE',
  40060: 'LIFE AGAIN', 40063: 'SECRET GARDEN', 40066: 'FOOTSTEP, WALK, RUN',
  40068: 'WISDOM SPRING', 40069: 'ROMANTIC VALENTINE', 40072: 'FOR REST',
  40073: 'NEW FLAVOR', 40074: 'TRUE FLAVOR', 40077: 'ARCANE ARCHIVE',
  40078: 'LORD, FOR JUSTICE', 40081: 'OVER THE HORIZON', 40086: 'ABSOLUTE',
  40092: 'GO! NINJA THIEF!', 40095: 'BLANK TICKET', 40098: 'ARK GUARDIAN',
  40100: 'SIN EDITOR', 40101: 'FATAL MAID', 40104: 'ENTER HEAVEN',
  40105: '2X2 LOVE', 40107: 'GOOD WORLD', 40110: 'B-SIDE IDOL',
  40111: 'BITTER SPICE', 40116: 'PROJECT MATIS', 40120: 'GREAT VILLAIN UNION',
  40123: 'LITTLE WITCH TRICK', 40126: 'SKY ON THE ROCK',
  80200: 'BULLET X CHAINSAW', 80300: 'OVER ZONE', 80400: 'BLUEWATER ISLAND',
  80600: 'SEA, YOU, AGAIN', 80700: 'OuteR:Automata', 80800: 'RED ASH',
  80900: 'NEVERLAND', 81100: 'RE:CIPE FOR YOU', 81200: 'LAST KINGDOM',
  81300: 'GOLDEN COIN RUSH', 81400: 'BEAUTY FULL SHOT',
  81500: 'YOU CAN (NOT) EVADE', 81600: 'OLD TALES', 81700: 'ICE DRAGON SAGA',
  81900: 'EVANGELION: SECOND QUEST', 82000: 'UNBREAKABLE SPHERE',
  82100: 'EVANGELION: YOU CAN (NOT) EVADE', 82300: 'OuteR:Automata',
  82400: 'BOOM! THE GHOST!', 82500: 'COINS IN RUSH', 82600: 'REBORN EVIL',
  82700: 'GODDESS FALL', 82800: 'TERMINUS TICKET', 82900: 'EVANGELION: SECOND QUEST',
  83000: 'STAR ANIS', 83100: 'ARK RANGER', 83200: 'WAVE TO YOU',
  83300: 'PERSONA ON FRONTLINE', 83400: 'COIN RUSH SHOWDOWN',
  83500: 'MARIA-n', 83600: 'Ho Ho Hold It!',
};
type SearchItem = { id: number; name: string; resourceId?: number; costumeIndex?: number };

// Character portraits from the community Nikke-db image set, named after the game's resource id.
// Skins are si_c<resource>_<costume index>_00_s.png; the default look is si_c<resource>_00_s.png.
const portraitUrl = (resourceId?: number, costumeIndex?: number) => {
  if (!resourceId) return '';
  const skin = costumeIndex ? `_${String(costumeIndex).padStart(2, '0')}` : '';
  return `https://raw.githubusercontent.com/Nikke-db/Nikke-db.github.io/main/images/sprite/si_c${String(resourceId).padStart(3, '0')}${skin}_00_s.png`;
};

function Portrait(props: { resourceId?: number; costumeIndex?: number; fallback: string; class?: string }) {
  const [failed, setFailed] = createSignal(false);
  return (
    <Show when={props.resourceId && !failed()} fallback={<span class={`avatar ${props.class ?? ''}`}>{props.fallback}</span>}>
      <img class={`avatar portrait ${props.class ?? ''}`} src={portraitUrl(props.resourceId, props.costumeIndex)} alt="" loading="lazy" onError={() => setFailed(true)} />
    </Show>
  );
}

function StatCard(props: { icon: any; label: string; value: string; hint: string; tone: 'gold' | 'steel' | 'mint' | 'rust' }) {
  const Icon = props.icon;
  return (
    <div class="stat-card flex flex-col justify-between">
      <div class="flex items-start justify-between">
        <div class={`stat-icon ${props.tone}`}><Icon size={17} /></div>
        <div class="stat-signal"><i /><i /><i /><i /></div>
      </div>
      <div class="mt-4">
        <div class="text-[10px] font-bold uppercase tracking-[.14em] text-ice-500">{props.label}</div>
        <div class="mt-1 text-2xl font-extrabold tracking-tight text-ice-100">{props.value}</div>
        <div class="mt-1 text-[11px] text-ice-500 truncate">{props.hint}</div>
      </div>
    </div>
  );
}

export default function GMApp() {
  const T_KEYS: Record<string, string> = {"disconnected": "Sin conexión", "email": "Correo Admin", "loginTitle": "Conectar a Phantom.Server", "navAccounts": "Cuentas y Monedas", "navActivator": "Activador y Servidor", "navCharacters": "Personajes y Gear", "navEvents": "Eventos y Solo Raid", "navMessenger": "BlaBla Messenger", "navOperations": "Operaciones y Correo", "navOverview": "Resumen y Config", "noUserSelected": "Selecciona una cuenta en \"Cuentas y Monedas\"", "password": "Contraseña", "refresh": "Actualizar", "registerAdmin": "Registrar cuenta", "save": "Guardar", "serverUrl": "URL del Servidor (HTTPS)", "signIn": "Iniciar sesión", "signOut": "Cerrar sesión"};
  const t = (k: string) => tr(T_KEYS[k] ?? k);

  const [tab, setTab] = createSignal<Tab>('activator');
  const [baseUrl, setBaseUrl] = createSignal('https://127.0.0.1');
  const [token, setToken] = createSignal('');
  const [connected, setConnected] = createSignal(false);
  const [lastAction, setLastAction] = createSignal('');
  const [toast, setToast] = createSignal<{ msg: string; error: boolean } | null>(null);

  // Login / Register
  const [loginEmail, setLoginEmail] = createSignal('');
  const [loginPassword, setLoginPassword] = createSignal('');
  const [authBusy, setAuthBusy] = createSignal(false);

  // Overview / Config
  const [status, setStatus] = createSignal<ServerStatus | null>(null);
  const [logLevel, setLogLevel] = createSignal(2);
  const [logLevels, setLogLevels] = createSignal<{ value: number; name: string }[]>([]);

  // Users & Currencies
  const [users, setUsers] = createSignal<UserSummary[]>([]);
  const [userSearch, setUserSearch] = createSignal('');
  const [selectedUserId, setSelectedUserId] = createSignal<number | null>(null);
  const [currencies, setCurrencies] = createSignal<CurrencyRow[]>([]);
  const [currencyTypes, setCurrencyTypes] = createSignal<CurrencyTypeOption[]>([]);
  const [currencyTypeToAdd, setCurrencyTypeToAdd] = createSignal(1);
  const [currencyAmount, setCurrencyAmount] = createSignal(10000);
  const [newPassword, setNewPassword] = createSignal('');
  const [editNickname, setEditNickname] = createSignal('');
  const [editEmail, setEditEmail] = createSignal('');
  const [editIsAdmin, setEditIsAdmin] = createSignal(false);
  const [editIsBanned, setEditIsBanned] = createSignal(false);
  const [editOrdinaryRecruit, setEditOrdinaryRecruit] = createSignal(false);
  const [editSickpulls, setEditSickpulls] = createSignal(false);
  const [editLoginStamps, setEditLoginStamps] = createSignal(false);
  const [editUnlimitedAdvise, setEditUnlimitedAdvise] = createSignal(false);
  const [editOutpostConstruction, setEditOutpostConstruction] = createSignal(false);
  const [editFixedSocialPoints, setEditFixedSocialPoints] = createSignal(false);
  const [accountPane, setAccountPane] = createSignal<'profile' | 'mods'>('profile');

  // Characters & Overload Gear
  const [characters, setCharacters] = createSignal<CharacterRow[]>([]);
  const [charSearch, setCharSearch] = createSignal('');
  const [charDetail, setCharDetail] = createSignal<CharacterDetail | null>(null);
  const [skill1, setSkill1] = createSignal(1);
  const [skill2, setSkill2] = createSignal(1);
  const [burstSkill, setBurstSkill] = createSignal(1);
  const [gearsDraft, setGearsDraft] = createSignal<GearRow[]>([]);

  // Operations / Mail / Search
  const [cmdParam, setCmdParam] = createSignal('');
  const [mailSender, setMailSender] = createSignal('1');
  const [mailTitle, setMailTitle] = createSignal('Phantom GM');
  const [mailContent, setMailContent] = createSignal('Recompensa enviada desde Phantom GM Tools.');
  const [mailDays, setMailDays] = createSignal('30');
  const [mailAttach, setMailAttach] = createSignal('');
  const [searchType, setSearchType] = createSignal(4);
  const [searchQuery, setSearchQuery] = createSignal('');
  const [searchResults, setSearchResults] = createSignal<SearchItem[]>([]);

  // Events & Solo Raid
  const [banners, setBanners] = createSignal<EventBanner[]>([]);
  const [eventSearch, setEventSearch] = createSignal('');
  const [museumStages, setMuseumStages] = createSignal<{ id: number; name: string }[]>([]);
  const [coopEvents, setCoopEvents] = createSignal<{ id: number; name: string; boss: string }[]>([]);
  const [coopEventId, setCoopEventId] = createSignal(0);
  const [coopDay, setCoopDay] = createSignal(1);
  const [soloRaids, setSoloRaids] = createSignal<SoloRaidSeason[]>([]);
  const [soloRaidId, setSoloRaidId] = createSignal(0);
  const [soloRaidEnabled, setSoloRaidEnabled] = createSignal(true);
  const [museumStageId, setMuseumStageId] = createSignal<number>(0);
  const [museumNoLimit, setMuseumNoLimit] = createSignal(false);
  const [museumData, setMuseumData] = createSignal<any>(null);

  // Messenger
  const [messengerData, setMessengerData] = createSignal<any>(null);

  let toastTimer: ReturnType<typeof setTimeout> | undefined;
  function notify(msg: string, error = false) {
    setToast({ msg, error });
    if (!error) setLastAction(msg);
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(() => setToast(null), 4500);
  }

  async function rawApi<T>(method: string, path: string, body?: any): Promise<T> {
    return await invoke<T>('phantom_api_request', {
      baseUrl: baseUrl(),
      method,
      path,
      token: token() || null,
      body: body ?? null,
    });
  }

  // A saved admin token goes stale when it expires or the server's data is reset. On a 401,
  // log in again with the remembered Play account and retry once before reporting the error.
  async function api<T = any>(method: string, path: string, body?: any): Promise<T> {
    try {
      return await rawApi<T>(method, path, body);
    } catch (err) {
      if (!String(err).includes('401')) throw err;
      try { await invoke('clear_gm_token'); } catch {}
      const tok = await invoke<string | null>('launcher_admin_login', { baseUrl: baseUrl() }).catch(() => null);
      if (!tok) {
        setToken('');
        throw new Error(tr('La sesión de administrador caducó. Inicia sesión de nuevo.'));
      }
      setToken(tok);
      return await rawApi<T>(method, path, body);
    }
  }

  const selectedUser = createMemo(() => users().find((u) => u.id === selectedUserId()) ?? null);

  const filteredUsers = createMemo(() => {
    const q = userSearch().trim().toLowerCase();
    if (!q) return users();
    return users().filter(
      (u) =>
        u.email.toLowerCase().includes(q) ||
        u.nickname.toLowerCase().includes(q) ||
        String(u.id).includes(q)
    );
  });

  const filteredChars = createMemo(() => {
    const q = charSearch().trim().toLowerCase();
    if (!q) return characters();
    return characters().filter(
      (c) =>
        c.name.toLowerCase().includes(q) ||
        c.manufacturer.toLowerCase().includes(q) ||
        String(c.tid).includes(q)
    );
  });

  const filteredBanners = createMemo(() => {
    const q = eventSearch().trim().toLowerCase();
    if (!q) return banners();
    return banners().filter((b) => (eventTitles[b.eventId] ?? b.name).toLowerCase().includes(q) || String(b.eventId).includes(q));
  });

  onMount(async () => {
    try {
      const st = await invoke<{ settings: { apiBaseUrl: string } }>('get_activator_status');
      if (st?.settings?.apiBaseUrl) setBaseUrl(st.settings.apiBaseUrl);
    } catch {}

    void selfUpdate();
    await restoreSession();
  });

  // A published build replaces itself when a newer Release is out; local builds never do.
  async function selfUpdate() {
    try {
      const info = await invoke<{ available: boolean; name: string }>('gm_self_update_check');
      if (!info.available) return;
      notify(tr('Actualizando GM Tools a {name}…', { name: info.name }));
      await invoke('gm_self_update_apply');
    } catch (err) {
      notify(String(err), true);
    }
  }

  // Reuse the saved admin token; if there is none or it expired, log in with the account
  // remembered by the Play card (same email/password used to enter the game).
  async function restoreSession(): Promise<boolean> {
    try {
      const saved = await invoke<string | null>('load_saved_gm_token');
      if (saved) {
        setToken(saved);
        await loadInitialData();
        return true;
      }
    } catch {}
    return autoLoginFromPlayAccount();
  }

  async function autoLoginFromPlayAccount(): Promise<boolean> {
    try {
      const tok = await invoke<string | null>('launcher_admin_login', { baseUrl: baseUrl() });
      if (!tok) return false;
      setToken(tok);
      await loadInitialData();
      return true;
    } catch {
      return false;
    }
  }

  async function loadInitialData() {
    try {
      const [st, cfg, userList] = await Promise.all([
        api<ServerStatus>('GET', '/adminapi/status'),
        api<{ logLevel: number; logLevels: { value: number; name: string }[] }>('GET', '/adminapi/config'),
        api<UserSummary[]>('GET', '/adminapi/users'),
      ]);
      setStatus(st);
      setLogLevel(cfg.logLevel);
      setLogLevels(cfg.logLevels);
      setUsers(userList);
      setConnected(true);
      if (userList.length > 0 && !selectedUserId()) {
        selectUser(userList[0]);
      }
    } catch (err) {
      setConnected(false);
      throw err;
    }
  }

  async function handleLogin(e?: Event) {
    e?.preventDefault();
    setAuthBusy(true);
    try {
      const res = await api<{ ok?: boolean; OK?: boolean; token?: string; Token?: string; message?: string; Message?: string }>(
        'POST',
        '/adminapi/login',
        { username: loginEmail(), password: loginPassword() }
      );
      const tok = res.token ?? res.Token ?? '';
      const ok = res.ok ?? res.OK ?? false;
      if (!ok || !tok) {
        notify(res.message ?? res.Message ?? tr('Credenciales inválidas'), true);
        return;
      }
      setToken(tok);
      await invoke('save_gm_token', { token: tok });
      await loadInitialData();
      notify('Sesión iniciada en Phantom.Server.');
    } catch (err) {
      notify(String(err), true);
    } finally {
      setAuthBusy(false);
    }
  }

  async function handleRegister() {
    if (!loginEmail() || !loginPassword()) {
      notify('Ingresa correo y contraseña para registrar.', true);
      return;
    }
    setAuthBusy(true);
    try {
      const res = await api<{ ok?: boolean; error?: string }>('POST', '/adminapi/RegisterAccount', {
        email: loginEmail(),
        password: loginPassword(),
      });
      if (res.ok) {
        notify('Cuenta registrada correctamente.');
        if (connected()) await refreshUsers();
      } else {
        notify(res.error ?? tr('Error al registrar cuenta'), true);
      }
    } catch (err) {
      notify(String(err), true);
    } finally {
      setAuthBusy(false);
    }
  }

  async function handleLogout() {
    setToken('');
    setConnected(false);
    await invoke('clear_gm_token');
    notify('Sesión cerrada.');
  }

  async function refreshUsers() {
    try {
      const list = await api<UserSummary[]>('GET', '/adminapi/users');
      setUsers(list);
      const current = list.find((u) => u.id === selectedUserId()) ?? list[0] ?? null;
      if (current) selectUser(current);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function selectUser(u: UserSummary) {
    setSelectedUserId(u.id);
    setEditNickname(u.nickname);
    setEditEmail(u.email);
    setEditIsAdmin(u.isAdmin);
    setEditIsBanned(u.isBanned);
    setEditSickpulls(u.sickpulls);
    setEditOrdinaryRecruit(!!u.ordinaryRecruitEnabled);
    setEditUnlimitedAdvise(!!u.unlimitedAdvise);
    setEditOutpostConstruction(!!u.completeOutpostConstructionOnLoad);
    setEditLoginStamps(!!u.completeLoginStampAttendance);
    setEditFixedSocialPoints(!!u.fixedSocialPointsOnBatchReceive);
    setCharDetail(null);
    try {
      const cur = await api<{ currencies: CurrencyRow[]; availableTypes: CurrencyTypeOption[] }>(
        'GET',
        `/adminapi/users/${u.id}/currencies`
      );
      setCurrencies(cur.currencies);
      setCurrencyTypes(cur.availableTypes);
    } catch {}
  }

  async function saveUserChanges() {
    const id = selectedUserId();
    if (!id) return;
    try {
      await api('PUT', `/adminapi/users/${id}`, {
        email: editEmail(),
        nickname: editNickname(),
        isAdmin: editIsAdmin(),
        isBanned: editIsBanned(),
        sickpulls: editSickpulls(),
        ordinaryRecruitEnabled: editOrdinaryRecruit(),
        unlimitedAdvise: editUnlimitedAdvise(),
        completeOutpostConstructionOnLoad: editOutpostConstruction(),
        completeLoginStampAttendance: editLoginStamps(),
        fixedSocialPointsOnBatchReceive: editFixedSocialPoints(),
      });
      notify(`Cuenta #${id} actualizada.`);
      await refreshUsers();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function updatePassword() {
    const id = selectedUserId();
    if (!id || !newPassword()) return;
    try {
      await api('POST', `/adminapi/users/${id}/password`, { password: newPassword() });
      setNewPassword('');
      notify(`Contraseña actualizada para #${id}.`);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function deleteSelectedUser() {
    const id = selectedUserId();
    if (!id) return;
    if (!confirm(tr('¿Eliminar permanentemente al usuario #{id}?', { id }))) return;
    try {
      await api('DELETE', `/adminapi/users/${id}`);
      setSelectedUserId(null);
      notify(`Cuenta #${id} eliminada.`);
      await refreshUsers();
    } catch (err) {
      const msg = String(err).includes('logged in with')
        ? tr('No puedes eliminar la cuenta con la que has iniciado sesión.')
        : String(err);
      notify(msg, true);
    }
  }

  async function addCurrency() {
    const id = selectedUserId();
    if (!id) return;
    try {
      const res = await api<{ currencies: CurrencyRow[] }>('POST', `/adminapi/users/${id}/currencies`, {
        type: Number(currencyTypeToAdd()),
        amount: Number(currencyAmount()),
      });
      setCurrencies(res.currencies);
      notify('Moneda actualizada.');
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function loadCharacters() {
    const id = selectedUserId();
    if (!id) return;
    try {
      const res = await api<{ characters: CharacterRow[] }>('GET', `/adminapi/users/${id}/characters?lang=${gameLang()}`);
      setCharacters(res.characters);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function openCharacterDetail(csn: number) {
    const id = selectedUserId();
    if (!id) return;
    try {
      const res = await api<CharacterDetail>('GET', `/adminapi/users/${id}/characters/${csn}?lang=${gameLang()}`);
      setCharDetail(res);
      setSkill1(res.skill1);
      setSkill2(res.skill2);
      setBurstSkill(res.burstSkill);
      setGearsDraft(res.gears.map((g) => ({ ...g })));
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function saveCharacterDetail() {
    const id = selectedUserId();
    const detail = charDetail();
    if (!id || !detail) return;
    try {
      await api('PUT', `/adminapi/users/${id}/characters/${detail.csn}`, {
        skill1: Number(skill1()),
        skill2: Number(skill2()),
        burstSkill: Number(burstSkill()),
        gears: gearsDraft(),
      });
      notify(`Personaje ${detail.name} actualizado.`);
      await loadCharacters();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function runCmd(cmdName: string, p2?: string) {
    const id = selectedUserId();
    if (!id && cmdName !== 'reload-db') {
      notify('Selecciona un usuario primero.', true);
      return;
    }
    try {
      const res = await api<{ ok?: boolean; error?: string }>('POST', '/adminapi/RunCmd', {
        cmdName,
        p1: id ? String(id) : '',
        p2: p2 ?? '',
      });
      if (res.ok) notify(`Comando "${cmdName}" ejecutado.`);
      else notify(res.error ?? `Error en ${cmdName}`, true);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function sendMail() {
    const payload = `${mailSender()}|${mailTitle()}|${mailContent()}|${mailDays()}|${mailAttach()}`;
    await runCmd('send-mail', payload);
  }

  async function doSearch() {
    try {
      const res = await api<SearchItem[]>(
        'GET',
        `/adminapi/searchGameData?type=${searchType()}&q=${encodeURIComponent(searchQuery())}&lang=${gameLang()}`
      );
      setSearchResults(res.slice(0, 150));
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function loadEventsAndMuseum() {
    try {
      const [ev, stages, coop, solo] = await Promise.all([
        api<{ banners: EventBanner[] }>('GET', `/adminapi/events?lang=${gameLang()}`),
        api<{ id: number; name: string }[]>('GET', `/adminapi/soloRaidMuseum/stages?lang=${gameLang()}`),
        api<{ currentId: number; day: number; events: { id: number; name: string; boss: string }[] }>('GET', `/adminapi/coop?lang=${gameLang()}`),
        // Servers older than this option do not have it: hide the card and keep the rest working.
        api<{ currentId: number; enabled: boolean; seasons: SoloRaidSeason[] }>('GET', `/adminapi/soloRaid?lang=${gameLang()}`).catch(() => null),
      ]);
      setBanners(ev.banners);
      setCoopEvents(coop.events);
      setCoopEventId(coop.currentId);
      setCoopDay(coop.day);
      setSoloRaids(solo?.seasons ?? []);
      setSoloRaidId(solo?.currentId ?? 0);
      setSoloRaidEnabled(solo?.enabled ?? true);
      setMuseumStages(stages);
      if (stages.length > 0 && museumStageId() === 0) setMuseumStageId(stages[0].id);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function saveEvents() {
    try {
      const activeBannerIds = banners().filter((b) => b.active).map((b) => b.id);
      await api('PUT', '/adminapi/events', { activeBannerIds });
      notify(`Eventos guardados (${activeBannerIds.length} activos).`);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function saveCoop() {
    try {
      await api('POST', '/adminapi/coop', { eventId: coopEventId(), day: coopDay() });
      notify(tr('Operación coordinada guardada. Vuelve a entrar al lobby del juego.'));
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function saveSoloRaid() {
    try {
      await api('POST', '/adminapi/soloRaid', { soloRaidId: soloRaidId(), enabled: soloRaidEnabled() });
      notify(tr('Solo Raid guardado. Vuelve a entrar al lobby del juego.'));
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function activateLatestEvent() {
    try {
      await api('POST', '/adminapi/events/activate-latest');
      notify('Último evento activado.');
      await loadEventsAndMuseum();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function loadMuseumRecord() {
    const id = selectedUserId();
    if (!id || !museumStageId()) return;
    try {
      const data = await api(
        'GET',
        `/adminapi/soloRaidMuseum?userId=${id}&stageId=${museumStageId()}&noLimit=${museumNoLimit()}`
      );
      setMuseumData(data);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function resetMuseumSeason() {
    const id = selectedUserId();
    if (!id || !museumStageId()) return;
    try {
      await api('POST', '/adminapi/soloRaidMuseum/reset', { userId: id, stageId: museumStageId() });
      notify('Temporada de Solo Raid Museum reiniciada.');
      await loadMuseumRecord();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function loadMessenger() {
    const id = selectedUserId();
    if (!id) return;
    try {
      const data = await api('GET', `/adminapi/users/${id}/messenger`);
      setMessengerData(data);
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function deleteMessengerSeq(seq: number) {
    const id = selectedUserId();
    if (!id) return;
    try {
      await api('POST', `/adminapi/users/${id}/messenger/delete`, { seq });
      notify(`Mensaje #${seq} eliminado.`);
      await loadMessenger();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function restoreMessengerAudit(auditId: string) {
    const id = selectedUserId();
    if (!id) return;
    try {
      await api('POST', `/adminapi/users/${id}/messenger/restore`, { auditId });
      notify('Mensaje restaurado.');
      await loadMessenger();
    } catch (err) {
      notify(String(err), true);
    }
  }

  async function saveConfig() {
    try {
      await api('PUT', '/adminapi/config', { logLevel: Number(logLevel()) });
      notify('Configuración de log guardada.');
      await loadInitialData();
    } catch (err) {
      notify(String(err), true);
    }
  }

  function switchTab(next: Tab) {
    setTab(next);
    if (!connected()) return;
    if (next === 'characters') loadCharacters();
    if (next === 'events') loadEventsAndMuseum();
    if (next === 'messenger') loadMessenger();
  }

  const navItems: { id: Tab; label: () => string; icon: any }[] = [
    { id: 'activator', label: () => t('navActivator'), icon: Server },
    { id: 'android', label: () => tr('Android (Root / ADB)'), icon: Smartphone },
    { id: 'overview', label: () => t('navOverview'), icon: LayoutDashboard },
    { id: 'accounts', label: () => t('navAccounts'), icon: Users },
    { id: 'characters', label: () => t('navCharacters'), icon: Swords },
    { id: 'operations', label: () => t('navOperations'), icon: Boxes },
    { id: 'events', label: () => t('navEvents'), icon: CalendarDays },
    { id: 'standard-banner', label: () => tr('Reclutamiento ordinario'), icon: Sparkles },
    { id: 'messenger', label: () => t('navMessenger'), icon: MessageSquare },
  ];

  const quickCommands = [
    { cmd: 'add-all-characters', label: 'Añadir todos los personajes' },
    { cmd: 'add-all-costumes', label: 'Añadir todos los trajes' },
    { cmd: 'add-all-equipments', label: 'Añadir todo el equipamiento' },
    { cmd: 'add-all-materials', label: 'Añadir todos los materiales' },
    { cmd: 'add-all-collections', label: 'Añadir todas las colecciones' },
    { cmd: 'unlock-all-counsel-logs', label: 'Desbloquear Counsel Logs' },
    { cmd: 'unlock-all-subquest-messages', label: 'Desbloquear mensajes Subquest' },
    { cmd: 'unlock-all-skill-cutscenes', label: 'Desbloquear cinemáticas de habilidad' },
    { cmd: 'complete-all-stages', label: 'Completar toda la historia' },
    { cmd: 'complete-all-event-stages', label: 'Completar eventos' },
    { cmd: 'finish-all-tutorials', label: 'Completar tutoriales' },
    { cmd: 'reload-db', label: 'Recargar DB (reload-db)' },
  ];

  const paramCommands = [
    { cmd: 'add-character', label: 'Añadir Personaje (TID)', hint: 'Ej: 10101' },
    { cmd: 'add-item', label: 'Añadir Ítem (ID cantidad)', hint: 'Ej: 1001 500' },
    { cmd: 'set-level', label: 'Nivel de Personajes', hint: 'Ej: 200' },
    { cmd: 'set-skill-level', label: 'Nivel de Skills (1-10)', hint: 'Ej: 10' },
    { cmd: 'set-all-bond-level', label: 'Nivel de Bond', hint: 'Ej: 30' },
    { cmd: 'set-core-level', label: 'Nivel de Core (1-11)', hint: 'Ej: 11' },
    { cmd: 'skip-tower', label: 'Saltar Torre (torre piso)', hint: 'Ej: 1 100 · 1 Elysion, 2 Missilis, 3 Tetra, 4 Pilgrim, 5 Tribe' },
    { cmd: 'complete-stage', label: 'Completar historia hasta (capítulo stage)', hint: 'Ej: 5 20' },
  ];

  return (
    <div class="app-shell flex h-screen min-h-[720px] w-screen min-w-[1080px] overflow-hidden bg-ink-950 text-ice-100">
      {/* Sidebar */}
      <aside class="sidebar relative flex w-[248px] shrink-0 flex-col border-r border-white/[0.07] px-4 py-5">
        <div class="flex items-center gap-3 px-2 pb-7">
          <img
            src={phantomLogo.src}
            alt="Phantom"
            class="brand-mark size-11 rounded-xl border border-white/10 object-cover shadow-[0_0_24px_#d9a93820]"
          />
          <div>
            <div class="text-[15px] font-black tracking-[.22em] text-ice-100">PHANTOM</div>
            <div class="mt-0.5 text-[10px] font-semibold tracking-[.26em] text-gold-300">{tr('GM CONTROL')}</div>
          </div>
        </div>

        <div class="mb-2 flex items-center justify-between px-3 text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">
          <span>{tr('WORKSPACE')}</span>
          <select
            class="language-select"
            value={lang()}
            onChange={(e) => setLang(e.currentTarget.value as Language)}
          >
            <For each={languages}>{(l) => <option value={l.value}>{l.label}</option>}</For>
          </select>
        </div>

        <nav class="flex flex-col gap-1">
          <For each={navItems}>
            {(item) => {
              const Icon = item.icon;
              return (
                <button
                  onClick={() => switchTab(item.id)}
                  class={`nav-item group flex h-10 items-center gap-3 rounded-lg px-3 text-left text-[12.5px] font-semibold transition ${
                    tab() === item.id ? 'active-nav' : 'text-ice-300 hover:bg-white/[0.045] hover:text-white'
                  }`}
                >
                  <Icon size={16} strokeWidth={1.8} />
                  <span class="truncate">{item.label()}</span>
                  <Show when={tab() === item.id}>
                    <ArrowRight class="ml-auto text-gold-300" size={14} />
                  </Show>
                </button>
              );
            }}
          </For>
        </nav>

        <div class="mt-7 mb-2 px-3 text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">{tr('SERVIDOR')}</div>
        <div class="mx-1 rounded-xl border border-white/[0.07] bg-white/[0.025] p-3">
          <div class="flex items-center gap-2 text-xs font-semibold">
            <span class={`status-dot ${connected() ? 'online' : ''}`} />
            {connected() ? tr('Phantom conectado') : t('disconnected')}
          </div>
          <div class="mt-1.5 truncate pl-4 text-[11px] font-mono text-ice-500">
            {baseUrl().replace(/^https?:\/\//, '')}
          </div>
          <Show when={selectedUser()}>
            <div class="mt-2 border-t border-white/[0.06] pt-2 text-[11px] text-ice-300 truncate">
              {tr('UID:')} <span class="text-gold-300 font-mono">#{selectedUser()!.id}</span> · {selectedUser()!.nickname}
            </div>
          </Show>
        </div>

        <div class="mt-auto rounded-xl border border-white/[0.07] bg-[#181b1d] p-3.5">
          <div class="mb-1.5 flex items-center gap-2 text-xs font-bold text-ice-100">
            <Activity size={14} class="text-gold-300" /> {tr('Actividad')}
          </div>
          <p class="m-0 text-[11px] leading-relaxed text-ice-500 line-clamp-2">
            {trMsg(lastAction()) || tr('Esperando conexión con Phantom.Server...')}
          </p>
        </div>

        <div class="mt-3 flex items-center justify-between px-2 text-[10px] text-ice-500">
          <span>{tr('Phantom Build')}</span>
          <span class="font-mono">154.8.6</span>
        </div>
      </aside>

      {/* Main Canvas */}
      <main class="main-canvas relative flex min-w-0 flex-1 flex-col overflow-hidden">
        <header class="topbar flex h-[74px] shrink-0 items-center justify-between border-b border-white/[0.07] px-8">
          <div>
            <div class="text-[10px] font-bold uppercase tracking-[.2em] text-ice-500">
              {tr('Phantom Server /')} <span class="text-gold-300">{navItems.find((n) => n.id === tab())?.label()}</span>
            </div>
            <h1 class="mt-1 text-[18px] font-bold tracking-wide text-ice-100">
              {navItems.find((n) => n.id === tab())?.label()}
            </h1>
          </div>

          <div class="flex items-center gap-2.5">
            <div class="hidden items-center gap-2 rounded-lg border border-white/[0.07] bg-white/[0.025] px-3 py-2 text-[11px] font-mono text-ice-300 xl:flex">
              <Server size={13} class="text-gold-300" /> {baseUrl()}
            </div>
            <div
              class={`flex items-center gap-2 rounded-lg border px-3 py-2 text-[11px] font-bold ${
                connected()
                  ? 'border-gold-400/25 bg-gold-400/[0.08] text-gold-300'
                  : 'border-white/[0.08] bg-white/[0.025] text-ice-500'
              }`}
            >
              <Wifi size={13} />
              {connected() ? 'ONLINE' : 'OFFLINE'}
            </div>
            <Show when={connected()}>
              <button class="icon-button" title={t('signOut')} onClick={handleLogout}>
                <LogOut size={15} />
              </button>
            </Show>
          </div>
        </header>

        <div class="content-scroll flex-1 overflow-y-auto px-8 py-6">
          {/* Inline Connect Banner (just like griffin-tools-publish) */}
          <Show when={!connected() && tab() !== 'activator' && tab() !== 'android'}>
            <section class="connect-card relative mx-auto mb-6 max-w-[1040px] overflow-hidden rounded-2xl border border-gold-300/15 p-6 shadow-[0_20px_70px_#0005]">
              <div class="relative flex flex-wrap items-center justify-between gap-6">
                <div class="max-w-sm">
                  <div class="mb-2 flex items-center gap-2 text-[10px] font-bold uppercase tracking-[.2em] text-gold-300">
                    <ShieldCheck size={14} /> {tr('ACCESO ADMIN')}
                  </div>
                  <h2 class="m-0 text-lg font-bold text-ice-100">{t('loginTitle')}</h2>
                  <p class="mb-0 mt-1.5 text-xs leading-relaxed text-ice-500">
                    {tr('Inicia sesión con tu cuenta administradora de Phantom.Server. El token se guarda de forma segura en Windows Credential Manager.')}
                  </p>
                </div>

                <form class="grid flex-1 min-w-[460px] grid-cols-1 md:grid-cols-3 items-end gap-2.5" onSubmit={handleLogin}>
                  <label class="field-label">
                    {t('serverUrl')}
                    <input class="input-field w-full" value={baseUrl()} onInput={(e) => setBaseUrl(e.currentTarget.value)} />
                  </label>
                  <label class="field-label">
                    {t('email')}
                    <input class="input-field w-full" value={loginEmail()} onInput={(e) => setLoginEmail(e.currentTarget.value)} placeholder="admin@phantom.local" />
                  </label>
                  <label class="field-label">
                    {t('password')}
                    <input type="password" class="input-field w-full" value={loginPassword()} onInput={(e) => setLoginPassword(e.currentTarget.value)} />
                  </label>
                  <div class="md:col-span-3 flex gap-2 pt-1">
                    <button type="submit" class="primary-button" disabled={authBusy()}>
                      <KeyRound size={14} /> {t('signIn')}
                    </button>
                    <button type="button" class="secondary-button" disabled={authBusy()} onClick={handleRegister}>
                      <UserPlus size={14} /> {t('registerAdmin')}
                    </button>
                  </div>
                </form>
              </div>
            </section>
          </Show>

          {/* Activator Tab */}
          <Show when={tab() === 'activator'}>
            <ActivatorPanel
              onNotify={(m, e) => notify(m, !!e)}
              onSyncApiUrl={(url) => setBaseUrl(url)}
              onAccountReady={() => {
                if (!connected()) autoLoginFromPlayAccount();
              }}
            />
          </Show>

          {/* Android Root / ADB Tab */}
          <Show when={tab() === 'android'}>
            <AndroidPanel onNotify={(m, e) => notify(m, !!e)} />
          </Show>

          {/* Overview & Config */}
          <Show when={tab() === 'overview' && connected()}>
            <div class="mb-5 flex items-end justify-between">
              <div>
                <h2 class="section-title">{tr('Estado del Servidor')}</h2>
                <p class="section-subtitle">{tr('Resumen en tiempo real de Phantom.Server y nivel de logs')}</p>
              </div>
              <button class="quiet-button" onClick={() => loadInitialData().catch((e) => notify(String(e), true))}>
                <RefreshCw size={13} /> {t('refresh')}
              </button>
            </div>

            <div class="mb-6 grid grid-cols-2 lg:grid-cols-4 gap-4">
              <StatCard icon={Gauge} label={tr('Versión')} value={status()?.serverVersion ?? '—'} hint={`Target ${status()?.targetVersion ?? '154.8.6'}`} tone="gold" />
              <StatCard icon={Users} label={tr('Cuentas')} value={String(status()?.accounts ?? 0)} hint={tr('{n} Nikkes cargadas', { n: status()?.charactersLoaded ?? 0 })} tone="steel" />
              <StatCard icon={CalendarDays} label={tr('Eventos Activos')} value={String(status()?.activeEventsCount ?? 0)} hint={`Log: ${status()?.logLevel ?? 'Info'}`} tone="mint" />
              <StatCard icon={Database} label={tr('Uptime')} value={`${Math.floor((status()?.uptimeSeconds ?? 0) / 60)}m`} hint={`Commit ${status()?.gitCommit ?? 'local'}`} tone="rust" />
            </div>

            <section class="surface-card operation-card max-w-xl">
              <div class="operation-heading">
                <div class="stat-icon gold"><Wrench size={17} /></div>
                <div>
                  <h3 class="card-title">{tr('Configuración del Servidor')}</h3>
                  <p class="card-caption">{tr('Ajusta la verbosidad de logs sin reiniciar')}</p>
                </div>
                <span class="operation-number">{tr('CFG')}</span>
              </div>
              <div class="flex items-end gap-3">
                <label class="field-label flex-1">
                  {tr('Nivel de Logs')}
                  <select class="input-field w-full" value={logLevel()} onChange={(e) => setLogLevel(Number(e.currentTarget.value))}>
                    <For each={logLevels()}>{(lv) => <option value={lv.value}>{lv.name}</option>}</For>
                  </select>
                </label>
                <button class="primary-button" onClick={saveConfig}>{t('save')}</button>
              </div>
            </section>
          </Show>

          {/* Accounts & Currencies */}
          <Show when={tab() === 'accounts' && connected()}>
            <div class="mb-5 flex items-end justify-between">
              <div>
                <h2 class="section-title">{tr('Cuentas y Monedas')}</h2>
                <p class="section-subtitle">{tr('Gestiona jugadores, contraseñas, permisos y saldo de divisas')}</p>
              </div>
              <button class="quiet-button" onClick={refreshUsers}><RefreshCw size={13} /> {tr('Actualizar lista')}</button>
            </div>

            <div class="grid grid-cols-1 lg:grid-cols-[0.85fr_1.15fr] gap-4">
              <section class="surface-card overflow-hidden">
                <div class="border-b border-white/[0.06] p-4">
                  <input
                    class="input-field w-full"
                    placeholder={tr('Buscar por email, apodo o UID...')}
                    value={userSearch()}
                    onInput={(e) => setUserSearch(e.currentTarget.value)}
                  />
                  <div class="mt-2 text-[10px] text-ice-500">{tr('{count} cuentas', { count: filteredUsers().length })}</div>
                </div>
                <div class="max-h-[540px] overflow-auto">
                  <For each={filteredUsers()}>
                    {(u) => (
                      <button
                        class={`account-row ${selectedUserId() === u.id ? 'selected' : ''}`}
                        onClick={() => selectUser(u)}
                      >
                        <span class="avatar">{String(u.id).slice(-2)}</span>
                        <span class="min-w-0 flex-1">
                          <b class="block truncate text-xs text-ice-100">{u.nickname || u.playerName}</b>
                          <small class="block truncate text-[10px] text-ice-500">{u.email} · UID {u.id}</small>
                        </span>
                        <span class="text-right text-[10px]">
                          <Show when={u.isAdmin}><span class="tiny-chip !py-0.5 !px-1.5">{tr('ADMIN')}</span></Show>
                          <div class="mt-1 text-ice-500">{u.characterCount} Nikkes</div>
                        </span>
                      </button>
                    )}
                  </For>
                </div>
              </section>

              <div class="space-y-4">
                <Show when={selectedUser()} fallback={<div class="surface-card p-8 text-center text-xs text-ice-500">{t('noUserSelected')}</div>}>
                  <section class="surface-card p-5 space-y-4">
                    <div class="flex items-center justify-between border-b border-white/[0.06] pb-3">
                      <div>
                        <div class="text-[10px] font-bold uppercase tracking-[.16em] text-gold-300">{tr('PERFIL')}</div>
                        <h3 class="mt-0.5 text-base font-bold text-ice-100">{selectedUser()!.nickname} <span class="text-xs font-mono text-ice-500">#{selectedUserId()}</span></h3>
                      </div>
                      <button class="danger-button" onClick={deleteSelectedUser}>
                        <Trash2 size={13} /> {tr('Eliminar')}
                      </button>
                    </div>

                    <div class="flex gap-2">
                      <button class={accountPane() === 'profile' ? 'primary-button' : 'secondary-button'} onClick={() => setAccountPane('profile')}>{tr('Perfil')}</button>
                      <button class={accountPane() === 'mods' ? 'primary-button' : 'secondary-button'} onClick={() => setAccountPane('mods')}>{tr('Opciones de juego')}</button>
                    </div>

                    <Show when={accountPane() === 'mods'}>
                      <p class="text-xs text-ice-500">{tr('Opciones de juego de esta cuenta. Se aplican al guardar.')}</p>
                      <div class="flex flex-col gap-3 text-xs text-ice-300">
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editSickpulls()} onChange={(e) => setEditSickpulls(e.currentTarget.checked)} /> {tr('Sick Pulls (SSR)')}
                        </label>
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editOrdinaryRecruit()}
                            onChange={event => setEditOrdinaryRecruit(event.currentTarget.checked)} /> {tr('Reclutamiento ordinario personalizado')}
                        </label>
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editUnlimitedAdvise()} onChange={(e) => setEditUnlimitedAdvise(e.currentTarget.checked)} /> {tr('Consultas ilimitadas')}
                        </label>
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editOutpostConstruction()} onChange={(e) => setEditOutpostConstruction(e.currentTarget.checked)} /> {tr('Completar construcciones al cargar Outpost o Lobby')}
                        </label>
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editLoginStamps()} onChange={(e) => setEditLoginStamps(e.currentTarget.checked)} /> {tr('Todos los días de asistencia disponibles')}
                        </label>
                        <label class="flex items-center gap-2 cursor-pointer">
                          <input type="checkbox" class="accent-[#e5b94c]" checked={editFixedSocialPoints()} onChange={(e) => setEditFixedSocialPoints(e.currentTarget.checked)} /> {tr('Puntos sociales fijos al recibir en lote')}
                        </label>
                      </div>
                      <div class="pt-2 border-t border-white/[0.06]">
                        <button class="primary-button" onClick={saveUserChanges}>{tr('Guardar opciones')}</button>
                      </div>
                    </Show>

                    <Show when={accountPane() === 'profile'}>
                    <div class="grid grid-cols-2 gap-3">
                      <label class="field-label">
                        {tr('Apodo en el juego')}
                        <input class="input-field" value={editNickname()} onInput={(e) => setEditNickname(e.currentTarget.value)} />
                      </label>
                      <label class="field-label">
                        {tr('Email')}
                        <input class="input-field" value={editEmail()} onInput={(e) => setEditEmail(e.currentTarget.value)} />
                      </label>
                    </div>

                    <div class="flex flex-wrap gap-5 text-xs text-ice-300">
                      <label class="flex items-center gap-2 cursor-pointer">
                        <input type="checkbox" class="accent-[#e5b94c]" checked={editIsAdmin()} onChange={(e) => setEditIsAdmin(e.currentTarget.checked)} /> {tr('Administrador')}
                      </label>
                      <label class="flex items-center gap-2 cursor-pointer">
                        <input type="checkbox" class="accent-[#e5b94c]" checked={editIsBanned()} onChange={(e) => setEditIsBanned(e.currentTarget.checked)} /> {tr('Baneado')}
                      </label>
                    </div>

                    <div class="flex flex-wrap items-center gap-2.5 pt-2 border-t border-white/[0.06]">
                      <button class="primary-button" onClick={saveUserChanges}>{tr('Guardar Perfil')}</button>
                      <input
                        type="password"
                        class="input-field flex-1"
                        placeholder={tr('Nueva contraseña...')}
                        value={newPassword()}
                        onInput={(e) => setNewPassword(e.currentTarget.value)}
                      />
                      <button class="secondary-button" onClick={updatePassword}>{tr('Cambiar Clave')}</button>
                    </div>
                    </Show>
                  </section>

                  <section class="surface-card p-5 space-y-4">
                    <h3 class="card-title">{tr('Monedas (Currency)')}</h3>
                    <div class="flex flex-wrap gap-2">
                      <select
                        class="input-field flex-1"
                        value={currencyTypeToAdd()}
                        onChange={(e) => setCurrencyTypeToAdd(Number(e.currentTarget.value))}
                      >
                        <For each={currencyTypes()}>{(ct) => <option value={ct.value}>{ct.name} ({ct.value})</option>}</For>
                      </select>
                      <input
                        type="number"
                        class="input-field w-32"
                        value={currencyAmount()}
                        onInput={(e) => setCurrencyAmount(Number(e.currentTarget.value))}
                      />
                      <button class="primary-button" onClick={addCurrency}>{tr('Añadir')}</button>
                    </div>
                    <div class="grid grid-cols-2 sm:grid-cols-3 gap-2 max-h-52 overflow-auto">
                      <For each={currencies()}>
                        {(c) => (
                          <div class="metric-tile">
                            <span class="truncate">{c.name}</span>
                            <b>{c.amount.toLocaleString()}</b>
                          </div>
                        )}
                      </For>
                    </div>
                  </section>
                </Show>
              </div>
            </div>
          </Show>

          {/* Characters & Overload Gear */}
          <Show when={tab() === 'characters' && connected()}>
            <Show when={selectedUser()} fallback={<div class="surface-card p-8 text-center text-xs text-ice-500">{t('noUserSelected')}</div>}>
              <div class="mb-5 flex items-end justify-between">
                <div>
                  <h2 class="section-title">{tr('Personajes y Overload Gear')}</h2>
                  <p class="section-subtitle">Edita niveles de habilidades y atributos de Overload Gear para {selectedUser()!.nickname}</p>
                </div>
                <button class="quiet-button" onClick={loadCharacters}><RefreshCw size={13} /> {tr('Recargar Roster')}</button>
              </div>

              <div class="grid grid-cols-1 lg:grid-cols-[0.85fr_1.15fr] gap-4">
                <section class="surface-card overflow-hidden">
                  <div class="border-b border-white/[0.06] p-4">
                    <input
                      class="input-field w-full"
                      placeholder={tr('Filtrar por nombre, fabricante o TID...')}
                      value={charSearch()}
                      onInput={(e) => setCharSearch(e.currentTarget.value)}
                    />
                  </div>
                  <div class="max-h-[580px] overflow-auto">
                    <For each={filteredChars()}>
                      {(c) => (
                        <button
                          class={`account-row ${charDetail()?.csn === c.csn ? 'selected' : ''}`}
                          onClick={() => openCharacterDetail(c.csn)}
                        >
                          <Portrait resourceId={c.resourceId} costumeIndex={c.costumeIndex} fallback={c.rarity.slice(0, 3)} />
                          <span class="min-w-0 flex-1">
                            <b class="block truncate text-xs text-ice-100">{c.name || `TID ${c.tid}`}</b>
                            <small class="block text-[10px] text-ice-500">{c.manufacturer} · Skills {c.skill1}/{c.skill2}/{c.burstSkill} · OL {c.gearCount}</small>
                          </span>
                          <span class="font-mono text-xs font-bold text-gold-300">Lv.{c.level}</span>
                        </button>
                      )}
                    </For>
                  </div>
                </section>

                <section class="surface-card p-5 space-y-4">
                  <Show
                    when={charDetail()}
                    fallback={<div class="py-20 text-center text-xs text-ice-500">{tr('Selecciona una Nikke para editar Skills y Overload Gear.')}</div>}
                  >
                    {(detail) => (
                      <>
                        <div class="flex items-center justify-between border-b border-white/[0.06] pb-3">
                          <div>
                            <div class="text-[10px] font-bold uppercase tracking-[.16em] text-gold-300">NIKKE #{detail().tid}</div>
                            <h3 class="mt-0.5 text-base font-bold text-ice-100">{detail().name}</h3>
                          </div>
                          <button class="primary-button" onClick={saveCharacterDetail}>
                            <Check size={14} /> {tr('Guardar Cambios')}
                          </button>
                        </div>

                        <div class="grid grid-cols-3 gap-3">
                          <label class="field-label">
                            {tr('Skill 1 (1-10)')}
                            <input type="number" min="1" max="10" class="input-field" value={skill1()} onInput={(e) => setSkill1(Number(e.currentTarget.value))} />
                          </label>
                          <label class="field-label">
                            {tr('Skill 2 (1-10)')}
                            <input type="number" min="1" max="10" class="input-field" value={skill2()} onInput={(e) => setSkill2(Number(e.currentTarget.value))} />
                          </label>
                          <label class="field-label">
                            {tr('Burst (1-10)')}
                            <input type="number" min="1" max="10" class="input-field" value={burstSkill()} onInput={(e) => setBurstSkill(Number(e.currentTarget.value))} />
                          </label>
                        </div>

                        <div class="space-y-3 pt-1">
                          <div class="text-[10px] font-bold uppercase tracking-[.16em] text-ice-500">OVERLOAD GEAR ({gearsDraft().length})</div>
                          <For each={gearsDraft()}>
                            {(g, idx) => (
                              <div class="rounded-xl border border-white/[0.08] bg-[#141719] p-3.5 space-y-2.5">
                                <div class="flex items-center justify-between">
                                  <span class="text-xs font-bold text-gold-300">{g.gearType} — {g.gearName}</span>
                                  <div class="flex items-center gap-2 text-xs text-ice-500">
                                    <span>{tr('Lv')}</span>
                                    <input
                                      type="number"
                                      min="0"
                                      max="5"
                                      class="input-field w-16 !min-h-[30px] text-center"
                                      value={g.gearLevel}
                                      onInput={(e) => {
                                        const val = Number(e.currentTarget.value);
                                        setGearsDraft((prev) => prev.map((item, i) => (i === idx() ? { ...item, gearLevel: val } : item)));
                                      }}
                                    />
                                  </div>
                                </div>
                                <div class="grid grid-cols-1 md:grid-cols-3 gap-2">
                                  {(['option1Id', 'option2Id', 'option3Id'] as const).map((field, slot) => (
                                    <select
                                      class="input-field !min-h-[34px] text-[11px]"
                                      value={g[field]}
                                      onChange={(e) => {
                                        const val = Number(e.currentTarget.value);
                                        setGearsDraft((prev) => prev.map((item, i) => (i === idx() ? { ...item, [field]: val } : item)));
                                      }}
                                    >
                                      <option value={0}>Slot {slot + 1}: Ninguno</option>
                                      <For each={Object.entries(detail().overloadOptions)}>
                                        {([group, opts]) => (
                                          <optgroup label={group}>
                                            <For each={Object.entries(opts)}>
                                              {([optId, pct]) => <option value={Number(optId)}>{group} +{pct}%</option>}
                                            </For>
                                          </optgroup>
                                        )}
                                      </For>
                                    </select>
                                  ))}
                                </div>
                              </div>
                            )}
                          </For>
                        </div>
                      </>
                    )}
                  </Show>
                </section>
              </div>
            </Show>
          </Show>

          {/* Operations, Mail & ID Search */}
          <Show when={tab() === 'operations' && connected()}>
            <div class="mb-5">
              <h2 class="section-title">{tr('Operaciones, Correo y Buscador')}</h2>
              <p class="section-subtitle">{tr('Comandos rápidos del servidor, envío de correo in-game y catálogo de IDs')}</p>
            </div>

            <div class="grid grid-cols-1 lg:grid-cols-2 gap-4 mb-4">
              <section class="surface-card operation-card space-y-4">
                <div class="operation-heading">
                  <div class="stat-icon gold"><Sparkles size={17} /></div>
                  <div>
                    <h3 class="card-title">{tr('Acciones Rápidas')}</h3>
                    <p class="card-caption">Objetivo: UID #{selectedUserId() ?? '—'}</p>
                  </div>
                  <span class="operation-number">01</span>
                </div>
                <div class="grid grid-cols-2 gap-2">
                  <For each={quickCommands}>
                    {(c) => <button class="quick-row" onClick={() => runCmd(c.cmd)}>{tr(c.label)}</button>}
                  </For>
                </div>
                <div class="border-t border-white/[0.06] pt-3 space-y-2.5">
                  <label class="field-label">
                    {tr('Parámetro para comandos con argumento')}
                    <input
                      class="input-field w-full"
                      placeholder={tr('Ej: 10, 200, 1001 500...')}
                      value={cmdParam()}
                      onInput={(e) => setCmdParam(e.currentTarget.value)}
                    />
                  </label>
                  <div class="grid grid-cols-2 gap-2">
                    <For each={paramCommands}>
                      {(c) => <button class="quick-row" title={trMsg(c.hint)} onClick={() => runCmd(c.cmd, cmdParam())}>{tr(c.label)}</button>}
                    </For>
                  </div>
                </div>
              </section>

              <section class="surface-card operation-card space-y-3">
                <div class="operation-heading">
                  <div class="stat-icon steel"><Mail size={17} /></div>
                  <div>
                    <h3 class="card-title">{tr('Enviar Correo In-Game')}</h3>
                    <p class="card-caption">{tr('Soporta adjuntos opcionales al usuario seleccionado')}</p>
                  </div>
                  <span class="operation-number">02</span>
                </div>
                <div class="grid grid-cols-2 gap-2.5">
                  <label class="field-label">
                    {tr('Sender ID')}
                    <input class="input-field" value={mailSender()} onInput={(e) => setMailSender(e.currentTarget.value)} />
                  </label>
                  <label class="field-label">
                    {tr('Días de validez')}
                    <input class="input-field" value={mailDays()} onInput={(e) => setMailDays(e.currentTarget.value)} />
                  </label>
                </div>
                <label class="field-label">
                  {tr('Título')}
                  <input class="input-field" value={mailTitle()} onInput={(e) => setMailTitle(e.currentTarget.value)} />
                </label>
                <label class="field-label">
                  {tr('Contenido')}
                  <textarea class="input-field !min-h-[82px] py-2" value={mailContent()} onInput={(e) => setMailContent(e.currentTarget.value)} />
                </label>
                <label class="field-label">
                  {tr('Adjuntos (opcional)')}
                  <input class="input-field" placeholder={tr('Tipo:ID:Cantidad, … (3 = moneda, 5 = ítem). Ej: 5:1001:500')} value={mailAttach()} onInput={(e) => setMailAttach(e.currentTarget.value)} />
                </label>
                <button class="primary-button w-full mt-1" onClick={sendMail}>{tr('Enviar Correo')}</button>
              </section>
            </div>

            <section class="surface-card operation-card space-y-3">
              <div class="operation-heading !mb-2">
                <div class="stat-icon mint"><Search size={17} /></div>
                <div>
                  <h3 class="card-title">{tr('Buscador de IDs (GameData)')}</h3>
                  <p class="card-caption">{tr('Haz clic en un resultado para copiar su ID al campo de parámetro')}</p>
                </div>
                <span class="operation-number">03</span>
              </div>
              <div class="flex flex-wrap gap-2">
                <select class="input-field" value={searchType()} onChange={(e) => setSearchType(Number(e.currentTarget.value))}>
                  <option value={4}>{tr('Personajes (4)')}</option>
                  <option value={5}>{tr('Ítems / Equipos (5)')}</option>
                  <option value={6}>{tr('Frames (6)')}</option>
                  <option value={8}>{tr('BGM / Jukebox (8)')}</option>
                  <option value={10}>{tr('Live Wallpapers (10)')}</option>
                  <option value={12}>{tr('Trajes / Costumes (12)')}</option>
                </select>
                <input
                  class="input-field flex-1"
                  placeholder={tr('Nombre o ID...')}
                  value={searchQuery()}
                  onInput={(e) => setSearchQuery(e.currentTarget.value)}
                  onKeyDown={(e) => e.key === 'Enter' && doSearch()}
                />
                <button class="primary-button" onClick={doSearch}>{tr('Buscar')}</button>
              </div>
              <div class="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-4 gap-2 max-h-60 overflow-auto">
                <For each={searchResults()}>
                  {(item) => (
                    <button
                      class="metric-tile text-left hover:border-gold-400/40 cursor-pointer"
                      onClick={() => {
                        setCmdParam(String(item.id));
                        notify(`ID ${item.id} copiado al parámetro.`);
                      }}
                    >
                      <span class="flex items-center gap-2 min-w-0">
                        <Show when={item.resourceId}>
                          <Portrait resourceId={item.resourceId} costumeIndex={item.costumeIndex} fallback="" />
                        </Show>
                        <span class="min-w-0 flex flex-col">
                          <b>#{item.id}</b>
                          <span class="truncate !text-ice-300">{item.name}</span>
                        </span>
                      </span>
                    </button>
                  )}
                </For>
              </div>
            </section>
          </Show>

          <Show when={tab() === 'standard-banner' && connected()}>
            <OrdinaryRecruitPanel api={api} account={selectedUser()} language={gameLang()} server={baseUrl()} />
          </Show>

          {/* Events & Solo Raid Museum */}
          <Show when={tab() === 'events' && connected()}>
            <div class="mb-5 flex items-end justify-between">
              <div>
                <h2 class="section-title">{tr('Eventos y Solo Raid Museum')}</h2>
                <p class="section-subtitle">{tr('Activa banners de eventos y gestiona registros de Solo Raid')}</p>
              </div>
              <div class="flex gap-2">
                <button class="secondary-button" onClick={activateLatestEvent}>{tr('Activar Último')}</button>
                <button class="primary-button" onClick={saveEvents}>{tr('Guardar Eventos')}</button>
              </div>
            </div>

            <div class="grid grid-cols-1 lg:grid-cols-[1.2fr_0.8fr] gap-4">
              <section class="surface-card p-5 space-y-3">
                <input
                  class="input-field w-full"
                  placeholder={tr('Filtrar evento por nombre o ID...')}
                  value={eventSearch()}
                  onInput={(e) => setEventSearch(e.currentTarget.value)}
                />
                <div class="max-h-[520px] overflow-auto space-y-1.5">
                  <For each={filteredBanners()}>
                    {(b) => (
                      <label class="flex items-center justify-between rounded-lg border border-white/[0.07] bg-[#141719] px-3 py-2 text-xs cursor-pointer">
                        <div>
                          <span class="font-mono text-gold-300 mr-2">#{b.id}</span>
                          <span class="text-ice-100">{eventTitles[b.eventId] ?? b.name}</span>
                          <span class="text-ice-500 ml-2">(Event {b.eventId})</span>
                        </div>
                        <input
                          type="checkbox"
                          class="accent-[#e5b94c] w-4 h-4"
                          checked={b.active}
                          onChange={(e) => {
                            const checked = e.currentTarget.checked;
                            setBanners((prev) => prev.map((item) => (item.id === b.id ? { ...item, active: checked } : item)));
                          }}
                        />
                      </label>
                    )}
                  </For>
                </div>
              </section>

              <div class="space-y-4">
              <section class="surface-card p-5 space-y-3">
                <h3 class="card-title">{tr('Operación coordinada (coop)')}</h3>
                <select class="input-field w-full" value={coopEventId()} onChange={(e) => setCoopEventId(Number(e.currentTarget.value))}>
                  <For each={coopEvents()}>
                    {(c) => <option value={c.id}>{(c.boss || c.name || tr('Evento'))} (#{c.id})</option>}
                  </For>
                </select>
                <label class="flex items-center justify-between gap-2 text-xs text-ice-300">
                  <span>{tr('Día del evento (cambia las reglas especiales)')}</span>
                  <input type="number" min="1" max="30" class="input-field w-20" value={coopDay()}
                    onInput={(e) => setCoopDay(Math.min(30, Math.max(1, Number(e.currentTarget.value) || 1)))} />
                </label>
                <button class="primary-button w-full" onClick={saveCoop}>{tr('Guardar coop')}</button>
              </section>

              <Show when={soloRaids().length > 0}>
              <section class="surface-card p-5 space-y-3">
                <h3 class="card-title">{tr('Solo Raid')}</h3>
                <label class="flex items-center gap-2 text-xs text-ice-300 cursor-pointer">
                  <input type="checkbox" class="accent-[#e5b94c]" checked={soloRaidEnabled()} onChange={(e) => setSoloRaidEnabled(e.currentTarget.checked)} />
                  {tr('Solo Raid abierto')}
                </label>
                <select class="input-field w-full" disabled={!soloRaidEnabled()} value={soloRaidId()} onChange={(e) => setSoloRaidId(Number(e.currentTarget.value))}>
                  <For each={soloRaids()}>
                    {(s) => <option value={s.id} selected={s.id === soloRaidId()}>{(s.boss || tr('Temporada'))} (#{s.id})</option>}
                  </For>
                </select>
                <p class="text-xs text-ice-500">{tr('Se aplica a todas las cuentas. Cada temporada guarda su propio progreso.')}</p>
                <button class="primary-button w-full" onClick={saveSoloRaid}>{tr('Guardar Solo Raid')}</button>
              </section>
              </Show>

              <section class="surface-card p-5 space-y-3">
                <h3 class="card-title">{tr('Solo Raid Museum')}</h3>
                <select class="input-field w-full" value={museumStageId()} onChange={(e) => setMuseumStageId(Number(e.currentTarget.value))}>
                  <For each={museumStages()}>{(s) => <option value={s.id}>{s.name} (#{s.id})</option>}</For>
                </select>
                <label class="flex items-center gap-2 text-xs text-ice-300">
                  <input type="checkbox" class="accent-[#e5b94c]" checked={museumNoLimit()} onChange={(e) => setMuseumNoLimit(e.currentTarget.checked)} />
                  {tr('Modo No-Limit')}
                </label>
                <div class="flex gap-2">
                  <button class="secondary-button flex-1" onClick={loadMuseumRecord}>{tr('Cargar Registro')}</button>
                  <button class="danger-button" onClick={resetMuseumSeason}>{tr('Reiniciar')}</button>
                </div>
                <Show when={museumData()}>
                  <pre class="command-output">{JSON.stringify(museumData(), null, 2)}</pre>
                </Show>
              </section>
              </div>
            </div>
          </Show>

          {/* BlaBla Messenger */}
          <Show when={tab() === 'messenger' && connected()}>
            <Show when={selectedUser()} fallback={<div class="surface-card p-8 text-center text-xs text-ice-500">{t('noUserSelected')}</div>}>
              <div class="mb-5 flex items-end justify-between">
                <div>
                  <h2 class="section-title">{tr('BlaBla Messenger')}</h2>
                  <p class="section-subtitle">Mensajes activos y restauración de snapshots para {selectedUser()!.nickname}</p>
                </div>
                <button class="quiet-button" onClick={loadMessenger}><RefreshCw size={13} /> {tr('Cargar Mensajes')}</button>
              </div>

              <section class="surface-card p-5 space-y-4">
                <Show when={messengerData()} fallback={<div class="py-12 text-center text-xs text-ice-500">{tr('Haz clic en "Cargar Mensajes".')}</div>}>
                  {(data) => (
                    <div class="space-y-4">
                      <div class="max-h-96 overflow-auto space-y-1.5">
                        <For each={data().messages ?? data().Messages ?? []}>
                          {(m: any) => (
                            <div class="flex items-center justify-between rounded-lg border border-white/[0.07] bg-[#141719] px-3 py-2 text-xs">
                              <div>
                                <span class="font-mono text-gold-300 mr-2">Seq #{m.seq ?? m.Seq}</span>
                                <span class="text-ice-100">Group {m.groupId ?? m.GroupId}</span>
                                <span class="text-ice-500 ml-2">State: {m.state ?? m.State}</span>
                              </div>
                              <button class="danger-button !min-h-[28px] !px-2.5 text-[11px]" onClick={() => deleteMessengerSeq(m.seq ?? m.Seq)}>
                                {tr('Eliminar')}
                              </button>
                            </div>
                          )}
                        </For>
                      </div>
                      <Show when={(data().auditEntries ?? data().AuditEntries ?? []).length > 0}>
                        <div class="border-t border-white/[0.06] pt-3 space-y-1.5">
                          <div class="text-[10px] font-bold uppercase tracking-[.16em] text-ice-500">{tr('Snapshots eliminados')}</div>
                          <For each={data().auditEntries ?? data().AuditEntries ?? []}>
                            {(a: any) => (
                              <div class="flex items-center justify-between rounded-lg border border-white/[0.07] bg-[#141719] px-3 py-2 text-xs">
                                <span class="font-mono text-ice-300">{a.id ?? a.Id} — Seq #{a.seq ?? a.Seq}</span>
                                <button class="secondary-button !min-h-[28px] !px-2.5 text-[11px]" onClick={() => restoreMessengerAudit(a.id ?? a.Id)}>
                                  {tr('Restaurar')}
                                </button>
                              </div>
                            )}
                          </For>
                        </div>
                      </Show>
                    </div>
                  )}
                </Show>
              </section>
            </Show>
          </Show>
        </div>

        {/* Floating Toast */}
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
