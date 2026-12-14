import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { distributePopulation, formatScenario } from './region-aggregation.mjs'
import { writeOpeningProfile } from './opening-profile.mjs'
import { applyOpeningRegionalTotals, openingRegionalTotals } from './opening-regional-totals.mjs'
import { createTransportAccess } from './transport-access.mjs'
import { applyCensusLabor } from './opening-census-labor.mjs'

const args = process.argv.slice(2)
const [gridPath, scenarioPath = 'data/scenarios/00-world.json', mapDirectory = 'web/public/maps'] =
  args.filter(arg => arg !== '--keep-save-generation')
if (!gridPath) throw new Error('Provide the extracted GHS-POP comparison or --refresh-references.')
const refresh = gridPath === '--refresh-references'
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value, indent) => writeFileSync(file, JSON.stringify(value, null, indent) + '\n')
const hash = text => createHash('sha256').update(text).digest('hex')
const pathForMap = file => mapDirectory + '/' + file
const profilePath = 'data/catalogs/world-2000-profile.json'
const catalogName = 'regional-population-2000.json'
const catalogPath = 'data/catalogs/' + catalogName
const evidence = read('data/catalogs/opening-regional-evidence-2000.json')
const references = evidence.regionalReferences
const allocations = new Map([
  ['census', 'Census regional share reconciled to national population'],
  ['population-estimate', 'Published regional population share reconciled to national population'],
])
const profile = read(profilePath)
const scenarioText = readFileSync(scenarioPath, 'utf8').replaceAll('\r\n', '\n')
const world = JSON.parse(scenarioText)
const grid = read(refresh ? catalogPath : gridPath)
if (world.start !== grid.opening || (refresh
  ? world.regionalCalibration !== catalogName || grid.scenarioSha256 !== hash(scenarioText)
  : world.regionalCalibration)) {
  throw new Error(refresh ? 'The regional comparison must match the calibrated scenario.' :
    'Expected the uncalibrated World 2000 opening scenario.')
}

const regionPath = pathForMap('regions.geojson')
const geography = refresh ? null : read(regionPath)
const geometries = new Map(geography?.features.map(feature => [feature.properties.id, feature]))
const accessAt = refresh ? null : createTransportAccess(read('data/catalogs/transport-2000.json').sites)
const sum = (rows, key) => rows.reduce((total, row) => total + row[key], 0)
const tracked = new Map(world.countries.flatMap(country => country.regions.map(region => [region.id, region])))
const activeRoutes = new Set(world.energyLinks.flatMap(link => [link.fromRegionId, link.toRegionId]))
const authoredRegions = new Set(read('data/fixtures/world-start.json').countries.flatMap(country => country.regions.map(region => region.id)))
const audited = refresh ? { ...grid.regions } : {}
if (Object.keys(grid.regions).length !== tracked.size || (!refresh && geometries.size !== tracked.size) ||
  [...tracked.keys()].some(id => !grid.regions[id] || (!refresh && !geometries.has(id))))
  throw new Error('The atlas, scenario and regional population comparison disagree.')

function polygonArea(geometry) {
  const radians = Math.PI / 180
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  const ringArea = ring => {
    let integral = 0
    for (let i = 1; i < ring.length; i++) {
      const [x0, y0] = ring[i - 1]
      const [x1, y1] = ring[i]
      integral += ((x1 - x0 + 540) % 360 - 180) * radians * (Math.sin(y0 * radians) + Math.sin(y1 * radians))
    }
    return Math.abs(integral) * 6371 ** 2 / 2
  }
  return polygons.reduce((area, [boundary, ...holes]) =>
    area + ringArea(boundary) - holes.reduce((total, hole) => total + ringArea(hole), 0), 0)
}

function populationReference(id) {
  const note = evidence.regions[id]
  return note?.populationFromGrid ? grid.regions[id].gridPopulation : note?.population
}

function override(region) {
  const note = evidence.regions[region.id]
  if (!note) return
  const feature = geometries.get(region.id)
  const { name, longitude, latitude, areaKm2, areaFromGeometry } = note
  if (name) {
    region.name = name
    feature.properties.name = name
    profile.sources['regionName-' + region.id] = {
      name, url: note.source, version: note.basis, license: 'Public factual records',
    }
    Object.assign(profile.territories[region.id], { name, source: 'regionName-' + region.id })
  }
  if (longitude !== undefined) {
    Object.assign(region, { longitude, latitude })
    profile.terrain[region.id].transportAccess = accessAt(longitude, latitude)
  }
  if (areaKm2) region.areaKm2 = areaKm2
  if (areaFromGeometry) region.areaKm2 = Number(polygonArea(feature.geometry).toPrecision(8))
}

function record(region, basis, reference) {
  const { government, gridPopulation, samples } = grid.regions[region.id]
  const note = evidence.regions[region.id]
  const referencePopulation = populationReference(region.id)
  audited[region.id] = {
    government, openingPopulation: region.population, gridPopulation, samples, basis,
    ...(note && { referencePopulation, reference: note.populationSource ?? note.source, referenceBasis: note.basis,
      ...(note.areaSource && { areaReference: note.areaSource }) }),
    ...(reference && { referencePopulation: reference.regions[region.id], reference: reference.source,
      referenceDate: reference.date, referenceBasis: reference.basis }),
  }
}

function adjustPopulation(region, population, keys) {
  const ratio = population / region.population
  for (const key of keys) region[key] *= ratio
  region.population = population
}

const economy = ['monthlyOutputMillions', 'essentialEnergy', 'industrialEnergy']
const pendingReferences = new Set(Object.keys(references))
let changed = false
for (const country of world.countries) {
  const reference = references[country.id]
  if (refresh && !reference) continue
  const isDependent = region => region.opening && !Object.hasOwn(reference?.regions ?? {}, region.id)
  const home = country.regions.filter(region => !isDependent(region))
  const dependents = country.regions.filter(isDependent)
  const originalOutput = sum(country.regions, 'monthlyOutputMillions')
  const fixed = home.filter(region => populationReference(region.id) != null)
  const estimated = home.filter(region => populationReference(region.id) == null)
  if (reference) {
    const counts = Object.values(reference.regions)
    if (!pendingReferences.delete(country.id) || counts.length !== estimated.length || !counts.length ||
      counts.some(count => !Number.isSafeInteger(count) || count < 1) ||
      estimated.some(region => !Object.hasOwn(reference.regions, region.id)) ||
      counts.reduce((total, count) => total + count, 0) !== reference.total ||
      !/^(1999|2000)-\d\d-\d\d$/.test(reference.date) ||
      (reference.kind !== 'census' && reference.date < '1999-12-31') ||
      new Date(reference.date).toJSON()?.slice(0, 10) !== reference.date ||
      !allocations.has(reference.kind) || !reference.source || !reference.basis) {
      throw new Error('Invalid opening population reference for ' + country.id)
    }
    if (refresh && estimated.every(({ id }) =>
      audited[id].basis === allocations.get(reference.kind) &&
      audited[id].referencePopulation === reference.regions[id] && audited[id].reference === reference.source &&
      audited[id].referenceDate === reference.date && audited[id].referenceBasis === reference.basis)) continue
    changed = true
  }
  const people = sum(home, 'population')
  const national = evidence.nationalPopulation[country.id]?.population ?? people
  const fixedCounts = fixed.map(region => Math.max(1, populationReference(region.id)))
  const start = national - fixedCounts.reduce((total, count) => total + count, 0) -
    dependents.filter(region => evidence.regions[region.id]?.withinNationalTotal)
      .reduce((total, region) => total + Math.max(1, populationReference(region.id)), 0)
  const gridTotal = estimated.reduce((total, region) => total + (grid.regions[region.id].gridPopulation ?? 0), 0)
  const coverage = gridTotal / sum(estimated, 'population')
  const useGrid = !reference && estimated.length > 1 && coverage >= 0.7 && coverage <= 1.3
  if (estimated.length && start < estimated.length) throw new Error('Population benchmarks exceed national total for ' + country.id)

  const weights = estimated.map(region => {
    if (reference) return reference.regions[region.id]
    const observed = grid.regions[region.id].gridPopulation
    return useGrid && observed > 0 ? observed : region.population * (useGrid ? coverage : 1)
  })
  const weight = weights.reduce((total, value) => total + value, 0)
  const reallocate = reference || fixed.length > 0 || useGrid || start !== people
  if (reallocate && home.length) {
    const counts = distributePopulation(start, weights.map(value => value / weight))
    const derivedDemand = home.filter(region => !authoredRegions.has(region.id))
    const affected = economy.map(key => ({ key, targets: key === 'monthlyOutputMillions' ? home : derivedDemand }))
    const totals = affected.map(({ key, targets }) => ({ key, targets, total: sum(targets, key) }))
    for (const [region, count] of [...fixed.map((region, i) => [region, fixedCounts[i]]), ...estimated.map((region, i) => [region, counts[i]])]) {
      adjustPopulation(region, count, authoredRegions.has(region.id) ? ['monthlyOutputMillions'] : economy)
    }
    for (const { key, targets, total } of totals) {
      if (key === 'monthlyOutputMillions' && estimated.length === 0) continue
      if (total === 0) continue
      const factor = total / sum(targets, key)
      for (const region of targets) region[key] *= factor
    }

    // Redistribute estimated generation on the same basis as population while preserving trade sites and authored plants.
    const flexible = home.filter(region => !activeRoutes.has(region.id) && !authoredRegions.has(region.id))
    const population = sum(flexible, 'population')
    for (const key of ['energyProduction', 'openingEnergyStock']) {
      const total = sum(flexible, key)
      if (total === 0) continue
      for (const region of flexible) region[key] = total * region.population / population
    }
  }
  for (const region of home) {
    if (!refresh) override(region)
    const regionalReference = reference && Object.hasOwn(reference.regions, region.id) ? reference : undefined
    const allocation = regionalReference ? allocations.get(regionalReference.kind) :
      useGrid && grid.regions[region.id].gridPopulation > 0 ? 'GHS-POP regional share reconciled to national population' :
        evidence.nationalPopulation[country.id]?.basis ?? (home.length === 1 ? 'National opening population' : 'Fallback regional allocation')
    record(region, regionalReference ? allocation : evidence.regions[region.id]?.basis ?? allocation, regionalReference)
  }

  for (const region of refresh ? [] : dependents) {
    const reference = populationReference(region.id)
    if (reference != null) {
      const keys = activeRoutes.has(region.id) ? economy : [...economy, 'energyProduction', 'openingEnergyStock']
      adjustPopulation(region, Math.max(1, reference), keys)
    }
    override(region)
    record(region, evidence.regions[region.id]?.basis ?? 'Separate opening territorial estimate')
  }
  const outputRatio = sum(country.regions, 'monthlyOutputMillions') / originalOutput
  if (Math.abs(outputRatio - 1) > 1e-12) country.openingDebtMillions *= outputRatio
}
if (pendingReferences.size) throw new Error('Unknown opening population reference governments: ' + [...pendingReferences].join(', '))
for (const country of world.countries) {
  if (applyCensusLabor(country, evidence.nationalLabor?.[country.id] ?? references[country.id])) changed = true
}
if (Object.values(audited).some(row => row.referenceDate && !references[row.government]))
  throw new Error('Rebuild from the uncalibrated scenario to remove a regional reference.')
if (refresh && !changed && grid.regionalReferences) {
  console.log('The published regional population references are already applied.')
  process.exit(0)
}

const atlasPath = pathForMap('atlas.json')
const atlas = read(atlasPath)
applyOpeningRegionalTotals(atlas, openingRegionalTotals(world, profile))
for (const country of refresh ? [] : atlas.countries) {
  for (const region of country.regions) {
    const { name, longitude, latitude } = tracked.get(region.id)
    Object.assign(region, { name: profile.territories[region.id].name ?? name, longitude, latitude })
  }
  country.regions.sort((a, b) => a.name.localeCompare(b.name, 'en'))
}

world.regionalCalibration = catalogName
world.securityCatalog = 'security-2000.json'
if (!refresh || (changed && !args.includes('--keep-save-generation')))
  world.saveGeneration = Math.max(13, world.saveGeneration + 1)
let scenario = formatScenario(world)
// A numeric refresh can keep the hand-formatted catalog and policy declarations intact.
if (refresh && args.includes('--keep-save-generation')) {
  const marker = '\n  "countries": ['
  if (scenarioText.includes(marker)) scenario = scenarioText.slice(0, scenarioText.indexOf(marker)) + scenario.slice(scenario.indexOf(marker))
}
writeFileSync(scenarioPath, scenario)
if (!refresh) {
  write(regionPath, geography)
  writeOpeningProfile(profilePath, profile)
}
write(atlasPath, atlas)
write(catalogPath, {
  opening: grid.opening, source: grid.source, methodology: grid.methodology,
  rasterPopulation: grid.rasterPopulation, scenarioSha256: hash(scenario),
  nationalPopulation: evidence.nationalPopulation,
  regionalReferences: Object.fromEntries(Object.entries(references).map(([id, { kind, date, source, basis, total, regions }]) =>
    [id, { kind, date, source, basis, total, regionCount: Object.keys(regions).length }])),
  regions: audited,
}, 2)
console.log('Calibrated the opening and recorded population evidence for ' + Object.keys(audited).length + ' regions.')
