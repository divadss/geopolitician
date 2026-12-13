import type { Indicator } from '../rankings'

export const metrics = {
  gdp: 'GDP · annualized million USD', realGdp: 'Real GDP · annualized million opening USD',
  population: 'Population', populationGrowth: 'Population growth · year over year', perCapita: 'GDP per capita · annualized USD',
  annualGdp: 'GDP · last 12 months · million USD', growth: 'Real GDP growth · year over year',
  inflation: 'Consumer prices · year over year', realOutputUsd: 'Monthly real GDP · million opening USD',
  nominalOutputUsd: 'Monthly GDP · million current USD', priceIndex: 'Consumer prices · opening = 1', employment: 'Employment', support: 'Government support',
  debtUsd: 'Public debt · million current USD', shortfall: 'Food shortfall', energyCoverage: 'Industrial energy coverage',
  births: 'Births', deaths: 'Ordinary deaths', netMigration: 'Net migration',
}
export type Metric = keyof typeof metrics

const aliases: Partial<Record<Indicator, Metric>> = {
  debt: 'debtUsd', migration: 'netMigration', energy: 'energyCoverage', foodShortfall: 'shortfall',
}

export function federalMetric(metric: string) {
  return !['priceIndex', 'employment', 'support', 'inflation', 'shortfall', 'energyCoverage'].includes(metric)
}

export function chartMetric(key: Indicator, federation = false): Metric | undefined {
  const metric = aliases[key] ?? (Object.hasOwn(metrics, key) ? key as Metric : undefined)
  return metric && (!federation || federalMetric(metric)) ? metric : undefined
}
