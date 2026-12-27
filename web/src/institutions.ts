import { numberFormat } from './format'
import { t } from './observer/locale'

export const institutions = [
  ['head', 'Head of state'], ['cabinet', 'Cabinet'], ['parliament', 'Parliament'], ['courts', 'Courts'],
  ['regions', 'Regional authorities'], ['military', 'Military leadership'], ['party', 'Party leadership'],
  ['clergy', 'Religious bodies'], ['business', 'Business interests'], ['communities', 'Civic organizations'],
] as const
export type Institution = typeof institutions[number][0]
export type Weights = Record<Institution, number>
export interface ChamberBalance {
  cabinet: number; allies: number; opposition: number; unassigned: number; vacant: number; total: number
}

export interface ConstitutionalSummary {
  id: string
  level: string
  form: string
  system: string | null
  authority: string | null
  succession: string | null
  structure: string | null
  suspended: boolean
  emergency: boolean
  legal: Weights | null
  actual: Weights | null
  trust: Weights | null
  relationship: string | null
  chamber: ChamberBalance | null
  legitimacy: number | null
  stability: number | null
  capacity: number | null
  distortion: number | null
}

export interface ConstitutionalComparison {
  date: string; branchId: string; revision: number
  left: ConstitutionalSummary; right: ConstitutionalSummary
}

interface Investiture {
  on: string; rule: string; secondBallot: boolean
  votes: { total: number; yes: number; no: number; abstain: number; absent: number; vacancies?: number }
}

export interface ConstitutionalReport {
  summary: ConstitutionalSummary
  procedure: {
    assent: string; dissolution: string; dissolutionInterval: number; constructive: boolean
    earlyVote?: string | null; electionDays?: number | null
    limits?: {
      firstMonths: number; lastMonths: number; overlap: boolean; retainCalendar: boolean; oncePerYear: boolean
      formationException: boolean
    } | null
    formation?: {
      attempts: number; intervalDays: number; ranked: boolean; minimumDays: number; minimumMonths: number
      mandatory: boolean; independentCaretaker: boolean; ordinaryWindow: number; overrideInterval: boolean
    } | null
    ministry?: {
      censure: string; nominationDays: number; dismissible: boolean; onPresidency: boolean
      onLegislature: boolean; majorityNominee: boolean; protectedMonths: number; retryMonths: number
      refusals: number; appointOnRefusal: boolean; chambers: string; dissolveDays: number
      eitherMayCensure: boolean; repeatDissolution: boolean; annualCensure: boolean; actingOnRefusal: boolean
    } | null
    impeachment: boolean; appropriationMonths: number | null; indirectYears: number
    emergencyTerm: number; renewals: number; deployment: string; reviewMonths: number
    guardianReview: boolean; negativeConfidence: boolean; investiture: string
  }
  confidence: boolean; warChamber: string; ratificationDays: number | null; territorialDefence: boolean
  head: string | null; cabinet: string | null; relationshipMonths: number | null
  friction: number | null; securityShare: number | null; communityVeto: boolean; chiefs: string
  mandatoryBallot: boolean; excluded: number; oligarchic: boolean; districts: number; constituent: boolean
  formation?: { rejections: number; firstRejection: string | null; due: string } | null
  ordinaryPoll?: string | null
  investiture?: Investiture | null
  upperInvestiture?: Investiture | null
  nomination?: {
    requested: string; due: string; party: string; refusals: number; substitute: boolean
  } | null
  censure?: {
    on: string; rule: string; total: number; yes: number; required: number; outcome: string
    upperTotal?: number | null; upperYes?: number | null; upperRequired?: number | null
    publicSupport?: number | null; upperOnly: boolean
  } | null
  premier?: {
    formationDays: number; stage: 'Poll' | 'Runoff' | 'Formation' | null; due: string | null
    first: string | null; second: string | null
  } | null
  mandate?: {
    years: number | null; limit: number | null; next: string | null; acting: boolean; round: number; votes: number
    joint?: {
      terms: number; confidenceDissolves: boolean; nominees: string[]
      result?: { date: string; votes: number; total: number; candidates: number } | null
    }
  } | null
  earlyVote?: {
    on: string; rule: string; approved: boolean; required: number; quorum: number
    votes: { total: number; yes: number; no: number; abstain: number; absent: number; vacancies?: number }
  } | null
  legislature?: {
    stalledMonths: number; budgetMonths: number; appropriations: string; dissolved?: string | null
    lastRejection?: string | null; dispute?: string | null; caretakerUntil?: string | null
    case?: { filed: string; party: string | null; votes: number; required: number; status: string; decided?: string | null } | null
  } | null
  emergency?: {
    cause: string; declared: string; expires: string; renewals: number; outcome: string
    ended: string | null; votes: number; seats: number
  } | null
  ratification?: {
    date: string; previous: string; proposed: string; amendment: boolean; passed: boolean
    yes: number; delegates: number; support: number | null; turnout: number | null; objection?: string | null
  } | null
  crown?: {
    rule: string; acceded: string | null; regency: string; hasHeir: boolean; rivalClaim: boolean
    shared: boolean; termYears: number | null; rotating: boolean; support: number | null
  } | null
  committee?: {
    basis: string; seats: number; reformSeats: number; jointOffice: boolean; generations: number
    vacancy: number; purges: number
    decision: { date: string; motion: string; votes: number; seats: number } | null
  } | null
  college?: {
    members: number; consensus: number; chairSince: string; rotationMonths: number | null; affiliations: string[]
  } | null
  deployments?: {
    conflict: string; opponent: string
    consent: {
      mission: string; status: string; basis: string; on: string; reviewOn: string | null
      votes: number; seats: number; upperVotes: number; upperSeats: number
    }
  }[] | null
}

export const relationship: Record<string, string> = {
  Unified: 'Unified executive', Coalition: 'Coalition', Cohabitation: 'Cohabitation',
  DividedLegislature: 'President without a majority', Independent: 'Independent executive',
  Collective: 'Collective executive', Interim: 'Interim cabinet', Suspended: 'Suspended',
}
export const structure: Record<string, string> = {
  Unitary: 'Unitary state', Devolved: 'Regional autonomy', Federal: 'Federal state', Confederation: 'Confederation',
}

const format = numberFormat({ maximumFractionDigits: 1 })
export function points(score: number | null | undefined) {
  return score == null ? '—' : format.format(score)
}

export function translated(key: string | null | undefined, names?: Record<string, string>) {
  return key ? t(names?.[key] ?? key) : '—'
}

export function shareOfSeats(summary: ConstitutionalSummary) {
  const b = summary.chamber
  return b && b.total > b.unassigned + b.vacant ? (b.cabinet + b.allies) + ' / ' + (b.total - b.vacant) : '—'
}
