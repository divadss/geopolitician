import { readFileSync, writeFileSync } from 'node:fs'

const output = process.argv[2] ?? 'data/catalogs/opening-calibration-2000.json'
const text = readFileSync(output, 'utf8')
const opening = JSON.parse(text)
const before = JSON.stringify(opening.countries, null, 2).replaceAll('\n', '\n  ')
function load(task, batch) {
  const packet = JSON.parse(readFileSync('data/research/inbox/' + task + '/' + batch + '/packet.json', 'utf8'))
  const sources = new Set(packet.sources.map(s => s.id))
  if (packet.task_id !== task || packet.batch_id !== batch || packet.state !== 'ready' ||
      !packet.records.length || new Set(packet.records.map(r => r.id)).size !== packet.records.length ||
      packet.records.some(r => !r.citations.length || !r.citations.every(c => sources.has(c.source_id))))
    throw new Error('Invalid opening source ' + batch)
  return packet
}
const eurostat = load('m4-defense-finance', 'eurostat-defense-costs-europe-1999')
const slovakia = load('m4-defense-finance', 'svk-original-approved-defence-chapter-and-capital-1999-2003')
const accounts = new Map()

function add(rows, metrics, sourceId, year) {
  const values = metrics.map(metric => {
    const matches = rows.filter(row => row.metric === metric)
    if (matches.length !== 1) throw new Error('Missing or duplicate expenditure ' + metric)
    return matches[0]
  })
  if (values.some(row => !row || row.status !== 'documented' || !Number.isFinite(row.value) ||
      row.value < 0 || row.unit !== values[0].unit || row.subject.id !== values[0].subject.id ||
      row.period.start !== year + '-01-01' || row.period.end !== year + '-12-31' ||
      !row.citations.some(c => c.source_id === sourceId)))
    throw new Error('Incompatible budget records for ' + rows[0]?.record_set)
  const id = values[0].subject.id
  const [total, compensation, investment] = values.map(row => row.value)
  if (total <= 0 || compensation + investment > total || !opening.countries[id] || accounts.has(id))
    throw new Error('Invalid or duplicate defense expenditure for ' + id)
  if (opening.countries[id].defense?.noStandingForce) return
  accounts.set(id, { year, total, compensation, investment, source: sourceId })
}

for (const rows of Map.groupBy(eurostat.records, row => row.record_set).values()) {
  add(rows, ['total', 'compensation', 'fixed-investment'].map(key => 'defense.cofog.expenditure.' + key),
    'estat-gf02-1999', 1999)
}
add(slovakia.records.filter(row => row.record_set === 'svk-approved-defense-chapter-2000'),
  ['approved', 'approved-payroll', 'approved-capital'].map(key => 'defense.budget.' + key), 'svk-budget-act-2000', 2000)

// Only fields owned by these batches are rebuilt. Keep all other calibration sources and observations.
for (const country of Object.values(opening.countries)) {
  for (const key of ['defenseCosts', 'bankCapitalShare', 'nonperformingShare', 'primarySchool',
    'pupilsPerTeacher', 'curativeBeds', 'averageHospitalStay', 'annualDischarges', 'researchOutputShare'])
    delete country[key]
}
for (const [id, costs] of accounts) opening.countries[id].defenseCosts = costs

const units = new Map([
  ['education.primary.pupils-per-teacher', 'pupils_per_teacher'],
  ['education.primary.teachers', 'people'],
  ['education.primary.duration', 'years'],
  ['education.primary.pupils', 'people'],
  ['education.primary.gross-enrolment', 'percent'],
  ['health.hospital.beds.curative-care', 'beds'],
  ['health.hospital.curative.length-of-stay', 'days'],
  ['health.hospital.curative.discharges', 'episodes'],
  ['health.hospital.curative.bed-days', 'bed_days'],
  ['banking.nonperforming-loans-to-gross-loans', 'percent'],
  ['banking.capital-and-reserves-to-total-assets', 'percent'],
  ['research.gross-domestic-expenditure.share-gdp', 'percent_of_gdp'],
])

function apply(task, batch, populate) {
  const packet = load(task, batch)
  const byCountry = Map.groupBy(packet.records, r => r.subject.id)
  for (const [id, records] of byCountry) {
    const values = {}
    const year = Number(records[0].period.start.slice(0, 4))
    for (const r of records) {
      if (!opening.countries[id] || r.subject.mapping !== 'exact' || r.subject.kind !== 'government' ||
          !['documented', 'published-estimate'].includes(r.status) || !Number.isFinite(r.value) ||
          r.value < 0 || Object.hasOwn(values, r.metric) || units.get(r.metric) !== r.unit ||
          r.period.kind !== 'calendar-year' || ![1999, 2000].includes(year) ||
          r.period.start !== year + '-01-01' || r.period.end !== year + '-12-31')
        throw new Error('Invalid or conflicting observation ' + r.id)
      values[r.metric] = r.value
    }
    populate(opening.countries[id], values, id, year)
  }
  console.log(batch, byCountry.size)
}

const banks = new Set(JSON.parse(readFileSync('data/catalogs/banking-2000.json', 'utf8')).map(row => row.countryId))
apply('m5-finance-events', 'world-gfdd-bank-capital-and-nonperforming-loans-1999', (country, v, id, year) => {
  if (year !== 1999) throw new Error('Unexpected bank observation date for ' + id)
  if (banks.has(id)) return
  const capital = v['banking.capital-and-reserves-to-total-assets']
  const impaired = v['banking.nonperforming-loans-to-gross-loans']
  // The source is reported to one decimal percentage point, with binary export noise.
  if (capital != null) country.bankCapitalShare = Math.round(capital * 10) / 1000
  if (impaired != null) country.nonperformingShare = Math.round(impaired * 10) / 1000
})
apply('m5-real-economy', 'world-research-and-development-gdp-shares-1999-2000', (country, v) => {
  country.researchOutputShare = Number((v['research.gross-domestic-expenditure.share-gdp'] / 100).toPrecision(9))
})
apply('m1-work-services', 'world-primary-teachers-and-age-cohorts-1999-2000', (country, v, id, year) => {
  const ratio = v['education.primary.pupils-per-teacher']
  if (ratio != null) country.pupilsPerTeacher = Math.round(ratio)
  const duration = v['education.primary.duration']
  const teachers = v['education.primary.teachers']
  const enrolled = v['education.primary.pupils']
  const grossPercent = v['education.primary.gross-enrolment']
  if (!duration || (enrolled == null) !== (grossPercent == null) || (!teachers && !enrolled))
    throw new Error('Incomplete school series for ' + id)
  country.primarySchool = { year, duration, teachers, enrolled, grossPercent }
})
apply('m1-work-services', 'europe-curative-beds-discharges-and-stays-2000', (country, v) => {
  country.curativeBeds = v['health.hospital.beds.curative-care']
  country.averageHospitalStay = v['health.hospital.curative.length-of-stay']
  country.annualDischarges = v['health.hospital.curative.discharges']
})

for (const [id, country] of Object.entries(opening.countries)) {
  for (const field of ['pupilsPerTeacher', 'bankCapitalShare', 'nonperformingShare', 'researchOutputShare']) {
    if (country[field] != null && !Number.isFinite(country[field])) throw new Error('Invalid ' + field + ' for ' + id)
  }
}
const after = JSON.stringify(opening.countries, null, 2).replaceAll('\n', '\n  ')
// The large geophysical arrays following the countries have their own compact format.
const normalized = text.replaceAll('\r\n', '\n')
if (!normalized.includes(before)) throw new Error('Unexpected country catalog formatting')
writeFileSync(output, normalized.replace(before, () => after))
console.log('National defense cost structures:', accounts.size)
