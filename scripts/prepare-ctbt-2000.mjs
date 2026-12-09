import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'

const [input, output = 'data/catalogs/ctbt-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the UN Treaty Collection CTBT status page.')

const source = readFileSync(input)
const opening = '2000-01-01'
const overrides = {
  Bolivia: 'BOL', Brunei: 'BRN', 'Brunei Darussalam': 'BRN', Congo: 'COG',
  'Côte d’Ivoire': 'CIV', 'Cote d\'Ivoire': 'CIV', 'Côte d\'Ivoire': 'CIV',
  'Czech Republic': 'CZE', 'Democratic People\'s Republic of Korea': 'PRK',
  'Democratic Republic of the Congo': 'COD', 'Iran (Islamic Republic of)': 'IRN',
  'Lao People\'s Democratic Republic': 'LAO', 'Micronesia (Federated States of)': 'FSM',
  'Republic of Korea': 'KOR', 'Republic of Moldova': 'MDA', 'Russian Federation': 'RUS',
  'Syrian Arab Republic': 'SYR', 'The former Yugoslav Republic of Macedonia': 'MKD',
  'United Kingdom of Great Britain and Northern Ireland': 'GBR',
  'United Republic of Tanzania': 'TZA', 'United States of America': 'USA',
  'Venezuela (Bolivarian Republic of)': 'VEN', 'Viet Nam': 'VNM',
  'State of Palestine': 'PSE', 'Holy See': 'VAT', Eswatini: 'SWZ',
  'Cabo Verde': 'CPV', China: 'CHN', Netherlands: 'NLD', 'Sao Tome and Principe': 'STP',
  'St. Lucia': 'LCA', Türkiye: 'TUR',
}
const world = JSON.parse(readFileSync('data/scenarios/00-world.json', 'utf8'))
const iso = JSON.parse(readFileSync('data/catalogs/world-2000-profile.json', 'utf8'))
const governmentIds = new Set(Object.keys(iso.nuclearPolicies))
const roster = new Map(world.countries.map(country => [country.name, country.id]))
for (const [name, id] of Object.entries(overrides)) roster.set(name, id)

const months = 'Jan Feb Mar Apr May Jun Jul Aug Sep Oct Nov Dec'.split(' ')
function date(cell) {
  const match = /\b(\d{1,2})\s+([A-Z][a-z]{2})\s+(\d{4})\b/.exec(cell)
  if (!match) return null
  const month = months.indexOf(match[2]) + 1
  if (!month) throw new Error('Unrecognized deposit month in ' + cell)
  return match[3] + '-' + String(month).padStart(2, '0') + '-' + match[1].padStart(2, '0')
}

const parties = {}
const unmatched = []
for (const row of source.toString('utf8').matchAll(/<tr class="tr(?:BWhite|BGGrey)">([\s\S]*?)<\/tr>/g)) {
  const cells = [...row[1].matchAll(/<td>([\s\S]*?)<\/td>/g)].map(cell => cell[1].replace(/<[^>]*>/g, ' ')
    .replace(/&nbsp;/g, ' ').replace(/&amp;/g, '&').replace(/&rsquo;|&#39;/g, "'").trim())
  if (cells.length !== 3) continue
  const signed = date(cells[1])
  const ratified = date(cells[2])
  if (!signed || signed > opening) continue
  const name = cells[0].replace(/\s+\d+$/, '').replace(/\s*\(the\)$/i, '')
  const id = roster.get(name) ?? roster.get(name.replace(/\s*\([^)]*\)$/, ''))
  if (!governmentIds.has(id) || parties[id]) {
    unmatched.push(name)
    continue
  }
  parties[id] = { signatureDate: signed, ratificationDate: ratified && ratified <= opening ? ratified : null }
}
if (unmatched.length) throw new Error('Unmatched or duplicate opening participants: ' + unmatched.join(', '))

const signatures = Object.values(parties)
if (signatures.length !== 155 || signatures.filter(party => party.ratificationDate).length !== 51)
  throw new Error('The imported parties differ from the 1999 UN Yearbook totals (155 signed, 51 ratified).')

writeFileSync(output, JSON.stringify({
  opening,
  source: {
    name: 'UN Treaty Collection · Comprehensive Nuclear-Test-Ban Treaty depositary status',
    url: 'https://treaties.un.org/pages/ViewDetails.aspx?chapter=26&clang=_en&mtdsg_no=XXVI-4&src=TREATY',
    version: 'Opening status extracted from individually dated depositary entries',
    license: 'Factual deposit dates',
    sha256: createHash('sha256').update(source).digest('hex'),
  },
  parties: Object.fromEntries(Object.entries(parties).sort(([a], [b]) => a.localeCompare(b))),
}, null, 2) + '\n')
