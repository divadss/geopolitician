import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { frontFrame } from '../src/front-layout.ts'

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
    sectors: [{ a: .6, b: .2, hours: 2 }, { a: 1, b: 0 }] }
  expect(frontFrame(review, date, [row])).toBeUndefined()
  expect(frontFrame(review, row.on, [{ ...row, id: 'two' }])).toBeUndefined()
  expect(frontFrame(review, '2000-02-02', [{ ...row, on: '2000-02-02' }])).toBeUndefined()
  const { line } = frontFrame(review, row.on, [row]).marker.battles[0]
  expect(line).toMatchObject({ widthKm: 30, bearing: 90, hours: [2,0], on: row.on })
  expect(line.lanes[0]).toBeCloseTo(.7)
  expect(line.lanes[1]).toBe(1)
})

test('deployment API returns the selected day and sides, with no future or foreign branch data', async ({ request }) => {
  test.setTimeout(120000)
  const { branchId: branch } = await advance(request)
  const load = (params = {}) => request.get(world + '/front-deployments', { params: { date, branch, regions: region, ...params } })
  expect((await load({ branch: randomUUID() })).status()).toBe(404)
  expect((await load({ date: '2999-12-01' })).status()).toBe(404)
  expect(await (await load({ regions: 'missing' })).json()).toEqual([])
  const rows = await (await load()).json()
  expect(rows).toHaveLength(1)
  const front = rows[0]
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
  const same = front.left.units.find(u => u.position.previous)
  expect(previous.left.units.find(u => u.formation === same.formation && u.country === same.country).position.point)
    .toEqual(same.position.previous)
})

test('the atlas loads units at high zoom, drills down by keyboard and replays the front without advancing the clock', async ({ page, request }) => {
  test.setTimeout(180000)
  const snapshot = await advance(request)
  const opening = await (await request.get(world, { params: { date: '2000-01-01' } })).json()
  const marker = opening.battleMarkers.find(m => m.territory.id === region)
  const id = marker.battles[0].id
  // The shared observer suite may already be months ahead. Only annual
  // snapshots exist, so pin the map to a real daily report for this test.
  if (snapshot.date !== date) {
    const rows = await (await request.get(world + '/front-deployments', {
      params: { date, branch: snapshot.branchId, regions: region },
    })).json()
    const frame = frontFrame({ id, region: marker.territory, openedOn: rows[0].openedOn, through: date }, date, rows)
    await page.route(url => url.pathname === world, async route => {
      const url = new URL(route.request().url())
      url.searchParams.delete('fromView')
      url.searchParams.delete('since')
      const response = await route.fetch({ url: url.href })
      const data = await response.json()
      await route.fulfill({ response, json: { ...data, date, battleMarkers: [frame.marker] } })
    })
  }
  const calls = [], errors = []
  page.on('pageerror', e => errors.push(e.message))
  page.on('request', r => {
    const url = new URL(r.url())
    if (url.pathname.endsWith('/commands') || url.pathname.endsWith('/front-deployments')) calls.push(url)
  })
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'en', theme: 'light', reduced: true, tourDone: true }))
  })
  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  const jump = page.getByLabel('Zoom to front', { exact: true })
  await expect(jump).toBeVisible({ timeout: 30000 })
  const units = page.locator('.unit-counter')
  await expect(units).toHaveCount(0)
  expect(calls).toEqual([])
  await jump.selectOption(id)
  const chosen = units.filter({ hasText: 'ETH' }).first()
  await expect(chosen).toBeVisible({ timeout: 30000 })
  expect(calls.some(url => url.searchParams.get('date') === date && url.searchParams.get('regions')?.includes(region))).toBe(true)
  await expect(page.locator('.sector-spot').first()).toBeVisible()
  await expect(page.locator('.front-key .unit-list')).toBeVisible()
  const metric = page.getByLabel('Indicator on unit counters')
  await metric.selectOption('readiness')
  await expect(chosen).toHaveAttribute('title', /Unit readiness \d+%/)
  await metric.selectOption('supply')
  await expect(chosen).toHaveAttribute('title', /Supply coverage for this side \d+%/)
  await metric.selectOption('fighting')
  await chosen.press('Enter')
  const popover = page.locator('.front-popover')
  await expect(popover).toBeFocused()
  await expect(popover).toContainText('Personnel present')
  await expect(popover).toContainText('Unit readiness')
  await expect(popover).toContainText('Supply coverage')
  await popover.locator('.lane-link').first().click()
  await expect(popover.getByRole('heading', { name: /Front sector \d/ })).toBeVisible()
  await expect(page.locator('.unit-counter.linked').first()).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(popover).toHaveCount(0)
  await expect(chosen).toBeFocused()
  await page.getByRole('button', { name: 'Show front history' }).click()
  const history = page.locator('.front-history')
  await expect(history).toBeVisible()
  await history.getByRole('button', { name: 'Previous day' }).click()
  await expect(history.locator('input[type=date]')).toHaveValue('2000-01-31')
  await expect(history.getByRole('status')).toHaveCount(0)
  await expect(page.locator('.military-marker,.journey-marker,.impact-marker')).toHaveCount(0)
  await chosen.click()
  await expect(popover.locator('header')).toContainText('2000-01-31')
  const posting = await popover.locator('h3 span').innerText()
  await history.getByRole('button', { name: 'Play front history' }).click()
  await expect(history.locator('input[type=date]')).toHaveValue(date)
  await expect(history.getByRole('status')).toHaveCount(0)
  await expect(popover.locator('header')).toContainText(date)
  await expect(popover.locator('h3 span')).toHaveText(posting)
  await history.getByRole('button', { name: 'Previous day' }).click()
  await expect(popover.locator('header')).toContainText('2000-01-31')
  await expect(popover.locator('h3 span')).toHaveText(posting)
  await popover.locator('.lane-link').first().click()
  await history.getByRole('button', { name: 'Next day' }).click()
  await expect(popover.locator('header')).toContainText(date)
  await expect(popover.locator('h3')).toContainText('Front sector')
  await history.getByRole('button', { name: 'Exit front history' }).click()
  await expect(history).toHaveCount(0)
  await expect(chosen).toBeVisible()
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
  await page.setViewportSize({ width: 390, height: 844 })
  await page.locator('.map-layers > summary').click()
  await jump.selectOption(id)
  await expect(page.locator('.map-layer-options')).not.toBeVisible()
  await expect(units.first()).toBeVisible()
  const grouped = units.filter({ hasText: '×' }).first()
  await expect(grouped).toBeVisible()
  const members = Number((await grouped.locator('.unit-code span').innerText()).split('×').at(-1))
  await grouped.click()
  await expect(popover.locator('.stack button')).toHaveCount(members)
  const first = popover.locator('.stack button').first()
  const code = await first.locator('b').first().innerText()
  await first.click()
  await expect(popover.locator('h3 span')).toHaveText(code)
  await popover.getByRole('button', { name: 'Grouped units' }).click()
  await expect(popover.locator('.stack button')).toHaveCount(members)
  await page.keyboard.press('Escape')
  await page.locator('.front-key .unit-list').click()
  await expect(popover).toContainText('Units on this front')
  expect(await popover.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await page.keyboard.press('Escape')
  await page.locator('.map-layers > summary').click()
  await page.getByRole('checkbox', { name: 'Units at high zoom' }).uncheck()
  await expect(units).toHaveCount(0)
  await expect(page.locator('.front-key')).toHaveCount(0)
  expect(calls.some(url => url.pathname.endsWith('/commands'))).toBe(false)
  expect(errors).toEqual([])
})
