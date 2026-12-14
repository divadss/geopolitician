// Run after the regional calibration and before m3-coverage --refresh-comparisons.
// Use national totals once, even when a territory has a separate opening profile.
import { readFileSync, writeFileSync } from 'node:fs'
import { createHash } from 'node:crypto'
import { accounts, regimeFallbacks } from './opening-estimates.mjs'
import { openingRegionalTotals, applyOpeningRegionalTotals } from './opening-regional-totals.mjs'

const read = f => JSON.parse(readFileSync(f))
const file = 'data/scenarios/00-world.json'
const statsFile = 'data/catalogs/opening-statistics-audit-2000.json'
const gridFile = 'data/catalogs/regional-population-2000.json'
const atlasFile = 'web/public/maps/atlas.json'
const original = readFileSync(file, 'utf8')
const world = JSON.parse(original)
const stats = read(statsFile)
const grid = read(gridFile)
const atlas = read(atlasFile)
const rates = new Map(world.currencies.map(c => [c.id, c.unitsPerDollar]))
const sum = (rows, field) => rows.reduce((a, r) => a + r[field], 0)
const wpp = 'https://ourworldindata.org/grapher/population'
const population = 'https://data.worldbank.org/indicator/SP.POP.TOTL'
const unsd = 'https://unstats.un.org/unsd/amaapi/api/file/2'
const wppBasis = 'UN WPP 2024, mid-year 2000 via Our World in Data'
const estimates = {
  COK: [15876], NIU: [2068], KOS: [1802493, population, 'WDI XKX, 2000'],
  ALD: [25776, 'https://www.asub.ax/en/statistics/population/size-and-structure-population', 'Statistics Åland BE04, year 2000'],
  SOL: [grid.regions.SOL.gridPopulation, grid.source.url, 'GHS-POP 2000 estimate within the Somali total'],
  CYN: [226000, 'https://stat.gov.ct.tr/', 'Approximation between the 1996 and 2006 censuses, rounded to thousands'],
  CNM: [10000, 'https://unficyp.unmissions.org/about-buffer-zone', 'Approximate civilian population of the buffer zone, not a census'],
  AIA: [11196], BLM: [7103], FLK: [3119], GGY: [60295], JEY: [87853], MSR: [5053], SHN: [6045],
  SGS: [0, 'https://gov.gs/', 'No permanent population, one model resident required'],
}
const output = { AIA: 151200082, MSR: 38258148, VGB: 857631234, CYM: 3002113692, TCA: 319443334 }
const channelGDP = 6439703434.71024 // WDI CHI, 2000. Separate island output estimated by population.
for (const id of ['GGY', 'JEY']) output[id] = channelGDP * estimates[id][0] / (estimates.GGY[0] + estimates.JEY[0])

// Preserve measured national output and area. Never transfer population from
// a neighbouring jurisdiction to make a local count fit.
function scale(rows, key, total) {
  const prior = sum(rows, key)
  if (Math.abs(prior - total) <= 1e-12 * total) return
  if (!(prior > 0 && total > 0)) throw new Error('Invalid total for ' + key)
  for (const r of rows) r[key] *= total / prior
}
function resize(r, count) {
  if (!Number.isSafeInteger(count) || count < 1) throw new Error('Invalid population for ' + r.id)
  if (r.population === count) return
  const factor = count / r.population
  for (const key of ['monthlyOutputMillions', 'essentialEnergy', 'industrialEnergy', 'energyProduction', 'openingEnergyStock'])
    r[key] *= factor
  r.population = count
}

const used = new Set()
for (const c of world.countries) {
  const id = c.id
  if (c.regime === 'Unspecified' && regimeFallbacks[id]) c.regime = regimeFallbacks[id]
  const factor = rates.get(c.currencyId) / 12e6
  const ref = stats.countries[id]
  const regions = c.regions
  const single = ['COK', 'NIU', 'KOS'].includes(id)
  const included = ['CYP', 'SOM', 'FIN'].includes(id)
  if (!single && !included && !['FRA', 'GBR', 'AUS', 'TWN'].includes(id)) continue
  for (const r of regions) {
    if (estimates[r.id]) {
      const [count, source = wpp, basis = wppBasis] = estimates[r.id]
      used.add(r.id)
      resize(r, Math.max(1, count))
      Object.assign(grid.regions[r.id], { basis, reference: source, referencePopulation: count, referenceBasis: basis })
    }
    if (output[r.id]) r.monthlyOutputMillions = output[r.id] * factor
  }
  if (single) {
    const target = accounts[id]?.gdp ?? 7600000 // retain Niue's aggregate estimate
    regions[0].monthlyOutputMillions = target * factor
    if (accounts[id]) Object.assign(ref.annualOutputUsd, { reference: Number(target.toPrecision(10)), source: 'unsd' })
  }
  if (included) {
    const home = regions.filter(r => !r.opening)
    const separate = regions.filter(r => r.opening)
    const target = ref.population.reference - sum(separate, 'population')
    const prior = sum(home, 'population')
    let cumulative = 0, assigned = 0
    for (const r of home) {
      cumulative += r.population
      const next = Math.round(target * cumulative / prior)
      resize(r, next - assigned)
      assigned = next
    }
    if (id === 'FIN') separate[0].areaKm2 = 1553
    scale(home, 'areaKm2', ref.areaKm2.reference - sum(separate, 'areaKm2'))
    // WDI Cyprus GDP covers the government-controlled economy. Retain the
    // scenario's income per person in the north and the buffer zone.
    scale(id === 'CYP' ? home : regions, 'monthlyOutputMillions', ref.annualOutputUsd.reference * factor)
  }
  if (['AUS', 'TWN'].includes(id))
    c.openingDebtMillions = sum(regions, 'monthlyOutputMillions') * 12 * ref.debtShare.reference
  for (const r of regions) grid.regions[r.id].openingPopulation = r.population
}
if (used.size !== Object.keys(estimates).length || stats.sources.unsd.url !== unsd) throw new Error('Unexpected opening coverage')
const profile = read('data/catalogs/world-2000-profile.json')
applyOpeningRegionalTotals(atlas, openingRegionalTotals(world, profile))
const start = original.indexOf('  "countries": [\n')
const end = original.indexOf('  "currencies": [\n', start)
if (start < 0 || end < 0) throw new Error('Missing scenario country section')
const text = original.slice(0, start) + '  "countries": [\n' +
  world.countries.map(c => '    ' + JSON.stringify(c)).join(',\n') + '\n  ],\n' + original.slice(end)
if (JSON.stringify(JSON.parse(text)) !== JSON.stringify(world)) throw new Error('Unexpected scenario format')
grid.scenarioSha256 = createHash('sha256').update(text).digest('hex')
writeFileSync(file, text)
writeFileSync(gridFile, JSON.stringify(grid, null, 2) + '\n')
writeFileSync(atlasFile, JSON.stringify(atlas) + '\n')
writeFileSync(statsFile, JSON.stringify(stats) + '\n')
