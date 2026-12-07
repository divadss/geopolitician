import { execFileSync } from 'node:child_process'
import { copyFileSync, mkdtempSync, readFileSync, rmSync, rmdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import { exteriorEdges } from './atlas-topology.mjs'
import { compactRegions } from './compact-regions.mjs'
import { formatScenario } from './region-aggregation.mjs'

const [input, baseScenario, mapshaper, output = 'web/public/maps', scenarioFile = 'data/scenarios/00-world.json'] = process.argv.slice(2)
if (!input || !baseScenario || !mapshaper) throw new Error('Provide the sovereign atlas directory, its scenario and the Mapshaper CLI.')
if (path.resolve(input) === path.resolve(output) || path.resolve(baseScenario) === path.resolve(scenarioFile)) {
  throw new Error('The atlas and scenario must have separate base and output paths.')
}

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value) => writeFileSync(file, JSON.stringify(value) + '\n')
const collection = features => ({ type: 'FeatureCollection', features })
const file = name => path.join(input, name)
const world = read(baseScenario)
const atlas = read(file('atlas.json'))
const regions = read(file('regions.geojson')).features
const plans = read('data/catalogs/region-groups.json')
const { scenario, replacements } = compactRegions(world, regions, plans)
const affected = regions.filter(feature => replacements.has(feature.properties.id))
if (!affected.length) throw new Error('No regions were eligible for compaction.')

const temporary = mkdtempSync(path.join(tmpdir(), 'worldsim-compact-regions-'))
const partition = path.join(temporary, 'source.geojson')
const dissolved = path.join(temporary, 'groups.geojson')
try {
  const members = affected.map(feature => ({
    ...feature, properties: { ...feature.properties, ...replacements.get(feature.properties.id) },
  }))
  write(partition, collection(members))
  execFileSync(process.execPath, [path.resolve(mapshaper), partition,
    '-dissolve', 'id', 'copy-fields=countryId,name',
    '-o', 'format=geojson', dissolved], { stdio: 'inherit' })
  const merged = read(dissolved).features
  if (merged.length !== new Set(members.map(feature => feature.properties.id)).size) {
    throw new Error('Compaction dropped a regional group.')
  }

  const originalByCountry = Map.groupBy(affected, feature => feature.properties.countryId)
  const mergedByCountry = Map.groupBy(merged, feature => feature.properties.countryId)
  for (const [id, originals] of originalByCountry) {
    const originalBorder = exteriorEdges(originals)
    const mergedBorder = exteriorEdges(mergedByCountry.get(id) ?? [])
    if (originalBorder.size !== mergedBorder.size || [...originalBorder].some(edge => !mergedBorder.has(edge))) {
      throw new Error('Compaction moved the exterior boundary in ' + id)
    }
  }

  const retained = regions.filter(feature => !replacements.has(feature.properties.id))
  const compact = [...retained, ...merged]
  const modeled = new Map(scenario.countries.flatMap(country => country.regions.map(region => [region.id, country.id])))
  if (compact.length !== modeled.size || new Set(compact.map(feature => feature.properties.id)).size !== modeled.size ||
    compact.some(feature => modeled.get(feature.properties.id) !== feature.properties.countryId)) {
    throw new Error('The regional map and scenario do not match.')
  }

  const catalog = new Map(scenario.countries.map(country => [country.id, country.regions
    .map(({ id, name, longitude, latitude }) => ({ id, name, longitude, latitude }))
    .sort((a, b) => a.name.localeCompare(b.name, 'en'))]))
  for (const country of atlas.countries) country.regions = catalog.get(country.id)

  for (const name of ['countries.geojson', 'country-labels.geojson', 'neutral.geojson']) {
    copyFileSync(file(name), path.join(output, name))
  }
  write(path.join(output, 'regions.geojson'), collection(compact))
  write(path.join(output, 'atlas.json'), atlas)
  execFileSync(process.execPath, [fileURLToPath(new URL('./prepare-labels.mjs', import.meta.url)), output, input],
    { stdio: 'inherit' })
  writeFileSync(scenarioFile, formatScenario(scenario))
  console.log('Prepared ' + compact.length + ' model regions. Consolidated groups in ' + originalByCountry.size + ' countries.')
} finally {
  rmSync(partition, { force: true })
  rmSync(dissolved, { force: true })
  rmdirSync(temporary)
}
