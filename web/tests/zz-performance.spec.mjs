import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { mergeView } from '../src/live-view.ts'
import { metrics, nationalMetric } from '../src/map-metrics.ts'

const path = '/api/v1/worlds/world-2000'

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
  await command('step')
  const reply = await request.get(conditional)
  const patch = await reply.json()
  expect(patch.patch).toBe(token)
  const full = await request.get(url)
  expect((await reply.body()).length).toBeLessThan((await full.body()).length)
  const restored = mergeView(basis, patch)
  expect(restored).toEqual(await full.json())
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
  expect((await request.get(path + '?layers=32')).status()).toBe(400)
})

test('compact map metrics match the full regional accounts for every region', async ({ request }) => {
  test.setTimeout(90000)
  const original = await (await request.get(path + '?regionalMetrics=true')).json()
  const regions = original.countries.flatMap(country => country.regions)
  expect(regions).toHaveLength(3470)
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

test('loads only visible atlas assets and shares an edition with the ranking table', async ({ page }) => {
  test.setTimeout(90000)
  const paths = []
  page.on('request', r => paths.push(new URL(r.url()).pathname))
  await page.goto('/')
  const badges = page.locator('.national-summary svg use')
  await expect(badges.first()).toBeAttached()
  await expect.poll(() => badges.first().evaluate(el => el.getBBox().width)).toBeGreaterThan(0)
  expect(paths.some(p => p.startsWith('/flags/catalog/'))).toBe(true)
  expect(paths.filter(p => p === '/flags/catalog.svg' || p === '/maps/relief.jpg' || p.startsWith('/maps/tiles/regions/'))).toEqual([])
  await page.getByRole('button', { name: 'Open ranking table' }).click()
  const table = page.getByRole('table', { name: 'Country rankings' })
  await expect(table).toBeVisible()
  expect(await table.locator('tbody tr').count()).toBeLessThan(45)
  expect(paths.filter(p => p.endsWith('/rankings'))).toHaveLength(1)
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
    const result = await route.fetch({ url: url.href })
    const world = await result.json()
    await route.fulfill({ response: result, json: { ...world, speed: 1, paused: false, dayProgress: 0 } })
  })
  await page.goto('/')
  const progress = page.locator('.clock-secondary progress')
  await expect(progress).toBeVisible()
  await page.evaluate(() => {
    window.ticks = 0
    window.optionWrites = 0
    new MutationObserver(list => { window.ticks += list.length })
      .observe(document.querySelector('.clock-secondary progress'), { attributes: true, attributeFilter: ['value'] })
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
  await expect.poll(() => page.evaluate(() => window.ticks)).toBeGreaterThan(hidden)
  await page.unrouteAll({ behavior: 'wait' })
})

test('recent views remain usable during cache eviction', async ({ request }) => {
  test.setTimeout(90000)
  const url = path + '?layers=0&date=2000-01-01'
  const first = await request.get(url)
  let token = first.headers()['x-view']
  const countries = (await first.json()).countries
  // Exceed the shared 96 MiB budget with distinct projections of one fixed date.
  for (const { id } of countries.slice(0, 54)) {
    const next = url + '&territory=' + encodeURIComponent(id)
    const result = await request.get(next + '&fromView=' + token)
    expect(result.ok(), id).toBe(true)
    token = result.headers()['x-view']
    expect((await request.get(next + '&since=' + token)).status(), id).toBe(304)
    await result.dispose()
  }
})
