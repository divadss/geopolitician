import { defineAsyncComponent, type ComputedRef, type InjectionKey } from 'vue'
import type { MetricId } from './metricNames'

export type Change = { metric: string; before: number; after: number; unit: string }
export function changeScale(change: Change) {
  return change.unit === 'share' || change.metric === 'rent' || change.metric === 'housePrice' ? 100 : 1
}

export type Shortcut = { metric: MetricId; party?: string; partner?: string; target?: string; national?: boolean }
export const creditEditor: InjectionKey<{
  available: ComputedRef<boolean>
  canSetPolicyRate: ComputedRef<boolean>
  open: (shortcut: Shortcut) => void
}> = Symbol('country-credit-editor')

export const panelActions: Record<string, MetricId[]> = {
  overview: ['population', 'density', 'fertility', 'mortality', 'urban', 'admissions', 'attractiveness',
    'perCapita', 'employment', 'satisfaction', 'support', 'interest'],
  economy: ['gdp', 'realGdp', 'perCapita', 'wage', 'productivity', 'employment', 'unemployment', 'vacancies',
    'skilled', 'retraining', 'homes', 'construction', 'rent', 'housePrice', 'debt', 'reserves', 'interest',
    'loanPremium', 'businessConfidence', 'consumer', 'openness', 'tariff'],
  politics: ['support', 'party', 'activists', 'stability', 'corruption', 'loyalty', 'legitimacy', 'media',
    'competition', 'reform', 'administration'],
  diplomacy: ['opinion', 'trust', 'reputation', 'openness', 'tariff', 'admissions'],
  services: ['education', 'schoolPlaces', 'health', 'medicalStaff', 'delivery', 'administration'],
  development: ['technology', 'innovation', 'productivity', 'pollution', 'waterStress', 'resources',
    'livingStandard', 'mobility', 'urban', 'delivery', 'attractiveness'],
  profile: ['density', 'fertility', 'mortality', 'urban', 'admissions', 'attractiveness', 'mobility', 'livingStandard'],
  food: ['food', 'crops', 'waterStress', 'portFood'],
  energy: ['energyStock', 'generation', 'grid', 'oilProduction', 'gasProduction', 'coalProduction', 'efficiency', 'resources', 'pollution'],
  tourism: ['beds', 'seats'],
  transport: ['cars', 'road', 'roadAccess', 'rail', 'railAccess', 'seats'],
  terminals: ['portFood', 'seats'],
  safety: ['safety', 'police', 'court'],
  tax: ['incomeTax', 'debt', 'reserves', 'tariff'],
}

export type InterventionContext = {
  protected?: boolean
  country: string
  name: string
  region?: { id: string; name: string }
  world: string
  date: string
  balance: number | null
  admin: boolean
  paused: boolean
}

export type InlineStatistic = {
  metric: 'population' | 'perCapita' | 'employment' | 'satisfaction' | 'opinion'
  value: number
  unit?: string
  partner?: string
}

export const InlineIntervention = defineAsyncComponent(() => import('./InterventionPanel.vue'))
