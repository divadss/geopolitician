// Rebuild the aggregate food demand catalog from the archived FAOSTAT observations.
import { readFileSync, writeFileSync } from 'node:fs'
import { addRegionalFood } from './food-regional-relief-2000.mjs'

const load = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const observations = batch => load('data/research/inbox/m5-food-balances/' + batch + '/packet.json').records
const yearbook = observations('un-statistical-yearbook-food-supply-2000')
const annualSupply = new Set(yearbook.map(record => record.subject.id))
const balances = observations('world-food-energy-supply-2000')
// Keep the full FAOSTAT annual balances. The older UN edition only replaces
// the corresponding three-year estimates, including their derived totals.
for (const record of balances) {
  if (annualSupply.has(record.subject.id) && record.metric === 'food.aggregate.daily-energy-supply' &&
      record.period.kind !== 'interval') throw new Error('Already covered by FAOSTAT ' + record.subject.id)
}
const records = [
  ...balances.filter(record => !annualSupply.has(record.subject.id)),
  ...yearbook,
  ...observations('palestine-food-supply-and-small-territories-review-2000'),
  ...observations('yugoslavia-kosovo-food-supply-and-harvest-2000')
]
const { countries } = load('web/public/maps/atlas.json')
const codes = new Set(countries.map(country => country.id))
const entries = new Map()
const kcalPerUnit = 3_500_000_000
const supply = {}

for (const record of records) {
  const { subject, record_set: key, metric, value, unit, period } = record
  const annual = period.start === '2000-01-01' && period.end === '2000-12-31'
  const dailyAverage = metric === 'food.aggregate.daily-energy-supply' && period.kind === 'interval' &&
    ((period.start === '1999-01-01' && period.end === '2001-12-31') ||
      (period.start === '2000-01-01' && period.end === '2002-12-31') ||
      (period.start === '1998-01-01' && period.end === '2000-12-31'))
  const yugoslaviaProxy = subject.id === 'SRB' && metric === 'food.aggregate.daily-energy-supply' &&
    period.start === '2001-01-01' && period.end === '2001-12-31'
  if (!codes.has(subject.id) || (!annual && !dailyAverage && !yugoslaviaProxy) || !Number.isFinite(value) || value <= 0)
    throw new Error('Invalid food supply observation ' + record.id)
  const food = supply[subject.id] ??= {}
  if (metric === 'food.aggregate.cereal-output' && unit === 'tonnes') {
    if (food.cerealTonnes !== undefined) throw new Error('Duplicate cereal output for ' + subject.id)
    food.cerealTonnes = value
    continue
  }
  const country = entries.get(subject.id) ?? { areas: new Map() }
  entries.set(subject.id, country)
  if (metric === 'food.aggregate.human-consumption' && unit === 'food_unit_per_year') {
    if (country.demand !== undefined) throw new Error('Duplicate annual food demand for ' + subject.id)
    country.demand = value
    continue
  }
  const area = country.areas.get(key) ?? {}
  country.areas.set(key, area)
  if (metric === 'food.aggregate.daily-energy-supply' && unit === 'kcal_per_capita_per_day' && area.daily === undefined)
    area.daily = value
  else if (metric === 'food.aggregate.population' && ['thousand_persons', 'persons'].includes(unit) && area.population === undefined)
    area.population = unit === 'thousand_persons' ? value * 1000 : value
  else throw new Error('Unexpected or duplicate input ' + record.id)
}

for (const [code, { areas, demand: reported }] of entries) {
  let total = 0
  for (const area of areas.values()) total += area.daily * area.population * 366 / kcalPerUnit
  if (!areas.size || Number(total.toFixed(3)) !== reported) throw new Error('Inconsistent annual food supply for ' + code)
  supply[code].annualDemand = reported
}
// Norway and Taiwan use a different treatment of imported feed.
const pilot = new Set(['AUS', 'CAN', 'CHE', 'DEU', 'ESP', 'FRA', 'GBR', 'ITA', 'JPN', 'KOR', 'NLD', 'SWE', 'USA'])
const calendar2000 = period => period.kind === 'calendar-year' && period.start === '2000-01-01' && period.end === '2000-12-31'
const fiscalJapan = period => period.kind === 'fiscal-year' && period.start === '2000-04-01' && period.end === '2001-03-31'
for (const record of observations('maff-food-self-sufficiency-2000')) {
  const { subject: { id }, value, unit, metric, period } = record
  if (!pilot.has(id)) continue
  if (metric !== 'food.aggregate.calorie-self-sufficiency' || unit !== 'percent' ||
      !(id === 'JPN' ? fiscalJapan(period) : calendar2000(period)) || !Number.isFinite(value) || value <= 0 ||
      !supply[id]?.annualDemand || supply[id].selfSufficiency !== undefined)
    throw new Error('Invalid self-sufficiency for ' + id)
  supply[id].selfSufficiency = value / 100
}
for (const code of pilot) {
  if (!supply[code]?.selfSufficiency) throw new Error('Missing self-sufficiency for ' + code)
}
// Partners establish possible routes. Only the aggregate share determines
// the capacity proxy, independently of the money value of bilateral trade.
const imports = [
  ...observations('japan-imported-calories-and-food-trade-partners-2000'),
  ...observations('singapore-korea-food-import-dependence-and-suppliers-2000')
]
const importers = ['JPN', 'SGP', 'KOR']
if (imports.some(r => !importers.includes(r.subject.id))) throw new Error('Unexpected food importer')
for (const id of importers) {
  const suppliers = new Set()
  let share, monthly, seaTradeOnly
  for (const { metric, period, value, unit } of imports.filter(r => r.subject.id === id)) {
    const annual = calendar2000(period)
    if (metric === 'food.aggregate.imported-calorie-share' && unit === 'percent' && id !== 'SGP' &&
        (id === 'JPN' ? fiscalJapan(period) : annual) && Number.isFinite(value) && share === undefined)
      share = value / 100
    else if (id === 'SGP' && metric === 'food.aggregate.imported-food-share' && unit === 'percent' &&
        period.kind === 'as-of' && period.start === '2000-08-01' && period.end === '2000-08-31' &&
        Number.isFinite(value) && share === undefined)
      share = value / 100
    else if (id === 'SGP' && metric === 'food.aggregate.domestic-calorie-share-proxy' && unit === 'percent' &&
        annual && Number.isFinite(value) && supply[id].selfSufficiency === undefined)
      supply[id].selfSufficiency = value / 100
    else if (id === 'KOR' && metric === 'food.aggregate.regular-land-crossings' && unit === 'connections' &&
        annual && value === 0 && seaTradeOnly === undefined)
      seaTradeOnly = true
    else if (metric === 'food.aggregate.import-capacity-reference' && unit === 'food_unit_per_month' &&
        annual && Number.isFinite(value) && monthly === undefined)
      monthly = value
    else if (['food.aggregate.import-partner', 'food.aggregate.maritime-import-partner'].includes(metric) &&
        unit === 'government_code' && annual && value !== id && codes.has(value) && !suppliers.has(value))
      suppliers.add(value)
    else throw new Error('Invalid food imports record ' + id + ' ' + metric)
  }
  if (!(share > 0 && share < 1) || share + supply[id].selfSufficiency !== 1 ||
      Number((supply[id].annualDemand * share / 12).toFixed(5)) !== monthly ||
      suppliers.size !== 5 || id === 'KOR' && !seaTradeOnly)
    throw new Error('Inconsistent imports for ' + id)
  supply[id].imports = { share, suppliers: [...suppliers], seaTradeOnly }
}
// A grant must have the same funder and physical origin here. Credit and
// cumulative handover reports are evidence, not extra, spendable consignments.
const aid = observations('japan-wfp-north-korea-emergency-food-2000')
  .filter(r => r.record_set === 'jpn-wfp-prk-march-2000')
const grantInput = (name, unit) => {
  const rows = aid.filter(r => r.metric === 'food.aggregate.grant-' + name)
  if (rows.length !== 1 || rows[0].subject.id !== 'JPN' || rows[0].unit !== unit)
    throw new Error('Invalid Japan WFP grant input ' + name)
  return rows[0]
}
const recipient = grantInput('recipient', 'government_code').value
const origin = grantInput('origin', 'government_code').value
const tonnes = grantInput('volume', 'tonnes').value
const kcal = grantInput('energy-density', 'kcal_per_100g').value
const { value: monthlyUnits, period } = grantInput('monthly-ceiling', 'food_unit_per_month')
if (origin !== 'JPN' || recipient !== 'PRK' || !codes.has(recipient) ||
    period.start !== '2000-05-01' || period.end !== '2000-08-31' ||
    ![tonnes, kcal, monthlyUnits].every(n => Number.isFinite(n) && n > 0) ||
    Math.abs(tonnes * 10000 * kcal / kcalPerUnit - 4 * monthlyUnits) > 1e-8)
  throw new Error('Inconsistent Japan WFP grant ceiling')
supply[origin].grant = { recipient, firstMonth: period.start, finalMonth: period.end.slice(0, 8) + '01', monthlyUnits }

addRegionalFood(supply, countries, observations, calendar2000, load, kcalPerUnit)
const catalog = Object.fromEntries(Object.keys(supply).sort().map(id => [id, supply[id]]))
writeFileSync(new URL('../data/catalogs/food-supply-2000.json', import.meta.url), JSON.stringify(catalog, null, 2) + '\n')
console.log('Food demand in %d countries, %d MAFF shares, %d import profiles, %d relief programmes',
  Object.values(catalog).filter(c => c.annualDemand).length, pilot.size,
  Object.values(catalog).filter(c => c.imports).length, Object.values(catalog).filter(c => c.relief).length)
