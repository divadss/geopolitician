import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { readCsv } from './data-csv.mjs'

const [input, output = 'data/catalogs/assemblies-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory with the PPEG parliamentary and government CSV files.')

const readJson = path => JSON.parse(readFileSync(path, 'utf8'))
const world = readJson('data/scenarios/00-world.json')
const calendars = readJson('data/catalogs/competitive-calendars.json')
const ballots = readJson('data/catalogs/competitive-ballots.json')
const polls = Object.groupBy(readCsv(join(input, 'ppeg-parl.csv')), row => row.iso3c)
const governments = Object.groupBy(readCsv(join(input, 'ppeg-gov.csv')).filter(row => row.gov_party === 'yes'), row => row.iso3c)
const residual = id => /99[89](?:\.5)?$/.test(id)
const displayNames = {
  CZ6: 'Freedom Union',
  DE36: 'CDU/CSU',
  SE5: 'Social Democratic Party',
  UY1: 'Colorado Party',
}
const earlyElectionMotions = {
  GBR: [{
    assemblyElectedOn: '2015-05-07',
    voteOn: '2017-04-19',
    pollOn: '2017-06-08',
    sponsor: 'GB1',
    supportingParties: ['GB1', 'GB6'],
    supportNumerator: 2,
    supportDenominator: 3,
    source: 'https://www.parliament.uk/business/news/news-by-year/2017/april/mps-to-vote-on-an-early-general-election/',
  }],
}

const noConfidenceMotions = {
  CZE: [{
    assemblyElectedOn: '2006-06-03',
    voteOn: '2009-03-24',
    appointmentOn: '2009-05-08',
    governingParty: 'CZ5',
    votesByParty: { CZ2: 71, CZ1: null, CZ5: 2, CZ8: 2 },
    source: 'https://psp.cz/sqw/text/hl.sqw?o=5&s=53',
  }],
}

const confidenceRecords = {
  'GBR/2017-06-08': {
    confidence: {
      parties: ['GB24'],
      source: 'https://www.gov.uk/government/publications/conservative-and-dup-agreement-and-uk-government-financial-support-for-northern-ireland',
      effectiveOn: '2017-06-26',
    },
  },
  'NZL/1999-11-27': {
    confidence: {
      parties: ['NZ17'],
      source: 'https://www3.parliament.nz/media/9963/rp2021-04-2020-general-election-and-referendums.pdf#page=9',
    },
  },
  'NZL/2002-07-27': {
    appointed: '2002-08-15',
    confidence: {
      parties: ['NZ29'],
      source: 'https://www.beehive.govt.nz/release/statement-formation-government',
    },
  },
}

function seatsAt(rows, parties, countryId) {
  const size = Number(rows[0].total_seats) + Number(rows[0].total_seats_2ndtier)
  if (!Number.isInteger(size) || size < 2 || size > 2000) return undefined

  const seats = {}
  const aliases = new Map()
  const records = {}
  for (const row of rows) {
    const count = Number(row.seats) + Number(row.seats_2ndtier)
    if (!row.party_id || !Number.isInteger(count) || count <= 0) continue
    const id = row.alliance_id ?? row.party_id
    aliases.set(row.party_id, id)
    seats[id] = (seats[id] ?? 0) + count
    const name = displayNames[id] ?? ballots[countryId]?.parties[id] ?? row.alliance_en ?? row.pname_en ?? row.pinitials
    if (!name) return undefined

    const family = row.alliance_id ? undefined : Number(row.cmp_parfam) || undefined
    records[id] = { name, ...(family ? { family } : {}), ...(residual(id) ? { unaffiliated: true } : {}) }
  }

  const missing = size - Object.values(seats).reduce((sum, count) => sum + count, 0)
  if (!Object.keys(seats).length || missing < 0 || missing > Math.max(5, size / 10)) return undefined
  if (missing > 0) {
    seats.unassigned = missing
    records.unassigned = { name: 'Unassigned seats', unaffiliated: true }
  }
  if (countryId === 'GBR' && rows[0].edate === '1997-05-01' && seats.GB6 === 419) {
    seats.GB6 -= 1
    seats['GB-SPEAKER'] = 1
    records['GB-SPEAKER'] = { name: 'Speaker', unaffiliated: true }
  }
  for (const [id, party] of Object.entries(records)) parties[id] ??= party
  return { date: rows[0].edate, size, seats, aliases }
}

function cabinetAt(baseline, rows, day) {
  const cabinet = rows.filter(row => row.idate === day && row.party_id && !residual(row.party_id))
    .sort((left, right) => Number(right.pm_party === 'yes') - Number(left.pm_party === 'yes'))
  const groups = [...new Set(cabinet.map(row => baseline.aliases.get(row.party_id) ?? row.party_id))]
  return groups.length && groups.every(id => baseline.seats[id]) ? groups : undefined
}

function saveBaseline(id, { date, size, seats }, cabinet, appointed) {
  const record = confidenceRecords[id + '/' + date]
  if (record && (!cabinet?.length || record.confidence.parties.some(party => !seats[party] || cabinet.includes(party)))) {
    throw new Error('Confidence partners do not match the recorded assembly for ' + id + ' on ' + date)
  }
  return { date, size, seats, ...(cabinet ? { cabinet, appointed } : {}), ...record }
}

const result = {}
for (const country of world.countries) {
  const id = country.id
  const definition = country.electionLaw
  const observed = calendars.legislatures[id]
  const schedule = calendars.schedules[observed?.schedule]
  if ((!definition && !observed && !country.regime.endsWith('democracy') && country.regime !== 'Electoral autocracy') ||
      schedule?.renewsInParts || !polls[id]) continue

  const parties = {}
  const grouped = Object.groupBy(polls[id], row => row.edate)
  const dates = Object.keys(grouped).filter(date => /^\d{4}-\d{2}-\d{2}$/.test(date)).sort()
  const previous = dates.filter(date => date < world.start).at(-1)
  if (!previous) continue
  const opening = seatsAt(grouped[previous], parties, id)
  if (!opening) continue
  const cabinetRows = (governments[id] ?? []).filter(row => row.idate)
  const formsGovernment = definition?.formsGovernment ?? schedule?.formsGovernment ?? country.regime.endsWith('democracy')
  const officeDate = formsGovernment ? cabinetRows.filter(row => row.idate <= world.start).map(row => row.idate).sort().at(-1) : undefined
  const government = officeDate ? cabinetAt(opening, cabinetRows, officeDate) : undefined
  if (id === 'SWE' && opening.date === '1998-09-21') opening.date = '1998-09-20'

  const results = {}
  for (const date of dates.filter(date => date >= world.start)) {
    const year = date.slice(0, 4)
    if (results[year]) continue
    const baseline = seatsAt(grouped[date], parties, id)
    if (!baseline) continue
    const window = formsGovernment ? cabinetRows.filter(row => row.edate === date && row.idate >= date &&
      (Date.parse(row.idate) - Date.parse(date)) / 86_400_000 <= 180) : []
    const appointment = window.map(row => row.idate).sort()[0]
    const cabinet = appointment ? cabinetAt(baseline, window, appointment) : undefined
    results[year] = saveBaseline(id, baseline, cabinet, appointment)
  }

  if (id === 'CZE' && parties.CZ680) parties.CZ680.name = 'KDU-ČSL and Freedom Union Coalition'
  result[id] = { parties, opening: saveBaseline(id, opening, government), results,
    earlyElectionMotions: earlyElectionMotions[id], noConfidenceMotions: noConfidenceMotions[id] }
}

const profiles = Object.entries(result).map(([id, profile]) => '  ' + JSON.stringify(id) + ': ' + JSON.stringify(profile))
writeFileSync(output, '{\n' + profiles.join(',\n') + '\n}\n')
console.log('Prepared ' + profiles.length + ' opening chamber snapshots.')
