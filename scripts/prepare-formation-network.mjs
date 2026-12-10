import { readFile, writeFile } from 'node:fs/promises'
import { neighborsOf } from './atlas-topology.mjs'

const file = name => new URL('../' + name, import.meta.url)
const read = async name => JSON.parse(await readFile(file(name), 'utf8'))
const [{ features }, { countries }, { sites }] = await Promise.all([
  read('web/public/maps/regions.geojson'),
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
for (const { properties, geometry } of features) {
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

function inside(ring, longitude, latitude) {
  let contained = false
  for (let index = 1; index < ring.length; index++) {
    const [x, y] = ring[index]
    const [previousX, previousY] = ring[index - 1]
    if ((y > latitude) !== (previousY > latitude) &&
        longitude < x + (previousX - x) * (latitude - y) / (previousY - y)) contained = !contained
  }
  return contained
}

function landAt(longitude, latitude) {
  return latitudeBands[row(latitude)].find(({ west, east, south, north, rings }) =>
    longitude >= west && longitude <= east && latitude >= south && latitude <= north &&
    inside(rings[0], longitude, latitude) && !rings.slice(1).some(ring => inside(ring, longitude, latitude)))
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
const portAtSeaCell = new Map()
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
  const waterCell = offsets.map(([dx, dy]) => cell(x + dx, y + dy))
    .find(index => ocean.has(index))
  if (waterCell === undefined || ports.has(region)) continue
  ports.set(region, waterCell)
  const names = portAtSeaCell.get(waterCell) ?? []
  names.push(region)
  portAtSeaCell.set(waterCell, names)
}

// These regional links use game distances from a coarse coastline. They enable fleet movement;
// a separate scenario-defined crossing remains necessary for shipping ground formations.
for (const [from, origin] of [...ports].sort(([a], [b]) => a.localeCompare(b, 'en'))) {
  const cells = [origin]
  const steps = new Map([[origin, 0]])
  for (const here of cells) {
    const count = steps.get(here)
    for (const to of portAtSeaCell.get(here) ?? []) {
      if (from < to) links.push({ from, to, seaCrossing: true, fleetOnly: true, seaDistanceKm: Math.max(50, count * 110) })
    }
    if (count === 24) continue
    for (const next of waterNeighbors(here)) {
      if (steps.has(next)) continue
      steps.set(next, count + 1)
      cells.push(next)
    }
  }
}

await writeFile(file('data/catalogs/formation-network-2000.json'),
  '{\n  "ports": ' + JSON.stringify([...ports.keys()].sort()) +
  ',\n  "links": [\n    ' + links.map(link => JSON.stringify(link)).join(',\n    ') + '\n  ]\n}\n')
