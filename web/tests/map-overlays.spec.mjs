import { expect, test } from '@playwright/test'
import { atRegionEdge, clipFront, contactLines, deploymentEnd, fieldPaths, frontAxis, frontRegion, groupArmies, intensity,
  lakeIndex, onLand, regionInView, sectorLines } from '../src/map-overlays.ts'
import { counterReading, describeUnit, overlaps, placeCounters, sideTotals } from '../src/front-layout.ts'
import { controlReading, frontSurface } from '../src/front-surface.ts'
import { unitInk } from '../src/unit-colors.ts'
import { groupMarkers } from '../src/screen-index.ts'
import { RouteSource } from '../src/map-routes.ts'
import { borderFiles, changedBorders, changedCountries, holdings } from '../src/state-borders.ts'
import { atlasTransfers, mandateView, territoryAuthority } from '../src/map-sovereignty.ts'

test('a cession moves the profile and payment scope only on the effective date', () => {
  const players = new Set(['A', 'B'])
  const region = 'province'
  const transfer = { regionId: region, effectiveOn: '2000-06-01', recognizedTerritory: 'A', sovereign: 'C',
    accountingAuthority: 'C', administrator: 'C' }
  const world = { date: '2000-05-31', administration: [transfer], occupations: [], contestedControl: [] }
  const read = () => territoryAuthority(world, players, { id: 'A' }, region)
  expect(read()).toMatchObject({ sovereign: 'A', profile: 'A', treasury: 'A', protectedArea: true })
  world.date = transfer.effectiveOn
  expect(read()).toMatchObject({ sovereign: 'C', profile: undefined, predecessor: 'A', treasury: 'C', protectedArea: false })
  expect(territoryAuthority(world, players, { id: 'A' })).toMatchObject({ profile: 'A', treasury: 'A', protectedArea: true })
  Object.assign(transfer, { administrator: 'B', accountingAuthority: 'B', sovereign: 'B' })
  expect(read()).toMatchObject({ sovereign: 'B', profile: 'B', predecessor: 'A', treasury: 'B', protectedArea: true })
  expect(territoryAuthority(world, players, { id: 'C' }, region)).toMatchObject({
    profile: 'B', predecessor: undefined, treasury: 'B', protectedArea: true,
  })
})

test('occupation, competing claims and civil administration protect a region without annexing it', () => {
  const players = new Set(['A'])
  const region = 'province'
  const world = { date: '2000-05-31', administration: [], occupations: [], contestedControl: [] }
  const read = () => territoryAuthority(world, players, { id: 'C' }, region)
  const civilian = { sovereign: 'C', profile: undefined, treasury: 'C' }
  expect(read()).toMatchObject({ ...civilian, protectedArea: false })
  world.occupations = [{ regionId: region, since: world.date, sovereign: 'C', controller: 'A' }]
  expect(read()).toMatchObject({ ...civilian, protectedArea: true })
  world.occupations = []
  world.contestedControl = [{ regionId: region, since: world.date, claimants: ['C', 'A'] }]
  expect(read()).toMatchObject({ ...civilian, protectedArea: true })
  world.contestedControl = []
  world.administration = [{ regionId: region, effectiveOn: world.date, administrator: 'A', accountingAuthority: 'C' }]
  expect(read()).toMatchObject({ ...civilian, protectedArea: true })
  world.administration = [{ regionId: region, effectiveOn: world.date, administrator: 'C', accountingAuthority: 'A' }]
  expect(read()).toMatchObject({ ...civilian, treasury: 'A', protectedArea: true })
  world.administration = []
  expect(read()).toMatchObject({ ...civilian, protectedArea: false })
})

test('transfers replace both outlines while a new state needs only the former parent regions', () => {
  const box = (id, countryId, x) => ({ properties: { id, countryId, longitude: x + .5, latitude: .5 }, geometry: {
    type: 'Polygon', coordinates: [[[x,0],[x+1,0],[x+1,1],[x,1],[x,0]]],
  } })
  const a = box('a','X',0), b = box('b','X',1), c = box('c','Y',2), d = box('d','Z',3)
  const maps = borderFiles([a,b,c,d])
  const opening = [
    { id: 'X', longitude: 1, latitude: .5, regions: [a.properties,b.properties] },
    { id: 'Y', longitude: 2.5, latitude: .5, regions: [c.properties] },
    { id: 'Z', longitude: 3.5, latitude: .5, regions: [d.properties] },
  ]
  function changes(transfers) {
    const ids = changedCountries(opening, transfers)
    const outlines = changedBorders(new Map(ids.map(id => [id, maps.get(id)])), transfers).features
    const verticals = []
    for (const f of outlines) for (const arc of f.geometry.coordinates) for (let i=1;i<arc.length;i++) {
      const [x] = arc[i-1]
      if (x === arc[i][0]) verticals.push(x)
    }
    return { ids, verticals: verticals.sort() }
  }
  expect(changes([])).toEqual({ ids: [], verticals: [] })
  expect(changes([{ regionId: 'b', sovereign: 'Y' }])).toEqual({ ids: ['X','Y'], verticals: [0,1,3] })
  expect(changes([{ regionId: 'b', sovereign: 'new' }])).toEqual({ ids: ['X'], verticals: [0,1,2] })
  expect(changes(['a','b','c'].map(regionId => ({ regionId, sovereign: 'union' }))))
    .toEqual({ ids: ['X','Y'], verticals: [0,3] })
  const areas = (transfers, states) => holdings(opening, transfers, changedBorders(maps, transfers), r => r, states)
  const held = areas([{ regionId: 'b', sovereign: 'Y' }])
  expect(held.selection('X')).toEqual({ sovereign: 'X', areas: ['a'] })
  expect(held.selection('Y')).toEqual({ sovereign: 'Y', areas: ['b', 'c'] })
  expect(held.selection('Z')).toBeUndefined()
  expect(held.labels.get('X').longitude).toBe(.5)
  const absorbed = ['a', 'b'].map(regionId => ({ regionId, sovereign: 'Y' }))
  expect(areas(absorbed).labels.get('X')).toBeUndefined()
  const exchanged = areas([...absorbed, { regionId: 'c', sovereign: 'X' }])
  expect(exchanged.labels.get('X').longitude).toBe(2.5)
  expect(exchanged.labels.get('Y').longitude).toBe(1)
  const state = { id: 'new', regions: ['b'] }
  const formed = (...regions) => areas(regions.map(regionId => ({ regionId, sovereign: state.id })), [state])
  const single = formed('b')
  expect(single.replaced).toEqual(['X'])
  expect(single.labels.get('new')).toEqual({ longitude: 1.5, latitude: .5, width: 512 / 360 })
  expect(formed('b','c').labels.get('new')).toEqual({ longitude: 2, latitude: .5, width: 2 * 512 / 360 })
  // Two non-contiguous holdings must not make the name straddle foreign soil.
  expect(formed('b','d').labels.get('new')).toEqual(single.labels.get('new'))
  expect(formed('a','c','d').labels.get('new')).toEqual({ longitude: 3, latitude: .5, width: 2 * 512 / 360 })
  expect(formed('c').labels.get('new').longitude).toBe(2.5)
  expect(formed().labels.get('new')).toBeUndefined()
  expect(holdings(opening, [{ regionId: 'b', sovereign: 'new' }], { features: [] }, r => r, [state])
    .labels.get('new')).toBeUndefined()
  const united = areas(['a', 'b', 'c'].map(regionId => ({ regionId, sovereign: 'union' })))
  const unions = [{ id: 'union', members: ['X', 'Y'] }]
  for (const id of ['X', 'Y', 'union'])
    expect(united.selection(id, unions)).toEqual({ sovereign: 'union', areas: ['a', 'b', 'c'] })
  expect(united.selection('Z', unions)).toBeUndefined()
  expect(united.replaced).toEqual(['X', 'Y'])
  expect(united.labels.has('union')).toBe(false)
})

test('a state flag stays on sovereign land through occupation, expansion, a ceded capital and dissolution', () => {
  const areas = [{ id: 'island' }, { id: 'capital' }, { id: 'port' }]
  const [island, capital, port] = areas
  const origin = { id: 'A', regions: areas.slice(0, 2) }
  const neighbour = { id: 'B', regions: [port] }
  const state = { id: 'new', regions: ['capital'] }
  const entry = { id: state.id, regions: [] }
  const atlas = (...changes) => atlasTransfers([origin, neighbour], [state], changes)
  const occupied = { regionId: capital.id, administrator: 'B', sovereign: null }
  const takeIsland = { regionId: island.id, sovereign: state.id }
  const takePort = { regionId: port.id, sovereign: state.id }
  const cede = { regionId: capital.id, sovereign: 'A' }
  const expanded = atlas(takeIsland, takePort, occupied)
  expect(expanded.anchor(state)).toBe(capital)
  expect(expanded.regions(entry)).toEqual(areas)
  expect(expanded.regions(origin)).toEqual([])
  expect(expanded.regions(neighbour)).toEqual([])
  const relocated = atlas(takePort, cede)
  expect(relocated.anchor(state)).toBe(port)
  expect(relocated.regions(entry)).toEqual([port])
  expect(relocated.regions(origin)).toBe(origin.regions)
  const dissolved = atlas(cede)
  expect(dissolved.anchor(state)).toBeUndefined()
  expect(dissolved.regions(entry)).toEqual([])
  expect(dissolved.regions(neighbour)).toBe(neighbour.regions)
})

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

test('nearby strikes share an anchor across screen cells and separate with zoom', () => {
  const hits = [{ x: 63, y: 62 }, { x: 70, y: 65 }, { x: 50, y: 74 }, { x: 120, y: 65 }]
  expect(groupMarkers(hits, p => p, 34)).toEqual([hits.slice(0, 3), hits.slice(3)])
  expect(groupMarkers(hits, p => ({ x: 5 * p.x, y: 5 * p.y }), 34)).toEqual(hits.map(hit => [hit]))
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
    world.impacts = [
      { territoryId:'CZ-10', on:world.date, kind:'air' },
      { territoryId:'CZ-80', on:world.date, kind:'missile' },
      { territoryId:'CZ-31', on:world.date, kind:'nuclear' },
      { territoryId:'CZ-10', on:world.date, kind:'air' },
    ]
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
  const marker = page.locator('.impact-marker')
  await expect(marker).toHaveCount(1)
  await expect(marker).toHaveAccessibleName(/Territories hit in the last three days.*3/)
  await expect(marker.locator('span')).toHaveText('3')
  await expect(marker).toHaveAttribute('data-kind', 'nuclear')
  await marker.press('Enter')
  const impacts = page.locator('.impact-group')
  await expect(impacts.getByRole('button')).toHaveCount(3)
  await impacts.getByRole('button', { name: /Air raid.*Prague/ }).click()
  await expect(page.getByRole('heading', { name: 'Prague', exact: true }).first()).toBeVisible()
  await page.locator('.country-picker').selectOption('CZE')
  await page.locator('.locate-territory').click()
  await expect(marker).toHaveCount(3)
  await expect(impacts).toHaveCount(0)
  await expect(page.locator('.impact-marker[data-kind=air]')).toHaveAccessibleName(/Air raid.*Prague/)
  await expect(page.locator('.front-share')).toHaveText('35%')
  await expect.poll(() => page.evaluate(() => window.edgeCount ?? 0), { timeout: 30000 }).toBeGreaterThan(0)
  await expect(page.locator('.map-canvas')).not.toHaveClass(/combat-motion/)
  await page.locator('.panel-close').first().click()
  await page.getByRole('button', { name: 'Reset world view' }).click()
  await expect(marker).toHaveCount(1)
  await expect(marker.locator('span')).toHaveText('3')
  await marker.click()
  await expect(impacts.getByRole('button', { name: /Missile impact/ })).toBeVisible()
  await marker.click()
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

function heldGround(side = 'B', lanes = [.65, .65], gaps = [.1, .1]) {
  const territory = { id: 'plain', longitude: 0, latitude: 0 }
  const line = { bearing: 0, widthKm: 222, lanes, gaps, intensity: 80, control: { nonSovereign: side }, exposure: 25,
    weekLine: { widthKm: 222, lanes: [.4, .45] } }
  const marker = { territory, battles: [{ line }] }
  const box = (west, south, east, north) => [[west,south],[east,south],[east,north],[west,north],[west,south]]
  const area = { properties: { id: 'plain' }, geometry: { type: 'Polygon', coordinates: [box(-1,-1,1,1)] }, water: [] }
  const features = (mode = 'current') => sectorLines([area], [marker], mode).features
  const ground = () => frontSurface(area, frontAxis(territory, line), line)
  return { area, line, features, ground, box, marker }
}

test('quarter history and theatre overlays use reported positions and bottlenecks', () => {
  const { line, features } = heldGround()
  expect(features('quarter')).toEqual([])
  line.quarterLine = { widthKm: 222, lanes: [.32] }
  expect(features('quarter').some(f => f.properties.past)).toBe(true)
  expect(features('intensity').find(f => 'heat' in f.properties).properties.heat).toBe(80)
  Object.assign(line, { supplyA: 90, supplyB: 75, loadA: 70, loadB: 10 })
  expect(features('supply').find(f => 'heat' in f.properties).properties.heat).toBe(70)
  line.supplyB = 12
  expect(features('supply').find(f => 'heat' in f.properties).properties.heat).toBe(88)
})

test('a displaced force, sector pins and arrivals follow the shared land border instead of the coast', () => {
  for (const depth of [0, 1]) {
    const { area, line, box, marker } = heldGround(depth ? 'A' : 'B', [depth, depth], [0, 0])
    const rear = { properties: { id: 'rear' }, geometry: { type: 'Polygon', coordinates: [box(-1, 1, 1, 2)] } }
    const land = frontRegion(area, 0, [], new Map([['rear', rear]]))
    const axis = frontAxis(marker.territory, line)
    line[depth ? 'routeB' : 'routeA'] = ['depot', 'rear']
    const field = frontSurface(land, axis, line)
    const pin = field.at({ depth, along: .25 })
    expect(pin[1]).toBeCloseTo(1)
    expect(field.at({ depth: .8, along: .25 })[1]).toBeLessThan(1)
    expect(field.at({ depth, along: .75 })[0]).toBeCloseTo(-pin[0])
    marker.battles[0].id = 'front'
    const journey = { branch: 'Land', purpose: 'Deployment', battleId: 'front', destination: marker.territory,
      path: [{ longitude: pin[0], latitude: 1.5 }, marker.territory] }
    expect(deploymentEnd(journey, marker, land)).toMatchObject({ longitude: pin[0], latitude: pin[1] })
    for (const other of [{ ...line, lanes: [.4, .6] }, { ...line, routeA: [], routeB: [] }]) {
      expect(frontSurface(land, axis, other).at({ depth, along: .25 })[1]).toBeCloseTo(-.5)
    }
  }
})

test('reinforcements aim at their own battle from the last waypoint and follow its sectors over land', () => {
  const { marker, line, area, ground, box } = heldGround('A', [.3, .7])
  area.geometry.coordinates = [box(-1, -1, .5, 1)]
  marker.battles = [{ id: 'other', line: { ...line, lanes: [.1] } }, { id: 'assigned', line }]
  const approach = { id: 'north', longitude: 0, latitude: 3 }
  const path = [{ id: 'home', longitude: 1, latitude: -4 }, approach, marker.territory]
  const unit = { purpose: 'Deployment', branch: 'Land', battleId: 'assigned', path, destination: marker.territory }
  const target = deploymentEnd(unit, marker, area)
  expect([target.longitude, target.latitude]).toEqual(ground().at({ depth: .7, along: .75 }))
  const routes = new RouteSource(), edits = []
  for (const end of [target, undefined]) {
    routes.journey('unit', path, 0, path[0], {}, end)
    routes.publish({ updateData: diff => edits.push(diff) })
  }
  expect(edits[0].add.map(f => f.geometry.coordinates)).toEqual([
    [[1, -4], [0, 3]], [[0, 3], [target.longitude, target.latitude]],
  ])
  expect(edits[1].update.map(u => u.newGeometry.coordinates)).toEqual([[[0, 3], [0, 0]]])
  for (const change of [{ battleId: 'closed' }, { purpose: 'Return' }, { branch: 'Navy' },
    { destination: approach }, { path: path.slice(0, 2) }])
    expect(deploymentEnd({ ...unit, ...change }, marker, area)).toBeUndefined()
})

test('map ink follows the country palette, including new states and changes of front direction', () => {
  expect(unitInk('one', '#234567')).toBe(unitInk('two', '#234567'))
  expect(unitInk('one', '#80ff80')).not.toBe('#80ff80')
  expect(unitInk('new-state')).not.toBe(unitInk('another-state'))
  const { marker, line } = heldGround('A', [.8, .2])
  Object.assign(line, { countryA: 'one', countryB: 'two' })
  expect(fieldPaths([marker], 'operations').map(f => f.properties.country)).toEqual(['one', 'two'])
})

function extent(features, kind) {
  const polygons = features.filter(f => f.properties.control === kind).flatMap(f => f.geometry.coordinates)
  let total = 0
  for (const [ring] of polygons) {
    expect(ring[0]).toEqual(ring.at(-1))
    for (let i = 1; i < ring.length; i++) {
      const [x,y] = ring[i-1], [xx,yy] = ring[i]
      total += x * yy - y * xx
    }
  }
  return total / 2
}

test('one projection separates the two held edges, the unheld strip and the middle of the front', () => {
  for (const side of ['A','B']) {
    const { features, ground } = heldGround(side)
    const f = features(), field = ground()
    expect(field).toBe(ground())
    expect(extent(f, side)).toBeCloseTo(4 * (side === 'A' ? .6 : .3), 9)
    expect(extent(f, 'gap')).toBeCloseTo(.4, 9)
    const p = field.at({ depth: .65, along: .25 })
    expect(p[0]).toBeCloseTo(.3)
    expect(p[1]).toBeCloseTo(-.5)
    expect(field.lines[0].flat().some(([lon,lat]) => Math.hypot(lon - p[0],lat - p[1]) < 1e-8)).toBe(true)
    expect(f.filter(x => x.properties.control === side).flatMap(x => x.geometry.coordinates.flat(2))
      .every(([x]) => side === 'A' ? x <= .200001 : x >= .399999)).toBe(true)
    expect(features('week').every(x => x.properties.past && !x.properties.control)).toBe(true)
    expect(features('civil').map(x => x.properties.exposure)).toEqual([25, undefined])
  }
})

test('occupied ground follows the local occupier on either side and leaves unheld ground neutral', () => {
  for (const [side, a, b, controller] of [
    ['A', 'CZE', 'SVK', 'CZE'], ['B', 'SVK', 'CZE', 'CZE'], ['B', 'CZE', 'NEW', 'NEW'],
  ]) {
    const { line, features } = heldGround(side)
    Object.assign(line, { countryA: a, countryB: b })
    const zones = features().map(f => f.properties)
    expect(zones.find(z => z.control === side).controller).toBe(controller)
    expect(zones.find(z => z.control === 'gap').controller).toBeUndefined()
  }
  const { line, features } = heldGround('B')
  line.control.domestic = true
  line.countryB = 'SVK'
  expect(features().every(f => !f.properties.controller)).toBe(true)
})

test('a change of control never colours a lake, enclave, hole or missing report as occupied', () => {
  const { area, box, features, ground, marker } = heldGround()
  area.geometry.coordinates.push(box(-.75,-.8,-.25,.8))
  area.water = [[box(.5,-2,1.5,2),box(.625,-.25,.875,.25)], [box(.8,.5,1.5,1.5)]]
  const dry = (x,y) => Math.abs(x) <= 1 && Math.abs(y) <= 1 && !(x > -.75 && x < -.25 && Math.abs(y) < .8)
    && (x <= .5 || (x >= .625 && x <= .875 && Math.abs(y) <= .25))
  const land = 4 - .8 - 1 + .125
  const f = features()
  expect(extent(f, 'B')).toBeCloseTo(.3 * land, 8)
  expect(extent(f, 'gap')).toBeCloseTo(.1 * land, 8)
  for (const feature of f.filter(x => x.properties.control)) for (const [ring] of feature.geometry.coordinates) {
    const [x,y] = ring.slice(0,4).reduce(([a,b], [xx,yy]) => [a+xx/4,b+yy/4],[0,0])
    expect(dry(x,y)).toBe(true)
  }
  for (const along of [.03, .14, .49, .96]) for (const depth of [.01, .47, .83, .999]) {
    expect(dry(...ground().at({ depth, along }))).toBe(true)
  }
  marker.battles.push(marker.battles[0])
  expect(features().some(f => f.properties.control)).toBe(false)
  expect(heldGround(null).features().map(x => x.properties.control)).toEqual(['gap', undefined])
  expect(heldGround('B', [.8,.4], []).features().some(f => f.properties.control)).toBe(false)
})

test('front sectors span the dry parts of an archipelago without joining islands through water', () => {
  const { area, box, features, ground } = heldGround('A', [.4,.3,.5,.7], [.1,.1,.1,.1])
  area.geometry = { type: 'MultiPolygon', coordinates: [[box(-1,-1,1,-.8)], [box(-1,.8,1,1)]] }
  const field = ground()
  expect(field.lines).toHaveLength(4)
  for (const [i, segments] of field.lines.entries()) {
    expect(segments.length).toBeGreaterThan(0)
    for (const segment of segments) expect(segment.every(p => i < 2 ? p[1] <= -.8 : p[1] >= .8)).toBe(true)
    const [x,y] = field.at({ depth: .5, along: (i + .5) / 4 })
    expect(x).toBeCloseTo(0)
    expect(y).toBeCloseTo([-.95,-.85,.85,.95][i])
  }
  expect(Math.abs(field.at({ depth: .5, along: .5 })[1])).toBeGreaterThan(.8)
  expect(extent(features(), 'gap')).toBeCloseTo(.08, 9)
})

test('the far tip of a region remains in view across the date line, excluding the sea between islands', () => {
  const { box } = heldGround()
  const geometry = { type: 'MultiPolygon', coordinates: [[box(174,1,179,2)], [box(-179,3,-178,4)]] }
  const area = frontRegion({ properties: { id: 'shore' }, geometry }, 176, [])
  const view = (west, south) => regionInView(area, { west, south, east: west + .25, north: south + .25 })
  expect(view(178.9,1.2)).toBe(true)
  expect(view(-181.1,1.2)).toBe(true)
  expect(view(-178.8,3.8)).toBe(true)
  expect(view(181.2,3.8)).toBe(true)
  expect(view(179.5,2)).toBe(false)
  expect(view(181,1.5)).toBe(false)
  expect(view(0,1.5)).toBe(false)
})

test('full control leaves no internal line and a tiny foothold is never inflated', () => {
  expect(heldGround('B', [1,1], [0,0]).features()).toEqual([])
  const full = heldGround('A', [1,1], [0,0])
  full.area.geometry.coordinates[0] = full.box(-1,-2,1,2)
  expect(extent(full.features(), 'A')).toBeCloseTo(8)
  expect(full.features()).toHaveLength(1)
  const limited = heldGround('B', [0,0], [0,0])
  limited.area.geometry.coordinates[0] = limited.box(-1,-2,1,2)
  limited.line.control.limited = true
  expect(extent(limited.features(), 'B')).toBeCloseTo(4)
  expect(extent(heldGround('B', [.99995,.99995], [0,0]).features(), 'B')).toBeCloseTo(.0002, 9)
  expect(extent(heldGround('B', [.99995,.99995], [.0001,.0001]).features(), 'B')).toBe(0)
})

test('zoom to a foothold follows the holding force, excluding disputed land on either side', () => {
  for (const side of ['A','B']) {
    const position = [.6, .7, .8].map(v => side === 'A' ? v : 1 - v)
    const { line } = heldGround(side, position, [0,.02,.4])
    const reading = controlReading(line)
    expect(reading.sector).toBe(1)
    expect(reading.gap).toBeCloseTo(.14)
    expect(reading.occupied).toBeCloseTo(.63)
    expect(controlReading({ ...line, gaps: undefined })).toBeUndefined()
    expect(controlReading({ ...line, gaps: [0] })).toBeUndefined()
  }
})

test('a formation at the edge of a deep advance stays behind its own interpolated line', () => {
  for (const side of ['A','B']) {
    const lane = v => side === 'A' ? v : 1 - v
    const { ground } = heldGround(side, [lane(.5),lane(.1)], [.2,.2])
    const field = ground()
    // At the sector centre the attack holds 40% of the land. Near the
    // neighbouring sector the held strip narrows to just over 20%.
    const p = field.at({ along: .49, depth: lane(.37) }, side)
    const [x,y] = p
    const fromEdge = (side === 'A' ? x + 1 : 1 - x) / 2
    expect(fromEdge).toBeCloseTo(.37 * .208 / .4)
    expect(y).toBeCloseTo(-.02)
    expect(field.at({ along: .25, depth: lane(.37) }, side)[0]).toBeCloseTo(2 * lane(.37) - 1)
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

test('local administration is independent of occupation and ends on cession or statehood', () => {
  const sheet = { id: 'A', regions: [{ id: 'R' }, { id: 'S' }],
    mandate: { kind: 'International', sovereign: 'B', civil: 'UN', military: 'Force' } }
  const world = { date: '2000-01-01', administration: [], occupations: [] }
  expect(mandateView(world, sheet)).toEqual({ title: 'UN administration', sovereign: 'B', civil: ['UN'], military: ['Force'] })
  world.occupations.push({ regionId: 'R', controller: 'C', since: '2000-01-02' })
  expect(mandateView(world, sheet, 'R').military).toEqual(['Force'])
  world.date = '2000-01-02'
  expect(mandateView(world, sheet).military).toEqual(['C', 'Force'])
  expect(mandateView(world, sheet, 'R')).toMatchObject({ sovereign: 'B', civil: ['UN'], military: ['C'] })
  world.administration.push({ regionId: 'R', effectiveOn: world.date, sovereign: 'C', administrator: 'C' })
  expect(mandateView(world, sheet, 'R')).toBeUndefined()
  expect(mandateView(world, sheet).military).toEqual(['Force'])
  expect(mandateView(world, { ...sheet, mandate: null })).toBeUndefined()
})
