import { readFileSync } from 'node:fs'
import { exteriorEdges, ringContains } from '../scripts/atlas-topology.mjs'

const read = path => JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'))
const map = name => read('./public/maps/' + name + '.geojson').features
const polygons = geometry => geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
const rad = Math.PI / 180
const project = lat => Math.asinh(Math.tan(lat * rad)) / rad

// Project onto the same straight segments that the atlas renders in Web Mercator.
function nearest({ longitude: x, latitude }, segments) {
  const y = project(latitude)
  let distance = Infinity, result
  for (const { a, b, name } of segments) {
    if (Math.min(a[0], b[0]) > x + distance || Math.max(a[0], b[0]) < x - distance ||
        Math.min(a[1], b[1]) > y + distance || Math.max(a[1], b[1]) < y - distance) continue
    const dx = b[0] - a[0], dy = b[1] - a[1]
    const t = Math.max(0, Math.min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / (dx * dx + dy * dy)))
    const px = a[0] + t * dx, py = a[1] + t * dy
    const d = Math.hypot(px - x, py - y)
    if (d < distance) {
      distance = d
      result = { name, km: d * Math.cos(latitude * rad) * 111.2,
        point: [+px.toFixed(6), +(Math.atan(Math.sinh(py * rad)) / rad).toFixed(6)] }
    }
  }
  return result
}

function segments(lines, name, coast) {
  const result = []
  for (const line of lines) {
    for (let i = 1; i < line.length; i++) {
      const a = line[i - 1], b = line[i]
      if (coast && !coast.has([a.join(), b.join()].sort().join('/'))) continue
      if (Math.abs(a[0]) === 180 && Math.abs(b[0]) === 180) continue
      result.push({ a: [a[0], project(a[1])], b: [b[0], project(b[1])], name })
    }
  }
  return result
}

// A small grid keeps build time independent of the total length of remote coasts.
function index(edges) {
  const cells = new Map()
  const cell = v => Math.floor(v / 3)
  for (const edge of edges) {
    const { a, b } = edge
    for (let x = cell(Math.min(a[0], b[0])); x <= cell(Math.max(a[0], b[0])); x++) {
      for (let y = cell(Math.min(a[1], b[1])); y <= cell(Math.max(a[1], b[1])); y++) {
        const key = x + ',' + y
        if (!cells.has(key)) cells.set(key, [])
        cells.get(key).push(edge)
      }
    }
  }
  return site => {
    const x = cell(site.longitude), y = cell(project(site.latitude))
    let best
    for (let dx = -1; dx <= 1; dx++) for (let dy = -1; dy <= 1; dy++) {
      const hit = nearest(site, cells.get([x + dx, y + dy].join()) ?? [])
      if (hit && (!best || hit.km < best.km)) best = hit
    }
    return best
  }
}

const lines = geometry => geometry.type === 'LineString' ? [geometry.coordinates] : geometry.coordinates
const waterIndex = features => index(features.flatMap(({ geometry }, i) => segments(lines(geometry), i)))

// On narrow water bodies, offset a fleet toward its own sector, never
// arbitrarily left or right across a peninsula or an international border.
export function inlandExits() {
  const { inlandPorts, seaRegions, links } = read('../data/catalogs/formation-network-2000.json')
  const exits = {}
  for (const { id, longitude, latitude } of seaRegions.filter(r => r.basin))
    exits[id] = { longitude, latitude }
  for (const { from, to } of links)
    if (inlandPorts.includes(from) && exits[to]) exits[from] = exits[to]
  return exits
}

export function portAnchors(extra = map('port-rivers'), used = new Set()) {
  const anchors = {}
  const regions = map('regions')
  const coast = exteriorEdges([...regions, ...map('neutral')])
  const shores = new Map(regions.map(({ properties, geometry }) =>
    [properties.id, segments(polygons(geometry).flat(), properties.id, coast)]))
  const sea = index([...shores.values()].flat())
  const rivers = waterIndex(map('rivers'))
  const streams = waterIndex(extra)
  const sites = read('../data/catalogs/transport-2000.json').sites.filter(site => site.kind === 'port')
  const terminals = read('../data/scenarios/00-world.json').civilTransport.terminals.filter(site => site.mode === 'port')
  terminals.push(...read('../data/catalogs/island-ports-2000.json'))
  const network = read('../data/catalogs/formation-network-2000.json')
  const ports = new Set(network.ports)
  const catalogue = new Map()
  for (const site of [...sites, ...terminals]) {
    const shore = (site.regionId && nearest(site, shores.get(site.regionId) ?? [])) || sea(site)
    const river = rivers(site)
    const stream = streams(site)
    // Only a catalogued location close to a mapped river supports a river port.
    // Reuse the ranked river geometry in preference to the supplementary reaches.
    const inland = river?.km < 8 ? river : stream
    const match = inland?.km < 8 && (!shore || inland.km < shore.km) ? inland : shore
    if (!match) throw Error('Missing port location for ' + site.id)
    if (match === stream) used.add(stream.name)
    anchors[site.id] = match.point
    catalogue.set(site, match)
  }
  const centers = new Map(read('../data/scenarios/00-world.json').countries.flatMap(c => c.regions.map(r => [r.id, r])))
  for (const { properties: { id }, geometry } of regions) {
    const center = centers.get(id)
    if (!center) continue
    // A region centre alone is never evidence of a berth on a river.
    const shore = nearest(center, shores.get(id))
    if (shore) anchors[id] = shore.point
    if (!ports.has(id)) continue
    const local = terminals.find(t => t.regionId === id) ?? sites.find(site =>
      polygons(geometry).some(([outer, ...holes]) => ringContains(outer, site.longitude, site.latitude) &&
        !holes.some(hole => ringContains(hole, site.longitude, site.latitude))))
    if (local) anchors[id] = catalogue.get(local).point
  }
  // Lake shorelines are drawn over administrative polygons. The network
  // selects a vertex on the matching lake inside each port's own region.
  const lakeIds = new Set(network.seaRegions.filter(s => s.outline).map(s => s.id))
  for (const { from, to } of network.links) {
    if (!ports.has(from) || !lakeIds.has(to)) continue
    const cell = network.coastalCells[from]
    anchors[from] = [cell.longitude, cell.latitude]
  }
  const fiction = map('fiction/regions')
  const boundary = exteriorEdges(fiction)
  const demo = read('./public/maps/fiction/atlas.json').countries.flatMap(c => c.regions)
  for (const { properties: { id }, geometry } of fiction) {
    const region = demo.find(r => r.id === id)
    anchors[id] = nearest(region, segments(polygons(geometry).flat(), id, boundary)).point
  }
  for (const id of ports) if (!anchors[id]) throw Error('Missing regional port ' + id)
  return anchors
}
