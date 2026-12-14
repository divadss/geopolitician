import { defineAsyncComponent } from 'vue'

export type InterventionContext = {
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
