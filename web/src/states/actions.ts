import { durationLabel } from '../format'
import { officeName } from './offices'
import { t } from '../observer/locale'
import { nationalAction, nationalDetail, nationalOption } from './national'
import { chapter, dated, decimal, formName, place, tx } from './catalog'
import type { Cabinet, FiscalTerms, Motion, PeaceMode, PreparationMode, Response as Receipt } from './model'

const topics: Record<string, string> = {
  supplies: 'Secure essential supplies', inspection: 'Review public procurement', corridor: 'Open a transit corridor',
  mission: 'Open an embassy',
  armistice: 'Discuss a ceasefire', protection: 'Seek a defence guarantee', joint: 'Form a federation', court: 'Join two crowns',
  tax: 'Change income tax', budget: 'Reallocate spending', prioritize: 'Set budget priority', emergency: 'Emergency relief',
  minister: 'Replace a minister', audit: 'Audit public contracts', intelligence: 'Intelligence service',
  join: 'Join a party', party: 'Register a party', coalition: 'Form a coalition', reform: 'Constitutional reform', succession: 'Plan succession',
  treaty: 'Diplomatic agreement', admission: 'Apply to the UN', peace: 'Peace talks', war: 'Declare war',
  delegation: 'Cabinet instructions', campaign: 'Run for office', resign: 'Resign', inherit: 'Assume the crown',
  career: 'Start a new career', restore: 'Seek restoration', term: 'Change of leadership', leave: 'Acting government',
  plan: 'New commitment', pledge: 'Review a commitment', programme: 'Government programme', election: 'Election', acknowledge: 'Return briefing',
}
const labels: Record<string, string> = {
  retired: 'End of career', surrender: 'Unconditional surrender',
  clearance: 'Awaiting cabinet approval',
  territorial: 'Territorial defence', guard: 'Guard domestic positions', collective: 'Collective defence',
  executive: 'Executive', chamber: 'Parliament', upper: 'Upper chamber', military: 'Armed forces', committee: 'Party committee',
  family: 'Royal family', clerics: 'Religious council', electors: 'Electors', directory: 'Executive council', diplomacy: 'Negotiation',
  constitution: 'Constitution', cabinet: 'Cabinet', foreign: 'Foreign affairs', finance: 'Ministry of Finance', Finance: 'Ministry of Finance', interior: 'Ministry of the Interior',
  defence: 'Ministry of defense', Defence: 'Ministry of defense', parties: 'Party groups', citizens: 'Citizens', court: 'Court', courts: 'Courts', council: 'Council',
  business: 'Business interests', security: 'Security services', labour: 'Trade unions', religion: 'Religious institutions',
  media: 'Media', regions: 'Regional governments', wages: 'Pay wages', readiness: 'Combat readiness', budget: 'Budget oversight',
  oversight: 'Independent oversight', competition: 'Market competition', secrecy: 'Confidentiality', succession: 'Succession',
  schools: 'Education policy', transparency: 'Public disclosure', local: 'Local autonomy', procurement: 'Procurement',
  adopted: 'Commitment adopted', withdrawn: 'Withdrawn', raised: 'Target raised', reduced: 'Target lowered',
  adopt: 'Adopt the commitment', withdraw: 'Withdraw the commitment', amend: 'Change the target',
  office: 'In office', leave: 'On medical leave', opposition: 'Opposition', exile: 'In exile', deceased: 'Deceased',
  term: 'Term of office', health: 'Health', approval: 'Government support', economy: 'Economy', food: 'Food', power: 'Power',
  services: 'Public services', deputy: 'Constitutional deputy', social: 'Social', liberal: 'Liberal', conservative: 'Conservative',
  regional: 'Regional', law: 'Passed law', override: 'Bypass parliament', funds: 'Insufficient funds', capital: 'Political capital',
  presidency: 'President', commandDispute: 'Constitutional dispute', consultation: 'Presidential consultation', signature: 'Awaiting presidential signature', standDown: 'Stand down', annex: 'Full annexation',
  territories: 'Selected territories',
  historic: 'Historic frontiers',
  liberate: 'Liberation',
  partition: 'Partition',
  overthrow: 'Overthrow government',
  friendly: 'Friendly government',
  puppet: 'Puppet state',
  protectorate: 'Protectorate',
  limited: 'Limited action', contain: 'Reduce threat', territory: 'Territorial control',
  week: '7-day ceasefire', fortnight: '14-day ceasefire', truce: '30-day ceasefire',
  return: 'Restore sovereign control', civil: 'Transfer civil administration', cede: 'Transfer sovereignty',
  ReturnControl: 'Restore sovereign control', CivilAdministration: 'Transfer civil administration', Cede: 'Transfer sovereignty',
  endorse: 'Endorse the conference', object: 'Reject the conference',
  protection: 'Security', conference: 'Peace conference', vote: 'Vote', veto: 'Veto',
  currency: 'Monetary union', external: 'Using the original currency without a vote', organizing: 'Setting up the monetary authority',
  administration: 'Administration needs funding', reserves: 'Insufficient liquid reserves', issued: 'Independent currency issued',
  issuer: 'No eligible issuing authority', negotiating: 'Awaiting ratification', joint: 'Member of the currency union',
  citizenship: 'Dual citizenship and residence', transit: 'Transit', embassy: 'Embassy', banking: 'Banking access', loan: 'Loan', guarantee: 'Defence guarantee',
  federation: 'Federation', union: 'Personal union', settlement: 'Border settlement', sanctions: 'Financial sanctions',
  embargo: 'Trade embargo', lift: 'Lift restrictions', mandate: 'Political mandate', commerce: 'Trade ties',
  claim: 'Territorial claim', agreement: 'Signed agreement', control: 'Territorial control', response: 'Response',
  pressure: 'Diplomatic pressure', stability: 'Stability', legitimacy: 'Legitimacy', war: 'At war',
  intervention: 'Military intervention', blockade: 'Blockade', accepted: 'Accepted', negotiations: 'Negotiations',
  assent: 'Awaiting assent', reconsider: 'Returned for a new vote', signed: 'Signed',
  request: 'Awaiting your decision', filed: 'Submitted', enacted: 'Passed, awaiting effect', rejected: 'Rejected',
  offered: 'Offer sent', countered: 'Counterproposal sent', counterReceived: 'Counterproposal received', lending: 'Loan granted', provider: 'Guarantee provided',
  expired: 'Expired', implemented: 'Implemented', cancelled: 'Cancelled', delegated: 'Submitted by cabinet',
  declined: 'Declined', failed: 'Failed', approved: 'Approved', suspended: 'Suspended', completed: 'Completed',
  acting: 'Acting deputy', recovery: 'Recovery', retained: 'Mandate renewed', returned: 'Returned to office',
  illness: 'Illness', government: 'Government', dismissal: 'Dismissal', confidence: 'Lost confidence',
  death: 'Death', transition: 'Political transition', occupation: 'Occupation', displaced: 'Occupation', coup: 'Coup', crown: 'Royal succession',
  limit: 'Term limit', election: 'Election', resignation: 'Resignation', restoration: 'Restoration', restored: 'Restored',
  withdrawal: 'Withdrawal agreed', isolation: 'Insufficient diplomatic support', loyalty: 'Insufficient domestic support',
  prioritySet: 'Newer budget instruction', heir: 'Heir', changed: 'Conditions changed', partner: 'Partner withheld consent', duplicate: 'Already in force',
  recognition: 'No diplomatic channel', otherGovernment: 'Partner must authorise this agreement', deployment: 'Deployment authority',
  talks: 'Negotiations', routine: 'Routine business', emergency: 'Emergency authority',
  open: 'In progress', kept: 'Fulfilled', missed: 'Missed', review: 'Review', delivery: 'Delivered services',
  investigation: 'Investigation opened', cleared: 'Cleared', conflict: 'Conflict of interest', transfer: 'Budget transfer',
  staff: 'Insufficient staff', seats: 'Insufficient seats', caretaker: 'Caretaker government', president: 'Presidential veto',
  treasury: 'Treasury unavailable', appropriation: 'No spending authority', authorized: 'Authorised', sunset: 'Authority expired',
  unfunded: 'Insufficient funds', unlawful: 'No legal authority', alternative: 'Different policy', referendum: 'Referendum',
  candidate: 'No eligible party', nomination: 'Party nomination denied', join: 'Join a party',
  Minority: 'Minority of the sovereign', Incapacity: 'Incapacity', Disputed: 'Disputed succession', Interregnum: 'Interregnum',
  debtRatio: 'Public debt to GDP', jobs: 'Employment rate', rail: 'Railway condition', saving: 'Spending cut',
  partyRefusal: 'A party refused the agreement', departure: 'Support withdrawn', portfolio: 'Ministry reassigned',
  brokenPromise: 'Broken commitment', minority: 'Minority government', confidenceReview: 'Confidence review',
  constitutionalCrisis: 'Constitutional crisis', coalition: 'Coalition', career: 'New career', financial: 'Financial settlement',
}
export const topic = (key: string) => nationalAction(key) || t(topics[key] ?? labels[key] ?? key)
export const term = (key?: string | null) => key === 'jointSession' ? tx('Joint session', 'Společná schůze komor') :
  key === 'timing' ? tx('Peace instructions', 'Pokyn k ukončení války') :
  key ? t(labels[key] ?? key) : '—'

export function peaceLabel(mode: PeaceMode) {
  switch (mode) {
    case 'automatic': return tx('Let the simulation decide', 'Automaticky podle situace')
    case 'manual': return tx('Only on my order', 'Jen na můj pokyn')
    case 'objective': return tx('Once the objective is achieved', 'Po splnění cíle')
    case 'urgent': return tx('As soon as possible', 'Co nejrychleji')
  }
}
export function decisionReason(entry: { result: string; reason: string; action?: string; option?: string | null }) {
  if (entry.action && nationalAction(entry.action) && (entry.reason === entry.option || entry.reason === 'unlawful'))
    return nationalOption(entry.reason)
  const { result, reason } = entry
  if (result === 'cancelled' && ['Attack deterred', 'Mandate lost', 'Insufficient readiness'].includes(reason)) return t(reason)
  if (reason === 'cabinet') {
    if (result === 'expired') return tx('Cabinet approval did not arrive in time', 'Vláda návrh včas neprojednala')
    if (result === 'rejected') return tx('Cabinet declined the proposal', 'Vláda návrh odmítla')
    if (result === 'filed') return tx('Cabinet cleared the proposal', 'Vláda souhlasila s předložením')
  }
  if (result === 'cancelled' && reason === 'mandate')
    return tx('The mandate or power to proceed was lost', 'Zanikl mandát nebo pravomoc rozhodnout')
  if (result === 'cancelled' && reason === 'changed')
    return tx('The proposal no longer meets the conditions', 'Návrh už nesplňuje podmínky')
  return term(reason)
}
export const danger = (action: string) => ['war', 'reform', 'resign', 'inherit', 'career', 'plan', 'minister'].includes(action)
export const tally = (votes: number, required: number) =>
  t('In favour') + '\u00a0' + votes + ' · ' + t('Required') + '\u00a0' + required

// Keep the goal separate from the share of the chapter used to fund it.
export function fiscalText(action: string, target: string | null, bill: FiscalTerms) {
  const { value, plan, option, region } = bill
  if (action === 'tax') return t('Income tax') + ' ' + value + ' %'
  if (action === 'budget' && target && option) return chapter(option) + ' → ' + chapter(target) + ' · ' + value + ' %'
  if (action === 'plan' && plan && option) {
    return [t('Target') + ' ' + value + ' %', region && place(region), durationLabel(plan.months, 'month'),
      t('Funding') + ' · ' + chapter(option) + ' ' + plan.share + ' %'].filter(Boolean).join(' · ')
  }
  return ''
}

const reformLabels: Record<string, string> = {
  regional: 'Regional autonomy', proportional: 'Proportional representation',
  market: 'Market economy', social: 'Social market economy', planned: 'Central planning',
}
export const amendmentName = (id: string) => t(reformLabels[id] ?? id)

export function preparationLabel(mode: PreparationMode) {
  return {
    immediate: tx('Immediate', 'Okamžitě'),
    rapid: tx('Rapid assembly', 'Rychlé soustředění'),
    standard: tx('Standard preparation', 'Standardní příprava'),
    thorough: tx('Full preparation', 'Důkladná příprava'),
    covert: tx('Covert preparation', 'Utajená příprava'),
    automatic: tx('At the discretion of the staff', 'Podle vyhodnocení štábu'),
  }[mode]
}

export function decisionDetail(m: { preparation?: PreparationMode; warRegions?: string[]; action: string; option?: string | null; target: string | null; value?: number; region?: string; quality?: number; peaceMode?: PeaceMode }, cabinet?: Cabinet) {
  const { action, option, value } = m
  if (nationalAction(action)) return nationalDetail(m)
  if (action === 'intelligence' && value != null) return tx('Monthly allocation', 'Měsíční částka') + ' · ' + decimal(value / 100) + ' %'
  if (!option) return ''
  if (action === 'war' && option === 'standDown') return tx('Stand down', 'Ukončení příprav')
  if (action === 'minister') {
    const party = cabinet?.people.parties?.find(p => p.id === option)
    return party ? t(party.name) : ''
  }
  if (action === 'emergency') return [term(option), value && value + ' %'].filter(Boolean).join(' · ')
  if (action === 'pledge') return [term(option), option === 'amend' && value != null && value + ' %'].filter(Boolean).join(' · ')
  if (action === 'reform' && option === 'law') return tx('Legislative procedure', 'Zákonný postup')
  if (action === 'reform') return option === 'override' ? term(option) : amendmentName(option)
  if (['treaty', 'peace', 'war', 'party', 'succession'].includes(action))
    return [term(option), m.region && place(m.region), m.warRegions?.map(id => place(id)).join(', '), m.preparation && preparationLabel(m.preparation), m.peaceMode && peaceLabel(m.peaceMode)].filter(Boolean).join(' · ')
  return ''
}

// Link the notice to the submitted text. Two motions with the same subject
// can have different votes and dates, even in one term of office.
export function orderStatus(cabinet: Cabinet, receipt: Receipt) {
  if (receipt.action === 'standing') return tx('Cabinet instruction recorded', 'Pokyn vlády zapsán') + ' · ' + dated(receipt.submitted)
  const office = cabinet.office
  const bill = office.agenda.find(m => m.id === receipt.id)
  const heading = ({ action, target, region }: Pick<Motion, 'action' | 'target' | 'region'>) =>
    action === 'war' && target ? [topic(action), place(target), region && place(region)].filter(Boolean).join(' · ') : topic(action)
  const waiting = (title: string, stage: string, on: string) => {
    const label = stage === 'assent' ? 'Signature deadline' : stage === 'enacted' ? 'Effective on'
      : stage === 'reconsider' ? 'Next vote' : 'Decision due'
    return [title, term(stage), t(label) + ' ' + dated(on)].join(' · ')
  }
  if (bill) return waiting(heading(bill), bill.stage, bill.review)
  for (let i = office.minutes.length - 1; i >= 0; i--) {
    const entry = office.minutes[i]!
    if (entry.motionId !== receipt.id) continue
    const detail = entry.chambers ?
      [t('Lower chamber') + ' · ' + tally(entry.chambers.lowerVotes, entry.chambers.lowerRequired),
        t('Upper chamber') + ' · ' + tally(entry.chambers.upperVotes, entry.chambers.upperRequired)].join(' · ') :
      entry.votes != null && entry.required != null ?
      t('Votes in favour') + ' ' + entry.votes + ' · ' + t('Votes required') + ' ' + entry.required :
      ''
    const reason = ['failed', 'rejected', 'cancelled', 'expired'].includes(entry.result) ? decisionReason(entry) : ''
    return [heading(entry), term(entry.result), reason, detail, dated(entry.on)].filter(Boolean).join(' · ')
  }
  if (!receipt.review) return [topic(receipt.action), term(receipt.result), dated(receipt.submitted)].join(' · ')
  return cabinet.state.date < receipt.review ? waiting(topic(receipt.action), receipt.result, receipt.review) : ''
}
export function subject(cabinet: Cabinet, target?: string | null, action?: string, counterparty?: string) {
  if (counterparty) return place(counterparty)
  if (!target || action === 'procurement') return ''
  if (action === 'minister') return officeName(target, cabinet.model.id, cabinet.model.role)
  if (action === 'reform') return formName(target, cabinet.templates.find(g => g.id === target)?.name)
  if (action === 'tradeCase') {
    const peer = cabinet.powers.find(a => a.id === action)?.choices?.find(o => o.target === target)?.partner
    return peer ? place(peer) : ''
  }
  const party = cabinet.people.parties?.find(p => p.id === target)
  const war = cabinet.wars.find(w => w.id === target)
  if (war) return [place(war.sideA), place(war.sideB)].join(' / ')
  if (['objective', 'peace', 'front', 'nuclear', 'theatre'].includes(action ?? '')) return ''
  if (party) return party.name
  if (labels[target]) return term(target)
  if (cabinet.finances.chapters?.some(c => c.id === target)) return chapter(target)
  return place(target)
}
export function defaultAction(c: Cabinet, item: Pick<Motion, 'action' | 'act'>) {
  const policy = c.office.policy
  if (c.office.continuity && c.office.continuity.scheme.name !== 'legacy')
    return tx('The request expires without your signature. Standing orders run separately.', 'Bez podpisu žádost vyprší. Stálé pokyny se vyhodnocují samostatně.')
  if (policy.scope !== 'advice') {
    if (item.action === 'supplies') {
      if (policy.scope === 'emergency' && !c.office.emergencyUntil) return 'Cabinet may request emergency funds within the limit.'
      return item.act === 'prioritySet' ? 'Your newer budget instruction stands unless you sign this request.' :
        'Cabinet may prioritise relief in the next budget.'
    }
    if (item.action === 'inspection') return 'Cabinet may open an audit.'
    if (item.action === 'corridor' && policy.diplomacy === 'trade') return 'Cabinet may propose a transit treaty.'
    if (item.action === 'mission' && policy.diplomacy === 'cooperation') return 'Cabinet may propose opening an embassy.'
    if (item.action === 'armistice' && policy.peace === 'ceasefire') return 'Cabinet may seek a ceasefire.'
  }
  return 'The request expires without your signature.'
}
export function procedure(c: Cabinet, item: Pick<Motion, 'action'>) {
  const action = ({ supplies: 'prioritize', inspection: 'audit', armistice: 'peace' } as Record<string, string>)[item.action] ?? 'treaty'
  return c.powers.find(a => a.id === action)
}
