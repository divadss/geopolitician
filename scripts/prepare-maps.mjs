import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'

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

function arcIds(arcs) {
  return arcs.flat(Infinity).map(index => index < 0 ? ~index : index)
}

function politicalColors(countryShapes) {
  const owners = new Map()
  const neighbors = new Map(countryShapes.map(shape => [shape.properties.countryId, new Set()]))
  for (const shape of countryShapes) {
    const id = shape.properties.countryId
    for (const arc of new Set(arcIds(shape.arcs))) {
      const other = owners.get(arc)
      if (other) {
        neighbors.get(id).add(other)
        neighbors.get(other).add(id)
      } else {
        owners.set(arc, id)
      }
    }
  }

  const colors = new Map()
  const shades = [46, 54, 61]
  const saturations = [43, 53]
  const choices = shades.flatMap(light => saturations.flatMap(saturation =>
    Array.from({ length: 60 }, (_, index) => ({ hue: index * 6, light, saturation }))))
  const ids = [...neighbors.keys()].sort((a, b) => neighbors.get(b).size - neighbors.get(a).size || a.localeCompare(b))
  for (const [position, id] of ids.entries()) {
    const nearby = [...neighbors.get(id)].map(neighbor => colors.get(neighbor)).filter(Boolean)
    const preferred = (position * 137.508) % 360
    const score = color => Math.min(180, ...nearby.map(other => hueDistance(color.hue, other.hue))) -
      hueDistance(color.hue, preferred) * 0.02
    let best = 0
    for (let index = 1; index < choices.length; index++) {
      if (score(choices[index]) > score(choices[best])) best = index
    }
    colors.set(id, choices.splice(best, 1)[0])
  }
  return new Map([...colors].map(([id, color]) => [id, 'hsl(' + color.hue + ',' + color.saturation + '%,' + color.light + '%)']))
}

function hueDistance(a, b) {
  const difference = Math.abs(a - b)
  return Math.min(difference, 360 - difference)
}

function validateBoundary(countryShapes, units) {
  const arcCounts = new Map(countryShapes.map(shape => [shape.properties.countryId, new Map()]))
  for (const unit of units) {
    const counts = arcCounts.get(unit.properties.countryId)
    for (const arc of arcIds(unit.arcs)) counts.set(arc, (counts.get(arc) ?? 0) + 1)
  }

  for (const shape of countryShapes) {
    const counts = arcCounts.get(shape.properties.countryId)
    const exterior = new Set([...counts].filter(([, count]) => count === 1).map(([arc]) => arc))
    const outline = new Set(arcIds(shape.arcs))
    if (outline.size !== exterior.size || [...outline].some(arc => !exterior.has(arc))) {
      throw new Error('Subdivision edges do not match the outline of ' + shape.properties.countryId)
    }
  }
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
    const { adm0_a3: countryId, iso_3166_2: iso, adm1_code: code } = properties
    if (!countryIds.has(countryId)) throw new Error('Missing national parent for ' + code)
    const id = czechCodes[iso] ?? (/^[A-Z]{2}-[A-Z0-9]+$/.test(iso) && isoCounts.get(iso).length === 1 ? iso : code)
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
  const colors = politicalColors(countryShapes)
  const population = observations('pop')
  const gdp = observations('gdp')
  const area = observations('area')
  const catalog = countries.map(({ properties }) => {
    const id = properties.ADM0_A3
    const statsCode = [properties.ISO_A3_EH, properties.WB_A3, id].find(code =>
      population.has(code) || gdp.has(code) || area.has(code))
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
    shape.properties = { id, name: byId.get(id).name, color: colors.get(id) }
  }
  atlas.objects.units.geometries = unitShapes.filter(shape => shape.properties.id !== shape.properties.countryId)
  atlas.objects.regions = atlas.objects.units
  delete atlas.objects.units
  write(topology, atlas)
  for (const layer of ['countries', 'regions']) {
    run(topology, '-o', 'target=' + layer, 'force', 'format=geojson', path.join(output, layer + '.geojson'))
  }
  write(path.join(output, 'atlas.json'), { referenceYear: 2000, countries: catalog })
  console.log('Prepared ' + catalog.length + ' national outlines and ' + atlas.objects.regions.geometries.length + ' subdivisions.')
} finally {
  rmSync(temp, { recursive: true, force: true })
}

