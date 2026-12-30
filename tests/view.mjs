// Run from repository root. Exercises the view as a JS module with a DOM in memory.
// No browser automation, keyboard, mouse, game actions or remote resources.
import { createRequire } from 'node:module'
import { readFileSync, writeFileSync } from 'node:fs'
import { execFileSync } from 'node:child_process'
import assert from 'node:assert/strict'
const require = createRequire(new URL('../artifacts/view-test/package.json', import.meta.url))
const { parseHTML } = require('linkedom')
const { createCanvas } = require('@napi-rs/canvas')
const dir = 'artifacts/view-test/'
const live = process.argv.includes('--live')
const snapshot = live
  ? JSON.parse(
      execFileSync('src/Observer/bin/Release/net10.0-windows/xh.exe', ['status'], { encoding: 'utf8' }),
    )
  : {
      player: {
        position: { x: 0, y: 0, z: 0 },
        rotation: 0,
        job: 'DNC',
        level: 100,
        hp: 10,
        maxHp: 10,
        mp: 1,
        maxMp: 2,
      },
      phase: 'world',
      territoryId: 1,
      territory: 'Test',
      mapKey: 'test',
      frame: 1,
      time: new Date().toISOString(),
      graphics: { state: 'normal', disabled3D: false },
      conditions: ['NormalConditions'],
      missing: [],
      nearby: [
        {
          id: 'abc',
          name: 'NPC <b>test</b>',
          position: { x: 2, y: 0, z: 5 },
          distance: 5.4,
          kind: 'EventNpc',
        },
        {
          id: 'wolf',
          name: 'Wolf',
          position: { x: 4, y: 0, z: 3 },
          distance: 5,
          kind: 'BattleNpc',
          hostile: true,
        },
      ],
      addons: [{ id: 13, name: 'SelectYesno', x: 2, y: 3, width: 50, height: 10, values: 2 }],
      party: [],
      dialogs: [],
    }
const bin = live
  ? readFileSync(dir + 'surface.bin')
  : new Uint8Array(new Float32Array([3, 0, 0, 0, 10, 0, 0, 10, 0, 10]).buffer)
const { document } = parseHTML(readFileSync('src/Observer/wwwroot/index.html', 'utf8'))
const $ = (id) => document.getElementById(id)
const canvas = $('radar')
const backing = createCanvas(960, 560)
Object.defineProperties(canvas, { clientWidth: { value: 960 }, clientHeight: { value: 560 } })
canvas.getContext = () => backing.getContext('2d')
const create = document.createElement.bind(document)
document.createElement = (name) => (name === 'canvas' ? createCanvas(960, 560) : create(name))
let source
Object.assign(globalThis, {
  document,
  localStorage: { getItem: () => "ja", setItem() {} },
  Option: function (label, value) { const el = create("option"); el.value = value; el.textContent = label; return el },
  devicePixelRatio: 1,
  ResizeObserver: class {
    observe() {}
  },
  EventSource: class {
    constructor() {
      source = this
    }
  },
  fetch: async () => ({
    ok: true,
    arrayBuffer: async () => bin.buffer.slice(bin.byteOffset, bin.byteOffset + bin.byteLength),
    headers: { get: () => null },
  }),
  requestAnimationFrame: (fn) => queueMicrotask(fn),
  setInterval: () => 0,
})
const next = () => new Promise((resolve) => setImmediate(resolve))
Object.defineProperty($('kind'), 'value', { writable: true, value: '' })
await import('../src/Observer/wwwroot/app.js')
const send = (world) => source.onmessage({ data: JSON.stringify([{key:'test',pid:123,world}]) })
send(snapshot)
await next()
assert.equal($('territory').textContent, snapshot.territory)
assert.equal($('list').querySelectorAll('button').length, snapshot.nearby.length)
assert.equal($('list').querySelectorAll('b').length, 0)
assert.match($('mapnote').textContent, /歩行面/)
if (!live) {
  $('enemy-tab').onclick()
  await next()
  assert.equal($('list').children.length, 1)
  assert.match($('list').textContent, /Wolf/)
  $('filter').value = 'EventNpc'
  $('filter').oninput()
  await next()
  assert.equal($('list').children.length, 0)
  assert.equal($('enemy-count').textContent, '1')
  $('addon-tab').onclick()
  await next()
  assert.equal($('filter').value, '')
  assert.match($('list').textContent, /SelectYesno/)
  $('near-tab').onclick()
  await next()
  assert.equal($('list').children.length, 2)
}
for (const [value, title, condition] of [['en','Observer','Normal'], ['zh','监控','正常'], ['ja','観測','通常']]) {
  $('language').onchange({target:{value}})
  await next()
  assert.equal(document.title, 'XIVHeadless · ' + title)
  assert.equal($('territory').textContent, snapshot.territory)
  assert.equal($('total').textContent, '1')
  if (!live) assert.equal($('condition').textContent, condition)
}
function save(id) {
  if (!live) return
  const out = createCanvas(960, 560)
  const ctx = out.getContext('2d')
  ctx.fillStyle = '#0a1018'
  ctx.fillRect(0, 0, 960, 560)
  ctx.drawImage(backing, 0, 0)
  writeFileSync(dir + id + '.png', out.toBuffer('image/png'))
}
save('plan')
$('tilt').onclick()
await next()
save('tilt')
$('filter').value = 'xyz-none'
$('filter').oninput()
await next()
assert.equal($('list').querySelectorAll('button').length, 0)
$('hold').onclick()
await next()
send({
    ...snapshot,
    frame: snapshot.frame + 1,
    time: new Date(Date.parse(snapshot.time) + 300).toISOString(),
    territory: 'Other',
})
await next()
assert.equal($('territory').textContent, snapshot.territory)
$('live').onclick()
await next()
assert.equal($('territory').textContent, 'Other')
source.onerror()
await next()
assert.equal($('connection').textContent, '未接続')
assert.equal($('count').textContent, '0')
console.log('Canvas, DOM, filtering, history and disconnect checks passed')
