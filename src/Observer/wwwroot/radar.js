import { t } from './i18n.js'
import { camera, decode, hue, label, pos, isEnemy } from './model.js'
const tau = 2 * Math.PI
export class Radar {
  radius = 55
  yaw = 0
  pitch = 0
  selected = null
  key = null
  polygons = []
  painted = ''
  message = ''
  hits = []
  constructor(canvas, note, draw) {
    this.canvas = canvas
    this.note = note
    this.draw = draw
    this.base = document.createElement('canvas')
    new ResizeObserver(() => {
      this.painted = ''
      draw()
    }).observe(canvas)
    canvas.addEventListener(
      'wheel',
      (e) => {
        e.preventDefault()
        this.zoom(e.deltaY > 0 ? 1.16 : 1 / 1.16)
      },
      { passive: false },
    )
    let drag
    canvas.onpointerdown = (e) => {
      canvas.setPointerCapture(e.pointerId)
      drag = { x: e.clientX, y: e.clientY, yaw: this.yaw, pitch: this.pitch }
    }
    canvas.onpointermove = (e) => {
      if (drag && this.pitch) {
        this.yaw = drag.yaw + (e.clientX - drag.x) / 145
        this.pitch = Math.max(0.2, Math.min(1.22, drag.pitch + (e.clientY - drag.y) / 160))
        this.draw()
      }
    }
    canvas.onpointercancel = () => (drag = null)
    canvas.onpointerup = (e) => {
      if (drag && Math.hypot(e.clientX - drag.x, e.clientY - drag.y) < 5) {
        const box = canvas.getBoundingClientRect()
        const hit = this.hits.find(
          (v) => Math.hypot(v.x - e.clientX + box.left, v.y - e.clientY + box.top) < 11,
        )
        this.selected = hit?.id ?? null
        this.draw()
      }
      drag = null
    }
  }
  zoom(factor) {
    this.radius = Math.max(10, Math.min(140, this.radius * factor))
    this.draw()
  }
  mode(tilted) {
    this.yaw = tilted ? 0.47 : 0
    this.pitch = tilted ? 0.91 : 0
    this.draw()
  }
  select(a) {
    this.selected = this.selected === a.id ? null : a.id
    if (this.selected && a.distance > this.radius * 0.88) this.radius = Math.min(140, a.distance * 1.17)
    this.draw()
  }
  async load(key, session) {
    if (this.key === key && this.session === session) return
    this.session = session
    this.request?.abort()
    this.key = key
    this.polygons = []
    this.painted = ''
    this.message = ''
    if (!key) return
    const controller = (this.request = new AbortController())
    this.message = t('mapLoading')
    try {
      const response = await fetch(
        '/api/surface?map=' + encodeURIComponent(key) + '&session=' + encodeURIComponent(session),
        {
          signal: controller.signal,
        },
      )
      if (!response.ok) throw new Error('No mesh')
      const data = await response.arrayBuffer()
      if (controller.signal.aborted) return
      this.polygons = decode(data)
      this.message =
        t('cached') +
        (response.headers.get('X-Surface-Variants') === 'multiple' ? t('variants') : '')
    } catch {
      if (controller.signal.aborted) return
      this.message = t('noTerrain')
    }
    this.painted = ''
    this.draw()
  }
  render(s, trail, items, showTarget = true) {
    const canvas = this.canvas,
      w = canvas.clientWidth,
      h = canvas.clientHeight
    if (w < 1 || h < 1) return
    const dpr = Math.min(2, devicePixelRatio || 1)
    const cw = Math.round(w * dpr),
      ch = Math.round(h * dpr)
    if (canvas.width !== cw || canvas.height !== ch) {
      canvas.width = this.base.width = cw
      canvas.height = this.base.height = ch
      this.painted = ''
    }
    const ctx = canvas.getContext('2d')
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0)
    ctx.clearRect(0, 0, w, h)
    this.hits = []
    this.note.textContent = s?.player ? this.message + (this.pitch ? t('rotate') : '') : ''
    if (!s?.player) return
    const p = s.player.position
    const cam = camera(p, w, h, this.radius, this.yaw, this.pitch)
    const stamp = [p.x, p.y, p.z, this.yaw, this.pitch, this.radius].join('/')
    if (this.painted !== stamp) {
      const bg = this.base.getContext('2d')
      bg.setTransform(dpr, 0, 0, dpr, 0, 0)
      bg.clearRect(0, 0, w, h)
      const width = w / cam.scale + 250,
        height = h / cam.scale / cam.tilt + 250
      const span = Math.max(width, height)
      bg.strokeStyle = '#17222f'
      bg.lineWidth = 0.8
      bg.beginPath()
      const step = this.radius > 85 ? 20 : 10
      for (let x = -span; x <= span; x += step) {
        const nx = Math.round((p.x + x) / step) * step,
          nz = Math.round((p.z + x) / step) * step
        bg.moveTo(...cam.project(nx, p.y, p.z - span))
        bg.lineTo(...cam.project(nx, p.y, p.z + span))
        bg.moveTo(...cam.project(p.x - span, p.y, nz))
        bg.lineTo(...cam.project(p.x + span, p.y, nz))
      }
      bg.stroke()
      bg.lineWidth = 0.65
      for (const poly of this.polygons) {
        const a = poly.vertices,
          dy = poly.y - p.y
        if (!this.pitch && Math.abs(dy) > 16) continue
        if (Math.abs(a[0] - p.x) > span || Math.abs(a[2] - p.z) > span) continue
        let xmin = Infinity,
          xmax = -Infinity,
          ymin = Infinity,
          ymax = -Infinity
        const points = []
        for (let i = 0; i < a.length; i += 3) {
          const [x, y] = cam.project(a[i], a[i + 1], a[i + 2])
          xmin = Math.min(x, xmin)
          xmax = Math.max(x, xmax)
          ymin = Math.min(y, ymin)
          ymax = Math.max(y, ymax)
          points.push(x, y)
        }
        if (xmax < 0 || xmin > w || ymax < 0 || ymin > h) continue
        const shade = Math.round(Math.max(-14, Math.min(17, dy * 1.2)))
        bg.fillStyle = 'rgb(' + (30 + shade) + ',' + (51 + shade) + ',' + (65 + shade) + ')'
        bg.strokeStyle = '#304d5e'
        bg.beginPath()
        bg.moveTo(points[0], points[1])
        for (let i = 2; i < points.length; i += 2) bg.lineTo(points[i], points[i + 1])
        bg.closePath()
        bg.fill()
        bg.stroke()
      }
      this.painted = stamp
    }
    ctx.drawImage(this.base, 0, 0, w, h)
    ctx.strokeStyle = '#7fb6cf55'
    ctx.lineWidth = 1
    ctx.font = '11px Consolas, monospace'
    const ring = this.radius > 75 ? 30 : this.radius > 32 ? 15 : 5
    for (let r = ring; r < this.radius; r += ring) {
      ctx.beginPath()
      ctx.ellipse(w / 2, h / 2, r * cam.scale, r * cam.scale * cam.tilt, 0, 0, tau)
      ctx.stroke()
      ctx.fillStyle = '#99b2c3'
      ctx.fillText(r + 'y', w / 2 + 5, h / 2 - r * cam.scale * cam.tilt - 4)
    }
    const route = (path, color) => {
      ctx.strokeStyle = color
      ctx.lineWidth = 2
      ctx.beginPath()
      for (const pt of path) ctx.lineTo(...cam.at(pt))
      ctx.stroke()
    }
    route(trail, '#61e1c7')
    if (s.waypoints?.length) {
      ctx.setLineDash([5, 4])
      route([p, ...s.waypoints], '#f8c17a')
      ctx.setLineDash([])
    }
    const labels = [],
      near = []
    const actors = [...items]
    if (showTarget && s.target && !actors.some((a) => a.id === s.target.id)) actors.push(s.target)
    for (const a of actors.reverse()) {
      const [x, y] = cam.at(a.position)
      if (x < 0 || x > w || y < 0 || y > h) continue
      const selected = a.id === this.selected || a.id === s.target?.id
      this.hits.unshift({ id: a.id, x, y })
      if (a.id === this.selected) {
        ctx.save()
        ctx.strokeStyle = '#e9eff6b0'
        ctx.setLineDash([4, 4])
        ctx.beginPath()
        ctx.moveTo(w / 2, h / 2)
        ctx.lineTo(x, y)
        ctx.stroke()
        ctx.restore()
      }
      ctx.lineWidth = 1.6
      ctx.fillStyle = hue(a)
      ctx.strokeStyle = '#07111b'
      ctx.beginPath()
      if (isEnemy(a)) {
        ctx.moveTo(x - 6, y - 4)
        ctx.lineTo(x + 6, y - 4)
        ctx.lineTo(x, y + 6)
        ctx.closePath()
      } else if (a.kind === 'Aetheryte') {
        ctx.moveTo(x, y - 7)
        ctx.lineTo(x + 5, y)
        ctx.lineTo(x, y + 7)
        ctx.lineTo(x - 5, y)
        ctx.closePath()
      } else ctx.arc(x, y, selected ? 5 : 3.7, 0, tau)
      ctx.fill()
      ctx.stroke()
      if (isEnemy(a) && a.maxHp > 0 && (selected || a.inCombat || a.hp < a.maxHp)) {
        ctx.fillStyle = '#07111b'
        ctx.fillRect(x - 15, y - 14, 30, 5)
        ctx.fillStyle = '#ff897a'
        ctx.fillRect(x - 14, y - 13, 28 * Math.min(1, a.hp / a.maxHp), 3)
      }
      if (selected) {
        ctx.beginPath()
        ctx.arc(x, y, 10, 0, tau)
        ctx.strokeStyle = '#fff'
        ctx.stroke()
        labels.push([x, y, label(a) + '  ' + pos(a.distance) + 'y'])
      } else if (a.name) near.unshift([x, y, label(a) + '  ' + pos(a.distance) + 'y'])
    }
    ctx.fillStyle = '#62efd4'
    ctx.strokeStyle = '#071316'
    ctx.lineWidth = 2.5
    ctx.save()
    ctx.translate(w / 2, h / 2)
    const [fx, fy] = cam.project(p.x + Math.sin(s.player.rotation), p.y, p.z + Math.cos(s.player.rotation))
    ctx.rotate(Math.atan2(fy - h / 2, fx - w / 2) + Math.PI / 2)
    ctx.beginPath()
    ctx.moveTo(0, -13)
    ctx.lineTo(9, 10)
    ctx.lineTo(0, 6)
    ctx.lineTo(-9, 10)
    ctx.closePath()
    ctx.stroke()
    ctx.fill()
    ctx.restore()
    ctx.save()
    ctx.translate(w - 34, 36)
    ctx.rotate(this.yaw)
    ctx.fillStyle = '#bdd0dd'
    ctx.textAlign = 'center'
    ctx.fillText('N', 0, -14)
    ctx.beginPath()
    ctx.moveTo(0, -10)
    ctx.lineTo(-5, 8)
    ctx.lineTo(0, 5)
    ctx.lineTo(5, 8)
    ctx.fill()
    ctx.restore()
    const used = [
      [w / 2 - 18, h / 2 - 18, w / 2 + 18, h / 2 + 18],
      [w - 55, 0, w, 62],
      [0, h - 36, 235, h],
    ]
    let n = 0
    for (const [x, y, text] of [...labels, ...near]) {
      const important = n++ < labels.length
      if (!important && used.length >= (w > 500 ? 8 : 5)) break
      ctx.font = (important ? 'bold 13px' : '12px') + ' "Yu Gothic UI",Meiryo,sans-serif'
      const size = Math.min(w - 12, ctx.measureText(text).width + 16)
      const left = Math.max(6, Math.min(w - size - 6, x - size / 2))
      const top = [y - 37, y + 14].find((t) => {
        if (t < 3 || t + 23 > h) return false
        if (used.some(([a, b, c, d]) => left < c + 4 && left + size > a - 4 && t < d + 4 && t + 23 > b - 4))
          return false
        return (
          important ||
          !this.hits.some(
            (pt) => pt.x >= left - 3 && pt.x <= left + size + 3 && pt.y > t - 5 && pt.y < t + 28,
          )
        )
      })
      if (top == null && !important) continue
      const dy = top ?? (y < 40 ? y + 14 : y - 37)
      used.push([left, dy, left + size, dy + 23])
      ctx.fillStyle = important ? '#123c39' : '#09121edb'
      ctx.fillRect(left, dy, size, 23)
      ctx.fillStyle = important ? '#91f6dd' : '#d0deeb'
      ctx.fillText(text, left + 8, dy + 16, size - 16)
    }
  }
}
