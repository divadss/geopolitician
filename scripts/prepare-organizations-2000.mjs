import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { readCsv } from './data-csv.mjs'
import { federalOwners, openingDate } from './world-2000-policy.mjs'

const [wtoPath, output = 'data/catalogs/organizations-2000.json'] = process.argv.slice(2)
if (!wtoPath) throw new Error('Provide the 1999 WTO ministerial membership archive.')

const world = JSON.parse(readFileSync('data/scenarios/00-world.json'))
const normalize = name => name.normalize('NFD').replace(/\p{M}+/gu, '').toLowerCase().replace(/[^a-z0-9]/g, '')
const englishRegion = new Intl.DisplayNames('en', { type: 'region' })
const countryIds = new Map()
const knownIds = new Set()
for (const country of world.countries.filter(country => !federalOwners[country.id])) {
  knownIds.add(country.id)
  countryIds.set(normalize(country.name), country.id)
  if (country.flag.length === 2) countryIds.set(normalize(englishRegion.of(country.flag.toUpperCase())), country.id)
}
for (const [name, id] of Object.entries({
  'Brunei Darussalam': 'BRN', 'Cape Verde': 'CPV', 'Congo': 'COG', 'Czech Republic': 'CZE',
  'Democratic Republic of the Congo': 'COD', "Democratic People's Republic of Korea": 'PRK',
  'Iran (Islamic Republic of)': 'IRN', 'Korea': 'KOR', 'Korea, Republic of': 'KOR', 'Republic of Korea': 'KOR',
  'Kyrgyz Republic': 'KGZ', "Lao People's Democratic Republic": 'LAO', 'Libyan Arab Jamahiriya': 'LBY',
  'Micronesia (Federated States of)': 'FSM', 'Netherlands - inlcuding Netherlands Antilles': 'NLD',
  'Republic of Moldova': 'MDA', 'Russian Federation': 'RUS', 'Slovak Republic': 'SVK', 'Swaziland': 'SWZ',
  'Syrian Arab Republic': 'SYR', 'The former Yugoslav Republic of Macedonia': 'MKD',
  'United Arab Emirates (UAE)': 'ARE', 'United Kingdom of Great Britain and Northern Ireland': 'GBR',
  'United States of America': 'USA', 'United Republic of Tanzania': 'TZA', 'Viet Nam': 'VNM',
  'Yugoslavia': 'SRB',
})) countryIds.set(normalize(name), id)

function countryId(name) {
  if (/^C.{1,4}te d.Ivoire$/i.test(name)) return 'CIV'
  const id = countryIds.get(normalize(name))
  if (!id) throw new Error('Unknown member ' + name)
  return id
}

const dates = readCsv('data/inputs/organization-admissions.tsv', '\t')
const wto = readFileSync(wtoPath)
const plain = html => html.replace(/<[^>]*>/g, ' ').replace(/&#(\d+);/g, (_, code) => String.fromCodePoint(Number(code)))
  .replace(/&nbsp;/g, ' ').replace(/&amp;/g, 'and').replace(/\s+/g, ' ').trim()
const otherWtoMembers = {}
for (const [row] of wto.toString('latin1').matchAll(/<tr\b[^>]*>[\s\S]*?<\/tr>/gi)) {
  const [name, date] = [...row.matchAll(/<td\b[^>]*>([\s\S]*?)<\/td>/gi)].map(match => plain(match[1]))
  const period = date?.match(/^(\d{1,2})\s*([A-Za-z]+) (199\d)$/)
  if (!period) continue
  const iso = new Date([period[1], period[2], period[3], 'UTC'].join(' ')).toISOString().slice(0, 10)
  if (['European Communities', 'Hong Kong, China', 'Macau', 'Macao'].some(label => name.startsWith(label))) {
    otherWtoMembers[name] = iso
  } else {
    dates.push({ organization: 'WTO', publishedName: name, date: iso })
  }
}

const sorted = rows => Object.fromEntries([...rows].sort(([a], [b]) => a.localeCompare(b, 'en')))
const source = (name, url, version, bytes) => ({
  name, url, version, license: 'Public factual records',
  ...(bytes && { sha256: createHash('sha256').update(bytes).digest('hex') }),
})
const sources = {
  un1999: source('United Nations Yearbook 1999', 'https://digitallibrary.un.org/record/460783/files/671236-EN.pdf#page=1444',
    'Appendix I, membership roster at 31 December 1999'),
  unYugoslavia: source('United Nations Legal Counsel', 'https://digitallibrary.un.org/record/152431',
    'A/47/485, effect of General Assembly Resolution 47/1, September 1992'),
  wto1999: source('World Trade Organization, Seattle Ministerial archive', 'https://www.wto.org/english/thewto_e/minist_e/min99_e/english/about_e/21accs_e.htm',
    '135 membership entries after Estonia joined on 13 November 1999', wto),
  oasCharter: source('OAS General Secretariat, deposits for Charter A-41', 'https://cidh.oas.org/Basicos/English/Basic22b.CharterOAS_ratif.htm',
    'Deposits and the date of entry into force of the Charter'),
  oasCuba: source('OAS General Assembly, Resolution AG/RES. 2438', 'https://www.oas.org/en/media_center/press_release.asp?sCodigo=GA-12-09',
    'Confirms the exclusion of the Cuban government in 1962 and its revocation in 2009'),
  oecdConvention: source('OECD Legal Framework', 'https://www.oecd.org/en/about/legal.html',
    'Entry into force of the OECD Convention for each member'),
  osceIstanbul: source('OSCE Summit Documents', 'https://resources.osce.org/node/660560',
    '1999 Istanbul summit and the Charter for European Security'),
  osceParticipants: source('OSCE participating States', 'https://www.osce.org/countries',
    'Participating states traced back to the Istanbul summit roster'),
  osceYugoslavia: source('CSCE Decision of 8 July 1992', 'https://www.osce.org/node/58332',
    'Suspension of participation and readmission in November 2000'),
  opec1999: source('OPEC Annual Statistical Bulletin 1999', 'https://www.opec.org/opec_web/static_files_project/media/downloads/publications/ASB1999.pdf',
    'Opening roster of eleven members'),
}

function datedOrganization(id, name, effectiveSince, source, governance, expected, extra = {}, separate = {}) {
  const memberSince = new Map()
  const otherMembers = { ...extra.otherMembers }
  for (const { organization, publishedName, date } of dates) {
    if (organization !== id || date > openingDate) continue
    if (Object.hasOwn(separate, publishedName)) {
      otherMembers[separate[publishedName]] = date
      continue
    }
    const member = countryId(publishedName)
    if (memberSince.has(member)) throw new Error('Duplicate membership ' + id + '/' + member)
    memberSince.set(member, date < effectiveSince ? effectiveSince : date)
  }
  if (memberSince.size !== expected) throw new Error(id + ' has ' + memberSince.size + ' dated members, expected ' + expected)
  const members = [...memberSince.keys()].sort()
  return {
    id, name, effectiveSince, source, governance, members, memberSince: sorted(memberSince), ...extra,
    ...(Object.keys(otherMembers).length && { otherMembers: sorted(Object.entries(otherMembers)) }),
  }
}

function organization(id, name, effectiveSince, source, governance, roster, expected, extra = {}) {
  const members = roster.trim().split(/\s+/).sort()
  if (new Set(members).size !== expected || members.length !== expected || members.some(member => !knownIds.has(member)))
    throw new Error('Unexpected opening roster for ' + id)
  return { id, name, effectiveSince, source, governance, members, ...extra }
}

if (Object.keys(otherWtoMembers).length !== 3) throw new Error('Expected three separately represented WTO members.')
const organizations = [
  datedOrganization('UN', 'United Nations', '1945-10-24', 'un1999',
    'The General Assembly represents the membership. The Security Council has five permanent and ten elected members.', 187, {
      restrictions: { SRB: { status: 'General Assembly participation barred', since: '1992-09-22', source: 'unYugoslavia' } },
    }, { Yugoslavia: 'Yugoslavia' }),
  datedOrganization('WTO', 'World Trade Organization', '1995-01-01', 'wto1999',
    'The Ministerial Conference and General Council oversee the trade agreements.', 132, {
      otherMembers: sorted(Object.entries(otherWtoMembers)),
    }),
  datedOrganization('OAS', 'Organization of American States', '1951-12-13', 'oasCharter',
    'Member states are represented in the General Assembly and Permanent Council.', 35, {
      restrictions: { CUB: { status: 'Government excluded from participation', since: '1962-01-31', source: 'oasCuba' } },
    }),
  datedOrganization('OECD', 'Organisation for Economic Co-operation and Development', '1961-09-30', 'oecdConvention',
    'Members are represented in the Council, which directs the work of the committees.', 29),
  organization('OSCE', 'Organization for Security and Co-operation in Europe', '1975-08-01', 'osceIstanbul',
    'The Permanent Council conducts regular consultations. Decisions are generally taken by consensus.',
    `ALB AND ARM AUT AZE BEL BGR BIH BLR CAN CHE CYP CZE DEU DNK ESP EST FIN FRA GBR GEO GRC HRV HUN IRL ISL ITA
     KAZ KGZ LIE LTU LUX LVA MCO MDA MKD MLT NLD NOR POL PRT ROU RUS SMR SVK SVN SWE TJK TKM TUR UKR USA UZB VAT`, 54, {
      restrictions: { SRB: { status: 'Participation suspended', since: '1992-07-08', source: 'osceYugoslavia' } },
      supportingSources: ['osceParticipants'],
    }),
  organization('OPEC', 'Organization of the Petroleum Exporting Countries', '1960-09-14', 'opec1999',
    'The Conference sets policy and member governments are represented on the Board of Governors.',
    'ARE DZA IDN IRN IRQ KWT LBY NGA QAT SAU VEN', 11),
]
writeFileSync(output, JSON.stringify({ opening: openingDate, sources, organizations }, null, 2) + '\n')
console.log(organizations.map(({ id, members, otherMembers }) => id + ' ' + (members.length + Object.keys(otherMembers ?? {}).length)).join(', '))
