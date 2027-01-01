import { tx } from './catalog'
import { term, topic } from './actions'
import type { Legal } from './model'
import type { OfficeSymbol } from './officeIcons'

type Group = { id: string; title: string; icon: OfficeSymbol; items: Legal[] }

export function normalizeSearch(text: string) {
  return text.toLowerCase().normalize('NFD').replace(/\p{M}/gu, '').trim()
}

export function groupPowers(powers: Legal[], query = '', available = false) {
  const words = normalizeSearch(query).split(/\s+/)
  const groups: Group[] = []
  const pending = new Set(powers)
  function add(id: string, title: string, icon: OfficeSymbol, ids?: string[]) {
    const items: Legal[] = []
    for (const p of pending) {
      if (ids && !ids.includes(p.id)) continue
      pending.delete(p)
      if (available && p.obstacle) continue
      if (query) {
        const labels = normalizeSearch([title, topic(p.id), term(p.sponsor), term(p.authority)].join(' '))
        if (words.some(w => !labels.includes(w))) continue
      }
      items.push(p)
    }
    if (items.length) groups.push({ id, title, icon, items })
  }
  add('cabinet', tx('Cabinet & programme', 'Vláda a program'), 'office',
    ['delegation', 'strategy', 'plan', 'pledge', 'minister', 'coalition', 'reform'])
  add('finance', tx('Budget & taxes', 'Rozpočet a daně'), 'finance', ['tax', 'levy', 'budget', 'prioritize', 'audit'])
  add('home', tx('Domestic affairs', 'Vnitřní věci'), 'people',
    ['emergency', 'rationing', 'prevention', 'disasterResponse', 'unrestStrategy', 'unrestOnce', 'curfew', 'emergencyRule', 'border', 'press', 'intelligence'])
  add('foreign', tx('Diplomacy & trade', 'Diplomacie a obchod'), 'diplomacy', ['treaty', 'admission', 'tradeCase', 'seaPassage'])
  add('military', tx('Defence', 'Obrana'), 'intelligence', ['service', 'mobilization', 'recruitment', 'doctrine', 'procurement'])
  add('council', tx('War council', 'Válečná rada'), 'council', ['posture', 'riskPolicy', 'protection', 'serviceFocus', 'strikePolicy', 'tempo',
    'operationalReserve', 'theatre', 'staff', 'warDelegation', 'lossBrake', 'operationPause'])
  add('war', tx('War & peace', 'Válka a mír'), 'programme', ['war', 'peace', 'objective', 'front', 'warEconomy', 'messaging'])
  add('nuclear', tx('Nuclear policy', 'Jaderná politika'), 'alert', ['nuclearPolicy', 'alert', 'nuclear'])
  add('career', tx('Party & career', 'Strana a kariéra'), 'politics',
    ['join', 'party', 'campaign', 'succession', 'resign', 'inherit', 'career', 'restore'])
  add('other', tx('Other powers', 'Další pravomoci'), 'actions')
  return groups
}
