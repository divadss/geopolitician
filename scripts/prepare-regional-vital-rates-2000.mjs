import { readFileSync, writeFileSync } from 'node:fs'

const year = 2000
const residentBatch = 'usa-esp-fra-nld-resident-vital-statistics-2000'
const balanceBatch = 'ita-can-aus-regional-birth-and-death-rates-2000'
const vitalBatch = 'arg-bgr-col-isl-kor-ltu-regional-vital-statistics-2000'
const oldItalianProvinces = ['MI', 'RN', 'PU', 'AP', 'FG', 'BA', 'SS', 'NU', 'OR', 'CA']
const italianGroups = Array.from({ length: 20 }, (_, i) => 'IT-R' + String(i + 1).padStart(2, '0'))
const parisDepartments = ['FR101', 'FR105', 'FR106', 'FR107']
const frenchControls = ['FR1', 'FRB', 'FRC', 'FRD', 'FRE', 'FRF', 'FRG', 'FRH', 'FRI', 'FRJ', 'FRK', 'FRL', 'FRM', 'FRY2', 'FRY3', 'FRY4']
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
  {
    government: 'SVK',
    batch: 'svk-original-regional-and-district-vital-events-1999-2001',
    sourceId: 'uzis-sr-rocenka-2000',
    coverage: 'Yearbook table 1.2, live births and deaths divided by the population on 1 July 2000, by kraj.',
    fromCounts: true,
  },
  ...['AUT', 'CHE', 'FIN', 'ROU', 'SWE'].map(government => ({
    government,
    batch: 'eurostat-regional-birth-and-death-rates-2000',
    sourceId: 'eurostat-vital-2000',
    coverage: 'Published annual crude rates per 1,000 average residents, NUTS 2 for Austria and NUTS 3 elsewhere.',
    eventPrecision: ({ AUT: 100, CHE: 10 })[government] ?? 1,
  })),
  {
    government: 'USA', batch: residentBatch, sourceId: 'nchs-series',
    coverage: 'Final resident births and deaths in NVSR 50(5), table 10 and 50(15), table 33, divided by Census 2000 residents on April 1. Five territories are separate from the 50 states and DC.',
    fromCounts: true, exclude: ['UMI'], controls: ['USA-50-DC'],
  },
  {
    government: 'ESP', batch: residentBatch, sourceId: 'ine-idb',
    coverage: 'INE tables 1470 and 1482, annual crude rates per 1,000 average residents, 50 provinces and two autonomous cities.',
  },
  ...['NLD', 'FRA'].map(government => ({
    government, batch: residentBatch, sourceId: 'eurostat-regional-resident-rates',
    coverage: 'Published annual crude rates per 1,000 average residents, NUTS 2 for the European Netherlands and NUTS 3 for individually matched French departments.',
    eventPrecision: 100,
    controls: government === 'NLD' ? ['NL'] : frenchControls,
    exclude: government === 'NLD'
      ? ['ABW', 'CUW', 'SXM', 'NL-BQ1', 'NL-BQ2', 'NL-BQ3']
      : ['FR-93', 'FR-GP', 'FR-YT', 'BLM', 'MAF', 'CLP', 'PYF', 'ATF', 'NCL', 'SPM', 'WLF'],
  })),
  {
    government: 'ITA', batch: balanceBatch, sourceId: 'istat-movimento-2000',
    coverage: 'ISTAT tables 1.6 and 1.7, resident births and deaths divided by the recorded average of the opening and closing populations of each province.',
    fromCounts: true,
    controls: ['ITA', ...italianGroups.filter(id => id !== 'IT-R02')],
    checkOnly: oldItalianProvinces.map(id => 'IT-OLD-' + id),
    exclude: [...oldItalianProvinces, 'MB', 'FM', 'BT', 'OT', 'OG', 'CI', 'VS'].map(id => 'IT-' + id),
  },
  {
    government: 'CAN', batch: balanceBatch, sourceId: 'statcan-91-213',
    coverage: 'Statistics Canada tables 1.1, 6.1 and 6.2, calendar-year rates by residence checked against the July 1 population estimates.',
    publishedBalance: true,
  },
  {
    government: 'AUS', batch: balanceBatch, sourceId: 'abs-deaths',
    coverage: 'ABS BIRTHS_SUMMARY and DEATHS_SUMMARY. Rates by usual residence and year of registration, checked against estimated June 30 residents.',
    publishedBalance: true, controls: ['ABS-AUS'], checkOnly: ['ABS-NSW', 'ABS-TAS'],
    exclude: ['ATC', 'IOA', 'CSI', 'HMD', 'AUS-1932', 'AUS-2659', 'AUS+00?', 'AUS-2654', 'NFK', 'AU-TAS'],
  },
  {
    government: 'ARG', batch: vitalBatch, sourceId: 'deis-2000', publishedBalance: true,
    coverage: 'DEIS series 5 no. 44, table 1. Rates by residence with the INDEC population. Births registered in 2000 include births in 1999 and 2000.',
    unallocated: ['ARG-EX', 'ARG-UNK'],
  },
  {
    government: 'BGR', batch: vitalBatch, sourceId: 'nsi-866', publishedBalance: true,
    coverage: 'NSI INFOSTAT 107 and 83 per 1,000 average residents (362). District totals in 866 separate live births from stillbirths. Deaths in 1034 cover all ages.',
  },
  ...[
    { government: 'COL', checkOnly: ['CO76'], exclude: ['CO-VAC', 'COL+99?'], unallocated: ['COZZ', 'COL-DANE'] },
    { government: 'ISL', checkOnly: ['IS011'], exclude: ['IS-0', 'IS-1'] },
    { government: 'KOR', checkOnly: ['KR052', 'KR053'], exclude: ['KR-43', 'KR-44', 'KR-50'] },
    { government: 'LTU' },
  ].map(scope => ({
    ...scope, batch: vitalBatch, sourceId: 'oecd-demography-2000', publishedBalance: true,
    coverage: 'OECD Regional demography 2.4. Rates per 1,000 residents, TL2 for Colombia and TL3 for Iceland, Korea and Lithuania. Areas split in the atlas enter the national checks only.',
  })),
]
const birthCount = 'demography.births.live-count'
const totalBirths = 'demography.births.total-count'
const stillbirths = 'demography.births.still-count'
const deathCount = 'demography.deaths.count'
const population = 'demography.population.mid-year'
const census = 'demography.population.census'
const annualPopulation = 'demography.population.annual-average'
const referencePopulation = 'demography.population.reference'
const january = 'demography.population.january'
const birthRate = 'demography.births.crude-rate'
const deathRate = 'demography.deaths.crude-rate'

function sourceIds(input, id, metric) {
  if (input.sourceId === 'oecd-demography-2000') {
    if (id === 'COL-DANE') return ['dane-colombia']
    return [input.sourceId, metric === birthCount || metric === birthRate ? 'oecd-livebirths' : 'oecd-vitals']
  }
  if (input.government === 'BGR') {
    if (metric === annualPopulation) return ['nsi-362']
    if (metric === deathCount) return ['nsi-1034']
    if (metric === birthRate) return ['nsi-107']
    if (metric === deathRate) return ['nsi-83']
  }
  if (input.government === 'AUS') {
    if (metric === population || metric === birthCount) return ['abs-births', 'abs-deaths']
    return [metric === birthRate ? 'abs-births' : 'abs-deaths']
  }
  if (input.government === 'USA') {
    if (metric === census) return [['ASM', 'GUM', 'MNP', 'VIR'].includes(id) ? 'uscb-islands' : 'uscb-census']
    return metric === birthCount ? ['nchs-births'] : ['nchs-deaths', 'nchs-deaths-revised']
  }
  if (input.government === 'ESP') return ['ine-idb', metric === birthRate ? 'ine-1470' : 'ine-1482']
  return [input.sourceId]
}

function checkPublishedBalance(rows, national, input, controls, denominator) {
  const { government } = input
  const tolerance = input.sourceId === 'oecd-demography-2000' ? .0005 : .05
  for (const row of [...rows, national]) {
    if (row.get(denominator) <= 0 ||
        Math.abs(row.get(birthCount) * 1000 / row.get(denominator) - row.get(birthRate)) > tolerance ||
        Math.abs(row.get(deathCount) * 1000 / row.get(denominator) - row.get(deathRate)) > tolerance) {
      throw new Error('Published rates disagree with resident counts for ' + government)
    }
    if (government === 'BGR' && row.get(totalBirths) !== row.get(birthCount) + row.get(stillbirths)) {
      throw new Error('Inconsistent live births and stillbirths for Bulgaria')
    }
  }
  // Only Argentina's national table includes the separate foreign and
  // unknown residences. Colombia's OECD total excludes unallocated deaths.
  const residual = new Map()
  if (government === 'AUS') {
    // Other Territories are absent as a separate row in the ABS summaries.
    residual.set(denominator, 2618).set(birthCount, 41).set(deathCount, 8)
  } else if (government === 'ARG') {
    for (const metric of [birthCount, deathCount]) {
      residual.set(metric, controls.get('ARG-EX')?.get(metric) + controls.get('ARG-UNK')?.get(metric))
    }
  } else if (government === 'COL' &&
      national.get(deathCount) + controls.get('COZZ')?.get(deathCount) !== controls.get('COL-DANE')?.get(deathCount)) {
    throw new Error('Colombian deaths disagree with DANE')
  }
  const counts = [denominator, birthCount, deathCount]
  if (government === 'BGR') counts.push(totalBirths, stillbirths)
  for (const metric of counts) {
    if (rows.reduce((total, row) => total + row.get(metric), 0) + (residual.get(metric) ?? 0) !== national.get(metric)) {
      throw new Error('Regional balance disagrees with national total for ' + government)
    }
  }
}

function checkItalianTotals(rows, control, label) {
  // ISTAT publishes the mean of the January 1 and December 31 populations rounded to whole people.
  for (const metric of [annualPopulation, birthCount, deathCount]) {
    const sum = rows.reduce((total, row) => total + row.get(metric), 0)
    const tolerance = metric === annualPopulation ? (rows.length + 1) / 2 : 0
    if (!rows.length || Math.abs(sum - control.get(metric)) > tolerance) {
      throw new Error('Italian provincial totals disagree for ' + label)
    }
  }
}

function checkEurostat(rows, control, label, precision) {
  // Use January populations only as cross-check weights. The published rates
  // use the mean population over the year, including where counts are rounded.
  const tolerance = precision === 1 ? 0 : rows.length * precision / 2
  const sum = metric => rows.reduce((total, row) => total + row.get(metric), 0)
  if (!rows.length || sum(january) !== control.get(january) || rows.some(row => row.get(january) <= 0) ||
      [birthCount, deathCount].some(m => Math.abs(sum(m) - control.get(m)) > tolerance)) {
    throw new Error('Regional totals disagree for ' + label)
  }
  for (const metric of [birthRate, deathRate]) {
    const mean = rows.reduce((total, row) => total + row.get(metric) * row.get(january), 0) / control.get(january)
    if (Math.abs(mean - control.get(metric)) > .1) throw new Error('Inconsistent ' + metric + ' for ' + label)
  }
}

const read = path => JSON.parse(readFileSync(new URL('../' + path, import.meta.url), 'utf8'))
const scenario = read('data/scenarios/00-world.json')
if (scenario.start !== year + '-01-01') throw new Error('Regional vital rates must use the World 2000 opening year.')

const regions = new Map()
const sources = {}
const packets = new Map()
for (const input of inputs) {
  const relativePath = 'data/research/inbox/m4-local-demography/' + input.batch + '/packet.json'
  if (!packets.has(input.batch)) packets.set(input.batch, read(relativePath))
  const packet = packets.get(input.batch)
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
  const selected = country.regions.filter(region => !input.exclude?.includes(region.id))
  if (selected.length + (input.exclude?.length ?? 0) !== country.regions.length) {
    throw new Error('Regional boundaries changed for ' + input.government)
  }
  const expected = new Set(selected.map(region => region.id))
  const records = new Map()
  const italian = input.government === 'ITA'
  const shared = [residentBatch, balanceBatch, vitalBatch].includes(input.batch)
  const bulgarian = input.government === 'BGR'
  const denominator = italian || bulgarian ? annualPopulation : input.government === 'USA' ? census :
    input.batch === vitalBatch ? referencePopulation : population
  const measures = input.fromCounts ? [birthCount, deathCount, denominator] : [birthRate, deathRate]
  const slovak = input.government === 'SVK'
  const french = input.government === 'FRA'
  // The simplified FR-93 polygon covers Paris and three adjacent departments.
  // Keep all four rows for the Île-de-France check only.
  const checkOnly = french ? parisDepartments : input.checkOnly ?? []
  for (const id of checkOnly) expected.add(id)
  if (input.eventPrecision) measures.push(january, birthCount, deathCount)
  if (input.publishedBalance) measures.push(denominator, birthCount, deathCount)
  if (bulgarian) measures.push(totalBirths, stillbirths)
  const controls = new Map()
  const groupOf = new Map()
  for (const record of packet.records) {
    if (shared && !record.record_set.startsWith(input.government.toLowerCase() + '-')) continue
    const metric = slovak && record.metric === 'demography.population.midyear' ? population : record.metric
    if (!measures.includes(metric) || !record.period.start.startsWith(year + '-')) continue
    const id = record.subject.id
    const unallocated = input.unallocated?.includes(id)
    const control = unallocated || (input.controls ? input.controls.includes(id) : id === input.government)
    // The Slovak yearbook also includes districts. Keep only the eight kraje
    // and their national control. Eurostat's packet contains several countries.
    if ((slovak || (input.eventPrecision && !shared)) && !control && !expected.has(id)) continue
    const midyear = input.government === 'AUS' ? '2000-06-30' : '2000-07-01'
    const date = metric === population ? midyear : metric === january ? '2000-01-01' : metric === census ? '2000-04-01' : null
    const period = date
      ? { kind: 'as-of', start: date, end: date, precision: 'day' }
      : { kind: 'calendar-year', start: year + '-01-01', end: year + '-12-31', precision: 'year' }
    const unit = metric === birthRate ? 'births_per_1000_people' : metric === deathRate ? 'deaths_per_1000_people' :
      date || metric === denominator || input.government === 'CZE' ? 'people' : metric === totalBirths ? 'births' :
      metric === stillbirths ? 'stillbirths' : metric === birthCount ? 'live births' : 'deaths'
    const kind = id === input.government ? 'government' : control || checkOnly.includes(id) ? 'other' : 'region'
    const status = input.publishedBalance && (metric === population || (input.government === 'ARG' && metric === denominator))
      ? 'published-estimate' : 'documented'
    if (record.subject.kind !== kind || (!control && !expected.has(id)) ||
      (unallocated && metric !== deathCount && !(input.government === 'ARG' && metric === birthCount)) ||
      record.subject.mapping !== 'exact' ||
      record.status !== status || record.unit !== unit ||
      Object.entries(period).some(([key, value]) => record.period[key] !== value) ||
      !sourceIds(input, id, metric).every(sourceId => packet.sources.some(s => s.id === sourceId) &&
        record.citations.some(citation => citation.source_id === sourceId)) ||
      !Number.isFinite(record.value) || record.value < 0 ||
      (metric !== birthRate && metric !== deathRate && !Number.isInteger(record.value))) {
      throw new Error('Invalid regional rate evidence: ' + record.id)
    }
    if (french) {
      const group = frenchControls.find(code => record.record_set === 'fra-' + code.toLowerCase() + '-2000')
      if (!group || (control && group !== id) || (groupOf.has(id) && groupOf.get(id) !== group) ||
          !record.citations.some(c => c.locator.includes('geo=' + group))) throw new Error('Invalid French group for ' + id)
      groupOf.set(id, group)
    }
    if (italian && id !== 'ITA') {
      const group = italianGroups.find(code => record.record_set === 'ita-' + code.slice(3).toLowerCase() + '-2000')
      if (!group || (control && group !== id) || (groupOf.has(id) && groupOf.get(id) !== group)) {
        throw new Error('Invalid Italian group for ' + id)
      }
      groupOf.set(id, group)
    }
    const table = control ? controls : records
    const regionMeasures = table.get(id) ?? new Map()
    if (regionMeasures.has(metric)) throw new Error('Duplicate regional rate evidence: ' + record.id)
    regionMeasures.set(metric, record.value)
    table.set(id, regionMeasures)
  }

  // The US resident total excludes Puerto Rico and the Island Areas.
  const rows = [...records].filter(([id]) => input.government !== 'USA' || id.startsWith('US-')).map(([, row]) => row)
  const national = controls.get(input.controls?.[0] ?? input.government)
  if (records.size !== expected.size || rows.some(row => row.size !== measures.length) ||
      ((slovak || input.eventPrecision || shared) &&
        (input.controls ?? [input.government]).some(id => controls.get(id)?.size !== measures.length))) {
    throw new Error('Incomplete vital statistics for ' + input.government)
  }
  const sum = metric => rows.reduce((total, row) => total + row.get(metric), 0)
  if (italian) {
    // Valle d'Aosta is both region and province. Its table row appears once.
    const totals = italianGroups.map(group => {
      const members = [...records].filter(([id]) => groupOf.get(id) === group).map(([, row]) => row)
      const control = group === 'IT-R02' ? records.get('IT-AO') : controls.get(group)
      checkItalianTotals(members, control, group)
      return control
    })
    checkItalianTotals(totals, national, 'ITA')
  } else if (input.publishedBalance) {
    checkPublishedBalance(rows, national, input, controls, denominator)
  } else if (input.fromCounts) {
    const control = input.government === 'CZE' ? [90910, 109001, 10272503] : measures.map(metric => national.get(metric))
    if (measures.some((metric, i) => sum(metric) !== control[i])) {
      throw new Error('Regional events must reconcile to the national row for ' + input.government)
    }
  }
  if (slovak) {
    const check = read('data/research/inbox/m4-local-demography/svk-regional-vital-events-and-age-profiles-1999-2001/packet.json')
    for (const [id, stats] of records) {
      for (const metric of [birthCount, deathCount]) {
        const row = check.records.find(r => r.subject.id === id && r.metric === metric && r.period.start === '2000-01-01')
        if (row?.value !== stats.get(metric)) throw new Error('Slovak and Eurostat counts disagree for ' + id)
      }
    }
  }
  if (french) {
    for (const [group, control] of controls) {
      const members = [...records].filter(([id]) => groupOf.get(id) === group).map(([, row]) => row)
      checkEurostat(members, control, group, input.eventPrecision)
    }
  } else if (input.eventPrecision) {
    checkEurostat(rows, national, input.government, input.eventPrecision)
  } else if (input.government === 'ESP') {
    // INE publishes the crude rates directly. Opening residents provide an
    // approximate independent weight for the national comparison.
    const residents = selected.reduce((total, region) => total + region.population, 0)
    for (const metric of [birthRate, deathRate]) {
      const mean = selected.reduce((total, r) => total + r.population * records.get(r.id).get(metric), 0) / residents
      if (Math.abs(mean - national.get(metric)) > .1) throw new Error('Inconsistent ' + metric + ' for ' + input.government)
    }
  }

  for (const region of selected) {
    const stats = records.get(region.id)
    if (!stats || stats.size !== measures.length || (input.fromCounts && stats.get(denominator) <= 0)) {
      throw new Error('Incomplete regional rate evidence for ' + region.id)
    }
    const births = input.fromCounts ? stats.get(birthCount) * 1000 / stats.get(denominator) : stats.get(birthRate)
    const deaths = input.fromCounts ? stats.get(deathCount) * 1000 / stats.get(denominator) : stats.get(deathRate)
    if (births > 1000 || deaths > 1000) throw new Error('Invalid annual rate for ' + region.id)
    regions.set(region.id, { name: region.name, source: input.sourceId, birthsPerThousand: births, deathsPerThousand: deaths })
  }
}

const catalog = { year, sources, regions: Object.fromEntries([...regions].sort(([first], [second]) => first.localeCompare(second, 'en'))) }
writeFileSync(new URL('../data/catalogs/regional-vital-rates-2000.json', import.meta.url), JSON.stringify(catalog, null, 2) + '\n')
