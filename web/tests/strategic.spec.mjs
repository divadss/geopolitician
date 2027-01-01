import { expect, test } from '@playwright/test'
import { chooseAdditionalSection } from './territory-fixture.mjs'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { hasAmmunitionReports, locateReport, positionBadges, situationPoints } from '../src/strategic-map.ts'
import { leadingTransfers, transferRoutes, warehouseVisible } from '../src/logistics.ts'
import { overlaps } from '../src/front-layout.ts'
import startServer from './start-server.mjs'
import { mergeView } from '../src/live-view.ts'

const north = { id: 'B', longitude: 130, latitude: 38 }
const south = { id: 'A', longitude: 137, latitude: 26 }
const atlas = new Map([
  ['A', { country: south }],
  ['B', { country: north }],
  ['a1', { country: south, region: { id: 'a1', longitude: 139, latitude: 28 } }],
  ['b1', { country: north, region: { id: 'b1', longitude: 128, latitude: 35 } }],
])
const status = { countryId: 'B', alert: 2, available: true, pledged: true }
const supply = { countryId: 'A', regionId: 'b1', tons: 5, incidents: 1, on: '2000-01-03' }
const atSea = { from: 'a1', to: 'b1', progress: .4 }
const empty = { smallArms: 0, tank: 0, tube: 0, rocket: 0, aviation: 0 }
const depot = {
  owner: 'A', enemy: 'B', regionId: 'b1', eventId: 'depot', on: '2000-01-03',
  moved: 0, disabled: 0, blocked: 0, evacuated: empty, destroyed: empty, captured: empty, abandoned: empty,
}
const hit = { eventId: 'hit', actor: 'A', other: 'B', regionId: 'b1', intercepted: false }
const situation = {
  countries: [status],
  reports: [hit, { ...hit, eventId: 'stopped', intercepted: true }],
  areas: [{ countryId: 'B', regionId: 'b1', contamination: .4 }],
  losses: [supply, { ...supply, regionId: null, atSea, shipment: true }],
}

test('national interceptions stay separate from the recovery region and from ships at sea', () => {
  const points = situationPoints(situation, atlas, true, true)
  expect(points).toHaveLength(3)
  const country = points.find(p => p.status)
  expect(country.position).toEqual([130, 38])
  expect(country.reports.map(r => r.eventId)).toEqual(['stopped'])
  expect(country.area).toBeUndefined()
  const region = points.find(p => p.area)
  expect(region.position).toEqual([128, 35])
  expect(region.reports).toEqual([hit])
  expect(region.losses).toEqual([supply])
  const ship = points.find(p => p.sea)
  expect(ship.position[0]).toBeGreaterThan(128)
  expect(ship.position[0]).toBeLessThan(139)
  expect(ship.region).toBeUndefined()
  const losses = situationPoints(situation, atlas, false, true)
  expect(losses.every(p => !p.status && !p.area && !p.reports.length)).toBe(true)
  expect(situationPoints(situation, atlas, true, false).every(p => !p.losses.length)).toBe(true)
  expect(situationPoints(situation, atlas, false, false)).toEqual([])
})

test('depot changes share one regional marker, with separate conventional and nuclear layers', () => {
  const transfer = { ...depot, eventId: 'transfer', on: '2000-01-02', moved: 3, destination: 'a1' }
  const sealed = { ...depot, eventId: 'sealed', blocked: 1 }
  const rounds = { ...depot, captured: { ...empty, tube: 1 } }
  const data = { countries: [], losses: [], reports: [], areas: [], depotReports: [transfer, sealed, rounds] }
  expect(hasAmmunitionReports(data)).toBe(true)
  expect(hasAmmunitionReports({ ...data, depotReports: [transfer, sealed] })).toBe(false)
  const both = situationPoints(data, atlas, true, true)
  expect(both).toHaveLength(1)
  expect(both[0].key).toBe('b1')
  expect(both[0].depots).toEqual([sealed, rounds, transfer])
  expect(locateReport(both, { kind: 'store', id: 'b1' })).toBe(both[0])
  const ammo = situationPoints(data, atlas, false, true)
  expect(ammo[0].depots).toEqual([rounds])
  expect(locateReport(ammo, { kind: 'depot', id: 'depot' })).toBe(ammo[0])
  expect(locateReport(ammo, { kind: 'store', id: 'b1' })).toBeUndefined()
  expect(situationPoints(data, atlas, true, false)[0].depots).toEqual([sealed, transfer])
  expect(situationPoints(data, atlas, false, false)).toEqual([])
  expect(situationPoints({ ...data, depotReports: [{ ...rounds, regionId: '?' }] }, atlas, true, true)).toEqual([])
})

test('military logistics preserves off-map reserves, shared anchors and zoom-dependent alerts', () => {
  const field = { owner: 'A', role: 'Field', regionId: 'a1', status: 'Operational' }
  const national = { ...field, role: 'National', regionId: '' }
  const cut = { ...field, owner: 'B', status: 'CutOff' }
  const routine = { ...depot, stage: 'Expired', destroyed: { ...empty, tube: 3 } }
  const data = { countries: [], losses: [], areas: [], reports: [], depotReports: [routine],
    logistics: { depots: [field, cut, national, { ...field, regionId: '' }], transfers: [] } }
  expect(hasAmmunitionReports(data)).toBe(false)
  expect(situationPoints(data, atlas, true, true)).toEqual([])
  const points = situationPoints(data, atlas, false, false, true)
  expect(points).toHaveLength(2)
  expect(locateReport(points, { kind: 'warehouse', id: 'a1' }).warehouses).toEqual([cut, field])
  expect(locateReport(points, { kind: 'warehouse', id: 'A' }).region).toBeUndefined()
  expect(warehouseVisible(field, 3)).toBe(false)
  expect(warehouseVisible(field, 5)).toBe(true)
  const badges = positionBadges(points, () => ({ x: 200, y: 170 }), 480, 360, [], 2)
  expect(badges.map(m => m.depot)).toEqual([cut, national])
  expect(overlaps(badges[0], badges[1])).toBe(false)
})

test('military logistics keeps crowded labels clear of arrows and panels across row boundaries', () => {
  const field = { owner: 'A', role: 'Field', regionId: 'a1', status: 'Evacuating' }
  const [base] = situationPoints({ logistics: { depots: [field] } }, atlas, false, false, true)
  const points = Array.from({ length: 400 }, (_, i) =>
    ({ ...base, key: String(i), position: [(i * 43) % 390, (i * 29) % 844] }))
  const obstacles = [
    { x: 195, y: 680, width: 380, height: 330 },
    { x: 190, y: 31.9, width: 340, height: 40 },
    ...Array.from({ length: 12 }, (_, i) => ({ x: 175 + i, y: 64 * i + .1, width: 20, height: 20 })),
  ]
  const labels = positionBadges(points, ([x, y]) => ({ x, y }), 390, 844, obstacles, 6, '9', () => true)
  expect(labels.length).toBeGreaterThan(10)
  expect(labels[0].entry.key).toBe('9')
  for (const badge of labels) {
    expect(obstacles.some(other => overlaps(other, badge))).toBe(false)
    expect(labels.some(other => other !== badge && overlaps(other, badge))).toBe(false)
  }
})

test('logistics shipments cross the date line in one world copy and require known regional endpoints', () => {
  const places = new Map([
    ['west', { region: { longitude: 179, latitude: 10 } }],
    ['east', { region: { longitude: -179, latitude: 10 } }],
  ])
  const trip = { id: 'in-transit', from: 'west', to: 'east', progress: .25 }
  const transfers = [trip, { ...trip, from: '' }, { ...trip, to: 'missing' }, { ...trip, progress: 5 }]
  const routes = transferRoutes(transfers, places, ([lng, lat]) => ({ x: (lng + 182) * 40, y: lat }), -180, 400, 200)
  expect(routes).toHaveLength(1)
  expect(routes[0]).toMatchObject({ transfer: trip, from: { x: 40 }, to: { x: 120 }, at: { x: 60 } })
  const evacuation = { ...trip, kind: 'Evacuation', id: 'evacuation' }
  const reverse = { ...trip, from: 'east', to: 'west', id: 'reverse', progress: .75 }
  const visible = leadingTransfers([...transfers, evacuation, reverse].filter(t => places.has(t.to)))
  expect(visible).toEqual([evacuation, reverse])
  expect(leadingTransfers([trip, evacuation], trip.id)).toEqual([trip])
  const lanes = transferRoutes(visible, places, ([lng, lat]) => ({ x: (lng + 182) * 40, y: lat }), -180, 400, 200)
  expect(Math.abs(lanes[0].at.y - lanes[1].at.y)).toBeGreaterThan(10)
})

test('links from profiles locate the latest loss of the cargo owner and the specific incident', () => {
  const points = situationPoints({ ...situation, losses: [
    { ...supply, countryId: 'B', tons: 20, on: '2000-01-07' }, supply,
    { ...supply, on: '2000-01-04', regionId: null, atSea, shipment: true },
  ] }, atlas, true, true)
  expect(locateReport(points, { kind: 'loss', id: 'B' }).key).toBe('b1')
  expect(locateReport(points, { kind: 'loss', id: 'A' }).sea).toBe(true)
  expect(locateReport(points, { kind: 'status', id: 'B' }).key).toBe('B')
  expect(locateReport(points, { kind: 'report', id: 'hit' }).key).toBe('b1')
  expect(locateReport(points, { kind: 'report', id: 'stopped' }).key).toBe('B')
  expect(locateReport(points, { kind: 'report', id: 'missing' })).toBeUndefined()
})

test('incomplete positions never put a loss at the destination or an impact on the national centre', () => {
  const data = { countries: [], areas: [], reports: [{ ...hit, regionId: null }, { ...hit, regionId: '?' }],
    losses: [{ ...supply, atSea: { ...atSea, from: '?' } }, { ...supply, regionId: '?' }, { ...supply, regionId: null }] }
  expect(situationPoints(data, atlas, true, true)).toEqual([])
})

test('crowded markers respect army strengths and keep fixed geography in both levels of detail', () => {
  const points = situationPoints(situation, atlas, true, true)
  const project = () => ({ x: 200, y: 170 })
  const army = { ...project(), width: 82, height: 22 }
  const compact = positionBadges(points, project, 440, 350, [army], 3)
  expect(compact).toHaveLength(3)
  for (const badge of compact) {
    expect(badge.origin).toEqual(project())
    expect(badge.leader).toBe(false)
    expect(overlaps(army, badge, 3)).toBe(false)
    expect(compact.some(other => other !== badge && overlaps(other, badge))).toBe(false)
    expect(badge.compact).toBe(badge.entry.sea)
  }
  expect(positionBadges(points, project, 440, 350, [army], 5).every(b => !b.compact)).toBe(true)
  expect(positionBadges(points, project, 50, 50, [], 5)).toEqual([])
  expect(positionBadges(points, project, 440, 350, [], 5, 'b1')[0].entry.key).toBe('b1')
  const labels = positionBadges(points, project, 440, 350, [], 5, undefined, (_, y) => y < 170)
  expect(labels).toHaveLength(3)
  expect(labels.every(b => b.y >= 170)).toBe(true)
  expect(positionBadges(points, project, 440, 350, [], 5, undefined, () => true)).toHaveLength(3)
  const national = points.filter(p => p.status)
  const [offset] = positionBadges(national, project, 440, 350, [], 5, undefined, (_, y) => Math.abs(y - 170) < 40)
  expect(offset.y).toBe(127)
  expect(offset.leader).toBe(false)
})

test.describe('strategic atlas', () => {
  const use = { baseURL: 'http://127.0.0.1:5075', storageState: join(tmpdir(), 'strategy-' + randomUUID() + '.json') }
  let stop
  test.use(use)
  test.beforeAll(async () => {
    test.setTimeout(90000)
    stop = await startServer({ projects: [{ use }] })
  })
  test.afterAll(async () => { await stop?.() })
  test.afterEach(async ({ page }) => {
    // Opening a country or changing layers can start another live refresh.
    // Finish any fixture fetch before Playwright disposes the response.
    await page.unrouteAll({ behavior: 'wait' })
  })

  async function setupAtlas(page, language = 'en') {
    test.setTimeout(90000)
    await page.addInitScript(language => {
      localStorage.setItem('geo.atlas.v1', JSON.stringify({ language, theme: 'light', reduced: true, tourDone: true }))
    }, language)
  }

  test('opening warhead counts match each national ledger and the military panel links to the correct store', async ({ page, request }) => {
    await setupAtlas(page)
    const world = '/api/v1/worlds/world-2000'
    const { strategic } = await (await request.get(world)).json()
    const opening = { CHN: 232, FRA: 450, GBR: 240, IND: 8, ISR: 70, PAK: 8, RUS: 13188, USA: 10685 }
    expect(strategic.countries.map(c => c.countryId).sort()).toEqual(Object.keys(opening))
    for (const country of strategic.countries) {
      const { countryId } = country
      const amount = opening[countryId]
      expect(country).toMatchObject({ warheads: amount, accessible: amount, destroyed: 0 })
      const stores = strategic.stores.filter(s => s.countryId === countryId)
      expect(stores.reduce((total, store) => total + store.available, 0)).toBe(amount)
      expect(stores.every(s => Number.isInteger(s.available) && !s.sealed && !s.destroyed)).toBe(true)
    }

    const { nuclearAffairs } = await (await request.get(world + '/security?territory=USA&view=military')).json()
    const { inventory } = nuclearAffairs.doctrine
    expect(inventory).toMatchObject({ opening: opening.USA, used: 0, migrated: false })
    const stores = strategic.stores.filter(s => s.countryId === 'USA')
    expect(inventory.stores).toHaveLength(stores.length)
    for (const store of inventory.stores) {
      const { regionId, available, sealed, destroyed } = store
      expect(stores).toContainEqual(expect.objectContaining({ regionId, available, sealed, destroyed }))
    }
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
    await page.getByRole('button', { name: 'Military', exact: true }).click()
    const panel = page.getByRole('region', { name: 'Nuclear warheads', exact: true })
    await expect(panel.locator('header b')).toHaveText('10,685')
    await expect(panel.locator('.stock b')).toHaveText(['10,685', '0', '0'])
    await page.setViewportSize({ width: 360, height: 740 })
    await panel.locator('summary').click()
    await expect(panel.locator('.store')).toHaveCount(stores.length)
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    const first = inventory.stores[0]
    const link = panel.getByRole('button', { name: 'Show on map · ' + first.region, exact: true })
    await expect(link).toBeVisible()
    await page.getByRole('combobox', { name: 'Explore region' }).selectOption(first.regionId)
    await expect(panel.locator('header b')).toHaveText(first.available.toLocaleString('en'))
    await expect(panel.locator('.store')).toHaveCount(1)
    await expect(panel).not.toContainText('Opening estimate')
    await link.press('Enter')
    const report = page.getByRole('dialog', { name: 'Strategic reports' })
    await expect(report.getByRole('heading', { name: first.region, exact: true })).toBeVisible()
    await expect(report.locator('.warhead-store .stat b').first()).toHaveText(first.available.toLocaleString('en'))
    await expect(report).toBeFocused()
  })

  test('Czech inventory separates spent, destroyed, secured and dismantled warheads after migration', async ({ page }) => {
    await setupAtlas(page, 'cs')
    const world = '/api/v1/worlds/world-2000'
    await page.route(url => url.pathname === world + '/security' && url.searchParams.get('territory') === 'CHN', async route => {
      const response = await route.fetch()
      const profile = await response.json()
      const { doctrine, decisions } = profile.nuclearAffairs
      const { regionId, region } = doctrine.inventory.stores[0]
      const lastHit = '2000-01-01'
      const destination = doctrine.inventory.stores[1].regionId
      Object.assign(doctrine, { available: 205, sealed: 7, inTransit: 2, reserve: 214, lost: 11, retired: 2 })
      doctrine.inventory = { migrated: true, opening: 232, used: 5, legacyLost: 1, legacyUsed: 3, stores: [
        { regionId, region, available: 0, sealed: 7, blocked: true, securedOn: lastHit, destroyed: 10, lastHit, lastDestroyed: 4, lastSealed: 2 },
        { regionId: null, region: null, available: 205, sealed: 0, destroyed: 0, lastHit: null, lastDestroyed: 0, lastSealed: 0 },
      ], transfers: [{ eventId: 'trip', departed: lastHit, origin: regionId, destination, count: 2, updated: lastHit,
        paused: true, supervised: true, diverted: false, returning: true }] }
      decisions.push({ eventId: 'incident', on: lastHit, regionId, decision: 'Warheads destroyed',
        reason: 'Damage to a storage region', destroyed: 4, sealed: 2 })
      await route.fulfill({ response, json: profile })
    })
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption('CHN')
    await page.getByRole('button', { name: 'Diplomacie', exact: true }).click()
    const panel = page.getByRole('region', { name: 'Jaderné hlavice', exact: true })
    await expect(panel.locator('header b')).toHaveText('214')
    await expect(panel.locator('.stock b')).toHaveText(['205', '7', '11'])
    await expect(panel.locator('.stock')).toContainText('Ztraceno')
    await expect(panel.locator(':scope > .changes b')).toHaveText(['5', '2'])
    await expect(panel).toContainText('Z toho před převodem · Použito 3 · Ztraceno 1')
    await page.setViewportSize({ width: 320, height: 660 })
    await panel.locator('summary').filter({ hasText: 'Na cestě · 2' }).click()
    await expect(panel.locator('details[open]')).toContainText('Čeká na průjezd · Mezinárodní dohled')
    await panel.locator('summary').filter({ hasText: 'Zásoby podle regionů' }).click()
    const first = panel.locator('details').last().locator('.store').first()
    await expect(first).toContainText('Zničeno 10')
    await expect(first).toContainText('Ztráta kontroly nad územím')
    await expect(first).toContainText('Zajištěno od 1. ledna 2000')
    await expect(first).toContainText('Poslední zásah · 1. ledna 2000 · Zničeno 4 · Zajištěno 2')
    const unknown = panel.locator('.store').last()
    await expect(unknown).toContainText('Neznámý region')
    await expect(unknown.getByRole('button')).toHaveCount(0)
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    const decisions = page.locator('.nuclear-affairs .minutes')
    await decisions.locator('summary').click()
    await expect(decisions).toContainText('Jaderné hlavice zničeny')
    await expect(decisions).toContainText('Zničeno 4 · Zajištěno 2')
  })

  test('public pledges, diplomacy and standing stocks are accessible on the map and on a narrow phone', async ({ page, request }) => {
    await setupAtlas(page)
    const world = '/api/v1/worlds/world-2000'
    const { strategic } = await (await request.get(world)).json()
    expect(strategic.countries.filter(c => c.pledged).map(c => c.countryId).sort()).toEqual(['CHN', 'IND'])
    expect(strategic.reports).toEqual([])
    for (const id of ['IND', 'CHN']) {
      const view = await (await request.get(world + '/security?territory=' + id)).json()
      expect(view.nuclearAffairs.doctrine.posture).toBe('No first use')
      expect(view.nuclearAffairs.doctrine.credibility).toBeLessThan(1)
      expect(strategic.countries.find(c => c.countryId === id).credibility).toBe(view.nuclearAffairs.doctrine.credibility)
      expect(view.nuclearAffairs.doctrine).not.toHaveProperty('regime')
      expect(view.nuclearAffairs.position.doctrine).toBeFalsy()
      expect(view.nuclearAffairs.decisions).toEqual([])
      const historical = await (await request.get(world + '/profile?territory=' + id + '&date=2000-01-01')).json()
      expect(historical.nuclearPolicy.openingPledge.on).toBe(view.nuclearAffairs.doctrine.pledgeOn)
      expect(new URL(historical.nuclearPolicy.openingPledge.url).hostname).toBe('digitallibrary.un.org')
    }
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    const layers = page.locator('.map-layers > summary')
    await layers.click()
    await page.getByLabel('Nuclear situation', { exact: true }).check()
    await page.getByLabel(/Ammunition losses/).check()
    await expect(page.getByText('No ammunition reports in the last seven days.')).toBeVisible()
    await layers.click()
    const india = page.locator('.strategic-marker.pledged').filter({ hasText: 'IND' })
    await expect(india).toHaveAccessibleName(/India.*No first use/)
    await expect(page.locator('.strategic-marker.pledged')).toHaveCount(2)
    await india.press('Enter')
    const report = page.getByRole('dialog', { name: 'Strategic reports' })
    await expect(report).toContainText('No first use')
    await expect(report).toContainText('Pledge credibility')
    await expect(report).toContainText('92 / 100')
    await expect(report).toContainText('A new regime may revise it.')
    await expect.poll(() => report.evaluate(panel => {
      const box = panel.getBoundingClientRect()
      return [...document.querySelectorAll('.strategic-marker')].some(marker => {
        const bounds = marker.getBoundingClientRect()
        return bounds.left < box.right && bounds.right > box.left && bounds.top < box.bottom && bounds.bottom > box.top
      })
    })).toBe(false)
    await page.keyboard.press('Escape')
    await expect(report).toBeHidden()
    await expect(india).toBeFocused()
    await india.click()
    // The map selects the country before its diplomatic profile arrives.
    const [profile] = await Promise.all([
      page.waitForResponse(response => {
        const url = new URL(response.url())
        return url.pathname === world + '/security' && url.searchParams.get('territory') === 'IND' &&
          url.searchParams.get('view') === 'diplomacy'
      }),
      report.getByRole('button', { name: /Diplomacy.*India/ }).click(),
    ])
    expect(profile.ok()).toBe(true)
    await expect(page.locator('.nuclear-affairs .doctrine')).toContainText('Pledge credibility')
    await page.getByRole('button', { name: 'Military', exact: true }).click()
    await expect(page.locator('.doctrine')).toContainText('Available reserve')
    const ammunition = page.locator('summary').filter({hasText:/^Ammunition stocks$/})
    await expect(ammunition).toBeVisible()
    await ammunition.click()
    const stores = page.getByRole('region', { name: 'Ammunition stocks' })
    await expect(stores).toContainText('Based on current forces and readiness.')
    await expect(stores.locator('.magazine')).toHaveCount(5)
    await expect(stores).not.toContainText('Lost today')
    await page.setViewportSize({ width: 360, height: 740 })
    await stores.locator('summary').first().click()
    await expect(stores.locator('details[open]')).toContainText('In transit')
    expect(await stores.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await page.getByRole('button', { name: /Show nuclear situation on the map/ }).click()
    await expect(report.getByRole('heading', { name: 'India' })).toBeVisible()
    await expect(report).toBeFocused()
    await report.getByRole('button', { name: 'Close' }).click()
    await page.locator('.strategic-key button').first().click()
    await report.getByRole('button', { name: /China.*No first use/ }).click()
    await expect(report.getByRole('heading', { name: 'China' })).toBeVisible()
    expect(await report.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await report.getByRole('button', { name: 'Close' }).click()
    await page.getByRole('button', { name: 'Hide strategic layers' }).click()
    await expect(page.locator('.strategic-marker')).toHaveCount(0)
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CHN')
    await chooseAdditionalSection(page, 'Diplomacy')
    await page.getByRole('button', { name: /Show nuclear situation on the map/ }).click()
    await expect(report.getByRole('heading', { name: 'China' })).toBeVisible()
  })

  test('mobile reports distinguish review from withdrawal and identify the owner of losses abroad', async ({ page }) => {
    await setupAtlas(page)
    // Exercise rare public states without creating a war or a regime change
    // in the shared test world. Simulation tests exercise the transitions.
    const rounds = { smallArms: 2.5, tank: .25, tube: .5, rocket: .3, aviation: .04 }
    // The undisturbed country would otherwise only expose a peacetime estimate.
    await page.route(url => url.pathname === '/api/v1/worlds/world-2000/security' &&
      url.searchParams.get('territory') === 'ERI' && url.searchParams.get('view') === 'military', async route => {
      const response = await route.fetch()
      const profile = await response.json()
      Object.assign(profile.ammunition, { estimated: false, lostToday: rounds, totalLost: rounds })
      await route.fulfill({ response, json: profile })
    })
    await page.addInitScript(() => {
      localStorage.setItem('worldsim.map.world-2000', JSON.stringify({ showStrategic: true, showAmmunition: true }))
    })
    await page.route(url => url.pathname === '/api/v1/worlds/world-2000', async route => {
      const url = new URL(route.request().url())
      url.searchParams.delete('fromView')
      url.searchParams.delete('since')
      const response = await route.fetch({ url: url.href })
      const snapshot = await response.json()
      const { countries, losses } = snapshot.strategic
      const on = snapshot.date
      Object.assign(countries.find(c => c.countryId === 'CHN'), { regimeChangedOn: on, reviewStarted: on, credibility: .48 })
      Object.assign(countries.find(c => c.countryId === 'IND'), { regimeChangedOn: on, pledged: false,
        credibility: null, statement: { on, decision: 'Pledge withdrawn' } })
      losses.push({ countryId: 'ERI', regionId: 'ET-TI', on, tons: 3.59, incidents: 2, shipment: false, rounds })
      await route.fulfill({ response, json: snapshot })
    })
    await page.setViewportSize({ width: 360, height: 740 })
    await page.goto('/')
    await page.locator('.strategic-key button').first().click()
    const report = page.getByRole('dialog', { name: 'Strategic reports' })
    await report.getByRole('button', { name: /China.*Pledge under review/ }).click()
    await expect(report).toContainText('48 / 100')
    await expect(report).toContainText('No first use')
    await expect(report).toContainText('Change of regime')
    await expect(page.locator('.strategic-marker.pledged.pending')).toHaveAccessibleName(/China/)
    await report.getByRole('button', { name: /All reports/ }).click()
    await report.getByRole('button', { name: /India.*Pledge withdrawn/ }).click()
    await expect(report).toContainText('Pledge withdrawn')
    await expect(report).not.toContainText('No recorded pledge')
    await expect(report).not.toContainText('Pledge credibility')
    await report.getByRole('button', { name: /All reports/ }).click()
    await report.getByRole('button', { name: /Tigray.*Destroyed ammunition/ }).click()
    await expect(report).toContainText(/3\.59\s*t/)
    await expect(report.locator('.loss-mix dd')).toHaveCount(5)
    await expect(report.locator('.loss-mix dd').last()).toHaveText(/40\s*kg/)
    expect(await report.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await report.getByRole('button', { name: /Ammunition stocks.*Eritrea/ }).click()
    await expect(page.getByRole('combobox', { name: 'Explore country' })).toHaveValue('ERI')
    const stocks = page.getByRole('region', { name: 'Ammunition stocks' })
    await expect(stocks).toContainText(/Lost today\s*3\.59\s*t/)
    await stocks.getByRole('button', { name: /Show latest loss on the map/ }).click()
    await expect(report).toContainText(/Tigray/)
    await expect(report).toContainText(/3\.59\s*t/)
  })

  test('Czech military logistics links a mobile depot to its transfers, inspections and released stock', async ({ page }) => {
    await setupAtlas(page, 'cs')
    await page.addInitScript(() => {
      localStorage.setItem('worldsim.map.world-2000', JSON.stringify({
        showMilitary: false, showMilitaryAirfields: false, showMilitaryPorts: false, showBattles: false,
        showStrategic: false, showAmmunition: false, showLogistics: false,
      }))
    })
    await page.route(url => url.pathname === '/api/v1/worlds/world-2000', async route => {
      const url = new URL(route.request().url())
      url.searchParams.delete('fromView')
      url.searchParams.delete('since')
      const response = await route.fetch({ url: url.href })
      const snapshot = await response.json()
      const owner = 'ETH', from = 'ET-TI', to = 'ET-AM'
      const stock = { ...empty, tank: 2, smallArms: 5.5 }
      const rounds = { ...empty, rocket: 1.5 }
      const node = { owner, role: 'Regional', regionId: to, status: 'Shortage', stock, capacity: 24,
        condition: .8, coverage: .48, shortageDays: 2, incoming: 1.5, pending: 0, abandoned: 0, building: false }
      snapshot.strategic.logistics = {
        depots: [node, { ...node, role: 'Field', regionId: from, incoming: 0, status: 'Evacuating' },
          { ...node, role: 'National', regionId: '', status: 'Operational', shortageDays: 0, incoming: 0 }],
        transfers: [{ owner, from, to, id: 'shipment', departed: snapshot.date, kind: 'Evacuation',
          progress: .4, rounds, warheads: 0, status: 'Diverted' }],
      }
      const overrun = { ...depot, owner: 'ERI', enemy: owner, regionId: from, on: snapshot.date }
      snapshot.strategic.depotReports = [
        { ...overrun, eventId: 'review', stage: 'Overrun', pending: rounds },
        { ...overrun, eventId: 'credit', stage: 'Released', captured: { ...empty, rocket: .7 } },
      ]
      await route.fulfill({ response, json: snapshot })
    })
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    const layers = page.locator('.map-layers > summary')
    await layers.click()
    await page.getByLabel('Vojenská logistika', { exact: true }).check()
    await layers.click()
    const toggle = page.locator('.strategic-key button').filter({ hasText: 'Vojenská logistika' })
    await toggle.click()
    const dialog = page.getByRole('dialog', { name: 'Vojenská logistika' })
    await expect(dialog.locator('.depot-row')).toHaveCount(3)
    await dialog.locator('.selectors select').last().selectOption('Evacuating')
    await expect(dialog.locator('.depot-row')).toHaveCount(1)
    await dialog.locator('.depot-row').click()
    await expect(dialog.locator('.warehouse')).toContainText(/7,5\s*t\s*\/\s*24\s*t/)
    await expect(dialog.locator('.warehouse')).toContainText(/Pokrytí zásobování\s*48\s*%/)
    await expect(dialog.locator('.shipment')).toContainText(/Přesměrováno.*40\s*%/)
    await expect(dialog).toContainText(/Předáno ke kontrole\s*1,5\s*t/)
    await expect(dialog).toContainText(/Uvolněno k použití\s*0,7\s*t/)
    const marker = page.locator('.strategic-marker[data-depot=Evacuating][aria-pressed=true]')
    await expect(marker).toHaveAccessibleName(/Polní sklad.*Evakuace/)
    await expect(page.locator('.cargo-route[data-state=Diverted]')).toHaveCount(1)
    await expect(page.locator('.cargo-route.flowing')).toHaveCount(0)
    await page.setViewportSize({ width: 360, height: 740 })
    expect(await dialog.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await dialog.locator('.shipment button').click()
    await expect(dialog.locator('.warehouse')).toContainText('Regionální sklad')
    await expect(dialog.locator('.warehouse')).toContainText(/Munice na cestě\s*1,5\s*t/)
    await expect(page.locator('.cargo-route circle')).toBeInViewport()
    await expect(dialog.locator('.shipment button')).toBeInViewport()
    // Resizing an open route must not leave the arrow under the bottom sheet.
    await page.setViewportSize({ width: 1440, height: 900 })
    const arrow = page.locator('.cargo-route circle')
    await expect.poll(async () => (await arrow.boundingBox())?.x ?? 0).toBeGreaterThan(400)
    await page.setViewportSize({ width: 390, height: 844 })
    await expect.poll(async () => {
      const box = await arrow.boundingBox()
      return !!box && box.x >= 0 && box.x + box.width <= 390 && box.y > 0 &&
        box.y + box.height < (await dialog.boundingBox()).y
    }).toBe(true)
    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
  })

  test('Czech depot reports distinguish evacuation, destruction, capture and blocked warheads on mobile', async ({ page }) => {
    await setupAtlas(page, 'cs')
    await page.addInitScript(() => {
      localStorage.setItem('worldsim.map.world-2000', JSON.stringify({ showStrategic: true, showAmmunition: true }))
    })
    const world = '/api/v1/worlds/world-2000'
    await page.route(url => url.pathname === world, async route => {
      const url = new URL(route.request().url())
      url.searchParams.delete('fromView')
      url.searchParams.delete('since')
      const response = await route.fetch({ url: url.href })
      const snapshot = await response.json()
      const { stores } = snapshot.strategic
      const owner = 'CHN', enemy = 'IND'
      const [lost, origin, safe] = stores.filter(s => s.countryId === owner)
      const on = snapshot.date
      const fall = { ...depot, on, owner, enemy, regionId: lost.regionId }
      const move = { ...fall, regionId: origin.regionId, destination: safe.regionId }
      snapshot.strategic.depotReports = [
        { ...fall, disabled: 3, blocked: 2 },
        { ...fall, eventId: 'captured', destroyed: { ...empty, tube: 2 }, captured: { ...empty, tank: 1.5 },
          abandoned: { ...empty, smallArms: .04 } },
        { ...move, eventId: 'moved', moved: 4 },
        { ...move, eventId: 'evacuated', evacuated: { ...empty, aviation: 5 } },
      ]
      Object.assign(lost, { available: 0, sealed: 2, blocked: true, destroyed: 3, securedOn: on })
      await route.fulfill({ response, json: snapshot })
    })
    await page.route(url => url.pathname === world + '/security' && url.searchParams.get('territory') === 'IND' &&
      url.searchParams.get('view') === 'military', async route => {
      const response = await route.fetch()
      const profile = await response.json()
      profile.ammunition.estimated = false
      await route.fulfill({ response, json: profile })
    })
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    await page.locator('.strategic-key button').first().click()
    const dialog = page.getByRole('dialog', { name: 'Strategická hlášení' })
    await dialog.getByRole('button', { name: /Evakuace skladu/ }).click()
    await expect(dialog.locator('.depot-change')).toContainText(/Evakuovaná munice\s*5\s*t/)
    await expect(dialog.locator('.depot-change')).toContainText(/Evakuované hlavice\s*4/)
    await expect(dialog.locator('.depot-change')).not.toContainText('Ukořistěná munice')
    const destination = dialog.locator('.depot-change p button')
    const receivingRegion = await destination.innerText()
    await destination.click()
    await expect(dialog.locator('.warhead-store')).toBeVisible()
    await expect(dialog).toContainText(receivingRegion)
    await expect(dialog.locator('.depot-change')).toHaveCount(0)
    await dialog.getByRole('button', { name: /Všechna hlášení/ }).click()
    await dialog.getByRole('button', { name: /Obsazení skladu.*Čína.*Indie/ }).click()
    const change = dialog.locator('.depot-change')
    await expect(change).toHaveCount(1)
    await expect(dialog.getByRole('button', { name: /Armáda.*Čína/ })).toHaveCount(1)
    await expect(change).toContainText(/Ukořistěná munice\s*1,5\s*t/)
    await expect(change).toContainText(/Zničeno obránci\s*2\s*t/)
    await expect(change).toContainText(/Opuštěno\s*40\s*kg/)
    await expect(change).toContainText(/Znehodnocené hlavice\s*3/)
    await expect(change).toContainText(/Hlavice nedostupné oběma stranám\s*2/)
    await change.locator('summary').filter({ hasText: 'Ukořistěná munice' }).click()
    await expect(change.locator('details[open]')).toContainText(/Tanková munice\s*1,5\s*t/)
    await page.setViewportSize({ width: 360, height: 740 })
    expect(await dialog.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await change.getByRole('button', { name: /Armáda.*Indie/ }).click()
    const gains = page.locator('.depot-totals')
    await expect(gains).toContainText(/Ukořistěná munice\s*1,5\s*t/)
    await expect(gains.locator('button')).toHaveCount(1)
    await gains.getByRole('button', { name: /Ukořistěná munice/ }).click()
    await expect(change).toContainText('Obsazení skladu')
  })

  test('Czech reports distinguish a reciprocal agreement from a first-use pledge and translate international relief', async ({ page }) => {
    await setupAtlas(page, 'cs')
    const world = '/api/v1/worlds/world-2000'
    const title = "Arms limitation · People's Republic of China and India"
    await page.route(url => url.pathname === world, async route => {
      const url = new URL(route.request().url())
      url.searchParams.delete('fromView')
      url.searchParams.delete('since')
      const response = await route.fetch({ url: url.href })
      const snapshot = await response.json()
      const base = { countryId: 'CHN', regionId: null, causeId: null, date: snapshot.date }
      snapshot.events = [
        { ...base, id: 'accord', type: 'nuclear_accord', title, partnerCountryId: 'IND',
          explanation: 'Bilateral agreement · In force (simulated decision).' },
        { ...base, id: 'relief', type: 'emergency_relief', title: 'International medical relief delivered',
          explanation: 'International assistance funded 1,200 treatments.' },
        { ...base, id: 'depot', type: 'depot_overrun', title: 'Ammunition depot overrun', partnerCountryId: 'IND',
          explanation: 'Defenders destroyed 2 t. IND recovered 1.5 t. 0.04 t were abandoned.' },
        { ...base, id: 'secured', type: 'depot_overrun', title: 'Warhead store overrun', partnerCountryId: 'IND',
          explanation: '3 warheads disabled. 2 remain inaccessible to both sides.' },
        { ...base, id: 'inspection', type: 'depot_overrun', title: 'Ammunition depot overrun', partnerCountryId: 'IND',
          explanation: 'Defenders destroyed 2 t. IND is inspecting 1.5 t. 0.04 t were abandoned.' },
        { ...base, id: 'ready', type: 'depot_recovery', title: 'Captured ammunition released', partnerCountryId: 'IND',
          explanation: 'IND cleared 1.5 t of captured ammunition for use.' },
      ]
      await route.fulfill({ response, json: snapshot })
    })
    await page.route(url => url.pathname === world + '/security' && url.searchParams.get('territory') === 'CHN', async route => {
      const response = await route.fetch()
      const profile = await response.json()
      profile.nuclearAffairs.position.treaties.push({
        id: 'accord-fixture', name: title, status: 'In force', changedOn: '2000-01-01',
      })
      await route.fulfill({ response, json: profile })
    })
    await page.setViewportSize({ width: 1440, height: 900 })
    await page.goto('/')
    await page.locator('button[aria-controls="world-dispatches"]').click()
    const news = page.locator('#world-dispatches')
    const search = news.getByRole('searchbox')
    await search.fill('podařilo uhradit')
    await expect(news.locator('.dispatch-list button')).toContainText('Mezinárodní zdravotnická pomoc doručena')
    await search.fill('ukořistěná munice (Indie) 1,5')
    await expect(news.locator('.dispatch-list button')).toContainText('Obsazení muničního skladu')
    await search.fill('nedostupné oběma stranám')
    await expect(news.locator('.dispatch-list button')).toContainText('Obsazení skladu jaderných hlavic')
    await search.fill('předaná ke kontrole 1,5')
    await expect(news.locator('.dispatch-list button')).toContainText('Obsazení muničního skladu')
    await search.fill('uvolněno k použití 1,5')
    await expect(news.locator('.dispatch-list button')).toContainText('Ukořistěná munice uvolněna k použití')
    await search.fill('rozhodnutí v simulaci')
    await news.locator('.dispatch-filters select').first().selectOption('IND')
    const accord = news.locator('.dispatch-list button')
    await expect(accord).toContainText('Omezení výzbroje · Čína a Indie')
    await accord.click()
    await expect(page.locator('.cause p')).toHaveText('Dvoustranná dohoda · V platnosti (rozhodnutí v simulaci).')
    await page.getByRole('button', { name: 'Diplomacie', exact: true }).click()
    const affairs = page.locator('.nuclear-affairs')
    await expect(affairs.locator('.doctrine')).toContainText('Nepoužít jaderné zbraně jako první')
    await affairs.locator('summary').filter({ hasText: 'Rozhodnutí o smlouvách v simulaci' }).click()
    await expect(affairs).toContainText('Omezení výzbroje · Čína a Indie · V platnosti · 1. ledna 2000')
  })

  test('a live update and a dated recovery view agree with the confirmed fictional impact', async ({ page, request }) => {
    await setupAtlas(page)
    const lab = '/api/v1/worlds/m4-laboratory'
    const projection = lab + '?layers=0'
    const before = await request.get(projection)
    const start = await before.json()
    expect(start.strategic).toBeFalsy()
    const { csrfToken } = await (await request.get('/api/v1/session')).json()
    const month = await request.post(lab + '/commands', { data: { id: randomUUID(), kind: 'month' },
      headers: { 'X-WorldSim-CSRF': csrfToken } })
    expect(month.ok()).toBe(true)
    const update = await (await request.get(projection + '&since=' + before.headers()['x-view'],
      { headers: { 'X-Country-Fields': '1', 'X-Nested-Fields': '1' } })).json()
    expect(update.patch).toBe(before.headers()['x-view'])
    const snapshot = await (await request.get(lab)).json()
    expect(start.settledMonth).toBeFalsy()
    expect(snapshot.settledMonth).toBe('2000-01-01')
    expect(mergeView(start, update).settledMonth).toBe(snapshot.settledMonth)
    expect(mergeView(start, update).strategic).toEqual(snapshot.strategic)
    expect(snapshot.strategic.reports[0]).toMatchObject({ actor: 'ARV', other: 'LYD', intercepted: false, on: '2000-01-05' })
    expect(snapshot.strategic.areas).toHaveLength(1)
    expect((await (await request.get(lab + '?date=2000-01-01')).json()).strategic).toBeFalsy()

    await page.goto('/')
    await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
    await expect(page.getByTestId('simulation-date')).toHaveText('1 February 2000')
    const layers = page.locator('.map-layers > summary')
    await layers.click()
    const fallout = page.getByLabel('Radioactive contamination', { exact: true })
    await fallout.check()
    await expect(page.locator('.strategic-marker[data-kind="area"]')).toHaveAccessibleName(/Industrial Valley.*Contamination index/)
    await expect(page.locator('.strategic-marker[data-kind="impact"]')).toHaveCount(0)
    await fallout.uncheck()
    await page.getByLabel('Nuclear situation', { exact: true }).check()
    await layers.click()
    const impact = page.locator('.strategic-marker[data-kind="impact"]')
    await expect(impact).toHaveAccessibleName(/Industrial Valley.*Nuclear use confirmed/)
    await impact.click()
    const report = page.getByRole('dialog', { name: 'Strategic reports' })
    await expect(report).toContainText('Arvenia → Lydia')
    await expect(report).toContainText('Contamination index')
    await expect(report).toContainText('Recovery progress')
    await report.getByRole('button', { name: 'Show both countries' }).click()
    await expect(page.locator('.strategic-plane .guides path[stroke-dasharray]')).toHaveCount(1)
    await report.getByRole('button', { name: /Diplomacy.*Lydia/ }).click()
    await expect(page.locator('.nuclear-affairs')).toContainText('Humanitarian emergency')
  })
})
