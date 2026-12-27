import { expect, test } from '@playwright/test'
import { atRegionEdge, clipFront, contactLines, fieldPaths, frontAxis, frontRegion, groupArmies, intensity,
  lakeIndex, onLand, sectorLines } from '../src/map-overlays.ts'
import { counterReading, describeUnit, overlaps, placeCounters, sideTotals } from '../src/front-layout.ts'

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

test('sector lines clip to their own region and skip holes and fully held areas', () => {
  expect(atRegionEdge([0, 0])).toBe(true)
  expect(atRegionEdge([1, 1])).toBe(true)
  expect(atRegionEdge([1, .99999])).toBe(false)
  expect(atRegionEdge([1, 0])).toBe(false)
  expect(atRegionEdge([])).toBe(false)
  const box = r => [[-r,-r],[r,-r],[r,r],[-r,r],[-r,-r]]
  const area = { properties: { id: 'plain' }, geometry: { type: 'Polygon', coordinates: [box(1),box(.2)] } }
  const lines = lanes => sectorLines([area], [{ territory: { id: 'plain', longitude: 0, latitude: 0 },
    battles: [{ line: { lanes, bearing: 0, widthKm: 333, intensity: 80 } }] }])
  expect(lines([0,0,0]).features).toHaveLength(0)
  expect(lines([1,1,1]).features).toHaveLength(0)
  const segments = lines([.5,.5,.5]).features[0].geometry.coordinates
  expect(segments.length).toBeGreaterThan(1)
  for (const [[x1,y1],[x2,y2]] of segments) {
    expect(x1).toBe(0)
    expect(x2).toBe(0)
    expect(y1).toBeGreaterThanOrEqual(-1)
    expect(y2).toBeLessThanOrEqual(1)
    expect(y1 * y2).toBeGreaterThan(0)
  }
})

test('sector lines preserve measured width, gaps in history and civilian exposure', () => {
  const area = { properties: { id: 'plain' }, geometry: { type: 'Polygon',
    coordinates: [[[-1,-1],[1,-1],[1,1],[-1,1],[-1,-1]]] } }
  const line = { bearing: 0, widthKm: 111, lanes: [.5,.5,.5], intensity: 30, exposure: 42,
    weekLine: { widthKm: 55.5, lanes: [.3,.3,.3] } }
  const rows = [{ territory: { id: 'plain', longitude: 0, latitude: 0 }, battles: [{ line }] }]
  expect(sectorLines([area], rows, 'month').features).toEqual([])
  expect(sectorLines([area], rows, 'week').features[0].geometry.coordinates[0][0][0]).toBeCloseTo(-.1)
  expect(sectorLines([area], rows, 'civil').features[0].properties.exposure).toBe(42)
  expect(fieldPaths(rows, 'operations')).toHaveLength(3)
  line.weekLine.lanes = [.49,.5,.5]
  expect(fieldPaths(rows, 'operations')).toEqual([])
})

test('sector lines only connect complete supply corridors across the date line', () => {
  const routes = [{ territory: { id: 'dest', longitude: -178, latitude: 4 },
    battles: [{ line: { routeA: ['depot', 'crossing'], routeB: ['dest'] } }] }]
  const lookup = id => ({ longitude: id === 'depot' ? 178 : 179, latitude: 4 })
  expect(fieldPaths(routes, 'supply', lookup)[0].geometry.coordinates).toEqual([[178,4],[179,4],[182,4]])
  expect(fieldPaths(routes, 'supply', id => id === 'crossing' ? undefined : lookup(id))).toEqual([])
})

test('front positions stay on their own land, excluding independent lakes and polygon holes', () => {
  const box = (w, e, s, n) => [[w,s], [e,s], [e,n], [w,n], [w,s]]
  const area = { properties: { id: 'plain' }, geometry: { type: 'Polygon',
    coordinates: [box(-1,1,-1,1),box(-.6,-.4,-.2,.2)] }, water: [[box(-.2,.3,-1,1)]] }
  const project = frontAxis({ longitude: 0, latitude: 0 }, { bearing: 0, widthKm: 222 })
  expect(project(.5, .5)).toEqual([0,0])
  const pieces = clipFront(area, [-1,0], [1,0])
  expect(pieces).toHaveLength(3)
  expect(pieces[0][1][0]).toBeCloseTo(-.6)
  expect(pieces[1][0][0]).toBeCloseTo(-.4)
  expect(pieces[1][1][0]).toBeCloseTo(-.2)
  expect(pieces[2][0][0]).toBeCloseTo(.3)
  const [x,y] = onLand(area, project, { depth: .5, along: .5 })
  expect(y).toBe(0)
  expect(x).toBeLessThan(-.2)
  expect(x).toBeGreaterThan(-.4)
  const narrow = { geometry: { type: 'MultiPolygon', coordinates: [[box(.25,.5,.5,.7)]] } }
  const nearby = onLand(narrow, project, { depth: .8, along: .5 })
  expect(nearby[0]).toBeLessThan(.5)
  expect(nearby[1]).toBeGreaterThanOrEqual(.5)
  const island = { geometry: { type: 'Polygon', coordinates: [box(.25, .26, .012, .018)] } }
  const anchor = onLand(island, project, { depth: .5, along: .5 })
  expect(anchor[0]).toBeGreaterThan(.25)
  expect(anchor[0]).toBeLessThan(.26)
  expect(anchor[1]).toBeCloseTo(.015)
  expect(onLand({ ...island, water: [[box(.24, .27, .01, .02)]] }, project, { depth: .5, along: .5 })).toBeUndefined()
  expect(onLand({ geometry: { type: 'MultiPolygon', coordinates: [] } }, project, { depth: .5, along: .5 })).toBeUndefined()
})

test('a lake crossing the date line preserves its island but excludes the surrounding water', () => {
  const shape = (...coordinates) => ({ properties: {}, geometry: { type: 'Polygon', coordinates } })
  const box = (west, east) => [[west,-1],[east,-1],[east,1],[west,1],[west,-1]]
  const water = lakeIndex([shape(box(179.4,-179.4), box(179.9,-179.9))])
  const region = shape(box(179, -179))
  const area = frontRegion(region, 179.75, water)
  const spans = clipFront(area, [179,0], [181,0])
  expect(spans).toHaveLength(3)
  expect(spans[1][0][0]).toBeCloseTo(179.9)
  expect(spans[1][1][0]).toBeCloseTo(180.1)
  const axis = frontAxis({ longitude: 180, latitude: 0 }, { bearing: 0, widthKm: 222 })
  expect(onLand(area, axis, { depth: .5, along: .5 })).toEqual([180,0])
  const west = frontRegion(region, -179.75, water)
  expect(clipFront(west, [-181,0], [-179,0])).toHaveLength(3)
  expect(clipFront(west, [-180.5,0], [-180.2,0])).toHaveLength(0)
})

test('a change of width or a subdivision is not an advance, and crossing water is clipped', () => {
  const area = { properties: { id: 'plain' }, geometry: { type: 'Polygon',
    coordinates: [[[-1,-1],[1,-1],[1,1],[-1,1],[-1,-1]]] },
    water: [[[[-.1,-1],[.1,-1],[.1,1],[-.1,1],[-.1,-1]]]] }
  const line = { bearing: 0, widthKm: 111, lanes: [.2,.2,.7,.7], hours: [0,5,12,0], intensity: 30,
    weekLine: { widthKm: 55.5, lanes: [.2,.7] } }
  const rows = [{ territory: { id: 'plain', longitude: 0, latitude: 0 }, battles: [{ line }] }]
  expect(fieldPaths(rows, 'operations', () => {}, [area])).toEqual([])
  expect(sectorLines([area], rows).features.map(f => f.properties.intensity).sort((a,b) => a-b)).toEqual([0,30,72])
  line.lanes = [.8,.2,.7,.15]
  const paths = fieldPaths(rows, 'operations', () => {}, [area])
  expect(paths.map(p => p.properties.side)).toEqual(['A','B'])
  for (const path of paths) {
    for (const [[a], [b]] of path.geometry.coordinates) expect(a * b).toBeGreaterThan(0)
  }
  line.weekLine.lanes = [.2,.5,.7]
  expect(fieldPaths(rows, 'operations')).toEqual([])
})

test('only the committed part of an identified unit is in contact or encircled', () => {
  const report = { id: 's', left: { name: 'first' }, right: { name: 'other' },
    sectors: [{ hours: 10 }, { hours: 0 }, { hours: 4, pocketA: 5 }] }
  const unit = { country: 'AB', formation: '01', present: 300, equipment: { MainBattleTanks: 1 },
    position: { first: 1, number: 7, strength: [80, 65] } }
  const left = describeUnit(unit, 'left', report)
  expect(left).toMatchObject({ code: 'AB 07', forward: 145, fighting: 65, trapped: 65, days: 5, echelon: 'Second line', symbol: 'infantry' })
  const right = describeUnit({ ...unit, mobility: 'Mechanized' }, 'right', report)
  expect(right).toMatchObject({ forward: 145, fighting: 65, trapped: 0, symbol: 'mechanized' })
  expect(left.id).not.toBe(right.id)
  const combined = describeUnit({ present: 220, position: { first: 0, strength: [] } }, 'right', report)
  expect(combined).toMatchObject({ code: 'other', forward: 0, fighting: 0, echelon: 'In reserve', symbol: 'aggregate' })
  report.right.name = 'Fictional group (FG)'
  expect(describeUnit(combined.unit, 'right', report).code).toBe('FG')
  report.right.name = 'Unidentified force'
  expect(describeUnit(combined.unit, 'right', report).code).toBe('Σ B')
})

test('front totals belong to the countries with troops present, including partners on quiet sectors', () => {
  const rows = [
    { side: 'left', unit: { country: 'A', present: 140 }, forward: 120, fighting: 100 },
    { side: 'left', unit: { country: 'B', present: 120 }, forward: 60, fighting: 0 },
    { side: 'left', unit: { country: 'A', present: 60 }, forward: 30, fighting: 20 },
    { side: 'right', unit: { country: null, present: 240 }, forward: 70, fighting: 20 },
  ]
  const name = id => id ? 'Country ' + id : 'Irregulars'
  expect(sideTotals(rows, 'left', name)).toEqual({
    label: 'Country A + Country B', compact: 'A+B', present: 320, forward: 210, fighting: 120,
    members: [
      { name: 'Country A', present: 200, forward: 150, fighting: 120 },
      { name: 'Country B', present: 120, forward: 60, fighting: 0 },
    ],
  })
  expect(sideTotals(rows, 'right', name)).toMatchObject({ label: 'Irregulars', present: 240 })
  expect(sideTotals(rows.slice(1, 2), 'left', name)).toMatchObject({ label: 'Country B', fighting: 0 })
  expect(sideTotals([], 'right', name)).toMatchObject({ label: 'Irregulars', members: [], present: 0 })
})

test('stack indicators weight by headcount and keep unknown readiness separate from zero', () => {
  const rows = [
    { fighting: 75, delivery: .42, unit: { present: 300, readiness: .8, position: { strain: .5 } } },
    { fighting: 25, delivery: .42, unit: { present: 100, readiness: 0, position: { strain: .3 } } },
  ]
  expect(counterReading(rows, 'fighting')).toBe(.25)
  expect(counterReading(rows, 'readiness')).toBeCloseTo(.6)
  expect(counterReading(rows, 'fatigue')).toBeCloseTo(.45)
  expect(counterReading(rows, 'supply')).toBe(.42)
  rows[1].unit.readiness = null
  expect(counterReading(rows, 'readiness')).toBeUndefined()
})

test('crowded counters preserve both sides, battle identity, membership and clear controls', () => {
  const items = Array.from({ length: 60 }, (_, i) => ({
    x: 138 + i%3, y: 170, id: String(i), battle: i%2 ? 'border' : 'lake', side: i < 40 ? 'left' : 'right',
    normal: { x: i < 40 ? -1 : 1, y: 0 },
  }))
  const bars = [{ x: 140, y: 40, width: 280, height: 80 }, { x: 100, y: 300, width: 200, height: 60 }]
  const boxes = placeCounters(items, 280, 330, bars)
  expect(boxes.flatMap(b => b.members).sort((a,b) => Number(a.id) - Number(b.id))).toEqual(items)
  expect(boxes.length).toBeLessThan(items.length)
  for (const a of boxes) {
    expect(new Set(a.members.map(m => m.battle + '/' + m.side)).size).toBe(1)
    expect(a.x - a.width / 2).toBeGreaterThanOrEqual(0)
    expect(a.x + a.width / 2).toBeLessThanOrEqual(280)
    for (const b of [...boxes, ...bars]) if (a !== b) expect(overlaps(a,b)).toBe(false)
  }
})

test('switching to indexed placement keeps exact offsets and groups at the density threshold', () => {
  const items = Array.from({ length: 47 }, (_, i) => ({
    x: 104.5 + 80 * (i % 5), y: 120.5 + 46 * (i % 7), id: String(i),
    battle: 'border', side: i % 2 ? 'left' : 'right', normal: { x: i % 2 ? -1 : 1, y: 0 },
  }))
  const bars = [{ x: 180, y: 40, width: 360, height: 80 }]
  const expected = placeCounters(items, 532.5, 510, bars)
  // Extra units at an existing anchor place last and introduce no new obstacles.
  const extras = Array.from({ length: 65 }, (_, i) => ({ ...items[0], id: String(i + items.length) }))
  for (const n of [1, extras.length]) {
    const indexed = placeCounters([...items, ...extras.slice(0, n)], 532.5, 510, bars)
    const original = indexed.map(b => ({ ...b, members: b.members.filter(m => +m.id < items.length) }))
    expect(original.filter(b => b.members.length)).toEqual(expected)
  }
})
