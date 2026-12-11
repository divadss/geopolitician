import { readFile, writeFile } from 'node:fs/promises'
import { neighborsOf, ringContains } from './atlas-topology.mjs'

const file = name => new URL('../' + name, import.meta.url)
const read = async name => JSON.parse(await readFile(file(name), 'utf8'))
const [{ features }, { features: neutral }, { countries }, { sites }] = await Promise.all([
  read('web/public/maps/regions.geojson'),
  read('web/public/maps/neutral.geojson'),
  read('data/scenarios/00-world.json'),
  read('data/catalogs/transport-2000.json'),
])
const regions = new Set(countries.flatMap(country => country.regions.map(region => region.id)))
const neighbors = neighborsOf(features.filter(feature => regions.has(feature.properties.id)))
const links = [...neighbors.keys()].sort().flatMap(from =>
  [...neighbors.get(from)].filter(to => to > from).sort().map(to => ({ from, to })))

const width = 360
const height = 180
const cellCount = width * height
const cell = (x, y) => y * width + (x + width) % width
const row = latitude => Math.min(height - 1, Math.max(0, Math.floor(latitude + 90)))

const latitudeBands = Array.from({ length: height }, () => [])
for (const { properties, geometry } of [...features, ...neutral]) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  for (const rings of polygons) {
    const outer = rings[0]
    const west = outer.reduce((min, point) => Math.min(min, point[0]), 180)
    const east = outer.reduce((max, point) => Math.max(max, point[0]), -180)
    const south = outer.reduce((min, point) => Math.min(min, point[1]), 90)
    const north = outer.reduce((max, point) => Math.max(max, point[1]), -90)
    const polygon = { region: properties.id, rings, west, east, south, north }
    for (let y = row(south); y <= row(north); y++) latitudeBands[y].push(polygon)
  }
}

function landAt(longitude, latitude) {
  return latitudeBands[row(latitude)].find(({ west, east, south, north, rings }) =>
    longitude >= west && longitude <= east && latitude >= south && latitude <= north &&
    ringContains(rings[0], longitude, latitude) && !rings.slice(1).some(ring => ringContains(ring, longitude, latitude)))
}

const water = new Uint8Array(cellCount)
for (let y = 0; y < height; y++) {
  for (let x = 0; x < width; x++) water[cell(x, y)] = Number(!landAt(x - 179.5, y - 89.5))
}

const passages = new Map()
// The coarse grid can miss narrow connections between navigable seas.
for (const [[west, south], [east, north]] of [
  [[-6.5, 35.5], [-4.5, 36.5]], [[25.5, 39.5], [30.5, 42.5]], [[10.5, 57.5], [14.5, 55.5]],
  [[32.5, 31.5], [33.5, 27.5]], [[-79.5, 10.5], [-79.5, 7.5]],
]) {
  const from = cell(Math.floor(west + 180), row(south))
  const to = cell(Math.floor(east + 180), row(north))
  if (water[from] === 1 && water[to] === 1) {
    passages.set(from, to)
    passages.set(to, from)
  }
}
const waterNeighbors = index => {
  const x = index % width
  const y = Math.floor(index / width)
  return [cell(x - 1, y), cell(x + 1, y), y > 0 ? cell(x, y - 1) : -1,
    y + 1 < height ? cell(x, y + 1) : -1, passages.get(index)].filter(next => water[next] === 1)
}
// Only ports connected to open ocean enter the model's maritime network.
const ocean = new Set([cell(40, 90)])
const shoreline = [...ocean]
for (const index of shoreline) {
  for (const next of waterNeighbors(index)) {
    if (ocean.has(next)) continue
    ocean.add(next)
    shoreline.push(next)
  }
}

const ports = new Map()
for (const { longitude, latitude, kind } of sites) {
  if (kind !== 'port') continue
  const direct = landAt(longitude, latitude)
  const nearby = [[0.06, 0], [-0.06, 0], [0, 0.06], [0, -0.06]]
    .map(([dx, dy]) => landAt(longitude + dx, latitude + dy)?.region).filter(Boolean)
  const region = direct?.region ?? (new Set(nearby).size === 1 ? nearby[0] : null)
  if (!regions.has(region)) continue
  const x = Math.floor(longitude + 180)
  const y = row(latitude)
  // Use the nearest open cell in this coarse map, without publishing facility coordinates.
  const offsets = [[0, 0], [-1, 0], [1, 0], [0, -1], [0, 1], [-1, -1], [-1, 1], [1, -1], [1, 1]]
  const waterCell = offsets.filter(([, dy]) => y + dy >= 0 && y + dy < height)
    .map(([dx, dy]) => cell(x + dx, y + dy))
    .find(index => ocean.has(index))
  if (waterCell === undefined || ports.has(region)) continue
  ports.set(region, waterCell)
}

// Surface area on a sphere is proportional to the longitude span times the change in sin(latitude).
const columns = 72
const bands = 36
const toDegrees = 180 / Math.PI
const latitudeAt = edge => Math.asin(2 * edge / bands - 1) * toDegrees
const longitudeAt = edge => 360 * edge / columns - 180
const point = index => [index % width - 179.5, Math.floor(index / width) - 89.5]
const slot = index => {
  const [longitude, latitude] = point(index)
  const band = Math.floor((1 + Math.sin(latitude / toDegrees)) * bands / 2)
  return band * columns + Math.floor((longitude + 180) * columns / 360)
}
const candidates = Array.from({ length: columns * bands }, () => [])
const seen = new Set()
for (const start of ocean) {
  if (seen.has(start)) continue
  const tile = slot(start)
  const patch = [start]
  seen.add(start)
  for (const index of patch) {
    for (const next of waterNeighbors(index)) {
      if (slot(next) !== tile || seen.has(next)) continue
      seen.add(next)
      patch.push(next)
    }
  }
  // Keep the connected water surface with the greatest sampled area in this tile.
  const size = patch.reduce((sum, index) => sum + Math.cos(point(index)[1] / toDegrees), 0)
  candidates[tile].push({ patch, size })
}

const seaRegions = []
const regionByPoint = new Map()
for (let index = 0; index < candidates.length; index++) {
  const largest = candidates[index].sort((a, b) => b.size - a.size)[0]
  if (!largest) continue
  const column = index % columns
  const band = Math.floor(index / columns)
  const west = longitudeAt(column), south = latitudeAt(band)
  const east = longitudeAt(column + 1), north = latitudeAt(band + 1)
  const longitudeMidpoint = (west + east) / 2, latitudeMidpoint = (south + north) / 2
  const anchorDistance = index => {
    const [longitude, latitude] = point(index)
    return ((longitude - longitudeMidpoint) * Math.cos(latitudeMidpoint / toDegrees)) ** 2 + (latitude - latitudeMidpoint) ** 2
  }
  const [longitude, latitude] = point(largest.patch.reduce((closest, next) =>
    anchorDistance(next) < anchorDistance(closest) ? next : closest))
  const id = `sea-${band + 1}-${column + 1}`
  seaRegions.push({ id, longitude, latitude, west, south, east, north })
  for (const sample of largest.patch) regionByPoint.set(sample, id)
}

// Small coastal passages still connect the nearest stationable sectors on the water graph.
const represented = [...regionByPoint.keys()]
const coastalSteps = new Map()
for (const sample of represented) {
  for (const next of waterNeighbors(sample)) {
    if (regionByPoint.has(next)) continue
    regionByPoint.set(next, regionByPoint.get(sample))
    coastalSteps.set(next, (coastalSteps.get(sample) ?? 0) + 1)
    represented.push(next)
  }
}
const edges = new Map()
for (const [sample, from] of regionByPoint) {
  for (const next of waterNeighbors(sample)) {
    const to = regionByPoint.get(next)
    if (to && from < to) {
      const edge = `${from}/${to}`
      const steps = (coastalSteps.get(sample) ?? 0) + (coastalSteps.get(next) ?? 0)
      edges.set(edge, Math.min(steps, edges.get(edge) ?? Infinity))
    }
  }
}
for (const [edge, steps] of [...edges].sort(([a], [b]) => a.localeCompare(b, 'en'))) {
  const [from, to] = edge.split('/')
  links.push({ from, to, seaCrossing: true, fleetOnly: true, ...(steps ? { seaDistanceKm: (steps + 3) * 110 } : {}) })
}
for (const [from, sample] of ports) {
  const to = regionByPoint.get(sample)
  links.push({ from, to, seaCrossing: true, fleetOnly: true, seaDistanceKm: 160 + (coastalSteps.get(sample) ?? 0) * 110 })
}

await writeFile(file('data/catalogs/formation-network-2000.json'),
  '{\n  "ports": ' + JSON.stringify([...ports.keys()].sort()) +
  ',\n  "seaRegions": [\n    ' + seaRegions.map(region => JSON.stringify(region)).join(',\n    ') + '\n  ]' +
  ',\n  "links": [\n    ' + links.map(link => JSON.stringify(link)).join(',\n    ') + '\n  ]\n}\n')
