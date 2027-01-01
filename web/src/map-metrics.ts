import type { Territory, Scenario } from './api'
import { politicalAxes } from './political-axes'
import type { PoliticalAxis } from './political-axes'

export type Metric = 'thematic' | 'none' | 'density' | 'gdp' | 'unemployment' | 'damage' | 'regime' | 'form' | 'migration'
  | 'tourismNights' | 'tourismOccupancy' | 'tourismReceipts' | 'tourismShare'
  | 'livingCost' | 'realIncome' | 'industryGroup' | 'learningGap' | 'returnRisk' | 'hazardRisk' | 'hazardImpact'
  | 'industryTechnology' | 'servicesTechnology'
  | 'educationCoverage' | 'healthcareCoverage' | 'crimeRate' | `politics-${PoliticalAxis}`
export type Basemap = 'political' | 'physical' | 'combined'
export type MapLevel = 'auto' | 'country' | 'region'

const regimes = ['Closed autocracy', 'Electoral autocracy', 'Electoral democracy', 'Liberal democracy', 'Special administration', 'Stateless administration']
const forms = ['Republic', 'Federal republic or confederation', 'Constitutional monarchy', 'Monarchy',
  'Elective or joint monarchy', 'Special administration', 'Stateless administration']
function formIndex(item: Territory) {
  if (!('form' in item) || !item.form) return null
  switch (item.form) {
    case 'Republic': return 0
    case 'Federal republic': case 'Confederation': return 1
    case 'Constitutional monarchy': case 'Principality': return 2
    case 'Monarchy': return 3
    case 'Co-principality': case 'Elective monarchy': return 4
    case 'Interim self-government': case 'Transitional administration':
    case 'Disputed administration': case 'International administration': return 5
    case 'Stateless administration': return 6
    default: return null
  }
}
type AxisMetric = { label: string; legend: string[]; bounds: number[]; value: (item: Territory) => number | null }
const axisMetrics = Object.fromEntries(politicalAxes.map(([key, label], index) => [`politics-${key}`, {
  label,
  legend: ['0–19', '20–39', '40–59', '60–79', '80–100'],
  bounds: [20, 40, 60, 80],
  value: (item: Territory) => 'politicalAxes' in item && Array.isArray(item.politicalAxes)
    ? item.politicalAxes[index] ?? null : null,
}])) as Record<`politics-${PoliticalAxis}`, AxisMetric>

function perResident(item: Territory, total: number) {
  const people = item.presentPopulation ?? item.population
  return people > 0 ? total / people : null
}

export const metrics: Record<Metric, AxisMetric> = {
  thematic: { label: 'Selected indicator', legend: [], bounds: [], value: () => null },
  none: { label: 'No indicator', legend: [], bounds: [], value: () => 0 },
  density: {
    label: 'Population density', legend: ['< 50', '50–99', '100–199', '200–999', '1,000+'],
    bounds: [50, 100, 200, 1000], value: item => (item.presentPopulation ?? item.population) / item.areaKm2,
  },
  migration: {
    label: 'Net migration per 1,000 residents', legend: ['< −1', '−1 to −0.1', '−0.1 to 0.1', '0.1 to 1', '1+'],
    bounds: [-1, -0.1, 0.1, 1], value: item => item.migration?.netPerThousand ?? null,
  },
  gdp: {
    label: 'Real GDP per capita · opening USD', legend: ['< $5k', '$5k–10k', '$10k–20k', '$20k–40k', '$40k+'],
    bounds: [5000, 10000, 20000, 40000], value: item => item.gdpPerCapita,
  },
  unemployment: {
    label: 'Unemployment', legend: ['< 4%', '4–5.9%', '6–7.9%', '8–11.9%', '12%+'],
    bounds: [0.04, 0.06, 0.08, 0.12], value: item => 1 - item.employment,
  },
  damage: {
    label: 'Unrepaired war damage (% of capital)', legend: ['0%', '< 0.05%', '0.05–0.19%', '0.2–0.99%', '1%+'],
    bounds: [1e-9, 0.0005, 0.002, 0.01], value: item => item.damageShare ?? 0,
  },
  industryGroup: {
    label: 'Leading regional sector', legend: ['Agriculture', 'Energy', 'Industry', 'Services', 'Government'],
    bounds: [1, 2, 3, 4], value: item => item.industryGroup ?? null,
  },
  livingCost: {
    label: 'Regional cost of living · opening basket', legend: ['< 0.8', '0.8–1', '1–1.5', '1.5–2', '2+'],
    bounds: [.8, 1, 1.5, 2], value: item => item.livingCost ?? null,
  },
  realIncome: {
    label: 'Regional household income per person · annualized opening USD',
    legend: ['< $2k', '$2k–5k', '$5k–10k', '$10k–25k', '$25k+'],
    bounds: [2000, 5000, 10000, 25000], value: item => item.realIncome ?? null,
  },
  industryTechnology: {
    label: 'Industry technology / frontier', legend: ['< 70%', '70–79%', '80–89%', '90–99%', '100%'],
    bounds: [0.7, 0.8, 0.9, 1],
    value: item => item.technologyProgress ? item.technologyProgress.inUse.industry / item.technologyProgress.frontier.industry : null,
  },
  servicesTechnology: {
    label: 'Service technology / frontier', legend: ['< 70%', '70–79%', '80–89%', '90–99%', '100%'],
    bounds: [0.7, 0.8, 0.9, 1],
    value: item => item.technologyProgress ? item.technologyProgress.inUse.services / item.technologyProgress.frontier.services : null,
  },
  regime: {
    label: 'Political rights and competition', legend: regimes, bounds: [1, 2, 3, 4, 5],
    value: item => {
      if (!('regime' in item)) return null
      const regime = String(item.regime)
      const label = ('isState' in item && item.isState === false) || regime.startsWith('Anarcho-') ? 'Stateless administration' :
        ['International administration', 'Disputed administration', 'Interim self-government'].includes(regime) ? 'Special administration' : regime
      const index = regimes.indexOf(label)
      return index >= 0 ? index : null
    },
  },
  form: { label: 'State form', legend: forms, bounds: [1, 2, 3, 4, 5, 6], value: formIndex },
  crimeRate: {
    label: 'Recorded offences per 100,000', legend: ['< 500', '500–999', '1,000–1,999', '2,000–2,999', '3,000+'],
    bounds: [500, 1000, 2000, 3000],
    value: item => item.safetySummary?.recordedPer100k ?? null,
  },
  hazardRisk: {
    label: 'Natural hazard exposure (0–100)', legend: ['< 20', '20–39', '40–59', '60–79', '80+'],
    bounds: [20, 40, 60, 80], value: item => item.hazardRisk ?? null,
  },
  hazardImpact: {
    label: 'Active disaster impact (0–100)', legend: ['0', '< 5', '5–14', '15–39', '40+'],
    bounds: [1e-6, 5, 15, 40], value: item => item.hazardImpact ?? null,
  },
  learningGap: {
    label: 'Missed schooling per pupil (months)', legend: ['0', '< 0.25', '0.25–0.99', '1–2.99', '3+'],
    bounds: [1e-6, .25, 1, 3], value: item => item.learningGap ?? null,
  },
  returnRisk: {
    label: 'Insecurity after fighting (0–100)', legend: ['0', '< 10', '10–29', '30–59', '60+'],
    bounds: [1e-6, 10, 30, 60], value: item => item.returnRisk ?? null,
  },
  educationCoverage: {
    label: 'School intake coverage', legend: ['< 75%', '75–84%', '85–94%', '95–99%', '100%'],
    bounds: [0.75, 0.85, 0.95, 1], value: item => item.services?.educationCoverage ?? null,
  },
  healthcareCoverage: {
    label: 'Resident healthcare coverage', legend: ['< 75%', '75–84%', '85–94%', '95–99%', '100%'],
    bounds: [0.75, 0.85, 0.95, 1], value: item => item.services?.healthcareCoverage ?? null,
  },
  tourismNights: {
    label: 'Tourism nights per 1,000 residents', legend: ['< 0.5', '0.5–1', '1–2', '2–4', '4+'],
    bounds: [0.5, 1, 2, 4], value: item => item.tourism ? perResident(item, item.tourism.bedNights * 1000) : null,
  },
  tourismOccupancy: {
    label: 'Bed occupancy', legend: ['< 25%', '25–49%', '50–74%', '75–89%', '90%+'],
    bounds: [0.25, 0.5, 0.75, 0.9],
    value: item => item.tourism?.availableBedNights ? item.tourism.bedNights / item.tourism.availableBedNights : null,
  },
  tourismReceipts: {
    label: 'International tourism receipts per resident', legend: ['< $0.02', '$0.02–0.05', '$0.05–0.10', '$0.10–0.25', '$0.25+'],
    bounds: [0.02, 0.05, 0.10, 0.25],
    value: item => item.tourism ? perResident(item, item.tourism.foreignReceiptsUsd * 1_000_000) : null,
  },
  tourismShare: {
    label: 'Tourism share of value added', legend: ['< 0.002%', '0.002–0.005%', '0.005–0.01%', '0.01–0.02%', '0.02%+'],
    bounds: [0.00002, 0.00005, 0.0001, 0.0002],
    value: item => item.tourism?.grossValueAdded ? item.tourism.visitorValueAdded / item.tourism.grossValueAdded : null,
  },
  ...axisMetrics,
}

export const regionOnly = (metric: Metric) => metric === 'industryGroup' || metric === 'livingCost' || metric === 'realIncome'
  || metric === 'learningGap' || metric === 'returnRisk' || metric === 'hazardRisk' || metric === 'hazardImpact'

export const nationalMetric = (metric: Metric) => metric === 'thematic' || metric === 'regime' || metric === 'form' || metric === 'crimeRate' || metric.startsWith('politics-')

export const accessible = ['#342678','#3960a2','#208789','#50b87e','#d6db55','#fff5a2','#cf628c']
export const palette = ['#335862', '#447b80', '#68a49a', '#9acaaf', '#d2e8ad', '#e3b674', '#b99bca']

const recoveryScale = ['#38535a', '#77734d', '#b08b45', '#d46944', '#e23e43']
export function indicatorColors(key: Metric, contrast: boolean) {
  if (contrast) return accessible
  return key === 'learningGap' || key === 'returnRisk' || key === 'hazardRisk' || key === 'hazardImpact' ? recoveryScale : palette
}

export function metricAvailable(key: Metric, scenario?: Scenario) {
  if (key === 'learningGap' || key === 'returnRisk' || key === 'hazardRisk' || key === 'hazardImpact') return scenario?.id === 'world-2000'
  if (key === 'migration') return !!scenario?.hasMigration
  if (key === 'crimeRate') return !!scenario?.hasPublicSafety
  if (key.startsWith('tourism')) return !!scenario?.hasTourism
  if (key === 'educationCoverage' || key === 'healthcareCoverage') return !!scenario?.hasPublicServices
  return true
}
