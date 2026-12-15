import { readFileSync, writeFileSync } from 'node:fs'
import { ringContains } from './atlas-topology.mjs'

const read = path => JSON.parse(readFileSync(path, 'utf8'))
const { countries } = read('data/scenarios/00-world.json')
const { features } = read('web/public/maps/regions.geojson')
const { sites } = read('data/catalogs/transport-2000.json')
const owners = new Map(countries.flatMap(c => c.regions.map(r => [r.id, c.id])))
const polygons = features.filter(f => owners.has(f.properties.id)).flatMap(({ properties, geometry }) =>
  (geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates).map(rings => ({
    id: properties.id, rings,
    bounds: rings[0].reduce(([west, south, east, north], [x, y]) =>
      [Math.min(west, x), Math.min(south, y), Math.max(east, x), Math.max(north, y)], [180, 90, -180, -90]),
  })))
function locate(x, y) {
  return polygons.find(({ bounds: [west, south, east, north], rings }) =>
    x >= west && x <= east && y >= south && y <= north && ringContains(rings[0], x, y) &&
    !rings.slice(1).some(ring => ringContains(ring, x, y)))?.id
}
const airports = sites.filter(s => s.kind === 'airport')
// Some islands, reclaimed runways and border airports fall outside the
// simplified region polygon. Use the airport locality in the site catalog.
const exceptions = {
  'hong-kong-chek-lap-kok': 'HKG', 'singapore-changi': 'SG-04', lca: 'CY-03', akl: 'NZ-AUK',
  sxm: 'SXM', dps: 'ID-BA', aua: 'ABW', rek: 'IS-0', hir: 'SB-GU', maj: 'MH-T',
  mle: 'MDV-5234', bgi: 'BB-01', stt: 'VIR', sez: 'SC-21', gcm: 'CYM', pls: 'TCA',
  lce: 'HN-AT', tbu: 'TO-04', spn: 'MNP', eis: 'VGB', svd: 'VC-04', dza: 'FR-YT',
  ppg: 'ASM', ror: 'PW-224', inu: 'NR-12', pni: 'FM-PNI', wls: 'WLF', tms: 'ST-S',
  gib: 'GIB', phl: 'US-PA', nce: 'FR-06', bki: 'MY-12', ktn: 'US-AK', sdq: 'DO-OZAMA',
  wlg: 'NZ-WGN', jnu: 'US-AK', fnc: 'PT-30', kin: 'JM-06', tos: 'NO-19', boo: 'NO-18',
  ade: 'YE-AD', ctg: 'CO-BOL', zuh: 'CN-GD', vte: 'LAO-3283',
}
const regions = {}
for (const site of airports) {
  if (/heliport/i.test(site.name)) continue
  const region = exceptions[site.id.slice(8)] ?? locate(site.longitude, site.latitude)
  if (!region) continue // A remote island with no corresponding region is not a mainland airport.
  if (!owners.has(region)) throw Error('Unknown airport region ' + region)
  regions[site.id] = region
}
writeFileSync('data/catalogs/airport-regions-2000.json', JSON.stringify(regions, null, 2) + '\n')
