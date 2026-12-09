import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { federalOwners, openingDate, openingTerritories } from './world-2000-policy.mjs'

const [input, output = 'data/catalogs/financial-organizations-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the official IMF and IBRD member list extracts.')
const world = JSON.parse(readFileSync('data/scenarios/00-world.json'))
const normalize = name => name.normalize('NFD').replace(/\p{M}+/gu, '').toLowerCase().replace(/[^a-z0-9]/g, '')
const englishRegion = new Intl.DisplayNames('en', { type: 'region' })
const countryIds = new Map()
for (const country of world.countries.filter(country => !federalOwners[country.id])) {
  const names = [country.name, openingTerritories[country.id]?.name,
    country.flag.length === 2 ? englishRegion.of(country.flag.toUpperCase()) : null]
  for (const name of names.filter(Boolean)) countryIds.set(normalize(name), country.id)
}
const aliases = {
  'Afghanistan, Islamic Rep. of': 'AFG', 'Bahamas, The': 'BHS', 'Brunei Darussalam': 'BRN',
  'Cabo Verde': 'CPV', 'Congo, Democratic Republic of': 'COD', 'Congo, Democratic Republic of the': 'COD',
  'Congo, Republic of': 'COG', 'Czech Republic': 'CZE', 'Egypt, Arab Republic of': 'EGY',
  'Gambia, The': 'GMB', 'Iran, Islamic Republic of': 'IRN', Korea: 'KOR', 'Korea, Republic of': 'KOR',
  'Kyrgyz Republic': 'KGZ', "Lao People's Democratic Republic": 'LAO', 'Macedonia, former Yugoslav Republic of': 'MKD',
  'Micronesia, Federated States of': 'FSM', 'Russian Federation': 'RUS', 'Slovak Republic': 'SVK',
  'Somalia, Federal Republic of': 'SOM', 'St. Kitts and Nevis': 'KNA', 'St. Vincent and the Grenadines': 'VCT',
  'Syrian Arab Republic': 'SYR', 'Venezuela, Republica Bolivariana de': 'VEN', 'Yemen, Republic of': 'YEM',
}
for (const [name, id] of Object.entries(aliases)) countryIds.set(normalize(name), id)

const clean = value => value.replace(/<sup[^>]*>.*?<\/sup>/gis, '').replace(/<[^>]+>/g, '')
  .replace(/&nbsp;/gi, ' ').replace(/&ocirc;/gi, 'ô').replace(/&eacute;/gi, 'é').replace(/&amp;/gi, '&')
  .replace(/\s+/g, ' ').trim()
const cells = html => [...html.matchAll(/<td\b[^>]*>(.*?)<\/td>/gis)].map(([, value]) => clean(value))
const datePattern = '[A-Za-z]{3,9}\\.? \\d{1,2}, \\d{4}'
const dateOnly = new RegExp('^' + datePattern + '$')
const datedEntry = new RegExp('^(.*), (' + datePattern + ')$')
const imf = readFileSync(join(input, 'imf-members.html'), 'utf8')
const bank = readFileSync(join(input, 'ibrd-members.html'), 'utf8')
const imfTable = imf.match(/<table\b[^>]*>[^]*?Membership of the <b>IMF<\/b>[^]*?<\/table>/i)?.[0]
const ibrdTable = bank.split('<h4>International Bank for Reconstruction and Development</h4>')[1]?.split('</table>')[0]
if (!imfTable || !ibrdTable) throw new Error('Could not locate the official member tables.')
const imfCells = cells(imfTable)
const imfRows = imfCells.flatMap((name, index) => {
  const date = imfCells[index + 1]
  return name && !name.startsWith('(') && dateOnly.test(date) ? [[name, date]] : []
})
const ibrdRows = cells(ibrdTable).map(cell => cell.match(datedEntry)).filter(Boolean).map(match => match.slice(1))

const memberDates = (rows, expected) => {
  const dates = new Map()
  for (const [name, period] of rows) {
    const date = new Date(period + ' UTC').toISOString().slice(0, 10)
    if (date > openingDate) continue
    // The successors' membership took effect retroactively. The simulation uses the board decisions known at the opening.
    const id = countryIds.get(normalize(name.replace(/\s+\([^)]*\)$/, '')))
    if (!id) throw new Error('Unknown member ' + name)
    if (id === 'SRB') continue
    if (dates.has(id)) throw new Error('Duplicate membership for ' + id)
    dates.set(id, date)
  }
  if (dates.size !== expected) throw new Error('Unexpected published opening membership count: ' + dates.size)
  return Object.fromEntries([...dates].sort(([a], [b]) => a.localeCompare(b, 'en')))
}

const organizations = [
  {
    id: 'IMF', name: 'International Monetary Fund', effectiveSince: '1945-12-27', source: 'imfMembership',
    governance: 'The Board of Governors represents member countries. The Executive Board conducts the work of the Fund.',
    memberSince: memberDates(imfRows, 182),
  },
  {
    id: 'IBRD', name: 'International Bank for Reconstruction and Development', effectiveSince: '1945-12-27', source: 'ibrdMembership',
    governance: 'Member countries govern the Bank through a Board of Governors and a Board of Executive Directors.',
    memberSince: memberDates(ibrdRows, 181),
  },
]
const source = (name, url, version, html) => ({
  name, url, version, license: 'Public factual records', sha256: createHash('sha256').update(html).digest('hex'),
})
const sources = {
  imfMembership: source('International Monetary Fund · List of Members', 'https://www.imf.org/external/np/sec/memdir/memdate.htm',
    'Membership at the opening, reconciled to the 1999 UN Juridical Yearbook', imf),
  ibrdMembership: source('World Bank · Member Countries', 'https://www.worldbank.org/en/about/leadership/members',
    'IBRD membership at the opening, reconciled to the FY2000 count', bank),
}
const records = organizations.map(({ memberSince, ...organization }) => ({
  ...organization, members: Object.keys(memberSince), memberSince,
}))
writeFileSync(output, JSON.stringify({ opening: openingDate, sources, organizations: records }, null, 2) + '\n')
console.log(records.map(organization => organization.id + ' ' + organization.members.length).join(', '))
