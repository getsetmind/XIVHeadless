import { Timeline, stamp, pos, label, renderLabel, phaseLabel } from './model.js'
import { Radar } from './radar.js'

const $ = (id) => document.getElementById(id)
const put = (id, text) => {
  if ($(id).textContent !== text) $(id).textContent = text
}
const history = new Timeline()
const rateNumber = new Intl.NumberFormat('ja-JP', { maximumFractionDigits: 1 })
const radar = new Radar($('radar'), $('mapnote'), schedule)
let currentList = '',
  currentEvents = '',
  pending = false,
  online = false,
  lastSeen = 0
function schedule() {
  if (!pending) {
    pending = true
    requestAnimationFrame(() => {
      pending = false
      render()
    })
  }
}

function list(items) {
  const key = JSON.stringify([radar.selected, items.map((a) => [a.id, a.name, a.kind, pos(a.distance)])])
  if (key === currentList) return
  currentList = key
  const box = $('list')
  const focused = box.contains(document.activeElement) ? document.activeElement.dataset.actor : null
  const rows = items.map((a) => {
    const row = document.createElement('button')
    row.dataset.actor = a.id
    row.setAttribute('aria-pressed', String(radar.selected === a.id))
    row.title = a.kind + '  X ' + pos(a.position.x) + '  Y ' + pos(a.position.y) + '  Z ' + pos(a.position.z)
    const icon = document.createElement('span')
    icon.className = 'symbol ' + a.kind
    icon.textContent = a.kind === 'Aetheryte' ? '◆' : '●'
    const text = document.createElement('span')
    text.className = 'name'
    text.textContent = label(a)
    const distance = document.createElement('span')
    distance.className = 'distance'
    distance.textContent = pos(a.distance) + ' y'
    row.append(icon, text, distance)
    row.onclick = () => radar.select(a)
    return row
  })
  const scroll = box.scrollTop
  box.replaceChildren(...rows)
  box.scrollTop = scroll
  if (focused) rows.find((r) => r.dataset.actor === focused)?.focus({ preventScroll: true })
  if (!items.length) box.textContent = '該当する対象はありません'
}

function events() {
  const key = history.events.map((v) => v.frame.ms + v.text).join()
  if (key === currentEvents) return
  currentEvents = key
  $('events').replaceChildren(
    ...history.events.map((e) => {
      const btn = document.createElement('button')
      const time = document.createElement('time')
      time.textContent = stamp(e.frame.ms)
      btn.append(time, document.createTextNode(e.text))
      btn.onclick = () => {
        history.seek(history.frames.indexOf(e.frame))
        schedule()
      }
      return btn
    }),
  )
}
function render() {
  const f = history.current,
    held = !!history.focus
  const s = held || online ? f?.s : null
  const player = s?.player
  const state = held ? '履歴' : online ? '接続中' : '未接続'
  put('connection', state)
  $('connection').dataset.state = held ? 'past' : online ? 'live' : 'lost'
  const graphics = s?.graphics
  put('render', renderLabel(graphics))
  $('drawing').hidden = !graphics?.draw
  if (graphics?.draw) {
    const rates = history.drawRates()
    const backend = graphics.draw.backend === 'warp' ? 'WARP' : 'GPU'
    put('draw-title', '描画の統計　' + backend + (rates ? '' : '　計測中'))
    put('visible', graphics.hiddenByPlugin ? 'プラグインで非表示' : '通常')
    for (const id of ['presents', 'forwardedDraws', 'skippedDraws', 'skippedDispatches', 'skippedClears'])
      put(id, rates ? rateNumber.format(rates[id]) + ' 回/秒' : '—')
  }
  $('render').classList.toggle(
    'paused',
    !!(graphics?.disabled3D || graphics?.draw?.active || graphics?.nullVerified),
  )
  put('clock', s ? stamp(f.ms) : '--:--:--')
  put('territory', phaseLabel(s))
  put(
    'coordinates',
    player
      ? 'X ' + pos(player.position.x) + '　Y ' + pos(player.position.y) + '　Z ' + pos(player.position.z)
      : '—',
  )
  put('job', player ? player.job + '　Lv. ' + player.level : 'プレイヤー')
  const states = {
    NormalConditions: '通常',
    Mounted: '騎乗中',
    InCombat: '戦闘中',
    Flying: '飛行中',
    Swimming: '遊泳中',
    Diving: '潜水中',
  }
  put('condition', s?.conditions.map((c) => states[c] || c).join(' · ') || '—')
  for (const id of ['hp', 'mp']) {
    const max = player?.[id === 'hp' ? 'maxHp' : 'maxMp'] || 1
    $(id).max = max
    $(id).value = player?.[id] || 0
    put(id + 'text', player ? player[id].toLocaleString('ja-JP') : '—')
    $(id).title = player ? player[id] + ' / ' + max : ''
  }
  put(
    'cast',
    player?.cast
      ? '詠唱 #' +
          player.cast.actionId +
          '　' +
          pos(player.cast.elapsed) +
          ' / ' +
          pos(player.cast.total) +
          ' 秒'
      : '',
  )
  put(
    'party',
    s?.party.map((m) => m.job + ' ' + Math.round((m.hp / Math.max(m.maxHp, 1)) * 100) + '%').join('　') || '',
  )
  put('nav', s?.navigation ? s.navigation.mode + ' · ' + (s.navigation.busy ? '処理中' : '待機中') : '—')
  put('target', s?.target ? label(s.target) + ' · ' + pos(s.target.distance) + ' y' : '—')
  const c = s?.context
  put('slots', c?.freeSlots != null ? c.freeSlots + ' / ' + c.bagCapacity : '—')
  $('more').hidden = !c
  put('counts', '追跡クエスト ' + (c?.quests.length || 0) + ' 件　FATE ' + (c?.fates.length || 0) + ' 件')
  put(
    'detail',
    c
      ? [
          ...c.quests.map((q) => q.name + '　#' + q.step),
          ...c.fates.map((v) => v.name + '　' + v.progress + '%'),
        ].join('\n')
      : '',
  )
  put('degraded', s?.missing.length ? '取得できません　' + s.missing.join(' / ') : '')
  put('timing', s ? '取得 ' + s.sampleMicroseconds + ' µs　#' + s.frame : '—')
  put('pid', s ? 'PID ' + s.pid : '—')
  put('dialog', s?.dialogs.map((d) => [d.addon, ...d.text].join('\n')).join('\n') || '')
  $('dialog').hidden = !s?.dialogs.length
  $('empty').hidden = !!player
  put('empty', s ? '現在地のデータがありません' : 'ゲームからのデータを待っています')
  $('live').disabled = !held
  $('hold').disabled = !f
  $('hold').textContent = held ? '再開' : '一時停止'
  $('history').max = Math.max(0, history.frames.length - 1)
  $('history').value = Math.max(0, history.index)
  $('history').disabled = history.frames.length < 2
  put('elapsed', held ? '−' + pos((history.frames.at(-1).ms - f.ms) / 1000) + 's' : '現在')
  const query = $('filter').value.trim().toLowerCase()
  const items = s?.nearby.filter((a) => (a.name + ' ' + a.kind).toLowerCase().includes(query)) || []
  put('count', String(items.length))
  list(items)
  events()
  radar.load(s?.mapKey)
  radar.render(s, history.trail(), items)
}

for (const id of ['plan', 'tilt']) {
  $(id).onclick = () => {
    $('plan').setAttribute('aria-pressed', String(id === 'plan'))
    $('tilt').setAttribute('aria-pressed', String(id === 'tilt'))
    radar.mode(id === 'tilt')
  }
}
$('minus').onclick = () => radar.zoom(1.28)
$('plus').onclick = () => radar.zoom(1 / 1.28)
$('filter').oninput = schedule
$('hold').onclick = () => {
  history.focus = history.focus ? null : history.current
  schedule()
}
$('history').oninput = (e) => {
  history.seek(Number(e.target.value))
  schedule()
}
$('live').onclick = () => {
  history.focus = null
  schedule()
}
const feed = new EventSource('/api/live')
feed.onmessage = (event) => {
  const s = JSON.parse(event.data)
  online = !!s
  lastSeen = Date.now()
  if (s) {
    if (s.territoryId !== history.frames.at(-1)?.s.territoryId) radar.selected = null
    history.push(s)
  }
  schedule()
}
feed.onerror = () => {
  online = false
  schedule()
}
setInterval(() => {
  if (online && Date.now() - lastSeen > 3500) {
    online = false
    schedule()
  }
}, 1000)
schedule()
