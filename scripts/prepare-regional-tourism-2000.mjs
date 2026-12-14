import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'

const json = path => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''))
const world = json('data/scenarios/00-world.json')
const owners = new Map(world.countries.flatMap(c => c.regions.map(r => [r.id, c.id])))
const metrics = new Map([
  ['bed-places.all-covered-types', ['beds', 'bed_places']],
  ['guest-arrivals.all-covered-types.all-residents', ['arrivals', 'guest_arrivals']],
  ['guest-arrivals.all-covered-types.foreign-residents', ['foreignArrivals', 'guest_arrivals']],
  ['guest-nights.all-covered-types.all-residents', ['nights', 'guest_nights']],
  ['guest-nights.all-covered-types.foreign-residents', ['foreignNights', 'guest_nights']]
])
const observations = new Map()
const national = new Map()

for (const batch of ['central-europe-and-norway-regional-tourism-1999-2001', 'europe-regional-accommodation-2000']) {
  const data = json(`data/research/inbox/m5-real-economy/${batch}/packet.json`)
  assert.equal(data.batch_id, batch)
  assert.equal(data.state, 'ready')
  const sources = new Set(data.sources.map(s => s.id))
  for (const row of data.records) {
    const { subject, period, metric } = row
    if (subject.mapping !== 'exact' || period.start !== '2000-01-01' || period.end !== '2000-12-31') continue
    const key = metrics.get(metric.replace(/^tourism\.accommodation\./, ''))
    if (!key) continue
    const [field, unit] = key
    assert.ok(row.status === 'documented' && row.unit === unit && Number.isInteger(row.value) && row.value > 0, row.id)
    assert.ok(row.citations.some(c => sources.has(c.source_id) && c.locator.includes('nace_r2=I551-I553')), row.id)
    const group = subject.kind === 'government' ? national : observations
    if (group === observations) assert.ok(subject.kind === 'region' && owners.has(subject.id), row.id)
    const entry = group.get(subject.id) ?? {}
    assert.ok(!(field in entry), row.id)
    entry[field] = row.value
    group.set(subject.id, entry)
  }
}

// Compare like-for-like annual series. Keep the 52 Danish places missing from the regional
// breakdown unassigned. Partial countries and autonomous regions do not receive a residual.
for (const country of ['AUT', 'BEL', 'DEU', 'DNK', 'NLD', 'POL']) {
  const local = [...observations].filter(([id]) => owners.get(id) === country)
  for (const [field] of metrics.values()) {
    const total = local.reduce((value, [, r]) => value + r[field], 0)
    assert.equal(national.get(country)[field] - total, country === 'DNK' && field === 'beds' ? 52 : 0, country + ' ' + field)
  }
}
function lengthOfStay(nights, arrivals) {
  assert.ok(arrivals > 0 && nights >= arrivals && nights <= arrivals * 365)
  return Math.round(nights / arrivals)
}

const output = {}
for (const [id, r] of [...observations].sort(([a], [b]) => a.localeCompare(b, 'en'))) {
  const entry = { beds: r.beds }
  assert.ok(entry.beds > 0)
  if (id !== 'PT-20' && id !== 'PT-30') {
    entry.foreignNights = lengthOfStay(r.foreignNights, r.foreignArrivals)
    entry.domesticNights = lengthOfStay(r.nights - r.foreignNights, r.arrivals - r.foreignArrivals)
  }
  output[id] = entry
}
for (const destination of world.tourism.destinations) {
  if (output[destination.regionId]) assert.equal(output[destination.regionId].beds, destination.beds)
}
assert.equal(observations.size, 89)
writeFileSync('data/catalogs/visitor-accommodation-2000.json', JSON.stringify(output, null, 2) + '\n')
