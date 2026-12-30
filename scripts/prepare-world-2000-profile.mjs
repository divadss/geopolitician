import { createHash } from 'node:crypto'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { readCsv } from './data-csv.mjs'
import { writeOpeningProfile } from './opening-profile.mjs'
import { openingExchange } from './opening-estimates.mjs'
import { applyTerritorialFlags, flagSpriteDocument, readFlagSymbols, sanitizeFlag } from './opening-flag-assets.mjs'
import { applyMonetaryEvidence } from './opening-monetary-evidence.mjs'
import { applyOpeningOrganizations } from './opening-organizations.mjs'
import { applyOpeningNptEvidence } from './opening-npt-evidence.mjs'
import { crimeanRegions, ukraineConstitution } from './crimea-opening.mjs'
import {
  assurances, currencyRevisions, euroCash, euroConversion, federalOwners, localCurrency, monetaryUnions,
  openingDate, openingPegs, openingTerritories, organizations, regionalFlags, regionNames, religionAliases,
} from './world-2000-policy.mjs'

const [input, output = 'data/catalogs/world-2000-profile.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the historical inputs directory. See docs/DATA.md.')

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const at = name => resolve(input, name)
const sha256 = value => createHash('sha256').update(value).digest('hex')
const world = read('data/scenarios/00-world.json')
const fixedRoutes = read('data/fixtures/world-start.json').energyLinks
const atlas = read('web/public/maps/atlas.json')
const currencyData = read(at('cldr.json')).supplemental.currencyData
const terrain = read(at('terrain.json'))
const flagInputs = read('data/catalogs/flags-2000-input.json')
const spritePath = 'web/public/flags/catalog.svg'
const baseSymbols = readFlagSymbols(readFileSync(spritePath, 'utf8').split('<!-- Historical opening variants -->', 1)[0])
const spriteSymbols = new Map(baseSymbols)
const countryIds = new Set(world.countries.filter(country => !federalOwners[country.id]).map(country => country.id))
const byCurrency = new Map(world.currencies.map(currency => [currency.id, currency]))
const byCountry = new Map(world.countries.map(country => [country.id, country]))
const englishCurrency = new Intl.DisplayNames('en', { type: 'currency' })
const sources = {}

function source(id, name, url, version, license = 'Public factual records', archive) {
  sources[id] = { name, url, version, license, ...(archive && { sha256: sha256(readFileSync(at(archive))) }) }
}

source('atlas', 'Natural Earth', 'https://www.naturalearthdata.com/', 'v5 reference atlas', 'Public domain')
source('flags', 'Flag Icons', 'https://github.com/lipis/flag-icons/tree/v7.5.0', '7.5.0', 'MIT')
source('flagHistory', 'Wikimedia Commons historical variants', 'https://commons.wikimedia.org/wiki/Data:FlagsData.tab', 'Retrieved 2026-12-09', 'Per-file notices on linked file pages')
source('czRegions', 'Czech Statistical Office', 'https://csu.gov.cz/docs/107516/272ebe87-b614-4ed4-2d20-69721c05eca1/01_uzemi.pdf', 'Changes in territorial organization in 2000')
source('yugoslavia', 'UN Security Council Resolution 1244', 'https://digitallibrary.un.org/record/274488', '1999')
source('sudan', 'UN Mission in Sudan historical account', 'https://peacekeeping.un.org/sites/default/files/past/unmis/background.shtml', 'Civil war chronology')
source('kosovo', 'UN Interim Administration Mission in Kosovo', 'https://peacekeeping.un.org/en/factsheet/unmik', '1999 opening mandate')
source('timor', 'UN Security Council Resolution 1272', 'https://digitallibrary.un.org/record/291410', '1999')
source('sahara', 'UN decolonization register', 'https://www.un.org/dppa/decolonization/en/nsgt/western-sahara', 'Western Sahara')
source('palestine', 'Israeli-Palestinian Interim Agreement', 'https://peacemaker.un.org/en/node/9436', '1995')
source('taiwan', 'UN General Assembly Resolution 2758', 'https://digitallibrary.un.org/record/192054', '1971')
source('lawak', 'Philippines Presidential Decree No. 1596', 'https://elibrary.judiciary.gov.ph/thebookshelf/showdocs/26/54412', '1978')
sources.ukraineConstitution = ukraineConstitution
source('freeAssociation', 'New Zealand Ministry of Foreign Affairs and Trade', 'https://www.mfat.govt.nz/en/countries-and-regions/australia-and-pacific', 'Pacific constitutional relationships')
source('cldr', 'Unicode CLDR currency timelines', 'https://github.com/unicode-org/cldr-json/tree/48.0.0', '48.0.0', 'Unicode License v3', 'cldr.json')
source('exchange', 'International Monetary Fund · Exchange arrangements and anchors', 'https://www.elibrary.imf.org/view/book/9781557758439/back-1.xml', 'As of 31 December 1999')
source('euro', 'European Central Bank · Economic and Monetary Union', 'https://www.ecb.europa.eu/ecb/history-arts-culture/history/emu/html/index.en.html', 'Initial 1999 membership')
source('euroConversion', 'Council Regulation (EC) No 2866/98', 'https://eur-lex.europa.eu/eli/reg/1998/2866/oj/eng', 'Article 1, irrevocable conversion rates')
source('eccb', 'Eastern Caribbean Central Bank Agreement', 'https://www.eccb-centralbank.org/viewPDF/documents/2022-05-13-07-32-13-ECCB-Agreement---31-Jan-2016.pdf', '1983 agreement')
source('bceao', 'Central Bank of West African States', 'https://www.bceao.int/en/content/history-west-african-monetary-union', 'History of the West African Monetary Union')
source('beac', 'Bank of Central African States', 'https://www.beac.int/beac/la-beac/historique-de-la-beac/', 'History of the Bank')
source('snb', 'Swiss National Bank', 'https://www.snb.ch/en/the-snb/mandates-goals/monetary-policy', 'Swiss franc area')
source('microstates', 'European Central Bank · Monetary arrangements with third countries', 'https://www.bancaditalia.it/pubblicazioni/bollettino-bce/bol-bce-2006/mb200604en.pdf?language_id=1#page=95', 'April 2006 retrospective')
source('cma', 'Reserve Bank of South Africa · Common Monetary Area', 'https://www.resbank.co.za/en/home/what-we-do/financial-surveillance', 'National currencies and rand circulation')
source('timorCurrency', 'UNTAET regulations and public information', 'https://peacekeeping.un.org/sites/default/files/past/etimor/DB/br2401.htm', 'January 2000 records identify prior rupiah use')
source('kosovoCurrency', 'UNMIK Regulation 1999/4', 'https://unmik.unmissions.org/regulations', 'Currency Permitted for Use in Kosovo')
source('palestineCurrency', 'Palestine Monetary Authority', 'https://www.pma.ps/en/About-PMA/About-PMA', 'Paris Protocol monetary arrangements')
source('eu', 'Council of the European Union enlargement timeline', 'https://www.consilium.europa.eu/en/policies/how-enlargement-works/timeline-accession-eu-member-states/', '1995 enlargement')
source('nato', 'NATO member countries', 'https://www.nato.int/en/about-us/organization/nato-member-countries', '1949–1999 accessions')
source('natoTreaty', 'North Atlantic Treaty', 'https://www.nato.int/cps/en/natohq/official_texts_17120.htm', '1949 treaty')
source('asean', 'ASEAN membership chronology', 'https://asean.org/about-asean/', '1967–1999 accessions')
source('efta', 'EEA Joint Committee Annual Report', 'https://www.efta.int/sites/default/files/media/documents/eea/eea-institutions/joint-committee-annual-report-1995.pdf', '1995')
source('mercosur', 'MERCOSUR Treaty of Asunción', 'https://www.mercosur.int/documentos-y-normativa/textos-fundacionales/', '1991 founding agreement')
source('oau', 'African Union membership chronology', 'https://www.au.int/en/AU_Member_States', 'OAU accessions through 1999')
source('apec', 'APEC history', 'https://www.apec.org/who-we-are', '1998 expansion to 21 economies')
source('gcc', 'Gulf Cooperation Council · Founding Day', 'https://www.gcc-sg.org/en/AboutUs/Pages/FoundingDay.aspx', '1981 charter')
source('saarc', 'SAARC Secretariat · founding members', 'https://www.saarc-sec.org/', '1985 charter')
source('npt', 'United Nations Yearbook · Disarmament', 'https://digitallibrary.un.org/record/460783/files/671236-EN.pdf#page=490', '1999 reporting year')
source('nptNz', 'New Zealand Treaties Online', 'https://www.treaties.mfat.govt.nz/search/details/t/671/805', '1970 NPT territorial application')
source('security1995', 'United Nations · Statement on security assurances', 'https://digitallibrary.un.org/record/188020/files/NPT_CONF.1995_26-EN.pdf#page=2', '5 April 1995, paragraph 1')
source('disarmament1998', 'United Nations · Conference on Disarmament', 'https://digitallibrary.un.org/record/260408/files/CD_PV.801-EN.pdf#page=5', 'Parliamentary declaration of 4 August 1998')
source('warheads1999', 'Kristensen and Norris · Global nuclear weapons inventories, 1945–2013', 'https://www.tandfonline.com/doi/pdf/10.1177/0096340213501363#page=5', 'Figure 2, military stockpiles in 1999, used for 1 January 2000')
source('p5Assurances', 'UN Security Council Resolution 984', 'https://main.un.org/securitycouncil/sites/default/files/en/sc/repertoire/93-95/Chapter%208/GENERAL%20ISSUES/93-95_8-30-P5%20SECURITY%20ASSURANCES.pdf', '1995')
source('budapest', 'United Nations General Assembly · Budapest Memoranda', 'https://digitallibrary.un.org/record/169471/files/A_49_765_S_1994_1399-EN.pdf', 'A/49/765 and S/1994/1399, 1994')
source('japanTreaty', 'Japan Ministry of Foreign Affairs · Treaty of Mutual Cooperation and Security', 'https://www.mofa.go.jp/region/n-america/us/q&a/ref/1.html', '1960')
source('koreaTreaty', 'United Nations Treaty Series · Mutual Defense Treaty', 'https://treaties.un.org/doc/Publication/UNTS/Volume%20238/v238.pdf', 'Volume 238')
source('religion', 'Maoz and Henderson · World Religion Project', 'https://correlatesofwar.org/data-sets/world-religion-data/', '1.1 national, 2000 row', 'COW citation and free-access conditions', 'religion.csv')
source('religionCook', 'Cook Islands National Statistics Office', 'https://microdata.pacificdata.org/index.php/catalog/116/variable/V417', '2001 Census')
source('religionNiue', 'Pacific Community · Niue Population Profile', 'https://www.spc.int/DigitalLibrary/Get/zbeyn#page=69', '1997 resident census')
source('religionTimor', 'Timor-Leste report to UN human rights bodies', 'https://digitallibrary.un.org/record/605417/files/HRI_CORE_TLS_2007-EN.pdf#page=177', '1990 census reconstruction')
source('religionKosovo', 'World Bank · Kosovo Living Standards Measurement Survey', 'https://documents1.worldbank.org/curated/en/652541468753290978/pdf/Main-report.pdf#page=41', '2000 survey used as a broad proxy')
source('religionPalestine', 'Palestinian Central Bureau of Statistics', 'https://www.pcbs.gov.ps/Downloads/book1354.pdf#page=155', '1997 census benchmark')
source('religionVatican', 'Vatican City State · Population', 'https://www.vaticanstate.va/en/state-and-government/general-informations/population.html', 'Administrative description')
source('terrain', 'SRTM15+ elevation through GMT Earth Relief', 'https://www.generic-mapping-tools.org/remote-datasets/earth-relief.html', 'GMT 06m pixel grid', 'Public source with attribution')
sources.terrain.sha256 = terrain.sha256
source('transport', 'Period civil transport catalog', '../catalogs/transport-2000.json', 'Opening-era published transport inventories', 'See transport source groups')

function currencyProfile(country) {
  const { id, name, flag, currencyId } = country
  const union = monetaryUnions.find(item => item.members.includes(id))
  const revision = currencyRevisions[id]
  const code = revision?.historicalCode ?? union?.id ?? currencyId
  const activeId = revision?.virtual ? 'SIM-' + id : code
  const original = byCurrency.get(currencyId)
  const euroRatio = euroConversion[code]
  const [anchor, ratio] = openingPegs[union?.id ?? id] ?? (euroRatio ? ['EUR', euroRatio] : [])
  let exchange = openingExchange[id] ?? byCurrency.get(code)?.unitsPerDollar ?? original.unitsPerDollar
  if (id === 'MDG') exchange = original.unitsPerDollar * 5
  if (anchor) exchange = byCurrency.get(anchor).unitsPerDollar * ratio
  const originalName = byCurrency.get(code)?.name
  const historicalName = originalName && originalName !== code ? originalName : englishCurrency.of(code)
  const dateRows = currencyData.region[flag.toUpperCase()] ?? []
  const cldrMatch = dateRows.some(row => row[code] && (row[code]._from ?? '') <= openingDate &&
    (row[code]._to ?? '9999') >= openingDate && row[code]._tender !== 'false')
  const authority = union?.authority ?? localCurrency[id] ??
    (revision?.virtual ? name + ' monetary authority' : 'Monetary authority of ' + name)
  const cash = revision?.cash ?? (euroCash[id] ? [euroCash[id]] : [code])
  const minorUnits = Number(currencyData.fractions[code]?._digits ?? currencyData.fractions.DEFAULT._digits)
  return {
    historicalCode: code, historicalName, activeName: revision?.virtual ?? historicalName,
    authority, regime: union || euroRatio ? 'Shared monetary policy' : revision?.virtual ? 'Independent scenario authority' :
      anchor ? 'National issuer · fixed exchange rate' : 'National monetary policy',
    quality: revision?.quality ?? (cldrMatch || union ? 'Dated historical assignment' :
      revision ? 'Documented reconstruction' : 'Opening assignment to review'),
    source: revision?.source ?? union?.source ?? 'cldr', activeId, unitsPerDollar: exchange, cash, minorUnits,
    ...(anchor && { peg: { anchor, ratio, ...(euroRatio && { sharesPolicyRate: true }) }, pegSource: euroRatio ? 'euroConversion' : 'exchange' }),
    ...(revision?.virtual && { deviation: (euroRatio
      ? 'The accounting unit retains its irrevocable conversion ratio and shares the euro policy rate.'
      : 'The simulation uses an independent accounting currency.') + ' Historical circulation: ' + cash.join(', ') + '.' }),
  }
}

const historicalSymbols = []
for (const [id, flag] of Object.entries(flagInputs)) {
  if (flag.from > openingDate || flag.until && flag.until <= openingDate) throw new Error('Opening flag outside period ' + id)
  const variant = sanitizeFlag(readFileSync(at(id + '.svg'), 'utf8'), id)
  spriteSymbols.set(id, variant)
  historicalSymbols.push(variant)
}

function identity(id, override = {}, defaultFlag = '') {
  const flag = override.flag ?? defaultFlag
  const symbol = spriteSymbols.get(flag)
  const variant = flagInputs[flag]
  if (flag && !symbol) throw new Error('No local flag asset ' + flag + ' for ' + id)
  return {
    status: 'Sovereign government', source: 'atlas', ...override,
    ...(flag && { flag }), flagStatus: override.flagStatus ?? (variant ? 'Dated variant' : flag ? 'Reference flag' : 'Unverified or unavailable'),
    ...(symbol && { flagHash: sha256(symbol), flagSource: variant
      ? 'https://commons.wikimedia.org/wiki/File:' + encodeURIComponent(variant.file.replaceAll(' ', '_'))
      : 'https://github.com/lipis/flag-icons/blob/v7.5.0/flags/4x3/' + flag + '.svg' }),
    ...(variant && { flagValidFrom: variant.from, flagHistoricalUntil: variant.until, flagEvidence: variant.evidence }),
  }
}

const territories = {}
for (const country of world.countries) {
  const variant = country.flag + '-2000'
  territories[country.id] = identity(country.id, {
    ...(openingTerritories[country.id] ?? {}), ...(flagInputs[variant] && { flag: variant }),
    ...(country.id === 'AFG' && { flagStatus: 'Disputed variant' }),
    ...(federalOwners[country.id] && { flag: federalOwners[country.id] === 'SRB' ? 'rs-2000' : 'sd', flagStatus: 'Administering flag' }),
  }, country.flag)
  for (const region of country.regions) {
    if (region.id === country.id) continue
    const regionFlag = regionalFlags[region.id]
    territories[region.id] = identity(region.id, {
      status: regionFlag ? 'Dependent or autonomous territory' : 'First-level region',
      sovereign: federalOwners[country.id] ?? country.id,
      source: region.id.startsWith('CZ-') && regionNames[region.id] ? 'czRegions' : 'atlas',
      ...(regionNames[region.id] && { name: regionNames[region.id] }),
      ...(region.id === 'PGA' && {
        status: 'Disputed territory', administration: 'Philippine administration (Kalayaan, Palawan)', source: 'lawak',
      }),
      ...crimeanRegions[region.id],
    }, spriteSymbols.has(regionFlag) ? regionFlag : '')
  }
}
for (const territory of atlas.territories) territories[territory.id] = identity(territory.id, { status: 'Geographic area' })
for (const [id, flag] of Object.entries({ UN: 'un', EU: 'eu', NATO: 'nato' })) {
  territories[id] = identity(id, { status: 'International organization', source: id === 'UN' ? 'un1999' : id.toLowerCase(), flag })
}

const recognized = new Set(['USA', 'RUS', 'GBR', 'FRA', 'CHN'])
const demonstrated = new Set(['IND', 'PAK'])
const outside = new Set(['IND', 'PAK', 'ISR', 'CUB'])
const noIndependentStatus = new Set(['KOS', 'TLS', 'SAH', 'PSX', 'COK', 'NIU'])
const nzTreatyAreas = new Set(['COK', 'NIU'])
const nuclearPolicies = Object.fromEntries([...countryIds].map(id => [id, {
  publicStatus: recognized.has(id) ? 'Declared nuclear-weapon state' : demonstrated.has(id) ? 'Publicly demonstrated nuclear capability' :
    id === 'ISR' ? 'Public policy of ambiguity' : id === 'PRK' ? 'Capability unconfirmed at the opening date' :
    noIndependentStatus.has(id) ? 'No separate public policy' : 'No declared independent nuclear capability',
  nptStatus: recognized.has(id) ? 'Party · nuclear-weapon state' : outside.has(id) ? 'Outside the treaty' :
    id === 'TWN' ? 'Continues to observe treaty commitments' : id === 'SRB' ? 'Disputed succession position' :
    nzTreatyAreas.has(id) ? 'Treaty applies through New Zealand' : noIndependentStatus.has(id) ? 'No separate treaty participation' : id === 'PRK' ?
      'Party · withdrawal notice suspended' : 'Party · non-nuclear-weapon state',
  confidence: ['ISR', 'PRK', 'SRB', 'TWN'].includes(id) ? 'Qualified' : 'Dated public record', source: nzTreatyAreas.has(id) ? 'nptNz' : 'npt',
}]))

// Dated public undertakings. A missing record makes no assertion about first use.
nuclearPolicies.CHN.noFirstUse = { on: '1995-04-05', source: 'security1995' }
nuclearPolicies.IND.noFirstUse = { on: '1998-08-04', source: 'disarmament1998' }

// Use only the last complete pre-opening year. National stockpiles include reserves
// and exclude retired warheads. A count does not change a public declaration.
const openingWarheads = { USA: 10685, RUS: 13188, GBR: 240, FRA: 450, CHN: 232, ISR: 70, IND: 8, PAK: 8 }
for (const [id, count] of Object.entries(openingWarheads)) {
  nuclearPolicies[id].warheads = { count, on: openingDate, source: 'warheads1999' }
}

const religionColumns = {
  Christianity: ['chrstgenpct'], Islam: ['islmgenpct'], Hinduism: ['hindgenpct'],
  Buddhism: ['budgenpct'], Judaism: ['judgenpct'], Sikhism: ['sikhgenpct'],
  Unaffiliated: ['nonreligpct'], 'Traditional and other religions': [
    'zorogenpct', 'shntgenpct', 'bahgenpct', 'taogenpct', 'jaingenpct', 'confgenpct', 'syncgenpct', 'anmgenpct', 'othrgenpct',
  ],
}
const ambiguousReligionCodes = { 225: 'CHE', 305: 'AUT', 349: 'SVN', 572: 'SWZ' }
const religions = {}
for (const row of readCsv(at('religion.csv')).filter(row => row.year === '2000')) {
  const id = ambiguousReligionCodes[row.state] ?? religionAliases[row.name] ?? row.name
  if (!countryIds.has(id) || Number(row.pop) <= 0) continue
  if (religions[id]) throw new Error('Duplicate religious composition for ' + id)
  const shares = Object.fromEntries(Object.entries(religionColumns).map(([name, columns]) =>
    [name, columns.reduce((total, column) => total + Math.max(0, Number(row[column]) || 0), 0)]).filter(([, share]) => share > 0))
  const total = Object.values(shares).reduce((sum, share) => sum + share, 0)
  if (!total) continue
  const quality = 'Historical reconstruction · ' + (row.reliabilevel?.toLowerCase() ?? 'unrated') +
    (total > 1.005 ? '; overlapping affiliations normalized' : '')
  religions[id] = { year: 2000, quality, source: 'religion', shares: Object.fromEntries(Object.entries(shares).map(([name, share]) =>
    [name, Math.round(10000 * share / Math.max(1, total)) / 10000])) }
}

for (const [id, sourceId, quality, shares] of [
  ['COK', 'religionCook', 'Opening approximation · 2001 census', { Christianity: 0.902, Unaffiliated: 0.03, 'Traditional and other religions': 0.042 }],
  ['NIU', 'religionNiue', 'Historical census · 1997', { Christianity: 0.8458, Unaffiliated: 0.0369, 'Traditional and other religions': 0.0364 }],
  ['TLS', 'religionTimor', 'Estimated from the 1990 census and early independence reporting', { Christianity: 0.95, Islam: 0.02, 'Traditional and other religions': 0.02 }],
  ['KOS', 'religionKosovo', 'Model estimate based on 2000 survey and community composition', { Islam: 0.88, Christianity: 0.1, 'Traditional and other religions': 0.01 }],
  ['PSX', 'religionPalestine', 'Model estimate benchmarked to the 1997 census', { Islam: 0.982, Christianity: 0.016 }],
  ['VAT', 'religionVatican', 'Model estimate for a predominantly Catholic resident population', { Christianity: 0.99 }],
  ['SAH', 'sahara', 'Low-confidence model estimate for the disputed administration', { Islam: 0.98 }],
]) {
  if (!religions[id]) religions[id] = { year: 2000, quality, source: sourceId, shares }
}

const p5Assurance = {
  name: 'UN Security Council Resolution 984', kind: 'Conditional security assurances',
  since: '1995-04-11', providers: [...recognized],
  recipients: Object.entries(nuclearPolicies)
    .filter(([, policy]) => policy.nptStatus.startsWith('Party · non-nuclear') || policy.nptStatus.includes('withdrawal notice'))
    .map(([id]) => id), source: 'p5Assurances',
}

const profile = {
  date: openingDate,
  currencies: Object.fromEntries([...countryIds].map(id => [id, currencyProfile(byCountry.get(id))])),
  territories,
  organizations: organizations.map(([id, name, effectiveSince, members, source, governance]) =>
    ({ id, name, effectiveSince, members: [...members].sort(), source, governance })),
  assurances: [...assurances, p5Assurance],
  nuclearPolicies,
  religions,
  terrain: terrain.profiles,
  sources,
  authoredEnergyRoutes: world.energyLinks.filter(link => fixedRoutes.some(fixed =>
    link.toRegionId === fixed.toRegionId && link.monthlyUnits === fixed.monthlyUnits &&
    byCountry.get(fixed.fromRegionId)?.regions.some(region => region.id === link.fromRegionId)))
    .map(link => link.fromRegionId + '/' + link.toRegionId),
}
const financialOrganizations = read('data/catalogs/financial-organizations-2000.json')
if (financialOrganizations.opening !== openingDate) throw new Error('Invalid opening financial organizations date.')
Object.assign(profile.sources, financialOrganizations.sources)
profile.organizations.push(...financialOrganizations.organizations)
applyOpeningOrganizations(profile)
applyOpeningNptEvidence(profile)

if (process.argv.includes('--check-inputs')) {
  for (const name of Object.keys(flagInputs)) if (!existsSync(at(name + '.svg'))) throw new Error('Missing opening flag ' + name)
}
applyTerritorialFlags(profile, 'data/catalogs/territorial-flags-2000.json', 'web/public/flags/territorial.svg')
applyMonetaryEvidence(profile)
writeOpeningProfile(output, profile)
writeFileSync(spritePath, flagSpriteDocument(baseSymbols.values(), historicalSymbols))
console.log('Prepared ' + countryIds.size + ' governments, ' + Object.keys(religions).length + ' religion profiles and ' +
  profile.organizations.length + ' organizations.')
