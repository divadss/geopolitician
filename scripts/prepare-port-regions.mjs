import { readFileSync, writeFileSync } from 'node:fs'
import { ringContains } from './atlas-topology.mjs'

const read = path => JSON.parse(readFileSync(path, 'utf8'))
const { countries } = read('data/scenarios/00-world.json')
const { features } = read('web/public/maps/regions.geojson')
const { sites } = read('data/catalogs/transport-2000.json')
const names = new Map(countries.map(c => [c.name, c.id]))
const owners = new Map(countries.flatMap(c => c.regions.map(r => [r.id, c.id])))
const aliases = {
  China:'CHN', 'United States':'USA', Türkiye:'TUR', 'Côte d’Ivoire':'CIV', 'St. Helena':'GBR',
  'Christmas Island':'AUS', 'Antigua & Barbuda':'ATG', 'Trinidad & Tobago':'TTO', Bahamas:'BHS',
  'Congo - Brazzaville':'COG', 'Congo - Kinshasa':'COD', 'U.S. Virgin Islands':'USA',
  'St. Lucia':'LCA', 'St. Vincent & Grenadines':'VCT', 'Caribbean Netherlands':'NLD', 'Myanmar (Burma)':'MMR',
}
const areas = features.filter(f => owners.has(f.properties.id)).map(({ properties, geometry }) => ({
  id: properties.id, rings: geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates,
}))
// Quays often lie just outside a simplified coast. Minimise distance to an
// edge of the named country's polygons, never to an unrelated region centre.
function distance({ longitude:x, latitude:y }, area) {
  const scale = Math.cos(y * Math.PI / 180)
  let best = Infinity
  for (const [outer, ...holes] of area.rings) {
    if (ringContains(outer,x,y) && !holes.some(r => ringContains(r,x,y))) return 0
    for (let i=1; i<outer.length; i++) {
      const [a,b] = outer[i-1], [c,d] = outer[i]
      const dx=(c-a)*scale, dy=d-b, u=(x-a)*scale, v=y-b
      const t = Math.max(0, Math.min(1, (u*dx+v*dy)/(dx*dx+dy*dy || 1)))
      best = Math.min(best, Math.hypot(u-t*dx, v-t*dy)*111.2)
    }
  }
  return best
}
const regions = {}
for (const site of sites.filter(s => s.kind === 'port')) {
  // Tanjong Pagar lies in the central area. The rounded offshore point
  // falls on the opposite side of the simplified district boundary.
  if (site.id === 'port-singapore') { regions[site.id] = 'SG-01'; continue }
  const place = site.location.split(', ').at(-1)
  const owner = aliases[place] ?? names.get(place) ?? countries.find(c => c.regions.some(r => r.name===place))?.id
  const match = areas.filter(a => owners.get(a.id) === owner)
    .map(a => ({ id:a.id, km:distance(site,a) })).sort((a,b) => a.km-b.km)[0]
  if (!match || match.km > 25) {
    console.warn(site.id, site.name, place, owner, match)
    continue
  }
  regions[site.id] = match.id
}
writeFileSync('data/catalogs/port-regions-2000.json', JSON.stringify(regions,null,2)+'\n')
