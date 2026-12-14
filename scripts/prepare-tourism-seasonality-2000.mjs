import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'

function packet(batch) {
  const path = `data/research/inbox/m5-real-economy/${batch}/packet.json`
  const data = JSON.parse(readFileSync(path, 'utf8'))
  assert.equal(data.batch_id, batch)
  assert.equal(data.state, 'ready')
  return data.records
}

const observations = packet('europe-tourism-seasonality-and-annual-controls-1999-2006')
const central = packet('central-europe-tourism-spending-and-monthly-seasonality-1999-2001')
const countries = [...new Set(observations.map(r => r.subject.id))].sort()
const prior = new Set(['AUT', 'CZE', 'DEU', 'POL', 'SVK'])
const months = Array.from({ length: 12 }, (_, i) => String(i + 1).padStart(2, '0'))
const sum = numbers => numbers.reduce((a, b) => a + b, 0)
const table = new Map()
for (const row of observations) {
  assert.ok(row.status === 'documented' && row.unit === 'guest_night' && Number.isInteger(row.value) && row.value > 0)
  const category = row.metric.includes('.hotels-and-similar.') ? 'hotels' : 'all'
  const time = row.period.start.slice(0, row.period.kind === 'calendar-year' ? 4 : 7)
  const key = row.subject.id + '-' + category + '-' + time
  assert.ok(!table.has(key) && row.citations.some(c => c.locator.includes('time=' + time + ' |')), row.id)
  table.set(key, row.value)
}

function series(id, year, category = 'all') {
  const key = `${id}-${category}-${year}`
  const annual = table.get(key)
  const values = months.map(month => table.get(key + '-' + month))
  const complete = values.every(n => n > 0) && annual > 0
  return { annual, values, comparable: complete && Math.abs(sum(values) - annual) <= annual * 0.01 }
}

// Assign the remaining annual volume by seasonal shares, preserving any reliable months.
// Largest remainders keep integer nights and make the sum equal to the published total.
function allocate(annual, fixed, profiles) {
  const open = months.map((_, i) => i).filter(i => !fixed[i])
  const total = annual - sum(fixed.filter(Boolean))
  assert.ok(total > 0 && open.length && profiles.length)
  const shares = profiles.map(values => {
    const denominator = sum(open.map(i => values[i]))
    return values.map(v => v / denominator)
  })
  const exact = open.map(i => ({ i, value: total * sum(shares.map(s => s[i])) / profiles.length }))
  const values = fixed.slice()
  for (const { i, value } of exact) values[i] = Math.floor(value)
  const missing = annual - sum(values)
  assert.ok(missing >= 0 && missing < open.length)
  const remainder = x => x.value - Math.floor(x.value)
  exact.sort((a, b) => remainder(b) - remainder(a) || a.i - b.i)
  for (const { i } of exact.slice(0, missing)) values[i]++
  assert.equal(sum(values), annual)
  return values
}

function season(id) {
  const opening = series(id, 2000, id === 'EST' ? 'hotels' : 'all')
  if (prior.has(id)) {
    const observed = id === 'AUT' || id === 'DEU'
    const metric = 'tourism.accommodation.guest-nights.all.' + (observed ? 'observed' : 'estimated') + '-monthly'
    const rows = central.filter(row => row.subject.id === id && row.period.start.startsWith('2000-') && row.metric === metric)
    const byMonth = new Map(rows.map(row => [row.period.start.slice(5, 7), row.value]))
    const values = months.map(month => byMonth.get(month))
    assert.ok(rows.length === 12 && values.every(n => n > 0))
    assert.ok(observed ? Math.abs(sum(values) - opening.annual) <= opening.annual * 0.01 : sum(values) === opening.annual)
    return { values, observed }
  }
  if (opening.comparable) return { values: opening.values, observed: true }
  const category = id === 'EST' || id === 'FRA' ? 'hotels' : 'all'
  const years = [1999, 2001, 2002, 2003, 2004, 2005, 2006]
  const profiles = years.map(year => series(id, year, category)).filter(row => row.comparable).map(row => row.values)
  assert.equal(profiles.length, id === 'IRL' ? 1 : 3, id)
  const fixed = id === 'FRA' ? opening.values : Array(12).fill(null)
  if (id === 'FRA') assert.equal(fixed.filter(Boolean).length, 5)
  return { values: allocate(opening.annual, fixed, profiles), observed: false }
}

// Apply only to the region set reflected by the tourism series.
const excluded = {
  CYP: ['CYN', 'CNM'],
  DNK: ['FRO', 'GRL'],
  FRA: ['FR-GF', 'FR-GP', 'FR-MQ', 'FR-RE', 'FR-YT', 'CLP', 'PYF', 'ATF', 'NCL', 'BLM', 'MAF', 'SPM', 'WLF'],
  GBR: ['WSB', 'AIA', 'BMU', 'IOT', 'VGB', 'CYM', 'ESB', 'FLK', 'GIB', 'GGY', 'IMN', 'JEY', 'MSR', 'PCN', 'SHN', 'SGS', 'TCA'],
  GRC: ['GR-69'],
  NLD: ['NL-BQ1', 'NL-BQ2', 'NL-BQ3', 'ABW', 'CUW', 'SXM'],
  NOR: ['BVT+00?', 'NO-21']
}
const path = process.argv[2] ?? 'data/catalogs/opening-calibration-2000.json'
const text = readFileSync(path, 'utf8')
const opening = JSON.parse(text)
const before = JSON.stringify(opening.countries, null, 2).replaceAll('\n', '\n  ')
assert.equal(opening.opening, '2000-01-01')
assert.equal(countries.length, 31)
const observed = [], estimated = []
for (const id of countries) {
  const { values, observed: direct } = season(id)
  const country = opening.countries[id]
  if (id === 'DEU' || id === 'AUT') assert.deepEqual(values, country.tourismNights)
  country.tourismNights = values
  if (excluded[id]) country.tourismExcludedRegions = excluded[id]
  if (direct) observed.push(id)
  else estimated.push(id)
}
const after = JSON.stringify(opening.countries, null, 2).replaceAll('\n', '\n  ')
const eol = text.includes('\r\n') ? '\r\n' : '\n'
const normalized = text.replaceAll('\r\n', '\n')
assert.ok(normalized.includes(before))
writeFileSync(path, normalized.replace(before, () => after).replaceAll('\n', eol))
console.log('Complete 2000 monthly series:', observed.join(', '))
console.log('Estimated seasonal shares:', estimated.join(', '))
