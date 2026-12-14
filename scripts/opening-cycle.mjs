// Extract only the base year's growth. Later WDI values are reserved for validation.
import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { scenarioId } from './wdi-areas.mjs'

const [input, output = 'data/catalogs/opening-calibration-2000.json'] = process.argv.slice(2)
const bytes = readFileSync(input)
const [page, rows] = JSON.parse(bytes.toString('utf8'))
const opening = JSON.parse(readFileSync(output, 'utf8'))
const indicator = 'NY.GDP.MKTP.KD.ZG'
if (page.pages !== 1 || rows.length !== page.total || rows.some(r => r.indicator.id !== indicator))
  throw new Error('Expected a complete WDI real GDP growth extract')
const selected = new Map()
for (const { countryiso3code, date, value } of rows) {
  const id = scenarioId(countryiso3code)
  if (date !== '2000' || !Number.isFinite(value) || !opening.countries[id]?.historical) continue
  if (selected.has(id)) throw new Error('Duplicate observation for ' + id)
  selected.set(id, Number((value / 100).toPrecision(8)))
}
if (!selected.size) throw new Error('Missing opening year')
for (const [id, country] of Object.entries(opening.countries)) {
  delete country.openingGrowth
  if (selected.has(id) && country.preOpeningGrowth != null) country.openingGrowth = selected.get(id)
}
opening.wdiOpeningSources.openingGrowth = {
  year: 2000, indicator, sourceUpdated: page.lastupdated,
  sha256: createHash('sha256').update(bytes).digest('hex'),
  url: 'https://api.worldbank.org/v2/country/all/indicator/NY.GDP.MKTP.KD.ZG?date=2000:2004&format=json&per_page=2000',
}
writeFileSync(output, JSON.stringify(opening, null, 2) + '\n')
