import { readFileSync } from 'node:fs'
import path from 'node:path'

const clamp = (value, min, max) => Math.min(max, Math.max(min, value))
const round = value => Number(value.toPrecision(10))
const safeRatio = (part, total) => Number.isFinite(part) && total > 0 ? part / total : undefined
const averageIncomeTax = {
  AUS: 26.6, AUT: 12.9, BEL: 29, CAN: 19.2, CHE: 11.3, CHL: 0, COL: 0, CZE: 10, DEU: 22.7, DNK: 32.5,
  ESP: 13.5, EST: 21.9, FIN: 26.9, FRA: 15.7, GBR: 17.4, GRC: 5.7, HUN: 23.2, IRL: 24.1, ISL: 25.3,
  ISR: 18, ITA: 19.9, JPN: 6.4, KOR: 2.2, LTU: 25.8, LUX: 17, LVA: 18.9, MEX: 1, NLD: 9.6,
  NOR: 22.9, NZL: 19.4, POL: 6.6, PRT: 11.4, SVK: 8.2, SVN: 13.5, SWE: 26.7, TUR: 14.7, USA: 17.3,
}
const standardVat = {
  AUT: 20, BEL: 21, CAN: 7, CZE: 22, DEU: 16, DNK: 25, ESP: 16, FIN: 22, FRA: 20.6, GBR: 17.5,
  GRC: 18, HUN: 25, IRL: 21, ISL: 24.5, ITA: 20, JPN: 5, KOR: 10, LUX: 15, MEX: 15,
  NLD: 17.5, NOR: 23, NZL: 12.5, POL: 22, PRT: 17, SWE: 25, CHE: 7.5, TUR: 17,
}

function readPolicyRates(input) {
  const csv = readFileSync(path.join(input, 'bis.csv'), 'utf8').trim().split(/\r?\n/)
  const split = line => line.split(/,(?=(?:[^"]*"[^"]*")*[^"]*$)/)
  const columns = split(csv[0])
  const [area, period, value] = ['REF_AREA', 'TIME_PERIOD', 'OBS_VALUE'].map(name => columns.indexOf(name))
  if (Math.min(area, period, value) < 0) throw new Error('Missing columns in the BIS policy-rate data')
  const rates = new Map()
  for (const line of csv.slice(1)) {
    const row = split(line)
    if (row[period] === '1999-12' && row[value]?.trim() && Number.isFinite(Number(row[value]))) {
      rates.set(row[area], Number(row[value]))
    }
  }
  if (!rates.has('XM') || !rates.has('US')) throw new Error('Missing opening BIS policy rates')
  rates.set('JP', 0)
  return rates
}

export function nationalStatistics(input, atlas, indicator, distance, aliases, flags, supplements) {
  const series = [
    'population', 'area', 'gdp', 'industry', 'unemployment', 'nationalUnemployment', 'laborForce', 'consumption',
    'gdpPpp', 'lifeExpectancy', 'schoolNet', 'schoolGross', 'health', 'taxRevenue', 'incomeTaxShare',
    'goodsTaxShare', 'deposit', 'inflation',
  ]
  const data = Object.fromEntries(series.map(name => [name, indicator(name)]))
  const { values: { GGXWDG_NGDP: debt } } = JSON.parse(readFileSync(path.join(input, 'debt.json'), 'utf8'))
  const satisfaction = JSON.parse(readFileSync('data/catalogs/life-satisfaction-2000.json', 'utf8'))
  if (satisfaction.year !== 2000) throw new Error('Satisfaction data must use the 2000 reference year')
  const policy = readPolicyRates(input)
  const comparable = data.consumption.get('WLD')
  if (!(comparable > 0)) throw new Error('Missing world consumption per person for the purchasing power index')

  const countries = atlas.map(item => {
    const code = aliases[item.id] ?? item.id
    const flag = flags.get(item.id)?.toLowerCase()
    const value = name => data[name].get(code)
    const supplement = supplements[item.id]
    const population = value('population') ?? supplement?.population
    const consumption = value('consumption')
    const ppp = value('gdpPpp')
    const tax = value('taxRevenue')
    const goodsTaxes = code === 'USA'
      ? safeRatio(215_112_414_000 * 100, value('gdp'))
      : safeRatio(tax * value('goodsTaxShare'), 100)
    return {
      ...item, flag, population, ppp, consumption,
      area: value('area'), industry: value('industry'),
      income: safeRatio(value('gdp') ?? supplement?.gdp, population),
      unemployment: value('unemployment') ?? value('nationalUnemployment') ?? supplement?.unemployment,
      workforce: safeRatio(value('laborForce') ?? supplement?.laborForce, population),
      consumptionShare: safeRatio(consumption, ppp),
      lifeExpectancy: value('lifeExpectancy'),
      satisfaction: satisfaction.annual[flag] ?? satisfaction.period[flag],
      school: value('schoolNet') ?? value('schoolGross'),
      health: value('health'),
      debt: debt[code]?.['2000'],
      incomeTax: averageIncomeTax[code] ?? safeRatio(tax * value('incomeTaxShare'), 50),
      salesTax: standardVat[code] ?? safeRatio(goodsTaxes, safeRatio(consumption, ppp) ?? 0.6),
      policy: policy.get(flag?.toUpperCase()) ?? value('deposit') ??
        (value('inflation') === undefined ? undefined : clamp(value('inflation') + 2, 0, 30)),
    }
  })

  const ranks = new Map()
  function estimate(country, key, valid = Number.isFinite) {
    if (valid(country[key])) return country[key]
    if (!ranks.has(country.id)) {
      const income = country.ppp ?? country.income
      const peers = countries.filter(peer => peer !== country).map(peer => {
        const peerIncome = peer.ppp ?? peer.income
        const economicGap = income > 0 && peerIncome > 0 ? Math.abs(Math.log(income / peerIncome)) : 0
        const healthGap = country.lifeExpectancy && peer.lifeExpectancy
          ? Math.abs(country.lifeExpectancy - peer.lifeExpectancy) / 30 : 0
        return { peer, gap: distance(country, peer) / 2400 + economicGap + healthGap }
      }).sort((a, b) => a.gap - b.gap)
      ranks.set(country.id, peers)
    }
    const matches = ranks.get(country.id).filter(({ peer }) => valid(peer[key])).slice(0, 5)
    let total = 0, weights = 0
    for (const { peer, gap } of matches) {
      const weight = 1 / (0.25 + gap) ** 2
      total += peer[key] * weight
      weights += weight
    }
    if (!weights) throw new Error('No historical observations for ' + key)
    return total / weights
  }

  const positive = value => Number.isFinite(value) && value > 0
  const byCountry = new Map(countries.map(country => {
    const purchasingPower = positive(country.consumption) ? country.consumption :
      positive(country.ppp) ? country.ppp * clamp(estimate(country, 'consumptionShare', positive), 0.2, 0.95) :
        estimate(country, 'consumption', positive)
    const lifeSatisfaction = clamp(estimate(country, 'satisfaction') * 10, 0, 100)
    return [country.id, {
      population: country.population,
      area: country.area,
      income: estimate(country, 'income', positive),
      industrialShare: clamp(estimate(country, 'industry') / 100, 0, 0.97),
      debtRatio: Math.max(0, estimate(country, 'debt') / 100),
      incomeTaxRate: clamp(estimate(country, 'incomeTax') / 100, 0, 0.55),
      salesTaxRate: clamp(estimate(country, 'salesTax') / 100, 0, 0.45),
      policyRate: round(Math.max(0, estimate(country, 'policy')) / 100),
      opening: {
        employment: round(clamp(1 - estimate(country, 'unemployment') / 100, 0.05, 1)),
        laborForceShare: round(clamp(estimate(country, 'workforce'), 0.05, 0.85)),
        purchasingPower: round(100 * purchasingPower / comparable),
        satisfaction: round(lifeSatisfaction),
        educationCoverage: round(clamp(estimate(country, 'school') / 100, 0, 1)),
        healthCoverage: round(clamp(estimate(country, 'health') / 100, 0, 1)),
        governmentSupport: round(12 + lifeSatisfaction * 0.7),
      },
    }]
  }))
  return { byCountry, euroPolicyRate: policy.get('XM') / 100 }
}
