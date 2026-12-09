import { readFileSync } from 'node:fs'
import { monetaryUnions, openingDate } from './world-2000-policy.mjs'

const catalog = name => JSON.parse(readFileSync(new URL('../data/catalogs/' + name, import.meta.url), 'utf8'))

export function applyMonetaryEvidence(profile) {
  const { date, source, arrangements, unavailable, excluded } = catalog('exchange-arrangements-1999.json')
  const { sources, issuersBySource, historicalUnits, historicalInstitutionsBySource } = catalog('monetary-authorities-2000.json')
  if (date >= openingDate) throw new Error('Exchange arrangement observations must precede the opening.')

  const classified = new Set([...unavailable.split(' '), ...excluded.split(' ')])
  for (const [historicalRegime, members] of Object.entries(arrangements)) {
    for (const id of members.split(' ')) {
      if (classified.has(id) || !profile.currencies[id]) throw new Error('Duplicate or unknown exchange arrangement for ' + id)
      classified.add(id)
      Object.assign(profile.currencies[id], { historicalRegime, historicalRegimeSource: 'exchangeArrangements' })
    }
  }
  if (classified.size !== 185) throw new Error('The IMF opening exchange arrangement table requires 185 rows.')
  Object.assign(profile.sources, { exchangeArrangements: source }, sources)

  const documented = new Set()
  for (const union of monetaryUnions) {
    for (const id of union.members) {
      if (profile.currencies[id]?.activeId !== union.id) throw new Error('Missing monetary union member ' + id)
      profile.currencies[id].authoritySource = union.source
      documented.add(id)
    }
  }
  for (const [authoritySource, issuers] of Object.entries(issuersBySource)) {
    if (!sources[authoritySource]) throw new Error('Unknown monetary issuer source ' + authoritySource)
    for (const [id, authority] of Object.entries(issuers)) {
      if (documented.has(id) || !profile.currencies[id] || !authority.trim())
        throw new Error('Duplicate or invalid monetary issuer for ' + id)
      Object.assign(profile.currencies[id], { authority, authoritySource })
      documented.add(id)
    }
  }
  const currencyNames = new Intl.DisplayNames('en', { type: 'currency', fallback: 'none' })
  for (const [id, { code, source: unitSource }] of Object.entries(historicalUnits)) {
    const currency = profile.currencies[id]
    const historicalName = currencyNames.of(code)
    if (!currency?.deviation || !historicalName || !Object.hasOwn(profile.sources, unitSource))
      throw new Error('Invalid historical monetary unit for ' + id)
    Object.assign(currency, {
      historicalCode: code, historicalName, source: unitSource, quality: 'Documented reconstruction',
    })
  }
  const historicalFields = new Set(['historicalAuthority', 'openingCashIssuer'])
  const assigned = new Set()
  for (const [institutionSource, institutions] of Object.entries(historicalInstitutionsBySource)) {
    if (!Object.hasOwn(profile.sources, institutionSource)) throw new Error('Unknown institution source ' + institutionSource)
    for (const [id, records] of Object.entries(institutions)) {
      const currency = profile.currencies[id]
      if (!currency) throw new Error('Unknown government for historical monetary institution ' + id)
      for (const [role, name] of Object.entries(records)) {
        const key = id + '/' + role
        if (!historicalFields.has(role) || assigned.has(key) || typeof name !== 'string' || !name.trim())
          throw new Error('Duplicate or invalid historical institution ' + key)
        currency[role] = { name, source: institutionSource }
        assigned.add(key)
      }
    }
  }
}
