import { fileURLToPath } from 'node:url'
import { readCsv } from './data-csv.mjs'
import { openingDate } from './world-2000-policy.mjs'

export function applyOpeningNptEvidence(profile) {
  const rows = readCsv(fileURLToPath(new URL('../data/inputs/npt-actions-1999.tsv', import.meta.url)), '\t')
  const sources = {
    nptIaea1999: {
      name: 'IAEA Annual Report for 1999, Table A14',
      url: 'https://www.iaea.org/sites/default/files/anrep1999_full.pdf#page=122',
      version: 'Non-nuclear-weapon party records as of 31 December 1999, with depositary dates',
      license: 'Public factual records',
    },
    nptDeposits: {
      name: 'United Nations Treaty Collection, Treaty No. 10485',
      url: 'https://treaties.un.org/pages/showDetails.aspx?objid=08000002801d56c5',
      version: 'Original ratifications or accessions for the five recognized nuclear-weapon states',
      license: 'Public factual records',
    },
  }
  const seen = new Set()
  for (const { id, publishedName, date, source } of rows) {
    const policy = profile.nuclearPolicies[id]
    if (!policy || seen.has(id) || !publishedName || !/^\d{4}-\d{2}-\d{2}$/.test(date) ||
        date < '1968-07-01' || date > openingDate || !Object.hasOwn(sources, source))
      throw new Error('Invalid NPT record for ' + id)
    if (source !== 'nptDeposits' && policy.nptStatus === 'Party · nuclear-weapon state' ||
        source === 'nptDeposits' && policy.nptStatus !== 'Party · nuclear-weapon state')
      throw new Error('Inconsistent NPT source for ' + id)
    seen.add(id)
    policy.nptEvidence = { publishedName, date, source }
  }
  if (seen.size !== 187 || Object.entries(profile.nuclearPolicies).some(([id, policy]) =>
    seen.has(id) !== (policy.nptStatus.startsWith('Party') || id === 'SRB')))
    throw new Error('The recorded parties differ from the 1999 opening profile.')
  Object.assign(profile.sources, sources)
}
