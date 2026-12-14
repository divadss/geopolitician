import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { combineDemography, inflationInput, scenarioId } from './wdi-areas.mjs'

const [input, output = 'data/catalogs/opening-calibration-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory of World Bank JSON extracts.')
const opening = JSON.parse(readFileSync(output, 'utf8'))
const countries = new Set(JSON.parse(readFileSync('data/scenarios/00-world.json', 'utf8')).countries.map(c => c.id))
const series = new Map()
const population = new Map()
const sources = {}
for (const [file, indicator, field, scale] of [
  ['population', 'SP.POP.TOTL', 'populationWeight', 1],
  ['births', 'SP.DYN.CBRT.IN', 'birthRate', 0.001],
  ['deaths', 'SP.DYN.CDRT.IN', 'deathRate', 0.001],
  ['prices', 'FP.CPI.TOTL.ZG', 'inflation', 0.01],
  ['migration', 'SM.POP.NETM', 'netMigration', 1],
]) {
  const bytes = readFileSync(join(input, file + '.json'))
  const [page, rows] = JSON.parse(bytes.toString('utf8'))
  if (page.pages !== 1 || rows.length !== page.total ||
      rows.some(row => row.indicator.id !== indicator || !/^200[0-5]$/.test(row.date)))
    throw new Error('Unexpected World Development Indicators extract for ' + indicator)
  for (const row of rows) {
    const id = scenarioId(row.countryiso3code)
    if (!countries.has(id) || !Number.isFinite(row.value)) continue
    const year = Number(row.date)
    if (field === 'populationWeight') {
      if (population.has(id + year)) throw new Error('Duplicate population for ' + id + ' ' + year)
      population.set(id + year, row.value)
      continue
    }
    const scaled = row.value * scale
    const value = Number((field === 'inflation' ? inflationInput(scaled) : scaled).toPrecision(9))
    const nation = series.get(id) ?? new Map()
    const sample = nation.get(year) ?? { year }
    if (Object.hasOwn(sample, field)) throw new Error('Duplicate observation for ' + row.countryiso3code + ' ' + year)
    sample[field] = value
    nation.set(year, sample)
    series.set(id, nation)
  }
  sources[field] = { indicator, years: '2000–2005', url: 'https://data.worldbank.org/indicator/' + indicator,
    sourceUpdated: page.lastupdated, downloadSha256: page.downloadSha256, sha256: createHash('sha256').update(bytes).digest('hex') }
}
combineDemography(series, population)
// Fill gaps only after reconciling World Bank statistical areas. WPP rates are per
// thousand, its migration balances are in thousands of people. CPI is in percent.
const extraFile = 'data/catalogs/supplemental-indicators-2000.json'
const bytes = readFileSync(extraFile)
const extra = JSON.parse(bytes.toString('utf8'))
function sample(id, offset) {
  const year = extra.startYear + offset
  if (!countries.has(id) || year < 2000 || year > 2005) throw new Error('Invalid supplementary series ' + id)
  const nation = series.get(id) ?? new Map()
  const row = nation.get(year) ?? { year }
  nation.set(year, row)
  series.set(id, nation)
  return row
}
for (const [id, years] of Object.entries(extra.demographyWpp)) {
  for (const [i, values] of years.entries()) {
    if (values.length !== 3 || !values.every(Number.isFinite)) throw new Error('Invalid WPP data for ' + id)
    const [birth, death, net] = values
    const row = sample(id, i)
    row.birthRate ??= Number((birth / 1000).toPrecision(9))
    row.deathRate ??= Number((death / 1000).toPrecision(9))
    row.netMigration ??= Math.round(net * 1000)
  }
}
for (const [id, years] of Object.entries(extra.annualInflationPercent)) {
  for (const [i, observation] of years.entries()) {
    if (observation === null) continue
    const [source, percent] = observation
    if (!Object.hasOwn(extra.sources, source) || !Number.isFinite(percent))
      throw new Error('Invalid CPI data for ' + id)
    sample(id, i).inflation ??= Number(inflationInput(percent / 100).toPrecision(9))
  }
}
sources.supplement = { file: extraFile, years: '2000–2005', sha256: createHash('sha256').update(bytes).digest('hex') }
opening.historicalSources = sources
for (const [id, country] of Object.entries(opening.countries)) {
  if (!series.has(id)) delete country.historical
}
for (const [id, years] of series) {
  const country = opening.countries[id] ??= {}
  country.historical = [...years.values()].sort((a, b) => a.year - b.year)
}
opening.countries = Object.fromEntries(Object.entries(opening.countries).sort(([a], [b]) => a.localeCompare(b)))
// Preserve the compact catalog format for the independent seismic data.
const encoded = JSON.stringify(opening, null, 2)
  .replace(/"seismicSources": \{\n([\s\S]*?)\n  \}/, (_, fields) =>
    '"seismicSources": {' + fields.trim().replaceAll(/,\n    /g, ', ') + '}')
  .replace(/\{\n      "latitude": ([^,\n]+),\n      "longitude": ([^,\n]+)\n    \}/g,
    '{"latitude": $1, "longitude": $2}')
writeFileSync(output, encoded + '\n')
