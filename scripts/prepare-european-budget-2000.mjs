import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'

const batch = 'eu15-budget-contributions-corrections-and-payments-2000'
const data = JSON.parse(readFileSync(`data/research/inbox/m4-eu/${batch}/packet.json`, 'utf8'))
assert.equal(data.state, 'ready')
assert.equal(data.batch_id, batch)
const rows = new Map(data.records.map(r => [r.id, r]))
assert.equal(rows.size, data.records.length)
function get(code, metric, unit = 'million_EUR') {
  const key = 'eu-2000-' + code.toLowerCase() + '-' + metric
  const row = rows.get(key)
  const subject = ['eu15', 'overall'].includes(code) ? 'EU' : code
  assert.ok(row?.status === 'documented' && row.metric === 'economy.eu.' + metric && row.subject.id === subject &&
    row.period.start === '2000-01-01' && row.period.end === '2000-12-31' && Number.isFinite(row.value) &&
    row.unit === unit && row.citations.some(c => data.sources.some(s => s.id === c.source_id)), key)
  return row.value
}

const path = process.argv[2] ?? 'data/catalogs/europe-2000.json'
const text = readFileSync(path, 'utf8').replaceAll('\r\n', '\n')
const eu = JSON.parse(text)
const members = Object.keys(eu.councilVotes)
assert.equal(members.length, 15)
const check = (a, b, label) => assert.ok(Math.abs(a - b) < 1e-6, label)
for (const metric of ['agriculture', 'structural', 'research', 'pre-accession', 'expenditure', 'vat', 'gnp',
  'uk-correction', 'restitutions', 'national-contribution', 'traditional-resources', 'own-resources', 'gni']) {
  check(members.reduce((sum, id) => sum + get(id, metric), 0), get('eu15', metric), metric)
}
for (const id of [...members, 'eu15']) {
  const correction = get(id, 'uk-correction')
  check(get(id, 'vat') + get(id, 'gnp') + get(id, 'restitutions') + correction, get(id, 'national-contribution'), id)
  check(get(id, 'national-contribution') + get(id, 'traditional-resources'), get(id, 'own-resources'), id)
  if (id !== 'eu15') assert.equal(correction < 0, id === 'GBR')
}

const total = get('overall', 'expenditure')
const base = id => (get(id, 'national-contribution') - get(id, 'uk-correction')) / get(id, 'gni')
const budget = {
  ceilingRate: Number((get('eu15', 'payments-ceiling', 'percent_of_gnp') / 100).toFixed(6)),
  averageContributionRate: base('eu15'),
  agricultureShare: get('overall', 'agriculture') / total,
  structuralShare: get('overall', 'structural') / total,
  researchShare: get('overall', 'research') / total,
  preAccessionShare: get('overall', 'pre-accession') / total,
  countries: {}
}
for (const id of [...members, ...eu.negotiating, ...eu.invited].sort()) {
  const gdp = id === 'GBR' ? get(id, 'gdp-gbp', 'million_GBP') / get(id, 'gbp-per-eur', 'GBP_per_EUR') : get(id, 'gdp')
  const income = get(id, 'gni')
  assert.ok(income > 0 && gdp > 0)
  budget.countries[id] = {
    incomePerOutput: income / gdp,
    ...(members.includes(id) ? {
      contributionRate: base(id),
      ukCorrectionRate: get(id, 'uk-correction') / income,
      agriculturePerOutput: get(id, 'agriculture') / gdp,
      structuralPerOutput: get(id, 'structural') / gdp,
      researchPerOutput: get(id, 'research') / gdp
    } : { preAccessionPerOutput: get(id, 'pre-accession') / gdp })
  }
}

// Preserve hand-maintained treaty and institutional inputs in this catalog.
const original = eu.budget ? text.slice(0, text.indexOf(',\n  "budget":')) : text.trimEnd().slice(0, -1).trimEnd()
const updated = original + ',\n  "budget": ' + JSON.stringify(budget, null, 2).replaceAll('\n', '\n  ') + '\n}\n'
assert.deepEqual(JSON.parse(updated), { ...eu, budget })
writeFileSync(path, updated)
