import { durationLabel } from '../format'
import { t } from '../observer/locale'
import { nationalAction } from './national'
import { chapter, dated, place } from './catalog'
import type { Cabinet, FiscalTerms, Motion, Response as Receipt } from './model'

const topics: Record<string, string> = {
  supplies: 'Secure essential supplies', inspection: 'Review public procurement', corridor: 'Open a transit corridor',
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
  defence: 'Defence', parties: 'Party groups', citizens: 'Citizens', court: 'Court', courts: 'Courts', council: 'Council',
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
  assent: 'Awaiting assent', reconsider: 'Returned for a new vote', signed: 'Signed into law',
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
  talks: 'Negotiations', routine: 'Routine business', signature: 'Signature required', emergency: 'Emergency authority',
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
export const term = (key?: string | null) => key ? t(labels[key] ?? key) : '—'
export const danger = (action: string) => ['war', 'reform', 'resign', 'inherit', 'career', 'plan'].includes(action)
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

// Link the notice to the submitted text. Two motions with the same subject
// can have different votes and dates, even in one term of office.
export function orderStatus(cabinet: Cabinet, receipt: Receipt) {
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
    const reason = ['failed', 'rejected', 'cancelled'].includes(entry.result) ? term(entry.reason) : ''
    return [heading(entry), term(entry.result), reason, detail, dated(entry.on)].filter(Boolean).join(' · ')
  }
  if (!receipt.review) return [topic(receipt.action), term(receipt.result), dated(receipt.submitted)].join(' · ')
  return cabinet.state.date < receipt.review ? waiting(topic(receipt.action), receipt.result, receipt.review) : ''
}
export function subject(cabinet: Cabinet, target?: string | null) {
  if (!target) return ''
  const party = cabinet.people.parties?.find(p => p.id === target)
  const war = cabinet.wars.find(w => w.id === target)
  if (war) return [place(war.sideA), place(war.sideB)].join(' / ')
  if (party) return party.name
  if (labels[target]) return term(target)
  if (cabinet.finances.chapters?.some(c => c.id === target)) return chapter(target)
  return place(target)
}
export function defaultAction(c: Cabinet, item: Motion) {
  const policy = c.office.policy
  if (policy.scope !== 'advice') {
    if (item.action === 'supplies') {
      if (policy.scope === 'emergency' && !c.office.emergencyUntil) return 'Cabinet may request emergency funds within the limit.'
      return item.act === 'prioritySet' ? 'Your newer budget instruction stands unless you sign this request.' :
        'Cabinet may prioritise relief in the next budget.'
    }
    if (item.action === 'inspection') return 'Cabinet may open an audit.'
    if (item.action === 'corridor' && policy.diplomacy === 'trade') return 'Cabinet may propose a transit treaty.'
    if (item.action === 'armistice' && policy.peace === 'ceasefire') return 'Cabinet may seek a ceasefire.'
  }
  return 'The request expires without your signature.'
}
export function procedure(c: Cabinet, item: Motion) {
  const action = ({ supplies: 'prioritize', inspection: 'audit', armistice: 'peace' } as Record<string, string>)[item.action] ?? 'treaty'
  return c.powers.find(a => a.id === action)
}
