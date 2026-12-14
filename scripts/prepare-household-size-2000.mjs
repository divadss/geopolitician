// Restore the World 2000 household calibration from the archived workbook observations.
import { readFileSync, writeFileSync } from 'node:fs'

const load = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const { records } = load('data/research/inbox/m5-demography-migration/world-household-size-1999-2001/packet.json')
const { regionAreas } = load('data/catalogs/vital-rates-2000.json')
const { countries } = load('web/public/maps/atlas.json')

// Prefer the opening year, then a country return and census samples before surveys.
// When source and distance from 2000 coincide, use the earlier year.
const priority = ['mikrozensus', 'dyb', 'ipums', 'dhs', 'mics', 'lfs']
const selected = new Map()
for (const row of records) {
  const year = Number(row.period.start.slice(0, 4))
  const method = priority.indexOf(row.metric.split('.').at(-1))
  const owner = countries.find(c => c.id === row.subject.id || c.regions.some(r => r.id === row.subject.id))
  if (!owner || ![1999, 2000, 2001].includes(year) || method < 0 || !Number.isFinite(row.value)
      || row.value < 1 || row.unit !== 'people-per-household' || !['documented', 'published-estimate'].includes(row.status)) {
    throw new Error('Invalid household size in ' + row.id)
  }
  const rank = (year === 2000 ? 0 : priority.length * 2) + method * 2 + Number(year === 2001)
  const prior = selected.get(row.record_set)
  if (prior?.rank === rank) throw new Error('Conflicting household surveys for ' + row.record_set)
  if (!prior || rank < prior.rank) selected.set(row.record_set, { row, rank, owner })
}

const result = { national: {}, regional: {} }
for (const { row, owner } of selected.values()) {
  // The opening Sudanese government includes both parts of the survey.
  const southern = row.record_set === 'households-ssd'
  const regional = southern || row.subject.kind === 'region'
  const group = regional ? result.regional : result.national
  const ids = southern ? owner.regions.filter(r => regionAreas[r.id] === 'SSD').map(r => r.id) : [row.subject.id]
  if (!ids.length) throw new Error('No matching region for ' + row.id)
  for (const id of ids) {
    if (Object.hasOwn(group, id)) throw new Error('Duplicate household estimate for ' + id)
    group[id] = row.value
  }
}
writeFileSync(new URL('../data/catalogs/household-size-2000.json', import.meta.url), JSON.stringify(result, null, 2) + '\n')
