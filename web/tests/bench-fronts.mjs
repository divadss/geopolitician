// Run from web after a Release build. The fixture owns its world and clock.
import assert from 'node:assert/strict'
import { randomUUID } from 'node:crypto'
import { Agent, get } from 'node:http'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { gunzipSync } from 'node:zlib'
import { request } from '@playwright/test'
import { overlaps, placeCounters } from '../src/front-layout.ts'
import startServer from './start-server.mjs'

function percentile(values, fraction) {
  const sorted = values.toSorted((a, b) => a - b)
  const index = Math.ceil(sorted.length * fraction) - 1
  if (fraction === .5 && sorted.length % 2 === 0) return (sorted[index] + sorted[index + 1]) / 2
  return sorted[index]
}

// Keep the placement benchmark independent of Chromium, GPU speed and
// tile loading. Deliberately concentrate opposing forces in a small area.
function layout(width, height, size) {
  const items = Array.from({ length: size }, (_, i) => ({
    id: String(i), battle: 'test', side: i % 2 ? 'left' : 'right', normal: { x: i % 2 ? -1 : 1, y: .3 },
    x: width / 2 + Math.sin(i) * 28, y: height / 2 + Math.sin(i / 6) * 120,
  }))
  const blocked = [{ x: width / 2, y: 80, width, height: 160 }, { x: width / 2, y: height - 55, width, height: 110 }]
  const place = () => placeCounters(items, width, height, blocked)
  const boxes = place()
  assert.deepEqual(boxes.flatMap(box => box.members).sort((a, b) => Number(a.id) - Number(b.id)), items)
  for (const box of boxes) {
    assert(box.members.every(item => item.side === box.members[0].side))
    for (const b of [...boxes, ...blocked]) if (box !== b) assert(!overlaps(box, b))
  }
  const samples = []
  const repetitions = Math.max(4, Math.floor(2400 / size))
  for (let i = 0; i < 11; i++) {
    const start = performance.now()
    let total = 0
    for (let n = 0; n < repetitions; n++) total += place().length
    const elapsed = (performance.now() - start) / repetitions
    assert.equal(total, boxes.length * repetitions)
    if (i >= 4) samples.push(elapsed)
  }
  console.log(JSON.stringify({ width, height, size, counters: boxes.length, medianMs: +percentile(samples, .5).toFixed(3) }))
}

for (const [width, height] of [[320, 640], [1440, 900]])
  for (const size of [12, 60, 200, 600]) layout(width, height, size)
if (process.argv.includes('--layout-only')) process.exit(0)

const baseURL = 'http://127.0.0.1:5097'
const storageState = join(tmpdir(), 'front-observers-' + randomUUID() + '.json')
const world = '/api/v1/worlds/world-2000'
const count = 20
const agent = new Agent({ keepAlive: true, maxSockets: count })
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
let admin

function read(branch, date, regions) {
  const url = new URL(world + '/front-deployments', baseURL)
  url.search = new URLSearchParams({ branch, date, regions })
  return new Promise((resolve, reject) => {
    const start = performance.now()
    const req = get(url, { agent, headers: { 'Accept-Encoding': 'gzip' } }, res => {
      const chunks = []
      res.on('data', chunk => chunks.push(chunk))
      res.on('error', reject)
      res.on('end', () => {
        if (res.statusCode !== 200) return reject(new Error('Deployment HTTP ' + res.statusCode))
        resolve({ ms: performance.now() - start, bytes: Buffer.concat(chunks), encoding: res.headers['content-encoding'] })
      })
    })
    req.setTimeout(30000, () => req.destroy(new Error('Timed out waiting for a front')))
    req.on('error', reject)
  })
}

try {
  admin = await request.newContext({ baseURL, storageState, timeout: 90000 })
  const { csrfToken } = await (await admin.get('/api/v1/session')).json()
  const step = await admin.post(world + '/commands', { data: { kind: 'month', id: randomUUID() }, headers: { 'X-WorldSim-CSRF': csrfToken } })
  assert(step.ok())
  const { date: today, branchId, battleMarkers } = await (await admin.get(world)).json()
  assert.equal(today, '2000-02-01')
  const fronts = battleMarkers.filter(m => m.battles.some(b => b.line?.hasPositions)).map(m => m.territory.id).sort()
  assert(fronts.length > 1)
  const date = days => new Date(Date.parse(today) - days * 86400000).toISOString().slice(0, 10)
  async function wave(day, region) {
    const results = await Promise.all(Array.from({ length: count }, (_, i) => read(branchId, day, region(i))))
    // Validate outside the measured wave. Compare payloads from independent
    // sockets and check the reported totals for every side of every front.
    const seen = new Map()
    for (const [i, response] of results.entries()) {
      const key = region(i)
      const json = response.encoding === 'gzip' ? gunzipSync(response.bytes) : response.bytes
      if (seen.has(key)) assert(json.equals(seen.get(key)))
      else {
        seen.set(key, json)
        const rows = JSON.parse(json)
        assert(rows.length)
        for (const row of rows) {
          assert.equal(row.on, day)
          for (const [side, field] of [['left', 'engagedA'], ['right', 'engagedB']]) {
            const lanes = row.sectors.map(() => 0)
            for (const { position: p } of row[side].units) {
              for (const [j, amount] of p.strength.entries()) lanes[p.first + j] += amount
            }
            assert.deepEqual(lanes, row.sectors.map(s => s[field] ?? 0))
          }
        }
      }
    }
    return { p95: percentile(results.map(r => r.ms), .95), bytes: results.reduce((sum, r) => sum + r.bytes.length, 0) }
  }
  const same = () => fronts[0]
  const different = i => fronts[i % fronts.length]
  await wave(today, same)
  await wave(date(1), different)
  for (const [label, region, offset] of [['live', same, 0], ['archive', same, 1], ['parallel', different, 14]]) {
    const waves = []
    for (let i = 0; i < 12; i++) waves.push(await wave(date(offset ? offset + i + 1 : 0), region))
    console.log(JSON.stringify({ label, observers: count, waves: waves.length,
      medianP95Ms: +percentile(waves.map(w => w.p95), .5).toFixed(2),
      bytes: waves.reduce((sum, w) => sum + w.bytes, 0) }))
  }
} finally {
  agent.destroy()
  await admin?.dispose()
  await stop()
}
