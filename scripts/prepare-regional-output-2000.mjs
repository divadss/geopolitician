import { readFileSync, writeFileSync } from 'node:fs'

const year = 2000
const task = 'm3-opening-statistics'
const metric = 'economy.gdp.current-market-prices'
const inputs = [
  {
    country: 'CZE',
    batch: 'cze-period-boundary-gdp-2000',
    sourceId: 'czso-yearbook-2002',
    unit: 'CZK_millions_current',
  },
  {
    country: 'SVK',
    batch: 'cze-svk-regional-accounts-2000-2001',
    sourceId: 'euro-opening-gdp',
    unit: 'EUR_millions_current',
  },
]
const read = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const scenario = read('data/scenarios/00-world.json')
if (scenario.start !== year + '-01-01') throw new Error('Regional GDP must cover the World 2000 opening year.')

const countries = {}
for (const { country, batch, sourceId, unit } of inputs) {
  const packetPath = `data/research/inbox/${task}/${batch}/packet.json`
  const packet = read(packetPath)
  const source = packet.sources.find(item => item.id === sourceId)
  if (packet.task_id !== task || packet.batch_id !== batch || packet.state !== 'ready' ||
      !source?.publisher || new URL(source.url).protocol !== 'https:') {
    throw new Error('Expected published regional accounts in ' + packetPath)
  }

  const definition = scenario.countries.find(item => item.id === country)
  const expected = new Set(definition.regions.map(region => region.id))
  const regionalGdp = new Map()
  for (const record of packet.records) {
    if (record.metric !== metric || record.period.start !== year + '-01-01' ||
        !expected.has(record.subject.id)) continue
    const id = record.subject.id
    if (record.period.kind !== 'calendar-year' || record.period.end !== year + '-12-31' ||
        record.period.precision !== 'year' || record.subject.kind !== 'region' || record.subject.mapping !== 'exact' ||
        record.status !== 'documented' || record.unit !== unit ||
        !record.citations.some(citation => citation.source_id === sourceId) ||
        !Number.isFinite(record.value) || record.value <= 0 || regionalGdp.has(id)) {
      throw new Error('Invalid regional GDP evidence: ' + record.id)
    }
    regionalGdp.set(id, record.value)
  }
  if (regionalGdp.size !== expected.size) throw new Error('Incomplete regional GDP for ' + country)
  if (country === 'CZE') {
    const national = packet.records.find(record =>
      record.subject.kind === 'government' && record.subject.id === country && record.metric === metric &&
      record.unit === unit && record.period.start === year + '-01-01' && record.period.end === year + '-12-31')
    const sum = [...regionalGdp.values()].reduce((total, value) => total + value, 0)
    if (!national || Math.abs(sum - national.value) > (expected.size + 1) / 2) {
      throw new Error('Czech regional GDP must reconcile to the published national total within rounding.')
    }
  }
  countries[country] = {
    sourceUrl: source.url,
    packet: packetPath,
    unit,
    regionalGdp: Object.fromEntries([...expected].sort().map(id => [id, regionalGdp.get(id)])),
  }
}

writeFileSync(new URL('../data/catalogs/regional-output-2000.json', import.meta.url),
  JSON.stringify({ year, countries }, null, 2) + '\n')
