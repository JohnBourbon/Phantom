import { createSignal } from 'solid-js';

export type Language = 'es' | 'en' | 'ja' | 'zh';

export const languages: { value: Language; label: string }[] = [
  { value: 'es', label: 'ES' },
  { value: 'en', label: 'EN' },
  { value: 'ja', label: '日本語' },
  { value: 'zh', label: '中文' },
];

const STORAGE_KEY = 'phantom-gm.lang';

function initialLang(): Language {
  try {
    const saved = localStorage.getItem(STORAGE_KEY) as Language | null;
    if (saved && languages.some((l) => l.value === saved)) return saved;
  } catch {}
  return 'es';
}

const [lang, setLangSignal] = createSignal<Language>(initialLang());
export { lang };

export function setLang(value: Language) {
  setLangSignal(value);
  try {
    localStorage.setItem(STORAGE_KEY, value);
  } catch {}
  if (typeof document !== 'undefined') document.documentElement.lang = value;
}

/**
 * Every Spanish UI text (the source language) with its [English, Japanese, Chinese] translation.
 * `{name}` marks a value filled in at runtime; the same keys translate backend messages too.
 */
const T: Record<string, [string, string, string]> = {
  // Navigation / shell
  'Activador y Servidor': ['Activator & Server', 'アクティベーターとサーバー', '激活器与服务器'],
  'Resumen y Config': ['Overview & Config', '概要と設定', '概览与设置'],
  'Cuentas y Monedas': ['Accounts & Currency', 'アカウントと通貨', '账号与货币'],
  'Personajes y Gear': ['Characters & Gear', 'キャラクターと装備', '角色与装备'],
  'Operaciones y Correo': ['Operations & Mail', '操作とメール', '操作与邮件'],
  'Eventos y Solo Raid': ['Events & Solo Raid', 'イベントとソロレイド', '活动与单人突袭'],
  'BlaBla Messenger': ['BlaBla Messenger', 'BlaBlaメッセンジャー', 'BlaBla 信使'],
  'Conectado': ['Connected', '接続済み', '已连接'],
  'Sin conexión': ['Disconnected', '未接続', '未连接'],
  'Control del servidor, activador PC y panel GM (154.8.6)': ['Server control, PC activator & GM panel (154.8.6)', 'サーバー管理・PCアクティベーター・GMパネル (154.8.6)', '服务器控制、PC 激活器与 GM 面板 (154.8.6)'],
  'GM CONTROL': ['GM CONTROL', 'GM コントロール', 'GM 控制台'],
  'WORKSPACE': ['WORKSPACE', 'ワークスペース', '工作区'],
  'SERVIDOR': ['SERVER', 'サーバー', '服务器'],
  'Actividad': ['Activity', 'アクティビティ', '动态'],
  'Esperando conexión con Phantom.Server...': ['Waiting for Phantom.Server...', 'Phantom.Server への接続を待機中...', '正在等待连接 Phantom.Server...'],
  'Phantom Build': ['Phantom Build', 'Phantom ビルド', 'Phantom 版本'],
  'Phantom Server /': ['Phantom Server /', 'Phantom サーバー /', 'Phantom 服务器 /'],
  'ADMIN': ['ADMIN', '管理者', '管理员'],
  'PERFIL': ['PROFILE', 'プロフィール', '资料'],
  'CFG': ['CFG', '設定', '配置'],

  // Admin login
  'ACCESO ADMIN': ['ADMIN ACCESS', '管理者アクセス', '管理员登录'],
  'Conectar a Phantom.Server': ['Connect to Phantom.Server', 'Phantom.Server に接続', '连接到 Phantom.Server'],
  'Inicia sesión con tu cuenta administradora de Phantom.Server. El token se guarda de forma segura en Windows Credential Manager.': ['Sign in with your Phantom.Server admin account. The token is stored securely in Windows Credential Manager.', 'Phantom.Server の管理者アカウントでログインしてください。トークンは Windows 資格情報マネージャーに安全に保存されます。', '使用 Phantom.Server 管理员账号登录。令牌会安全地保存在 Windows 凭据管理器中。'],
  'URL del Servidor (HTTPS)': ['Server URL (HTTPS)', 'サーバー URL (HTTPS)', '服务器地址 (HTTPS)'],
  'Correo Admin': ['Admin Email', '管理者メール', '管理员邮箱'],
  'Contraseña': ['Password', 'パスワード', '密码'],
  'Iniciar sesión': ['Sign in', 'ログイン', '登录'],
  'Cerrar sesión': ['Sign out', 'ログアウト', '退出登录'],
  'Registrar cuenta': ['Register account', 'アカウント登録', '注册账号'],
  'Actualizar': ['Refresh', '更新', '刷新'],
  'Guardar': ['Save', '保存', '保存'],
  'Usuario seleccionado': ['Selected user', '選択中のユーザー', '已选用户'],
  'Selecciona una cuenta en "Cuentas y Monedas"': ['Select an account in "Accounts & Currency"', '「アカウントと通貨」でアカウントを選択してください', '请在“账号与货币”中选择一个账号'],

  // Overview
  'Estado del Servidor': ['Server Status', 'サーバー状態', '服务器状态'],
  'Resumen en tiempo real de Phantom.Server y nivel de logs': ['Live overview of Phantom.Server and log level', 'Phantom.Server のリアルタイム概要とログレベル', 'Phantom.Server 实时概览与日志级别'],
  'Uptime': ['Uptime', '稼働時間', '运行时间'],
  'Versión': ['Version', 'バージョン', '版本'],
  'Cuentas': ['Accounts', 'アカウント', '账号'],
  'Eventos Activos': ['Active Events', '開催中のイベント', '进行中的活动'],
  '{n} Nikkes cargadas': ['{n} Nikkes loaded', '{n} 体のニケを読み込み済み', '已加载 {n} 名妮姬'],
  'Configuración del Servidor': ['Server Configuration', 'サーバー設定', '服务器配置'],
  'Ajusta la verbosidad de logs sin reiniciar': ['Adjust log verbosity without restarting', '再起動せずにログの詳細度を調整', '无需重启即可调整日志详细程度'],
  'Nivel de Logs': ['Log Level', 'ログレベル', '日志级别'],
  'Guardar Cambios': ['Save Changes', '変更を保存', '保存更改'],

  // Accounts
  'Gestiona jugadores, contraseñas, permisos y saldo de divisas': ['Manage players, passwords, permissions and currency balances', 'プレイヤー・パスワード・権限・通貨残高を管理', '管理玩家、密码、权限与货币余额'],
  'Buscar por email, apodo o UID...': ['Search by email, nickname or UID...', 'メール・ニックネーム・UID で検索...', '按邮箱、昵称或 UID 搜索...'],
  'Actualizar lista': ['Refresh list', 'リストを更新', '刷新列表'],
  'Apodo en el juego': ['In-game nickname', 'ゲーム内ニックネーム', '游戏内昵称'],
  'Email': ['Email', 'メール', '邮箱'],
  'Administrador': ['Administrator', '管理者', '管理员'],
  'Baneado': ['Banned', 'BAN 済み', '已封禁'],
  'Todos los días de asistencia disponibles': ['All Login Stamp days available', 'ログインスタンプの全日程を受取可能にする', '签到活动全部天数可领取'],
  'Sick Pulls (SSR)': ['Sick Pulls (SSR)', '神引き (SSR)', '欧皇抽卡 (SSR)'],
  'Consultas ilimitadas': ['Unlimited Advise', '相談無制限', '无限咨询'],
  'Opciones de juego': ['Gameplay options', 'ゲームオプション', '游戏选项'],
  'Guardar opciones': ['Save options', 'オプションを保存', '保存选项'],
  'Opciones de juego de esta cuenta. Se aplican al guardar.': ['Gameplay options for this account. Applied when you save.', 'このアカウントのゲームオプション。保存すると適用されます。', '此账号的游戏选项。保存后生效。'],
  'Puerto': ['Port', 'ポート', '端口'],
  'Servidor en otro equipo (Android, VPS): su IP y su puerto, por ejemplo 8443. Así juegas la misma partida en PC y en el teléfono.': ['Server on another device (Android, VPS): its IP and port, e.g. 8443. This way you play the same save on PC and phone.', '別の端末のサーバー（Android、VPS）：IPとポート（例：8443）。PCとスマホで同じデータを遊べます。', '其他设备上的服务器（Android、VPS）：填写其 IP 和端口，例如 8443。这样即可在 PC 和手机上玩同一份存档。'],
  'Certificado del servidor remoto': ['Remote server certificate', 'リモートサーバーの証明書', '远程服务器证书'],
  'importado': ['imported', 'インポート済み', '已导入'],
  'ninguno': ['none', 'なし', '无'],
  'Importar': ['Import', 'インポート', '导入'],
  'Quitar': ['Remove', '削除', '移除'],
  'Certificado del servidor remoto quitado.': ['Remote server certificate removed.', 'リモートサーバーの証明書を削除しました。', '已移除远程服务器证书。'],
  'Certificado del servidor importado. Pulsa Activar Phantom para aplicarlo.': ['Server certificate imported. Press Activate Phantom to apply it.', 'サーバー証明書をインポートしました。「Phantom を有効化」を押して適用してください。', '已导入服务器证书。点击“启用 Phantom”以应用。'],
  'Perfil': ['Profile', 'プロフィール', '资料'],
  'Guardar Perfil': ['Save Profile', 'プロフィールを保存', '保存资料'],
  'Nueva contraseña...': ['New password...', '新しいパスワード...', '新密码...'],
  'Cambiar Clave': ['Change Password', 'パスワード変更', '修改密码'],
  'Eliminar': ['Delete', '削除', '删除'],
  'Monedas (Currency)': ['Currency', '通貨', '货币'],
  'Añadir': ['Add', '追加', '添加'],
  'UID:': ['UID:', 'UID:', 'UID:'],
  '¿Eliminar permanentemente al usuario #{id}?': ['Permanently delete user #{id}?', 'ユーザー #{id} を完全に削除しますか？', '确定永久删除用户 #{id} 吗？'],

  // Characters
  'Personajes y Overload Gear': ['Characters & Overload Gear', 'キャラクターとオーバーロード装備', '角色与超载装备'],
  'Filtrar por nombre, fabricante o TID...': ['Filter by name, manufacturer or TID...', '名前・企業・TID で絞り込み...', '按名称、企业或 TID 筛选...'],
  'Recargar Roster': ['Reload Roster', 'ロスターを再読み込み', '重新加载角色列表'],
  'Selecciona una Nikke para editar Skills y Overload Gear.': ['Select a Nikke to edit Skills and Overload Gear.', 'スキルとオーバーロード装備を編集するニケを選択してください。', '选择一名妮姬以编辑技能与超载装备。'],
  'Lv': ['Lv', 'Lv', '等级'],
  'Skill 1 (1-10)': ['Skill 1 (1-10)', 'スキル1 (1-10)', '技能 1 (1-10)'],
  'Skill 2 (1-10)': ['Skill 2 (1-10)', 'スキル2 (1-10)', '技能 2 (1-10)'],
  'Burst (1-10)': ['Burst (1-10)', 'バースト (1-10)', '爆裂 (1-10)'],

  // Operations
  'Operaciones, Correo y Buscador': ['Operations, Mail & Search', '操作・メール・検索', '操作、邮件与搜索'],
  'Comandos rápidos del servidor, envío de correo in-game y catálogo de IDs': ['Quick server commands, in-game mail and ID catalog', 'サーバーのクイックコマンド、ゲーム内メール送信、ID カタログ', '服务器快捷命令、游戏内邮件与 ID 目录'],
  'Acciones Rápidas': ['Quick Actions', 'クイック操作', '快捷操作'],
  'Parámetro para comandos con argumento': ['Parameter for commands with an argument', '引数付きコマンド用のパラメーター', '带参数命令的参数'],
  'Ej: 10, 200, 1001 500...': ['E.g. 10, 200, 1001 500...', '例: 10, 200, 1001 500...', '例如：10、200、1001 500...'],
  'Añadir todos los personajes': ['Add all characters', '全キャラクターを追加', '添加全部角色'],
  'Añadir todos los trajes': ['Add all costumes', '全コスチュームを追加', '添加全部服装'],
  'Añadir todo el equipamiento': ['Add all equipment', '全装備を追加', '添加全部装备'],
  'Añadir todos los materiales': ['Add all materials', '全素材を追加', '添加全部材料'],
  'Añadir todas las colecciones': ['Add all collections', '全コレクションを追加', '添加全部收藏'],
  'Desbloquear Counsel Logs': ['Unlock Counsel Logs', 'カウンセルログを解放', '解锁咨询记录'],
  'Desbloquear mensajes Subquest': ['Unlock Subquest messages', 'サブクエストのメッセージを解放', '解锁支线任务消息'],
  'Completar toda la historia': ['Complete the whole story', 'ストーリーをすべてクリア', '完成全部主线'],
  'Completar eventos': ['Complete events', 'イベントをクリア', '完成活动'],
  'Completar tutoriales': ['Complete tutorials', 'チュートリアルを完了', '完成教程'],
  'Recargar DB (reload-db)': ['Reload DB (reload-db)', 'DB を再読み込み (reload-db)', '重新加载数据库 (reload-db)'],
  'Añadir Personaje (TID)': ['Add Character (TID)', 'キャラクター追加 (TID)', '添加角色 (TID)'],
  'Añadir Ítem (ID cantidad)': ['Add Item (ID amount)', 'アイテム追加 (ID 数量)', '添加物品 (ID 数量)'],
  'Nivel de Personajes': ['Character Level', 'キャラクターレベル', '角色等级'],
  'Nivel de Skills (1-10)': ['Skill Level (1-10)', 'スキルレベル (1-10)', '技能等级 (1-10)'],
  'Nivel de Bond': ['Bond Level', '好感度レベル', '好感等级'],
  'Nivel de Core (1-11)': ['Core Level (1-11)', 'コアレベル (1-11)', '核心等级 (1-11)'],
  'Ej: {v}': ['E.g. {v}', '例: {v}', '例如：{v}'],
  'Enviar Correo In-Game': ['Send In-Game Mail', 'ゲーム内メールを送信', '发送游戏内邮件'],
  'Soporta adjuntos opcionales al usuario seleccionado': ['Supports optional attachments to the selected user', '選択中のユーザーに任意の添付を送れます', '可向所选用户附带可选附件'],
  'Sender ID': ['Sender ID', '送信者 ID', '发件人 ID'],
  'Días de validez': ['Days valid', '有効日数', '有效天数'],
  'Título': ['Title', 'タイトル', '标题'],
  'Contenido': ['Content', '本文', '内容'],
  'Adjuntos (opcional)': ['Attachments (optional)', '添付 (任意)', '附件（可选）'],
  'Enviar Correo': ['Send Mail', 'メールを送信', '发送邮件'],
  'Buscador de IDs (GameData)': ['ID Finder (GameData)', 'ID 検索 (GameData)', 'ID 查询 (GameData)'],
  'Haz clic en un resultado para copiar su ID al campo de parámetro': ['Click a result to copy its ID into the parameter field', '結果をクリックすると ID をパラメーター欄にコピーします', '点击结果即可将其 ID 复制到参数栏'],
  'Nombre o ID...': ['Name or ID...', '名前または ID...', '名称或 ID...'],
  'Buscar': ['Search', '検索', '搜索'],
  'Personajes (4)': ['Characters (4)', 'キャラクター (4)', '角色 (4)'],
  'Ítems / Equipos (5)': ['Items / Equipment (5)', 'アイテム / 装備 (5)', '物品 / 装备 (5)'],
  'Frames (6)': ['Frames (6)', 'フレーム (6)', '头像框 (6)'],
  'BGM / Jukebox (8)': ['BGM / Jukebox (8)', 'BGM / ジュークボックス (8)', 'BGM / 点唱机 (8)'],
  'Live Wallpapers (10)': ['Live Wallpapers (10)', 'ライブ壁紙 (10)', '动态壁纸 (10)'],
  'Trajes / Costumes (12)': ['Costumes (12)', 'コスチューム (12)', '服装 (12)'],

  // Events
  'Eventos y Solo Raid Museum': ['Events & Solo Raid Museum', 'イベントとソロレイドミュージアム', '活动与单人突袭博物馆'],
  'Activa banners de eventos y gestiona registros de Solo Raid': ['Activate event banners and manage Solo Raid records', 'イベントバナーの有効化とソロレイド記録の管理', '启用活动横幅并管理单人突袭记录'],
  'Filtrar evento por nombre o ID...': ['Filter event by name or ID...', 'イベントを名前または ID で絞り込み...', '按名称或 ID 筛选活动...'],
  'Activar Último': ['Activate latest', '最新を有効化', '启用最新'],
  'Operación coordinada (coop)': ['Co-op operation', '協同作戦（Co-op）', '协同作战（合作）'],
  'Día del evento (cambia las reglas especiales)': ['Event day (changes the special rules)', 'イベント日数（特殊ルールが変わります）', '活动天数（会改变特殊规则）'],
  'Guardar coop': ['Save co-op', 'Co-opを保存', '保存合作'],
  'Evento': ['Event', 'イベント', '活动'],
  'Operación coordinada guardada. Vuelve a entrar al lobby del juego.': ['Co-op operation saved. Re-enter the game lobby.', '協同作戦を保存しました。ゲームのロビーに入り直してください。', '协同作战已保存。请重新进入游戏大厅。'],
  'Solo Raid': ['Solo Raid', 'ソロレイド', '单人突袭'],
  'Solo Raid abierto': ['Solo Raid open', 'ソロレイドを開催', '开放单人突袭'],
  'Temporada': ['Season', 'シーズン', '赛季'],
  'Se aplica a todas las cuentas. Cada temporada guarda su propio progreso.': ['Applies to every account. Each season keeps its own progress.', 'すべてのアカウントに適用されます。進行状況はシーズンごとに保存されます。', '适用于所有账号。每个赛季单独保存进度。'],
  'Guardar Solo Raid': ['Save Solo Raid', 'ソロレイドを保存', '保存单人突袭'],
  'Solo Raid guardado. Vuelve a entrar al lobby del juego.': ['Solo Raid saved. Re-enter the game lobby.', 'ソロレイドを保存しました。ゲームのロビーに入り直してください。', '单人突袭已保存。请重新进入游戏大厅。'],
  'Guardar Eventos': ['Save Events', 'イベントを保存', '保存活动'],
  'Solo Raid Museum': ['Solo Raid Museum', 'ソロレイドミュージアム', '单人突袭博物馆'],
  'Modo No-Limit': ['No-Limit Mode', '無制限モード', '无限制模式'],
  'Cargar Registro': ['Load Records', '記録を読み込む', '加载记录'],
  'Reiniciar': ['Reset', 'リセット', '重置'],

  // Messenger
  'Cargar Mensajes': ['Load Messages', 'メッセージを読み込む', '加载消息'],
  'Haz clic en "Cargar Mensajes".': ['Click "Load Messages".', '「メッセージを読み込む」をクリックしてください。', '请点击“加载消息”。'],
  'Snapshots eliminados': ['Deleted snapshots', '削除済みスナップショット', '已删除的快照'],
  'Restaurar': ['Restore', '復元', '恢复'],

  // Activator panel
  'Inicio Rápido: Activar Juego y Servidor': ['Quick Start: Activate Game & Server', 'クイックスタート: ゲームとサーバーを有効化', '快速开始：激活游戏与服务器'],
  'Paso 1: Activa NIKKE PC · Paso 2: Enciende Phantom.Server (si juegas local) · Paso 3: Inicia sesión y juega': ['Step 1: Activate NIKKE PC · Step 2: Start Phantom.Server (if playing locally) · Step 3: Sign in and play', 'ステップ1: NIKKE PC を有効化 · ステップ2: Phantom.Server を起動 (ローカルの場合) · ステップ3: ログインしてプレイ', '第 1 步：激活 NIKKE PC · 第 2 步：启动 Phantom.Server（本地游玩时）· 第 3 步：登录并开始游戏'],
  'Actualizar estado': ['Refresh status', '状態を更新', '刷新状态'],
  'Paso 1 · Activador NIKKE PC': ['Step 1 · NIKKE PC Activator', 'ステップ1 · NIKKE PC アクティベーター', '第 1 步 · NIKKE PC 激活器'],
  'Conecta el juego al servidor (hosts, SSL y sodium.dll)': ['Connects the game to the server (hosts, SSL and sodium.dll)', 'ゲームをサーバーに接続します (hosts、SSL、sodium.dll)', '将游戏连接到服务器（hosts、SSL 与 sodium.dll）'],
  'MODO ACTUAL': ['CURRENT MODE', '現在のモード', '当前模式'],
  'INTEGRIDAD': ['INTEGRITY', '整合性', '完整性'],
  'OFICIAL': ['OFFICIAL', '公式', '官方'],
  'Carpeta raíz de NIKKE': ['NIKKE root folder', 'NIKKE のルートフォルダー', 'NIKKE 根目录'],
  'IP del servidor Phantom (local o VPS)': ['Phantom server IP (local or VPS)', 'Phantom サーバーの IP (ローカルまたは VPS)', 'Phantom 服务器 IP（本地或 VPS）'],
  'Modo offline: jugar sin internet (servidor en este PC)': ['Offline mode: play without internet (server on this PC)', 'オフラインモード: インターネットなしでプレイ (この PC のサーバー)', '离线模式：无需联网即可游玩（服务器在本机）'],
  'Listo para jugar sin internet. Datos del juego:': ['Ready to play without internet. Game data:', 'インターネットなしでプレイできます。ゲームデータ:', '已可离线游玩。游戏数据：'],
  'Falta prepararlo: con internet, abre NIKKE para que descargue todo, inicia el servidor (Paso 2) y espera a que aquí diga que está listo.': ['Not ready yet: while online, open NIKKE so it downloads everything, start the server (Step 2) and wait until this says it is ready.', '準備がまだです: オンラインの状態で NIKKE を開いてすべてダウンロードし、サーバーを起動 (ステップ2) して、ここに準備完了と表示されるまで待ってください。', '尚未准备好：请在联网时打开 NIKKE 完成全部下载，启动服务器（第 2 步），并等待此处显示已就绪。'],
  'Sin conexión: no se buscan actualizaciones. Puedes jugar igual en modo offline.': ['No connection: not checking for updates. You can still play in offline mode.', '接続がないため更新を確認しません。オフラインモードでそのままプレイできます。', '无网络连接：不检查更新。仍可在离线模式下游玩。'],
  'Activar Phantom': ['Activate Phantom', 'Phantom を有効化', '激活 Phantom'],
  'Restaurar Oficial': ['Restore Official', '公式に戻す', '恢复官方'],
  'Paso 2 · Encender Servidor (PC Local)': ['Step 2 · Start Server (Local PC)', 'ステップ2 · サーバー起動 (ローカル PC)', '第 2 步 · 启动服务器（本地 PC）'],
  'Déjalo apagado si ya tienes Phantom corriendo en un VPS': ['Leave it off if Phantom already runs on a VPS', 'VPS で Phantom を動かしている場合はオフのままにしてください', '如果 Phantom 已在 VPS 上运行，请保持关闭'],
  'Ejecutable Phantom.Server.exe': ['Phantom.Server.exe executable', 'Phantom.Server.exe 実行ファイル', 'Phantom.Server.exe 可执行文件'],
  'Elegir': ['Choose', '選択', '选择'],
  'Iniciar': ['Start', '起動', '启动'],
  'Detener': ['Stop', '停止', '停止'],
  'Refrescar logs': ['Refresh logs', 'ログを更新', '刷新日志'],
  'Paso 3 · Jugar': ['Step 3 · Play', 'ステップ3 · プレイ', '第 3 步 · 开始游戏'],
  'Launcher integrado: inicia sesión en Phantom y abre NIKKE sin el launcher oficial': ['Built-in launcher: signs in to Phantom and opens NIKKE without the official launcher', '内蔵ランチャー: Phantom にログインし、公式ランチャーなしで NIKKE を起動します', '内置启动器：登录 Phantom 并在不使用官方启动器的情况下打开 NIKKE'],
  'Correo de la cuenta': ['Account email', 'アカウントのメール', '账号邮箱'],
  'Guardada (deja vacío para usarla)': ['Saved (leave empty to use it)', '保存済み (空欄のままで使用)', '已保存（留空即可使用）'],
  'Recordar cuenta en este equipo': ['Remember account on this PC', 'この PC にアカウントを記憶', '在此电脑上记住账号'],
  'Jugar': ['Play', 'プレイ', '开始游戏'],
  'Conectando...': ['Connecting...', '接続中...', '连接中...'],
  'Crear cuenta': ['Create account', 'アカウント作成', '创建账号'],
  'Olvidar cuenta': ['Forget account', 'アカウントを削除', '忘记账号'],
  'Selecciona la carpeta raíz de NIKKE': ['Select the NIKKE root folder', 'NIKKE のルートフォルダーを選択', '选择 NIKKE 根目录'],
  'Selecciona Phantom.Server.exe': ['Select Phantom.Server.exe', 'Phantom.Server.exe を選択', '选择 Phantom.Server.exe'],

  'Saltar Torre (torre piso)': ['Skip Tower (tower floor)', 'タワーをスキップ (タワー 階)', '跳过塔（塔 层数）'],
  'Completar historia hasta (capítulo stage)': ['Complete story up to (chapter stage)', 'ストーリーを指定まで完了 (章 ステージ)', '完成剧情至（章节 关卡）'],
  'Ej: 1 100 · 1 Elysion, 2 Missilis, 3 Tetra, 4 Pilgrim, 5 Tribe': ['e.g. 1 100 · 1 Elysion, 2 Missilis, 3 Tetra, 4 Pilgrim, 5 Tribe', '例: 1 100 · 1 エリシオン, 2 ミシリス, 3 テトラ, 4 ピルグリム, 5 トライブ', '例：1 100 · 1 极乐净土, 2 米西利斯, 3 泰特拉, 4 朝圣者, 5 部族'],
  'Ej: 5 20': ['e.g. 5 20', '例: 5 20', '例：5 20'],
  'Tipo:ID:Cantidad, … (3 = moneda, 5 = ítem). Ej: 5:1001:500': ['Type:ID:Count, … (3 = currency, 5 = item). e.g. 5:1001:500', '種類:ID:数量, … (3 = 通貨, 5 = アイテム)。例: 5:1001:500', '类型:ID:数量, …（3 = 货币，5 = 道具）。例：5:1001:500'],
  'Servidor al día': ['Server up to date', 'サーバーは最新です', '服务器已是最新'],
  'No se pudo detener Phantom.Server para actualizarlo. Ciérralo o abre GM Tools como administrador.': ['Could not stop Phantom.Server to update it. Close it or run GM Tools as administrator.', '更新のために Phantom.Server を停止できませんでした。閉じるか、GM Tools を管理者として実行してください。', '无法停止 Phantom.Server 以进行更新。请关闭它或以管理员身份运行 GM Tools。'],
  'Desbloquear cinemáticas de habilidad': ['Unlock skill cutscenes', 'スキルカットシーンを解放', '解锁技能过场动画'],
  // Server updates
  'Servidor · Actualizaciones': ['Server · Updates', 'サーバー · アップデート', '服务器 · 更新'],
  'GM Tools descarga, compila e instala Phantom.Server desde GitHub. No necesitas instalar .NET ni nada más.': ['GM Tools downloads, builds and installs Phantom.Server from GitHub. You do not need to install .NET or anything else.', 'GM Tools が GitHub から Phantom.Server をダウンロード・ビルド・インストールします。.NET などのインストールは不要です。', 'GM Tools 会从 GitHub 下载、编译并安装 Phantom.Server，无需安装 .NET 或其他任何东西。'],
  'Actualización disponible': ['Update available', 'アップデートあり', '有可用更新'],
  'Al día': ['Up to date', '最新', '已是最新'],
  'No instalado': ['Not installed', '未インストール', '未安装'],
  'INSTALADA': ['INSTALLED', 'インストール済み', '已安装'],
  'ÚLTIMA EN GITHUB': ['LATEST ON GITHUB', 'GitHub の最新', 'GitHub 最新'],
  'REPOSITORIO': ['REPOSITORY', 'リポジトリ', '仓库'],
  'Sin versiones aún': ['No versions yet', 'まだバージョンなし', '暂无版本'],
  'Novedad': ['New', '更新内容', '更新内容'],
  'No se encontró gamecommon.json (la clave de datos del juego) en este PC. Sin él el servidor no arranca.': ['gamecommon.json (the game data key) was not found on this PC. The server cannot start without it.', 'この PC で gamecommon.json (ゲームデータの鍵) が見つかりません。これがないとサーバーは起動できません。', '在此电脑上未找到 gamecommon.json（游戏数据密钥）。没有它服务器无法启动。'],
  'Actualizar automáticamente cuando haya un commit nuevo': ['Update automatically when there is a new commit', '新しいコミットがあれば自動でアップデート', '有新提交时自动更新'],
  'Actualizando...': ['Updating...', 'アップデート中...', '更新中...'],
  'Actualizar servidor': ['Update server', 'サーバーをアップデート', '更新服务器'],
  'Instalar servidor': ['Install server', 'サーバーをインストール', '安装服务器'],
  'Buscando...': ['Checking...', '確認中...', '检查中...'],
  'Buscar actualizaciones': ['Check for updates', 'アップデートを確認', '检查更新'],
  'Importar gamecommon.json': ['Import gamecommon.json', 'gamecommon.json を取り込む', '导入 gamecommon.json'],
  'Abrir carpeta': ['Open folder', 'フォルダーを開く', '打开文件夹'],
  'gamecommon.json copiado al servidor.': ['gamecommon.json copied to the server.', 'gamecommon.json をサーバーにコピーしました。', '已将 gamecommon.json 复制到服务器。'],
  'Servidor actualizado a la versión {v}.': ['Server updated to version {v}.', 'サーバーをバージョン {v} にアップデートしました。', '服务器已更新到版本 {v}。'],
  'El repositorio todavía no tiene versiones publicadas.': ['The repository has no published versions yet.', 'リポジトリにはまだ公開バージョンがありません。', '仓库尚未发布任何版本。'],
  'Ya hay una actualización en curso.': ['An update is already running.', 'すでにアップデート中です。', '已有更新正在进行。'],
  'La compilación del servidor falló (revisa el registro).': ['Building the server failed (check the log).', 'サーバーのビルドに失敗しました (ログを確認してください)。', '服务器编译失败（请查看日志）。'],
  'No se pudo consultar GitHub: {e}': ['Could not reach GitHub: {e}', 'GitHub に接続できません: {e}', '无法连接 GitHub：{e}'],
  'GitHub limitó las consultas; se volverá a intentar más tarde.': ['GitHub rate-limited the checks; it will retry later.', 'GitHub の回数制限に達しました。後で再試行します。', 'GitHub 限制了查询次数，稍后会重试。'],

  // Notifications (frontend)
  'La sesión de administrador caducó. Inicia sesión de nuevo.': ['Admin session expired. Log in again.', '管理者セッションの有効期限が切れました。もう一度ログインしてください。', '管理员会话已过期，请重新登录。'],
  'No puedes eliminar la cuenta con la que has iniciado sesión.': ['You cannot delete the account you are logged in with.', 'ログイン中のアカウントは削除できません。', '无法删除当前登录的账号。'],
  'Actualizando GM Tools a {name}…': ['Updating GM Tools to {name}…', 'GM Tools を {name} に更新しています…', '正在将 GM Tools 更新到 {name}…'],
  "Todavía no hay versiones publicadas.": ["No versions published yet.", "まだ公開されたバージョンはありません。", "尚未发布任何版本。"],
  "Hay una versión disponible: instala el servidor.": ["A version is available: install the server.", "利用可能なバージョンがあります。サーバーをインストールしてください。", "有可用版本：请安装服务器。"],
  "Hay una actualización del servidor disponible.": ["A server update is available.", "サーバーの更新があります。", "有可用的服务器更新。"],
  "El servidor está al día.": ["The server is up to date.", "サーバーは最新です。", "服务器已是最新版本。"],
  "Estado actualizado.": ["Status refreshed.", "状態を更新しました。", "状态已刷新。"],
  'Cuenta olvidada en este equipo.': ['Account forgotten on this PC.', 'この PC からアカウントを削除しました。', '已在此电脑上忘记账号。'],
  'Phantom.Server iniciado en segundo plano.': ['Phantom.Server started in the background.', 'Phantom.Server をバックグラウンドで起動しました。', 'Phantom.Server 已在后台启动。'],
  'Phantom.Server detenido.': ['Phantom.Server stopped.', 'Phantom.Server を停止しました。', 'Phantom.Server 已停止。'],
  'Credenciales inválidas': ['Invalid credentials', '認証情報が無効です', '凭据无效'],
  'Sesión iniciada en Phantom.Server.': ['Signed in to Phantom.Server.', 'Phantom.Server にログインしました。', '已登录 Phantom.Server。'],
  'Ingresa correo y contraseña para registrar.': ['Enter email and password to register.', '登録するにはメールとパスワードを入力してください。', '请输入邮箱和密码以注册。'],
  'Cuenta registrada correctamente.': ['Account registered successfully.', 'アカウントを登録しました。', '账号注册成功。'],
  'Error al registrar cuenta': ['Could not register the account', 'アカウント登録に失敗しました', '注册账号失败'],
  'Sesión cerrada.': ['Signed out.', 'ログアウトしました。', '已退出登录。'],
  'Cuenta #{id} actualizada.': ['Account #{id} updated.', 'アカウント #{id} を更新しました。', '账号 #{id} 已更新。'],
  'Contraseña actualizada para #{id}.': ['Password updated for #{id}.', '#{id} のパスワードを更新しました。', '#{id} 的密码已更新。'],
  'Cuenta #{id} eliminada.': ['Account #{id} deleted.', 'アカウント #{id} を削除しました。', '账号 #{id} 已删除。'],
  'Moneda actualizada.': ['Currency updated.', '通貨を更新しました。', '货币已更新。'],
  'Personaje {name} actualizado.': ['Character {name} updated.', 'キャラクター {name} を更新しました。', '角色 {name} 已更新。'],
  'Selecciona un usuario primero.': ['Select a user first.', '先にユーザーを選択してください。', '请先选择一个用户。'],
  'Comando "{cmd}" ejecutado.': ['Command "{cmd}" executed.', 'コマンド「{cmd}」を実行しました。', '命令“{cmd}”已执行。'],
  'Error en {cmd}': ['Error in {cmd}', '{cmd} でエラー', '{cmd} 出错'],
  'Eventos guardados ({n} activos).': ['Events saved ({n} active).', 'イベントを保存しました (有効 {n} 件)。', '活动已保存（{n} 个进行中）。'],
  'Último evento activado.': ['Latest event activated.', '最新のイベントを有効化しました。', '已启用最新活动。'],
  'Temporada de Solo Raid Museum reiniciada.': ['Solo Raid Museum season reset.', 'ソロレイドミュージアムのシーズンをリセットしました。', '单人突袭博物馆赛季已重置。'],
  'Mensaje #{seq} eliminado.': ['Message #{seq} deleted.', 'メッセージ #{seq} を削除しました。', '消息 #{seq} 已删除。'],
  'Mensaje restaurado.': ['Message restored.', 'メッセージを復元しました。', '消息已恢复。'],
  'Configuración de log guardada.': ['Log settings saved.', 'ログ設定を保存しました。', '日志设置已保存。'],
  'ID {id} copiado al parámetro.': ['ID {id} copied to the parameter.', 'ID {id} をパラメーターにコピーしました。', 'ID {id} 已复制到参数。'],

  // Backend (Rust) messages
  'Configura la IP del servidor Phantom primero.': ['Set the Phantom server IP first.', '先に Phantom サーバーの IP を設定してください。', '请先设置 Phantom 服务器 IP。'],
  'Correo o contraseña incorrectos.': ['Wrong email or password.', 'メールアドレスまたはパスワードが違います。', '邮箱或密码错误。'],
  'Cuenta {email} creada en Phantom.': ['Account {email} created on Phantom.', 'Phantom にアカウント {email} を作成しました。', '已在 Phantom 上创建账号 {email}。'],
  'Debes ingresar una IP de servidor válida.': ['Enter a valid server IP.', '有効なサーバー IP を入力してください。', '请输入有效的服务器 IP。'],
  'El juego ya se está ejecutando desde Phantom GM Tools.': ['The game is already running from Phantom GM Tools.', 'ゲームはすでに Phantom GM Tools から起動しています。', '游戏已通过 Phantom GM Tools 运行。'],
  'El lanzador integrado solo funciona en Windows.': ['The built-in launcher only works on Windows.', '内蔵ランチャーは Windows でのみ動作します。', '内置启动器仅支持 Windows。'],
  'El servidor respondió: {msg} (código {ret})': ['The server replied: {msg} (code {ret})', 'サーバーの応答: {msg} (コード {ret})', '服务器返回：{msg}（代码 {ret}）'],
  'Escribe correo y contraseña.': ['Enter email and password.', 'メールとパスワードを入力してください。', '请输入邮箱和密码。'],
  'Escribe la contraseña.': ['Enter the password.', 'パスワードを入力してください。', '请输入密码。'],
  'Escribe una contraseña para la cuenta nueva.': ['Enter a password for the new account.', '新しいアカウントのパスワードを入力してください。', '请为新账号输入密码。'],
  'IP del servidor no válida ({ip}): {e}': ['Invalid server IP ({ip}): {e}', 'サーバー IP が無効です ({ip}): {e}', '服务器 IP 无效（{ip}）：{e}'],
  'Modo Oficial restaurado correctamente.': ['Official mode restored.', '公式モードに戻しました。', '已恢复官方模式。'],
  'Método HTTP inválido: {method}': ['Invalid HTTP method: {method}', '無効な HTTP メソッド: {method}', '无效的 HTTP 方法：{method}'],
  'No existe el ejecutable: {path}': ['Executable not found: {path}', '実行ファイルが見つかりません: {path}', '找不到可执行文件：{path}'],
  'No se encontró sodium.dll en {path}': ['sodium.dll not found in {path}', '{path} に sodium.dll が見つかりません', '在 {path} 中找不到 sodium.dll'],
  'No se pudo conectar con Phantom ({e}). ¿Está el servidor encendido?': ['Could not connect to Phantom ({e}). Is the server running?', 'Phantom に接続できません ({e})。サーバーは起動していますか？', '无法连接到 Phantom（{e}）。服务器是否已启动？'],
  'No se pudo conectar con Phantom.Server: {e}': ['Could not connect to Phantom.Server: {e}', 'Phantom.Server に接続できません: {e}', '无法连接到 Phantom.Server：{e}'],
  'No se pudo conectar con {url}: {e}': ['Could not connect to {url}: {e}', '{url} に接続できません: {e}', '无法连接到 {url}：{e}'],
  'No se pudo crear la tubería goodpipe (error {code}). Cierra otros launchers de Phantom.': ['Could not create the goodpipe pipe (error {code}). Close other Phantom launchers.', 'goodpipe パイプを作成できません (エラー {code})。他の Phantom ランチャーを閉じてください。', '无法创建 goodpipe 管道（错误 {code}）。请关闭其他 Phantom 启动器。'],
  'No se pudo escribir hosts ({path}). Ejecuta Phantom GM Tools como Administrador: {e}': ['Could not write hosts ({path}). Run Phantom GM Tools as Administrator: {e}', 'hosts に書き込めません ({path})。Phantom GM Tools を管理者として実行してください: {e}', '无法写入 hosts（{path}）。请以管理员身份运行 Phantom GM Tools：{e}'],
  'No se pudo guardar la configuración: {e}': ['Could not save the settings: {e}', '設定を保存できません: {e}', '无法保存设置：{e}'],
  'No se pudo iniciar Phantom.Server: {e}': ['Could not start Phantom.Server: {e}', 'Phantom.Server を起動できません: {e}', '无法启动 Phantom.Server：{e}'],
  'No se pudo iniciar nikke.exe: {e}': ['Could not start nikke.exe: {e}', 'nikke.exe を起動できません: {e}', '无法启动 nikke.exe：{e}'],
  'No se pudo modificar hosts. Ejecuta Phantom GM Tools como Administrador: {e}': ['Could not modify hosts. Run Phantom GM Tools as Administrator: {e}', 'hosts を変更できません。Phantom GM Tools を管理者として実行してください: {e}', '无法修改 hosts。请以管理员身份运行 Phantom GM Tools：{e}'],
  'No se pudo parchear sodium.dll (cierra el juego primero): {e}': ['Could not patch sodium.dll (close the game first): {e}', 'sodium.dll にパッチを当てられません (先にゲームを閉じてください): {e}', '无法修补 sodium.dll（请先关闭游戏）：{e}'],
  'No se pudo restaurar sodium.dll: {e}': ['Could not restore sodium.dll: {e}', 'sodium.dll を復元できません: {e}', '无法恢复 sodium.dll：{e}'],
  'Panel admin: {msg}': ['Admin panel: {msg}', '管理パネル: {msg}', '管理面板：{msg}'],
  'Phantom.Server ya está en ejecución.': ['Phantom.Server is already running.', 'Phantom.Server はすでに起動しています。', 'Phantom.Server 已在运行。'],
  'Respuesta inesperada del servidor (HTTP {status}): {text}': ['Unexpected server response (HTTP {status}): {text}', 'サーバーから予期しない応答 (HTTP {status}): {text}', '服务器返回异常（HTTP {status}）：{text}'],
  'Servidor Phantom activado ({ip}) y parches aplicados.': ['Phantom server activated ({ip}) and patches applied.', 'Phantom サーバーを有効化しました ({ip})。パッチ適用済み。', '已激活 Phantom 服务器（{ip}）并应用补丁。'],
  'Sesión iniciada como {name}. Abriendo NIKKE...': ['Signed in as {name}. Opening NIKKE...', '{name} としてログインしました。NIKKE を起動中...', '已以 {name} 身份登录。正在打开 NIKKE...'],
  'Descargando NIKKE {v}: {done} de {total} MB': ['Downloading NIKKE {v}: {done} of {total} MB', 'NIKKE {v} をダウンロード中: {done} / {total} MB', '正在下载 NIKKE {v}：{done} / {total} MB'],
  'Instalando NIKKE {v}...': ['Installing NIKKE {v}...', 'NIKKE {v} をインストール中...', '正在安装 NIKKE {v}...'],
  'Comprobando los archivos de NIKKE {v}...': ['Checking the NIKKE {v} files...', 'NIKKE {v} のファイルを確認中...', '正在检查 NIKKE {v} 的文件...'],
  'El juego ya se está actualizando.': ['The game is already being updated.', 'ゲームはすでに更新中です。', '游戏正在更新中。'],
  'Cierra NIKKE para instalar la actualización del juego.': ['Close NIKKE to install the game update.', 'ゲームの更新をインストールするには NIKKE を閉じてください。', '请关闭 NIKKE 以安装游戏更新。'],
  'El parche del juego usa un formato que esta versión de GM Tools no conoce. Actualiza GM Tools.': ['The game patch uses a format this version of GM Tools does not know. Update GM Tools.', 'ゲームのパッチはこのバージョンの GM Tools が対応していない形式です。GM Tools を更新してください。', '游戏补丁使用了此版本 GM Tools 不支持的格式。请更新 GM Tools。'],
  'Falta espacio en el disco del juego: se necesitan {n} MB libres para actualizar.': ['Not enough space on the game drive: {n} MB free are needed to update.', 'ゲームのドライブの空き容量が不足しています。更新には {n} MB 必要です。', '游戏所在磁盘空间不足：更新需要 {n} MB 可用空间。'],
  'Se cortó la descarga de la actualización del juego; pulsa Jugar para seguir por donde iba: {e}': ['The game update download was interrupted; press Play to resume it: {e}', 'ゲーム更新のダウンロードが中断されました。「プレイ」を押すと再開します: {e}', '游戏更新下载中断；点击开始游戏可继续下载：{e}'],
  'Hay una versión nueva del juego ({v}), pero no se pudo descargar: {e}': ['A new game version ({v}) is out, but it could not be downloaded: {e}', '新しいゲームバージョン ({v}) がありますが、ダウンロードできませんでした: {e}', '游戏有新版本（{v}），但无法下载：{e}'],
  'Un archivo de la actualización no coincide; pulsa Jugar para repetirlo: {p}': ['An update file does not match; press Play to get it again: {p}', '更新ファイルが一致しません。「プレイ」を押すと再取得します: {p}', '更新文件不匹配；点击开始游戏可重新获取：{p}'],
  'No se pudo escribir la actualización en el disco: {e}': ['Could not write the update to disk: {e}', '更新をディスクに書き込めませんでした: {e}', '无法将更新写入磁盘：{e}'],
  'No se pudieron cambiar los archivos del juego; se dejó la versión anterior. Cierra el juego y su launcher e inténtalo de nuevo: {e}': ['The game files could not be replaced; the previous version was kept. Close the game and its launcher and try again: {e}', 'ゲームファイルを置き換えられなかったため、以前のバージョンのままです。ゲームとランチャーを閉じてもう一度お試しください: {e}', '无法替换游戏文件，已保留旧版本。请关闭游戏及其启动器后重试：{e}'],
  'No se pudieron devolver los archivos anteriores del juego (ciérralo e inténtalo de nuevo): {e}': ['The previous game files could not be put back (close the game and try again): {e}', '以前のゲームファイルを戻せませんでした (ゲームを閉じてもう一度お試しください): {e}', '无法恢复之前的游戏文件（请关闭游戏后重试）：{e}'],
  'No se pudo guardar la versión instalada: {e}': ['Could not save the installed version: {e}', 'インストール済みバージョンを保存できませんでした: {e}', '无法保存已安装的版本：{e}'],
  'Token guardado inválido.': ['Saved token is invalid.', '保存されたトークンが無効です。', '已保存的令牌无效。'],
  'URL de servidor inválida: {e}': ['Invalid server URL: {e}', 'サーバー URL が無効です: {e}', '服务器地址无效：{e}'],
  'Windows no pudo guardar el token.': ['Windows could not save the token.', 'Windows がトークンを保存できませんでした。', 'Windows 无法保存令牌。'],
  'Windows no pudo leer el token guardado.': ['Windows could not read the saved token.', 'Windows が保存済みトークンを読み込めませんでした。', 'Windows 无法读取已保存的令牌。'],
  'Ya existe una cuenta con el correo {email}.': ['An account with the email {email} already exists.', 'メール {email} のアカウントはすでに存在します。', '邮箱 {email} 的账号已存在。'],
};

Object.assign(T, {
  "No hay Nikkes disponibles.": ["No available Nikkes.", "追加できるニケがいません。", "没有可添加的妮姬。"],
  "Nikkes seleccionadas ({count})": ["Selected Nikkes ({count})", "選択したニケ（{count}体）", "已选妮姬（{count}）"],
  "Añade Nikkes para editar sus probabilidades.": ["Add Nikkes to edit their rates.", "ニケを追加すると確率を編集できます。", "添加妮姬后即可编辑其概率。"],
  "Reclutamiento ordinario": ["Ordinary Recruit","一般募集","普通招募"],
  "Reclutamiento ordinario personalizado": ["Custom Ordinary Recruit","一般募集のカスタマイズ","自定义普通招募"],
  "Selecciona una cuenta para editar probabilidades, ver la lista o cambiar de ajuste preestablecido.": ["Choose an account to edit rates, preview the pool or switch presets.","アカウントを選び、確率の編集、募集対象の確認、プリセットの切り替えを行います。","选择账号以编辑概率、预览招募名单或切换预设。"],
  "Actualizar cuentas": ["Refresh accounts","アカウント一覧を更新","刷新账号"],
  "Buscar cuentas": ["Search accounts","アカウントを検索","搜索账号"],
  "Buscar por apodo, correo o UID": ["Search by nickname, email or UID","ニックネーム、メール、UIDで検索","按昵称、邮箱或 UID 搜索"],
  "No hay ninguna cuenta seleccionada.": ["No account selected.","アカウントが選択されていません。","未选择账号。"],
  "Nikke desconocida": ["Unknown Nikke","不明なニケ","未知妮姬"],
  "Personalización activa": ["Override active","カスタマイズ有効","自定义已启用"],
  "Personalización inactiva": ["Override inactive","カスタマイズ無効","自定义未启用"],
  "Activa el reclutamiento ordinario personalizado en las opciones de juego de esta cuenta. Mientras esté activo, tiene prioridad sobre la lista de deseos y Sick Pulls.": ["Turn on Custom Ordinary Recruit in this account’s Gameplay Options. While active, this pool takes priority over the Wishlist and Sick Pulls.","このアカウントのゲーム設定で一般募集のカスタマイズを有効にしてください。有効な間は、ウィッシュリストや Sick Pulls よりこの設定が優先されます。","请在此账号的游戏选项中启用自定义普通招募。启用期间，此名单优先于愿望单和 Sick Pulls。"],
  "Cargar probabilidades": ["Load rates","確率を読み込む","加载概率"],
  "Total de {tier} (%)": ["{tier} total (%)","{tier}の合計（%）","{tier} 总概率（%）"],
  "Usar la distribución original": ["Use base weights","元の配分を使用","使用原始权重"],
  "Total": ["Total","合計","总计"],
  "Guardar probabilidades de la cuenta": ["Save account rates","アカウントの確率を保存","保存账号概率"],
  "Vista previa": ["Preview","プレビュー","预览"],
  "Volver a cargar probabilidades guardadas": ["Reload saved rates","保存済みの確率を再読み込み","重新加载已保存概率"],
  "Cargar probabilidades predeterminadas": ["Load default rates","既定の確率を読み込む","加载默认概率"],
  "Ajustes preestablecidos": ["Presets","プリセット","预设"],
  "Nombre del ajuste": ["Preset name","プリセット名","预设名称"],
  "Guardar borrador como ajuste": ["Save draft as preset","下書きをプリセットとして保存","将草稿保存为预设"],
  "Ajuste guardado": ["Saved preset","保存済みプリセット","已保存的预设"],
  "Selecciona un ajuste": ["Select a preset","プリセットを選択","选择预设"],
  "Cargar en el editor": ["Load into editor","編集欄に読み込む","加载到编辑器"],
  "Aplicar ajuste": ["Apply preset","プリセットを適用","应用预设"],
  "Eliminar ajuste": ["Delete preset","プリセットを削除","删除预设"],
  "Información de probabilidades": ["Probability Info","提供割合","概率详情"],
  "Los porcentajes se aplican a cada reclutamiento. Las probabilidades fijas consumen parte del total de su rareza. El resto se reparte entre las entradas automáticas. El juego muestra las probabilidades de sus tablas originales.": ["Rates are percentages per pull. Fixed character rates use part of the rarity total. The rest is distributed among automatic entries. The game’s own Probability Info uses its original tables.","確率は募集1回あたりの割合です。固定した確率は各レアリティの合計から差し引かれ、残りは自動設定のニケに配分されます。ゲーム内の提供割合には元のデータが表示されます。","概率按单次招募计算。固定角色概率占用该稀有度的总概率，剩余部分分配给自动设置的角色。游戏内的概率详情仍显示原始数据。"],
  "Automático": ["Automatic","自動","自动"],
  "Quitar": ["Remove","削除","移除"],
  "Buscar una Nikke": ["Search for a Nikke","ニケを検索","搜索妮姬"],
  "Busca por nombre o ID entre todas las Nikkes reclutables": ["Search all recruitable Nikkes by name or ID","募集可能なニケを名前またはIDで検索","按姓名或 ID 搜索所有可招募妮姬"],
  "Abre la vista previa del borrador para actualizar las probabilidades.": ["Preview the draft to refresh these rates.","下書きをプレビューすると、確率が更新されます。","预览草稿以更新这些概率。"],
  "Nikke": ["Nikke","ニケ","妮姬"],
  "Original": ["Base","元の確率","基础"],
  "Personalizada": ["Custom","カスタム","自定义"],
  "Añadir al editor": ["Add to editor","編集欄に追加","添加到编辑器"],
  "Añadir a {name} al editor de probabilidades": ["Add {name} to the rate editor","{name}を確率の編集欄に追加","将 {name} 添加到概率编辑器"],
  "AÑADIR": ["ADD","追加","添加"],
  "Introduce el total de {tier}.": ["Enter the {tier} total.","{tier}の合計を入力してください。","请输入 {tier} 的总概率。"],
  "Reclutamiento de la cuenta guardado.": ["Account banner saved.","アカウントの募集設定を保存しました。","已保存账号的招募设置。"],
  "Vista previa actualizada.": ["Preview updated.","プレビューを更新しました。","已更新预览。"],
  "Ajuste guardado correctamente.": ["Preset saved.","プリセットを保存しました。","已保存预设。"],
  "Ajuste eliminado.": ["Preset deleted.","プリセットを削除しました。","已删除预设。"],
  "{count} Nikkes": ["{count} Nikkes","ニケ{count}体","{count} 名妮姬"],
  "El servidor no pudo completar la solicitud.": ["The server could not complete the request.","サーバーがリクエストを処理できませんでした。","服务器无法完成请求。"],
});

Object.assign(T, {
  "Android (Root / ADB)": ["Android (Root / ADB)","Android（root / ADB）","Android（Root / ADB）"],
  "Android Root (ADB + Módulo + Termux)": ["Android Root (ADB + Module + Termux)","Android root（ADB・モジュール・Termux）","Android Root（ADB + 模块 + Termux）"],
  "NIKKE en Android": ["NIKKE on Android","Android版NIKKE","安卓版 NIKKE"],
  "Con root": ["With root","root あり","有 root"],
  "Sin root": ["Without root","root なし","无 root"],
  "Conectado por USB": ["Connected over USB","USB接続済み","已通过 USB 连接"],
  "Selecciona el APK de Phantom sin root": ["Select the no-root Phantom APK","root不要のPhantom APKを選択","选择免 root 的 Phantom APK"],
  "El APK está en Descargas del teléfono (Phantom-NIKKE.apk). Ábrelo allí e instálalo encima, sin desinstalar nada.": ["The APK is in the phone's Downloads (Phantom-NIKKE.apk). Open it there and install it on top, without uninstalling anything.","APKは端末の「ダウンロード」にあります（Phantom-NIKKE.apk）。端末で開き、何もアンインストールせずに上書きインストールしてください。","APK 已在手机的“下载”中（Phantom-NIKKE.apk）。请在手机上打开并覆盖安装，不要卸载任何东西。"],
  "Phantom instalado. Tu partida y los datos del juego se conservan.": ["Phantom installed. Your save and the game data are kept.","Phantomをインストールしました。セーブとゲームデータは保持されます。","Phantom 已安装，存档和游戏数据均已保留。"],
  "Phantom abierto en el teléfono.": ["Phantom opened on the phone.","端末でPhantomを開きました。","已在手机上打开 Phantom。"],
  "Copia guardada en {path}": ["Copy saved in {path}","バックアップを保存しました：{path}","备份已保存到 {path}"],
  "Phantom en un teléfono sin root": ["Phantom on a phone without root","root なしの端末でPhantom","在无 root 手机上使用 Phantom"],
  "Una sola app con el juego, el servidor y GM Tools. No usa Termux ni módulos.": ["A single app with the game, the server and GM Tools. No Termux or modules.","ゲーム、サーバー、GM Toolsが1つのアプリに。Termuxやモジュールは不要です。","游戏、服务器和 GM Tools 集于一个应用，无需 Termux 或模块。"],
  "APP PHANTOM": ["PHANTOM APP","PHANTOMアプリ","PHANTOM 应用"],
  "NIKKE OFICIAL": ["OFFICIAL NIKKE","公式NIKKE","官方 NIKKE"],
  "VERSIÓN DEL JUEGO": ["GAME VERSION","ゲームのバージョン","游戏版本"],
  "APAGADO": ["OFF","オフ","已关闭"],
  "COPIA DE LA PARTIDA": ["SAVE COPY","セーブのバックアップ","存档备份"],
  "El teléfono tiene el NIKKE oficial y los dos no pueden estar a la vez. Desinstálalo tú en el teléfono y vuelve a intentarlo.": ["The phone has the official NIKKE and both cannot be installed at once. Uninstall it yourself on the phone and try again.","端末に公式NIKKEがあり、同時にはインストールできません。端末でアンインストールしてから、もう一度お試しください。","手机上装有官方 NIKKE，两者不能共存。请自行在手机上卸载后重试。"],
  "APK de Phantom en este PC": ["Phantom APK on this PC","このPCにあるPhantom APK","本电脑上的 Phantom APK"],
  "Elige el archivo .apk": ["Choose the .apk file",".apkファイルを選択","选择 .apk 文件"],
  "Elegir APK": ["Choose APK","APKを選択","选择 APK"],
  "Se instala encima y conserva tu cuenta y los datos descargados. Dentro de la app puedes jugar sin internet y actualizar el servidor desde GitHub.": ["It installs on top and keeps your account and the downloaded data. Inside the app you can play without internet and update the server from GitHub.","上書きインストールされ、アカウントとダウンロード済みデータは保持されます。アプリ内でオフラインプレイやGitHubからのサーバー更新ができます。","覆盖安装，保留账号和已下载的数据。在应用内可离线游玩，并从 GitHub 更新服务器。"],
  "Actualizar en el teléfono": ["Update on the phone","端末で更新","在手机上更新"],
  "Instalar en el teléfono": ["Install on the phone","端末にインストール","安装到手机"],
  "Abrir Phantom": ["Open Phantom","Phantomを開く","打开 Phantom"],
  "Guardar la partida en el PC": ["Save a copy on the PC","セーブをPCに保存","将存档保存到电脑"],
  "El teléfono tiene un Phantom firmado con otra clave y no se puede actualizar encima. No se borró nada. Guarda una copia de tu partida antes de desinstalarlo.": ["The phone has a Phantom signed with another key, so it cannot be updated on top. Nothing was deleted. Save a copy of your save before uninstalling it.","別のキーで署名されたPhantomがあるため、上書き更新できません。何も削除していません。アンインストール前にセーブをバックアップしてください。","手机上的 Phantom 使用了不同的签名，无法覆盖更新。未删除任何内容。卸载前请先备份存档。"],
  "El teléfono ya tiene una versión más nueva. No se cambió nada.": ["The phone already has a newer version. Nothing was changed.","端末にはより新しいバージョンがあります。変更はありません。","手机上已有更新的版本，未做任何更改。"],
  "Falta espacio en el teléfono. No se cambió nada.": ["Not enough space on the phone. Nothing was changed.","端末の空き容量が足りません。変更はありません。","手机空间不足，未做任何更改。"],
  "Este teléfono no es compatible con ese APK.": ["This phone is not compatible with that APK.","この端末はそのAPKに対応していません。","此手机与该 APK 不兼容。"],
  "Ese archivo no es el APK de Phantom sin root: no lleva el servidor dentro.": ["That file is not the no-root Phantom APK: it has no server inside.","root不要のPhantom APKではありません。サーバーが含まれていません。","该文件不是免 root 的 Phantom APK：其中没有服务器。"],
  "No se pudo abrir el APK.": ["Could not open the APK.","APKを開けませんでした。","无法打开 APK。"],
  "Todavía no hay ninguna copia en el teléfono. Enciende y apaga el servidor en la app una vez.": ["There is no copy on the phone yet. Turn the server on and off once in the app.","端末にまだバックアップがありません。アプリでサーバーを一度起動して停止してください。","手机上还没有备份。请在应用中启动并关闭一次服务器。"],
  "No se pudo abrir la app en el teléfono.": ["Could not open the app on the phone.","端末でアプリを開けませんでした。","无法在手机上打开应用。"],
  "La copia quedó incompleta. Vuelve a intentarlo.": ["The copy is incomplete. Try again.","コピーが不完全です。もう一度お試しください。","复制不完整，请重试。"],
  "• Comprobando el APK...": ["• Checking the APK...","• APKを確認しています...","• 正在检查 APK..."],
  "• Guardando en el PC la copia de tu partida...": ["• Saving the copy of your save on the PC...","• セーブのバックアップをPCに保存しています...","• 正在将存档备份保存到电脑..."],
  "• Instalando en el teléfono. Tarda varios minutos; no desconectes el cable...": ["• Installing on the phone. It takes several minutes; keep the cable connected...","• 端末にインストールしています。数分かかります。ケーブルを抜かないでください...","• 正在安装到手机，需要几分钟，请勿拔线..."],
  "• El teléfono no permite instalar por USB. Copiando el APK a Descargas...": ["• The phone does not allow installing over USB. Copying the APK to Downloads...","• 端末がUSB経由のインストールを許可していません。APKを「ダウンロード」にコピーしています...","• 手机不允许通过 USB 安装，正在将 APK 复制到“下载”..."],
  "Ya hay una instalación en curso.": ["An installation is already running.","すでにインストール中です。","已有安装正在进行。"],
  "Detectar USB": ["Detect USB","USBを検出","检测 USB"],
  "Módulo de conexión": ["Connection module", "接続モジュール", "连接模块"],
  "Paso 1 · Configuración de la conexión": ["Step 1 · Connection setup", "ステップ1 · 接続設定", "第 1 步 · 连接设置"],
  "Configura la conexión del teléfono por USB.": ["Set up the phone connection over USB.", "USBで端末の接続を設定します。", "通过 USB 设置手机连接。"],
  "Instalar módulo": ["Install module", "モジュールをインストール", "安装模块"],
  "Solo libsodium": ["libsodium only", "libsodiumのみ", "仅 libsodium"],
  "Selecciona adb.exe": ["Select adb.exe","adb.exeを選択","选择 adb.exe"],
  "Elegir adb.exe": ["Choose adb.exe","adb.exeを選ぶ","选取 adb.exe"],
  "Sin teléfono conectado por USB (activa Depuración USB)": ["No phone connected over USB (enable USB debugging)","USB接続された端末がありません（USBデバッグを有効にしてください）","未通过 USB 连接手机（请启用 USB 调试）"],
  "adb.exe no encontrado": ["adb.exe not found","adb.exeが見つかりません","找不到 adb.exe"],
  "Root detectado: {version}": ["Root detected: {version}","rootを検出：{version}","已检测到 Root：{version}"],
  "Sin acceso root (concede permiso su a Shell en Magisk/KernelSU)": ["Root access is unavailable (grant Shell su access in Magisk/KernelSU)","root権限がありません（Magisk/KernelSUでShellにsu権限を付与してください）","无 Root 权限（请在 Magisk/KernelSU 中授予 Shell 的 su 权限）"],
  "Conecta tu teléfono por USB y acepta la huella ADB": ["Connect your phone via USB and authorize ADB","スマートフォンをUSBで接続し、ADBを許可してください","通过 USB 连接手机并授权 ADB"],
  "Conecta un teléfono Android con depuración USB.": ["Connect an Android phone with USB debugging enabled.","USBデバッグが有効なAndroid端末を接続してください。","请连接已启用 USB 调试的 Android 手机。"],
  "Conecta un teléfono Android primero.": ["Connect an Android phone first.","先にAndroid端末を接続してください。","请先连接 Android 手机。"],
  "NO": ["NO","いいえ","否"],
  "INSTALADO": ["INSTALLED","インストール済み","已安装"],
  "LISTO": ["READY","準備完了","就绪"],
  "NO INST.": ["NOT INSTALLED","未インストール","未安装"],
  "ONLINE": ["ONLINE","稼働中","运行中"],
  "STOPPED": ["STOPPED","停止中","已停止"],
  "SERVER TELÉFONO": ["PHONE SERVER","端末のサーバー","手机服务器"],
  "Servidor en Teléfono (Termux)": ["Phone server (Termux)","端末のサーバー（Termux）","手机服务器（Termux）"],
  "Servidor en PC / VPS": ["PC / VPS server","PC・VPSのサーバー","PC / VPS 服务器"],
  "IP del servidor Phantom": ["Phantom server IP","PhantomサーバーのIP","Phantom 服务器 IP"],
  "Puerto HTTPS": ["HTTPS port","HTTPSポート","HTTPS 端口"],
  "127.0.0.1 o 192.168.1.50": ["127.0.0.1 or 192.168.1.50","127.0.0.1 または 192.168.1.50","127.0.0.1 或 192.168.1.50"],
  "IP Relay remota (opcional, para datos móviles)": ["Remote relay IP (optional, for mobile data)","リモートリレーIP（モバイル通信向け、任意）","远程中继 IP（可选，用于移动数据）"],
  "Vacío si solo juegas en Wi-Fi": ["Leave blank if you only use Wi-Fi","Wi-Fiのみの場合は空欄にしてください","仅使用 Wi-Fi 时可留空"],
  "Paso 2 · Servidor Phantom en Termux": ["Step 2 · Phantom server in Termux","ステップ2 · TermuxのPhantomサーバー","第 2 步 · Termux 中的 Phantom 服务器"],
  "Termux + Debian en el teléfono, como un servidor en un PC": ["Run the server on your phone with Termux and Debian","TermuxとDebianでスマートフォン上にサーバーを実行します","使用 Termux 和 Debian 在手机上运行服务器"],
  "La instalación prepara Termux y Debian, instala Phantom.Server y lo inicia. El servidor vuelve a arrancar al reiniciar el teléfono. La primera instalación necesita internet y puede tardar varios minutos.": ["Setup prepares Termux and Debian, installs Phantom.Server, and starts it. The server restarts when you reboot the phone. Initial setup requires internet access and can take several minutes.","初回セットアップでTermuxとDebianを準備し、Phantom.Serverをインストールして起動します。端末の再起動時にはサーバーも起動します。初回はインターネット接続が必要で、数分かかる場合があります。","安装程序会配置 Termux 和 Debian，安装并启动 Phantom.Server。手机重启后服务器会重新启动。首次安装需要联网，可能耗时数分钟。"],
  "Listo para jugar sin internet: puedes apagar el wifi y los datos.": ["Ready for offline play. You can turn off Wi-Fi and mobile data.","オフラインプレイの準備ができました。Wi-Fiとモバイルデータ通信をオフにできます。","已准备好离线游玩，可以关闭 Wi-Fi 和移动数据。"],
  "Para jugar sin internet, entra una vez al juego con internet y el servidor en marcha. Así guarda lo que NIKKE pide al arrancar.": ["To play offline, open the game once with internet access and the server running so it can cache the required startup files.","オフラインで遊ぶには、サーバーを起動してインターネットに接続した状態で一度ゲームを開き、起動に必要なファイルを保存してください。","如需离线游玩，请在联网且服务器已运行时启动游戏一次，以缓存启动所需的文件。"],
  "Instalar servidor en el teléfono": ["Install server on phone","端末にサーバーをインストール","在手机上安装服务器"],
  "Arrancar en Termux": ["Start in Termux","Termuxで起動","在 Termux 中启动"],
  "Detener": ["Stop","停止","停止"],
  "Logs": ["Logs","ログ","日志"],
  "Sin logs del teléfono aún. Pulsa 'Logs' o arranca el servidor.": ["No phone logs yet. Select Logs or start the server.","端末のログはまだありません。ログを開くかサーバーを起動してください。","暂无手机日志。请选择“日志”或启动服务器。"],
  "Phantom conectado": ["Phantom connected","Phantomに接続済み","已连接 Phantom"],
  "{count} cuentas": ["{count} accounts","{count}件のアカウント","{count} 个账号"],
  "Gestiona la conexión USB y el servidor Phantom del teléfono.": ["Manage the USB connection and the Phantom server on your phone.","USB接続とスマートフォン上のPhantomサーバーを管理します。","管理 USB 连接和手机上的 Phantom 服务器。"],
  "Quitar Módulo": ["Remove module","モジュールを削除","移除模块"],
  "¿Desinstalar el módulo 00_nikke_phantom_route del teléfono?": ["Remove the 00_nikke_phantom_route module from the phone?","端末から00_nikke_phantom_routeモジュールを削除しますか？","要从手机移除 00_nikke_phantom_route 模块吗？"],
  "Probabilidad efectiva: {rate}%": ["Effective rate: {rate}%","実際の確率：{rate}%","实际概率：{rate}%"],
});

Object.assign(T, {
  "Actualizar ajuste": ["Update preset", "プリセットを更新", "更新预设"],
  "Ajustes compartidos de GM Tools": ["Shared GM Tools presets", "GM Toolsの共通プリセット", "GM Tools 共享预设"],
  "¿Eliminar el ajuste «{name}»?": ["Delete the preset “{name}”?", "プリセット「{name}」を削除しますか？", "要删除预设“{name}”吗？"],
  "Probabilidades guardadas de la cuenta recargadas.": ["Reloaded the account's saved rates.", "アカウントに保存された提供割合を再読み込みしました。", "已重新加载此账号保存的概率。"],
  "Aplicar": ["Apply", "適用", "应用"],
  "Importar JSON": ["Import JSON", "JSONを読み込む", "导入 JSON"],
  "Exportar JSON": ["Export JSON", "JSONを書き出す", "导出 JSON"],
  "El archivo no es un ajuste válido.": ["This file is not a valid preset.", "このファイルは有効なプリセットではありません。", "此文件不是有效的预设。"],
  "Introduce un total válido para {tier}.": ["Enter a valid total for {tier}.", "{tier}の合計に有効な数値を入力してください。", "请输入有效的 {tier} 总概率。"],
  "Hay Nikkes repetidas o no disponibles en {tier}.": ["{tier} contains duplicate or unavailable Nikkes.", "{tier}に重複したニケ、または募集対象外のニケが含まれています。", "{tier} 中有重复或不可招募的妮姬。"],
  "Introduce probabilidades válidas para {tier}.": ["Enter valid rates for {tier}.", "{tier}に有効な確率を入力してください。", "请输入有效的 {tier} 概率。"],
  "Las probabilidades de {tier} superan su total.": ["The {tier} rates exceed their total.", "{tier}の個別確率の合計が設定値を超えています。", "{tier} 的角色概率之和超过了该稀有度的总概率。"],
  "Añade al menos una Nikke de {tier} o pon el total en 0%.": ["Add at least one {tier} Nikke or set the total to 0%.", "{tier}のニケを1人以上追加するか、合計を0%にしてください。", "请至少添加一名 {tier} 妮姬，或将该稀有度的总概率设为 0%。"],
  "Completa el total de {tier} o deja un campo vacío para repartir el resto.": ["Use the full {tier} rate or leave a field blank to allocate the remainder.", "{tier}の合計まで割り振るか、残りを配分するために入力欄を空欄にしてください。", "请分配完整的 {tier} 总概率，或留空一项以分配剩余概率。"],
  "Ajuste importado. Pulsa Aplicar para guardarlo en la cuenta.": ["Preset imported. Select Apply to save it to this account.", "プリセットを読み込みました。このアカウントに保存するには「適用」を選択してください。", "已导入预设。选择“应用”将其保存到此账号。"],
  "Ajuste exportado.": ["Preset exported.", "プリセットを書き出しました。", "已导出预设。"],
  "Actualiza el servidor para aplicar este ajuste.": ["Update the server to apply this preset.", "このプリセットを適用するにはサーバーを更新してください。", "请更新服务器后再应用此预设。"],
  "Al aplicar, el reclutamiento personalizado usará solo las Nikkes seleccionadas.": ["After you apply, Custom Ordinary Recruit will use only the selected Nikkes.", "適用すると、カスタム通常募集では選択したニケのみが登場します。", "应用后，自定义普通招募只会使用所选妮姬。"],
  "Solo pueden salir las Nikkes seleccionadas. Deja campos vacíos para repartir la probabilidad restante entre ellas.": ["Only selected Nikkes can be pulled. Leave fields blank to split the remaining rate equally among those Nikkes.", "選択したニケのみが登場します。空欄にしたニケには残りの確率が均等に割り振られます。", "只能招募所选妮姬。留空的角色将平分该稀有度的剩余概率。"],
});

const INDEX: Record<Language, number> = { es: -1, en: 0, ja: 1, zh: 2 };


function fill(text: string, vars?: Record<string, string | number>): string {
  if (!vars) return text;
  return text.replace(/\{(\w+)\}/g, (m, k) => (k in vars ? String(vars[k]) : m));
}

/** Translates a Spanish UI text into the current language. Unknown texts are returned as is. */
export function tr(es: string, vars?: Record<string, string | number>): string {
  const i = INDEX[lang()];
  const row = T[es];
  return fill(i < 0 || !row ? es : row[i], vars);
}

// Keys with {placeholders}, compiled to regexes so finished messages can be matched back.
const PATTERNS = Object.keys(T)
  .filter((k) => /\{\w+\}/.test(k))
  .map((k) => {
    const names: string[] = [];
    const source = k
      .split(/(\{\w+\})/)
      .map((part) => {
        const m = part.match(/^\{(\w+)\}$/);
        if (m) {
          names.push(m[1]);
          return '([\\s\\S]*?)';
        }
        return part.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
      })
      .join('');
    return { key: k, names, re: new RegExp(`^${source}$`) };
  });

/**
 * Translates an already-built message (frontend notifications or errors coming from the Rust
 * backend), including ones with values inside, by matching it against the known texts.
 */
export function trMsg(msg: string): string {
  if (lang() === 'es' || !msg) return msg;
  if (T[msg]) return tr(msg);
  for (const p of PATTERNS) {
    const m = msg.match(p.re);
    if (m) {
      const vars: Record<string, string> = {};
      p.names.forEach((n, i) => (vars[n] = trMsg(m[i + 1])));
      return tr(p.key, vars);
    }
  }
  return msg;
}
