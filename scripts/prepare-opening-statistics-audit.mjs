import { accounts, accountSource } from './opening-estimates.mjs'
import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { openingRegionalTotals } from './opening-regional-totals.mjs'
import { readCensusLabor } from './opening-census-labor.mjs'

const [input, output = 'data/catalogs/opening-statistics-audit-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the World Bank comparison inputs.')

const year = 2000
const indicators = {
  population: 'SP.POP.TOTL', area: 'AG.LND.TOTL.K2', gdp: 'NY.GDP.MKTP.CD',
  unemployment: 'SL.UEM.TOTL.ZS', nationalUnemployment: 'SL.UEM.TOTL.NE.ZS',
  laborForce: 'SL.TLF.TOTL.IN', consumption: 'NE.CON.PCAP.PP.CD', gdpPpp: 'NY.GDP.PCAP.PP.CD',
  schoolNet: 'SE.SEC.NENR', schoolGross: 'SE.SEC.ENRR', health: 'SH_UHC_SCI',
  industry: 'NV.IND.TOTL.ZS', exchange: 'PA.NUS.FCRF',
}
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const fingerprint = bytes => createHash('sha256').update(bytes).digest('hex')
const sources = {}
const values = {}
for (const [key, indicator] of Object.entries(indicators)) {
  const bytes = readFileSync(resolve(input, key + '.json'))
  const [metadata, entries] = JSON.parse(bytes.toString('utf8'))
  if (!Array.isArray(entries) || entries.length !== metadata.total ||
      entries.some(row => row.date !== String(year) || row.indicator.id !== indicator))
    throw new Error('Unexpected World Development Indicators extract for ' + key)
  sources[key] = {
    name: entries[0].indicator.value,
    url: 'https://data.worldbank.org/indicator/' + indicator,
    year,
    sourceUpdated: metadata.lastupdated,
    sha256: fingerprint(bytes),
  }
  values[key] = new Map(entries.filter(row => Number.isFinite(row.value))
    .map(row => [row.countryiso3code, row.value]))
}
const satisfactionPath = 'data/catalogs/life-satisfaction-2000.json'
const satisfaction = read(satisfactionPath)
const lifeSurvey = {
  name: 'World Database of Happiness · Trends in Nations and States of Nations',
  url: 'https://worlddatabaseofhappiness.eur.nl/related-sources/',
  sha256: fingerprint(readFileSync(satisfactionPath)),
}
sources.annualLifeSatisfaction = { ...lifeSurvey, year }
sources.periodLifeSatisfaction = { ...lifeSurvey, period: '2000s' }
sources.taiwan = {
  name: 'Taiwan Directorate-General of Budget, Accounting and Statistics · 2000 labor survey and national accounts',
  url: 'https://ws.dgbas.gov.tw/public/attachment/272016123171.pdf#page=2',
  year,
}
const debtPath = resolve(input, 'debt.json')
const publicDebt = read(debtPath).values.GGXWDG_NGDP
sources.debt = {
  name: 'IMF World Economic Outlook · Gross general government debt as a share of GDP',
  url: 'https://www.imf.org/external/datamapper/GGXWDG_NGDP@WEO',
  year,
  sha256: fingerprint(readFileSync(debtPath)),
}

const worldPath = 'data/scenarios/00-world.json'
const world = read(worldPath)
const history = read('data/catalogs/world-2000-profile.json')
const baseRates = new Map(world.currencies.map(currency => [currency.id, currency.unitsPerDollar]))
const roster = new Map(world.countries.map(country => [country.id, country]))
const totals = openingRegionalTotals(world, history)
const { nationalLabor, regionalReferences } = read('data/catalogs/opening-regional-evidence-2000.json')

const aliases = { PSX: 'PSE', KOS: 'XKX' }
const flagCodes = { PSX: 'ps', KOS: 'xk', COK: 'ck', NIU: 'nu' }
const clamp = (value, min, max) => Math.min(max, Math.max(min, value))
const rounded = value => Number(value.toPrecision(10))
const worldConsumption = values.consumption.get('WLD')
if (!(worldConsumption > 0)) throw new Error('World PPP household consumption is missing.')

function compare(opening, comparison, method) {
  if (!Number.isFinite(opening)) return { quality: 'Opening value unavailable' }
  if (!comparison) return { opening: rounded(opening), quality: 'No matching period observation in this extract', method }
  const [source, reference] = comparison
  const matches = Math.abs(opening - reference) <= Math.max(1e-8, Math.abs(reference) * 0.00005)
  return {
    opening: rounded(opening), reference: rounded(reference), source,
    quality: matches ? 'Matches period reference' : 'Differs from period reference', method,
  }
}

sources.unsd = accountSource
const countries = {}
for (const id of Object.keys(history.nuclearPolicies).sort()) {
  const country = roster.get(id)
  const code = aliases[id] ?? id
  const value = field => values[field].get(code)
  const ref = (field, transform = number => number) => value(field) === undefined ? undefined : [field, transform(value(field))]
  const model = totals.get(id)
  const census = readCensusLabor(id, nationalLabor?.[id] ?? regionalReferences[id])
  if (census) sources[census.sourceId] = census.source
  const debtReference = publicDebt[code]?.[year]
  const employment = number => clamp(1 - number / 100, 0.05, 1)
  const rate = number => clamp(number / 100, 0, 1)
  const flag = flagCodes[id] ?? country.flag
  const annual = satisfaction.annual[flag]
  const period = satisfaction.period[flag]
  const happiness = annual > 0 ? ['annualLifeSatisfaction', annual * 10] :
    period > 0 ? ['periodLifeSatisfaction', period * 10] : undefined

  countries[id] = {
    roster: model.memberIds,
    population: compare(model.population, ref('population') ?? (id === 'TWN' ? ['taiwan', 22_277_000] : undefined), 'Sum of modeled regions'),
    areaKm2: compare(model.areaKm2, ref('area'), 'Sum of modeled land areas'),
    annualOutputUsd: compare(model.annualOutputUsd, accounts[id] ? ['unsd', accounts[id].gdp] : ref('gdp') ?? (id === 'TWN' ? ['taiwan', 330_725_000_000] : undefined), 'Annualized opening output at scenario exchange rates'),
    employment: compare(model.employment, census?.employment !== undefined ? [census.sourceId, census.employment] :
      ref('unemployment', employment) ?? ref('nationalUnemployment', employment) ??
      (id === 'TWN' ? ['taiwan', employment(2.99)] : undefined), 'Total employed divided by the combined labor force'),
    laborForceShare: compare(model.laborForceShare, census ? [census.sourceId, census.laborForceShare] : value('population') > 0 ?
      ref('laborForce', number => clamp(number / value('population'), 0.05, 0.85)) :
      id === 'TWN' ? ['taiwan', clamp(9_784_000 / 22_277_000, 0.05, 0.85)] : undefined, 'Labor force divided by population'),
    purchasingPower: compare(model.purchasingPower, ref('consumption', number => 100 * number / worldConsumption),
      'Population-weighted household consumption index' + (value('gdpPpp') > 0 ? ' with PPP GDP available as a model input' : '')),
    satisfaction: compare(model.satisfaction, happiness, 'Population-weighted satisfaction on a 0–100 scale'),
    educationCoverage: compare(model.educationCoverage, ref('schoolNet', rate) ?? ref('schoolGross', rate), 'Population-weighted secondary enrollment proxy'),
    healthCoverage: compare(model.healthCoverage, ref('health', rate), 'Population-weighted WHO essential service coverage proxy'),
    industrialShare: compare(model.industrialShare, ref('industry', number => clamp(number / 100, 0, 0.97)), 'Population-weighted opening industry share'),
    exchangeRate: compare(history.currencies[id].unitsPerDollar ?? baseRates.get(country.currencyId), ref('exchange'),
      'Opening scenario units per US dollar. Historical units can differ after currency conversion.'),
    debtShare: compare(model.debtUsd / model.annualOutputUsd, Number.isFinite(debtReference) ? ['debt', debtReference / 100] : undefined,
      'Opening gross public debt divided by annualized scenario output'),
  }
}

writeFileSync(output, JSON.stringify({
  opening: world.start,
  method: 'Comparisons with published period references retrieved on 9 and 13 December 2026. Source revisions and territorial coverage affect comparisons.',
  scenarioSha256: fingerprint(readFileSync(worldPath, 'utf8').replace(/^\uFEFF/, '').replaceAll('\r\n', '\n')),
  sources,
  countries,
}) + '\n')
console.log('Compared opening statistics for ' + Object.keys(countries).length + ' modeled governments.')
