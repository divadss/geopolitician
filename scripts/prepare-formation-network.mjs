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
const lengths = new Map()
const neighbors = neighborsOf(features.filter(feature => regions.has(feature.properties.id)), lengths)
const links = [...neighbors.keys()].sort().flatMap(from =>
  [...neighbors.get(from)].filter(to => to > from).sort().map(to => ({ from, to, borderKm: Math.max(0.1, Math.round(lengths.get(from + '/' + to) * 10) / 10) })))

// Refresh only land geometry when the shipping catalogue is maintained
// separately. Reject a changed topology instead of silently dropping a link.
if (process.argv.includes('--borders-only')) {
  const path = file('data/catalogs/formation-network-2000.json')
  const existing = await readFile(path, 'utf8')
  const boundaries = new Map(links.map(l => [l.from + '/' + l.to, l.borderKm]))
  const updated = existing.split('\n').map(line => {
    if (!line.startsWith('    {"from":')) return line
    const link = JSON.parse(line.replace(/,$/, ''))
    if (link.seaCrossing) return line
    const key = [link.from, link.to].sort().join('/')
    const borderKm = boundaries.get(key)
    if (!(borderKm > 0) || !boundaries.delete(key)) throw Error('Unknown or duplicate land link ' + key)
    return '    ' + JSON.stringify({ ...link, borderKm }) + (line.endsWith(',') ? ',' : '')
  })
  if (boundaries.size) throw Error('Missing land links: ' + boundaries.size)
  await writeFile(path, updated.join('\n'))
  process.exit(0)
}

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
  [[32.5, 31.5], [34.5, 27.5]], [[42.5, 13.5], [43.5, 12.5]], [[-79.5, 10.5], [-79.5, 7.5]],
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
function basin(longitude, latitude) {
  const seed = cell(Math.floor(longitude + 180), row(latitude))
  if (!water[seed]) throw Error('Basin seed is on land')
  const cells = new Set([seed])
  for (const index of cells) for (const next of waterNeighbors(index)) cells.add(next)
  return cells
}
const ocean = basin(-139.5, 0.5)
const caspian = basin(51.5, 40.5)
if (!caspian.isDisjointFrom(ocean)) throw Error('Unexpected Caspian ocean link')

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
// Some coastal states have no matched civil site in the opening atlas.
// Use one representative coastal region and the nearest ocean sample to its
// shoreline. This is a regional estimate only, with no facility coordinates.
const coastalProxies = [
  'AG-04', 'BB-01', 'CD-BC', 'EC-G', 'GY-DE', 'SO-BN',
  // Regional cargo gateways for fuel imports and exports in the energy model.
  'BH-17', 'BZ-BZ', 'BN-BE', 'COK', 'KM-G', 'DM-09', 'FM-PNI', 'GE-AJ', 'GN-DU', 'GM-B', 'GW-BS',
  'JO-AQ', 'KIR+00?', 'KN-12', 'MDG-5866', 'MV-01', 'MH-L', 'NIU', 'NR-11', 'PW-227', 'SB-GU',
  'SV-LI', 'ST-S', 'SC-21', 'TL-VI', 'TO-04', 'TT-CTT', 'TUV+00?', 'VC-01', 'VU-SEE', 'WS-TU',
]
const inlandPorts = ['AZ-BA', 'IR-19', 'KZ-MAN', 'RU-DA', 'TM-B']
for (const id of [...coastalProxies, ...inlandPorts]) {
  const country = countries.find(c => c.regions.some(r => r.id === id))
  const samples = inlandPorts.includes(id) ? caspian : ocean
  if (samples === ocean && country.regions.some(r => ports.has(r.id))) continue
  const { geometry } = features.find(f => f.properties.id === id)
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  let best = Infinity
  let sample
  for (const [outer] of polygons) {
    for (const [lon, lat] of outer) {
      for (let dx = -1; dx <= 1; dx++) {
        for (let dy = -1; dy <= 1; dy++) {
          const index = cell(Math.floor(lon + 180) + dx, row(lat) + dy)
          if (!samples.has(index)) continue
          const [x, y] = point(index)
          const distance = ((lon - x) * Math.cos(lat / toDegrees)) ** 2 + (lat - y) ** 2
          if (distance < best) {
            best = distance
            sample = index
          }
        }
      }
    }
  }
  if (sample === undefined || best > 1) throw new Error('No adjacent water cell for ' + id)
  ports.set(id, sample)
}

const candidates = Array.from({ length: columns * bands }, () => [])
const seen = new Set()
for (const start of [...ocean, ...caspian]) {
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
  const id = `sea-${band + 1}-${column + 1}`
  // Keep the straight map legs around the Caspian peninsulas on the water.
  const preferred = { 'sea-31-46': [48.5, 43.5], 'sea-31-47': [51.5, 42.5] }[id]
  const [longitude, latitude] = preferred ?? point(largest.patch.reduce((closest, next) =>
    anchorDistance(next) < anchorDistance(closest) ? next : closest))
  if (!largest.patch.includes(cell(longitude + 179.5, latitude + 89.5))) throw Error('Sector anchor outside ' + id)
  const name = caspian.has(largest.patch[0]) ? 'Caspian Sea' : undefined
  seaRegions.push({ id, longitude, latitude, west, south, east, north, basin: name })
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

// Keep coastal markers on water, separate from the sector centre used at sea.
// If a centre coincides, use a small open offset towards the region.
const sectorAnchors = new Set(seaRegions.map(s => cell(s.longitude + 179.5, s.latitude + 89.5)))
const regionCenters = new Map(countries.flatMap(c => c.regions.map(r => [r.id, r])))
const coastalCells = Object.fromEntries([...ports.keys()].sort().map(id => {
  const sample = ports.get(id)
  const [longitude, latitude] = point(sample)
  if (!sectorAnchors.has(sample)) return [id, { longitude, latitude }]
  const region = regionCenters.get(id)
  const distance = p => (p.longitude - region.longitude) ** 2 + (p.latitude - region.latitude) ** 2
  const offsets = [0.25, 0.125, 0.0625].flatMap(d => [[d, 0], [-d, 0], [0, d], [0, -d]])
  const nearby = offsets.map(([x, y]) => ({ longitude: longitude + x, latitude: latitude + y }))
    .filter(p => !landAt(p.longitude, p.latitude)).sort((a, b) => distance(a) - distance(b))
  if (!nearby.length) throw new Error('No distinct coastal marker for ' + id)
  return [id, nearby[0]]
}))

// The Great Lakes are polygons on top of the land atlas. Use their actual
// outlines, including when receiving clicks, instead of flooding land cells.
const lakes = (await read('web/public/maps/lakes.geojson')).features
const lakeId = name => 'sea-lake-' + name.toLowerCase()
for (const [name, longitude, latitude, port] of [
  ['Superior', -87, 47.7, 'US-MN'], ['Michigan', -87, 43.8, 'US-IL'],
  ['Huron', -82.5, 44.8, 'US-MI'], ['Erie', -81, 42.2, 'US-OH'], ['Ontario', -77.8, 43.6, 'CA-ON'],
]) {
  const basin = 'Lake ' + name
  const { geometry } = lakes.find(lake => lake.properties.name === basin)
  const [outline] = geometry.coordinates
  if (geometry.type !== 'Polygon' || geometry.coordinates.length !== 1 || !ringContains(outline, longitude, latitude))
    throw Error('Invalid lake sector ' + name)
  const xs = outline.map(p => p[0]), ys = outline.map(p => p[1])
  const id = lakeId(name)
  seaRegions.push({ id, longitude, latitude, west: Math.min(...xs), south: Math.min(...ys),
    east: Math.max(...xs), north: Math.max(...ys), basin, outline })
  const center = regionCenters.get(port)
  const distance = ([x, y]) => Math.hypot((x - center.longitude) * Math.cos(y / toDegrees), y - center.latitude)
  const shore = outline.filter(([x, y]) => landAt(x, y)?.region === port).sort((a, b) => distance(a) - distance(b))[0]
  if (!shore || ports.has(port)) throw Error('No distinct lake shore for ' + port)
  coastalCells[port] = { longitude: shore[0], latitude: shore[1] }
  inlandPorts.push(port)
  links.push({ from: port, to: id, seaCrossing: true, fleetOnly: true,
    seaDistanceKm: Math.round(111 * Math.hypot((shore[0] - longitude) * Math.cos(latitude / toDegrees), shore[1] - latitude)) })
}
for (const [from, to] of [['Superior', 'Huron'], ['Michigan', 'Huron'], ['Huron', 'Erie'], ['Erie', 'Ontario']])
  links.push({ from: lakeId(from), to: lakeId(to), seaCrossing: true, fleetOnly: true })

await writeFile(file('data/catalogs/formation-network-2000.json'),
  '{\n  "ports": ' + JSON.stringify(Object.keys(coastalCells).sort()) +
  ',\n  "inlandPorts": ' + JSON.stringify(inlandPorts.sort()) +
  ',\n  "coastalCells": ' + JSON.stringify(coastalCells) +
  ',\n  "seaRegions": [\n    ' + seaRegions.map(region => JSON.stringify(region)).join(',\n    ') + '\n  ]' +
  ',\n  "links": [\n    ' + links.map(link => JSON.stringify(link)).join(',\n    ') + '\n  ]\n}\n')
