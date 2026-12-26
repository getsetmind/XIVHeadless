import { locale, localizePage, setLanguage, t } from './i18n.js'
import {
  Timeline,
  stamp,
  pos,
  label,
  Roster,
  displayMode,
  phaseLabel,
  kindLabel,
  conditionLabel,
  dialogLabel,
  attention,
  isEnemy,
  nearbyItems,
  visibleAddons,
  battleDetails,
  relativeHeight,
} from './model.js'
import { Radar } from './radar.js'

const $ = (id) => document.getElementById(id)
const put = (id, text) => {
  if ($(id).textContent !== text) $(id).textContent = text
}
const roster = new Roster()
const emptyHistory = new Timeline()
let history = emptyHistory
let active = null
let rateNumber = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 })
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

const panels = ['near', 'enemy', 'addon']
const queryField = { near: 'filter', enemy: 'enemyQuery', addon: 'addonQuery' }
const addonKey = (a) => a.id + '/' + a.name
let kindsKey = ''
for (const tab of panels) {
  $(tab + '-tab').onclick = () => {
    if (!active) return
    active.panel = tab
    $('filter').value = active[queryField[tab]]
    $('list').scrollTop = 0
    radar.selected = null
    schedule()
  }
}
$('filter').oninput = () => {
  if (active) active[queryField[active.panel]] = $('filter').value
  schedule()
}
$('kind').onchange = () => {
  if (active) active.kind = $('kind').value
  schedule()
}
$('clear-object').onclick = () => {
  radar.selected = null
  schedule()
}

function inspectAddon(s, addon) {
  $('addon-info').hidden = !addon
  if (!addon) return
  put('addon-name', addon.name + '　#' + addon.id)
  put(
    'addon-meta',
    'X ' +
      addon.x +
      '　Y ' +
      addon.y +
      '　' +
      addon.width +
      ' × ' +
      addon.height +
      t('addonValues', addon.values),
  )
  const surface = s.graphics.surface
  const layout = $('addon-layout')
  layout.style.display = surface?.width && surface.height && addon.width && addon.height ? '' : 'none'
  if (!surface) return
  layout.setAttribute('viewBox', '0 0 ' + surface.width + ' ' + surface.height)
  for (const prop of ['x', 'y', 'width', 'height']) $('addon-bounds').setAttribute(prop, addon[prop])
}

function list(s) {
  const panel = active?.panel ?? 'near'
  const addon = panel === 'addon'
  const query = $('filter').value
  const all = s?.nearby ?? []
  const enemies = all.filter(isEnemy)
  const types = [...new Set(all.map((a) => a.kind))].sort()
  if (active?.kind && !types.includes(active.kind)) types.push(active.kind)
  if (types.join() !== kindsKey) {
    kindsKey = types.join()
    $('kind').replaceChildren(
      new Option(t('allKinds'), ''),
      ...types.map((kind) => new Option(kindLabel({ kind }), kind)),
    )
  }
  $('kind').value = active?.kind ?? ''
  $('kind').hidden = panel !== 'near'
  $('filter').placeholder = addon ? t('addonSearch') : t('search')
  $('filter').setAttribute('aria-label', $('filter').placeholder)
  for (const tab of panels) $(tab + '-tab').setAttribute('aria-pressed', String(tab === panel))
  put('count', String(all.length))
  put('enemy-count', String(enemies.length))
  put('addon-count', s?.addons ? String(s.addons.length) : '—')
  const items = addon
    ? all
    : nearbyItems(s, query, panel === 'near' ? active?.kind : '').filter(
        (a) => panel !== 'enemy' || isEnemy(a),
      )
  const rows = addon ? visibleAddons(s, query) : items
  const chosen = rows.find((a) => (addon ? addonKey(a) === active?.addon : a.id === radar.selected))
  inspectAddon(s, addon ? chosen : null)
  if (!addon && !chosen && radar.selected != null) radar.selected = null
  const actor = addon ? items.find((a) => a.id === radar.selected) : chosen
  $('inspect').hidden = !actor || !s?.player
  if (actor && s?.player) {
    put('object-name', label(actor))
    put('object-kind', isEnemy(actor) ? t('enemyType') : kindLabel(actor))
    put(
      'object-position',
      [
        pos(actor.distance) + ' y',
        relativeHeight(s.player, actor),
        battleDetails(actor),
        actor.maxHp ? actor.hp.toLocaleString(locale) + ' / ' + actor.maxHp.toLocaleString(locale) : '',
        actor.cast ? t('cast') + actor.cast.actionId : '',
      ]
        .filter(Boolean)
        .join('　'),
    )
  }
  const scope = addon
    ? t('shown')
    : panel === 'enemy'
      ? t('hostile')
      : t('selectable')
  put('scope', t('scope', scope, rows.length))
  const key = JSON.stringify([
    panel,
    active?.addon,
    radar.selected,
    !!s,
    !!s?.addons,
    enemies.length,
    rows.map((a) =>
      addon ? addonKey(a) : [a.id, a.name, a.kind, a.hostile, pos(a.distance), battleDetails(a)],
    ),
  ])
  if (key === currentList) return items
  currentList = key
  const box = $('list')
  const focused = box.contains(document.activeElement) ? document.activeElement.dataset.actor : null
  const scroll = box.scrollTop
  const nodes = rows.map((a) => {
    const row = document.createElement('button')
    row.dataset.actor = addon ? addonKey(a) : a.id
    row.setAttribute('aria-pressed', String(a === chosen))
    if (!addon) {
      const icon = document.createElement('span')
      icon.className = 'symbol ' + (isEnemy(a) ? 'hostile' : a.kind)
      icon.setAttribute('aria-hidden', 'true')
      row.append(icon)
    }
    const text = document.createElement('span')
    text.className = 'name'
    text.textContent = addon ? a.name : label(a)
    const detail = addon ? '' : battleDetails(a)
    if (detail) {
      const extra = document.createElement('small')
      extra.textContent = detail
      text.append(extra)
    }
    const distance = document.createElement('span')
    distance.className = 'distance'
    distance.textContent = addon ? '#' + a.id : pos(a.distance) + ' y'
    row.append(text, distance)
    row.onclick = () => {
      if (addon) {
        active.addon = a === chosen ? null : addonKey(a)
        schedule()
      } else radar.select(a)
    }
    return row
  })
  box.replaceChildren(...nodes)
  if (!nodes.length)
    box.textContent = !s
      ? t('waiting')
      : addon && !s.addons
        ? t('worldOnly')
        : panel === 'enemy' && !enemies.length
          ? t('noEnemies')
          : t('none')
  box.scrollTop = scroll
  if (focused) nodes.find((r) => r.dataset.actor === focused)?.focus({ preventScroll: true })
  return items
}

let allEvents = true
for (const id of ['all-events', 'own-events'])
  $(id).onclick = () => {
    allEvents = id === 'all-events'
    schedule()
  }
function events() {
  $('all-events').setAttribute('aria-pressed', String(allEvents))
  $('own-events').setAttribute('aria-pressed', String(!allEvents))
  const entries = roster.events(allEvents)
  const key = JSON.stringify([
    history.focus?.ms,
    entries.map((e) => [e.row.key, e.row.name, e.frame.ms, e.text]),
  ])
  if (key === currentEvents) return
  currentEvents = key
  const box = $('events')
  box.replaceChildren(
    ...entries.map((e) => {
      const btn = document.createElement('button')
      const time = document.createElement('time')
      const name = document.createElement('span')
      const text = document.createElement('span')
      time.textContent = stamp(e.frame.ms)
      name.textContent = e.row.name || 'PID ' + e.row.pid
      text.textContent = e.text
      btn.append(time, name, text)
      btn.setAttribute('aria-pressed', String(e.frame === history.focus))
      btn.onclick = () => {
        if (roster.revisit(e)) {
          onlyAttention = false
          radar.selected = null
          refresh()
          buttons.get(e.row.key)?.scrollIntoView?.({ block: 'nearest', inline: 'nearest' })
        }
      }
      return btn
    }),
  )
  if (!entries.length) box.textContent = t('noEvents')
}
function render() {
  const f = history.current,
    held = !!history.focus
  const s = held || online ? f?.s : null
  const player = s?.player
  const state = held ? t('history') : online ? t('online') : t('offline')
  put('connection', state)
  $('connection').dataset.state = held ? 'past' : online ? 'live' : 'lost'
  const graphics = s?.graphics
  put('render', displayMode(graphics, history.drawRates()))
  $('drawing').hidden = !graphics?.draw
  if (graphics?.draw) {
    const rates = history.drawRates()
    const backend = graphics.draw.backend === 'warp' ? 'WARP' : 'GPU'
    put('draw-title', t('statsPrefix') + backend + (rates ? '' : t('measuring')))
    put(
      'visible',
      graphics.windowless ? t('noWindow') : graphics.hiddenByPlugin ? t('pluginHidden') : t('normal'),
    )
    for (const id of ['presents', 'forwardedDraws', 'skippedDraws', 'skippedDispatches', 'skippedClears'])
      put(id, rates ? rateNumber.format(rates[id]) + t('perSecond') : '—')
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
  put('job', player ? player.job + '　Lv. ' + player.level : t('player'))
  put('identity', active?.name || (active ? 'PID ' + active.pid : ''))
  put('condition', s?.conditions.map(conditionLabel).join(' · ') || '—')
  put(
    'span',
    history.frames.length
      ? t('last') + Math.round((history.frames.at(-1).ms - history.frames[0].ms) / 1000) + t('seconds')
      : '',
  )
  for (const id of ['hp', 'mp']) {
    const max = player?.[id === 'hp' ? 'maxHp' : 'maxMp'] || 1
    $(id).max = max
    $(id).value = player?.[id] || 0
    put(id + 'text', player ? player[id].toLocaleString(locale) : '—')
    $(id).title = player ? player[id] + ' / ' + max : ''
  }
  put(
    'cast',
    player?.cast
      ? t('cast') +
          player.cast.actionId +
          '　' +
          pos(player.cast.elapsed) +
          ' / ' +
          pos(player.cast.total) +
          t('seconds')
      : '',
  )
  put(
    'party',
    s?.party.map((m) => m.job + ' ' + Math.round((m.hp / Math.max(m.maxHp, 1)) * 100) + '%').join('　') || '',
  )
  put('nav', s?.navigation ? s.navigation.mode + ' · ' + (s.navigation.busy ? t('busy') : t('idleNav')) : '—')
  put('target', s?.target ? label(s.target) + ' · ' + pos(s.target.distance) + ' y' : '—')
  const c = s?.context
  put('slots', c?.freeSlots != null ? c.freeSlots + ' / ' + c.bagCapacity : '—')
  $('more').hidden = !c
  put('counts', t('counts', c?.quests.length || 0, c?.fates.length || 0))
  put(
    'detail',
    c
      ? [
          ...c.quests.map((q) => q.name + '　#' + q.step),
          ...c.fates.map((v) => v.name + '　' + v.progress + '%'),
        ].join('\n')
      : '',
  )
  put('degraded', s?.missing.length ? t('missing') + s.missing.join(' / ') : '')
  put('timing', s ? t('sample') + s.sampleMicroseconds + ' µs　#' + s.frame : '—')
  put('pid', s ? 'PID ' + s.pid : '—')
  put('dialog', s?.dialogs.map((d) => [dialogLabel(d.addon), ...d.text].join('\n')).join('\n') || '')
  $('dialog').hidden = !s?.dialogs.length
  $('empty').hidden = !!player
  put('empty', s ? t('noLocation') : t('waitingData'))
  $('live').disabled = !held
  $('hold').disabled = !f
  $('hold').textContent = held ? t('resume') : t('pause')
  $('history').max = Math.max(0, history.frames.length - 1)
  $('history').value = Math.max(0, history.index)
  $('history').disabled = history.frames.length < 2
  put('elapsed', held ? '−' + pos((history.frames.at(-1).ms - f.ms) / 1000) + 's' : t('now'))
  const items = list(s)
  events()
  radar.load(s?.mapKey, active?.key)
  radar.render(s, history.trail(), items, active?.panel !== 'enemy' && !active?.kind && !active?.filter)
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
let onlyAttention = false
$('attention').onclick = () => {
  onlyAttention = !onlyAttention
  drawRoster()
}
const buttons = new Map()
function drawRoster() {
  put('total', String(roster.sessions.size))
  let notices = 0
  $('attention').setAttribute('aria-pressed', String(onlyAttention))
  $('waiting').hidden = !!roster.active
  put(
    'waiting',
    roster.sessions.size ? t('pick') : t('waitingGame'),
  )
  for (const [key, button] of buttons) {
    if (!roster.sessions.has(key)) {
      button.remove()
      buttons.delete(key)
    }
  }
  for (const row of roster.sessions.values()) {
    let button = buttons.get(row.key)
    if (!button) {
      button = document.createElement('button')
      button.type = 'button'
      for (const tag of ['b', 'span', 'small', 'em']) button.append(document.createElement(tag))
      button.onclick = () => {
        roster.selected = row.key
        refresh()
      }
      buttons.set(row.key, button)
      $('sessions').append(button)
    }
    const s = row.online ? row.timeline.frames.at(-1)?.s : null
    const p = s?.player
    const hp = p ? Math.ceil((100 * p.hp) / Math.max(1, p.maxHp)) : null
    const warning = attention(s)
    if (warning) notices++
    button.hidden = onlyAttention && !warning
    button.title = 'PID ' + row.pid
    const detail = warning || (s?.conditions?.includes('InCombat') ? t('combat') : '')
    const lines = [
      row.name || 'PID ' + row.pid,
      s ? phaseLabel(s) : t('offline'),
      p ? p.job + '  Lv.' + p.level + '　HP ' + hp + '%' : s ? t('online') : t('noResponse'),
      detail,
    ]
    lines.forEach((text, i) => {
      if (button.children[i].textContent !== text) button.children[i].textContent = text
    })
    button.dataset.status = !s ? 'offline' : warning ? 'notice' : 'live'
    button.setAttribute('aria-pressed', String(row === roster.active))
  }
  put('attention-count', String(notices))
  if (onlyAttention) {
    $('waiting').hidden = notices > 0
    if (!notices) put('waiting', t('allClear'))
  }
}
function refresh() {
  if (active !== roster.active) {
    active = roster.active
    history = active?.timeline ?? emptyHistory
    $('filter').value = active ? active[queryField[active.panel]] : ''
    radar.selected = null
    currentList = currentEvents = null
  }
  online = !!active?.online
  drawRoster()
  schedule()
}
localizePage()
$('language').onchange = (event) => {
  setLanguage(event.target.value)
  try { localStorage.setItem('xh.language', locale) } catch {}
  localizePage()
  rateNumber = new Intl.NumberFormat(locale, { maximumFractionDigits: 1 })
  currentList = currentEvents = kindsKey = null
  radar.key = undefined
  for (const row of roster.sessions.values()) row.timeline.translateEvents()
  refresh()
}
const feed = new EventSource('/api/sessions')
feed.onmessage = (event) => {
  const last = history.frames.at(-1)?.s.territoryId
  roster.update(JSON.parse(event.data))
  if (history.frames.at(-1)?.s.territoryId !== last) radar.selected = null
  lastSeen = Date.now()
  refresh()
}
function disconnect() {
  for (const row of roster.sessions.values()) row.online = false
  refresh()
}
feed.onerror = disconnect
setInterval(() => {
  if (Date.now() - lastSeen > 3500 && [...roster.sessions.values()].some((row) => row.online)) disconnect()
}, 1000)
refresh()
