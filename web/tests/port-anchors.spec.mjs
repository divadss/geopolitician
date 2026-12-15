import { expect, test } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { exteriorEdges, neighborsOf } from '../../scripts/atlas-topology.mjs'
import { portAnchors } from '../port-anchors.mjs'

const read = file => JSON.parse(readFileSync(new URL(file, import.meta.url), 'utf8'))
const map = name => read('../public/maps/' + name + '.geojson').features

test('port anchors use the visible coastline or a mapped waterway, including inland ports', async ({ request }) => {
  const anchors = portAnchors()
  const sites = read('../../data/catalogs/transport-2000.json').sites.filter(s => s.kind === 'port')
  const snapshot = await (await request.get('/api/v1/worlds/world-2000?layers=24&date=2000-01-01')).json()
  const ports = snapshot.civilTransport.terminals.map(t => t.terminal).filter(t => t.mode === 'port')
  const naval = snapshot.militaryMarkers.filter(t => t.approximateSite && t.service === 'Navy')
  const keys = new Set(sites.map(s => s.id))
  const supplements = read('../../data/catalogs/island-ports-2000.json')
  const base = read('../../data/scenarios/00-world.json')
  const catalogue = new Set([...sites, ...supplements, ...base.civilTransport.terminals].map(p => p.id))
  expect(ports.filter(port => !catalogue.has(port.id) || !anchors[port.id])).toEqual([])
  for (const port of ports) keys.add(port.id)
  const served = new Set(ports.map(t => t.regionId))
  // Discover islands from actual shared polygon edges, independently of
  // shipping, tourism and the scenario's own port assignment logic.
  const owners = new Map(base.countries.flatMap(c => c.regions.map(r => [r.id, c.id])))
  const graph = neighborsOf(map('regions').filter(f => owners.has(f.properties.id)))
  const checked = new Set()
  const uncovered = []
  for (const id of graph.keys()) {
    if (checked.has(id)) continue
    const land = new Set([id])
    for (const region of land) {
      checked.add(region)
      for (const neighbor of graph.get(region)) land.add(neighbor)
    }
    if (![...land].some(region => served.has(region))) uncovered.push(id)
    const coasts = new Set([...land].filter(r => anchors[r]).map(r => owners.get(r)))
    for (const region of land) if (served.has(region)) coasts.delete(owners.get(region))
    uncovered.push(...coasts)
  }
  expect(uncovered).toEqual([])
  expect(checked.size).toBe(owners.size)
  for (const marker of naval) keys.add(marker.territory.id)
  expect(anchors['ES-M']).toBeUndefined()
  expect(anchors['GB-LONDON']).toEqual(anchors['port-wpi-31470'])
  expect(anchors['DE-HH']).toEqual(anchors['port-hamburg'])
  expect(anchors['port-wpi-7720'][1]).toBeCloseTo(42.65, 1) // Albany, on the Hudson

  // Verify geometry independently of the placement algorithm, including the
  // distinction between a shared land border and an exterior shoreline.
  const bands = new Map()
  const mercator = y => Math.asinh(Math.tan(y * Math.PI / 180)) * 180 / Math.PI
  function add([x, y], [u, v]) {
    for (let b = Math.floor(Math.min(y, v) - .00001); b <= Math.max(y, v) + .00001; b++) {
      if (!bands.has(b)) bands.set(b, [])
      bands.get(b).push([x, mercator(y), u, mercator(v)])
    }
  }
  for (const edge of exteriorEdges([...map('countries'), ...map('neutral')])) {
    const [a, b] = edge.split('/').map(p => p.split(',').map(Number))
    add(a, b)
  }
  for (const { geometry } of [...map('rivers'), ...map('port-rivers')]) {
    const lines = geometry.type === 'LineString' ? [geometry.coordinates] : geometry.coordinates
    for (const line of lines) for (let i = 1; i < line.length; i++) add(line[i - 1], line[i])
  }
  for (const lake of map('lakes').filter(f => f.properties.name_alt === 'Great Lakes')) {
    const [shore] = lake.geometry.coordinates
    for (let i = 1; i < shore.length; i++) add(shore[i - 1], shore[i])
  }
  const misses = [...keys].filter(key => {
    const [lon, lat] = anchors[key]
    return !bands.get(Math.floor(lat)).some(([x, y, u, v]) => {
      if (lon < Math.min(x, u) - .00001 || lon > Math.max(x, u) + .00001) return false
      const dy = mercator(lat) - y
      const t = Math.max(0, Math.min(1, ((lon - x) * (u - x) + dy * (v - y)) / ((u - x) ** 2 + (v - y) ** 2)))
      return Math.hypot(lon - x - t * (u - x), dy - t * (v - y)) < .00001
    })
  })
  expect(misses).toEqual([])
})
