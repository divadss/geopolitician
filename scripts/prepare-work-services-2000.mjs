import { readFile, writeFile } from 'node:fs/promises'
import { ringContains } from './atlas-topology.mjs'

const directory = new URL('../data/research/inbox/m1-work-services/', import.meta.url)
const read = async batch => JSON.parse(await readFile(new URL(`${batch}/packet.json`, directory), 'utf8')).records
const [work, wages, schools, hospitals] = await Promise.all([
  read('cze-regional-workplace-hours-and-employment-1999-2001'),
  read('cze-regional-employment-wages-and-services-1999-2001'),
  read('cze-1999-school-network-and-moravskoslezsky-observations'),
  read('central-europe-and-norway-hospital-capacity-staff-and-use-1999-2001'),
])

function values(records, metric, year) {
  return new Map(records.filter(record => record.metric === metric &&
    (year === undefined || record.period.start.startsWith(year)) && Number.isFinite(record.value))
    .map(record => [record.subject.id, record.value]))
}

const workplaceJobs = values(work, 'labour.regional-accounts.employment.total', '1999')
const industryJobs = values(work, 'labour.regional-accounts.employment.industry', '1999')
const constructionJobs = values(work, 'labour.regional-accounts.employment.construction', '1999')
const hours = values(work, 'labour.regional-accounts.hours-worked.total', '1999')
const wages2001 = values(wages, 'labour.wages.gross-monthly-average', '2001')
const enrolment = values(schools, 'education.basic.enrolment')
const classes = values(schools, 'education.basic.classes')
const teachers = values(schools, 'education.basic.teachers')
const beds = values(hospitals, 'health.hospital.beds.curative-care', '1999')

const slovakSchools = await read('svk-regional-school-census-backcast-and-education-spending-2000-2003')
const slovakIntake = values(slovakSchools, 'education.basic.annual-intake-planning', '2000')
const schoolCapacity = new Map()
for (const [region, entrants] of slovakIntake) {
  if (!region.startsWith('SK-')) continue
  const annual = metric => values(slovakSchools, 'education.basic.' + metric, '2000').get(region)
  // Follow the Bratislava pilot. Reserve the first grade's share of the
  // school network, including its staff and its concurrent places.
  const share = entrants / annual('enrolment')
  if (!(share > 0 && share <= 1)) throw new Error('Invalid Slovak school intake in ' + region)
  schoolCapacity.set(region, {
    annualSchoolEntrants: entrants,
    annualSchoolPlaces: Math.round(share * annual('concurrent-seats-planning')),
    intakeTeachers: Math.round(share * annual('teachers')),
  })
}
const czechCare = await read('cze-regional-hospital-referrals-and-service-capacity-1999-2001')
const demand = values(czechCare, 'health.hospital.registry.admissions-by-residence.total', '2000')
const funded = values(czechCare, 'health.hospital.registry.admissions-by-provider.total', '2000')
const stay = values(czechCare, 'health.hospital.provider-return.mean-stay', '2000')
const doctors = values(czechCare, 'health.hospital.network.physicians', '2000')
const bedDays = values(czechCare, 'health.hospital.network.bed-days-monthly-nominal', '2000')
const hospitalCapacity = new Map()
for (const [region, admissions] of demand) {
  if (!region.startsWith('CZ-')) continue
  const fundedUnits = Math.round(funded.get(region) / 12)
  const staffFte = doctors.get(region)
  // Admissions by residence describe demand. Cases by provider describe
  // the funded caseload, including care delivered to non-residents.
  hospitalCapacity.set(region, {
    demand: Math.round(admissions / 12),
    fundedUnits,
    physicalUnits: Math.round(bedDays.get(region) / stay.get(region)),
    staffFte,
    unitsPerFte: Math.ceil(fundedUnits / staffFte),
    publicBudgetShare: .12,
  })
}
const insured = values(await read('svk-inpatient-use-insurer-payments-and-pharmacy-2000'),
  'health.inpatient.insured-hospitalizations', '2000')
const slovakCare = await read('svk-original-health-capacity-workforce-and-inpatient-activity-1999-2001')
const posts = values(slovakCare, 'health.inpatient.institutional-care.physician-posts', '2000')
const stock = values(slovakCare, 'health.inpatient.institutional-care.bed-inventory', '2000')
if (schoolCapacity.size !== 8 || hospitalCapacity.size !== 14) throw new Error('Missing local service observations')
for (const rows of [insured, posts, stock]) {
  const sum = [...schoolCapacity.keys()].reduce((v, id) => v + rows.get(id), 0)
  if (!Number.isFinite(sum) || Math.abs(sum - rows.get('SVK')) > .05) throw new Error('Invalid Slovak service totals')
}

const json = async name => JSON.parse(await readFile(new URL('../' + name, import.meta.url), 'utf8'))
const [{ features }, { sites }, { countries, publicServices }] = await Promise.all([
  json('web/public/maps/regions.geojson'), json('data/catalogs/transport-2000.json'), json('data/scenarios/00-world.json'),
])
const regionIds = new Set(countries.flatMap(country => country.regions.map(region => region.id)))
// The backcast covers the whole basic school network. Keep the directly
// observed primary-school total and use the backcast only for relative shares.
const primary = await read('world-primary-teachers-and-age-cohorts-1999-2000')
const slovakAnnual = name => values(primary, 'education.primary.' + name, '2000').get('SVK')
const national = slovakAnnual('teachers') / slovakAnnual('duration')
const pilots = new Map(publicServices.regions.map(row => [row.regionId, row]))
const fixed = [...schoolCapacity.keys()].filter(id => pilots.get(id)?.education)
const others = [...schoolCapacity.keys()].filter(id => !pilots.get(id)?.education)
const available = national - fixed.reduce((sum, id) => sum + pilots.get(id).education.staffFte, 0)
const shares = others.reduce((sum, id) => sum + schoolCapacity.get(id).intakeTeachers, 0)
if (!(available > 0 && shares > 0)) throw new Error('Invalid primary school staffing')
for (const id of others) schoolCapacity.get(id).intakeTeachers *= available / shares
const polygons = features.filter(feature => regionIds.has(feature.properties.id)).flatMap(({ properties, geometry }) =>
  (geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates).map(rings => ({
    id: properties.id, rings,
    bounds: rings[0].reduce(([west, south, east, north], [x, y]) =>
      [Math.min(west, x), Math.min(south, y), Math.max(east, x), Math.max(north, y)], [180, 90, -180, -90]),
  })))
const terminals = new Map()
function locate(x, y) {
  return polygons.find(({ bounds: [west, south, east, north], rings }) =>
    x >= west && x <= east && y >= south && y <= north && ringContains(rings[0], x, y) &&
    !rings.slice(1).some(ring => ringContains(ring, x, y)))?.id
}
for (const site of sites) {
  const passengers = site.traffic?.passengers ?? 2 * (site.traffic?.passengerBoardings ?? 0)
  const tonnes = site.cargoThroughput?.cargoTonnes ?? 0
  if (!passengers && !tonnes) continue
  const { longitude: x, latitude: y } = site
  const nearby = new Set([[x - 0.06, y], [x + 0.06, y], [x, y - 0.06], [x, y + 0.06]]
    .map(([longitude, latitude]) => locate(longitude, latitude)).filter(Boolean))
  const id = locate(x, y) ?? (nearby.size === 1 ? [...nearby][0] : undefined)
  if (!id) continue
  const row = terminals.get(id) ?? { airportPassengers: 0, portCargoTonnes: 0 }
  row.airportPassengers += passengers
  row.portCargoTonnes += tonnes
  terminals.set(id, row)
}

const ids = [...new Set([...workplaceJobs.keys(), ...beds.keys(), ...terminals.keys(), ...schoolCapacity.keys()])]
const regions = ids.filter(id => id !== 'CZE' && (id.includes('-') || terminals.has(id))).sort().map(regionId => {
  const jobs = workplaceJobs.get(regionId)
  return {
    regionId,
    ...(jobs ? {
      industrialJobShare: (industryJobs.get(regionId) + constructionJobs.get(regionId)) / jobs,
      monthlyHoursPerJob: hours.get(regionId) * 1000 / jobs / 12,
      monthlyWageIndex: wages2001.get(regionId) / wages2001.get('CZE'),
      annualSchoolEntrants: Math.round(enrolment.get(regionId) / 9),
      annualSchoolPlaces: Math.round(classes.get(regionId) * 25 / 9),
      intakeTeachers: teachers.get(regionId) / 9,
    } : {}),
    ...(beds.has(regionId) ? { curativeBeds: beds.get(regionId) } : {}),
    ...(hospitalCapacity.has(regionId) && !pilots.get(regionId)?.healthcare ? { healthcare: hospitalCapacity.get(regionId) } : {}),
    ...(schoolCapacity.has(regionId) ? {
      ...(!pilots.get(regionId)?.education ? schoolCapacity.get(regionId) : {}),
      insuredAdmissions: insured.get(regionId),
      institutionalBeds: stock.get(regionId),
      inpatientPhysicians: posts.get(regionId),
    } : {}),
    ...terminals.get(regionId),
  }
})
if (regions.some(region => [...Object.values(region), ...Object.values(region.healthcare ?? {})]
  .some(value => value === undefined || typeof value === 'number' && !Number.isFinite(value))))
  throw new Error('Incomplete period observations for work and services')
await writeFile(new URL('../data/catalogs/work-services-2000.json', import.meta.url),
  '[\n  ' + regions.map(region => JSON.stringify(region)).join(',\n  ') + '\n]\n')
