import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { indicatorFallbacks } from './opening-estimates.mjs'
import { inflationInput, scenarioId } from './wdi-areas.mjs'

const [input, output = 'data/catalogs/opening-calibration-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory of World Bank JSON extracts.')
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const opening = read(output)
const world = read('data/scenarios/00-world.json')
const population = new Map(world.countries.map(country =>
  [country.id, country.regions.reduce((sum, region) => sum + region.population, 0)]))
const indicators = [
  ['households', 'NE.CON.PRVT.ZS', 'consumptionShare', 2000, 0.01, 2],
  ['investment', 'NE.GDI.FTOT.ZS', 'investmentShare', 2000, 0.01, 2],
  ['savings', 'NY.GNS.ICTR.ZS', 'grossSavingShare', 2000, 0, 1],
  ['credit', 'FS.AST.PRVT.GD.ZS', 'privateCreditShare', 2000, 0.001, 4],
  ['cereals', 'AG.PRD.CREL.MT', 'cerealTonnes', 2000, 0, Number.MAX_VALUE, 1],
  ['military', 'MS.MIL.XPND.GD.ZS', 'defenseSpendingShare', 1999, 0, 1],
  ['inflation', 'FP.CPI.TOTL.ZG', 'inflation', 2000, -0.5, 1],
]
opening.wdiOpeningSources ??= {}
for (const [file, indicator, field, year, min, max, scale = 0.01] of indicators) {
  const bytes = readFileSync(join(input, file + '.json'))
  const [page, rows] = JSON.parse(bytes.toString('utf8'))
  if (page.pages !== 1 || rows.length !== page.total ||
      rows.some(row => row.date !== String(year) || row.indicator.id !== indicator))
    throw new Error('Unexpected World Development Indicators extract for ' + indicator)
  for (const country of Object.values(opening.countries)) delete country[field]
  const seen = new Set()
  for (const row of rows) {
    const id = scenarioId(row.countryiso3code)
    if (!population.has(id) || !Number.isFinite(row.value)) continue
    const value = field === 'inflation' ? inflationInput(row.value * scale) : row.value * scale
    if (value < min || value > max) continue
    if (seen.has(id)) throw new Error('Duplicate observation for ' + id)
    seen.add(id)
    const country = opening.countries[id] ??= {}
    country[field] = Number(value.toPrecision(9))
  }
  opening.wdiOpeningSources[field] = {
    year, indicator, url: 'https://data.worldbank.org/indicator/' + indicator,
    sourceUpdated: page.lastupdated, sha256: createHash('sha256').update(bytes).digest('hex'),
  }
}
const trendBytes = readFileSync(join(input, 'growth-trend.json'))
const [trendPage, trendRows] = JSON.parse(trendBytes.toString('utf8'))
if (trendPage.pages !== 1 || trendRows.length !== trendPage.total ||
    trendRows.some(row => row.indicator.id !== 'NY.GDP.MKTP.KD.ZG' || !/^199[6-9]$|^2000$/.test(row.date)))
  throw new Error('Unexpected World Development Indicators extract for real GDP growth')
const histories = Map.groupBy(trendRows.filter(row => row.date !== '2000' &&
  population.has(scenarioId(row.countryiso3code)) && Number.isFinite(row.value)), row => scenarioId(row.countryiso3code))
for (const country of Object.values(opening.countries)) delete country.preOpeningGrowth
for (const [id, history] of histories) {
  if (new Set(history.map(row => row.date)).size !== history.length) throw new Error('Duplicate growth observation for ' + id)
  if (history.length < 3) continue
  const rates = history.map(row => row.value / 100).sort((a, b) => a - b)
  const median = (rates[Math.floor((rates.length - 1) / 2)] + rates[Math.ceil((rates.length - 1) / 2)]) / 2
  const country = opening.countries[id] ??= {}
  country.preOpeningGrowth = Number(median.toPrecision(8))
}
opening.wdiOpeningSources.preOpeningGrowth = {
  window: '1996–1999', indicator: 'NY.GDP.MKTP.KD.ZG', url: 'https://data.worldbank.org/indicator/NY.GDP.MKTP.KD.ZG',
  sourceUpdated: trendPage.lastupdated, sha256: createHash('sha256').update(trendBytes).digest('hex'),
}
for (const [id, estimates] of Object.entries(indicatorFallbacks)) {
  const country = opening.countries[id] ??= {}
  for (const [field, value] of Object.entries(estimates)) country[field] ??= value
}
opening.countries = Object.fromEntries(Object.entries(opening.countries).sort(([first], [second]) => first.localeCompare(second)))
writeFileSync(output, JSON.stringify(opening, null, 2) + '\n')
