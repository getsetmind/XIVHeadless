// node --expose-gc benchmarks/Measure-History.mjs [stationary|moving|title] [sessions] [model.js]
// Synthetic JSON only. Measure the retained V8 heap and parse/update time.
// Frame generation, collection and final correctness checks are outside the timers.
import { pathToFileURL } from 'node:url'
import assert from 'node:assert/strict'
import { performance } from 'node:perf_hooks'

const [scene = 'stationary', count = '4', source = 'src/Observer/wwwroot/model.js'] = process.argv.slice(2)
const clients = Number(count)
if (!global.gc || !['stationary', 'moving', 'title'].includes(scene) ||
    !Number.isInteger(clients) || clients < 1 || clients > 16) throw new Error('See usage in Measure-History.mjs')
const { Roster } = await import(pathToFileURL(source))
const list = (n, f) => Array.from({ length: n }, (_, i) => f(i))
const point = (x, z) => ({ x, y: 0, z })
const actors = list(96, i => ({
  id: i.toString(16), name: 'Entity ' + i, kind: 'BattleNpc', rotation: i / 10,
  position: point(i / 2, 2), distance: Math.hypot(i / 2, 2), targetable: true,
  hp: 1000, maxHp: 1000, hostile: i % 3 === 1, level: 50, inCombat: false, targetingMe: false,
}))
const addons = list(64, i => ({ name: 'Addon' + i, id: i, x: i * 3, y: i, width: 270, height: 200, values: 2 }))
const quests = list(12, i => ({ id: i, name: 'Quest ' + i, step: 1 }))

function packet(frame) {
  const x = scene === 'moving' ? -frame * 0.05 : 0
  const nearby = actors.map((a, i) => ({
    ...a, distance: Math.hypot(a.position.x - x, 2),
    hp: i % 12 === 0 ? 1000 - frame % 500 : 1000,
  }))
  const data = {
    time: new Date(1700000000000 + frame * 200).toISOString(), frame, version: 1,
    party: [], conditions: [], missing: [], graphics: { state: 'idle3d', disabled3D: true, ownsFlag: true,
      draw: { backend: 'warp', active: false, presents: frame * 3, skippedDraws: frame * 250 } },
  }
  return JSON.stringify(list(clients, i => ({
    key: i + '-test', pid: i + 1,
    world: scene === 'title'
      ? { ...data, pid: i + 1, phase: 'title', territoryId: 0, nearby: [], dialogs: [{ addon: '_TitleMenu', text: [] }] }
      : { ...data, pid: i + 1, phase: 'world', territoryId: 1, territory: 'Test', dialogs: [],
          player: { name: 'Sample ' + i, hp: 999, maxHp: 1000, position: point(x, 0) }, nearby, addons,
          context: { freeSlots: 12, quests, fates: [], missing: [] } },
  })))
}

function replay(n) {
  let ms = 0
  const roster = new Roster()
  for (let i = 0; i < n; ++i) {
    const json = packet(i)
    const start = performance.now()
    roster.update(JSON.parse(json))
    ms += performance.now() - start
  }
  return { roster, ms }
}
function heap() {
  global.gc()
  global.gc()
  return process.memoryUsage().heapUsed
}

replay(40)
const start = heap()
const { roster, ms } = replay(600)
const retained = heap() - start
assert.equal(roster.sessions.size, clients)
for (const row of roster.sessions.values()) assert.equal(row.timeline.frames.length, 600)
for (const i of [0, 1, 300, 599]) {
  for (const p of JSON.parse(packet(i))) assert.deepEqual(roster.sessions.get(p.key).timeline.frames[i].s, p.world)
}
console.log(JSON.stringify({ node: process.version, scene, clients, framesEach: 600,
  retainedMiB: +(retained / 2 ** 20).toFixed(2), parseAndUpdateMsPerBatch: +(ms / 600).toFixed(3) }))
