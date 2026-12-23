// Run from web after a Release build. Use --legacy with the baseline server.
import { request } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { get } from 'node:http'
import { brotliDecompressSync } from 'node:zlib'
import assert from 'node:assert/strict'
import { resolve } from 'node:path'
import startServer from './start-server.mjs'
import { mergeView } from '../src/live-view.ts'

const baseURL = 'http://127.0.0.1:5098'
const root = '/api/v1/worlds/world-2000'
const legacy = process.argv.includes('--legacy')

async function once(i) {
  const storageState = resolve('../.local/traffic-' + randomUUID() + '.json')
  const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
  let admin
  try {
    admin = await request.newContext({ baseURL, storageState, timeout: 90000 })
    const { csrfToken } = await (await admin.get('/api/v1/session')).json()
    const out = { i, legacy, cmd: [], calls: [] }
    async function command(kind) {
      const start = performance.now()
      const response = await admin.post(root + '/commands', {
        headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
      })
      assert(response.ok(), kind + ': ' + response.status())
      out.cmd.push([kind, Math.round(performance.now() - start)])
    }

    // Read the encoded body before decompression, excluding HTTP headers.
    async function load(label, path, prev) {
      const suffix = prev?.token ? '&' + (prev.path === path ? 'since' : 'fromView') + '=' + prev.token : ''
      const headers = { 'Accept-Encoding': 'br', 'X-Country-Fields': '1' }
      if (!legacy) {
        headers['X-Marker-Spans'] = '1'
        headers['X-Journey-Fields'] = '1'
        headers['X-Nested-Fields'] = '1'
      }
      if (!legacy && prev?.etag) headers['If-None-Match'] = prev.etag
      const start = performance.now()
      const { raw, code, h } = await new Promise((ok, fail) => {
        const req = get(baseURL + root + path + suffix, { headers }, response => {
          const chunks = []
          response.on('data', chunk => chunks.push(chunk))
          response.on('error', fail)
          response.on('end', () => ok({ raw: Buffer.concat(chunks), code: response.statusCode, h: response.headers }))
        })
        req.on('error', fail)
        req.setTimeout(30000, () => req.destroy(new Error('Timeout: ' + label)))
      })
      const ms = +(performance.now() - start).toFixed(2)
      assert([200, 304].includes(code), label + ': ' + code)
      const data = code === 304 ? null : JSON.parse(h['content-encoding'] === 'br' ? brotliDecompressSync(raw) : raw)
      if (data?.patch) assert.equal(data.patch, prev.token)
      const world = data?.patch ? mergeView(prev.world, data) : data ?? prev.world
      out.calls.push([label, data?.patch ? 'patch' : code, raw.length, ms, h['x-view-full']])
      return { path, code, world, etag: h.etag, token: h['x-view'] }
    }

    if (!(await (await admin.get(root + '/clock')).json()).paused) await command('pause')
    const overview = '?layers=16&overview=true'
    const cz = overview + '&territory=CZE'
    const food = '?layers=17&overview=true&territory=CZE' + (legacy ? '' : '&localFood=true')
    const zoom = '?layers=16'
    const start = await load('initial', overview)
    assert.equal(start.world.date, '2000-01-01')
    await command('month')
    const first = await load('overview-Feb', overview, start)
    const detail = await load('cze', cz, first)
    await load('deu', overview + '&territory=DEU', detail)
    await load('back', cz, detail)
    if (legacy) await load('rankings', '/rankings')
    else await load('pulse', '/pulse?territory=CZE')
    await load('atlas', '/atlas')
    const profilePath = '/profile?territory=CZE'
    let profile = await load('profile', profilePath)
    let panel = await load('food-open', food, detail)
    const selected = new Set(detail.world.countries.find(c => c.id === 'CZE').regions.map(r => r.id))
    assert(panel.world.foodMarket.routes.length > 0)
    if (!legacy) assert(panel.world.foodMarket.routes.every(r => selected.has(r.from.id) || selected.has(r.to.id)))
    let map = await load('zoom', zoom)
    let transport = await load('transport', '?layers=24&overview=true')
    for (let day = 2; day <= 6; day++) {
      await command('step')
      map = await load('day' + day, zoom, map)
      const full = await load('verify' + day, zoom)
      assert.deepEqual(map.world.militaryMarkers, full.world.militaryMarkers)
      const next = await load('profile', profilePath, profile)
      if (!legacy) assert.equal(next.code, 304)
      assert.deepEqual(next.world, profile.world)
      profile = next
      transport = await load('transport' + day, transport.path, transport)
      if (day === 6) panel = await load('food-refresh', food, panel)
    }
    await command('month')
    const march = await load('food-close', food, panel)
    out.end = march.world.date
    assert.equal(out.end, '2000-03-01')
    out.bytes = out.calls.reduce((sum, [name, , bytes]) => name.startsWith('verify') ? sum : sum + bytes, 0)
    const stat = await (await admin.get('/api/v1/admin/performance')).json()
    out.server = {
      rss: stat.residentBytes, patches: stat.patches, full: stat.full, unchanged: stat.unchanged, failures: stat.failures,
      times: stat.timings.filter(x => ['projection', 'patch', 'command', 'simulation'].includes(x.name)),
    }
    // Keep these standalone terminal samples out of the mixed workload totals.
    const local = '?layers=8&territory=CZE'
    await load('transport-all', local)
    if (!legacy) {
      await load('transport-cze', local + '&localTransport=true')
      await load('transport-site', local + '&localTransport=true&site=airport-prague-ruzyne')
    }
    console.log(JSON.stringify(out))
  } finally {
    await admin?.dispose()
    await stop()
  }
}
for (let i = 1; i <= Number(process.env.RUNS ?? 3); i++) await once(i)
