export const colors = { BattleNpc: '#f2ad78', Aetheryte: '#78caff', EventObj: '#d6baf2' }
export const hue = (actor) => colors[actor.kind] || '#aec1d8'
export const label = (actor) => actor.name || actor.kind
export const pos = (value) => value.toFixed(1)
export const stamp = (ms) =>
  new Date(ms).toLocaleTimeString('ja-JP', {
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
  for (let i = 0; i < a.length;) {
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
  if (!g) return '描画情報なし'
  if (g.nullRequested)
    return g.nullVerified
      ? 'NULL 確認済み' + (g.hiddenByPlugin ? ' · 非表示' : '')
      : 'NULL 未確認 · ' + (g.activeAdapter || '確認中')
  const remaining = Math.ceil(g.remainingMs / 1000) + ' 秒'
  if (g.draw?.active) return (g.draw.backend === 'warp' ? 'WARP' : 'GPU') + ' 描画停止中　' + remaining
  if (g.state === 'pending') return '描画を停止中…'
  if (g.ownsFlag) return '3D 停止中　' + remaining
  if (g.disabled3D) return '3D 停止中（外部）'
  if (g.draw?.backend === 'warp') return 'WARP 描画中'
  return g.disabled3D === false ? '3D 有効' : '描画情報なし'
}
export function phaseLabel(s) {
  if (!s) return '接続待ち'
  if (s.phase === 'world') return s.territory || 'エリアを確認中'
  if (s.phase === 'loading') return 'エリア移動中'
  return (
    {
      title: 'タイトル画面',
      'title-movie': 'オープニング再生中',
      'character-select': 'キャラクター選択',
      'data-center-select': 'データセンター選択',
      connecting: 'サーバーに接続中',
      'login-wait': 'ログイン待ち',
      loading: '読み込み中',
    }[s.lobbyScreen] || 'ワールドに入る前'
  )
}
export function diff(old, value) {
  if (
    !old ||
    old.phase !== value.phase ||
    old.territoryId !== value.territoryId ||
    old.lobbyScreen !== value.lobbyScreen
  )
    return [value.phase === 'world' ? phaseLabel(value) + ' に接続' : phaseLabel(value)]
  const lines = []
  if (!!old.graphics.draw?.active !== !!value.graphics.draw?.active)
    lines.push(value.graphics.draw?.active ? '描画命令の省略を開始' : '描画命令の省略を終了')
  if (old.graphics.disabled3D !== value.graphics.disabled3D)
    lines.push(value.graphics.disabled3D ? '3D 描画を停止' : '3D 描画を再開')
  if (old.target?.id !== value.target?.id)
    lines.push(value.target ? 'ターゲット　' + label(value.target) : 'ターゲット解除')
  if (!!old.navigation?.busy !== !!value.navigation?.busy)
    lines.push(value.navigation?.busy ? '経路処理を開始' : '経路処理を終了')
  for (const d of value.dialogs)
    if (!old.dialogs.some((p) => p.addon === d.addon)) lines.push('UI　' + d.addon)
  for (const f of value.conditions) if (!old.conditions.includes(f)) lines.push('状態　' + f)
  if (value.player?.cast && old.player?.cast?.actionId !== value.player.cast.actionId)
    lines.push('詠唱　#' + value.player.cast.actionId)
  return lines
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
    const frame = { s, ms, segment: this.segment }
    this.frames.push(frame)
    if (this.frames.length > 600) this.frames.shift()
    for (const text of diff(gap ? null : prev.s, s)) this.events.unshift({ frame, text })
    this.events = this.events.filter((e) => e.frame.ms >= this.frames[0].ms).slice(0, 60)
    if (this.focus && !this.frames.includes(this.focus)) this.focus = this.frames[0]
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
