import type { CampaignReview, ConflictEpisode } from './api'

const phases: Record<string, string> = {
  Combat: 'Active fighting', Interrupted: 'Break in fighting', Transit: 'Forces in transit', Deployed: 'Forces deployed',
  Blocked: 'Logistics blocked', Withdrawal: 'Offensive suspended', Talks: 'Peace talks',
  Frozen: 'Frozen conflict', Stalemate: 'Stalemate', Mobilization: 'Mobilization', Ended: 'Operation ended',
}
export const postures: Record<string, string> = {
  Air: 'Air operations', Naval: 'Naval operations', Support: 'Indirect participation',
  Embargo: 'Economic pressure', Defence: 'Territorial defence', Withdraw: 'Offensive suspended',
}
export const roles: Record<string, string> = {
  Finance: 'Financial support', Lead: 'Operational lead', Supply: 'Material support', Intelligence: 'Intelligence sharing', Transit: 'Transport support',
}
export function operationPhase(e: ConflictEpisode) {
  const h = e.chronicle
  if (e.end && h?.operation) return phases.Ended!
  if (h?.phase === 'Frozen' || h?.phase === 'Ceasefire') return h.phase
  const op = h?.operation
  if (op?.phase === 'Combat' && h?.quietDays) return 'Break in fighting'
  if (op && op.posture === 'Support' && op.partner && op.phase !== 'Combat') return postures.Support!
  if (op) return phases[op.phase] ?? op.phase
  return h?.phase ?? (e.fronts.length ? 'Opening conflict' : e.start ? 'Diplomatic standoff' : 'Political crisis')
}
export function operationDays(op: CampaignReview) {
  return [
    ['Forces in transit', op.transitDays], ['Coordinated operations', op.coordinationDays],
    ['Material aid delivered', op.supportDays], ['Air campaign mandate', op.airDays],
    ['Naval campaign mandate', op.navalDays], ['Trade restrictions', op.economicDays],
  ].filter(([, count]) => count) as [string, number][]
}

export const supplyLayer: import('vue').InjectionKey<import('vue').ShallowRef<{
  id: string; paths: import('./api').SupplyPath[]
} | null>> = Symbol('supplyLayer')

export function groupCampaigns(episodes: ConflictEpisode[]) {
  const groups = new Map<string, ConflictEpisode[]>()
  for (const e of episodes) {
    const target = e.initiator === e.sideA ? e.sideB : e.sideA
    const key = e.domestic || !e.initiator ? e.id : target
    const list = groups.get(key) ?? []
    list.push(e)
    groups.set(key, list)
  }
  return [...groups].map(([key, rows]) => ({ key, rows }))
}
