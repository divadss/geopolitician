import { readFileSync, writeFileSync } from 'node:fs'

const year = 2000
const inputs = [
  {
    government: 'CZE',
    batch: 'cze-period-boundary-vital-rates-2000',
    sourceId: 'czso-2001-yearbook',
    coverage: 'Residents by permanent residence, with the population on 1 July 2000.',
    fromCounts: true,
  },
  {
    government: 'DEU',
    batch: 'deu-laender-vital-rates-1999-2001',
    sourceId: 'eurode1',
    coverage: 'Eurostat regional crude rates using annual average population.',
  },
  {
    government: 'JPN',
    batch: 'jpn-prefecture-vital-rates-1999-2001',
    sourceId: 'mhlw-vital-2000',
    coverage: 'Published rates for Japanese nationals in Japan, using the October population. The simulation applies the prefectural rates to all residents.',
  },
]
const birthCount = 'demography.births.live-count'
const deathCount = 'demography.deaths.count'
const population = 'demography.population.mid-year'
const birthRate = 'demography.births.crude-rate'
const deathRate = 'demography.deaths.crude-rate'
const read = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const scenario = read('data/scenarios/00-world.json')
if (scenario.start !== year + '-01-01') throw new Error('Regional vital rates must use the World 2000 opening year.')

const regions = new Map()
const sources = {}
for (const input of inputs) {
  const relativePath = 'data/research/inbox/m4-local-demography/' + input.batch + '/packet.json'
  const packet = read(relativePath)
  if (packet.task_id !== 'm4-local-demography' || packet.batch_id !== input.batch || packet.state !== 'ready') {
    throw new Error('Expected reviewed demographic evidence in ' + relativePath)
  }
  const source = packet.sources.find(item => item.id === input.sourceId)
  if (!source || new URL(source.url).protocol !== 'https:' || !source.publisher) {
    throw new Error('Expected a published source in ' + relativePath)
  }
  sources[input.sourceId] = {
    publisher: source.publisher,
    url: source.url,
    title: source.title,
    coverage: input.coverage,
    packet: relativePath,
  }

  const country = scenario.countries.find(item => item.id === input.government)
  if (!country) throw new Error('Regional rate country is absent from the scenario: ' + input.government)
  const expected = new Set(country.regions.map(region => region.id))
  const records = new Map()
  const measures = input.fromCounts ? [birthCount, deathCount, population] : [birthRate, deathRate]
  for (const record of packet.records) {
    if (!measures.includes(record.metric) || !record.period.start.startsWith(year + '-')) continue
    const asOf = record.metric === population
    const period = asOf
      ? { kind: 'as-of', start: year + '-07-01', end: year + '-07-01', precision: 'day' }
      : { kind: 'calendar-year', start: year + '-01-01', end: year + '-12-31', precision: 'year' }
    const unit = input.fromCounts ? 'people' :
      record.metric === birthRate ? 'births_per_1000_people' : 'deaths_per_1000_people'
    const id = record.subject.id
    if (record.subject.kind !== 'region' || !expected.has(id) || record.subject.mapping !== 'exact' ||
      record.status !== 'documented' || record.unit !== unit ||
      Object.entries(period).some(([key, value]) => record.period[key] !== value) ||
      !record.citations.some(citation => citation.source_id === input.sourceId) ||
      !Number.isFinite(record.value) || record.value < 0 ||
      (input.fromCounts && !Number.isInteger(record.value))) {
      throw new Error('Invalid regional rate evidence: ' + record.id)
    }
    const regionMeasures = records.get(id) ?? new Map()
    if (regionMeasures.has(record.metric)) throw new Error('Duplicate regional rate evidence: ' + record.id)
    regionMeasures.set(record.metric, record.value)
    records.set(id, regionMeasures)
  }

  if (input.fromCounts) {
    const totals = measures.map(metric =>
      [...records.values()].reduce((total, row) => total + row.get(metric), 0))
    if (totals[0] !== 90910 || totals[1] !== 109001 || totals[2] !== 10272503) {
      throw new Error('Czech regional counts must reconcile to the national row in the yearbook.')
    }
  }

  for (const region of country.regions) {
    const stats = records.get(region.id)
    if (!stats || stats.size !== measures.length || (input.fromCounts && stats.get(population) <= 0)) {
      throw new Error('Incomplete regional rate evidence for ' + region.id)
    }
    const births = input.fromCounts ? stats.get(birthCount) * 1000 / stats.get(population) : stats.get(birthRate)
    const deaths = input.fromCounts ? stats.get(deathCount) * 1000 / stats.get(population) : stats.get(deathRate)
    if (births > 1000 || deaths > 1000) throw new Error('Invalid annual rate for ' + region.id)
    regions.set(region.id, { name: region.name, source: input.sourceId, birthsPerThousand: births, deathsPerThousand: deaths })
  }
}

const catalog = { year, sources, regions: Object.fromEntries([...regions].sort(([first], [second]) => first.localeCompare(second, 'en'))) }
writeFileSync(new URL('../data/catalogs/regional-vital-rates-2000.json', import.meta.url), JSON.stringify(catalog, null, 2) + '\n')
