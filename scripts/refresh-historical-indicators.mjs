import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

const [input, output = 'data/catalogs/opening-calibration-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory of World Bank JSON extracts.')
const opening = JSON.parse(readFileSync(output, 'utf8'))
const countries = new Set(JSON.parse(readFileSync('data/scenarios/00-world.json', 'utf8')).countries.map(c => c.id))
const series = new Map()
const sources = {}
for (const [file, indicator, field, scale] of [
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
    if (!countries.has(row.countryiso3code) || !Number.isFinite(row.value)) continue
    const year = Number(row.date)
    const value = Number((row.value * scale).toPrecision(9))
    if (field === 'inflation' && (value < -0.5 || value > 1)) continue
    const nation = series.get(row.countryiso3code) ?? new Map()
    const sample = nation.get(year) ?? { year }
    if (Object.hasOwn(sample, field)) throw new Error('Duplicate observation for ' + row.countryiso3code + ' ' + year)
    sample[field] = value
    nation.set(year, sample)
    series.set(row.countryiso3code, nation)
  }
  sources[field] = { indicator, years: '2000–2005', url: 'https://data.worldbank.org/indicator/' + indicator,
    sourceUpdated: page.lastupdated, downloadSha256: page.downloadSha256, sha256: createHash('sha256').update(bytes).digest('hex') }
}
opening.historicalSources = sources
for (const country of Object.values(opening.countries)) delete country.historical
for (const [id, years] of series) {
  const country = opening.countries[id] ??= {}
  country.historical = [...years.values()].sort((a, b) => a.year - b.year)
}
opening.countries = Object.fromEntries(Object.entries(opening.countries).sort(([a], [b]) => a.localeCompare(b)))
writeFileSync(output, JSON.stringify(opening, null, 2) + '\n')
