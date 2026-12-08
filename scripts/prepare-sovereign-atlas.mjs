import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, rmdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { validateBoundary } from './atlas-topology.mjs'
import { colorizeCountries } from './political-colors.mjs'
import { mergeTerritoryEconomies } from './sovereign-economies.mjs'
import { formatScenario } from './region-aggregation.mjs'

const [input, baseScenario, mapshaper, output = 'web/public/maps', scenario = 'data/scenarios/00-world.json'] = process.argv.slice(2)
if (!input || !baseScenario || !mapshaper) throw new Error('Provide the base map directory, base scenario file and Mapshaper CLI.')
if (path.resolve(input) === path.resolve(output) || path.resolve(baseScenario) === path.resolve(scenario)) {
  throw new Error('The base atlas and scenario must have separate output paths.')
}

const neutralId = '_'
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value) => writeFileSync(file, JSON.stringify(value) + '\n')
const collection = features => ({ type: 'FeatureCollection', features })
const run = (...args) => execFileSync(process.execPath, [path.resolve(mapshaper), ...args], { stdio: 'inherit' })
const policy = read('data/catalogs/sovereignty.json')
const baseAtlas = read(path.join(input, 'atlas.json'))
const territoryById = new Map(baseAtlas.countries.map(country => [country.id, country]))
const outlines = read(path.join(input, 'countries.geojson')).features
const regions = read(path.join(input, 'regions.geojson')).features
const world = read(baseScenario)
const sovereigns = new Set(policy.countries)
const assignments = [
  ...policy.countries.map(id => [id, id]),
  ...Object.entries(policy.regionsByCountry).flatMap(([owner, ids]) => ids.map(id => [id, owner])),
  ...policy.neutral.map(id => [id, neutralId]),
]
const owners = new Map(assignments)
if (assignments.length !== owners.size || owners.size !== territoryById.size ||
  [...territoryById.keys()].some(id => !owners.has(id)) ||
  [...owners.values()].some(owner => owner !== neutralId && !sovereigns.has(owner)) ||
  world.countries.length !== owners.size || world.countries.some(country => !owners.has(country.id))) {
  throw new Error('Every base country and territory must have exactly one valid atlas assignment.')
}

const units = regions.filter(feature => sovereigns.has(feature.properties.countryId))
const regionsById = new Map(units.map(feature => [feature.properties.id, feature]))
for (const outline of outlines) {
  const { id, name } = outline.properties
  const owner = owners.get(id)
  if (owner === id && territoryById.get(id).regions.length > 0) continue
  const feature = { ...outline, properties: { id, countryId: owner, name: policy.regionNames[id] ?? name } }
  units.push(feature)
  if (owner !== neutralId && owner !== id) regionsById.set(id, feature)
}

const active = mergeTerritoryEconomies(world, sovereigns, owners, regionsById, territoryById)
const catalog = active.countries.map(country => {
  const base = territoryById.get(country.id)
  const population = country.regions.reduce((sum, region) => sum + region.population, 0)
  const areaKm2 = country.regions.reduce((sum, region) => sum + region.areaKm2, 0)
  const output = country.regions.reduce((sum, region) => sum + region.monthlyOutputMillions, 0)
  const currency = active.currencies.find(item => item.id === country.currencyId)
  return {
    ...base, population, areaKm2, gdpPerCapita: Math.round(output * 12_000_000 / currency.unitsPerDollar / population),
    regions: country.regions.filter(region => regionsById.has(region.id)).map(({ id, name, longitude, latitude }) =>
      ({ id, name, longitude, latitude })).sort((a, b) => a.name.localeCompare(b.name, 'en')),
  }
}).sort((a, b) => a.name.localeCompare(b.name, 'en'))

const temporary = mkdtempSync(path.join(tmpdir(), 'worldsim-sovereignty-'))
const partition = path.join(temporary, 'units.geojson')
const topology = path.join(temporary, 'sovereigns.topojson')
try {
  write(partition, collection(units))
  run(partition, '-rename-layers', 'units', '-dissolve', 'countryId', '+', 'name=countries',
    '-o', 'target=*', 'format=topojson', 'quantization=1000000', topology)
  const atlas = read(topology)
  const countryShapes = atlas.objects.countries.geometries
  const unitShapes = atlas.objects.units.geometries
  if (countryShapes.length !== sovereigns.size + 1 || unitShapes.length !== units.length) {
    throw new Error('The political partition changed the expected feature count.')
  }
  validateBoundary(countryShapes, unitShapes)

  const neutral = countryShapes.find(shape => shape.properties.countryId === neutralId)
  if (!neutral) throw new Error('The atlas has no neutral land layer.')
  atlas.objects.neutral = { type: 'GeometryCollection',
    geometries: unitShapes.filter(shape => shape.properties.countryId === neutralId).map(shape => ({
      ...shape, properties: { id: shape.properties.id, name: shape.properties.name },
    })),
  }
  atlas.objects.countries.geometries = countryShapes.filter(shape => shape !== neutral)
  for (const shape of atlas.objects.countries.geometries) {
    const id = shape.properties.countryId
    shape.properties = { id, name: territoryById.get(id).name }
  }
  atlas.objects.regions = { type: 'GeometryCollection',
    geometries: unitShapes.filter(shape => regionsById.has(shape.properties.id)) }
  delete atlas.objects.units
  write(topology, atlas)

  for (const layer of ['countries', 'regions', 'neutral']) {
    run(topology, '-o', 'target=' + layer, 'force', 'format=geojson', path.join(output, layer + '.geojson'))
  }
  colorizeCountries(path.join(output, 'countries.geojson'))
  const territories = policy.neutral.map(id => {
    const { name, longitude, latitude } = territoryById.get(id)
    return { id, name, longitude, latitude }
  }).sort((a, b) => a.name.localeCompare(b.name, 'en'))
  write(path.join(output, 'atlas.json'), { referenceYear: baseAtlas.referenceYear, countries: catalog, territories })
  execFileSync(process.execPath, [fileURLToPath(new URL('./prepare-labels.mjs', import.meta.url)), output, input],
    { stdio: 'inherit' })

  writeFileSync(scenario, formatScenario(active))
  console.log('Prepared ' + catalog.length + ' countries and ' + atlas.objects.regions.geometries.length + ' regions.')
} finally {
  rmSync(partition, { force: true })
  rmSync(topology, { force: true })
  rmdirSync(temporary)
}
