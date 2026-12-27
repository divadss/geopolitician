import { readFileSync, writeFileSync } from 'node:fs'
import { readCsv } from './data-csv.mjs'

const catalog = 'data/catalogs/assemblies-2000.json'
const adjustments = 'data/research/party-adjustments-2000.json'
const challengers = 'data/research/parlgov-challengers-2000.csv'
const read = file => JSON.parse(readFileSync(file, 'utf8'))

// Constituencies, caucus changes and party studies do not come from PPEG.
// Keep them only for the same legislature. A change of cohort needs review.
function retainStudies(profile, prior, id) {
  if (prior.opening.date !== profile.opening.date || prior.opening.size !== profile.opening.size)
    throw new Error('Review constituency and party studies for the new opening in ' + id)
  for (const field of ['map', 'caucuses']) {
    if (prior[field]) profile[field] = prior[field]
  }
  // Separate territorial seats are identified in the regional return,
  // while PPEG groups them as a national residual.
  const territorial = prior.map?.compensation?.separate
  if (territorial) profile.opening.seats = prior.opening.seats
  for (const [partyId, party] of Object.entries(prior.parties)) {
    if (profile.parties[partyId]) {
      if (party.platform) profile.parties[partyId].platform = party.platform
    } else if (partyId in (prior.caucuses?.seats ?? {}) || partyId in (prior.opening.seats ?? {}) ||
      (territorial && party.unaffiliated)) {
      profile.parties[partyId] = party
    }
  }
}

export function prepareOpeningAssemblies(profiles, output = catalog, prior = read(catalog)) {
  if (profiles !== prior) {
    for (const [id, source] of Object.entries(prior)) {
      if (!profiles[id]) throw new Error('Missing opening assembly for ' + id)
      retainStudies(profiles[id], source, id)
    }
  }
  for (const [id, study] of Object.entries(read(adjustments))) {
    if (!study.parties && !study.opening && !study.map) continue
    const profile = profiles[id]
    if (study.date !== profile.opening.date) throw new Error('Mismatched assembly study for ' + id)
    for (const [partyId, party] of Object.entries(study.parties ?? {}))
      profile.parties[partyId] = { ...profile.parties[partyId], ...party }
    Object.assign(profile.opening, study.opening)
    if (study.map) profile.map = study.map
    const { seats, size, cabinet, confidence, executiveCaucus } = profile.opening
    const allies = executiveCaucus?.allies ?? []
    if (Object.values(seats).reduce((a, b) => a + b, 0) !== size ||
      cabinet?.some(party => !seats[party]) ||
      (executiveCaucus && (cabinet || !seats[executiveCaucus.list] || profile.parties[executiveCaucus.list]?.unaffiliated ||
        new Set([executiveCaucus.list, ...allies]).size !== allies.length + 1 ||
        allies.some(id => !seats[id] || profile.parties[id]?.unaffiliated))) ||
      confidence?.parties.some(party => !seats[party] || cabinet?.includes(party)))
      throw new Error('Invalid opening study for ' + id)
  }
  for (const { country, party_id: key, name, family, date } of readCsv(challengers)) {
    const { parties, opening } = profiles[country]
    if (date >= '2000-01-01' || opening.date.slice(0, 4) !== date.slice(0, 4) ||
      opening.seats[key] || parties[key]?.unaffiliated || !name || !Number.isInteger(Number(family)))
      throw new Error('Invalid unrepresented party for ' + country + '/' + key)
    parties[key] ??= { name, family: Number(family) }
  }
  const lines = Object.entries(profiles).map(([id, profile]) => '  ' + JSON.stringify(id) + ': ' + JSON.stringify(profile))
  writeFileSync(output, '{\n' + lines.join(',\n') + '\n}\n')
  console.log('Prepared ' + lines.length + ' opening chamber snapshots.')
}

// Refresh the local studies without re-importing the external vote archive.
if (import.meta.main) {
  const prior = read(catalog)
  prepareOpeningAssemblies(prior, process.argv[2] ?? catalog, prior)
}
