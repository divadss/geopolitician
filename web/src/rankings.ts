import { numberFormat, language } from './format'
export const indicators = {
  gdp: ['GDP', 'millions of USD · monthly rate × 12', 'money'],
  annualGdp: ['GDP · last 12 months', 'millions of USD · 12 settled months', 'money'],
  perCapita: ['Nominal GDP per capita', 'USD per resident · monthly rate × 12', 'usd'],
  realGdp: ['Real GDP', 'millions of opening USD · monthly rate × 12', 'money'],
  growth: ['Real GDP growth', 'same month a year earlier', 'change'],
  inflation: ['Inflation', 'consumer prices · year over year', 'change'],
  debt: ['Public debt', 'millions of USD', 'money'],
  monthlyBalance: ['Monthly balance / GDP', 'last settled month', 'change'],
  fiscalBalance: ['Budget balance / GDP', 'last 12 settled months', 'change'],
  publicRevenue: ['Revenue / GDP', 'last 12 settled months', 'share'],
  overdueBills: ['Overdue bills / monthly GDP', 'unpaid public obligations', 'share'],
  debtRatio: ['Debt / GDP', '12 months in local currency', 'share'],
  investment: ['Investment / GDP', 'fixed investment share', 'share'],
  exports: ['Exports', 'millions of USD · monthly', 'money'],
  aircraft: ['Aircraft in service', 'recorded aircraft', 'count'],
  airPersonnel: ['Air force personnel', 'people in service', 'count'],
  airSpending: ['Air force spending', 'millions of USD · last settled month', 'money'],
  population: ['Population', 'current residents', 'count'],
  statisticalPopulation: ['Comparable population', 'excludes separately counted territories', 'count'],
  populationGrowth: ['Population growth', 'same month a year earlier', 'change'],
  area: ['Land area', 'km² · scenario boundaries', 'number'],
  density: ['Population density', 'residents per km²', 'number'],
  births: ['Births', 'people · monthly', 'count'],
  deaths: ['Ordinary deaths', 'people · monthly', 'count'],
  migration: ['Net migration', 'people · monthly', 'count'],
  employment: ['Employment', 'share of labour force', 'share'],
  education: ['Education coverage', 'share of demand served', 'share'],
  electricityAccess: ['Access to electricity', 'share of population', 'share'],
  drinkingWater: ['Basic drinking water', 'share of population', 'share'],
  health: ['Health coverage', 'share of demand served', 'share'],
  urban: ['Urban population', 'share', 'share'],
  inequality: ['Income inequality', 'Gini coefficient · 0–1', 'index'],
  cultureAccess: ['Cultural appeal', 'score · 0–100', 'number'],
  sportStrength: ['Sporting strength', 'score · 0–100', 'number'],
  sportParticipation: ['Regular physical activity', 'share of residents · %', 'points'],
  softPower: ['Soft power', 'score · 0–100', 'number'],
  livingStandard: ['Living standard', 'score · 0–100', 'number'],
  satisfaction: ['Satisfaction', 'population-weighted score · 0–100', 'number'],
  businessConfidence: ['Business confidence', 'score · 0–100', 'number'],
  support: ['Government support', 'approval · %', 'points'],
  warCount: ['Active conflicts', 'wars involving this country, including coalitions', 'count'],
  borderPressure: ['Fighting near the border', 'highest pressure from neighboring fronts · 0–100', 'number'],
  crisisPressure: ['Crisis pressure', 'highest pressure · 0–100', 'number'],
  stability: ['Political stability', 'score · 0–100', 'number'],
  administration: ['Administration', 'capacity · 0–100', 'number'],
  corruption: ['Corruption', 'score · 0–100', 'number'],
  generation: ['Electricity generation', 'TWh · monthly', 'index'],
  powerImports: ['Electricity imports', 'TWh · monthly', 'index'],
  powerExports: ['Electricity exports', 'TWh · monthly', 'index'],
  powerUse: ['Electricity per resident', 'kWh · monthly', 'number'],
  powerPrice: ['Electricity price', 'retail index · base 1', 'index'],
  independence: ['Energy independence', 'share covered domestically', 'share'],
  efficiency: ['Electricity intensity', 'kWh per USD of real output', 'index'],
  cleanPower: ['Nuclear and renewable share', 'share of generation', 'share'],
  unserved: ['Electricity shortfall', 'share of demand unmet', 'share'],
  oilProduction: ['Oil extraction', 'TWh · monthly', 'index'],
  gasProduction: ['Natural gas extraction', 'TWh · monthly', 'index'],
  coalProduction: ['Coal mining', 'TWh · monthly', 'index'],
  energyPoverty: ['Energy poverty', 'household share', 'share'],
  energy: ['Energy coverage', 'share of industrial demand served', 'share'],
  foodShortfall: ['Food shortfall', 'share of food demand unmet', 'share'],
  waterStress: ['Water stress', 'pressure · 0–100%', 'share'],
  pollution: ['Pollution', 'burden · 0–100%', 'share'],
} as const

export type Indicator = keyof typeof indicators
export type RankingTarget = { metric?: Indicator; organization?: string; compare?: string[] }
export type RankedCountry = Record<Indicator, number | null> & {
  pressureKind?: string | null
  chair?: string
  members?: string[]
  openingTerritories?: string[]
  debtRatioEstimated?: boolean
  id: string
  name: string
  flag: string
  regime: string
  sectors?: { industry:number; services:number; agriculture:number; energy:number; defense:number } | null
  history: { published: string; employment?: number | null; support?: number | null; debtUsd?: number; population: number; nominalOutputUsd: number; realOutputUsd: number }[]
}

const numeric = numberFormat({ maximumFractionDigits: 2 })
const decimal = numberFormat({ maximumFractionDigits: 4 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 2 })
const change = numberFormat({ style: 'percent', maximumFractionDigits: 2, signDisplay: 'exceptZero' })
const cash = numberFormat({ maximumFractionDigits: 2, style: 'currency', currency: 'USD' })

export function formatValue(row: Partial<RankedCountry>, key: Indicator) {
  const value = row[key]
  if (value == null) return '—'
  switch (indicators[key][2]) {
    case 'money': return language.value === 'cs' ? numeric.format(value) + ' mil. USD' : '$' + numeric.format(value) + 'M'
    case 'usd': return cash.format(value)
    case 'change': return change.format(value)
    case 'share': return percent.format(value)
    case 'points': return percent.format(value / 100)
    case 'index': return decimal.format(value)
    default: return numeric.format(value)
  }
}

export function rankCountries(rows: RankedCountry[], key: Indicator, ascending: boolean) {
  let rank = 0
  return [...rows].sort((a, b) => {
    const x = a[key]
    const y = b[key]
    if (x == null && y != null) return 1
    if (x != null && y == null) return -1
    if (x != null && y != null && x !== y) return ascending ? x - y : y - x
    return a.name.localeCompare(b.name, 'en')
  }).map((row, i, sorted) => {
    if (!i || row[key] !== sorted[i - 1]?.[key]) rank = i + 1
    return { row, rank: row[key] == null ? null : rank }
  })
}
