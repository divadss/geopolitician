import { createReadStream, readFileSync, writeFileSync } from 'node:fs'
import { createInterface } from 'node:readline'
import { parseCsv } from './data-csv.mjs'

const [input, scenarioFile = 'data/scenarios/00-world.json', output = 'data/catalogs/institution-evidence-1999.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the extracted V-Dem Country-Year Core v16 CSV.')

const scenario = JSON.parse(readFileSync(scenarioFile, 'utf8'))
const year = Number(scenario.start.slice(0, 4)) - 1
const atlas = new Set(scenario.countries.map(country => country.id))
const aliases = { XKX: 'KOS' }
const fields = {
  competition: 'v2x_polyarchy',
  judicialChecks: 'v2x_jucon',
  legislativeChecks: 'v2xlg_legcon',
  civilLiberties: 'v2x_civlib',
  directParticipation: 'v2xdd_dd',
}
const countryYear = new RegExp(`^(?:"(?:[^"]|"")*"|[^,]*),(?:"(?:[^"]|"")*"|[^,]*),(?:"\\d+"|\\d+),(?:"${year}"|${year}),`)
const countries = new Map()
const lines = createInterface({ input: createReadStream(input), crlfDelay: Infinity })
let header
for await (const line of lines) {
  if (header === undefined) {
    header = line
    const columns = header.replace(/^\uFEFF/, '').replaceAll('"', '').split(',')
    if (columns.slice(0, 4).join(',') !== 'country_name,country_text_id,country_id,year' ||
        Object.values(fields).some(field => !columns.includes(field))) {
      throw new Error('Unexpected V-Dem Country-Year Core columns.')
    }
    continue
  }
  if (!countryYear.test(line)) continue
  const [record] = parseCsv(header + '\n' + line, input)
  const sourceId = record.country_text_id
  const id = aliases[sourceId] ?? sourceId
  if (!atlas.has(id)) continue
  if (countries.has(id) || Number(record.year) !== year) throw new Error('Unexpected country-year row for ' + id)
  const indices = Object.fromEntries(Object.entries(fields)
    .map(([name, field]) => [name, index(record, field)]).filter(([, value]) => value))
  if (Object.keys(indices).length > 0) countries.set(id, indices)
}
if (countries.size === 0) throw new Error('The atlas does not match any V-Dem records for ' + year)

const entries = [...countries].sort(([left], [right]) => left.localeCompare(right))
const dataset = {
  year,
  release: 'V-Dem Country-Year Core v16',
  source: 'https://doi.org/10.23696/vdemds26',
  license: 'CC BY-SA 4.0',
}
const summary = Object.fromEntries(Object.keys(fields).map(field => [field, entries.filter(([, indices]) => indices[field]).length]))
const body = entries.map(([id, indices]) => '    ' + JSON.stringify(id) + ': ' + JSON.stringify(indices)).join(',\n')
writeFileSync(output, JSON.stringify(dataset, null, 2).slice(0, -2) + ',\n  "countries": {\n' + body + '\n  }\n}\n')
console.log(JSON.stringify({ year, countries: countries.size, ...summary }))

function index(row, field) {
  if (row[field] == null) return null
  const estimate = bounded(row[field], field)
  const lower = row[field + '_codelow']
  const upper = row[field + '_codehigh']
  if (lower == null && upper == null) return { estimate }
  if (lower == null || upper == null) throw new Error('Incomplete estimate interval for ' + field)
  const low = bounded(lower, field)
  const high = bounded(upper, field)
  if (low > estimate || high < estimate) throw new Error('Invalid estimate interval for ' + field)
  return { estimate, lower: low, upper: high }
}

function bounded(value, field) {
  const number = Number(value)
  if (!Number.isFinite(number) || number < 0 || number > 1) throw new Error('Invalid V-Dem value for ' + field + ': ' + value)
  return number
}
