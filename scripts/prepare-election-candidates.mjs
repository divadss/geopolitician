import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { readCsv } from './data-csv.mjs'

const [input, output = 'data/catalogs/competitive-ballots.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory with the PPEG parliamentary, presidential and government CSV files.')

const readJson = path => JSON.parse(readFileSync(path, 'utf8'))
const compareDate = (left, right) => left.edate.localeCompare(right.edate)
const fullName = name => {
  if (!name) return undefined
  const comma = name.indexOf(', ')
  return (comma < 0 ? name : name.slice(comma + 2) + ' ' + name.slice(0, comma)).trim().normalize()
}

const parliamentary = Object.groupBy(readCsv(join(input, 'ppeg-parl.csv')), row => row.iso3c)
const presidential = Object.groupBy(readCsv(join(input, 'ppeg-pres.csv')), row => row.iso3c)
const cabinets = Object.groupBy(readCsv(join(input, 'ppeg-gov.csv')).filter(row => row.pm_party === 'yes' && row.pm), row => row.iso3c)
const baseline = readJson('data/scenarios/00-world.json')
const calendars = readJson('data/catalogs/competitive-calendars.json')
const supplements = Object.groupBy(readJson('data/catalogs/candidate-supplement.json'), entry => entry.countryId)
const preferredNames = {
  AU30: 'One Nation',
  BR9: "Workers' Party",
  BR33: 'Liberal Party',
  CZ22: 'ANO 2011',
  CZ681: 'SPOLU',
  DE36: 'CDU/CSU',
  SE5: 'Social Democratic Party',
  UY1: 'Colorado Party',
  PT41: 'Chega',
}
const nameCorrections = {
  'Aleksander Kwasniewski': 'Aleksander Kwaśniewski',
  'Milan Kucan': 'Milan Kučan',
}
const isResidual = id => !id || /999$/.test(id)
const nominationName = value => {
  const name = fullName(value)
  return name ? nameCorrections[name] ?? name : undefined
}

function openingParty(countries, electionRows, governmentRows, formsGovernment, presidency) {
  if (presidency) {
    return countries.filter(row => row.elected === 'yes' && row.idate <= baseline.start)
      .sort(compareDate).at(-1)
  }
  if (formsGovernment) {
    return governmentRows.filter(row => row.idate <= baseline.start).sort((a, b) => a.idate.localeCompare(b.idate)).at(-1)
  }

  const prior = electionRows.filter(row => !isResidual(row.party_id) && row.edate < baseline.start).sort(compareDate)
  const date = prior.at(-1)?.edate
  return prior.filter(row => row.edate === date).sort((a, b) => Number(b.seats) - Number(a.seats))[0]
}

function legislatureBallots(elections, cabinetsForCountry, formsGovernment) {
  const ballots = {}
  for (const [year, rows] of Object.entries(Object.groupBy(elections.filter(row => row.edate >= baseline.start),
    row => row.edate.slice(0, 4)))) {
    // When multiple national polls took place, use the opening poll for that contest year.
    const date = rows.map(row => row.edate).sort()[0]
    const contestants = new Map()
    const parties = rows.filter(row => row.edate === date && !isResidual(row.party_id) &&
      (Number(row.seats) > 0 || Number(row.v_share_wgt) >= 0.02))
    const officeholders = formsGovernment ? cabinetsForCountry.filter(row => row.edate === date &&
      row.idate >= date && (Date.parse(row.idate) - Date.parse(date)) / 86_400_000 <= 180)
      .sort((a, b) => a.idate.localeCompare(b.idate)) : []
    for (const row of parties) {
      const id = row.alliance_id ?? row.party_id
      const party = row.alliance_en ?? row.pname_en ?? row.pinitials
      if (!party) continue
      const nominee = nominationName(officeholders.find(holder =>
        holder.party_id === row.party_id || holder.party_id === id)?.pm)
      const current = contestants.get(id)
      const votes = Number(row.v_share_wgt) || Number(row.v_share) || 0
      contestants.set(id, { id, party, name: current?.name ?? nominee,
        weight: (current?.weight ?? 0) + votes })
    }
    if (contestants.size) ballots[year] = [...contestants.values()]
  }
  return ballots
}

function presidencyBallots(elections) {
  const ballots = {}
  for (const [year, rows] of Object.entries(Object.groupBy(elections.filter(row =>
    row.edate >= baseline.start && row.pres_not_by_elec === 'no' && row.candidate &&
    !isResidual(row.party_id) && !row.party_id.endsWith('995') && Number(row.v_share) > 0), row => row.edate.slice(0, 4)))) {
    const date = rows.map(row => row.edate).sort()[0]
    ballots[year] = rows.filter(row => row.edate === date)
      .map(row => {
        const name = nominationName(row.candidate)
        const id = row.party_id.endsWith('998') ? independentKey(row.party_id, name) : row.party_id
        const party = row.party_id.endsWith('998') ? 'Independent' : row.pname_en ?? row.pinitials
        return { id, name, party, weight: Number(row.v_share) }
      })
      .filter(candidate => candidate.name && candidate.party)
    if (!ballots[year].length) delete ballots[year]
  }
  return ballots
}

function independentKey(id, name) {
  return id + '-' + name.toLowerCase().replace(/[^\p{L}\p{N}]+/gu, '-')
}

const result = {}
for (const country of baseline.countries) {
  const { id } = country
  const law = country.electionLaw
  const expansion = calendars.legislatures[id]
  const hasLegislature = law || expansion || country.regime.endsWith('democracy')
  const hasPresidency = country.executiveElectionLaw || calendars.presidencies[id]
  if (!hasLegislature && !hasPresidency && !supplements[id]) continue

  const formsGovernment = law?.formsGovernment ?? calendars.schedules[expansion?.schedule]?.formsGovernment ?? true
  const electionRows = parliamentary[id] ?? []
  const presidentialRows = presidential[id] ?? []
  const governmentRows = cabinets[id] ?? []
  const ballots = {
    legislature: hasLegislature ? legislatureBallots(electionRows, governmentRows, formsGovernment) : {},
    presidency: hasPresidency ? presidencyBallots(presidentialRows) : {},
  }
  for (const supplement of supplements[id] ?? []) {
    if (!supplement.source.startsWith('https://') || !Object.hasOwn(ballots, supplement.office)) throw new Error('Invalid candidate supplement for ' + id)
    for (const [year, candidates] of Object.entries(supplement.years)) {
      const slate = ballots[supplement.office][year] ??= []
      for (const [partyId, name, party, weight] of candidates) {
        const prior = slate.find(candidate => candidate.id === partyId)
        if (prior) {
          prior.name = name
          if (party) prior.party = party
          if (weight != null) prior.weight = weight
          continue
        }
        const label = party ?? preferredNames[partyId] ?? [...electionRows, ...presidentialRows].find(row => row.party_id === partyId)?.pname_en
        if (!label) throw new Error('Missing party on candidate supplement for ' + id + ' ' + partyId)
        slate.push({ id: partyId, name, party: label, weight: weight ?? 0.15 / (1 + slate.length) })
      }
    }
  }

  const parties = {}
  const profile = { parties }
  for (const [office, slates] of Object.entries(ballots)) {
    if (!Object.keys(slates).length) continue

    const opening = office === 'presidency' && !hasPresidency ? null
      : openingParty(presidentialRows, electionRows, governmentRows, formsGovernment, office === 'presidency')
    const openingIndependent = office === 'presidency' && opening?.party_id?.endsWith('998')
    const openingId = openingIndependent ? independentKey(opening.party_id, nominationName(opening.candidate)) : opening?.party_id
    const partyName = openingIndependent ? 'Independent' : preferredNames[openingId] ?? opening?.pname_en ?? opening?.pinitials
    if (openingId && partyName) parties[openingId] = partyName

    const contests = {}
    for (const [year, entries] of Object.entries(slates)) {
      const unique = new Map()
      for (const candidate of entries.sort((a, b) => b.weight - a.weight)) {
        const key = candidate.id + '/' + (candidate.name ?? '')
        if (unique.has(key)) continue
        parties[candidate.id] ??= preferredNames[candidate.id] ?? candidate.party
        const weight = Math.max(1, Math.round(candidate.weight * 10_000))
        unique.set(key, { partyId: candidate.id, ...(candidate.name ? { name: candidate.name } : {}), weight })
      }
      if (unique.size) contests[year] = [...unique.values()]
    }
    profile[office] = { ...(openingId && partyName ? { openingPartyId: openingId } : {}), ballots: contests }
  }

  if (profile.legislature || profile.presidency) result[id] = profile
}

writeFileSync(output, JSON.stringify(result, null, 2) + '\n')
console.log('Prepared election rosters for ' + Object.keys(result).length + ' countries.')
