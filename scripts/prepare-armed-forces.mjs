import { readFile, writeFile } from 'node:fs/promises'

const year = 1999
const indicator = 'MS.MIL.TOTL.P1'
const source = 'https://data.worldbank.org/indicator/' + indicator
const api = 'https://api.worldbank.org/v2/country/all/indicator/' + indicator + '?date=' + year + '&format=json&per_page=300'
const file = name => new URL('../' + name, import.meta.url)
const read = async name => JSON.parse(await readFile(file(name), 'utf8'))
const [{ countries }, { sites }, { features }, response] = await Promise.all([
  read('data/scenarios/00-world.json'),
  read('data/catalogs/transport-2000.json'),
  read('web/public/maps/regions.geojson'),
  fetch(api, { signal: AbortSignal.timeout(30_000) }),
])
if (!response.ok) throw new Error('World Bank returned HTTP ' + response.status)
const [page, observations] = await response.json()
if (page.pages !== 1 || observations.length !== page.total) throw new Error('Incomplete World Bank personnel series')

const populations = new Map(countries.flatMap(country => country.regions.map(region => [region.id, region.population])))
const regions = features.flatMap(({ properties, geometry }) =>
  (geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates).map(rings => {
    const exterior = rings[0]
    return {
      id: properties.id, country: properties.countryId, rings,
      west: Math.min(...exterior.map(point => point[0])), east: Math.max(...exterior.map(point => point[0])),
      south: Math.min(...exterior.map(point => point[1])), north: Math.max(...exterior.map(point => point[1])),
    }
  }))

function inRing(ring, longitude, latitude) {
  let inside = false
  for (let index = 1; index < ring.length; index++) {
    const [x, y] = ring[index]
    const [previousX, previousY] = ring[index - 1]
    if ((y > latitude) !== (previousY > latitude) &&
      longitude < x + (previousX - x) * (latitude - y) / (previousY - y)) inside = !inside
  }
  return inside
}

function at(longitude, latitude) {
  return regions.find(region =>
    longitude >= region.west && longitude <= region.east && latitude >= region.south && latitude <= region.north &&
    inRing(region.rings[0], longitude, latitude) && !region.rings.slice(1).some(ring => inRing(ring, longitude, latitude)))
}

const airports = new Map()
const ports = new Map()
for (const site of sites) {
  if (site.kind !== 'airport' && site.kind !== 'port') continue
  const { longitude, latitude } = site
  let region = at(longitude, latitude)
  if (!region && site.kind === 'port') {
    const nearby = [at(longitude + 0.06, latitude), at(longitude - 0.06, latitude),
      at(longitude, latitude + 0.06), at(longitude, latitude - 0.06)].filter(Boolean)
    if (new Set(nearby.map(item => item.country)).size === 1) region = nearby[0]
  }
  if (!region || !populations.has(region.id)) continue
  const destinations = site.kind === 'airport' ? airports : ports
  const volume = site.kind === 'airport' ? site.traffic?.passengers ?? 0 : site.cargoThroughput?.cargoTonnes ?? 0
  const current = destinations.get(region.country)
  if (!current || volume > current.volume || volume === current.volume && populations.get(region.id) > populations.get(current.id))
    destinations.set(region.country, { id: region.id, volume })
}

// Scenario anchors for the two governments already covered in the defense budget catalog.
airports.set('ETH', { id: 'ET-OR' })
airports.set('ERI', { id: 'ER-MA' })
ports.delete('ETH')
ports.set('ERI', { id: 'ER-SK' })
// Taiwan is a single modeled region. These are service anchors for the simulation.
airports.set('TWN', { id: 'TWN' })
ports.set('TWN', { id: 'TWN' })
const landlocked = new Set('AFG AND ARM AUT AZE BFA BDI BTN BOL BWA CAF CHE CZE ETH HUN KAZ KGZ KOS LAO LIE LSO LUX MDA MKD MLI MNG MWI NER NPL PRY RWA SMR SVK SWZ TCD TJK TKM UGA UZB VAT ZMB ZWE'.split(' '))
const records = new Map(observations.filter(item => item.date === String(year) && Number.isInteger(item.value) && item.value >= 0)
  .map(item => [item.countryiso3code, { activePersonnel: item.value }]))
// World Bank WDI has no Taiwan observation. See the national-personnel source review in data/research.
if (!records.has('TWN')) records.set('TWN', {
  activePersonnel: 370_000,
  source: 'Correlates of War, National Material Capabilities v7 (1999, TAW, ACDA 2002 p. 67)',
})
const forces = countries.filter(country => records.has(country.id)).sort((a, b) => a.id.localeCompare(b.id)).map(country => ({
  countryId: country.id,
  activePersonnel: records.get(country.id).activePersonnel,
  ...(airports.has(country.id) ? { airRegion: airports.get(country.id).id } : {}),
  ...(!landlocked.has(country.id) && ports.has(country.id) ? { navalRegion: ports.get(country.id).id } : {}),
  ...(records.get(country.id).source ? { source: records.get(country.id).source } : {}),
}))

await writeFile(file('data/catalogs/armed-forces-1999.json'),
  JSON.stringify({ referenceYear: year, source, forces }, null, 2) + '\n')
console.log('Published national totals for ' + forces.length + ' scenario governments.')
