import { readFileSync } from 'node:fs'
import { monetaryUnions, openingDate } from './world-2000-policy.mjs'

const catalog = name => JSON.parse(readFileSync(new URL('../data/catalogs/' + name, import.meta.url), 'utf8'))

// These sources describe the opening arrangements outside the classified IMF rows.
// Regional observations, quoted rates and later changes do not define national pegs.
function applyAdditionalEvidence(profile, date) {
  const path = '../data/research/inbox/m3-money/remaining-monetary-arrangements-and-cash-1999-2002/packet.json'
  const packet = JSON.parse(readFileSync(new URL(path, import.meta.url), 'utf8'))
  const sources = new Map(packet.sources.map(source => [source.id, source]))
  const seen = new Set()
  for (const row of packet.records) {
    const regime = row.metric === 'money.exchange.arrangement'
    const additionalCash = row.metric === 'money.cash.additional'
    if (!regime && !additionalCash && row.metric !== 'money.cash.banknotes-issuer') continue
    const currency = profile.currencies[row.subject.id]
    const source = sources.get(row.citations[0]?.source_id)
    const key = row.subject.id + '/' + row.metric + (additionalCash ? '/' + row.value : '')
    if (!currency || !source || seen.has(key) || row.subject.mapping !== 'exact' ||
        row.period.kind !== 'as-of' || row.period.end !== date || typeof row.value !== 'string' || !row.value.trim() ||
        !['documented', 'published-estimate'].includes(row.status))
      throw new Error('Invalid opening monetary observation ' + key)
    seen.add(key)
    const sourceId = 'money-' + source.id
    const previous = additionalCash ? currency.source : regime ? currency.historicalRegimeSource : currency.openingCashIssuer?.source
    if (previous && previous !== sourceId) throw new Error('Conflicting opening monetary observation ' + key)
    profile.sources[sourceId] = {
      name: source.publisher + ' · ' + source.title, url: source.url,
      version: source.edition, license: 'Public factual records',
    }
    if (additionalCash) {
      if (!currency.cash.includes(row.value)) throw new Error('Missing opening cash currency ' + key)
    } else if (regime) Object.assign(currency, { historicalRegime: row.value, historicalRegimeSource: sourceId })
    else currency.openingCashIssuer = { name: row.value, source: sourceId }
  }
}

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
  applyAdditionalEvidence(profile, date)
  // Foreign banknotes at par can leave a national accounting denomination
  // without a separate policy rate. A fixed exchange rate alone is insufficient.
  for (const currency of Object.values(profile.currencies)) {
    if (currency.historicalAuthority?.name === 'No separate monetary authority' &&
        currency.openingCashIssuer && currency.peg?.ratio === 1 && currency.cash.includes(currency.peg.anchor)) {
      currency.peg.sharesPolicyRate = true
      currency.regime = 'Shared monetary policy'
    }
  }
}
