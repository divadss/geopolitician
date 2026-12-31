import { selectCountryOverview } from './territory-fixture.mjs'
import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { dateFormat, fiscalPercent, language, numberFormat } from '../src/format.ts'
import { groupName } from '../src/communities.ts'
import { RouteSource } from '../src/map-routes.ts'
import { ScreenIndex } from '../src/screen-index.ts'
import { mergeView, readView } from '../src/live-view.ts'
import { metrics, nationalMetric } from '../src/map-metrics.ts'
import { useBasemapOnly } from './map-fixture.mjs'

const path = '/api/v1/worlds/world-2000'

test('shares formatters across panels and updates existing callbacks on language changes', () => {
  const number = numberFormat({ maximumFractionDigits: 2, style: 'percent' })
  const day = dateFormat({ month: 'long', timeZone: 'UTC' }).format
  expect(number).toBe(numberFormat({ style: 'percent', maximumFractionDigits: 2 }))
  const initial = language.value
  try {
    language.value = 'en'
    expect(day(0)).toBe('January')
    expect(groupName('francouzština')).toBe('French')
    expect(number.format(0.125)).toBe('12.5%')
    expect(fiscalPercent(-.000234)).toBe('-0.02%')
    expect(fiscalPercent(.000013)).toBe('0.001%')
    expect(fiscalPercent(-1e-14)).toBe('0%')
    language.value = 'cs'
    expect(day(0)).toBe('leden')
    expect(groupName('francouzština')).toBe('francouzština')
    expect(fiscalPercent(-.000234)).toMatch(/^-0,02\s%$/)
    expect(fiscalPercent(.042)).toMatch(/^4,2\s%$/)
    expect(number.format(0.125)).toMatch(/^12,5\s%$/)
  } finally { language.value = initial }
})

test('switches indicators without reloading borders or changing the basemap', async ({ page }) => {
  test.setTimeout(60_000)
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ reduced: true, tourDone: true }))
    const send = Worker.prototype.postMessage
    window.countryTiles = 0
    Worker.prototype.postMessage = function (message, ...options) {
      if (['LT', 'RT'].includes(message?.type) && message.data?.source === 'countries') window.countryTiles++
      return send.call(this, message, ...options)
    }
  })
  const relief = []
  page.on('request', request => {
    if (new URL(request.url()).pathname === '/maps/relief.jpg') relief.push(request.url())
  })
  await page.goto('/')
  await expect(page.locator('.national-summary').first()).toBeAttached()
  await expect.poll(() => page.evaluate(() => window.countryTiles)).toBeGreaterThan(0)
  const initial = await page.evaluate(() => window.countryTiles)
  for (const indicator of ['density', 'gdp', 'industryTechnology', 'none']) {
    await page.getByLabel('Map indicator', { exact: true }).selectOption(indicator)
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))))
  }
  await expect(page.getByRole('button', { name: 'Political', exact: true })).toHaveAttribute('aria-pressed', 'true')
  for (const id of ['CZE', 'USA', 'CHN']) {
    await selectCountryOverview(page, id)
    await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))))
  }
  expect(relief).toEqual([])
  expect(await page.evaluate(() => window.countryTiles)).toBe(initial)
})

test('shares detailed geography while panning and keeps regions selectable', async ({ page }) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ reduced: true, tourDone: true }))
    const send = Worker.prototype.postMessage
    window.detailSources = []
    Worker.prototype.postMessage = function (message, ...options) {
      if (['LT', 'RT'].includes(message?.type) && message.data?.zoom >= 8) {
        window.detailSources.push(message.data.source)
      }
      return send.call(this, message, ...options)
    }
  })
  await page.goto('/')
  const menu = page.locator('summary').filter({ hasText: 'Map layers' })
  await menu.click()
  await page.getByRole('checkbox', { name: 'Political names' }).uncheck()
  // Port approaches have their own river geometry. Isolate the shared political layer.
  await page.getByRole('checkbox', { name: 'Rivers', exact: true }).uncheck()
  const infrastructure = page.getByRole('checkbox', { name: 'Infrastructure', exact: true })
  await infrastructure.check()
  await page.getByRole('combobox', { name: 'Find infrastructure' }).selectOption('airport-prague-ruzyne')
  await expect(page.locator('.infrastructure-marker').first()).toBeVisible()
  await infrastructure.uncheck()
  await page.getByRole('button', { name: 'Close details' }).click()
  await menu.click()
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  // At zoom 8 central Prague is 63 px east and 12 px south of the airport.
  const x = bounds.x + bounds.width / 2 + 63
  const y = bounds.y + bounds.height / 2 + 12
  await expect.poll(async () => {
    await page.mouse.click(x, y)
    return page.getByRole('heading', { name: 'Prague', exact: true }).isVisible()
  }).toBe(true)
  await page.getByRole('button', { name: 'Close details' }).click()
  await page.evaluate(() => { window.detailSources.length = 0 })
  await page.mouse.move(x + 220, y)
  await page.mouse.down()
  await page.mouse.move(x - 360, y, { steps: 10 })
  await page.mouse.up()
  await expect.poll(() => page.evaluate(() => window.detailSources.length)).toBeGreaterThan(0)
  await expect(page.locator('.map-canvas')).not.toHaveClass(/moving/)
  expect(await page.evaluate(() => [...new Set(window.detailSources)])).toEqual(['countries'])
})

test('daily patches reproduce the whole view and do not cross layer or territory boundaries', async ({ request }) => {
  test.setTimeout(120000)
  const { csrfToken } = await (await request.get('/api/v1/session')).json()
  async function command(kind) {
    const response = await request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
    })
    expect(response.ok()).toBe(true)
  }
  if (!(await (await request.get(path + '/clock')).json()).paused) await command('pause')
  const url = path + '?layers=16'
  const { date } = await (await request.get(url)).json()
  if (date.startsWith('2000-01-') || Number(date.slice(-2)) >= 28) await command('month')
  const start = await request.get(url)
  const token = start.headers()['x-view']
  const basis = await start.json()
  expect(token).toBeTruthy()
  for (const encoding of ['gzip', 'br', 'identity', 'gzip']) {
    const variant = await request.get(url, { headers: { 'Accept-Encoding': encoding } })
    expect(variant.headers()['x-view']).toBe(token)
    expect(variant.headers()['content-encoding'] ?? 'identity').toBe(encoding)
    expect((await variant.body()).equals(await start.body())).toBe(true)
  }
  expect(basis.countries.length).toBeGreaterThan(190)
  expect(basis.foodMarket).toBeNull()
  expect(basis.civilTransport).toBeNull()
  expect(basis.passengerRoutes).toEqual([])
  expect(basis.healthcareRoutes).toEqual([])
  expect(basis.militaryMarkers.length).toBeGreaterThan(0)
  const conditional = url + '&since=' + token
  expect((await request.get(conditional)).status()).toBe(304)
  expect((await request.get(url + '&since=' + randomUUID())).headers()['x-view-full']).toBe('missing')
  await command('step')
  // Request the unselected overview before the zoomed view can populate its
  // detailed force cache. Check the anchor, ordering and total for every badge.
  const overview = await (await request.get(url + '&overview=true')).json()
  const reply = await request.get(conditional)
  const patch = await reply.json()
  expect(patch.patch).toBe(token)
  const full = await request.get(url)
  expect((await reply.body()).length).toBeLessThan((await full.body()).length)
  const restored = mergeView(basis, patch)
  expect(restored).toEqual(await full.json())
  const summaries = new Map()
  for (const marker of restored.militaryMarkers
    .filter(m => !m.national && !m.approximateSite && m.personnel > 0)
    .sort((a, b) => b.personnel - a.personnel)) {
    const current = summaries.get(marker.countryId)
    if (current) current.personnel += marker.personnel
    else summaries.set(marker.countryId, { ...marker, service: 'Summary' })
  }
  expect(overview).toEqual({ ...restored, militaryMarkers: [...summaries.values()] })
  const compact = await request.get(conditional, { headers: { 'X-Country-Fields': '1' } })
  expect(mergeView(basis, await compact.json())).toEqual(restored)
  const spans = await request.get(conditional, { headers: { 'X-Country-Fields': '1', 'X-Marker-Spans': '1' } })
  expect(mergeView(basis, await spans.json())).toEqual(restored)
  const regionUrl = path + '?layers=0&metric=gdp&territory=CZE'
  const region = await request.get(regionUrl)
  await command('step')
  const change = await request.get(regionUrl + '&since=' + region.headers()['x-view'])
  const delta = await change.json()
  expect(delta.patch).toBe(region.headers()['x-view'])
  expect(mergeView(await region.json(), delta)).toEqual(await (await request.get(regionUrl)).json())
  for (const alternate of [conditional + '&territory=CZE', conditional + '&metric=gdp', path + '?layers=0&since=' + token]) {
    const response = await request.get(alternate)
    const data = await response.json()
    expect(data.patch).toBeUndefined()
    if (alternate.includes('layers=0')) expect(data.militaryMarkers).toEqual([])
  }
  expect(basis.freight).toBeUndefined()
  const freight = await (await request.get(path + '?layers=32')).json()
  expect(freight.civilTransport).toBeNull()
  expect(freight.freight.lanes.length).toBeGreaterThan(0)
  expect(freight.freight.lanes.length).toBeLessThanOrEqual(freight.freight.totals.length * 36)
  expect(freight.freight.reserves.length).toBeGreaterThan(190)
  expect((await request.get(path + '?layers=64')).status()).toBe(400)
})

test('journey deltas handle arrivals, departures, reordered units and corrupt references', () => {
  const first = { id: 'a', path: ['a','b'], legProgress: 0 }
  const second = { id: 'b', path: ['d','e'], legProgress: 0 }
  const third = { id: 'c', path: ['c','a'], legProgress: 0 }
  const base = { journeys: [first, second] }
  const apply = order => mergeView(base, { changes: {}, rows: { journeys: {
    length: 2, order, tail: 0, items: { 1: third }, fields: { 0: { set: { legProgress: .75 } } },
  } } }).journeys
  const next = apply([1, -1])
  expect(next).toEqual([{ ...second, legProgress: .75 }, third])
  expect(next[0].path).toBe(second.path)
  expect(second.legProgress).toBe(0)
  for (const order of [[4,-1],[-1,-1],[0]]) expect(() => apply(order)).toThrow()
})

test('only changed segments reach MapLibre and parallel links keep separate IDs', () => {
  const changes = []
  const source = { updateData: diff => changes.push(diff) }
  const layer = new RouteSource()
  const a = { longitude: 178, latitude: 10 }
  const b = { longitude: -178, latitude: 20 }
  const draw = (progress, usage) => {
    layer.put('power', a, b, { usage })
    layer.put('power', a, b, { usage: 1 })
    layer.put('unit', a, { longitude: 178 + progress, latitude: 10 }, { completed: true })
    layer.publish(source)
  }
  draw(.1, .6)
  expect(new Set(changes[0].add.map(f => f.id)).size).toBe(3)
  expect(changes[0].add[0].geometry.coordinates).toEqual([[[178,10],[180,15]],[[-180,15],[-178,20]]])
  draw(.1, .6)
  expect(changes).toHaveLength(1)
  draw(.2, .6)
  expect(changes[1].update).toHaveLength(1)
  expect(changes[1].update[0].id).toBe(changes[0].add[2].id)
  expect(changes[1].update[0].newGeometry.coordinates[1][0]).toBe(178.2)
  draw(.2, .7)
  expect(changes[2].update).toEqual([{ id: changes[0].add[0].id, addOrUpdateProperties: [{ key: 'usage', value: .7 }] }])
  layer.publish(source)
  expect(changes[3].remove).toHaveLength(3)
  layer.publish(source)
  expect(changes).toHaveLength(4)
})

test('moving an active leg retains adjacent geometry and a complete reroute uses one batch', () => {
  const changes = [], batches = []
  const source = { updateData: diff => changes.push(diff), setData: data => batches.push(data) }
  const lines = new RouteSource()
  const at = longitude => ({ longitude, latitude: 0 })
  const path = [0, 10, 20, 30].map(at)
  for (const progress of [11, 12, 12]) {
    lines.journey('j', path, 1, at(progress), { color: 'blue' })
    lines.publish(source)
  }
  expect(changes).toHaveLength(2)
  expect(changes[0].add).toHaveLength(4)
  expect(changes[1].update.map(edit => edit.newGeometry.coordinates)).toEqual([
    [[10, 0], [12, 0]], [[12, 0], [20, 0]],
  ])
  lines.journey('j', [2, 8, 22, 33].map(at), 1, at(14), { color: 'blue' })
  lines.publish(source)
  expect(batches).toHaveLength(1)
  expect(batches[0].features).toHaveLength(4)
  expect(changes).toHaveLength(2)
})

test('a shared route can change style, advance and retain parallel movement IDs', () => {
  const changes = []
  const source = { updateData: diff => changes.push(diff) }
  const lines = new RouteSource()
  const at = longitude => ({ longitude, latitude: 0 })
  const path = [0, 10, 20, 30].map(at)
  const style = { color: 'blue', selected: true }
  const draw = (leg, position) => {
    for (let i = 0; i < 2; i++) lines.journey('unit', path, leg, at(position), style)
    lines.publish(source)
  }
  draw(0, 5)
  draw(0, 5)
  expect(changes).toHaveLength(1)
  const ids = changes[0].add.map(f => f.id)
  expect(new Set(ids).size).toBe(8)
  style.color = 'red'
  delete style.selected
  draw(0, 5)
  expect(changes[1].update).toEqual(ids.map(id => ({
    id, addOrUpdateProperties: [{ key: 'color', value: 'red' }], removeProperties: ['selected'],
  })))
  draw(1, 15)
  expect(changes[2].remove).toEqual([ids[1], ids[5]])
  expect(changes[2].add.map(f => f.geometry.coordinates)).toEqual([[[10, 0], [15, 0]], [[10, 0], [15, 0]]])
  expect(changes[2].update.map(edit => edit.id)).toEqual([ids[0], ids[2], ids[4], ids[6]])
  draw(1, 15)
  expect(changes).toHaveLength(3)
})

test('screen index matches exhaustive collision checks at cell boundaries', () => {
  const index = new ScreenIndex()
  const items = Array.from({ length: 160 }, (_, i) => ({ x: (i * 197 % 720) - 200, y: (i * 73 % 910) - 350, w: i % 38, h: i % 19 }))
  for (const p of items) index.add(p, p.w, p.h)
  for (let x = -256; x <= 640; x += 16) for (let y = -512; y <= 576; y += 16) {
    const overlaps = p => Math.abs(x - p.x) < 14 + p.w && Math.abs(y - p.y) < 9 + p.h
    if (index.some(x, y, 14, 9, overlaps) !== items.some(overlaps)) throw Error('Mismatch at ' + [x, y])
  }
})

test('moves, duplicates and replaces markers while rejecting corrupt spans', () => {
  const a = { personnel: 12 }, b = { personnel: 23 }, c = { personnel: 34 }
  const base = { militaryMarkers: [a, b, c] }
  function apply(spans, items = { 1: { personnel: 56 } }) {
    return mergeView(base, { rows: { militaryMarkers: { length: 4, tail: 0, spans, items } } }).militaryMarkers
  }
  expect(apply([[0, 2, 1], [2, 1, 2]])).toEqual([c, { personnel: 56 }, b, c])
  expect(base.militaryMarkers).toEqual([a, b, c])
  for (const invalid of [[[0, -1, 1]], [[0, 1, 3]], [[0, 0, 2], [1, 0, 2]], [[3, 0, 2]], [[0, 0, 1]]])
    expect(() => apply(invalid)).toThrow()
  expect(() => apply([[0, 0, 3], [3, 0, 1]])).toThrow()
})

test('the live clock overrides a cached body and advances on a 304 response', async () => {
  const url = '/world-2000?layers=0'
  const original = globalThis.fetch
  const body = { paused: false, historical: false, dayProgress: 0, speed: 1 }
  const signal = new AbortController().signal
  try {
    globalThis.fetch = async () => Response.json(body, { headers: { 'X-View': 'one', 'X-Clock': '0.98,1' } })
    const base = await readView(url, undefined, signal)
    expect(base.world.dayProgress).toBe(0.98)
    globalThis.fetch = async () => new Response(null, { status: 304, headers: { 'X-Clock': '0.99,0.75' } })
    const next = await readView(url, base, signal)
    expect(next.world.dayProgress).toBe(0.99)
    expect(next.world.achievedSpeed).toBe(0.75)
    expect(next.token).toBe('one')
    expect(base.world.dayProgress).toBe(0.98)
  } finally {
    globalThis.fetch = original
  }
})

test('a bad marker reference retries once without a baseline', async () => {
  const url = '/world-2000?layers=16'
  const original = globalThis.fetch
  const base = { token: 'previous', url, world: { militaryMarkers: [{ personnel: 12 }] } }
  const invalid = { patch: base.token, rows: { militaryMarkers: { length: 1, tail: 0, items: {}, spans: [[0, 3, 1]] } } }
  const calls = []
  try {
    globalThis.fetch = async (target, options) => {
      calls.push(target)
      expect(options.headers['X-Marker-Spans']).toBe('1')
      return Response.json(calls.length === 1 ? invalid : base.world, { headers: { 'X-View': 'new' } })
    }
    const result = await readView(url, base, new AbortController().signal)
    expect(result.world).toEqual(base.world)
    expect(result.token).toBe('new')
    expect(calls).toEqual([path + '?layers=16&since=previous', path + '?layers=16'])
    globalThis.fetch = async () => Response.json(invalid)
    await expect(readView(url, undefined, new AbortController().signal)).rejects.toThrow('without a base')
  } finally { globalThis.fetch = original }
})

test('scoped routes and terminal ledgers match the original public views', async ({ request }) => {
  test.setTimeout(120000)
  const session = await (await request.get('/api/v1/session')).json()
  async function command(kind) {
    const reply = await request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': session.csrfToken }, data: { id: randomUUID(), kind },
    })
    expect(reply.ok()).toBe(true)
  }
  const clock = await (await request.get(path + '/clock')).json()
  if (!clock.paused) await command('pause')
  const get = async query => (await request.get(path + query)).json()
  if ((await get('?layers=0')).date.startsWith('2000-01-')) await command('month')
  const all = await get('?layers=1')
  expect(all.foodMarket.routes.length).toBeGreaterThan(0)
  for (const territory of ['CZE', 'CZ-10', 'USA']) {
    const query = '?layers=9&territory=' + territory
    const response = await request.get(path + query + '&localFood=true&localTransport=true')
    const view = await response.json()
    const regions = new Set(view.countries.find(c => c.id === territory)?.regions.map(r => r.id) ?? [territory])
    const routes = all.foodMarket.routes.filter(r => regions.has(r.from.id) || regions.has(r.to.id))
    expect(view.foodMarket).toEqual({ ...all.foodMarket, routes })
    const global = await get('?layers=8&territory=' + territory)
    const network = global.civilTransport, local = view.civilTransport
    const ids = new Set(network.terminals.filter(t => regions.has(t.terminal.regionId)).map(t => t.terminal.id))
    expect(local.terminals.filter(t => ids.has(t.terminal.id))).toEqual(network.terminals.filter(t => ids.has(t.terminal.id)))
    expect(local.movements).toEqual(network.movements.filter(m => ids.has(m.fromTerminalId) || ids.has(m.toTerminalId)))
    expect(local.maritime.shipments).toEqual(network.maritime.shipments)
    const ports = new Set(local.maritime.shipments.flatMap(s => [s.from, s.to]))
    expect(local.maritime.ports.filter(p => ports.has(p.terminalId))).toEqual(network.maritime.ports.filter(p => ports.has(p.terminalId)))
    if (territory === 'CZE') {
      const site = 'airport-prague-ruzyne'
      const airport = (await get('?layers=8&localTransport=true&site=' + site)).civilTransport
      expect(airport.terminals.find(t => t.terminal.id === site)).toEqual(network.terminals.find(t => t.terminal.id === site))
      expect(airport.movements).toEqual(network.movements.filter(m => m.traffic === 'passengers' &&
        (m.fromTerminalId === site || m.toTerminalId === site)))
      const legacy = await request.get(path + query + '&since=' + response.headers()['x-view'])
      expect(legacy.headers()['x-view-full']).toBe('scope')
      expect((await legacy.json()).foodMarket).toEqual(all.foodMarket)
    }
  }
  const archive = '?layers=1&territory=CZ-10&date=2000-01-01'
  const original = (await get(archive)).foodMarket
  expect((await get(archive + '&localFood=true')).foodMarket).toEqual(original && {
    ...original, routes: original.routes.filter(r => r.from.id === 'CZ-10' || r.to.id === 'CZ-10'),
  })
})

test('profile validators and country comparisons respect selection and archive', async ({ request }) => {
  const url = path + '/profile?territory='
  const tag = (await request.get(url + 'CZE')).headers().etag
  expect(tag).toBeTruthy()
  const headers = { 'If-None-Match': tag }
  expect((await request.get(url + 'CZE', { headers })).status()).toBe(304)
  expect((await request.get(url + 'DEU', { headers })).status()).toBe(200)
  for (const date of ['', 'date=2000-01-01']) {
    const full = await (await request.get(path + '/rankings?' + date)).json()
    const result = await (await request.get(path + '/pulse?territory=CZE&' + date)).json()
    expect(result.branchId).toBe(full.branchId)
    expect(result.date).toBe(full.date)
    expect(result.row).toEqual(full.rows.find(row => row.id === 'CZE'))
    expect(result.comparisons).toHaveProperty('population')
    for (const [key, comparison] of Object.entries(result.comparisons)) {
      const values = full.rows.map(row => row[key]).filter(value => value != null)
      expect(comparison).toEqual({
        higher: values.filter(v => v > result.row[key]).length,
        lower: values.filter(v => v < result.row[key]).length,
        count: values.length,
      })
    }
  }
})

test('compact map metrics match the full regional accounts for every region', async ({ request }) => {
  test.setTimeout(90000)
  const original = await (await request.get(path + '?regionalMetrics=true')).json()
  const regions = original.countries.flatMap(country => country.regions)
  expect(regions).toHaveLength(3470)
  const selected = await (await request.get(path + '?territory=CZE&layers=0')).json()
  const detail = selected.countries.find(country => country.id === 'CZE').regions
  expect(detail.length).toBeGreaterThan(0)
  for (const key of ['industryGroup', 'livingCost', 'realIncome']) {
    expect(detail.every(region => !(key in region)), key).toBe(true)
    if (original.date >= '2000-02-01') expect(regions.some(region => Number.isFinite(region[key])), key).toBe(true)
  }
  for (const [key, metric] of Object.entries(metrics)) {
    if (key === 'none' || nationalMetric(key)) continue
    const response = await request.get(path + '?layers=0&metric=' + key)
    const { regionValues } = await response.json()
    const expected = Object.fromEntries(regions.map(region => [region.id, metric.value(region)]))
    expect(regionValues, key).toEqual(expected)
  }
})

test('switches projections by JSON delta without mixing revisions or archives', async ({ request }) => {
  const overview = path + '?layers=16&overview=true'
  const start = await request.get(overview)
  const token = start.headers()['x-view']
  const basis = await start.json()
  const full = await (await request.get(path + '?layers=16')).json()
  const totals = new Map()
  for (const item of full.militaryMarkers) {
    if (!item.national && !item.approximateSite && item.personnel > 0)
      totals.set(item.countryId, (totals.get(item.countryId) ?? 0) + item.personnel)
  }
  expect(basis.militaryMarkers).toHaveLength(totals.size)
  for (const item of basis.militaryMarkers) {
    expect(item.service).toBe('Summary')
    expect(item.personnel).toBe(totals.get(item.countryId))
  }
  const detailed = overview + '&territory=CZE'
  const response = await request.get(detailed + '&fromView=' + token)
  const patch = await response.json()
  expect(patch.patch).toBe(token)
  const selected = mergeView(basis, patch)
  expect(selected).toEqual(await (await request.get(detailed)).json())
  const headers = { 'X-Country-Fields': '1' }
  const fields = await (await request.get(detailed + '&fromView=' + token, { headers })).json()
  const index = basis.countries.findIndex(c => c.id === 'CZE')
  expect(fields.rows.countries.fields[index].set.regions.length).toBeGreaterThan(0)
  const detail = mergeView(basis, fields)
  expect(detail).toEqual(selected)
  expect(detail.countries[index].politicalAxes).toBe(basis.countries[index].politicalAxes)
  expect(basis.countries[index].regions).toEqual([])
  const clear = await (await request.get(overview + '&fromView=' + response.headers()['x-view'], { headers })).json()
  expect(clear.rows.countries.fields[index].remove.length).toBeGreaterThan(0)
  expect(mergeView(detail, clear)).toStrictEqual(basis)
  expect(detail.countries[index].regions.length).toBeGreaterThan(0)
  expect(selected.militaryMarkers.filter(m => m.countryId === 'CZE')).toEqual(
    full.militaryMarkers.filter(m => m.countryId === 'CZE' && !m.approximateSite))
  const metric = await request.get(path + '?layers=0&metric=gdp')
  const back = await (await request.get(overview + '&fromView=' + metric.headers()['x-view'])).json()
  expect(back.patch).toBe(metric.headers()['x-view'])
  expect(mergeView(await metric.json(), back)).toEqual(basis)
  expect((await request.get(overview + '&since=' + token + '&fromView=' + token)).status()).toBe(400)
  const archive = await (await request.get(overview + '&date=2000-01-01&fromView=' + token)).json()
  expect(archive.patch).toBeUndefined()
  expect(archive.historical).toBe(true)
})

test('the compact atlas reports the same confirmed values as rankings', async ({ request }) => {
  const compact = await request.get(path + '/atlas')
  const full = await request.get(path + '/rankings')
  const map = await compact.json()
  const edition = await full.json()
  expect(map.date).toBe(edition.date)
  expect(map.wars).toBe(edition.summary.wars)
  expect(map.severe).toBe(edition.summary.severe)
  expect(map.branchId).toBe(edition.branchId)
  expect(map.published).toBe(edition.rows.find(row => row.history.length)?.history.at(-1)?.published ?? null)
  expect(map.rows).toEqual(edition.rows.map(({ id, gdp, growth, stability, members }) =>
    ({ id, gdp, growth, stability, members: members ?? null })))
  expect((await compact.body()).length).toBeLessThan((await full.body()).length / 4)
})

test('negotiates compressed assets and preserves the original JavaScript', async ({ request }) => {
  const html = await (await request.get('/')).text()
  const asset = html.match(/\/assets\/maplibre-[\w-]+\.js/)?.[0]
  expect(asset).toBeTruthy()
  const original = await request.get(asset, { headers: { 'Accept-Encoding': 'identity' } })
  expect(original.headers()['content-encoding']).toBeUndefined()
  for (const [encoding, expected] of [
    ['br', 'br'], ['gzip, deflate, br', 'br'], ['gzip, deflate, br, zstd', 'br'],
    ['br;q=0, gzip', 'gzip'], ['gzip;q=1, br;q=0.1', 'gzip'],
  ]) {
    const response = await request.get(asset, { headers: { 'Accept-Encoding': encoding } })
    expect(response.headers()['content-encoding']).toBe(expected)
    expect(response.headers().vary).toContain('Accept-Encoding')
    expect(response.headers()['content-type']).toContain('javascript')
    expect((await response.body()).equals(await original.body())).toBe(true)
    if (expected === 'br') expect(Number(response.headers()['content-length'])).toBeLessThan((await original.body()).length)
  }
})

test('loads only visible atlas assets and shares an edition with the ranking table', async ({ page }) => {
  test.setTimeout(90000)
  // Territorial control now uses regional geometry even on the opening world map.
  // Check lazy loading with this overlay off, then enable it explicitly.
  await page.addInitScript(() => localStorage.setItem('worldsim.showAdministration', 'false'))
  const paths = []
  page.on('request', r => paths.push(new URL(r.url()).pathname))
  const initial = page.waitForResponse(response => new URL(response.url()).pathname === path && response.status() === 200)
  await page.goto('/')
  const world = await (await initial).json()
  // Other tests advance this shared world. Sovereignty changes are part of
  // the base political map even with the optional control overlay disabled.
  const changedBorders = world.constitution?.states.some(s => s.regions.length) ||
    world.constitution?.federations.some(f => f.members.length) ||
    world.administration?.some(a => a.sovereign && a.sovereign !== a.recognizedTerritory)
  const regionalTiles = () => paths.filter(p => p.startsWith('/maps/tiles/regions/'))
  const badges = page.locator('.national-summary svg use')
  await expect(badges.first()).toBeAttached()
  await expect.poll(() => badges.first().evaluate(el => el.getBBox().width)).toBeGreaterThan(0)
  expect(paths.some(p => p.startsWith('/flags/catalog/'))).toBe(true)
  expect(paths.some(p => p.includes('/JournalPanel-'))).toBe(false)
  expect(paths.filter(p => p.endsWith('/rankings'))).toEqual([])
  expect(paths.filter(p => p === path + '/atlas')).toHaveLength(1)
  expect(paths.filter(p => p === '/flags/catalog.svg' || p === '/maps/relief.jpg')).toEqual([])
  if (changedBorders) await expect.poll(regionalTiles).not.toHaveLength(0)
  else expect(regionalTiles()).toEqual([])
  const menu = page.locator('summary').filter({ hasText: 'Map layers' })
  await menu.click()
  const control = page.getByRole('checkbox', { name: 'Territorial control and administration' })
  // On January 1 there may be no disputed territories yet.
  if (await control.count()) {
    await expect(control).not.toBeChecked()
    await control.check()
    if (world.administration?.some(a => a.administrator !== a.recognizedTerritory) ||
        world.occupations?.length || world.contestedControl?.length || world.oppositionRegions?.length)
      await expect.poll(regionalTiles).not.toHaveLength(0)
  }
  await menu.click()
  const [comparison] = await Promise.all([
    page.waitForResponse(r => r.ok() && new URL(r.url()).pathname === path + '/pulse'),
    selectCountryOverview(page, 'CZE'),
  ])
  const pulse = await comparison.json()
  const trends = page.getByText('Trends and global ranks', { exact: true })
  await expect(trends).toBeVisible()
  const tiles = page.locator('.pulse .data-tile')
  await expect(tiles).toHaveCount(0)
  await trends.click()
  await expect(tiles.first().locator('small')).toHaveText('GDP · #' + (pulse.comparisons.gdp.higher + 1) + ' / ' + pulse.comparisons.gdp.count)
  await trends.click()
  await expect(tiles).toHaveCount(0)
  expect(paths.filter(p => p.endsWith('/pulse'))).toHaveLength(1)
  expect(paths.filter(p => p.endsWith('/rankings'))).toEqual([])
  await page.getByRole('button', { name: 'Close details' }).click()
  await page.getByRole('button', { name: 'Rankings', exact: true }).click()
  const table = page.getByRole('table', { name: 'Country rankings' })
  await expect(table).toBeVisible()
  expect(paths.some(p => p.includes('/JournalPanel-'))).toBe(true)
  expect(await table.locator('tbody tr').count()).toBeLessThan(45)
  expect(paths.filter(p => p.endsWith('/rankings'))).toHaveLength(1)
})

test('a confirmed country view updates army counts in place and refreshes transferred regions', async ({ page }) => {
  const { promise: ready, resolve: prepared } = Promise.withResolvers()
  const { promise: blocked, resolve: release } = Promise.withResolvers()
  await page.route(url => url.pathname === path, async route => {
    const url = new URL(route.request().url())
    const id = url.searchParams.get('territory')
    if (id !== 'SVK' && id !== 'CZE') return route.continue()
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url: url.href })
    const snapshot = await response.json()
    if (id === 'SVK') {
      // Hold the complete response so the preview and confirmed state
      // can be observed independently of the server's response time.
      prepared()
      await blocked
      snapshot.administration = [{ regionId: 'CZ-10', sovereign: 'SVK', administrator: 'SVK', recognizedTerritory: 'CZE' }]
      const army = snapshot.militaryMarkers.find(m => m.countryId === 'USA' && m.service === 'Summary')
      army.personnel = 1_512_345
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  const badge = page.locator('.national-summary').filter({ has: page.locator('use[href$="#flag-us"]') })
  await expect(badge).toBeAttached()
  const picker = page.locator('.country-picker')
  const original = await badge.elementHandle()
  try {
    await picker.selectOption('SVK')
    await ready
    await expect(page.locator('.territory-header h2')).toHaveText('Slovakia')
    await expect(page.locator('.overview-indicators')).toHaveCount(0)
    await badge.focus()
  } finally {
    release()
  }
  // The preview has no indicators. Wait for the full selection before inspecting its markers.
  await expect(page.locator('.overview-indicators')).toBeVisible()
  await expect(badge).toHaveAccessibleName(/1,512,345 personnel$/)
  await expect(badge).toBeFocused()
  expect(await original.evaluate(element => element.isConnected)).toBe(true)
  const prague = page.locator('.territory-picker option[value="CZ-10"]')
  await expect(prague).toHaveText('Prague')
  await selectCountryOverview(page, 'CZE')
  await expect(prague).toHaveText('Prague')
  await expect(badge).not.toHaveAccessibleName(/1,512,345 personnel$/)
})

test('hidden control zones load regional tiles only when enabled', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('worldsim.showAdministration', 'false'))
  await page.route(url => url.pathname === path, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url: url.href })
    const world = await response.json()
    world.administration = []
    world.occupations = []
    world.contestedControl = []
    world.oppositionRegions = []
    world.constitution = {
      ...world.constitution, states: [], federations: [],
      order: {
        governments: [], movements: [],
        zones: [{ region: 'CZ-10', sovereign: 'CZE', controller: 'SVK', share: 0.5,
          since: world.date, status: 'Contested', claims: [], demilitarized: false }],
      },
    }
    await route.fulfill({ response, json: world })
  })
  const regional = []
  page.on('request', request => {
    const pathname = new URL(request.url()).pathname
    if (pathname.startsWith('/maps/tiles/regions/')) regional.push(pathname)
  })
  await page.goto('/')
  await expect(page.locator('.national-summary').first()).toBeAttached()
  await page.locator('.map-layers summary').first().click()
  const toggle = page.getByRole('checkbox', { name: 'Territorial control and administration' })
  await expect(toggle).not.toBeChecked()
  expect(regional).toEqual([])
  await toggle.check()
  await expect.poll(() => regional.length).toBeGreaterThan(0)
})

test('a change of sovereignty needs regional tiles even when the administration overlay is hidden', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('worldsim.showAdministration', 'false'))
  await page.route(url => url.pathname === path, async route => {
    const response = await route.fetch()
    if (response.status() !== 200) return route.fulfill({ response })
    const world = await response.json()
    if (!world.patch) {
      world.administration = [{ regionId: 'CZ-10', recognizedTerritory: 'CZE', administrator: 'CZE', sovereign: 'SVK' }]
    }
    await route.fulfill({ response, json: world })
  })
  const geometry = page.waitForResponse(r => r.ok() && new URL(r.url()).pathname.startsWith('/maps/tiles/regions/'))
  await page.goto('/')
  await geometry
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await expect(page.getByRole('checkbox', { name: 'Territorial control and administration' })).not.toBeChecked()
})

test('dense traffic stays out of the marker DOM and routes remain keyboard accessible', async ({ page, request }) => {
  test.setTimeout(120000)
  const clock = await (await request.get(path + '?layers=0')).json()
  const { csrfToken } = await (await request.get('/api/v1/session')).json()
  for (const kind of [...(clock.paused ? [] : ['pause']), ...(clock.date.startsWith('2000-01-') ? ['month'] : [])]) {
    const response = await request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
    })
    expect(response.ok()).toBe(true)
  }
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1',
    JSON.stringify({ saver: false, tourDone: true, reduced: true })))
  await page.goto('/')
  await page.locator('.map-layers summary').first().click()
  for (const name of ['Civil terminals', 'Passenger links'])
    await page.getByRole('checkbox', { name, exact: true }).check()
  await page.locator('.map-layers summary').first().click()
  const menu = page.locator('.map-keyboard')
  await menu.locator('summary').focus()
  await page.keyboard.press('Enter')
  const routes = menu.locator('option').filter({ hasText: 'Passenger seats' })
  await expect.poll(() => routes.count(), { timeout: 30000 }).toBeGreaterThan(100)
  expect(await page.locator('.maplibregl-marker').count()).toBeLessThan(100)
  await menu.locator('select').selectOption(await routes.first().getAttribute('value'))
  await menu.getByRole('button', { name: 'Open' }).click()
  await expect(page.locator('.territory-title')).toBeVisible()
})

test('the live countdown does not update country options on every tick', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 })
  // Give only this tab a running clock. No simulation commands or mutable shared state.
  await page.route('**/world-2000/clock', async route => {
    const clock = await (await route.fetch()).json()
    await route.fulfill({ json: { ...clock, paused: false, speed: 1 } })
  })
  await page.route(/\/worlds\/world-2000\?/, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('since')
    url.searchParams.delete('fromView')
    const result = await route.fetch({ url: url.href })
    const world = await result.json()
    // readView uses X-Clock ahead of the cached body. A paused server can be
    // just short of midnight. Let the test tab start its own full minute.
    await route.fulfill({
      response: result,
      headers: { ...result.headers(), 'x-clock': '0,1' },
      json: { ...world, speed: 1, paused: false, dayProgress: 0 },
    })
  })
  await page.goto('/')
  const progress = page.locator('.clock-secondary > progress')
  await expect(progress).toBeVisible()
  await expect(progress).toHaveAttribute('aria-label', 'Progress to next simulated day')
  await progress.evaluate(day => {
    window.ticks = 0
    window.optionWrites = 0
    new MutationObserver(list => { window.ticks += list.length })
      .observe(day, { attributes: true, attributeFilter: ['value'] })
    new MutationObserver(list => { window.optionWrites += list.filter(m => m.target.tagName === 'OPTION').length })
      .observe(document.querySelector('.country-picker'), { attributes: true, subtree: true })
  })
  await expect.poll(() => page.evaluate(() => window.ticks), { timeout: 15000 }).toBeGreaterThanOrEqual(6)
  // Allow an independent server refresh while waiting on slower CI workers.
  expect(await page.evaluate(() => window.optionWrites / window.ticks)).toBeLessThan(100)
  await page.setViewportSize({ width: 1200, height: 800 })
  await expect(progress).toBeHidden()
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve()))))
  const hidden = await page.evaluate(() => window.ticks)
  await page.waitForTimeout(800)
  expect(await page.evaluate(() => window.ticks)).toBe(hidden)
  await page.setViewportSize({ width: 1440, height: 900 })
  await expect(progress).toBeVisible()
  await expect.poll(() => page.evaluate(() => window.ticks)).toBeGreaterThan(hidden)
  await page.unrouteAll({ behavior: 'wait' })
})

test('recent views remain usable during cache eviction', async ({ request }) => {
  test.setTimeout(90000)
  const url = path + '?layers=0&date=2000-01-01'
  const first = await request.get(url)
  let token = first.headers()['x-view']
  const countries = (await first.json()).countries
  // Exceed the default 192 MiB budget with distinct projections of one fixed date.
  for (const { id } of countries.slice(0, 108)) {
    const next = url + '&territory=' + encodeURIComponent(id)
    const result = await request.get(next + '&fromView=' + token)
    expect(result.ok(), id).toBe(true)
    token = result.headers()['x-view']
    expect((await request.get(next + '&since=' + token)).status(), id).toBe(304)
    await result.dispose()
  }
})

test('a failed initial negotiation returns to live updates without reloading the map', async ({ page }) => {
  test.setTimeout(60_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ saver: false, tourDone: true }))
  })
  let negotiations = 0
  await page.route('**/live/negotiate**', route => {
    negotiations++
    return negotiations === 1 ? route.abort('failed') : route.continue()
  })
  let subscribed = false
  page.on('websocket', socket => socket.on('framereceived', ({ payload }) => {
    if (Buffer.isBuffer(payload) && payload.includes('updated')) subscribed = true
  }))
  await page.goto('/')
  await expect(page.getByTestId('simulation-date')).toHaveText(/\d{4}/)
  await expect.poll(() => subscribed, { timeout: 30_000 }).toBe(true)
  expect(negotiations).toBe(2)
})

test('a live overview receives the confirmed day without a separate world request', async ({ page, request }) => {
  test.setTimeout(120000)
  const { csrfToken } = await (await request.get('/api/v1/session')).json()
  async function command(kind) {
    const response = await request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
    })
    expect(response.ok()).toBe(true)
  }
  if (!(await (await request.get(path + '/clock')).json()).paused) await command('pause')
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ saver: false, tourDone: true }))
  })
  const views = []
  page.on('request', r => {
    const url = new URL(r.url())
    if (url.pathname === path) views.push(url.search)
  })
  // The initial notification supplies the shared baseline token.
  let ready = false
  page.on('websocket', socket => socket.on('framereceived', ({ payload }) => {
    if (Buffer.isBuffer(payload) && payload.includes('updated')) ready = true
  }))
  await page.goto('/')
  const clock = page.getByTestId('simulation-date')
  await expect(clock).toHaveText(/\d{4}/)
  await expect.poll(() => ready, { timeout: 30000 }).toBe(true)
  const initial = await clock.textContent()
  expect(views).toHaveLength(1)
  expect(views[0]).toContain('overview=true')
  views.length = 0
  await command('step')
  await expect(clock).not.toHaveText(initial, { timeout: 30000 })
  expect(views).toEqual([])
})

test('nested fields reproduce a monthly close and panel changes without mutating history', async ({ request }) => {
  test.setTimeout(150000)
  const { csrfToken } = await (await request.get('/api/v1/session')).json()
  async function command(kind) {
    const response = await request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind },
    })
    expect(response.ok()).toBe(true)
  }
  const clock = await (await request.get(path + '?layers=0')).json()
  if (!clock.paused) await command('pause')
  if (clock.date.startsWith('2000-01-')) await command('month')
  const url = path + '?layers=0&territory=CZE&panel='
  const headers = { 'X-Country-Fields': '1', 'X-Nested-Fields': '1', 'X-Journey-Fields': '1' }
  const initial = await request.get(url + 'economy')
  const basis = await initial.json()
  const index = basis.countries.findIndex(c => c.id === 'CZE')
  const original = basis.countries[index].economyReport.links.series.length
  expect(original).toBeGreaterThan(0)
  await command('month')
  const next = await request.get(url + 'economy&since=' + initial.headers()['x-view'], { headers })
  const delta = await next.json()
  const fields = delta.rows.countries.fields[index]
  expect(fields.series.offset).toBe(original)
  expect(fields.series.samples).toHaveLength(1)
  expect(fields.regions.fields).toBeTruthy()
  const settled = mergeView(basis, delta)
  expect(settled).toEqual(await (await request.get(url + 'economy')).json())
  expect(basis.countries[index].economyReport.links.series).toHaveLength(original)
  fields.series.offset++
  expect(() => mergeView(basis, delta)).toThrow('history baseline')
  const politics = await request.get(url + 'politics&fromView=' + next.headers()['x-view'], { headers })
  const switched = mergeView(settled, await politics.json())
  expect(switched).toEqual(await (await request.get(url + 'politics')).json())
  expect(switched.countries[index].politics).toBeTruthy()
  expect(switched.countries[index].economyReport.links).toBeFalsy()
  expect((await request.get(url + 'invalid')).status()).toBe(400)
})
