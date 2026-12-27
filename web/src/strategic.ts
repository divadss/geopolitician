import type { AmmunitionLoad, NuclearAction } from './api'
import { numberFormat } from './format'
import { t } from './observer/locale'

export const ammunitionTypes = [
  ['smallArms', 'Small arms'], ['tank', 'Tank rounds'], ['tube', 'Tube artillery'],
  ['rocket', 'Rocket artillery'], ['aviation', 'Aircraft munitions'],
] as const satisfies readonly (readonly [keyof AmmunitionLoad, string])[]

const amount = numberFormat({ maximumFractionDigits: 1 })
const precise = numberFormat({ maximumFractionDigits: 2 })
const small = numberFormat({ maximumSignificantDigits: 2 })

export function credibilityScore(credibility: number) {
  return Math.round(100 * credibility) + ' / 100'
}

export function ammunitionTotal(load: AmmunitionLoad) {
  return ammunitionTypes.reduce((sum, [key]) => sum + load[key], 0)
}
export function tons(value: number) {
  if (value > 0 && value < .1) return small.format(value * 1000) + '\u00a0kg'
  return (value < 10 ? precise : amount).format(value) + '\u00a0t'
}
export function lossBreakdown(rounds: AmmunitionLoad) {
  return ammunitionTypes.filter(([key]) => rounds[key] > 0)
    .map(([key, label]) => t(label) + ' ' + tons(rounds[key])).join(' · ')
}
export function outcome(action: NuclearAction) {
  if (action.stopped >= action.committed) return t('Nuclear attack intercepted')
  if (action.stopped > 0) return t('Partial interception confirmed')
  return t(action.answerTo ? 'Nuclear response confirmed' : 'Nuclear use confirmed')
}
export function scope(action: NuclearAction) {
  const scale: Record<string, string> = { Local: 'Local impact', Regional: 'Regional impact',
    National: 'National impact', International: 'International impact', Global: 'Global impact' }
  return t(scale[action.scope] ?? action.scope)
}
export function severity(action: NuclearAction) {
  return t(action.magnitude === 1 ? 'Limited' : action.magnitude === 2 ? 'Severe' : 'Extreme')
}
export function delivery(action: NuclearAction) {
  return t(action.delivery === 'Submarine' ? 'Submarine-launched missile' : action.delivery)
}
export function alertLabel(level: number) {
  return t(['Routine readiness', 'Heightened readiness', 'High alert', 'Maximum alert'][level] ?? 'Unknown')
}
