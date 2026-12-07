import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import path from 'node:path'
import { nationalStatistics } from './world-statistics.mjs'

const [input, maps = 'web/public/maps', output = 'data/scenarios/00-world.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory with year-2000 World Bank and CLDR data.')

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const clamp = (value, min, max) => Math.min(max, Math.max(min, value))
const round = value => Number(value.toPrecision(10))
const yearStart = '2000-01-01'
const radians = Math.PI / 180

const indicators = new Map()
function indicator(name) {
  if (indicators.has(name)) return indicators.get(name)
  const [metadata, entries] = read(path.join(input, name + '.json'))
  if (metadata.pages !== 1 || !entries || entries.some(row => row.date !== '2000')) {
    throw new Error('Expected a complete calendar-year 2000 response for ' + name)
  }
  const values = new Map(entries.filter(row => row.countryiso3code && Number.isFinite(row.value))
    .map(row => [row.countryiso3code, row.value]))
  indicators.set(name, values)
  return values
}

function surface(ring) {
  let sum = 0
  for (let index = 1; index < ring.length; index++) {
    const [lon0, lat0] = ring[index - 1]
    const [lon1, lat1] = ring[index]
    const span = (lon1 - lon0 + 540) % 360 - 180
    sum += span * radians * (Math.sin(lat0 * radians) + Math.sin(lat1 * radians))
  }
  return Math.abs(sum) * 6371 ** 2 / 2
}

function area(geometry) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  return Math.max(0.001, polygons.reduce((sum, [outline, ...holes]) =>
    sum + surface(outline) - holes.reduce((total, hole) => total + surface(hole), 0), 0))
}

function distributePopulation(population, shares) {
  const exact = shares.map(share => share * (population - shares.length))
  const counts = exact.map(value => Math.floor(value) + 1)
  let remaining = population - counts.reduce((sum, count) => sum + count, 0)
  const order = exact.map((value, index) => ({ index, fraction: value - Math.floor(value) }))
    .sort((a, b) => b.fraction - a.fraction)
  for (const { index } of order) {
    if (remaining-- === 0) break
    counts[index]++
  }
  return counts
}

function distance(a, b) {
  const dLatitude = (b.latitude - a.latitude) * radians / 2
  const dLongitude = (b.longitude - a.longitude) * radians / 2
  const haversine = Math.sin(dLatitude) ** 2 + Math.cos(a.latitude * radians) *
    Math.cos(b.latitude * radians) * Math.sin(dLongitude) ** 2
  return 12_742 * Math.asin(Math.sqrt(Math.min(1, haversine)))
}

const observations = {
  industry: indicator('industry'), exchange: indicator('exchange'), energy: indicator('energy'),
  imports: indicator('imports'), gdp: indicator('gdp'),
}
const iso2 = new Map(read(path.join(input, 'countries.json'))[1].filter(country => country.region.id !== 'NA')
  .map(country => [country.id, country.iso2Code]))
const currencyData = read(path.join(input, 'currencies.json')).supplemental.currencyData.region
const regimeData = readFileSync(path.join(input, 'regimes.csv'), 'utf8')
const regimes = new Map([...regimeData.matchAll(/,([A-Z]{3}),2000,(Closed autocracy|Electoral autocracy|Electoral democracy|Liberal democracy)(?=\r?\n|$)/g)]
  .map(([, code, regime]) => [code, regime]))
if (regimes.size < 100) throw new Error('The political regime input does not cover the reference year.')
const world = read('data/fixtures/world-start.json')
const authored = new Map(world.countries.map(country => [country.id, country]))
const currencies = new Map(world.currencies.map(currency => [currency.id, currency]))
const atlas = read(path.join(maps, 'atlas.json'))
const areas = new Map()
for (const name of ['countries', 'regions']) {
  for (const feature of read(path.join(maps, name + '.geojson')).features) {
    areas.set(feature.properties.id, area(feature.geometry))
  }
}

const territoryAliases = { PSX: 'PSE', SDS: 'SSD', KOS: 'XKX' }
const regionalFlags = { ALD: 'AX', TWN: 'TW', KOS: 'XK', VAT: 'VA', FLK: 'FK', COK: 'CK', NIU: 'NU',
  BLM: 'BL', SHN: 'SH', SPM: 'PM', WLF: 'WF', MSR: 'MS', PCN: 'PN', WSB: 'GB', ESB: 'GB',
  ATF: 'TF', IOT: 'IO', HMD: 'HM', NFK: 'NF', SGS: 'GS', UMI: 'UM', AIA: 'AI', SAH: 'EH' }
const supplements = {
  TWN: { population: 22_277_000, gdp: 330_725_000_000, currency: 'TWD', exchange: 31.23,
    unemployment: 2.99, laborForce: 9_784_000 },
  ATA: { population: 1_000 },
}
const elections = read('data/catalogs/elections-2000.json')

function currencyFor(code, flag, supplemental) {
  const timeline = currencyData[flag] ?? []
  const legalTender = timeline.flatMap(row => Object.entries(row)).find(([, dates]) =>
    dates._tender !== 'false' && (!dates._from || dates._from <= yearStart) && (!dates._to || dates._to >= yearStart))?.[0]
  const id = supplemental?.currency ?? legalTender ?? 'USD'
  if (!currencies.has(id)) {
    const laterTender = timeline.flatMap(row => Object.entries(row)).find(([, dates]) =>
      dates._tender !== 'false' && !dates._to)?.[0]
    const rate = supplemental?.exchange ?? (laterTender === id && flag === iso2.get(code) ? observations.exchange.get(code) : null)
    currencies.set(id, { id, name: id, referenceRate: 0.05, unitsPerDollar: rate > 0 ? rate : 1 })
  }
  return currencies.get(id)
}

const routeRegions = new Map()
const participants = []
const expanded = atlas.countries.map(country => {
  const original = authored.get(country.id)
  if (original && original.regions.length > 1) return { ...original, regime: regimes.get(country.id) ?? original.regime }
  const fixed = original?.regions[0]
  const code = territoryAliases[country.id] ?? country.id
  const flag = iso2.get(code) ?? regionalFlags[country.id] ?? ''
  const supplemental = supplements[country.id]
  const currency = original ? currencies.get(original.currencyId) : currencyFor(code, flag, supplemental)
  const sub = country.regions.length ? country.regions : [country]
  const geographicAreas = sub.map(region => areas.get(region.id) ?? 0.001)
  const geographicArea = geographicAreas.reduce((sum, value) => sum + value, 0)
  const weights = geographicAreas.map(value => value ** 0.62)
  const weight = weights.reduce((sum, value) => sum + value, 0)
  const shares = weights.map(value => value / weight)
  const landArea = fixed?.areaKm2 ?? (country.areaKm2 > 0 ? country.areaKm2 : geographicArea)
  const people = Math.max(sub.length, fixed?.population ?? country.population ?? supplemental?.population ??
    Math.max(1, Math.min(1_000_000, Math.round(landArea * 3))))
  const population = distributePopulation(people, shares)
  const reportedOutput = observations.gdp.get(code) ?? supplemental?.gdp ?? (country.gdpPerCapita ?? 2500) * people
  const nationalOutput = fixed?.monthlyOutputMillions ?? reportedOutput * currency.unitsPerDollar / 12_000_000
  const industrialShare = fixed?.industrialShare ?? clamp((observations.industry.get(code) ?? 29) / 100, 0.04, 0.82)
  const demand = Math.max(0.00001, (observations.energy.get(code) ?? 1500) * people / 1_200_000_000)
  const essential = fixed?.essentialEnergy ?? demand * 0.55
  const industrial = fixed?.industrialEnergy ?? demand * 0.45
  const transferred = fixed ? world.energyLinks.filter(link => link.fromRegionId === fixed.id)
    .reduce((sum, link) => sum + link.monthlyUnits, 0) : 0
  const production = fixed ? fixed.energyProduction - transferred : essential + industrial

  const regions = sub.map((region, index) => {
    const share = population[index] / people
    return {
      id: region.id, name: region.name, population: population[index],
      areaKm2: round(landArea * geographicAreas[index] / geographicArea), industrialShare,
      monthlyOutputMillions: round(nationalOutput * share), energyProduction: round(production * share),
      essentialEnergy: round(essential * share), industrialEnergy: round(industrial * share),
      openingEnergyStock: round((fixed?.openingEnergyStock ?? demand * 0.08) * share),
      longitude: region.longitude, latitude: region.latitude,
    }
  })
  const hub = country.id === 'NOR' ? regions.find(region => region.id === 'NO-11') :
    regions.reduce((largest, region) => region.population > largest.population ? region : largest)
  if (fixed) routeRegions.set(fixed.id, hub.id)
  hub.energyProduction += transferred
  if (!original && observations.imports.has(code)) {
    participants.push({ hub, netImports: observations.imports.get(code) / 100 })
  }

  const regime = regimes.get(code) ?? original?.regime ?? 'Unspecified'
  return original ? { ...original, regions, regime } : {
    id: country.id, name: country.name, currencyId: currency.id, flag: flag.toLowerCase(),
    regime, incomeTaxRate: 0.25, salesTaxRate: 0.15,
    openingDebtMillions: round(nationalOutput * 6), regions,
  }
})

const flagsByCountry = new Map(expanded.map(country => [country.id, country.flag]))
const { byCountry: statistics, euroPolicyRate } =
  nationalStatistics(input, atlas.countries, indicator, distance, territoryAliases, flagsByCountry, supplements)
const denominationFactors = {
  AFA: 1000, BYR: 10_000, GHC: 10_000, MRO: 10, MZM: 1000, ROL: 10_000, SDD: 100,
  SLL: 1000, STD: 1000, TJR: 1000, TRL: 1_000_000, VEB: 1000, ZMK: 1000, ZWD: 1000,
}
const reportedInOpeningUnits = new Set(['BGN', 'CYP', 'EEK', 'GRD', 'HRK', 'LTL', 'LVL', 'MTL', 'SIT', 'SKK', 'TMM'])
const issuers = Map.groupBy(expanded, country => country.currencyId)

for (const [id, members] of issuers) {
  const issuer = members.find(country => country.flag.toUpperCase() === id.slice(0, 2)) ??
    members.reduce((largest, country) => {
      const people = item => statistics.get(item.id).population ?? 0
      return people(country) > people(largest) ? country : largest
    })
  const code = territoryAliases[issuer.id] ?? issuer.id
  const currency = currencies.get(id)
  const current = currencyData[issuer.flag.toUpperCase()]?.flatMap(row => Object.entries(row))
    .find(([, dates]) => dates._tender !== 'false' && !dates._to)?.[0]
  const reportedRate = observations.exchange.get(code)
  const factor = denominationFactors[id]
  const openingRate = id === 'USD' ? 1 : id === 'EUR' ? observations.exchange.get('DEU') :
    supplements[issuer.id]?.exchange ?? (factor ? reportedRate * factor :
      current === id || reportedInOpeningUnits.has(id) ? reportedRate : undefined)
  if (openingRate > 0) currency.unitsPerDollar = round(openingRate)
  currency.referenceRate = id === 'EUR' ? euroPolicyRate : statistics.get(issuer.id).policyRate
}

function calibrate(country) {
  const national = statistics.get(country.id)
  const currency = currencies.get(country.currencyId)
  const count = country.regions.length
  const openingPopulation = country.regions.reduce((sum, region) => sum + region.population, 0)
  const people = Math.max(count, national.population ?? openingPopulation)
  const population = distributePopulation(people, country.regions.map(region => region.population / openingPopulation))
  const openingArea = country.regions.reduce((sum, region) => sum + region.areaKm2, 0)
  const landArea = national.area > 0 ? national.area : openingArea
  const openingOutput = country.regions.reduce((sum, region) => sum + region.monthlyOutputMillions, 0)
  const nationalOutput = national.income * people * currency.unitsPerDollar / 12_000_000
  const industry = country.regions.reduce((sum, region) => sum + region.industrialShare * region.monthlyOutputMillions, 0)
    / openingOutput
  const regions = country.regions.map((region, index) => {
    const share = region.industrialShare
    const industryChange = national.industrialShare - industry
    const adjustedIndustry = industryChange === 0 ? share : industryChange < 0
      ? share * national.industrialShare / industry
      : share + (0.97 - share) * industryChange / (0.97 - industry)
    return {
      ...region, population: population[index],
      areaKm2: round(region.areaKm2 * landArea / openingArea),
      industrialShare: round(adjustedIndustry),
      monthlyOutputMillions: round(region.monthlyOutputMillions * nationalOutput / openingOutput),
    }
  })
  return {
    ...country, regions, incomeTaxRate: round(national.incomeTaxRate), salesTaxRate: round(national.salesTaxRate),
    openingDebtMillions: round(12 * nationalOutput * national.debtRatio), opening: national.opening,
  }
}

const energyLinks = world.energyLinks.map(link => ({
  ...link, fromRegionId: routeRegions.get(link.fromRegionId) ?? link.fromRegionId,
  toRegionId: routeRegions.get(link.toRegionId) ?? link.toRegionId,
}))
const exporters = participants.filter(country => country.netImports < -0.02).map(({ hub, netImports }) =>
  ({ hub, available: hub.energyProduction * clamp(-netImports, 0, 0.65) }))
for (const { hub, netImports } of participants.filter(country => country.netImports > 0.02)) {
  let desired = hub.energyProduction * Math.min(netImports, 0.55)
  const suppliers = exporters.filter(exporter => exporter.available > 0.000001 && distance(exporter.hub, hub) <= 3200)
    .sort((a, b) => distance(a.hub, hub) - distance(b.hub, hub)).slice(0, 2)
  for (const supplier of suppliers) {
    const units = round(Math.min(desired, supplier.available))
    if (units <= 0.000001) continue
    supplier.available -= units
    supplier.hub.energyProduction += units
    hub.energyProduction -= units
    desired -= units
    energyLinks.push({ fromRegionId: supplier.hub.id, toRegionId: hub.id, monthlyUnits: units })
  }
}

// Keep the authored countries first so the Czech example and reference checks retain their original ordering.
const byId = new Map(expanded.map(country => [country.id, country]))
const ordered = [...authored.keys()].map(id => byId.get(id)).concat(expanded.filter(country => !authored.has(country.id)))
const result = { ...world, saveGeneration: 2, electionCatalog: 'competitive-calendars.json',
  countries: ordered.map(country => ({ ...calibrate(country), ...elections[country.id] })),
  currencies: [...currencies.values()], energyLinks }
const header = JSON.stringify({ version: result.version, id: result.id, name: result.name, map: result.map,
  start: result.start, saveGeneration: result.saveGeneration, electionCatalog: result.electionCatalog }, null, 2).slice(0, -2)
const countryRows = result.countries.map(country => '    ' + JSON.stringify(country)).join(',\n')
const finish = JSON.stringify({ currencies: result.currencies, energyLinks: result.energyLinks, shock: result.shock }, null, 2).slice(2)
writeFileSync(output, header + ',\n  "countries": [\n' + countryRows + '\n  ],\n' + finish + '\n')
console.log('Prepared ' + ordered.length + ' countries, ' + ordered.reduce((total, country) => total + country.regions.length, 0) +
  ' regions and ' + energyLinks.length + ' estimated and authored energy links.')

const flagDirectory = path.join(input, 'package', 'flags', '4x3')
if (existsSync(flagDirectory)) {
  const flags = new Set(ordered.map(country => country.flag).filter(Boolean))
  const symbols = []
  for (const flag of [...flags].sort()) {
    const file = path.join(flagDirectory, flag + '.svg')
    if (!existsSync(file)) continue
    const svg = readFileSync(file, 'utf8').trim()
    const match = svg.match(/<svg\b([^>]*)>([\s\S]*)<\/svg>/)
    const viewBox = match?.[1].match(/viewBox="([^"]+)"/)?.[1]
    if (!viewBox) throw new Error('Unexpected flag format for ' + flag)
    const content = match[2].replace(/\bid="([^"]+)"/g, 'id="' + flag + '-$1"')
      .replace(/(url\(#|href="#)([^)\"]+)/g, '$1' + flag + '-$2')
    symbols.push('<symbol id="flag-' + flag + '" viewBox="' + viewBox + '">' + content + '</symbol>')
  }
  writeFileSync(path.join(maps, '..', 'flags', 'catalog.svg'),
    '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink">\n' + symbols.join('\n') + '\n</svg>\n')
}
