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

const json = async name => JSON.parse(await readFile(new URL('../' + name, import.meta.url), 'utf8'))
const [{ features }, { sites }, { countries }] = await Promise.all([
  json('web/public/maps/regions.geojson'), json('data/catalogs/transport-2000.json'), json('data/scenarios/00-world.json'),
])
const regionIds = new Set(countries.flatMap(country => country.regions.map(region => region.id)))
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

const ids = [...new Set([...workplaceJobs.keys(), ...beds.keys(), ...terminals.keys()])]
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
    ...terminals.get(regionId),
  }
})
if (regions.some(region => Object.values(region).some(value => typeof value === 'number' && !Number.isFinite(value))))
  throw new Error('Incomplete period observations for work and services')
await writeFile(new URL('../data/catalogs/work-services-2000.json', import.meta.url),
  '[\n  ' + regions.map(region => JSON.stringify(region)).join(',\n  ') + '\n]\n')
