import { tx } from './catalog'
import type { CampaignDirective, CampaignRule } from './model'

export function newDirective(): CampaignDirective {
  return {
    days: 0, overseas: 100, home: 0, callup: 100, debt: 0, acceptable: 0, delegatedDays: 0,
    aim: 'retain', priority: 'primary', reinforce: 'balanced', spending: 'balanced', aid: 'accept', boundary: 'open',
    audit: false, preserve: false, observers: false, reparations: 100, settlement: 'negotiate',
    recovery: 'balanced', withdrawal: 'normal', relations: 'normal'
  }
}
export const reactions = () => ({
  normal: tx('Staff discretion', 'Podle štábu'), defend: tx('Defend', 'Přejít do obrany'),
  contain: tx('Contain', 'Omezit útok'), recover: tx('Resupply', 'Doplnit zásoby'),
  talks: tx('Defend and request talks', 'Bránit se a navrhnout jednání')
})
export function decision(key: string) {
  const labels: Record<string, string> = {
    ...reactions(), ceiling: tx('Limit reached', 'Dosažena mez'), expired: tx('Delegation expired', 'Platnost pokynu vypršela'),
    acceptable: tx('Acceptable result', 'Přijatelný výsledek'), blind: tx('Reports overdue', 'Chybí hlášení'),
    mandate: tx('Revised mandate', 'Změna mandátu'), duration: tx('Time limit', 'Časový limit'),
    debt: tx('Debt ceiling', 'Strop zadlužení'), first: tx('Rule 1', 'Pravidlo 1'), second: tx('Rule 2', 'Pravidlo 2'),
    objective: tx('Objective', 'Cíl'), access: tx('No contact', 'Bez kontaktu'), supply: tx('Supply', 'Zásobování'),
    cohesion: tx('Retreats', 'Ústupy'), capacity: tx('Overload', 'Přetížení'), economy: tx('Economic strain', 'Hospodářský tlak'),
    support: tx('Public support', 'Podpora veřejnosti'), stalemate: tx('Stalemate', 'Patová situace'),
    settlement: tx('Settlement', 'Dohoda')
  }
  return labels[key] ?? key
}
export function newRule(): CampaignRule {
  return { metric: 'supply', value: 35, action: 'recover', threshold: 0, either: false, resumeDays: 7 }
}
export const conditions = (): Record<string, string> => ({
  supply: tx('Supply ≤ %', 'Zásobování ≤ %'), readiness: tx('Readiness ≤ %', 'Připravenost ≤ %'),
  support: tx('Support ≤ %', 'Podpora ≤ %'), exhaustion: tx('Exhaustion ≥ %', 'Vyčerpání ≥ %'),
  losses: tx('Deaths reported ≥', 'Hlášení padlí ≥'), progress: tx('Progress ≥ %', 'Pokrok ≥ %'),
  cost: tx('Cost ≥ % of GDP', 'Výdaje ≥ % HDP'), duration: tx('War days ≥', 'Délka války ve dnech ≥'),
  stalled: tx('Days without progress ≥', 'Dnů bez postupu ≥'), opponents: tx('Adversaries ≥', 'Počet protivníků ≥')
})
export function maximum(metric: string) {
  return metric === 'losses' ? 100000000 : metric === 'opponents' ? 512 :
    ['duration', 'stalled'].includes(metric) ? 3650 : 100
}
