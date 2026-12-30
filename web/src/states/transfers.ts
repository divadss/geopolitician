import { chapters, type Appointment, type Cabinet, type Note, type Policy } from './model'

export type Transfer = { source: string; destination: string; share: number }
export type Lines = Appointment['chapters']
export type StatementReview = { note: Note; mode: 'paid' | 'revenue'; targets: string[] }

// Follow the implemented measure to the actual cash entries. Approval alone is
// insufficient. Annual pension indexation has no single monthly receipt.
export function statementFor(note: Note): StatementReview | undefined {
  if (note.result !== 'implemented') return
  if (note.action === 'budget' && note.bill?.option && note.target)
    return { note, mode: 'paid', targets: [note.bill.option, note.target] }
  if (note.action === 'tax') return { note, mode: 'revenue', targets: ['tax'] }
  if (note.action === 'levy' && note.option && note.option !== 'pensionIndex')
    return { note, mode: 'revenue', targets: [note.option] }
}

export const funded = (lines: Lines) => lines?.filter(l => chapters.includes(l.id) && l.total > 0) ?? []

export function validTransfer(lines: Lines, draft: Transfer, destinations = chapters, limit = 20) {
  return Number.isInteger(draft.share) && draft.share >= 1 && draft.share <= limit &&
    draft.source !== draft.destination && funded(lines).some(l => l.id === draft.source) &&
    destinations.includes(draft.destination) && chapters.includes(draft.destination) &&
    !!lines?.some(l => l.id === draft.destination)
}

export function adjustment(line: string, rows: Lines, draft: Transfer) {
  const moved = (rows?.find(l => l.id === draft.source)?.total ?? 0) * draft.share / 100
  return line === draft.source ? -moved : line === draft.destination ? moved : 0
}

// Apply the same monthly limits as WorldEngine.FreeCash and AvailableCredit.
// Use the last settled cash and credit figures. A larger cap is not a new loan.
export function fiscalSpace(budget: Cabinet['finances'], policy: Policy) {
  const part = (percent: number, ceiling: number) => budget.output != null && Number.isInteger(percent) &&
    percent >= 0 && percent <= ceiling ? budget.output * percent / 100 : null
  const reserve = part(policy.reserve, 20)
  const cap = part(policy.borrowing, 25)
  const cash = budget.cash != null && budget.held != null && reserve != null
    ? Math.max(0, budget.cash - budget.held - reserve) : null
  const credit = budget.limit != null && budget.issued != null && cap != null
    ? Math.max(0, Math.min(budget.limit, cap) - budget.issued) : null
  return { reserve, cap, cash, credit }
}
