import { readFileSync } from 'node:fs'
import { openingDate } from './world-2000-policy.mjs'

export function applyOpeningOrganizations(profile) {
  const { opening, sources, organizations } = JSON.parse(readFileSync(
    new URL('../data/catalogs/organizations-2000.json', import.meta.url), 'utf8'))
  if (opening !== openingDate) throw new Error('Invalid opening date for the organization rosters.')
  const merged = [...organizations, ...profile.organizations]
  if (new Set(merged.map(organization => organization.id)).size !== merged.length)
    throw new Error('Duplicate opening organization.')
  profile.organizations = merged
  Object.assign(profile.sources, sources)
}
