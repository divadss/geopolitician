import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, rmdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { exteriorEdges } from './atlas-topology.mjs'
import { colorizeCountries } from './political-colors.mjs'
import { formatScenario } from './region-aggregation.mjs'

const [input, baseScenario, mapshaper, output = 'web/public/maps', scenarioFile = 'data/scenarios/00-world.json'] = process.argv.slice(2)
if (!input || !baseScenario || !mapshaper || path.resolve(input) === path.resolve(output) ||
  path.resolve(baseScenario) === path.resolve(scenarioFile)) {
  throw new Error('Provide the compact atlas, its scenario and the Mapshaper CLI with separate output paths.')
}

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value) => writeFileSync(file, JSON.stringify(value) + '\n')
const collection = features => ({ type: 'FeatureCollection', features })
const base = name => read(path.join(input, name))
const { administrations, regionalAttachments, currencies } = read('data/catalogs/territorial-administrations-2000.json')
const atlas = base('atlas.json')
const countries = base('countries.geojson').features
const regions = base('regions.geojson').features
const neutral = base('neutral.geojson').features
const world = read(baseScenario)
const territoryFeatures = new Map(neutral.map(feature => [feature.properties.id, feature]))
const territoryEntries = new Map(atlas.territories.map(territory => [territory.id, territory]))
const regionFeatures = new Map(regions.map(feature => [feature.properties.id, feature]))
const classified = new Set([...Object.keys(administrations), ...Object.keys(regionalAttachments)])
if (classified.size !== Object.keys(administrations).length + Object.keys(regionalAttachments).length ||
  [...classified].some(id => !territoryFeatures.has(id) || !territoryEntries.has(id))) {
  throw new Error('Every administration or attachment must reference a different neutral atlas territory.')
}

const attachments = Map.groupBy(Object.entries(regionalAttachments), ([, regionId]) => regionId)
const regionAdditions = []
const regionPatches = new Map()
const countryPatches = new Map()
for (const [regionId, links] of attachments) {
  const region = regionFeatures.get(regionId)
  const countryId = region?.properties.countryId
  const country = countries.find(feature => feature.properties.id === countryId)
  if (!region || !country) throw new Error('Unknown administering region ' + regionId)
  const polygons = links.map(([id]) => territoryFeatures.get(id))
  regionPatches.set(regionId, [region, ...polygons])
  const members = countryPatches.get(countryId) ?? [country]
  members.push(...polygons)
  countryPatches.set(countryId, members)
}

for (const currency of currencies) {
  if (world.currencies.some(item => item.id === currency.id)) throw new Error('Duplicate currency ' + currency.id)
  world.currencies.push(currency)
}

for (const [id, { status, population, areaKm2, gdpUsd, industrialShare, monthlyEnergy, country }] of Object.entries(administrations)) {
  const { name, longitude, latitude } = territoryEntries.get(id)
  const currency = world.currencies.find(item => item.id === country.currencyId)
  if (!currency) throw new Error('Unknown currency for ' + id)
  world.countries.push({
    id, name, ...country, regions: [{
      id, name, population, areaKm2, industrialShare, longitude, latitude,
      monthlyOutputMillions: gdpUsd * currency.unitsPerDollar / 12_000_000,
      energyProduction: monthlyEnergy, essentialEnergy: monthlyEnergy * 0.55,
      industrialEnergy: monthlyEnergy * 0.45, openingEnergyStock: monthlyEnergy * 0.08,
    }],
  })
  countries.push(territoryFeatures.get(id))
  regionAdditions.push({ ...territoryFeatures.get(id), properties: { id, name, countryId: id } })
  atlas.countries.push({
    id, name, longitude, latitude, population, areaKm2, gdpPerCapita: Math.round(gdpUsd / population),
    administration: status, regions: [],
  })
}

function patchGeometry(features, patches, temporary, name) {
  const source = path.join(temporary, name + '-parts.geojson')
  const dissolved = path.join(temporary, name + '-merged.geojson')
  write(source, collection([...patches.values()].flatMap(([original, ...additions]) =>
    [original, ...additions.map(feature => ({ ...feature, properties: original.properties }))])))
  execFileSync(process.execPath, [path.resolve(mapshaper), source, '-dissolve', 'id', '-o', 'format=geojson', dissolved],
    { stdio: 'inherit' })
  const merged = new Map(read(dissolved).features.map(feature => [feature.properties.id, feature]))
  if (merged.size !== patches.size) throw new Error('Mapshaper changed the number of ' + name)
  return features.map(feature => {
    const parts = patches.get(feature.properties.id)
    if (!parts) return feature
    const update = merged.get(feature.properties.id)
    const before = exteriorEdges(parts)
    const after = exteriorEdges([update])
    if (before.size !== after.size || [...before].some(edge => !after.has(edge))) {
      throw new Error('Attaching territory moved the exterior boundary of ' + feature.properties.id)
    }
    return { ...feature, geometry: update.geometry }
  })
}

const temporary = mkdtempSync(path.join(tmpdir(), 'worldsim-administrations-'))
try {
  const outlines = patchGeometry(countries, countryPatches, temporary, 'countries')
  const subdivisions = [...patchGeometry(regions, regionPatches, temporary, 'regions'), ...regionAdditions]
  for (const id of countryPatches.keys()) {
    const outline = exteriorEdges(outlines.filter(feature => feature.properties.id === id))
    const border = exteriorEdges(subdivisions.filter(feature => feature.properties.countryId === id))
    if (outline.size !== border.size || [...outline].some(edge => !border.has(edge))) {
      throw new Error('Attached regional boundaries do not match ' + id)
    }
  }
  atlas.countries.sort((a, b) => a.name.localeCompare(b.name, 'en'))
  atlas.territories = atlas.territories.filter(territory => !classified.has(territory.id))
  world.saveGeneration++

  const countryFile = path.join(output, 'countries.geojson')
  write(countryFile, collection(outlines))
  colorizeCountries(countryFile, true)
  write(path.join(output, 'regions.geojson'), collection(subdivisions))
  write(path.join(output, 'neutral.geojson'), collection(neutral.filter(feature => !classified.has(feature.properties.id))))
  write(path.join(output, 'atlas.json'), atlas)
  execFileSync(process.execPath, [fileURLToPath(new URL('./prepare-labels.mjs', import.meta.url)), output, input],
    { stdio: 'inherit' })
  writeFileSync(scenarioFile, formatScenario(world))
  console.log('Prepared ' + world.countries.length + ' model governments and ' + subdivisions.length + ' model regions.')
} finally {
  for (const layer of ['countries', 'regions']) {
    for (const file of ['parts', 'merged']) rmSync(path.join(temporary, layer + '-' + file + '.geojson'), { force: true })
  }
  rmdirSync(temporary)
}
