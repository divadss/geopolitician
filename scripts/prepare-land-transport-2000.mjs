import assert from 'node:assert/strict'
import { readFileSync, writeFileSync } from 'node:fs'

const json = path => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''))
const batch = 'europe-regional-motorisation-and-land-networks-1999'
const data = json(`data/research/inbox/m3-transport/${batch}/packet.json`)
const world = json('data/scenarios/00-world.json')
const owners = new Map(world.countries.flatMap(c => c.regions.map(r => [r.id, c.id])))
assert.equal(data.state, 'ready')
assert.equal(data.batch_id, batch)

// The regions in each row jointly match the Eurostat area. FR-93 includes Paris and
// the inner departments in the game. Neither Dutch nor Danish overseas regions inherit
// a mainland rate. A group is calibrated once, irrespective of how many regions it spans.
const groups = {
  CZ01: '10', CZ02: '20', CZ03: '31 32', CZ04: '41 42', CZ05: '51 52 53', CZ06: '63 64', CZ07: '71 72', CZ08: '80',
  SK01: 'BL', SK02: 'TA TC NI', SK03: 'ZI BC', SK04: 'PV KI',
  PL21: 'MA', PL22: 'SL', PL41: 'WP', PL42: 'ZP', PL43: 'LB', PL51: 'DS', PL52: 'OP', PL61: 'KP',
  PL62: 'WN', PL63: 'PM', PL71: 'LD', PL72: 'SK', PL81: 'LU', PL82: 'PK', PL84: 'PD', PL9: 'MZ',
  DE1: 'BW', DE2: 'BY', DE3: 'BE', DE4: 'BB', DE5: 'HB', DE6: 'HH', DE7: 'HE', DE8: 'MV', DE9: 'NI',
  DEA: 'NW', DEB: 'RP', DEC: 'SL', DED: 'SN', DEE: 'ST', DEF: 'SH', DEG: 'TH',
  BE10: 'BRU', BE21: 'VAN', BE22: 'VLI', BE23: 'VOV', BE24: 'VBR', BE25: 'VWV',
  BE31: 'WBR', BE32: 'WHT', BE33: 'WLG', BE34: 'WLX', BE35: 'WNA',
  AT11: '1', AT12: '3', AT13: '9', AT21: '2', AT22: '6', AT31: '4', AT32: '5', AT33: '7', AT34: '8',
  NL11: 'GR', NL12: 'FR', NL13: 'DR', NL21: 'OV', NL22: 'GE', NL23: 'FL', NL31: 'UT', NL32: 'NH',
  NL33: 'ZH', NL34: 'ZE', NL41: 'NB', NL42: 'LI',
  CH01: 'VD VS GE', CH02: 'BE FR SO NE JU', CH03: 'BS BL AG', CH04: 'ZH', CH05: 'GL SH AR AI SG GR TG',
  CH06: 'LU UR SZ OW NW ZG', CH07: 'TI',
  UKI: 'LONDON', UKD1: 'CMA', UKE1: 'ERY KHL NLN NEL',
  EL30: 'A1', EL41: 'K', EL42: 'L', EL43: 'M', EL51: 'A', EL52: 'B 69', EL53: 'C', EL54: 'D',
  EL61: 'E', EL62: 'F', EL63: 'G', EL64: 'H', EL65: 'J',
  HU1: 'BU PE ED', HU21: 'FE DU SF KE TB VE VM', HU22: 'GS GY SN VA SH ZA NK ZE', HU23: 'BA PS SO KV TO SS',
  HU31: 'BZ MI HE EG NO ST', HU32: 'HB DE JN SK SZ NY', HU33: 'BK KM BE BC CS HV SD',
  ES11: 'C LU OR PO', ES12: 'O', ES13: 'S', ES21: 'VI BI SS', ES22: 'NA', ES23: 'LO', ES24: 'HU TE Z',
  ES30: 'M', ES41: 'AV BU LE P SA SG SO VA ZA', ES42: 'AB CR CU GU TO', ES43: 'BA CC', ES51: 'B GI L T',
  ES52: 'A CS V', ES53: 'PM', ES61: 'AL CA CO GR H J MA SE', ES62: 'MU', ES63: 'CE', ES64: 'ML', ES70: 'GC TF',
  ITC1: 'TO VC NO CN AT AL BI VB', ITC2: 'AO', ITC3: 'IM SV GE SP', ITC4: 'VA CO SO MI BG BS PV CR MN LC LO MB',
  ITH1: 'BZ', ITH2: 'TN', ITH3: 'VR VI BL TV VE PD RO', ITH4: 'UD GO TS PN', ITH5: 'PC PR RE MO BO FE RA FC RN',
  ITI1: 'MS LU PT FI LI PI AR SI GR PO', ITI2: 'PG TR', ITI3: 'PU AN MC AP FM', ITI4: 'VT RI RM LT FR',
  ITF1: 'AQ TE PE CH', ITF2: 'CB IS', ITF3: 'CE BN NA AV SA', ITF4: 'FG BA TA BR LE BT', ITF5: 'PZ MT',
  ITF6: 'CS CZ RC KR VV', ITG1: 'TP PA ME AG CL EN CT RG SR', ITG2: 'SS NU CA OR OT OG VS CI',
  FR10: '77 78 91 93 95', FRB0: '18 28 36 37 41 45', FRC1: '21 58 71 89', FRC2: '25 39 70 90',
  FRD1: '14 50 61', FRD2: '27 76', FRE1: '59 62', FRE2: '02 60 80', FRF1: '67 68', FRF2: '08 10 51 52',
  FRF3: '54 55 57 88', FRG0: '44 49 53 72 85', FRH0: '22 29 35 56', FRI1: '24 33 40 47 64',
  FRI2: '19 23 87', FRI3: '16 17 79 86', FRJ1: '11 30 34 48 66', FRJ2: '09 12 31 32 46 65 81 82',
  FRK1: '03 15 43 63', FRK2: '01 07 26 38 42 69 73 74', FRL0: '04 05 06 13 83 84', FRM0: '2A 2B',
  FRY2: 'MQ', FRY3: 'GF', FRY4: 'RE',
  FI19: '08 03 12 11 17', FI1B: '18', FI1C: '19 06 16 09 02', FI1D: '04 15 13 07 14 05 10', FI20: 'ALD',
  SE11: 'AB', SE12: 'C D E T U', SE21: 'F G H I', SE22: 'K M', SE23: 'N O', SE31: 'S W X',
  SE32: 'Y Z', SE33: 'BD AC',
  TR10: '34', TR21: '59 22 39', TR22: '10 17', TR31: '35', TR32: '09 20 48', TR33: '45 03 43 64',
  TR41: '16 26 11', TR42: '41 54 81 14 77', TR51: '06', TR52: '42 70', TR61: '07 32 15', TR62: '01 33',
  TR63: '31 46 80', TR71: '71 68 51 50 40', TR72: '38 58 66', TR81: '67 78 74', TR82: '37 18 57',
  TR83: '55 60 19 05', TR90: '61 52 28 53 08 29', TRA1: '25 24 69', TRA2: '04 36 76 75',
  TRB1: '44 23 12 62', TRB2: '65 49 13 30', TRC1: '27 02 79', TRC2: '63 21', TRC3: '47 72 73 56',
  PT20: '20', PT30: '30'
}
const national = {
  BG: 'BGR', DK: 'DNK', EE: 'EST', HR: 'HRV', IE: 'IRL', IS: 'ISL', LI: 'LIE', LT: 'LTU',
  LU: 'LUX', LV: 'LVA', MT: 'MLT', NO: 'NOR', RO: 'ROU', SI: 'SVN'
}
function regionIds(geo) {
  const prefix = ({ EL: 'GR', UK: 'GB' })[geo.slice(0, 2)] ?? geo.slice(0, 2)
  if (groups[geo]) return groups[geo].split(' ').map(s => s === 'ALD' ? s : prefix + '-' + s)
  return world.countries.find(c => c.id === national[geo]).regions.map(r => r.id)
    .filter(id => !['FRO', 'GRL', 'NO-21', 'BVT+00?'].includes(id))
}

const raw = new Map()
const fields = {
  'passenger-cars': ['cars', 'cars', 'tran-r-vehst'],
  motorisation: ['rate', 'cars_per_1000_inhabitants', 'tran-r-vehst'],
  'motorisation-national': ['control', 'cars_per_1000_inhabitants', 'road-eqs-carhab'],
  motorways: ['motorwayKm', 'km', 'tran-r-net'],
  railways: ['railwayKm', 'km', 'tran-r-net']
}
for (const row of data.records) {
  const geo = row.record_set.match(/^land-1999-([a-z0-9]+)$/)[1].toUpperCase()
  const [key, unit, source] = fields[row.metric.replace(/^transport\.land\./, '')]
  assert.equal(row.unit, unit)
  assert.ok(['documented', 'published-estimate'].includes(row.status) && Number.isSafeInteger(row.value) && row.value >= 0)
  assert.ok(row.period.kind === 'as-of' && row.period.start === '1999-12-31' && row.period.end === row.period.start)
  assert.ok(row.citations.some(c => c.source_id === source && c.locator.split(' | ').includes('geo=' + geo)))
  if (groups[geo]) {
    const ids = regionIds(geo)
    assert.equal(row.subject.id, ids.length > 1 ? 'NUTS-' + geo : ids[0])
    if (ids.length > 1) assert.ok(row.citations.some(c => c.source_id === 'nuts' && c.locator === geo + ' | ' + ids.join(', ')))
  } else if (national[geo]) assert.equal(row.subject.id, national[geo])
  const entry = raw.get(geo) ?? {}
  assert.ok(!(key in entry), row.id)
  entry[key] = row.value
  raw.set(geo, entry)
}

// Check the published residuals before using the smaller areas. Missing lengths
// are never zero-filled, and differences are not assigned to a residual region.
for (const [prefix, cars, motorway, rail] of [
  ['CZ', -100, 0, 0], ['SK', 0, 0], ['PL', 300, 0, 0], ['DE', 2900, -1], ['NL', -100, 0],
  ['CH', -2087, 0], ['AT', 0, 1], ['BE', -100], ['EL', 0, null, 0], ['ES', -10000, 0, 0],
  ['HU', -271, 2, 0], ['IT', -38864], ['SE', 0, 0], ['FI', -120, 0], ['TR', 200, 1, 0]
]) {
  const parts = Object.keys(groups).filter(g => g.startsWith(prefix)).map(g => raw.get(g))
  for (const [key, expected] of Object.entries({ cars, motorwayKm: motorway, railwayKm: rail })) {
    if (expected == null) continue
    assert.equal(parts.reduce((s, p) => s + p[key], 0) - raw.get(prefix)[key], expected, prefix + ' ' + key)
  }
}

const covered = new Set()
const output = []
for (const geo of [...Object.keys(groups), ...Object.keys(national)].sort()) {
  const ids = regionIds(geo)
  assert.ok(ids.length > 0 && new Set(ids.map(id => owners.get(id))).size === 1, geo)
  for (const id of ids) {
    assert.ok(owners.has(id) && !covered.has(id), id)
    covered.add(id)
  }
  const { rate, cars, control, motorwayKm, railwayKm } = raw.get(geo)
  const entry = { geo, regions: ids }
  // Prefer one consistent series. Use the national-only table where the regional
  // questionnaire has no row at all. Count-only groups use opening population at load.
  if (geo === 'ITC2') assert.equal(rate, 1031)
  else if (rate != null) entry.carsPerThousand = rate
  else if (cars != null) entry.cars = cars
  else if (national[geo]) entry.carsPerThousand = control
  // Zero for a larger area also rules out a line in each constituent region. A
  // positive aggregate cannot establish where the motorway or railway runs.
  if (ids.length === 1 || motorwayKm === 0) entry.motorwayKm = motorwayKm
  if (ids.length === 1 || railwayKm === 0) entry.railwayKm = railwayKm
  assert.ok(Object.values(entry).filter(x => x != null).length > 2, geo)
  output.push(entry)
}
assert.equal(covered.size, 758)

// MV-1 covers the same 50 states and DC as VM-1. Puerto Rico is a separate
// line in the state tables. No US-wide mileage or fuel factor is transferred to it.
const usBatch = 'usa-state-registrations-road-length-and-passenger-mileage-1999'
const us = json(`data/research/inbox/m3-transport/${usBatch}/packet.json`)
assert.equal(us.state, 'ready')
assert.equal(us.batch_id, usBatch)
const stateTable = new Map()
const measures = {
  mv1: ['cars-private', 'cars-public', 'passenger-cars'],
  hm20: ['rural-interstate', 'urban-interstate', 'urban-freeway', 'all-roads'],
  vm2: ['rural-travel', 'urban-travel', 'all-travel']
}
for (const row of us.records) {
  const { id } = row.subject
  const key = row.metric.replace(/^transport\.land\./, '')
  const source = Object.keys(measures).find(s => measures[s].includes(key)) ?? 'vm1'
  const unit = { mv1: 'cars', hm20: 'mi', vm2: 'million_vehicle_miles' }[source] ?? ({
    'passenger-fuel': 'thousand_us_gallons', 'passenger-car-miles': 'miles_per_car',
    'passenger-fuel-economy': 'miles_per_us_gallon', 'passenger-vehicle-count': 'cars'
  })[key] ?? 'million_vehicle_miles'
  assert.equal(row.unit, unit)
  assert.ok(['documented', 'published-estimate'].includes(row.status) && Number.isFinite(row.value) && row.value >= 0)
  assert.ok(row.period.start === '1999-01-01' && row.period.end === '1999-12-31')
  assert.ok(row.citations.some(c => c.source_id === 'fhwa-' + source))
  const item = stateTable.get(id) ?? {}
  assert.ok(!(key in item))
  item[key] = row.value
  stateTable.set(id, item)
}
const usa = stateTable.get('USA')
const states = [...stateTable].filter(([id]) => id.startsWith('US-'))
assert.equal(states.length, 51)
assert.equal(stateTable.size, 53)
for (const field of Object.values(measures).flat()) {
  assert.equal(states.reduce((s, [, row]) => s + row[field], 0), usa[field], field)
}
assert.equal(usa['passenger-cars'], usa['passenger-vehicle-count'])
assert.equal(usa['all-travel'], usa['all-vehicle-travel'])
assert.equal(usa['passenger-all-travel'], usa['passenger-rural-travel'] + usa['passenger-urban-travel'])
assert.equal(Math.round(1e6 * usa['passenger-all-travel'] / usa['passenger-cars']), usa['passenger-car-miles'])
assert.equal(Math.round(1e4 * usa['passenger-all-travel'] / usa['passenger-fuel']) / 10, usa['passenger-fuel-economy'])
const kmPerMile = 1.609344
const litresPerGallon = 3.785412
const litresPerKm = usa['passenger-fuel'] * litresPerGallon / (1000 * usa['passenger-all-travel'] * kmPerMile)
let nationalMiles = 0
for (const [id, row] of [...states, ['PRI', stateTable.get('PRI')]]) {
  assert.ok(owners.get(id) === 'USA' && !covered.has(id))
  const cars = row['passenger-cars']
  assert.equal(row['rural-travel'] + row['urban-travel'], row['all-travel'])
  const entry = { geo: id, regions: [id], cars }
  if (id !== 'PRI') {
    assert.equal(cars, row['cars-private'] + row['cars-public'])
    const miles = row['rural-travel'] * usa['passenger-rural-travel'] / usa['rural-travel'] +
      row['urban-travel'] * usa['passenger-urban-travel'] / usa['urban-travel']
    nationalMiles += miles
    entry.annualCarKm = miles * 1e6 * kmPerMile
    entry.litresPerCarKm = litresPerKm
    // Interstate designation alone does not establish motorway standards in Alaska or Puerto Rico.
    if (id !== 'US-AK') {
      const length = row['rural-interstate'] + row['urban-interstate'] + row['urban-freeway']
      assert.ok(length > 0 && length < row['all-roads'])
      entry.motorwayKm = length * kmPerMile
    }
  }
  output.push(entry)
}
assert.ok(Math.abs(nationalMiles - usa['passenger-all-travel']) < 1e-6)

writeFileSync(process.argv[2] ?? 'data/catalogs/land-transport-2000.json', JSON.stringify(output, null, 2) + '\n')
