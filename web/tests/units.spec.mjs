import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { readFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { frontFrame } from '../src/front-layout.ts'
import { politicalRgb } from '../src/political-palette.ts'
import startServer from './start-server.mjs'

// A live atlas includes traffic, air raids and nearby armies in addition to
// a day's field report. Start a separate game so that all of those layers
// describe the same date even when the shared suite is years ahead.
const use = { baseURL: 'http://127.0.0.1:5074', storageState: join(tmpdir(), 'front-' + randomUUID() + '.json') }
let stop
test.use(use)
test.beforeAll(async () => {
  test.setTimeout(90000)
  stop = await startServer({ projects: [{ use }] })
})
test.afterAll(async () => { await stop?.() })

const world = '/api/v1/worlds/world-2000'
const date = '2000-02-01'
const region = 'ET-TI'

async function advance(request) {
  const opening = await (await request.get(world)).json()
  if (opening.date < date) {
    const { csrfToken } = await (await request.get('/api/v1/session')).json()
    const result = await request.post(world + '/commands', { data: { kind: 'month', id: randomUUID() },
      headers: { 'X-WorldSim-CSRF': csrfToken }, timeout: 90000 })
    expect(result.ok()).toBe(true)
  }
  const response = await request.get(world)
  expect(response.ok()).toBe(true)
  return response.json()
}

test('front review never substitutes a newer report or a different battle', () => {
  const review = { id: 'one', region: { id: 'a' }, openedOn: '2000-01-01', through: date }
  const side = { units: [{ present: 30 }], delivery: .5 }
  const row = { id: 'one', on: '2000-01-31', left: side, right: side, widthKm: 30, bearing: 90, intensity: .4,
    control: { nonSovereign: 'A', domestic: false, limited: true }, sectors: [{ a: .6, b: .2, hours: 2 }, { a: 1, b: 0 }] }
  expect(frontFrame(review, date, [row])).toBeUndefined()
  expect(frontFrame(review, row.on, [{ ...row, id: 'two' }])).toBeUndefined()
  expect(frontFrame(review, '2000-02-02', [{ ...row, on: '2000-02-02' }])).toBeUndefined()
  const { line } = frontFrame(review, row.on, [row]).marker.battles[0]
  expect(line).toMatchObject({ widthKm: 30, bearing: 90, hours: [2,0], on: row.on })
  expect(line.lanes[0]).toBeCloseTo(.7)
  expect(line.lanes[1]).toBe(1)
  expect(line.control).toEqual(row.control)
  expect(line.gaps[0]).toBeCloseTo(.2)
  expect(line.gaps[1]).toBe(0)
})

test('deployment API returns the selected day and sides, with no future or foreign branch data', async ({ request }) => {
  test.setTimeout(120000)
  const { branchId: branch, battleMarkers } = await advance(request)
  const load = (params = {}) => request.get(world + '/front-deployments', { params: { date, branch, regions: region, ...params } })
  expect((await load({ branch: randomUUID() })).status()).toBe(404)
  expect((await load({ date: '2999-12-01' })).status()).toBe(404)
  expect(await (await load({ regions: 'missing' })).json()).toEqual([])
  const rows = await (await load()).json()
  expect(rows).toHaveLength(1)
  const front = rows[0]
  const summary = battleMarkers.find(m => m.territory.id === region).battles.find(b => b.id === front.id).line
  expect(summary).toMatchObject({ countryA: 'ETH', countryB: 'ERI' })
  const { journeys } = await (await request.get(world + '?layers=16')).json()
  const arrivals = journeys.filter(j => j.battleId === front.id)
  expect(arrivals.length).toBeGreaterThan(0)
  for (const j of arrivals) expect(j).toMatchObject({ purpose: 'Deployment', branch: 'Land', destination: { id: region } })
  expect(journeys.some(j => j.purpose !== 'Deployment' && j.battleId)).toBe(false)
  expect(summary.control).toEqual({ nonSovereign: 'B', domestic: false, limited: false })
  expect(front.control).toEqual(summary.control)
  expect(front.left.supplyRoute).toEqual(summary.routeA)
  expect(front.right.supplyRoute).toEqual(summary.routeB)
  const replayLine = frontFrame({ id: front.id, region: {}, openedOn: front.openedOn, through: date }, date, rows).marker.battles[0].line
  expect(replayLine).toMatchObject({ countryA: summary.countryA, countryB: summary.countryB })
  expect(replayLine.routeB).toEqual(summary.routeB)
  expect(summary.gaps).toHaveLength(front.sectors.length)
  for (const [i, sector] of front.sectors.entries()) {
    expect(summary.lanes[i] - summary.gaps[i] / 2).toBeCloseTo(sector.a, 5)
    expect(1 - summary.lanes[i] - summary.gaps[i] / 2).toBeCloseTo(sector.b, 5)
  }
  expect(front.on).toBe(date)
  expect(front.widthKm).toBeGreaterThan(0)
  expect(front.sectors.some(s => s.hours > 0)).toBe(true)
  for (const [flank, key] of [['left','engagedA'], ['right','engagedB']]) {
    const deployed = front[flank].units
    expect(deployed.length).toBeGreaterThan(0)
    const lanes = front.sectors.map(() => 0)
    for (const unit of deployed) {
      expect(unit.present).toBeGreaterThan(0)
      const p = unit.position
      for (const [i,n] of p.strength.entries()) lanes[p.first+i] += n
      expect(p.strength.reduce((a,b) => a+b, 0) + p.support + p.forming + p.reserve).toBe(unit.present)
      if (unit.country) expect(unit.readiness).toBeGreaterThanOrEqual(0)
    }
    expect(lanes).toEqual(front.sectors.map(s => s[key] ?? 0))
  }
  const [previous] = await (await load({ date: '2000-01-31' })).json()
  expect(previous.on).toBe('2000-01-31')
  expect(previous.id).toBe(front.id)
  expect(previous.control).toEqual(front.control)
  expect(previous).toMatchObject({ countryA: summary.countryA, countryB: summary.countryB })
  const same = front.left.units.find(u => u.position.previous)
  expect(previous.left.units.find(u => u.formation === same.formation && u.country === same.country).position.point)
    .toEqual(same.position.previous)

  // Warm and concurrent reads cannot blend days, scopes or duplicate a
  // region shared by several panels.
  const [combined, replay, current, alien, future] = await Promise.all([
    load({ regions: region + ',CD-NK,' + region }), load({ date: previous.on }), load(),
    load({ branch: randomUUID() }), load({ date: '2000-02-02' }),
  ])
  const together = await combined.json()
  expect(together).toHaveLength(2)
  expect(together.filter(row => row.id === front.id)).toEqual([front])
  expect(await replay.json()).toEqual([previous])
  expect(await current.json()).toEqual([front])
  expect(alien.status()).toBe(404)
  expect(future.status()).toBe(404)
})

async function prepareFront(page, request, region) {
  const snapshot = await advance(request)
  expect(snapshot.date).toBe(date)
  const marker = snapshot.battleMarkers.find(m => m.territory.id === region)
  const id = marker.battles.find(b => b.line?.hasPositions).id
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'en', theme: 'light', reduced: true, tourDone: true }))
  })
  return id
}

test('only a dated transfer changes state outlines, including a replay day with no report', async ({ page, request }) => {
  test.setTimeout(120000)
  const id = await prepareFront(page, request, region)
  const files = [], errors = []
  page.on('pageerror', e => errors.push(e.message))
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()) })
  page.on('request', r => {
    const path = new URL(r.url()).pathname
    if (path.startsWith('/maps/tiles/borders/')) files.push(path.split('/').at(-1))
  })
  await page.addInitScript(() => {
    const send = Worker.prototype.postMessage
    Worker.prototype.postMessage = function (message, ...options) {
      const payload = message?.data
      if (payload?.source === 'revised-borders' && payload.data?.features) {
        window.outlines = payload.data.features.reduce((n, f) => n + f.geometry.coordinates.length, 0)
        window.formerBorder = payload.data.features.some(f => f.properties.left === 'ITA' || f.properties.right === 'ITA')
      }
      if (payload?.source === 'sovereign-labels' && payload.data?.features)
        window.renamed = payload.data.features.some(f => f.properties.name === 'Changed name')
      return send.call(this, message, ...options)
    }
  })
  await page.route(url => url.pathname === world, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url: url.href })
    const snapshot = await response.json()
    // A legal transfer in a different part of the world. The fighting
    // and occupation in Tigray do not require new national borders.
    snapshot.administration = [{ regionId: 'CZ-72', recognizedTerritory: 'CZE', administrator: 'SVK',
      sovereign: 'SVK', accountingAuthority: 'SVK', effectiveOn: date, basis: 'Cede', agreementId: 'example' }]
    snapshot.formerSovereignty = [{ regionId: 'CZ-72', sovereign: 'ITA', since: '2000-01-30', untilExclusive: date }]
    snapshot.constitution ??= { states: [], federations: [], processes: [] }
    snapshot.constitution.order = { zones: [], movements: [], governments: [
      { id: 'CZE', name: 'Changed name', flag: 'CZE', status: 'Recognized', since: date, lost: false },
    ] }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  const count = () => page.evaluate(() => window.outlines)
  const renamed = () => page.evaluate(() => window.renamed)
  const former = () => page.evaluate(() => window.formerBorder)
  await expect.poll(count, { timeout: 30000 }).toBeGreaterThan(0)
  await expect.poll(renamed).toBe(true)
  expect(await former()).toBe(false)
  const transferred = await count()
  await page.locator('.map-layers > summary').click()
  await page.getByLabel('Zoom to front', { exact: true }).selectOption(id)
  await page.getByRole('button', { name: 'Show front history' }).click()
  const history = page.locator('.front-history')
  await history.getByRole('button', { name: 'Previous day' }).click()
  await expect.poll(former).toBe(true)
  expect(await count()).toBeGreaterThan(0)
  await expect.poll(renamed).toBe(false)
  await history.locator('input[type=date]').fill('2000-01-29')
  await expect.poll(count).toBe(0)
  await history.locator('input[type=date]').fill('2000-01-30')
  await expect.poll(former).toBe(true)
  await history.locator('input[type=date]').fill('2000-01-01')
  await expect(history.getByRole('status')).toContainText('No deployment report for this day.')
  await expect.poll(count).toBe(0)
  await history.getByRole('button', { name: 'Exit front history' }).click()
  await expect.poll(count).toBe(transferred)
  await expect.poll(renamed).toBe(true)
  expect(await former()).toBe(false)
  expect(files.sort()).toEqual(['CZE.json', 'ITA.json', 'SVK.json'])
  expect(errors).toEqual([])
})

// Combat and resupply can move the line. Independently check the map's
// midpoint/gap summary against the raw, equal-width sectors for that day.
async function reportedControl(page, id, on) {
  const response = await page.waitForResponse(r => {
    const url = new URL(r.url())
    return url.pathname.endsWith('/front-deployments') && url.searchParams.get('date') === on &&
      url.searchParams.get('regions')?.split(',').includes(region)
  })
  expect(response.ok()).toBe(true)
  const report = (await response.json()).find(row => row.id === id && row.on === on)
  expect(report.control.nonSovereign).toBe('B')
  const sectors = report.sectors
  const held = sectors.map(s => s.b)
  const occupied = held.reduce((sum, b) => sum + b, 0) / sectors.length
  const gap = 1 - occupied - sectors.reduce((sum, s) => sum + s.a, 0) / sectors.length
  expect(occupied).toBeGreaterThan(0)
  expect(gap).toBeGreaterThan(0)
  const percent = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 2 }).format
  return { occupied: percent(occupied), gap: percent(gap), largest: held.indexOf(Math.max(...held)) + 1 }
}

test('the atlas loads units at high zoom, drills down by keyboard and replays the front without advancing the clock', async ({ page, request }) => {
  test.setTimeout(180000)
  const id = await prepareFront(page, request, region)
  const calls = [], errors = []
  page.on('pageerror', e => errors.push(e.message))
  page.on('request', r => {
    const url = new URL(r.url())
    if (url.pathname.endsWith('/commands') || url.pathname.endsWith('/front-deployments')) calls.push(url)
  })
  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  const jump = page.getByLabel('Zoom to front', { exact: true })
  await expect(jump).toBeVisible({ timeout: 30000 })
  const units = page.locator('.unit-counter')
  await expect(units).toHaveCount(0)
  expect(calls).toEqual([])
  const [live] = await Promise.all([reportedControl(page, id, date), jump.selectOption(id)])
  const chosen = units.filter({ hasText: 'ETH' }).first()
  await expect(chosen).toBeVisible({ timeout: 30000 })
  const header = await chosen.locator('.unit-code').evaluate(el => getComputedStyle(el).backgroundColor)
  const ink = await page.locator('.journey-marker[data-country="ETH"]:not(.waiting) span').first()
    .evaluate(el => getComputedStyle(el, '::after').backgroundColor)
  expect(header).toBe(ink)
  await expect(page.locator('.unit-counter[data-country="ERI"] .unit-code').first()).not.toHaveCSS('background-color', header)
  expect(calls.some(url => url.searchParams.get('date') === date && url.searchParams.get('regions')?.includes(region))).toBe(true)
  await expect(page.locator('.sector-spot').first()).toBeVisible()
  await expect(page.locator('.front-key .unit-list')).toBeVisible()
  const signs = page.locator('.front-map-key')
  await expect(signs).toContainText('Country borders')
  await expect(signs).toContainText('Troop movement')
  await expect(signs).toContainText('Front line')
  const countries = JSON.parse(readFileSync(new URL('../public/maps/countries.geojson', import.meta.url), 'utf8'))
  const occupier = countries.features.find(f => f.properties.id === 'ERI').properties
  const fill = 'rgb(' + politicalRgb(occupier.color).join(', ') + ')'
  const expectControl = async control => {
    await expect(signs.locator('.band.B b')).toHaveText(control.occupied)
    await expect.poll(() => signs.locator('.band.B').evaluate(el => getComputedStyle(el, '::before').backgroundColor)).toBe(fill)
    await expect(signs.locator('.band.gap b')).toHaveText(control.gap)
  }
  await expectControl(live)
  const requestsBeforeZoom = calls.length
  await signs.getByRole('button', { name: /Zoom to the largest foothold/ }).click()
  await expect(page.locator('.sector-spot')).toHaveCount(1)
  await expect(page.locator('.sector-spot')).toHaveText(String(live.largest))
  await signs.getByRole('button', { name: /Show the whole front/ }).click()
  await expect(page.locator('.sector-spot')).toHaveCount(9)
  expect(calls).toHaveLength(requestsBeforeZoom)
  const metric = page.getByLabel('Indicator on unit counters')
  await metric.selectOption('readiness')
  await expect(chosen).toHaveAttribute('title', /Unit readiness \d+%/)
  await metric.selectOption('supply')
  await expect(chosen).toHaveAttribute('title', /Supply coverage for this side \d+%/)
  await metric.selectOption('readiness')
  await chosen.press('Enter')
  const popover = page.locator('.front-popover')
  await expect(popover).toBeFocused()
  await expect(popover).toContainText('Personnel present')
  await expect(popover).toContainText('Unit readiness')
  await expect(popover).toContainText('Supply coverage')
  await popover.locator('.lane-link').first().click()
  await expect(popover.getByRole('heading', { name: /Front sector \d/ })).toBeVisible()
  await expect(popover.locator('.field-control dd')).not.toHaveCount(0)
  await expect(page.locator('.unit-counter.linked').first()).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(popover).toHaveCount(0)
  await expect(chosen).toBeFocused()
  await page.getByRole('button', { name: 'Show front history' }).click()
  const history = page.locator('.front-history')
  await expect(history).toBeVisible()
  const [previous] = await Promise.all([
    reportedControl(page, id, '2000-01-31'),
    history.getByRole('button', { name: 'Previous day' }).click(),
  ])
  await expect(history.locator('input[type=date]')).toHaveValue('2000-01-31')
  await expect(history.getByRole('status')).toHaveCount(0)
  await expectControl(previous)
  await expect(metric).toHaveValue('readiness')
  await expect(page.locator('.military-marker,.journey-marker,.impact-marker')).toHaveCount(0)
  await expect(signs.locator('.route')).toHaveCount(0)
  await chosen.click()
  await expect(popover.locator('header')).toContainText('2000-01-31')
  const posting = await popover.locator('h3 span').innerText()
  await history.getByRole('button', { name: 'Play front history' }).click()
  await expect(history.locator('input[type=date]')).toHaveValue(date)
  await expect(history.getByRole('status')).toHaveCount(0)
  await expectControl(live)
  await expect(popover.locator('header')).toContainText(date)
  await expect(popover.locator('h3 span')).toHaveText(posting)
  await history.getByRole('button', { name: 'Previous day' }).click()
  await expect(popover.locator('header')).toContainText('2000-01-31')
  await expect(popover.locator('h3 span')).toHaveText(posting)
  await popover.locator('.lane-link').first().click()
  await history.getByRole('button', { name: 'Next day' }).click()
  await expect(popover.locator('header')).toContainText(date)
  await expect(popover.locator('h3')).toContainText('Front sector')
  await history.locator('input[type=date]').fill('2000-01-01')
  await expect(history.getByRole('status')).toContainText('No deployment report for this day.')
  await expect(units).toHaveCount(0)
  await expect(popover).toHaveCount(0)
  await history.getByRole('button', { name: 'Next day' }).click()
  await expect(units.first()).toBeVisible()
  await expect(history.locator('time')).toBeVisible()
  await expect(history.locator('time')).toHaveAttribute('datetime', '2000-01-02')
  await expect(metric).toHaveValue('readiness')
  await history.getByRole('button', { name: 'Exit front history' }).click()
  await expect(history).toHaveCount(0)
  await expect(chosen).toBeVisible()
  // Replaying the same day and returning to the same live snapshot should
  // not download its deployment two more times.
  expect(calls.filter(url => url.searchParams.get('date') === date && url.searchParams.get('regions') === region)).toHaveLength(1)
  expect(calls.filter(url => url.searchParams.get('date') === '2000-01-31')).toHaveLength(1)
  await chosen.click()
  await popover.locator('.full-report').click()
  const report = page.locator('.field-report')
  await expect(report).toBeVisible({ timeout: 30000 })
  await page.locator('#front-date').fill('2000-01-30')
  await expect(report.locator('h4').first()).toContainText('2000-01-30')
  await report.getByRole('button', { name: 'Show units on map' }).click()
  await expect(history.locator('input[type=date]')).toHaveValue('2000-01-30')
  await expect(chosen).toBeVisible()
  await history.getByRole('button', { name: 'Exit front history' }).click()
  // Leave little enough room to require stacking even with dispersed reinforcements.
  await page.setViewportSize({ width: 360, height: 560 })
  await page.locator('.map-layers > summary').click()
  await jump.selectOption(id)
  await expect(page.locator('.map-layer-options')).not.toBeVisible()
  await expect(units.first()).toBeVisible()
  const grouped = units.filter({ hasText: '×' }).first()
  await expect(grouped).toBeVisible()
  const expand = signs.getByRole('button', { name: 'Map symbols' })
  await expect(signs.locator('.line')).not.toBeVisible()
  await expand.click()
  await expect(signs.locator('.line')).toBeVisible()
  await expect(signs.locator('.band.gap')).toBeVisible()
  await expand.click()
  await expect(expand).toHaveAttribute('aria-expanded', 'false')
  const members = Number((await grouped.locator('.unit-code span').innerText()).split('×').at(-1))
  await grouped.click()
  await expect(grouped).toHaveAttribute('aria-pressed', 'true')
  await expect(popover.locator('.stack button')).toHaveCount(members)
  const badge = await grouped.boundingBox(), sheet = await popover.boundingBox()
  expect(sheet.y + sheet.height <= badge.y || badge.y + badge.height <= sheet.y).toBe(true)
  if (sheet.y >= badge.y + badge.height) await expect(page.locator('.front-key .unit-list')).not.toBeVisible()
  const first = popover.locator('.stack button').first()
  const code = await first.locator('b').first().innerText()
  await first.click()
  await expect(popover.locator('h3 span')).toHaveText(code)
  await popover.getByRole('button', { name: 'Grouped units' }).click()
  await expect(popover.locator('.stack button')).toHaveCount(members)
  await page.keyboard.press('Escape')
  await expect(page.locator('.front-key .unit-list')).toBeVisible()
  await page.locator('.front-key .unit-list').click()
  await expect(popover).toContainText('Units on this front')
  await expect(popover.locator('.field-control [data-side="right"] dd')).toHaveText(live.occupied)
  expect(await popover.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await page.keyboard.press('Escape')
  await page.locator('.map-layers > summary').click()
  await page.getByRole('checkbox', { name: 'Units at high zoom' }).uncheck()
  await expect(units).toHaveCount(0)
  await expect(page.locator('.front-key')).toHaveCount(0)
  await expect(signs.locator('.band.B')).toHaveCount(1)
  const toggle = page.getByRole('checkbox', { name: 'Occupied territory along the front' })
  await toggle.uncheck()
  await expect(signs.locator('.band')).toHaveCount(0)
  await expect(signs.locator('.line')).toHaveCount(1)
  const preferences = await page.evaluate(() => JSON.parse(localStorage.getItem('worldsim.map.world-2000')))
  expect(preferences.showFrontControl).toBe(false)
  await toggle.check()
  await expect(signs.locator('.band.B')).toHaveCount(1)
  expect(calls.some(url => url.pathname.endsWith('/commands'))).toBe(false)
  expect(errors).toEqual([])
})

test('a selected pin leaves its sector numbers accessible and a pending date survives repeated confirmation', async ({ page, request }) => {
  test.setTimeout(120000)
  const id = await prepareFront(page, request, region)
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  await page.getByLabel('Zoom to front', { exact: true }).selectOption(id)
  await page.locator('.unit-counter').filter({ hasText: 'ETH 02' }).click()
  const lanes = page.locator('.front-popover .lane-link')
  await expect(lanes).toHaveCount(3)
  const numbers = (await lanes.allTextContents()).map(text => text.match(/#(\d+)/)[1])
  const linked = page.locator('.sector-spot.linked')
  await expect(linked).toHaveText(numbers)
  const pin = await page.locator('.unit-pin').boundingBox()
  for (const tag of await linked.all()) {
    const b = await tag.boundingBox()
    expect(Math.hypot(b.x + b.width / 2 - pin.x - pin.width / 2, b.y + b.height / 2 - pin.y - pin.height / 2))
      .toBeGreaterThanOrEqual(24)
    await tag.click({ trial: true })
  }
  await page.keyboard.press('Escape')
  await page.locator('.review-front').click()
  const history = page.locator('.front-history')
  const input = history.locator('input[type=date]')
  const requested = '2000-01-25'
  const pending = Promise.withResolvers()
  let count = 0
  await page.route(url => url.pathname.endsWith('/front-deployments') && url.searchParams.get('date') === requested,
    async route => {
      count++
      await pending.promise
      await route.continue()
    })
  try {
    const slider = history.getByRole('slider')
    await slider.evaluate(el => {
      el.value = '24'
      el.dispatchEvent(new Event('input'))
    })
    await expect(history.locator('.scrub-date')).toHaveText(requested)
    await expect(slider).toHaveAttribute('aria-valuetext', requested)
    await expect(history.locator('time')).toHaveAttribute('datetime', date)
    await expect(history).toHaveAttribute('aria-busy', 'false')
    expect(count).toBe(0)
    await slider.dispatchEvent('pointercancel')
    await expect(history.locator('.scrub-date')).toHaveCount(0)
    await expect(slider).toHaveValue('31')
    await input.fill(requested)
    await expect(history).toHaveAttribute('aria-busy', 'true')
    await input.dispatchEvent('change')
    await expect(input).toHaveValue(requested)
    await expect(history.locator('time')).toHaveAttribute('datetime', date)
  } finally {
    pending.resolve()
  }
  await expect(history).toHaveAttribute('aria-busy', 'false')
  await expect(history.locator('time')).toHaveAttribute('datetime', requested)
  await expect(history.getByRole('status')).toHaveCount(0)
  expect(count).toBe(1)
})

for (const [width, height] of [[320, 568], [390, 844]]) {
  test('picking a hidden unit reveals its marker and position on a ' + width + 'px phone', async ({ page, request }) => {
    test.setTimeout(120000)
    const id = await prepareFront(page, request, region)
    await page.setViewportSize({ width, height })
    await page.goto('/')
    await page.locator('.map-layers > summary').click()
    await page.getByLabel('Zoom to front', { exact: true }).selectOption(id)
    const key = page.locator('.front-key .unit-list')
    await expect(key).toBeVisible({ timeout: 30000 })
    const counters = page.locator('.unit-counter')
    const codes = () => counters.evaluateAll(buttons => buttons.flatMap(button =>
      button.title.split('\n').slice(0, -1).map(label => label.split(' · ')[0])))
    const all = await codes()
    await page.locator('.maplibregl-ctrl-zoom-in').click()
    await expect.poll(async () => (await codes()).length).toBeLessThan(all.length)
    await key.click()
    const panel = page.locator('.front-popover')
    const shown = await codes()
    const target = (await panel.locator('.roster button').allTextContents()).find(code => !shown.includes(code))
    expect(target).toBeTruthy()
    await panel.locator('.roster button').filter({ hasText: target }).click()
    await expect(panel.locator('h3 span')).toHaveText(target)
    const active = page.locator('.unit-counter[aria-pressed=true]')
    await expect(active).toHaveCount(1)
    await expect(active).toBeInViewport({ ratio: 1 })
    expect((await active.getAttribute('title')).split(' · ')[0]).toBe(target)
    const marker = await active.boundingBox(), sheet = await panel.boundingBox()
    expect(sheet.y + sheet.height <= marker.y || marker.y + marker.height <= sheet.y).toBe(true)
    const pin = page.locator('.unit-pin')
    await expect(pin).toBeInViewport({ ratio: 1 })
    await expect.poll(() => pin.evaluate(node => {
      const b = node.getBoundingClientRect()
      const hit = document.elementFromPoint(b.x + b.width / 2, b.y + b.height / 2)
      return !!hit && !hit.closest('.sector-spot,.unit-counter,.front-popover,.map-toolbar,.map-footer')
    })).toBe(true)
    await page.keyboard.press('Escape')
    await expect(key).toBeFocused()
  })
}

test('the atlas attributes coalition forces to their countries even on a narrow phone', async ({ page, request }) => {
  test.setTimeout(120000)
  const id = await prepareFront(page, request, 'CD-NK')
  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  await page.getByLabel('Zoom to front', { exact: true }).selectOption(id)
  const key = page.locator('.front-key .unit-list')
  await expect(key).toContainText('Uganda', { timeout: 30000 })
  await expect(key).toContainText('Rwanda')
  await key.click()
  const table = page.locator('.front-popover .partners')
  const rows = table.locator('tbody tr')
  await expect(rows).toHaveCount(2)
  expect((await rows.locator('th').allTextContents()).sort()).toEqual(['Rwanda', 'Uganda'])
  const counts = async row => (await row.locator('td').allTextContents()).map(s => Number(s.replace(/\D/g, '')))
  const a = await counts(rows.first()), b = await counts(rows.last())
  expect(a[0]).toBeGreaterThan(0)
  expect(b[0]).toBeGreaterThan(0)
  expect(await counts(table.locator('tfoot tr'))).toEqual(a.map((value, i) => value + b[i]))
  await page.setViewportSize({ width: 320, height: 640 })
  await expect(table).toBeVisible()
  await expect(key).toContainText('UGA+RWA')
  await expect(key).toHaveAccessibleName(/Uganda \+ Rwanda/)
  await expect.poll(() => page.locator('.front-popover').evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
})

test('a force without formation records stays aggregated at the edge of a region', async ({ page, request }) => {
  test.setTimeout(120000)
  const id = await prepareFront(page, request, 'AO-HUA')
  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  await page.getByLabel('Zoom to front', { exact: true }).selectOption(id)
  const unit = page.locator('.unit-counter').filter({ hasText: 'UNITA' })
  await expect(unit).toHaveCount(1, { timeout: 30000 })
  await page.getByRole('button', { name: 'Show front history' }).first().click()
  await expect(page.locator('.front-key')).toContainText('Sectors at the region’s edge')
  await expect(page.locator('.sector-spot').first()).toHaveAccessibleName(/Angola .+UNITA/)
  await unit.click()
  const detail = page.locator('.front-popover')
  await expect(detail).toContainText('Only the combined strength of this force is known.')
  await expect(detail).not.toContainText('Unit readiness')
})
