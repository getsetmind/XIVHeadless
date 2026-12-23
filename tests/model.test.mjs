import test from 'node:test'
import assert from 'node:assert/strict'
import { camera, Timeline, decode, diff, renderLabel, phaseLabel } from '../src/Observer/wwwroot/model.js'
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
