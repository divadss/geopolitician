// Rebuild the 18 opening age bands for each World 2000 government.
import { readFileSync, writeFileSync } from 'node:fs'

const load = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const { records } = load('data/research/inbox/m5-demography-migration/world-population-age-bands-1999-2000/packet.json')
const { areas, governmentAreas } = load('data/catalogs/vital-rates-2000.json')
const { countries } = load('web/public/maps/atlas.json')

// The packet assigns each component territory to a single government.
// Reconcile 237 separate UN areas with the opening borders of the 198 governments.
const territories = new Map()
for (const row of records) {
  const match = /^(eurostat|wpp)-([a-z]{3})-(1999|2000)$/.exec(row.record_set)
  if (!match) throw new Error('Invalid area identifier in ' + row.id)
  const [, source, code, year] = match
  const area = code.toUpperCase()
  const european = source === 'eurostat'
  const date = year + (european ? '-01-01' : '-07-01')
  const id = row.subject.id
  const entry = territories.get(area) ?? { id, european, values: new Map() }
  const key = year + '-' + row.metric.split('.').at(-1)
  if (!areas[area] || entry.european !== european || entry.id !== id || entry.values.has(key)
      || row.period.start !== date || row.period.end !== date || !Number.isFinite(row.value) || row.value < 0
      || row.unit !== (european ? 'people' : 'thousand-people')
      || row.status !== (european ? 'documented' : 'published-estimate')) {
    throw new Error('Inconsistent population data in ' + row.id)
  }
  entry.values.set(key, european ? row.value : Math.round(row.value * 1000))
  territories.set(area, entry)
}

const result = Object.fromEntries(countries.map(c => [c.id, Array(18).fill(0)]).sort(([a], [b]) => a.localeCompare(b, 'en')))
for (const area of Object.keys(areas)) {
  const entry = territories.get(area)
  if (!entry || !result[entry.id]) throw new Error('Unmapped territory ' + area)
  const { values, european, id } = entry
  // Use 1 January where known. Otherwise interpolate adjacent mid-year estimates
  // before combining territories, and pool the four oldest UN bands into 85+.
  let total = 0
  for (let i = 0; i < (european ? 18 : 21); i++) {
    const age = '-y' + i * 5
    const people = european ? values.get('2000' + age) : (values.get('1999' + age) + values.get('2000' + age)) / 2
    result[id][Math.min(17, i)] += people
    total += people
  }
  if (!(total > 0) || values.size !== (european ? 20 : 42)
      || (european && (values.get('2000-unk') !== 0 || total !== values.get('2000-total')))) {
    throw new Error('Incomplete age profile for ' + area)
  }
}
for (const id of Object.keys(result)) {
  if (territories.get(governmentAreas[id] ?? id)?.id !== id) throw new Error('Missing government ' + id)
}

const rows = Object.entries(result).map(([id, bands]) => '  "' + id + '": ' + JSON.stringify(bands))
writeFileSync(new URL('../data/catalogs/age-profiles-2000.json', import.meta.url), '{\n' + rows.join(',\n') + '\n}\n')
