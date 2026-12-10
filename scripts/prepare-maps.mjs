import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { colorizeCountries } from './political-colors.mjs'
import { validateBoundary } from './atlas-topology.mjs'
import { crimeanRegions } from './crimea-opening.mjs'

const [input, output, mapshaper, scenarioPath = 'data/scenarios/00-world.json'] = process.argv.slice(2)
if (!input || !output || !mapshaper) throw new Error('Provide input and output directories and the Mapshaper CLI path.')

function read(file) {
  return JSON.parse(readFileSync(file, 'utf8'))
}

function write(file, value) {
  writeFileSync(file, JSON.stringify(value) + '\n')
}

function run(...args) {
  execFileSync(process.execPath, [path.resolve(mapshaper), ...args], { stdio: 'inherit' })
}

function observations(name) {
  const [metadata, entries] = read(path.join(input, name + '.json'))
  if (!entries || metadata.pages !== 1 || entries.some(row => row.date !== '2000')) {
    throw new Error('Expected a complete year-2000 World Bank response for ' + name)
  }
  return new Map(entries.filter(row => row.countryiso3code && Number.isFinite(row.value))
    .map(row => [row.countryiso3code, row.value]))
}

const temp = mkdtempSync(path.join(tmpdir(), 'worldsim-atlas-'))
try {
  const inputs = [
    ['ne_10m_admin_0_countries', 'ADM0_A3,NAME_EN,ADMIN,ISO_A3_EH,WB_A3,LABEL_X,LABEL_Y', 'countries'],
    ['ne_10m_admin_1_states_provinces', 'adm0_a3,iso_3166_2,adm1_code,name_en,name,latitude,longitude', 'regions'],
  ]
  for (const [file, fields, name] of inputs) {
    run(path.join(input, file + '.shp'), '-filter-fields', fields, '-o', 'format=geojson',
      'precision=0.000001', path.join(temp, 'source-' + name + '.geojson'))
  }

  const countries = read(path.join(temp, 'source-countries.geojson')).features
  const regions = read(path.join(temp, 'source-regions.geojson')).features
  const modeled = new Map(read(scenarioPath).countries.map(country => [country.id, country]))
  const modeledRegions = new Map([...modeled.values()].flatMap(country => country.regions.map(region => [region.id, region])))
  const countryIds = new Set(countries.map(country => country.properties.ADM0_A3))
  const parents = new Set(regions.map(region => region.properties.adm0_a3))
  const isoCounts = Map.groupBy(regions, region => region.properties.iso_3166_2)
  const usedIds = new Set(countryIds)
  const czechCodes = {
    'CZ-PR': 'CZ-10', 'CZ-ST': 'CZ-20', 'CZ-JC': 'CZ-31', 'CZ-PL': 'CZ-32',
    'CZ-KA': 'CZ-41', 'CZ-US': 'CZ-42', 'CZ-LI': 'CZ-51', 'CZ-KR': 'CZ-52',
    'CZ-PA': 'CZ-53', 'CZ-VY': 'CZ-63', 'CZ-JM': 'CZ-64', 'CZ-OL': 'CZ-71',
    'CZ-ZL': 'CZ-72', 'CZ-MO': 'CZ-80',
  }
  const subdivisions = new Map(countries.map(country => [country.properties.ADM0_A3, []]))
  const units = regions.map(({ geometry, properties }) => {
    const { adm0_a3: sourceCountry, iso_3166_2: iso, adm1_code: code } = properties
    const id = czechCodes[iso] ?? (/^[A-Z]{2}-[A-Z0-9]+$/.test(iso) && isoCounts.get(iso).length === 1 ? iso : code)
    const countryId = crimeanRegions[id]?.sovereign ?? sourceCountry
    if (!countryIds.has(countryId)) throw new Error('Missing national parent for ' + code)
    if (usedIds.has(id)) throw new Error('Duplicate atlas code ' + id)
    usedIds.add(id)
    const model = modeledRegions.get(id)
    const name = model?.name ?? (properties.name_en || properties.name)
    subdivisions.get(countryId).push({
      id, name, longitude: model?.longitude ?? properties.longitude, latitude: model?.latitude ?? properties.latitude,
    })
    return { type: 'Feature', properties: { id, countryId, name }, geometry }
  })
  for (const { properties, geometry } of countries) {
    const id = properties.ADM0_A3
    if (!parents.has(id)) units.push({ type: 'Feature', properties: { id, countryId: id }, geometry })
  }

  const partition = path.join(temp, 'units.geojson')
  const topology = path.join(temp, 'atlas.topojson')
  write(partition, { type: 'FeatureCollection', features: units })
  run(partition, '-rename-layers', 'units', '-clean', 'overlap-rule=min-area', 'rewind', '-simplify', '12%', 'keep-shapes', '-clean', 'overlap-rule=min-area', 'rewind',
    '-dissolve', 'countryId', '+', 'name=countries',
    '-o', 'target=*', 'format=topojson', 'quantization=1000000', topology)
  const atlas = read(topology)
  const countryShapes = atlas.objects.countries.geometries
  const unitShapes = atlas.objects.units.geometries
  if (countryShapes.length !== countryIds.size || unitShapes.length !== units.length) {
    throw new Error('Map simplification dropped an atlas feature.')
  }
  validateBoundary(countryShapes, unitShapes)
  const population = observations('pop')
  const gdp = observations('gdp')
  const area = observations('area')
  const { regionsByCountry } = read(new URL('../data/catalogs/sovereignty.json', import.meta.url))
  const ownerByRegion = new Map(Object.entries(regionsByCountry).flatMap(([owner, ids]) => ids.map(id => [id, owner])))
  const catalog = countries.map(({ properties }) => {
    const id = properties.ADM0_A3
    const owner = ownerByRegion.get(id)
    const statsCode = [properties.ISO_A3_EH, properties.WB_A3, id].find(code =>
      code !== owner && (population.has(code) || gdp.has(code) || area.has(code)))
    const people = population.get(statsCode) ?? null
    const output = gdp.get(statsCode)
    return {
      id, name: modeled.get(id)?.name ?? (properties.NAME_EN || properties.ADMIN),
      longitude: properties.LABEL_X, latitude: properties.LABEL_Y,
      population: people, areaKm2: area.get(statsCode) ?? null,
      gdpPerCapita: people > 0 && output !== undefined ? Math.round(output / people) : null,
      regions: subdivisions.get(id).sort((a, b) => a.name.localeCompare(b.name, 'en')),
    }
  }).sort((a, b) => a.name.localeCompare(b.name, 'en'))

  const byId = new Map(catalog.map(country => [country.id, country]))
  for (const shape of countryShapes) {
    const id = shape.properties.countryId
    shape.properties = { id, name: byId.get(id).name }
  }
  atlas.objects.units.geometries = unitShapes.filter(shape => shape.properties.id !== shape.properties.countryId)
  atlas.objects.regions = atlas.objects.units
  delete atlas.objects.units
  write(topology, atlas)
  for (const layer of ['countries', 'regions']) {
    run(topology, '-o', 'target=' + layer, 'force', 'format=geojson', path.join(output, layer + '.geojson'))
  }
  colorizeCountries(path.join(output, 'countries.geojson'))
  write(path.join(output, 'atlas.json'), { referenceYear: 2000, countries: catalog })
  execFileSync(process.execPath, [fileURLToPath(new URL('./prepare-labels.mjs', import.meta.url)), output], { stdio: 'inherit' })
  console.log('Prepared ' + catalog.length + ' national outlines and ' + atlas.objects.regions.geometries.length + ' subdivisions.')
} finally {
  rmSync(temp, { recursive: true, force: true })
}

