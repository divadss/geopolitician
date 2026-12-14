import { readFileSync, writeFileSync } from 'node:fs'

const year = 2000
const task = 'm3-opening-statistics'
const extension = 'europe-canada-brazil-regional-output-2000'
const pilotMetric = 'economy.gdp.current-market-prices'
const inputs = [
  { country: 'CZE', batch: 'cze-period-boundary-gdp-2000', sourceId: 'czso-yearbook-2002',
    unit: 'CZK_millions_current', metric: pilotMetric, decimals: 0 },
  { country: 'SVK', batch: 'cze-svk-regional-accounts-2000-2001', sourceId: 'euro-opening-gdp',
    unit: 'EUR_millions_current', metric: pilotMetric, decimals: 2 },
  { country: 'DEU', batch: 'deu-pol-opening-accounts-1999-2001', sourceId: 'vgrdl-german-state-accounts-2025',
    unit: 'million_EUR_current', decimals: 3 },
  { country: 'POL', batch: 'deu-pol-opening-accounts-1999-2001', sourceId: 'eurostat-pol-gdp',
    unit: 'million_PLN_current', decimals: 2 },
  { country: 'JPN', batch: 'jpn-prefectural-accounts-1999-2001', sourceId: 'esri-prefectural-summary-1',
    unit: 'million_JPY_current', decimals: 0 },
  ...['AUT', 'BGR', 'ESP', 'FIN', 'HRV', 'LTU', 'ROU', 'SWE', 'TUR'].map(country => ({
    country, batch: extension, sourceId: 'eurostat', unit: 'million_EUR_current', decimals: 2,
  })),
  { country: 'BRA', batch: extension, sourceId: 'ibge', unit: 'million_BRL_current', decimals: 0 },
  { country: 'CAN', batch: extension, sourceId: 'statcan', unit: 'million_CAD_current', decimals: 0 },
  { country: 'USA', batch: 'usa-state-and-district-gdp-2000', sourceId: 'bea-sagdp',
    unit: 'million_USD_current', decimals: 1, excludedRegions: ['ASM', 'GUM', 'MNP', 'PRI', 'UMI', 'VIR'] },
]
const islands = { 'ES-PM': ['es531', 'es532', 'es533'], 'ES-GC': ['es704', 'es705', 'es708'],
  'ES-TF': ['es703', 'es706', 'es707', 'es709'] }
const read = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const scenario = read('data/scenarios/00-world.json')
if (scenario.start !== year + '-01-01') throw new Error('Regional GDP must cover the World 2000 opening year.')

const packets = new Map()
const packetPath = batch => `data/research/inbox/${task}/${batch}/packet.json`
function evidence(batch) {
  if (!packets.has(batch)) {
    const packet = read(packetPath(batch))
    if (packet.task_id !== task || packet.batch_id !== batch || packet.state !== 'ready') {
      throw new Error('Expected published regional accounts in ' + batch)
    }
    packets.set(batch, packet)
  }
  return packets.get(batch)
}

// The Slovak pilot contains regional rows only. Its national check comes from
// the same Eurostat series as the other 2000 European accounts.
function series({ country, unit, sourceId, metric = 'economy.gdp.total', batch, decimals, excludedRegions = [] }, periodYear) {
  const fiscal = country === 'JPN'
  const start = periodYear + (fiscal ? '-04-01' : '-01-01')
  const end = fiscal ? (periodYear + 1) + '-03-31' : periodYear + '-12-31'
  const expected = scenario.countries.find(c => c.id === country).regions.map(r => r.id)
    .filter(id => !excludedRegions.includes(id)).sort()
  const parts = new Map(expected.map(id => [id, []]))
  let national, extra
  const rows = evidence(batch).records
  const controls = country === 'SVK' ? evidence(extension).records.filter(r => r.subject.id === country) : []
  for (const row of [...rows, ...controls]) {
    const id = row.subject.id
    const control = country === 'SVK' && id === country
    const outside = row.metric === 'economy.gdp.extra-regio'
    if ((!parts.has(id) && id !== country) || row.period.start !== start
        || row.unit !== (control ? 'million_EUR_current' : unit)
        || (!outside && row.metric !== (control ? 'economy.gdp.total' : metric))) continue
    const source = control ? 'eurostat' : id === 'PL-MZ' ? 'eurostat-pol-mazowieckie-gdp' : sourceId
    const status = batch === extension || control || country === 'USA' ? 'published-estimate' : 'documented'
    // ESRI's control covers the 47 prefectures in the regional accounts.
    const narrower = outside || islands[id] || ((fiscal || country === 'USA') && id === country)
    if (row.period.kind !== (fiscal ? 'fiscal-year' : 'calendar-year') || row.period.end !== end
        || row.period.precision !== 'year' || row.status !== status || !row.citations.some(c => c.source_id === source)
        || !Number.isFinite(row.value) || row.value <= 0 || row.subject.kind !== (id === country ? 'government' : 'region')
        || row.subject.mapping !== (narrower ? 'source-narrower' : 'exact')) {
      throw new Error('Invalid regional GDP evidence: ' + row.id)
    }
    if (outside) {
      if (id !== country || extra != null) throw new Error('Invalid extra-regio output: ' + row.id)
      extra = row.value
    } else if (id === country) {
      if (national != null) throw new Error('Duplicate GDP control: ' + row.id)
      national = row.value
    } else parts.get(id).push(row)
  }

  const regional = {}
  let count = 0
  for (const [id, rows] of parts) {
    const required = islands[id]
    if (rows.length !== (required?.length ?? 1)
        || required?.some(code => !rows.some(r => r.id.endsWith('-' + code)))) {
      throw new Error('Incomplete or overlapping GDP evidence for ' + id)
    }
    regional[id] = Number(rows.reduce((sum, r) => sum + r.value, 0).toFixed(decimals))
    count += rows.length
  }
  const total = Object.values(regional).reduce((a, b) => a + b, 0)
  if (country === 'USA') {
    // BEA reports the national total on a wider basis. Reconcile all 51
    // observations independently against the eight published area totals.
    const checks = rows.filter(r => r.metric === 'economy.gdp.bea-region')
    if (expected.length !== 51 || new Set(checks.map(r => r.record_set)).size !== 8 || checks.length !== 8
        || national == null || national <= total) throw new Error('Invalid BEA coverage')
    let checked = 0
    for (const check of checks) {
      const members = [...parts.values()].flat().filter(r => r.record_set === check.record_set)
      const sum = members.reduce((s, r) => s + r.value, 0)
      if (!members.length || check.period.start !== start || check.period.end !== end || check.unit !== unit
          || check.subject.id !== country || !check.citations.some(c => c.source_id === sourceId)
          || !Number.isFinite(check.value) || Math.abs(sum - check.value) > (members.length + 1) * .05 + 1e-8) {
        throw new Error('BEA area total disagrees with states: ' + check.id)
      }
      checked += members.length
    }
    if (checked !== expected.length) throw new Error('Missing BEA area control')
    return { regional, national, scopeDifference: Number((national - total).toFixed(decimals)) }
  }
  const tolerance = (count + 1 + Number(extra != null)) * .5 * 10 ** -decimals + 1e-8
  if (national == null || Math.abs(total + (extra ?? 0) - national) > tolerance) {
    throw new Error('Regional GDP does not reconcile to the published total for ' + country + ' in ' + periodYear)
  }
  return { regional, national, extra }
}

const countries = {}
for (const input of inputs) {
  const { country, batch, sourceId, unit } = input
  const source = evidence(batch).sources.find(row => row.id === sourceId)
  if (!source?.publisher || new URL(source.url).protocol !== 'https:') throw new Error('Invalid source in ' + batch)
  const { regional, national, extra, scopeDifference } = series(input, year)
  if (country === 'JPN') {
    // Japan's fiscal year starts in April. Approximate January–March using FY1999.
    const prior = series(input, year - 1).regional
    for (const id of Object.keys(regional)) regional[id] = (prior[id] + 3 * regional[id]) / 4
  }
  countries[country] = {
    sourceUrl: source.url,
    packet: packetPath(batch),
    unit,
    ...(country === 'JPN' ? { basis: 'Calendar proxy, 1/4 FY1999 + 3/4 FY2000' } : { nationalGdp: national }),
    ...(extra != null && { extraRegio: extra }),
    ...(input.excludedRegions && { excludedRegions: input.excludedRegions, scopeDifference }),
    regionalGdp: regional,
  }
}

writeFileSync(new URL('../data/catalogs/regional-output-2000.json', import.meta.url),
  JSON.stringify({ year, countries }, null, 2) + '\n')
