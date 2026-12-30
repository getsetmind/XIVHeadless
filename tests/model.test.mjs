import { readFileSync } from 'node:fs'
import { messages, languageFor, setLanguage, t } from '../src/Observer/wwwroot/i18n.js'
import test from 'node:test'
import assert from 'node:assert/strict'
import {
  isEnemy,
  battleDetails,
  attention,
  nearbyItems,
  relativeHeight,
  visibleAddons,
  Roster,
  displayMode,
  camera,
  Timeline,
  decode,
  diff,
  renderLabel,
  phaseLabel,
} from '../src/Observer/wwwroot/model.js'
test('does not confuse title cinematics or an unknown lobby with a playable world', () => {
  const menu = { phase: 'title', lobbyScreen: 'title' }
  const movie = { phase: 'title', lobbyScreen: 'title-movie' }
  assert.equal(phaseLabel(movie), 'オープニング再生中')
  assert.equal(phaseLabel({ phase: 'title' }), 'ワールドに入る前')
  assert.deepEqual(diff(movie, menu), ['タイトル画面'])
  assert.equal(phaseLabel({ phase: 'title', lobbyScreen: 'login-wait' }), 'ログイン待ち')
})
test('distinguishes requested, active and unverified devices', () => {
  assert.equal(renderLabel({ state: 'pending', ownsFlag: true }), '描画を停止中…')
  assert.equal(renderLabel({ nullRequested: true, activeAdapter: '1002:150e' }), 'NULL 未確認 · 1002:150e')
  assert.equal(renderLabel({ nullRequested: true, nullVerified: true }), 'NULL 確認済み')
  assert.equal(renderLabel({ ownsFlag: true, remainingMs: 1001 }), '3D 停止中　2 秒')
  assert.equal(
    renderLabel({ draw: { backend: 'warp', active: true }, remainingMs: 2500 }),
    'WARP 描画停止中　3 秒',
  )
  const a = world(1),
    b = world(2)
  b.graphics.draw = { backend: 'hardware', active: true }
  assert.deepEqual(diff(a, b), ['描画命令の省略を開始'])
})
const point = (x = 0, y = 0, z = 0) => ({ x, y, z })
const world = (frame, area = 1) => ({
  time: new Date(frame * 100).toISOString(),
  phase: 'world',
  territoryId: area,
  frame,
  territory: 'City',
  player: { position: point(frame, 0, 0) },
  conditions: [],
  graphics: { disabled3D: false },
  dialogs: [],
})
test('draw rates use the selected second and reject transitions, resets and stale reports', () => {
  const log = new Timeline()
  const send = (n, value, active = true) => {
    const s = world(n)
    s.graphics.draw = {
      backend: 'hardware',
      active,
      presents: value,
      forwardedDraws: 0,
      skippedDraws: value * 2,
      skippedDispatches: 4,
      skippedClears: value,
    }
    log.push(s)
  }
  send(1, 10)
  send(6, 15)
  assert.equal(log.drawRates(), null)
  send(11, 20)
  assert.equal(log.drawRates().forwardedDraws, 0)
  assert.equal(log.drawRates().skippedDraws, 20)
  send(21, 20)
  assert.equal(log.drawRates(), null)
  send(31, 1)
  assert.equal(log.drawRates(), null)
  send(41, 10, false)
  assert.equal(log.drawRates(), null)
  log.seek(2)
  assert.equal(log.drawRates().presents, 10)
})
test('map projection respects world axes and zoom', () => {
  const cam = camera(point(), 800, 600, 30, 0, 0)
  assert.deepEqual(cam.at(point()), [400, 300])
  assert.deepEqual(cam.at(point(1, 50, -1)), [410, 290])
  assert.equal(camera(point(), 800, 600, 15, 0, 0).scale, cam.scale * 2)
  const tilted = camera(point(5, 1), 800, 600, 30, 0, 1)
  assert.ok(tilted.at(point(5, 2))[1] < 300)
})
test('history caps memory and breaks the trail across area, reload or outage', () => {
  const log = new Timeline()
  for (let i = 0; i < 800; i++) log.push(world(i))
  assert.equal(log.frames.length, 600)
  log.seek(590)
  const frozen = log.current
  log.push(world(800))
  assert.equal(log.current, frozen)
  log.focus = null
  log.push(world(801, 2))
  assert.equal(log.trail().length, 1)
  log.push(world(900, 2))
  assert.equal(log.trail().length, 1)
  log.push(world(901, 2))
  assert.equal(log.trail().length, 2)
  log.push(world(901, 2))
  assert.equal(log.trail().length, 2)
  log.push(world(1, 2))
  assert.equal(log.trail().length, 1)
})
test('history reuses identical rows and preserves every change without changing earlier frames', () => {
  const log = new Timeline()
  const a = {
    ...world(10), nearby: [{ id: 1, position: point(), hp: 100 }, { id: 2, hostile: true }],
    addons: [{ name: 'List', id: 80, x: 35 }], context: { quests: [{ id: 2, step: 3 }] },
  }
  const b = { ...structuredClone(a), ...world(11) }
  const c = { ...structuredClone(a), ...world(12) }
  delete c.nearby[1].hostile
  c.addons[0].x++
  c.context.quests[0].step++
  log.push(a)
  log.push(b)
  log.push(c)
  const [start, middle, end] = log.frames.map(f => f.s)
  assert.equal(start.nearby, middle.nearby)
  assert.equal(start.addons, middle.addons)
  assert.equal(start.context, middle.context)
  assert.equal(start.nearby[0], end.nearby[0])
  assert.notEqual(start.nearby[1], end.nearby[1])
  assert.deepEqual(end, c)
  assert.equal(start.nearby[1].hostile, true)
  assert.equal(start.addons[0].x, 35)
  assert.equal(start.context.quests[0].step, 3)
  const d = { ...structuredClone(c), ...world(13) }
  d.nearby[0].position.z += 0.0001
  d.nearby[1].hostile = false
  log.push(d)
  assert.deepEqual(log.current.s, d)
  assert.equal(end.nearby[0].position.z, 0)
  const moving = { ...structuredClone(d), ...world(14) }
  moving.nearby[0].distance = 11.7
  const prior = log.current.s
  log.push(moving)
  assert.equal(log.current.s.nearby[0].position, prior.nearby[0].position)
  assert.equal(log.current.s.nearby[0].distance, 11.7)
  assert.equal(prior.nearby[0].distance, undefined)
  const e = { ...structuredClone(d), ...world(15, 2) }
  log.push(e)
  assert.equal(log.current.s.nearby, e.nearby)
})

test('event detection includes render, cast, dialogue, target and route', () => {
  const a = world(1),
    b = world(2)
  b.graphics.disabled3D = true
  b.player.cast = { actionId: 8 }
  b.dialogs = [{ addon: 'Talk' }]
  b.target = { id: 'npc', name: 'hello' }
  b.navigation = { busy: true }
  assert.equal(diff(a, b).length, 5)
  assert.deepEqual(diff(b, b), [])
})
test('surface decoding bounds-checks polygons', () => {
  assert.throws(() => decode(new Float32Array([5, 1]).buffer))
  assert.throws(() => decode(new Float32Array([0]).buffer))
  assert.throws(() => decode(new Float32Array([-1]).buffer))
  const mesh = decode(new Float32Array([3, 0, 1, 1, 2, 1, 3, 4, 1, 5]).buffer)
  assert.equal(mesh[0].y, 1)
  assert.equal(mesh[0].vertices.length, 9)
})
test('session history stays with the process and character, never silently switches', () => {
  const r = new Roster()
  const packet = (key, name, pid) => ({
    key,
    pid,
    world: { pid, phase: 'title', time: new Date().toISOString(), frame: 1, player: { name } },
  })
  const a = packet('1-a', 'Alpha', 1),
    b = packet('2-b', 'Beta', 2)
  r.update([a, b])
  const first = r.active.timeline
  first.seek(0)
  r.selected = b.key
  assert.equal(r.active.timeline.focus, null)
  r.update([b, a])
  r.selected = a.key
  assert.equal(r.active.timeline, first)
  r.update([packet('1-a', 'Gamma', 1), b])
  assert.notEqual(r.active.timeline, first)
  r.update([packet('1-c', 'Alpha', 1), b])
  assert.equal(r.active, undefined)
  assert.equal(r.sessions.size, 2)
  assert.equal(displayMode({ windowless: true }, { forwardedDraws: 0, skippedDraws: 300 }), 'ヘッドレス')
})
test('only BattleNpc with an explicit hostile flag counts as an enemy', () => {
  const enemy = {
    kind: 'BattleNpc',
    hostile: true,
    name: 'Wolf',
    position: point(0, 6, 0),
    hp: 21,
    maxHp: 100,
    level: 5,
    inCombat: true,
    targetingMe: true,
    cast: { elapsed: 2, total: 3.5 },
  }
  const nearby = [
    enemy,
    { ...enemy, hostile: false },
    { ...enemy, hostile: undefined },
    { ...enemy, kind: 'EventNpc' },
  ]
  assert.deepEqual(nearby.filter(isEnemy), [enemy])
  assert.equal(nearbyItems(nearby, '  '), nearby)
  assert.equal(nearbyItems(nearby, '戦闘', 'BattleNpc').length, 3)
  assert.equal(nearbyItems(nearby, 'wolf', 'EventNpc').length, 1)
  assert.match(battleDetails(enemy), /HP 21%.*自分を対象.*1.5秒/)
  assert.equal(relativeHeight({ position: point() }, enemy), '6.0 y 上')
})
test('search addon metadata by name or exact ID and avoid false alerts for shops', () => {
  const s = {
    addons: [
      { name: 'SelectYesno', id: 13 },
      { name: 'Shop', id: 3 },
    ],
    dialogs: [{ addon: 'Shop' }],
  }
  assert.equal(attention(s), '')
  assert.equal(visibleAddons(s.addons, ''), s.addons)
  assert.equal(visibleAddons(s.addons, 'YES')[0].id, 13)
  assert.equal(visibleAddons(s.addons, '3').length, 1)
  s.dialogs.push({ addon: 'SelectYesno' })
  assert.equal(attention(s), '確認待ち')
  assert.equal(attention({ player: { hp: 29, maxHp: 100 } }), 'HP低下')
  assert.equal(attention({ player: { hp: 30, maxHp: 100 } }), '')
})
test('replaying a cross-character event selects the right frame and rejects a replaced session', () => {
  const r = new Roster()
  const a = { key: 'a', pid: 1, world: world(1) },
    b = { key: 'b', pid: 2, world: world(2) }
  r.update([a, b])
  const newest = r.events(true)[0]
  assert.equal(r.events(false).length, 1)
  assert.equal(r.revisit(newest), true)
  assert.equal(r.active.pid, 2)
  assert.equal(r.active.timeline.focus.s.frame, 2)
  r.update([a])
  assert.equal(r.revisit(newest), false)
})
test('distinguishes a confirmed 90002 from other lobby dialogs and a lost observer', () => {
  const normal = { ...world(1), phase: 'title', dialogs: [{ addon: 'Dialogue', text: [] }] }
  const lost = { ...normal, dialogs: [{ addon: 'Dialogue', text: ['90002'] }] }
  assert.equal(attention(normal), '')
  assert.equal(attention(null), '')
  assert.equal(attention(lost), 'サーバー切断（90002）')
  assert.deepEqual(diff(normal, lost), ['サーバー切断（90002）'])
  assert.deepEqual(diff(lost, lost), [])
  assert.equal(attention({ ...lost, phase: 'world' }), '')
})
test('reports automatic 3D pause only while the windowless session owns the flag', () => {
  const g = { windowless: true, disabled3D: true, ownsFlag: true, state: 'idle3d' }
  assert.equal(displayMode(g, null), 'ヘッドレス・3D休止中')
  assert.equal(displayMode({ ...g, ownsFlag: false }, null), 'ウィンドウなし')
  assert.equal(displayMode({ ...g, disabled3D: false }, { forwardedDraws: 12, skippedDraws: 48 }), '間引き描画')
})

test('all observer labels have matching placeholders and localized strings', () => {
  for (const [key, values] of Object.entries(messages)) {
    assert.equal(values.length, 3, key)
    const slots = (s) => s.match(/\{\d+\}/g)?.sort() ?? []
    for (const text of values) {
      assert.ok(text.trim(), key)
      assert.deepEqual(slots(text), slots(values[0]), key)
    }
  }
  for (const file of ['index.html', 'app.js', 'model.js', 'radar.js']) {
    const contents = readFileSync(new URL('../src/Observer/wwwroot/' + file, import.meta.url), 'utf8')
    for (const [, id] of contents.matchAll(/(?:data-(?:i18n|label)="|\bt\(')(\w+)/g))
      assert.ok(Object.hasOwn(messages, id), file + ' ' + id)
  }
})
test('switches languages without changing game data or the selected frame', () => {
  assert.equal(languageFor('zh-CN'), 'zh')
  assert.equal(languageFor('fr'), 'en')
  const history = new Timeline()
  const snapshot = { frame: 1, phase: 'world', time: new Date().toISOString(), territory: 'Shroud' }
  history.push(snapshot)
  try {
    for (const [tag, text] of [['en-US', 'Connected to Shroud'], ['zh-Hans', '已连接至 Shroud'], ['ja-JP', 'Shroud に接続']]) {
      setLanguage(tag)
      history.translateEvents()
      assert.equal(history.events[0].text, text)
      assert.equal(history.current.s, snapshot)
      assert.equal(t('connectedTo', snapshot.territory), text)
    }
  } finally { setLanguage('ja') }
})
