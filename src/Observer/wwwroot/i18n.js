// Keep translations together so a new label is reviewed in every language.
const languages = ['ja', 'en', 'zh']
export const messages = {
  npc: ['NPC', 'NPC', 'NPC'],
  battleNpc: ['戦闘NPC', 'Battle NPC', '战斗 NPC'],
  aetheryte: ['エーテライト', 'Aetheryte', '以太之光'],
  object: ['オブジェクト', 'Object', '物体'],
  node: ['採集場所', 'Gathering point', '采集点'],
  chest: ['宝箱', 'Treasure coffer', '宝箱'],
  normal: ['通常', 'Normal', '正常'],
  combat: ['戦闘中', 'In combat', '战斗中'],
  mounted: ['騎乗中', 'Mounted', '骑乘中'],
  flying: ['飛行中', 'Flying', '飞行中'],
  swimming: ['遊泳中', 'Swimming', '游泳中'],
  diving: ['潜水中', 'Diving', '潜水中'],
  casting: ['詠唱中', 'Casting', '咏唱中'],
  zoning: ['エリア移動中', 'Changing areas', '切换区域中'],
  event: ['イベント中', 'In an event', '事件中'],
  scene: ['カットシーン再生中', 'In a cutscene', '过场动画中'],
  duty: ['コンテンツ中', 'In duty', '任务中'],
  queue: ['参加待ち', 'In queue', '匹配中'],
  dead: ['戦闘不能', 'KO', '无法战斗'],
  craft: ['製作中', 'Crafting', '制作中'],
  gather: ['採集中', 'Gathering', '采集中'],
  fish: ['釣り中', 'Fishing', '钓鱼中'],
  ready: ['コンテンツ参加確認', 'Duty ready', '确认参加任务'],
  confirm: ['確認待ち', 'Awaiting confirmation', '等待确认'],
  error: ['エラー', 'Error', '错误'],
  talk: ['会話中', 'In dialogue', '对话中'],
  message: ['メッセージ', 'Message', '消息'],
  shop: ['ショップ', 'Shop', '商店'],
  delivery: ['納品', 'Delivery', '交纳'],
  choice: ['選択肢', 'Choices', '选项'],
  reward: ['報酬選択', 'Choose reward', '选择奖励'],
  lost: ['サーバー切断（90002）', 'Disconnected (90002)', '服务器连接中断（90002）'],
  lowHp: ['HP低下', 'Low HP', 'HP 过低'],
  full: ['所持品満杯', 'Inventory full', '背包已满'],
  targeting: ['自分を対象', 'Targeting you', '目标是你'],
  sameLevel: ['同じ高さ', 'Same elevation', '同一高度'],
  above: ['上', 'above', '上方'],
  below: ['下', 'below', '下方'],
  unknownRender: ['描画情報なし', 'No render data', '暂无渲染数据'],
  verified: ['NULL 確認済み', 'NULL verified', '已确认 NULL'],
  hidden: [' · 非表示', ' · hidden', ' · 已隐藏'],
  unverified: ['NULL 未確認 · ', 'NULL unverified · ', '未确认 NULL · '],
  checking: ['確認中', 'Checking', '检查中'],
  seconds: [' 秒', ' s', ' 秒'],
  drawPaused: [' 描画停止中　', ' paused · ', ' 已暂停 · '],
  pausing: ['描画を停止中…', 'Pausing rendering…', '正在暂停渲染…'],
  paused: ['3D 停止中　', '3D paused · ', '3D 已暂停 · '],
  external: ['3D 停止中（外部）', '3D paused externally', '外部暂停了 3D 渲染'],
  warp: ['WARP 描画中', 'WARP active', 'WARP 渲染中'],
  enabled: ['3D 有効', '3D active', '3D 已启用'],
  waiting: ['接続待ち', 'Waiting for connection', '等待连接'],
  area: ['エリアを確認中', 'Checking area', '正在确认区域'],
  title: ['タイトル画面', 'Title screen', '标题画面'],
  movie: ['オープニング再生中', 'Opening movie', '开场动画'],
  selectChar: ['キャラクター選択', 'Character selection', '选择角色'],
  selectDc: ['データセンター選択', 'Data center selection', '选择大区'],
  connecting: ['サーバーに接続中', 'Connecting to server', '正在连接服务器'],
  login: ['ログイン待ち', 'Login queue', '登录排队中'],
  loading: ['読み込み中', 'Loading', '加载中'],
  lobby: ['ワールドに入る前', 'Lobby', '尚未进入世界'],
  connectedTo: ['{0} に接続', 'Connected to {0}', '已连接至 {0}'],
  skipStart: ['描画命令の省略を開始', 'Draw suppression started', '开始跳过绘制指令'],
  skipEnd: ['描画命令の省略を終了', 'Draw suppression ended', '停止跳过绘制指令'],
  pause3d: ['3D 描画を停止', '3D paused', '已暂停 3D 渲染'],
  resume3d: ['3D 描画を再開', '3D resumed', '已恢复 3D 渲染'],
  targetPrefix: ['ターゲット　', 'Target · ', '目标 · '],
  cleared: ['ターゲット解除', 'Target cleared', '已取消目标'],
  navStart: ['経路処理を開始', 'Navigation started', '开始导航'],
  navEnd: ['経路処理を終了', 'Navigation ended', '导航结束'],
  combatEnd: ['戦闘終了', 'Combat ended', '战斗结束'],
  space: ['所持品に空きができました', 'Inventory space available', '背包已有空位'],
  castEvent: ['詠唱　#', 'Cast #', '咏唱 #'],
  idle: ['ヘッドレス・3D休止中', 'Headless · 3D idle', '无窗口 · 3D 已休眠'],
  windowless: ['ウィンドウなし', 'Windowless', '无窗口'],
  headless: ['ヘッドレス', 'Headless', '无窗口'],
  throttled: ['間引き描画', 'Reduced frame rate', '降帧渲染'],
  mapLoading: ['地形を読み込み中', 'Loading terrain', '正在加载地形'],
  cached: ['歩行面の推定 · キャッシュ ', 'Walkable terrain · cached ', '可行走区域 · 缓存'],
  variants: ['（複数候補）', '(multiple matches)', '（多个匹配项）'],
  noTerrain: ['地形なし · 対象のみ表示', 'No terrain · objects only', '无地形数据 · 仅显示对象'],
  rotate: [' · ドラッグで回転', ' · Drag to rotate', ' · 拖动旋转'],
  addonValues: [' px　値 {0}件', ' px · Values {0}', ' px · 数值 {0} 项'],
  allKinds: ['全種類', 'All types', '全部类型'],
  addonSearch: ['Addon名・IDで検索', 'Addon name or ID', '搜索插件界面名称或 ID'],
  search: ['名前・種類で検索', 'Name or type', '搜索名称或类型'],
  enemy: ['敵', 'Enemies', '敌人'],
  enemyType: ['敵', 'Enemy', '敌人'],
  cast: ['詠唱 #', 'Cast #', '咏唱 #'],
  shown: ['表示中のAddon', 'Visible addons', '当前界面'],
  hostile: ['敵対フラグあり・100y以内', 'Hostile within 100y', '100 码内的敌对目标'],
  selectable: ['選択可能・100y以内', 'Targetable within 100y', '100 码内可选中的目标'],
  scope: ['{0}　{1}件', '{0} · {1}', '{0} · 共 {1} 个'],
  worldOnly: ['ワールド内で取得できます', 'Available in world', '进入世界后可查看'],
  noEnemies: ['範囲内に敵を検出していません', 'No enemies in range', '范围内没有敌人'],
  none: ['該当する対象はありません', 'No matches', '没有匹配的对象'],
  noEvents: ['記録された変化はありません', 'No events yet', '暂无记录'],
  history: ['履歴', 'History', '历史'],
  online: ['接続中', 'Connected', '已连接'],
  offline: ['未接続', 'Offline', '未连接'],
  statsPrefix: ['描画の統計　', 'Rendering · ', '渲染统计 · '],
  measuring: ['　計測中', ' · Sampling', ' · 统计中'],
  noWindow: ['ゲームウィンドウなし', 'No game window', '无游戏窗口'],
  pluginHidden: ['プラグインで非表示', 'Hidden by plugin', '插件已隐藏'],
  perSecond: [' 回/秒', '/s', ' 次/秒'],
  player: ['プレイヤー', 'Player', '玩家'],
  last: ['直近 ', 'Last ', '最近 '],
  busy: ['処理中', 'Active', '处理中'],
  idleNav: ['待機中', 'Idle', '空闲'],
  counts: ['追跡クエスト {0} 件　FATE {1} 件', 'Tracked quests {0} · FATEs {1}', '追踪任务 {0} · 临危受命 {1}'],
  missing: ['取得できません　', 'Unavailable · ', '无法获取 · '],
  sample: ['取得 ', 'Sample ', '采样 '],
  noLocation: ['現在地のデータがありません', 'Position unavailable', '暂无位置数据'],
  waitingData: ['ゲームからのデータを待っています', 'Waiting for game data', '等待游戏数据'],
  resume: ['再開', 'Resume', '继续'],
  pause: ['一時停止', 'Pause', '暂停'],
  now: ['現在', 'Now', '当前'],
  pick: ['表示するキャラクターを選択してください', 'Choose a character', '请选择角色'],
  waitingGame: ['ゲームの起動を待っています', 'Waiting for the game', '等待游戏启动'],
  noResponse: ['応答待ち', 'Waiting', '等待响应'],
  allClear: ['要確認のキャラはいません', 'No alerts', '暂无需要关注的角色'],
  observer: ['XIVHeadless · 観測', 'XIVHeadless · Observer', 'XIVHeadless · 监控'],
  switchChar: ['キャラクター切替', 'Switch character', '切换角色'],
  characters: ['キャラクター', 'Characters', '角色'],
  alerts: ['要確認', 'Alerts', '需关注'],
  workspace: ['地図と観測履歴', 'Map and history', '地图和历史'],
  locating: ['現在地を確認中', 'Locating player', '正在定位'],
  flat: ['平面', '2D', '平面'],
  tilt: ['立体', '3D', '立体'],
  minus: ['縮小', 'Zoom out', '缩小'],
  plus: ['拡大', 'Zoom in', '放大'],
  canvas: ['周囲の対象と歩行可能な地形。立体表示ではドラッグで回転します。', 'Nearby objects and walkable terrain. Drag to rotate in 3D.', '附近对象和可行走区域。在立体模式下拖动旋转。'],
  clearLabel: ['対象の選択を解除', 'Clear selection', '取消选择'],
  clear: ['解除', 'Clear', '取消'],
  time: ['表示時点', 'History position', '显示时间'],
  live: ['最新へ', 'Live', '实时'],
  all: ['全キャラ', 'All', '全部角色'],
  selected: ['選択中のみ', 'Selected', '当前角色'],
  events: ['変化の履歴', 'Events', '事件记录'],
  nav: ['移動', 'Navigation', '移动'],
  target: ['ターゲット', 'Target', '目标'],
  slots: ['所持品の空き', 'Free slots', '背包空位'],
  quests: ['クエスト・FATE', 'Quests and FATEs', '任务和临危受命'],
  stats: ['描画の統計', 'Rendering', '渲染统计'],
  window: ['ウィンドウ', 'Window', '窗口'],
  forwarded: ['Draw 転送', 'Draws forwarded', '已转发绘制'],
  skipped: ['Draw 省略', 'Draws skipped', '已跳过绘制'],
  dispatch: ['Dispatch 省略', 'Dispatches skipped', '已跳过调度'],
  clears: ['クリアなどの省略', 'Clears skipped', '已跳过清除'],
  tabs: ['観測対象', 'Objects', '观察对象'],
  nearby: ['周辺', 'Nearby', '附近'],
  types: ['対象の種類', 'Object type', '对象类型'],
  layout: ['ゲーム画面内のAddon位置', 'Addon position on screen', '界面在游戏中的位置'],
  language: ['言語', 'Language', '语言'],
  castTime: ['詠唱中 {0}秒', 'Casting · {0}s', '咏唱中 · {0}秒'],
}

export function languageFor(tag) {
  const language = tag?.toLowerCase().split(/[-_]/)[0]
  return languages.includes(language) ? language : 'en'
}

export let locale = 'ja'
let column = 0
export function setLanguage(tag) {
  locale = languageFor(tag)
  column = languages.indexOf(locale)
}

export function t(key, ...args) {
  const text = messages[key][column]
  return args.length ? text.replace(/\{(\d+)\}/g, (_, index) => args[index]) : text
}

export function localizePage() {
  document.documentElement.lang = locale === 'zh' ? 'zh-Hans' : locale
  for (const el of document.querySelectorAll('[data-i18n]')) {
    const label = t(el.getAttribute('data-i18n'))
    if (el.firstChild?.nodeType === document.defaultView.Node.TEXT_NODE)
      el.firstChild.nodeValue = label + (el.childElementCount ? ' ' : '')
    else el.prepend(document.createTextNode(label))
  }
  for (const el of document.querySelectorAll('[data-label]'))
    el.setAttribute('aria-label', t(el.dataset.label))
  document.querySelector('#language option[value="' + locale + '"]').selected = true
}

if (typeof document !== 'undefined') {
  let lang
  try { lang = localStorage.getItem('xh.language') } catch {}
  setLanguage(lang || navigator.language)
}
