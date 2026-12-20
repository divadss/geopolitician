import { expect, test } from '@playwright/test'
import { contactLines, groupArmies, intensity } from '../src/map-overlays.ts'

test('fronts follow only shared land edges between opposing administrations', () => {
  function box(id, x) {
    return { properties: { id }, geometry: { type: 'Polygon',
      coordinates: [[[x,0],[x+1,0],[x+1,1],[x,1],[x,0]]] } }
  }
  const shapes = [box('west',0),box('centre',1),box('east',2),box('neutral',3)]
  const occupation = { regionId:'centre', sovereign:'home', controller:'other' }
  const home = id => id === 'neutral' ? 'third' : 'home'
  const first = contactLines(shapes, [occupation], home)
  expect(first.features[0].geometry.coordinates).toHaveLength(2)
  const advance = contactLines(shapes, [occupation, { ...occupation, regionId:'east' }], home)
  expect(advance.features[0].geometry.coordinates).toEqual([[[1,1],[1,0]]])
  expect(contactLines(shapes, [], home).features).toEqual([])
})

test('army clusters split with zoom and never inflate the displayed personnel', () => {
  const units = [{ x:10,y:15,personnel:300 }, { x:32,y:20,personnel:100 }, { x:140,y:30,personnel:90 }]
  const groups = groupArmies(units, r => r, 40)
  expect(groups.map(g => g.members.length)).toEqual([2,1])
  expect(groups.flatMap(g => g.members)).toEqual(units)
  expect(groupArmies(units, r => ({ x:4*r.x, y:4*r.y }), 40)).toHaveLength(3)
})

test('delivered volume drives intensity, even on a quiet route', () => {
  expect(intensity(0,0)).toBe(0)
  expect(intensity(0,17)).toBe(0)
  expect(intensity(25,100)).toBe(.5)
  expect(intensity(100,100)).toBe(1)
})

test('the atlas opens a group by keyboard and hides combat overlays with their layers', async ({ page }) => {
  test.setTimeout(110_000)
  const errors = []
  page.on('pageerror', e => errors.push(e.message))
  page.on('console', m => { if (m.type() === 'error') errors.push(m.text()) })
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ reduced: true, tourDone: true, language: 'en' }))
    const send = Worker.prototype.postMessage
    Worker.prototype.postMessage = function (message, ...options) {
      const payload = message?.data
      if (payload?.source === 'front-lines' && payload.data?.features) {
        window.edgeCount = payload.data.features[0]?.geometry.coordinates.length ?? 0
      }
      return send.call(this, message, ...options)
    }
  })
  await page.route(url => url.pathname === '/api/v1/worlds/world-2000', async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url:url.href })
    const world = await response.json()
    world.impacts = [{ territoryId:'CZ-10', on:world.date, kind:'air' }]
    world.battleMarkers = [{ id:'example', count:1, status:'Active',
      territory:{ id:'CZ-10', name:'Prague', longitude:14.42, latitude:50.08 },
      battles:[{ id:'example', war:'Example', status:'Active' }] }]
    world.constitution = { states: [], federations: [], processes: [], ...world.constitution, order: { governments:[], movements:[],
      zones:[{ region:'CZ-10', claims:[], demilitarized:false, sovereign:'CZE', controller:'SVK', share:.35, status:'Front', since:world.date }] } }
    await route.fulfill({ response, json:world })
  })
  await page.goto('/')
  const cluster = page.locator('.army-cluster').first()
  await expect(cluster).toBeVisible({timeout:40000})
  await cluster.focus()
  await cluster.press('Enter')
  const listing = page.locator('.unit-group')
  await expect(listing).toBeVisible()
  expect(await listing.locator(':scope > button').count()).toBeGreaterThan(1)
  await page.keyboard.press('Escape')
  await expect(listing).not.toBeVisible()
  await page.locator('.country-picker').selectOption('CZE')
  await page.locator('.locate-territory').click()
  const marker = page.locator('.impact-marker')
  await expect(marker).toHaveAccessibleName(/Air raid.*Prague/)
  await expect(page.locator('.front-share')).toHaveText('35%')
  await expect.poll(() => page.evaluate(() => window.edgeCount ?? 0), { timeout: 30000 }).toBeGreaterThan(0)
  await expect(page.locator('.map-canvas')).not.toHaveClass(/combat-motion/)
  await page.locator('.panel-close').first().click()
  await page.locator('.map-layers > summary').click()
  await page.getByLabel('Territorial control and administration').uncheck()
  await expect(page.locator('.front-share')).toHaveCount(0)
  await page.getByRole('checkbox', { name:'Active battles' }).uncheck()
  await expect(marker).toHaveCount(0)
  expect(errors).toEqual([])
})
