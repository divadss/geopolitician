import { expect, test } from '@playwright/test'
import { locateReport, positionBadges, situationPoints, storageZoom } from '../src/strategic-map.ts'
import { overlaps } from '../src/front-layout.ts'

const country = { id: 'B', longitude: 130, latitude: 38 }
const atlas = new Map([
  ['B', { country }],
  ['north', { country, region: { id: 'north', longitude: 131, latitude: 39 } }],
  ['south', { country, region: { id: 'south', longitude: 129, latitude: 37 } }],
])
const store = { countryId: 'B', regionId: 'north', available: 4, sealed: 2, destroyed: 0 }
const gone = { ...store, regionId: 'south', available: 0, sealed: 0, destroyed: 7 }
const summary = { countryId: 'B', alert: 0, available: true, warheads: 6, accessible: 4, destroyed: 7 }
const data = { countries: [summary], reports: [], losses: [], areas: [], stores: [store, gone] }

test('regional stores appear only at close zoom and keep their owner when sharing a reporting area', () => {
  const loss = { countryId: 'A', regionId: 'north', on: '2000-01-03', tons: 2 }
  const report = { eventId: 'strike', actor: 'A', other: 'B', regionId: 'north' }
  const recovery = { countryId: 'B', regionId: 'north', eventId: 'strike' }
  const mixed = { ...data, losses: [loss], reports: [report], areas: [recovery] }
  const points = situationPoints(mixed, atlas, true, true)
  expect(points).toHaveLength(3)
  const north = locateReport(points, { kind: 'store', id: 'north' })
  expect(north.position).toEqual([131, 39])
  expect(north.stores).toEqual([store])
  expect(north.reports).toEqual([report])
  expect(north.losses).toEqual([loss])
  expect(locateReport(points, { kind: 'loss', id: 'A' })).toBe(north)
  expect(locateReport(points, { kind: 'report', id: 'strike' })).toBe(north)
  const south = locateReport(points, { kind: 'store', id: 'south' })
  expect(south.stores).toEqual([gone])
  const project = () => ({ x: 220, y: 170 })
  const obstacles = [{ x: 220, y: 170, width: 86, height: 24 }]
  const far = positionBadges(points, project, 440, 350, obstacles, storageZoom - .01, 'south')
  expect(far.map(b => b.entry.key)).toEqual(['north', 'B'])
  expect(far.every(b => !b.storage)).toBe(true)
  const close = positionBadges(points, project, 440, 350, obstacles, storageZoom, 'south')
  expect(close[0].entry).toBe(south)
  expect(close.filter(b => b.storage)).toHaveLength(2)
  for (const badge of close) {
    expect(overlaps(badge, obstacles[0])).toBe(false)
    expect(close.some(other => other !== badge && overlaps(other, badge))).toBe(false)
  }
  const [ammo] = situationPoints(mixed, atlas, false, true)
  expect(ammo.losses).toEqual([loss])
  expect(ammo.stores).toEqual([])
  expect(locateReport([ammo], { kind: 'store', id: 'north' })).toBeUndefined()
})

test('an empty or unlocated store never produces a marker at the country centre', () => {
  const points = situationPoints({ ...data, stores: [
    { ...store, regionId: null }, { ...store, regionId: '?' }, { ...gone, destroyed: 0 },
  ] }, atlas, true, false)
  expect(points).toHaveLength(1)
  expect(points[0].status).toBe(summary)
  expect(points[0].stores).toEqual([])
  expect(locateReport(points, { kind: 'store', id: 'B' })).toBeUndefined()
})

test('the atlas links national stocks to regional totals, damage and an empty store on mobile', async ({ page }) => {
  test.setTimeout(90000)
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'en', theme: 'light', reduced: true, tourDone: true }))
    localStorage.setItem('worldsim.map.world-2000', JSON.stringify({ showStrategic: true, showAmmunition: true }))
  })
  // Use two game-generated regions. Only the recorded balances and damage
  // are fixtures, and the shared simulation is never advanced.
  await page.route(url => url.pathname === '/api/v1/worlds/world-2000', async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url: url.href })
    const snapshot = await response.json()
    const { countries, stores } = snapshot.strategic
    const standing = countries.find(c => stores.filter(s => s.countryId === c.countryId).length >= 2)
    const countryId = standing.countryId
    const [first, second] = stores.filter(s => s.countryId === countryId)
    const on = snapshot.date
    const regionId = second.regionId
    snapshot.strategic = {
      countries: [{ ...standing, ...summary, countryId }], reports: [], areas: [],
      stores: [
        { ...store, countryId, regionId: first.regionId, lastHit: on, lastDestroyed: 0, lastSealed: 2, securedOn: on },
        { ...gone, countryId, regionId, lastHit: on, lastDestroyed: 3, lastSealed: 0 },
      ],
      losses: [{ countryId, regionId, on, shipment: false, incidents: 1, tons: 2,
        rounds: { smallArms: 2, tube: 0, rocket: 0, tank: 0, aviation: 0 } }],
    }
    await route.fulfill({ response, json: snapshot })
  })
  try {
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    await page.locator('.strategic-key button').first().click()
    const dialog = page.getByRole('dialog', { name: 'Strategic reports' })
    await expect(dialog.locator('.row')).toHaveCount(2)
    await expect(page.locator('.strategic-marker[data-store]')).toHaveCount(0)
    await dialog.locator('.row').filter({ hasText: 'Warheads 6' }).click()
    const total = dialog.locator('.warhead-total')
    await expect(total).toContainText(/Nuclear warheads\s*6/)
    await expect(total).toContainText(/Available\s*4/)
    await expect(total).toContainText(/Secured\s*2/)
    await expect(total).toContainText(/Destroyed\s*7/)
    await total.locator('summary').click()
    await expect(total.locator('.stock-link')).toHaveCount(2)
    await total.locator('.stock-link').filter({ hasNotText: 'Destroyed' }).click()
    const active = page.locator('.strategic-marker[data-kind="store"][aria-pressed=true]')
    await expect(active).toHaveAccessibleName(/Warheads 6.*Secured 2/)
    await expect(active).toHaveText('6')
    const warehouse = dialog.locator('.warhead-store')
    await expect(warehouse).toContainText(/Warheads isolated\s*2/)
    await expect(warehouse).toContainText('Secured since')
    await page.setViewportSize({ width: 360, height: 740 })
    await dialog.getByRole('button', { name: /All reports/ }).click()
    await dialog.locator('.row').filter({ hasText: 'Warheads 6' }).click()
    await total.locator('summary').click()
    await total.locator('.stock-link').filter({ hasText: 'Destroyed 7' }).click()
    const depleted = page.locator('.strategic-marker[data-store=depleted][aria-pressed=true]')
    await expect(depleted).toHaveAccessibleName(/Destroyed ammunition.*Warheads 0.*Destroyed 7/)
    await expect(depleted.locator('.vault')).toBeVisible()
    await expect(depleted.locator('.store-count')).toHaveText('0')
    await expect(warehouse).toContainText(/Total stock\s*0/)
    await expect(warehouse).toContainText(/Warheads destroyed\s*3/)
    await expect(dialog).toContainText(/Depot losses.*2\s*t/)
    expect(await dialog.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
  } finally {
    await page.unrouteAll({ behavior: 'wait' })
  }
})
