import { t } from '../observer/locale'
import { term } from './actions'
import { change, decimal, tx } from './catalog'
import type { Cabinet, Motion, Note, Office, Proposal } from './model'

type CaseHistory = { key: string; latest: Note; earlier: Note[] }

// The same motion can be recorded at referral, both readings, signature and execution.
// Petitions and old saves may have no motion id. Never infer identity from their title.
export function decisionHistory(minutes: readonly Note[]) {
  const cases = new Map<string, CaseHistory>()
  for (let i = minutes.length - 1; i >= 0; i--) {
    const n = minutes[i]!
    const key = n.motionId && n.motionId !== '00000000-0000-0000-0000-000000000000'
      ? n.motionId : `entry-${n.on}-${i}`
    const item = cases.get(key)
    if (item) item.earlier.unshift(n)
    else cases.set(key, { key, latest: n, earlier: [] })
  }
  return [...cases.values()]
}

export type Goal = Office['goals'][number]
export type Section = 'desk' | 'standing' | 'actions' | 'politics' | 'programme' | 'finance' | 'diplomacy' | 'intelligence' | 'council' | 'history'

export function sections(dissolved: boolean): { id: Section; title: string; short: string }[] {
  const tabs: { id: Section; title: string; short: string }[] = [
    { id: 'desk', title: tx('Overview', 'Přehled'), short: tx('Overview', 'Přehled') },
    { id: 'actions', title: t('Decisions'), short: tx('Decide', 'Pokyny') },
    { id: 'standing', title: tx('Standing orders', 'Stálé pokyny'), short: tx('Rules', 'Pravidla') },
    { id: 'politics', title: tx('Government & parties', 'Vláda a strany'), short: tx('Cabinet', 'Vláda') },
    { id: 'programme', title: t('Programme'), short: tx('Goals', 'Cíle') },
    { id: 'finance', title: tx('Budget', 'Rozpočet'), short: tx('Budget', 'Finance') },
    { id: 'diplomacy', title: t('Diplomacy'), short: tx('Relations', 'Vztahy') },
    { id: 'council', title: tx('War council', 'Válečná rada'), short: tx('Council', 'Rada') },
    { id: 'intelligence', title: tx('Security', 'Bezpečnost'), short: tx('Security', 'Bezpečí') },
    { id: 'history', title: tx('Records', 'Záznamy'), short: tx('Record', 'Zápisy') },
  ]
  return dissolved ? tabs.filter(x => ['desk', 'diplomacy', 'history'].includes(x.id)) : tabs
}

type Entry = { key: string; on: string; needsReview: boolean } &
  ({ motion: Motion } | { offer: Proposal } | { confidence: true })

// Count actual replies. A diplomatic offer awaiting a domestic vote still belongs
// on the desk, but it does not require the player to respond a second time.
export function agenda(cabinet: Cabinet) {
  const { office, powers } = cabinet
  const active = office.leader.status === 'office'
  const entries: Entry[] = office.agenda.map(motion => ({
    motion, key: 'motion-' + motion.action + '-' + motion.id, on: motion.review,
    needsReview: active && (motion.stage === 'request' || motion.stage === 'clearance' ||
      motion.stage === 'assent' && powers.some(p => p.id === motion.action && p.mayReturn)),
  }))
  for (const offer of cabinet.proposals ?? []) {
    entries.push({ offer, key: 'offer-' + offer.id, on: offer.expires,
      needsReview: active && offer.recipient.country === cabinet.state.id &&
        !office.agenda.some(m => m.talks?.offer === offer.id) })
  }
  if (office.agreement?.confidenceOn)
    entries.push({ key: 'confidence', confidence: true, on: office.agreement.confidenceOn,
      needsReview: active && powers.some(p => p.id === 'coalition' && !p.obstacle) })
  entries.sort((a, b) => a.on.localeCompare(b.on))
  const required = entries.filter(e => e.needsReview)
  const invitations = active && powers.some(p => p.id === 'peace' && !p.obstacle)
    ? cabinet.conferences?.filter(c => c.invited).length ?? 0 : 0
  const plan = office.continuity
  const reminders = (plan?.dilemmas?.filter(d => !d.choice && !d.result).length ?? 0) +
    (plan?.accords?.filter(a => a.status === 'pending' && a.proposer !== cabinet.state.id).length ?? 0) +
    (plan?.scheme.rules.filter(rule => rule.asked).length ?? 0) +
    (plan?.letters.filter(note => !note.reply && note.recipient === cabinet.state.id).length ?? 0)
  return { required, pending: entries.filter(e => !e.needsReview), reminders, count: required.length + invitations + reminders }
}

export function measure(key: string, value: number, delta = false) {
  const points = key === 'approval'
  const ratio = ['food', 'power', 'rail', 'debtRatio', 'jobs'].includes(key)
  const scaled = ratio ? value * 100 : value
  const format = delta ? change : decimal
  return format(Math.abs(scaled) < .005 ? 0 : scaled) + (ratio || points ? delta ? tx(' pp', ' p. b.') : ' %' : '')
}

export const goalTitle = (metric: string) => metric === 'food' ? t('Food coverage') :
  metric === 'power' ? t('Energy coverage') : term(metric)

// Use the same observations as the programme review. Once a review is closed
// the recorded reading is final, even if conditions have since changed.
export function reading(g: Goal, cabinet: Cabinet) {
  if (g.status !== 'open') return g.unavailable ? null : g.current
  switch (g.metric) {
    case 'food': case 'power': case 'approval': return cabinet.today[g.metric]
    case 'debtRatio': if (cabinet.balance) return cabinet.balance.debtRatio; break
    case 'jobs': if (cabinet.balance) return cabinet.balance.employment; break
    case 'rail': if (cabinet.balance) return cabinet.balance.rail.find(r => r.region === g.allocation?.region)?.quality ?? null
  }
  return g.unavailable ? null : g.current
}

export function programme(cabinet: Cabinet) {
  return cabinet.office.goals.map(goal => {
    const actual = reading(goal, cabinet)
    const ceiling = goal.metric === 'debtRatio'
    const met = actual != null && (ceiling ? actual <= goal.target + 1e-8 : actual + 1e-8 >= goal.target)
    return { goal, actual, ceiling, met, ok: met && goal.interruptions <= 1 }
  }).sort((a,b) => {
    const first = a.goal, second = b.goal
    if (first.status === 'open' && second.status === 'open')
      return first.deadline.localeCompare(second.deadline) || Number(a.ok) - Number(b.ok)
    if (first.status === 'open') return -1
    if (second.status === 'open') return 1
    return second.deadline.localeCompare(first.deadline)
  })
}
export type Commitment = ReturnType<typeof programme>[number]
