import { locale, t } from './i18n.js'
export const colors = { BattleNpc: '#f2ad78', Aetheryte: '#78caff', EventObj: '#d6baf2' }
export const isEnemy = (actor) => actor.kind === 'BattleNpc' && actor.hostile === true
export const hue = (actor) => (isEnemy(actor) ? '#ff897a' : colors[actor.kind] || '#aec1d8')
const kinds = {
  EventNpc: 'npc',
  BattleNpc: 'battleNpc',
  Aetheryte: 'aetheryte',
  EventObj: 'object',
  GatheringPoint: 'node',
  Treasure: 'chest',
}
export const kindLabel = (actor) => kinds[actor.kind] ? t(kinds[actor.kind]) : actor.kind
export const label = (actor) => actor.name || kindLabel(actor)
const conditions = {
  NormalConditions: 'normal',
  InCombat: 'combat',
  Mounted: 'mounted',
  Flying: 'flying',
  Swimming: 'swimming',
  Diving: 'diving',
  Casting: 'casting',
  BetweenAreas: 'zoning',
  BetweenAreas51: 'zoning',
  OccupiedInEvent: 'event',
  WatchingCutscene: 'scene',
  BoundByDuty: 'duty',
  InDutyQueue: 'queue',
  Dead: 'dead',
  Crafting: 'craft',
  Gathering: 'gather',
  Fishing: 'fish',
}
export const conditionLabel = (key) => conditions[key] ? t(conditions[key]) : key
const dialogs = {
  ContentsFinderConfirm: 'ready',
  SelectYesno: 'confirm',
  SelectOk: 'confirm',
  Error: 'error',
  Talk: 'talk',
  Dialogue: 'message',
  Shop: 'shop',
  Request: 'delivery',
  SelectString: 'choice',
  CutSceneSelectString: 'choice',
  SelectIconString: 'choice',
  JournalResult: 'reward',
}
export const dialogLabel = (key) => dialogs[key] ? t(dialogs[key]) : key
function disconnected(s) {
  return s?.phase === 'title' && s.dialogs?.some(d => d.addon === 'Dialogue' && d.text?.includes('90002'))
}
export function attention(s) {
  if (disconnected(s)) return t('lost')
  if (!s) return ''
  for (const addon of ['Error', 'ContentsFinderConfirm', 'SelectYesno', 'SelectOk']) {
    if (s.dialogs?.some((d) => d.addon === addon)) return dialogLabel(addon)
  }
  if (s.player?.maxHp > 0 && s.player.hp / s.player.maxHp < 0.3)
    return s.player.hp === 0 ? t('dead') : t('lowHp')
  if (s.context?.freeSlots === 0) return t('full')
  return ''
}
export function nearbyItems(actors, query, kind) {
  const q = query.trim().toLowerCase()
  if (!q && !kind) return actors
  return actors.filter((a) =>
    (!kind || kind === a.kind) && (!q || [a.name, a.kind, kindLabel(a)].join(' ').toLowerCase().includes(q)),
  )
}
export function visibleAddons(addons, query = '') {
  const q = query.trim().toLowerCase()
  return q ? addons.filter((a) => a.name.toLowerCase().includes(q) || String(a.id) === q) : addons
}
export function battleDetails(a) {
  if (a.kind !== 'BattleNpc') return ''
  const detail = []
  if (a.level) detail.push('Lv.' + a.level)
  if (a.maxHp > 0 && a.hp != null) detail.push('HP ' + Math.ceil((100 * a.hp) / a.maxHp) + '%')
  if (a.targetingMe) detail.push(t('targeting'))
  else if (a.inCombat) detail.push(t('combat'))
  if (a.cast) detail.push(t('castTime', pos(Math.max(0, a.cast.total - a.cast.elapsed))))
  return detail.join('　')
}
export function relativeHeight(player, actor) {
  const delta = actor.position.y - player.position.y
  return Math.abs(delta) < 0.05 ? t('sameLevel') : pos(Math.abs(delta)) + ' y ' + (delta > 0 ? t('above') : t('below'))
}
export const pos = (value) => value.toFixed(1)
export const stamp = (ms) =>
  new Date(ms).toLocaleTimeString(locale, {
    hour12: false,
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  })
export function camera(origin, w, h, radius, yaw, pitch) {
  const scale = Math.min(w, h) / (2 * radius)
  const c = Math.cos(yaw),
    s = Math.sin(yaw),
    tilt = Math.cos(pitch),
    height = Math.sin(pitch)
  function project(x, y, z) {
    const u = x - origin.x,
      v = z - origin.z
    return [
      w / 2 + scale * (u * c - v * s),
      h / 2 + scale * ((u * s + v * c) * tilt - (y - origin.y) * height),
    ]
  }
  return { scale, tilt, project, at: (p) => project(p.x, p.y, p.z) }
}
export function decode(data) {
  const a = new Float32Array(data)
  const polygons = []
  for (let i = 0; i < a.length; ) {
    const count = a[i++]
    if (!Number.isInteger(count) || count < 3 || count > 32 || i + count * 3 > a.length)
      throw new Error('surface')
    let y = 0
    const vertices = a.subarray(i, i + count * 3)
    for (let k = 1; k < vertices.length; k += 3) y += vertices[k]
    polygons.push({ vertices, y: y / count })
    i += count * 3
  }
  return polygons.sort((a, b) => a.y - b.y)
}
export function renderLabel(g) {
  if (!g) return t('unknownRender')
  if (g.nullRequested)
    return g.nullVerified
      ? t('verified') + (g.hiddenByPlugin ? t('hidden') : '')
      : t('unverified') + (g.activeAdapter || t('checking'))
  const remaining = Math.ceil(g.remainingMs / 1000) + t('seconds')
  if (g.draw?.active) return (g.draw.backend === 'warp' ? 'WARP' : 'GPU') + t('drawPaused') + remaining
  if (g.state === 'pending') return t('pausing')
  if (g.ownsFlag) return t('paused') + remaining
  if (g.disabled3D) return t('external')
  if (g.draw?.backend === 'warp') return t('warp')
  return g.disabled3D === false ? t('enabled') : t('unknownRender')
}
export function phaseLabel(s) {
  if (!s) return t('waiting')
  if (disconnected(s)) return t('lost')
  if (s.phase === 'world') return s.territory || t('area')
  if (s.phase === 'loading') return t('zoning')
  return (
    {
      title: t('title'),
      'title-movie': t('movie'),
      'character-select': t('selectChar'),
      'data-center-select': t('selectDc'),
      connecting: t('connecting'),
      'login-wait': t('login'),
      loading: t('loading'),
    }[s.lobbyScreen] || t('lobby')
  )
}
export function diff(old, value) {
  if (
    !old ||
    disconnected(old) !== disconnected(value) ||
    old.phase !== value.phase ||
    old.territoryId !== value.territoryId ||
    old.lobbyScreen !== value.lobbyScreen
  )
    return [value.phase === 'world' ? t('connectedTo', phaseLabel(value)) : phaseLabel(value)]
  const lines = []
  if (!!old.graphics.draw?.active !== !!value.graphics.draw?.active)
    lines.push(value.graphics.draw?.active ? t('skipStart') : t('skipEnd'))
  if (old.graphics.disabled3D !== value.graphics.disabled3D)
    lines.push(value.graphics.disabled3D ? t('pause3d') : t('resume3d'))
  if (old.target?.id !== value.target?.id)
    lines.push(value.target ? t('targetPrefix') + label(value.target) : t('cleared'))
  if (!!old.navigation?.busy !== !!value.navigation?.busy)
    lines.push(value.navigation?.busy ? t('navStart') : t('navEnd'))
  for (const d of value.dialogs)
    if (!old.dialogs.some((p) => p.addon === d.addon)) lines.push(dialogLabel(d.addon))
  for (const f of value.conditions) if (!old.conditions.includes(f)) lines.push(conditionLabel(f))
  if (old.conditions.includes('InCombat') && !value.conditions.includes('InCombat')) lines.push(t('combatEnd'))
  const notice = attention(value)
  if (notice && notice !== attention(old) && !lines.includes(notice)) lines.push(notice)
  if (old.context?.freeSlots === 0 && value.context?.freeSlots > 0) lines.push(t('space'))
  if (value.player?.cast && old.player?.cast?.actionId !== value.player.cast.actionId)
    lines.push(t('castEvent') + value.player.cast.actionId)
  return lines
}
// Snapshots are detached JSON. Reuse equal rows within this timeline segment
// only. Compare every field, including optional fields that disappeared.
function sameValue(a, b) {
  if (a === b) return true
  if (!a || !b || typeof a !== 'object' || typeof b !== 'object') return false
  if (Array.isArray(a) !== Array.isArray(b)) return false
  const keys = Object.keys(a)
  if (keys.length !== Object.keys(b).length) return false
  for (const key of keys) if (!sameValue(a[key], b[key])) return false
  return true
}

function shareHistory(previous, current) {
  const next = { ...current }
  for (const key of ['nearby', 'addons', 'waypoints', 'party', 'dialogs', 'conditions']) {
    const before = previous[key], after = current[key]
    if (!before || !after || before === after) continue
    let unchanged = before.length === after.length
    const rows = after.map((row, i) => {
      const old = before[i]
      if ((key !== 'nearby' || old?.distance === row.distance) && sameValue(old, row)) return old
      unchanged = false
      // The player can move while an actor stays put.
      if (key === 'nearby' && old && old.id === row.id && row.position && sameValue(old.position, row.position))
        return { ...row, position: old.position }
      return row
    })
    next[key] = unchanged ? before : rows
  }
  if (current.context && sameValue(previous.context, current.context)) next.context = previous.context
  return next
}

export class Timeline {
  frames = []
  events = []
  focus = null
  segment = 0
  push(s) {
    const ms = Date.parse(s.time)
    const prev = this.frames.at(-1)
    if (prev && prev.s.frame === s.frame && prev.s.time === s.time) return
    const gap = !prev || ms < prev.ms || ms - prev.ms > 3500 || prev.s.frame > s.frame
    if (gap || prev.s.territoryId !== s.territoryId || prev.s.phase !== s.phase) this.segment++
    else s = shareHistory(prev.s, s)
    const frame = { s, ms, segment: this.segment }
    this.frames.push(frame)
    if (this.frames.length > 600) this.frames.shift()
    const previous = gap ? null : prev.s
    diff(previous, s).forEach((text, index) => this.events.unshift({ frame, text, previous, index }))
    this.events = this.events.filter((e) => e.frame.ms >= this.frames[0].ms).slice(0, 60)
    if (this.focus && !this.frames.includes(this.focus)) this.focus = this.frames[0]
  }
  translateEvents() {
    for (const event of this.events) {
      event.text = diff(event.previous, event.frame.s)[event.index] ?? event.text
    }
  }
  get current() {
    return this.focus || this.frames.at(-1)
  }
  get index() {
    return this.focus ? this.frames.indexOf(this.focus) : this.frames.length - 1
  }
  seek(index) {
    this.focus = this.frames[index] || null
  }
  drawRates() {
    const end = this.current
    const d = end?.s.graphics.draw
    if (!d) return null
    for (let i = this.index - 1; i >= 0; i--) {
      const start = this.frames[i]
      const old = start.s.graphics.draw
      const seconds = (end.ms - start.ms) / 1000
      if (
        start.segment !== end.segment ||
        seconds > 2 ||
        !old ||
        old.backend !== d.backend ||
        start.s.graphics.state !== end.s.graphics.state ||
        old.active !== d.active ||
        start.s.graphics.activeAdapter !== end.s.graphics.activeAdapter
      )
        break
      if (seconds < 1) continue
      const rates = {}
      for (const field of [
        'presents',
        'forwardedDraws',
        'skippedDraws',
        'skippedDispatches',
        'skippedClears',
      ]) {
        const delta = d[field] - old[field]
        if (!Number.isSafeInteger(delta) || delta < 0) return null
        rates[field] = delta / seconds
      }
      return rates.presents > 0 ? rates : null
    }
    return null
  }
  trail() {
    const points = []
    let last
    for (let i = this.index; i >= 0; i--) {
      const frame = this.frames[i]
      if (!frame.s.player || frame.segment !== this.current.segment) break
      const p = frame.s.player.position
      if (!last || Math.hypot(last.x - p.x, last.z - p.z) > 0.2) {
        points.push(p)
        last = p
      }
    }
    return points
  }
}

// A restarted process gets a new key even when Windows reuses the PID.
export class Roster {
  sessions = new Map()
  selected = null
  update(packets) {
    const keys = new Set(packets.map((p) => p.key))
    for (const key of this.sessions.keys()) if (!keys.has(key)) this.sessions.delete(key)
    for (const { key, pid, world } of packets) {
      const name = world?.player?.name
      let row = this.sessions.get(key)
      if (!row || (name && row.name && name !== row.name)) {
        row = {
          key,
          pid,
          timeline: new Timeline(),
          name: '',
          filter: '',
          kind: '',
          panel: 'near',
          addon: null,
          addonQuery: '',
          enemyQuery: '',
        }
        this.sessions.set(key, row)
      }
      row.online = !!world
      if (name) row.name = name
      if (world) row.timeline.push(world)
    }
    if (this.selected === null && packets.length)
      this.selected = packets.find((p) => p.world)?.key ?? packets[0].key
  }
  get active() {
    return this.sessions.get(this.selected)
  }
  events(all) {
    const rows = all ? [...this.sessions.values()] : this.active ? [this.active] : []
    return rows
      .flatMap((row) => row.timeline.events.map((event) => ({ row, ...event })))
      .sort((a, b) => b.frame.ms - a.frame.ms)
      .slice(0, 60)
  }
  revisit({ row, frame }) {
    if (this.sessions.get(row.key) !== row) return false
    const index = row.timeline.frames.indexOf(frame)
    if (index < 0) return false
    this.selected = row.key
    row.timeline.seek(index)
    return true
  }
}

export function displayMode(graphics, rates) {
  if (!graphics?.windowless) return renderLabel(graphics)
  if (graphics.state === 'idle3d' && graphics.disabled3D && graphics.ownsFlag) return t('idle')
  if (!rates) return t('windowless')
  if (rates.forwardedDraws === 0 && rates.skippedDraws > 0) return t('headless')
  if (rates.forwardedDraws > 0 && rates.skippedDraws > 0) return t('throttled')
  return t('windowless')
}
