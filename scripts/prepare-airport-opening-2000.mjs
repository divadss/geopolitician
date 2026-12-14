import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'

const json = path => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''))
const catalog = name => json(`data/catalogs/${name}.json`)
function packet(name, task = 'm3-airport-capacity') {
  const data = json(`data/research/inbox/${task}/${name}/packet.json`)
  assert.equal(data.task_id, task)
  assert.equal(data.batch_id, name)
  assert.equal(data.state, 'ready')
  const rows = new Map(data.records.map(row => [row.id, row]))
  assert.equal(rows.size, data.records.length)
  return id => {
    const row = rows.get(id)
    assert.ok(row && Number.isFinite(row.value) && row.value >= 0, `${name}/${id}`)
    return row.value
  }
}

const changi = packet('changi-traffic-and-terminal-capacity-1999-2001')
const survey = packet('heathrow-international-passenger-visits-1999-2000')
const prague = packet('heathrow-prague-monthly-civil-traffic-1999-2001')
const capacity = packet('opening-monthly-airport-passenger-cargo-and-movement-capacity')
const narita = packet('narita-annual-and-monthly-civil-traffic-1999-2001')
const ips = packet('heathrow-visits-by-residence-and-destination-2000', 'm5-real-economy')
const accommodation = catalog('visitor-accommodation-2000')
const sites = new Map(catalog('transport-2000').sites.map(site => [site.id, site]))
const months = Array.from({ length: 12 }, (_, i) => String(i + 1).padStart(2, '0'))
const sum = numbers => numbers.reduce((a, b) => a + b, 0)
const sin = (date, metric) => changi(`sin-${date}-${metric}`)

// Reconcile both CAAS releases without filling missing 1999 cargo months or changing reported totals.
const components = {
  passengers: ['arriving', 'departing', 'transit'],
  'flight-operations': ['arrivals', 'departures'],
  freight: ['imports', 'exports'],
  mail: ['incoming', 'outgoing']
}
const differences = {
  '2000-flight-operations': 9, '2000-flight-operations-departures': 9,
  '2001-flight-operations': -1, '2001-flight-operations-departures': -1, '2001-freight-imports': -1
}
const sinCapacity = Math.round(changi('sin-t1-t2-capacity-2000') / 12)
for (const year of [1999, 2000, 2001]) {
  const dates = months.map(month => `${year}-${month}`)
  for (const [total, parts] of Object.entries(components)) {
    const metrics = parts.map(part => total + '-' + part)
    assert.equal(sin(year, total), sum(metrics.map(metric => sin(year, metric))))
    if (year === 1999 && total === 'freight') continue
    for (const date of dates) {
      const gap = sin(date, total) - sum(metrics.map(metric => sin(date, metric)))
      assert.ok(Math.abs(gap) <= (total === 'freight' ? 1 : 0), `${date} ${total}`)
    }
    for (const metric of [total, ...metrics]) {
      const key = year + '-' + metric
      assert.equal(sum(dates.map(date => sin(date, metric))) - sin(year, metric), differences[key] ?? 0, key)
    }
  }
  assert.ok(dates.every(date => sin(date, 'passengers') <= sinCapacity))
}
assert.equal(Math.round((sin(1999, 'passengers') - sin(1999, 'passengers-transit')) / 1000) * 1000,
  sites.get('airport-singapore-changi').traffic.internationalPassengers)

function segments(code) {
  const route = 'lhr-' + code + '-segments-'
  const monthly = []
  for (const year of [1999, 2000]) {
    const annual = kind => survey(`${route}${year}-${kind}`)
    const values = months.map(month => {
      const value = kind => code === 'prg'
        ? prague(`heathrow-prague-opening-civil-${year}-${month}-route-${kind}`)
        : survey(`${route}${year}-${month}-${kind}`)
      return { all: value('all'), scheduled: value('scheduled'), charter: value('charter') }
    })
    for (const v of values) assert.equal(v.all, v.scheduled + v.charter)
    assert.equal(annual('all'), annual('scheduled') + annual('charter'))
    for (const kind of ['all', 'scheduled', 'charter']) {
      const gap = code === 'sin' && year === 2000 && kind !== 'charter' ? -2773 : 0
      assert.equal(sum(values.map(v => v[kind])) - annual(kind), gap, `${year} ${code} ${kind}`)
    }
    monthly.push(...values.map(v => v.all))
  }
  return { annual: survey(route + '1999-all'), peak: Math.max(...monthly) }
}

// Apply county shares separately by residence and trip purpose. Each return journey is one visit.
const terminating = survey('lhr-survey-terminating')
const londonEnd = terminating / (terminating + survey('lhr-survey-connecting'))
const groups = ['uk-business', 'uk-leisure', 'foreign-business', 'foreign-leisure'].map(group => {
  const value = metric => survey(`lhr-survey-${group}-${metric}`)
  return { outbound: group.startsWith('uk-'), passengers: value('passengers'), london: value('london') / 100,
    dayShare: (value('half-day') + value('day')) / 100, duration: value('avg') }
})
const scheduled = sum(groups.map(g => g.passengers))
assert.equal(terminating - scheduled, 25) // Charter passengers, thousands.

// IPS reports visits via Heathrow by country group. Use their ratio, never their combined
// volume, for the direction split. Day visits for Europe include all modes of transport.
function demand(segments, otherEnd, outbound, longHaul, market, destination) {
  const prefix = 'ips-2000-' + market
  const here = prefix + (outbound ? '-out-' : '-in-')
  const both = ips(prefix + '-out-heathrow-visits') + ips(prefix + '-in-heathrow-visits')
  const direction = ips(here + 'heathrow-visits') / both
  const residents = groups.filter(g => g.outbound === outbound)
  const headcount = sum(residents.map(g => g.passengers))
  let total = 0, days = 0, duration = 0
  for (const group of residents) {
    const visits = segments / 2 * londonEnd * otherEnd * direction * group.passengers / headcount * group.london
    total += visits
    days += visits * group.dayShare
    duration += visits * group.duration
  }
  assert.ok(total > 0 && total <= ips(here + 'heathrow-visits') * 1000)
  const nightsPerStay = accommodation[destination]?.foreignNights ??
    Math.max(1, Math.round((duration - days * 0.5) / (total - days) - 1))
  const annualDayDemand = longHaul ? 0 : Math.round(total * ips(here + 'day-visits') / ips(here + 'visits'))
  return { annualOvernightDemand: Math.round(total) - annualDayDemand, annualDayDemand, nightsPerStay }
}

const gbp = catalog('world-2000-profile').currencies.GBR
assert.equal(gbp.activeId, 'GBP')
assert.ok(gbp.unitsPerDollar > 0)
const yieldUsd = survey('ba-passenger-yield-2000') / 100 / gbp.unitsPerDollar
const loadFactor = survey('ba-passenger-load-factor-2000') / 100
assert.ok(loadFactor > 0 && loadFactor <= 1)
function distanceKm(a, b) {
  const rad = Math.PI / 180
  const h = Math.sin((b.latitude - a.latitude) * rad / 2) ** 2 +
    Math.cos(a.latitude * rad) * Math.cos(b.latitude * rad) * Math.sin((b.longitude - a.longitude) * rad / 2) ** 2
  return 12742 * Math.asin(Math.sqrt(h))
}

const london = 'GB-LONDON'
const markets = { prg: 'cee', waw: 'cee', fra: 'de', nrt: 'jp', sin: 'asia' }
const lhr = sites.get('airport-london-heathrow')
const terminals = [], links = []
for (const { code, id, regionId, otherEnd, longHaul = false } of [
  { code: 'prg', id: 'airport-prague-ruzyne', regionId: 'CZ-10', otherEnd: 1 },
  { code: 'waw', id: 'airport-waw', regionId: 'PL-MZ', otherEnd: 1 },
  { code: 'fra', id: 'airport-frankfurt', regionId: 'DE-HE', otherEnd: 1 - survey('fra-transfers-2000') / 100 },
  { code: 'nrt', id: 'airport-nrt', regionId: 'JP-12', longHaul: true,
    otherEnd: 1 - narita('nrt-naa-1999-passengers-international-transit') / narita('nrt-naa-1999-passengers-international') },
  { code: 'sin', id: 'airport-singapore-changi', regionId: 'SG-04', longHaul: true,
    otherEnd: 1 - survey('sin-transfers-2002') / 100 }
]) {
  const site = sites.get(id)
  assert.ok(site?.kind === 'airport' && otherEnd > 0 && otherEnd <= 1)
  if (code !== 'prg') {
    const passengers = code === 'sin' ? sinCapacity : capacity(id + '-2000-passengers-capacity-operational-monthly-estimate')
    const name = code === 'waw' ? 'Warszawa–Okęcie' : site.name
    terminals.push({ id, name, mode: 'airport', regionId, longitude: site.longitude, latitude: site.latitude,
      monthlyCapacity: { passengers, energy: 0, food: 0 }, estimated: code !== 'sin' })
  }
  const { annual, peak } = segments(code)
  const monthlyCapacity = code === 'prg' ? prague('heathrow-prague-opening-civil-route-opening-monthly')
    : Math.ceil(Math.max(peak / 2, annual / 24 / loadFactor) / 1000) * 1000
  assert.ok(monthlyCapacity * 2 >= peak)
  const fareUsd = Math.round(distanceKm(lhr, site) * yieldUsd * 100) / 100
  for (const outbound of [true, false]) {
    const [fromRegionId, toRegionId] = outbound ? [london, regionId] : [regionId, london]
    links.push({ fromRegionId, toRegionId, mode: 'air', monthlyCapacity,
      ...demand(annual, otherEnd, outbound, longHaul, markets[code], toRegionId), fareUsd })
  }
}

writeFileSync('data/catalogs/airport-opening-2000.json', JSON.stringify({ year: 2000, terminals, links }, null, 2) + '\n')
