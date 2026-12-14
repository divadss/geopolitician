import { readFileSync, writeFileSync } from 'node:fs'

const json = path => JSON.parse(readFileSync(new URL('../data/' + path, import.meta.url), 'utf8'))
const sources = {}
function packet(key, name) {
  const path = 'research/inbox/' + name + '/packet.json'
  const value = json(path)
  if (value.state !== 'ready' || value.task_id + '/' + value.batch_id !== name)
    throw new Error('Unreviewed source ' + path)
  sources[key] = path
  return value.records
}
const wellbeing = 'm3-regional-wellbeing/'
const migration = 'm5-demography-migration/'
const evs = packet('evs', wellbeing + 'evs-national-life-satisfaction-pilots-1999')
const jgss = packet('jgss', wellbeing + 'jpn-jgss-national-happiness-and-prefectural-samples-2000-2001')
const water = packet('water', 'm1-work-services/europe-public-water-and-wastewater-connections-1999-2001')
const dpp = packet('prague', 'm1-work-services/prague-transit-fares-and-service-volume-1999-2001')
const housing = packet('housing', migration + 'cze-deu-bamf-registered-flows-and-border-housing-1999-2001')
const residence = packet('residence', migration + 'cze-deu-directional-migration-registers-1999-2001')
const demography = packet('demography', migration + 'cze-deu-national-age-sex-fertility-mortality-1995-2005')

function measure(rows, metric, year, unit) {
  const found = rows.filter(r => r.metric === metric && r.period.start.startsWith(String(year)))
  if (found.length !== 1 || found[0].unit !== unit || !Number.isFinite(found[0].value) ||
      !['documented', 'published-estimate', 'qualified-estimate'].includes(found[0].status))
    throw new Error('Invalid ' + metric + ' for ' + year)
  return found[0].value
}
const country = (rows, id) => rows.filter(r => r.subject.id === id)
const annual = json('catalogs/life-satisfaction-2000.json').annual
const satisfaction = {}
for (const [id, code] of [['CZE', 'cz'], ['SVK', 'sk'], ['DEU', 'de']]) {
  const survey = country(evs, id)
  const score = metric => 'wellbeing.life-satisfaction.' + metric
  const estimate = measure(survey, score('game-score'), 1999, 'score-0-100')
  const mean = measure(survey, score('mean'), 1999, 'score-1-10')
  if (Math.abs(estimate - 10 * mean) > 1e-8 || estimate < 0 || estimate > 100)
    throw new Error('Invalid EVS scale for ' + id)
  // Prefer an actual life satisfaction result for 2000 over the prior year.
  if (annual[code] == null) satisfaction[id] = +estimate.toFixed(1)
}

const japan = []
for (const year of [2000, 2001]) {
  function response(question) {
    const key = 'wellbeing.jgss.' + question + '.'
    const valid = measure(jgss, key + 'valid-responses', year, 'people')
    const counts = [1, 2, 3, 4, 5].map(k => measure(jgss, key + 'responses.category-' + k, year, 'people'))
    const mean = counts.reduce((total, n, i) => total + n * (i + 1), 0) / valid
    const reported = jgss.find(r => r.metric === key + 'mean-unweighted' && r.period.start.startsWith(String(year)))
    if (valid <= 0 || valid !== counts.reduce((sum, n) => sum + n, 0) ||
        reported?.period.end !== year + '-11-30' || Math.abs(reported.value - mean) > .000051)
      throw new Error('Invalid Japanese survey counts for ' + question + ' ' + year)
    // Lower codes indicate greater satisfaction. There are no regional means.
    return (5 - mean) / 4
  }
  const finances = response('household-finances')
  const domains = ['area-of-residence', 'leisure', 'family-life', 'friendships', 'health'].map(response)
  japan.push({ surveyedThrough: year + '-11-30', finances, nonfinancial: domains.reduce((a, b) => a + b) / 5,
    happiness: response('current-happiness') })
}

const waterServices = {}
for (const id of [...new Set(water.map(r => r.subject.id))].sort()) {
  const rows = country(water, id)
  const entry = {}
  for (const [name, metric] of Object.entries({
    publicSupply: 'public-water-supply',
    collection: 'sewerage.urban-collection',
    treated: 'wastewater-treatment.all',
    urbanTreatment: 'wastewater-treatment.urban-and-other',
    tertiary: 'wastewater-treatment.urban-tertiary',
  })) {
    const key = 'services.water.' + metric + '.share'
    const year = [2000, 1999, 2001].find(y => rows.some(r => r.metric === key && r.period.start.startsWith(String(y))))
    if (year == null) continue
    const value = measure(rows, key, year, 'percent')
    if (value < 0 || value > 100) throw new Error('Invalid water access for ' + id)
    entry[name] = { year, share: value / 100 }
  }
  if (Object.keys(entry).length) waterServices[id] = entry
}

const homes = {}
const household = json('catalogs/household-size-2000.json').national.CZE
for (const row of housing.filter(r => r.metric === 'housing.migration.planning-available-stock')) {
  const { id } = row.subject
  if (row.period.start !== '2001-03-01' || row.unit !== 'dwelling' || row.status !== 'qualified-estimate' ||
      !Number.isInteger(row.value) || row.value < 0 || homes[id] != null || !(household > 0))
    throw new Error('Invalid housing reference for ' + id)
  homes[id] = Math.round(row.value * household)
}
const moves = direction => measure(country(residence, 'CZE'), 'demography.' + direction + '.slovak-residence', 2000, 'registered_moves')
const registered = [
  { from: 'SVK', to: 'CZE', annual: moves('immigration') },
  { from: 'CZE', to: 'SVK', annual: moves('emigration') },
]
if (registered[0].annual - registered[1].annual !== moves('net-migration')) throw new Error('Invalid migration balance')
const permits = [1999, 2000, 2001].map(year => measure(country(housing, 'DEU'),
  'demography.german-register.commuter-permits-first-time-czech', year, 'permit'))

const vitalProfiles = {}
for (const id of ['CZE', 'DEU']) {
  const rows = country(demography, id)
  const national = []
  for (let year = 2000; year <= 2005; year++) {
    const fertility = measure(rows, 'demography.total-fertility-rate', year, 'live births per woman')
    const exposure = []
    // Non-overlapping maternal age groups. Approximate 50+ by 50–54.
    for (let age = 10; age <= 50; age += 5) {
      const band = 'y' + age + '-' + (age + 4)
      const value = measure(rows.filter(r => r.id.endsWith('-' + (age === 50 ? 'y-ge50' : band))),
        'demography.fertility-by-age', year, 'live births per woman')
      const population = sex => rows.find(r => r.id === ['population', id.toLowerCase(), sex, year, band].join('-'))?.value
      const proportion = population('female') / population('total')
      if (!(proportion > 0 && proportion <= 1)) throw new Error('Invalid female population for ' + id)
      exposure.push(value * proportion / fertility)
    }
    // Five-year rates use the observed age mix. Check the synthetic total
    // against the single-year series, allowing for the two outer groups.
    const single = rows.filter(r => r.period.start === year + '-01-01' && r.metric === 'demography.fertility-by-age' &&
      /-y\d\d$/.test(r.id))
    if (single.length !== 35 || Math.abs(single.reduce((sum, r) => sum + r.value, 0) - fertility) > .005)
      throw new Error('Inconsistent fertility for ' + id + ' ' + year)
    const deaths = rows.filter(r => r.record_set === 'mortality-' + id.toLowerCase() + '-total' &&
      r.period.start === year + '-01-01')
    // Equal exposure across each set of five single ages. The final group is already open-ended.
    function rate(age) {
      const suffix = age === 0 ? '-y-lt1' : age === 85 ? '-y-ge85' : '-y' + age
      return measure(deaths.filter(r => r.id.endsWith(suffix)), 'demography.life-table-death-rate-by-age-sex',
        year, 'deaths per person-year')
    }
    const mortality = Array.from({ length: 17 }, (_, i) =>
      [0, 1, 2, 3, 4].reduce((total, j) => total + rate(5 * i + j), 0) / 5)
    mortality.push(rate(85))
    if (mortality.some(m => m < 0 || m > 1) || !(fertility > 0)) throw new Error('Invalid vital profile for ' + id)
    national.push({ year, exposure, mortality })
  }
  vitalProfiles[id] = national
}
const city = country(dpp, 'CZ-10')
const transit = { 'CZ-10': [2000, 2001].map(year => {
  const metric = (name, unit) => measure(city, 'transport.transit.' + name, year, unit)
  const passengers = mode => metric('passengers.' + mode, 'thousand_passengers')
  const annualTrips = 1000 * passengers('all-modes')
  const revenue = metric('fare-revenue', 'CZK_millions_current')
  const costs = metric('operating-costs', 'CZK_millions_current')
  if (annualTrips !== 1000 * (passengers('metro') + passengers('bus') + passengers('tram')) ||
      Math.abs(100 * revenue / costs - metric('fare-revenue-cost-ratio', 'percent')) > .005)
    throw new Error('Inconsistent DPP annual totals for ' + year)
  return { year, annualTrips, fareCoverage: revenue / costs }
}) }
const data = { sources, satisfaction, japan, waterServices, homes, registered, permits, vitalProfiles, transit }
writeFileSync(new URL('../data/catalogs/civil-calibration-2000.json', import.meta.url), JSON.stringify(data, null, 2) + '\n')
