import { readFile, writeFile } from 'node:fs/promises'
import { neighborsOf } from './atlas-topology.mjs'

const file = name => new URL('../' + name, import.meta.url)
const [{ features }, { countries }] = await Promise.all([
  readFile(file('web/public/maps/regions.geojson'), 'utf8').then(JSON.parse),
  readFile(file('data/scenarios/00-world.json'), 'utf8').then(JSON.parse),
])
const regions = new Set(countries.flatMap(country => country.regions.map(region => region.id)))
const neighbors = neighborsOf(features.filter(feature => regions.has(feature.properties.id)))
const links = [...neighbors.keys()].sort().flatMap(from =>
  [...neighbors.get(from)].filter(to => to > from).sort().map(to => JSON.stringify({ from, to })))
await writeFile(file('data/catalogs/formation-network-2000.json'), '{\n  "links": [\n    ' + links.join(',\n    ') + '\n  ]\n}\n')
