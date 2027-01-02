import type { Flag } from './flags'
import { request, ApiError } from '../api'

export function stateApi<T>(world: string, endpoint: string, body?: unknown, signal?: AbortSignal, queued?: () => void) {
  return request<T>('/' + encodeURIComponent(world) + '/states/' + endpoint, {
    signal, cache: 'no-store', ...(body === undefined ? {} :
      { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }),
  }, queued)
}
export function problem(error: unknown) {
  if (error instanceof ApiError) {
    if (error.status === 401 || error.status === 403) return 'Sign in again to continue.'
    if (error.status === 409) return error.message
  }
  return 'Could not verify the current state. Refresh before trying again.'
}

export type Policy = { reserve: number; borrowing: number; priority: string; defence: string; peace: string; diplomacy: string; scope: string }
export function defaultPolicy(): Policy {
  return { reserve: 2, borrowing: 8, priority: 'Healthcare', defence: 'territorial', peace: 'talks', diplomacy: 'trade', scope: 'routine' }
}
export const chapters = ['Education', 'Healthcare', 'PublicOrder', 'Administration', 'Research',
  'Economy', 'Maintenance', 'Construction', 'Defence', 'Benefits', 'Emergency']
export type Charter = {
  structure: string; chambers: number; years: number; terms: number; assent: string; succession: string; autonomy: string
  ballots: string; economy: string; money: string; languages: string; religion: string; denomination?: string | null; capital: string | null
  alignment: string; service: string
}
export type Power = 'Decide' | 'Consent' | 'Propose' | 'Negotiate' | 'Excluded'
export type Form = {
  id: string; name: string; role: string; executive: string; head: string; competition: number; checks: number; liberties: number
  headPower: number; crown: string; authority: string; limit: string; mandate: string; powers: Record<string, Power>
}
export type Article = { field: keyof Charter; value: string; effect: string; premium: number }
export type Government = {
  appointment: string; paths: { id: string; risk: number }[]
  articles?: Article[]; model: Form; defaults: Charter; premium: number; distance: number; obstacle: string | null
}
export type Route = {
  id: string; name: string; premium: number; risk: number; summary: string; requirement: string; effect: string
  obstacle: string | null; partner: string | null; initialCapital: number; seizure: boolean
}
export type Price = {
  id: string; credits: number; outputPoints: number; populationPoints: number; areaPoints: number; factors: Record<string, number>
  residents: number; outputUsd: number; areaKm2: number; coastKm: number; port: string; neighbours: number; externalNeighbours: number
  airport: boolean; harvestCover: number | null; energyCover: number | null; foodMonths: number | null
}
export type Offer = {
  parent: string; country: string; region: string; regionName: string; date: string; effective: string; obstacle: string | null
  price: Price; currency: string; share: number; outputShare: number; support: number; turnout: number; garrison: number
  nuclearWithdrawal: boolean; capital: boolean; isolated: boolean; federalPartner: string | null; routes: Route[]; forms: Government[]
}
export type Options = { branchId: string; paused: boolean; enabled: boolean; version: number; cities: string[]; offer: Offer }
export type Region = { id: string; name: string; parent: string; country: string; credits: number }
export type Draft = {
  parent: string; region: string; route: string; form: string; name: string; flag: Flag; charter: Charter; policy: Policy | null
}
export type Order = { id: string; branch: string; draft: Draft; credits: number; version: number; effective: string; settlement: string; flexibleDate?: boolean }
export type Quote = Omit<Order, 'id' | 'branch'> & {
  basePrice: number; articlePrice?: number; routePrice: number; charterPrice: number; role: string; risk: number; partner: string | null; compensation: number
}
export type Confirmation = { branchId: string; paused: boolean; enabled: boolean; date: string; quote: Quote; offer: Offer }
export type Claim = {
  world: string; order: Order; stateId: string; confirmed: string; effective: string; status: 'Preparing' | 'Founded' | 'Cancelled'; reason: string | null
}
export type Position = { country: string; basis: string; sanctions?: boolean; embargo?: boolean; recognition: boolean; transit: boolean; embassy: boolean; settlement: boolean; credit: boolean }
export type Relations = {
  reviewed: string; response: string; positions: Position[]
  treaties: { kind: string; partner: string; suspended?: boolean; on: string; expires: string | null; ended: string | null; amountUsd: number; subject?: string
    credit?: { original: number; outstanding: number; repaid: number; interest: number; relief: number; overdue: boolean } }[]
  unitedNations: { on: string; councilYes: number; councilNo: number; vetoes: string[]; assemblyYes: number; assemblyNo: number; abstentions: number; admitted: boolean } | null
}
export type PensionDivision = {
  recipients: number; retained: number; monthly: number; retainedMonthly: number; previousMonthly: number
  cohorts: { band: string; shortService: number; standard: number; longService: number; recipients: number
    insuredYears: number; yearsElsewhere: number; monthly: number }[]
}
export type PensionSettlement = {
  through: string; foreignRights: number; domesticRights: number; transfer: number; balance: number; received: number; sent: number
  hold?: 'dissolved' | 'exile' | 'treasury' | 'war' | 'liquidity' | null
}
export type Partition = {
  pensions?: PensionDivision | null
  on: string; currency: string; share: number; residents: number; output: number; debt: number; cash: number; stabilization: number
  reservesUsd: number; fundUsd: number; arrears: number; deposits: number; loans: number; army: number; defectors: number
  bases: number; foodStock: number; energyStock: number; gridCapacity: number; transit: string | null; replacementSeat: string | null
  firstInstalment: number; outstanding: number; pensionRecipients?: number | null
}
export type DebtHandover = {
  settled?: string | null; intergovernmental: number; advances: number; overdue: number
  claims: { group: string; creditor?: string | null; original: number; balance: number; reviewed?: string | null
    consent: boolean | null; reason?: string | null; principalPaid: number; interestPaid: number; writtenOff: number
    revaluation: number; viaPredecessor: number; advances: number; overdue: number }[]
}
type Reaction = { on: string; text: string; capital: number; party?: string | null; country?: string | null }
export type Story = {
  appointment?: string; local?: Reaction | null; garrison?: Reaction | null; trade?: Reaction | null
  withdrawal?: { on: string; dispatched: number; diverted: number }
}
export type State = {
  dissolvedOn?: string | null
  story?: Story | null
  debtHandover?: DebtHandover | null
  pensionSettlement?: PensionSettlement | null
  nameHidden: boolean; flagHidden: boolean
  date: string; id: string; parent: string; name: string; region: string; flag: Flag; effective: string; route: string
  gateway?: { port: string; transitAvailability: number } | null
  monetary?: { stage: string; code: string; reviewed: string; settlements: number; backingUsd: number; requiredUsd: number; partner: string | null }
  originalCharter?: Charter | null; federalMembers?: string[] | null
  charter: Charter; partition: Partition; citizenshipAccess: boolean; paid: number; late: number; foundingForm: string; form: string | null
  role: string | null; party: string; status: string; claimant: string | null; host: string | null; member: boolean; diplomacy: Relations
}
export type Checkpoint = {
  on: string; cash: number; debt: number; residents: number; output: number; personnel: number; losses: number
  fronts: number; approval: number; food: number; power: number
}
export type Talks = { offer?: string; response?: string; years?: number; share?: number }
export type Proposal = {
  id: string; topic: 'treaty' | 'peace'; clause: string; applicant: string; offered: string; expires: string; round: number
  years: number; share: number; amountUsd: number; region?: string; dispute?: string
  sender: { country: string; authority: string }; recipient: { country: string; authority: string }
}
export type ProgrammeTerm = { months: number; share: number }
export type FiscalTerms = { value: number; option?: string | null; plan?: ProgrammeTerm | null; region?: string | null }
export type ProgrammeProposal = { target: string; option: string; value: number; region?: string; plan: ProgrammeTerm }
export type WarReaction = 'defend' | 'contain' | 'recover' | 'talks'
export type CampaignRule = { metric: string; value: number; action: WarReaction; also?: string | null
  threshold: number; either: boolean; resumeDays: number }
export type CampaignDirective = {
  days: number; overseas: number; home: number; callup: number; debt: number; acceptable: number; delegatedDays: number
  aim: string; priority: string; reinforce: string; spending: string; aid: string; boundary: string
  audit: boolean; preserve: boolean; observers: boolean; reparations: number
  settlement: string; recovery: string; withdrawal: string; relations: string
  first?: CampaignRule | null; second?: CampaignRule | null
}
export type CampaignObservation = {
  on: string; committed: number; engaged: number; supply: number; readiness: number; equipment: number
  losses: number; progress: number; action: string; reason: string; fronts: number; isolated: number
  enemyReported: number; lastContact?: string | null; confidence: number; discrepancies: number
  correction: number; secondary: number; costUsd: number; relief: number; worn: number
}
export type CampaignRecord = {
  issued: string; clearSince?: string | null; stalledSince?: string | null; current: CampaignObservation
  history: CampaignObservation[]; decisions: {on: string; decision: string; basis: string; theatre?: string | null}[]
}
export type StaffFront = {
  id: string; regionId: string; administrator: string; phase: string; present: number; cohesion: number; wear: number
  lineDays: number; delivery: number; ammunition: number; isolation: number; fatigue: number; withdrawal?: string | null
  trauma: number; routes: number; incoming: number; failures: number
  condition?: { role: string; ready: number; assigned: number; transit: number; unserviceable: number }[] | null
}
export type CampaignLimits = { scope: 'general' | 'regional' | 'objective'; response: WarReaction
  directive?: CampaignDirective | null
  military: number; civilian: number; outputPercent: number }
export type StaffReport = { on: string; confirmedOn: string; reported: number; confirmed: number; contactDays: number
  shortages: number; overloaded: number; retreats: number; blackouts: number; advances: number; peakCommitment: number
  fronts?: StaffFront[]; review?: CampaignRecord | null; personnel?: number; annualOutput?: number
  publicDeaths?: number; wounded?: number; diedOfWounds?: number
  assistance?: { donor: string; delivered: boolean; kits: number; volunteers: number; defenceOnly: boolean; usable: number }[] | null
  secondaryAim?: string; support?: number; exhaustion?: number; civilDeaths?: number
  limited: boolean; assessment?: string | null }
export type PeaceMode = 'automatic' | 'manual' | 'objective' | 'urgent'
export const preparationModes = ['automatic', 'immediate', 'rapid', 'standard', 'thorough', 'covert'] as const
export type PreparationMode = typeof preparationModes[number]
export type Motion = { preparation?: PreparationMode; warRegions?: string[]; limits?: CampaignLimits; peaceMode?: PeaceMode; counterparty?: string; plan?: ProgrammeTerm; region?: string; withdrawal?: { controller: string; battleId: string }; talks?: Talks; id: string; mandate: number; action: string; target: string | null; option: string | null; value: number
  filed: string; review: string; stage: string; authority: string; sponsor: string; cost: number; quality?: number; origin?: string; act?: string | null }
export type Note = { preparation?: PreparationMode; warRegions?: string[]; limits?: CampaignLimits; peaceMode?: PeaceMode; counterparty?: string; motionId?: string; on: string; action: string; result: string; reason: string; authority: string; sponsor: string
  option?: string; region?: string; value?: number; quality?: number
  bill?: FiscalTerms
  chambers?: { lowerVotes: number; lowerRequired: number; upperVotes: number; upperRequired: number }
  target: string | null; cost: number; votes: number | null; required: number | null }
export type CoalitionSeat = { party: string; outside: boolean; portfolio?: string; pledge?: string }
export type Condition = { join: string; metric: string; comparison: string; threshold: number }
export type PactOptions = { member?: string; clause?: string; minimum?: number; penalty?: number; arbitration?: boolean; region?: string; across?: string }
export type CabinetVisit = { notice?:string; draft?:string; last?: Checkpoint; severity: number; digest: boolean; handled: string[] }
export type InstructionEdit = {
  condition?: Condition; after?: string; group?: string; terms?: PactOptions
  kind: string; key?: string; area?: string; mode?: string; amount?: number; days?: number
  metric?: string; comparison?: string; threshold?: number; priority?: number; partner?: string; item?: string; message?: string
}
export type StandingRule = {
  condition?: Condition; after?: string; group?: string; consumed?: string
  id: string; key: string; metric: string; comparison: string; threshold: number; priority: number
  until?: string; amount: number; partner?: string; last?: string; asked?: string; replyBy?: string; declined?: boolean; subject?: string
}
export type Scheme = {
  name: string; ministries: { area: string; mode: string; ceiling: number }[]; rules: StandingRule[]; forbidden: string[]
  budget: number; responses: number; guard?: boolean; pauseWorks: boolean
}
export type CabinetAccord = {
  region?: string; volume:number; supplied:number; buyerMisses:number; sellerMisses:number; fault?:string; terms?:PactOptions
  memberAccepted?:boolean; penaltyPaid:number; signedOn?:string; principal:number; disclosed:boolean
  id: string; kind: string; from: string; to: string; proposer: string; scale: number; months: number; secret: boolean
  offered: string; due: string; round: number; status: string; delivered: number; paidUsd: number; missed: number; third?: string
}
export type Remit = { economy:number; defence:number; households:number; stability:number; diplomacy:number; risk:number; debtLimit:number; delegated:string[]; until:string; crisis?:string; effectiveRisk:number; history:Checkpoint[] }
export type Meeting = { id:string; kind:string; sponsor:string; members:string[]; votes:string[]; target?:string; amount:number; rate:number; months:number; on:string; due:string; status:string; stage:number; principal:number; paid:number; parent?:string; condition?:string; region?:string; treaty?:string; misses:number }
export type CivicCase = { id:string; kind:string; target?:string; option?:string; amount:number; on:string; due:string; result?:string; value?:number; party?:string }
export type NationalInitiative = {
  kind:string; region:string; status:string; started:string; due:string; stages:number; instalment:number
  completed:number; paid:number; delays:number; closed?:string
}
export type PublicAffairs = {
  economicPolicy?: import("./production").ProductionPolicy | null
  production?: import("./production").ProductionOrder | null
  grants?: { culture: number; sport: number } | null
  recreation?: import('../api').RecreationReport | null
  prestige:number; research:number; resistance:number; reviewed?:string
  unions:{sector:string;members:number;density:number;fundDays:number;pressure:number;months:number;demand:number;absent:number;opened?:string
    contract?:{kind:string;amount:number;years:number;until:string;lastPaid:number;missed:number}}[]
  campaign?:{cause:string;months:number;support:number;districts:string[];organized:boolean;coordinated:boolean}
  memory:{group:string;balance:number;kept:number;broken:number;last:string}[]
  initiative?:NationalInitiative; archive:NationalInitiative[]
}
export type Continuity = {
  bargaining?:{raise:number;years:number;alternative:string;spending:number;investmentFloor:number;contributionLimit:number;duration:number;partner?:string;until:string}
  experience?:{issue:string;approach:string;successes:number;failures:number;last:string}[]
  sideAgreements?:{bill:string;party:string;chapter:string;signedOn:string;until:string;exposed?:string;result?:string}[]
  civic?: {matters:CivicCase[]; compromises:{bill:string;party:string;chapter:string;until:string}[];weights:{metric:string;importance:number}[]; distortion:number; control:number; rival?:string; successor?:string; safePassage?:string; liberalisation:number}
  executions?: {rule:string;motion:string;key:string;filed:string;opening:number;closing?:number;completed?:string}[]
  remit?:Remit
  history?: { on: string; scheme: Scheme; until?: string }[]
  costs?: { area: string; cost: number }[]
  peace?: Scheme
  outcomes?: { key: string; target?: string; on: string; due: string; initial: number; cost: number; closing?: number; annualService: number; nextService?: string }[]
  politics?: { promises: { metric:string; initial:number; target:number; due:string; closing?:number; judged?:string }[]
    trust: { area:string; trust:number }[]; deals: {party:string; area:string; until:string}[]; dissent:number; challenge?:string; cases:number; leak?:string }
  receiveRelief?: boolean
  accords?: CabinetAccord[]
  dilemmas?: { approach?:string; years?:number; delegated?:boolean; urgency?:number; current?:number; id: string; issue: string; subject?: string; on: string; due: string; choice?: string; result?: string; opening: number; level?:number; demand?:string; rival?:string; offer?:number }[]
  scheme: Scheme; until?: string; deputy?: string; deputyUntil?: string; templates: Scheme[]
  opening?: Checkpoint; hundred?: Checkpoint; annual?: Checkpoint
  log: { on: string; key: string; reason: string; result: string; metric?: string; observed?: number; motion?: string; subject?: string }[]
  letters: { id: string; sender: string; recipient: string; topic: string; on: string; expires: string; body: string; reply?: string; confidential: boolean }[]
  assignments: { id: string; key: string; target?: string; on: string; review: string; status?: string; completed: number; paid: number; stages: number; contract: number; hold?: string; delays: number }[]
}
export type Office = {
  continuity?: Continuity
  agreement?: { lead: string; signedOn: string; confidenceOn?: string | null;
    partners: { seat: CoalitionSeat; target?: number; deadline?: string; departed?: string; cause?: string }[] }
  leader: {
    mandate: number; generation: number; born: string; dead?: string | null; since: string; status: string; form: string; health: number
    popularity: number; standing: number; capital: number; host: string | null; cause: string | null; campaigning: boolean
    leaveUntil: string | null; elected: number
  }
  policy: Policy; interests: { id: string; influence: number; trust: number; demand: string }[]
  agenda: Motion[]; minutes: Note[]
  terms: { generation: number; form: string; party: string | null; entry: string; opening: Checkpoint
    departure: string | null; closing: Checkpoint | null; kept: number; broken: number; crises: number }[]
  goals: { allocation?: { source: string; amount: number; region?: string; lastPaidUsd?: number }; unavailable?: boolean
    metric: string; office: string; funding: string; opening: number; target: number; current: number; started: string
    deadline: string; status: string; mandate: number; decision: string | null; originalTarget: number | null; decidedOn: string | null
    interruptions: number; delivered: number; paid: number; routes: number }[]
  auditDue: string | null; procurementCases: number; intelligenceDirected?: boolean; intelligenceStaff: number; intelligenceSpending: number
  movement?:string; appointedHeir: string | null; coalition: string | null; party: string | null; platformSigned: string | null
  additionalRelief?: {kind:string;until:string;monthly:number}[]
  checkpoint: Checkpoint; nextReview: string | null; emergency: string | null; emergencyUntil: string | null; monthlyEmergency: number
}
export type Approval = { body: string; members: number; required: number; upperMembers: number | null; upperRequired: number | null }
export type DecisionChoice = { option: string; passage?: string; target?: string; region?: string; partner?: string; current?: number; observed?: number; instruction?: number
  standing?: boolean; active?: boolean; max?: number; min: number }
export type Defence = {
  activePersonnel: number; mobilizedPersonnel: number; reserves?: number; lastCallups: number; lastReleases: number
  serviceSystem?: string; doctrine?: string; orders?: { reservePercent?: number; service?: string; doctrine?: string; doctrineOrderedOn?: string; recruitment?: number; alert?: number }
  nuclear?: { available: number; pledged: boolean; alert: number }
  currency: string; budget: number; ceiling?: number; lastMonthlySpending?: number; readiness?: number
  branches?: { id: string; personnel?: number; spent?: number }[]
  service?: { recruits: number; training: number; graduates: number; departures: number }
  offers: { type: string; branch: string; crewPerUnit: number; price: number; instalments: number; qualityLimit: number; lines?: { supplier:string; plant:string; grade:number; foreign:boolean; capacity:number }[] | null }[]
  sites?: { region: string; branches: string[]; infantry: number; unallocated: number }[]
  purchases: { type: string; quantity: number; regionId: string; status: string; plant?: string; supplier?: string; held?: number; instalments: number; paid: number; monthlyPayment: number }[]
}
export type Legal = {
  choices?: DecisionChoice[]
  amendments?: string[]
  returnRegions?: string[]
  nextRequestOn?: string
  id: string; power: Power; authority: string; sponsor: string; days: number; enactmentDays: number; mayReturn?: boolean; obstacle: string | null
  approval?: Approval | null; reconsider?: Approval
}
export type Frontier = {
  crossings?: { from: string; to: string; country: string; obstacle: 'war' | 'contested' | 'occupation' | 'administration' | null }[]
  districts: { region: string; sovereign: string; administrator: string; treasury: string; occupier: string | null;
    contested: boolean; open: boolean; effective: string | null }[]
  borders: { country: string; legal: boolean; civil: boolean; passage: boolean; atWar: boolean; across: string[]; territorialTargets: string[] }[]
}
export type ReceiptId = 'income' | 'social' | 'health' | 'standard' | 'reduced' | 'excise' | 'company' | 'property'
  | 'customs' | 'extraction' | 'dividends' | 'fees' | 'grants' | 'recovered' | 'production'
export type BudgetPeriod = {
  last: string; paid: number; due: number; total: number
  revenue: Record<ReceiptId, number>; chapters: { id: string; paid: number }[]
}
export type BudgetSettlement = { current: BudgetPeriod; previous?: BudgetPeriod | null }
export type PartnerOpinion = { towardPartner: number; fromPartner: number }
export type RuralBrief = {
  stock:number;balance:number;protests:number;emergency:boolean;hasLicences:boolean
  foodImportShare:number;fertiliserImportShare:number;timberImportShare:number
  policy?:{days:number;export:number;logging:number;protected:number;licences:number;emergency:boolean
    grants?:{name:string;paid:number;level:number}[]}
}
export type MaterialBrief = {
  mineral:string;coverage:number;stockDays:number;critical:boolean;dependence:number;demand:number;supplier?:string
  strategicDays:number;target:number;quota:number;embargo?:string;emergency:boolean;triggered:boolean
  exported:number;extracted:number;mines:boolean;survey:boolean;foreign:boolean;paidSurvey:boolean;paidMine:boolean;takeover:boolean
}
type WarConsent = { basis: string; mission: string; status: string
  votes: number; seats: number; upperVotes: number; upperSeats: number; reviewOn?: string }
export type MilitaryAct = { actor: string; vote: string; twoThirds: boolean; upperMajority: boolean; emergencyDays: number }
export type Council = {
  constitution?: { commander: string; control: string; declaration: MilitaryAct; mobilization: MilitaryAct
    wartimeCommander?: string; emergencyReserveLimit?: number; executiveReserveLimit?: number }
  callup?: WarConsent; hasForces: boolean
  emergency?: WarConsent; priority?: string; reportedLosses: number
  commander: string; civilAuthority: string; canOrder: boolean; countersign: boolean; defensiveOnly: boolean
  deployment?: string; chambers: string; presidentialParty?: string; appointment: string
  planning: number; professionalism: number; loyalty: number; tension: number; met?: string; response?: string
  orders: { posture: string; risk: string; protection: string; branch: string; bombing: string; tempo: string
    delegation: string; reserve?: number; theatre?: string; pauseUntil?: string; lossLimit?: number }
  advice?: { defence: string; foreign: string; treasury: string; intelligence: string }; limitReached: boolean
  minutes?: { on: string; decision: string; basis: string; theatre?: string }[]
  review: { goal: string; losses?: number; consent?: WarConsent }[]
}
export type PublicOrder = {
  protest: number; mobilizedMonths: number; memory: number; radicalization: number
  sanctioned: boolean; detained: number; curfews?: string[]
  last?: {
    on: string; response: string; local: boolean; settled: boolean; constraint?: string; sanctions: boolean
    impacts: { region: string; intensity: number; arrests: number; injuries: number; deaths: number; curfew: boolean }[]
  }
}
export type Cabinet = {
  publicOrder?: PublicOrder
  council?: Council
  meetings?: Meeting[]
  briefing?: { communities?:import('../communities').PopulationProfile;faith?:import('../faith').FaithCabinet;commerce?:import('../commerce').CommerceBrief;rural?:RuralBrief;materials?:MaterialBrief[];tradingPartners?:string[];affairs?:PublicAffairs; drivers?:{energy?:number;harvest?:number;inputs?:number;employment:number;retrained:number;automated:number}; peers:{id:string;growth?:number;unemployment:number;inflation?:number;support:number}[];growth?:number;inflation?:number;unemployment:number;vacancies:number; workers:number; physical:number[];prices:number[];jobs:number[];factors:{name:string;points:number}[]; dates:{kind:string;on:string;peer:string}[];pacts:{id:string;members:string[]}[]; districts:{id:string;support:number}[]; guarded:boolean; referendum:boolean; dissolution:boolean; electoral:boolean; assembly:boolean; independent:boolean; transition:boolean; groups:{id:string;loyalty:number;influence:number}[] }
  clock?: { speed: number; paused: boolean; phase: number; branchId: string }
  points?: { id: string; latitude: number; longitude: number }[]
  wings?: { name:string; share:number; loyalty:number }[]
  reliability?: { on: string; peer: string; kind: string; outcome: string; change: number }[]
  choices?: { capacity: number; effectiveness: number; monthlyOutput: number; energy: Record<string,string[]>; restricted: string[]; measures: Record<string, string[]>; partners: string[]; suppliers: string[] }
  safeguards?: { food?: string; power?: string; exchange?: string; evacuation?: string; district?: string }
  bankShortfall?: boolean
  peaceLimits?: { reparations: number; observers: boolean }
  standingActions: { key: string; area: string; action: string; option?: string; min: number; max: number }[]
  indicators: string[]; departments: string[]; deputies?: { id: string; role: string }[]
  projects: { key: string; chapter: string; metric: string }[]
  blocs?: { name: string; influence: number; loyalty: number; ambition: number }[]
  stability?: number; corruption?: number; poll?: string
  opinions?: Record<string, PartnerOpinion>
  currency?: string; flagId?: string; defence?: Defence
  transition?: { route: string; from: string; to: string; on: string; incident?: string; incidentOn?: string }
  balance?: { debtRatio: number | null; employment: number | null; rail: { region: string; quality: number; inProgress: boolean; paidUsd: number; costUsd?: number }[] }
  frontier?: Frontier; proposals?: Proposal[]; counterparts?: string[]
  state: State; today: Checkpoint; age: number; office: Office; powers: Legal[]; model: Form
  templates: Pick<Form, 'id' | 'name' | 'role' | 'powers' | 'crown'>[]
  people: {
    languageServices?: { on: string; status: 'single' | 'unfunded' | 'partial' | 'funded' } | null
    party: string | null; nextElection: string | null; election: string | null; caretaker: boolean; coalition: string[] | null
    seats: number; upper: number; regime: string; regency: string | null; heir: boolean; heirAge: number | null; heirSupport: number | null; acceded: string | null; army: number
    parties: { id: string; name: string; eligible: boolean; poll: number; support: number; seats: number; upper: number }[] | null
    ministries: { office: string; party: string; name: string; occupied: boolean; skill: number | null; integrity: number | null }[] | null
  }
  finances: {
    settlement?: BudgetSettlement | null; programmeTraining?: number | null
    incomeTaxRate: number; status: string | null; total: number | null; output: number | null; chapters: { id: string; total: number }[] | null
    cash: number | null; held: number | null; arrears: number | null; limit: number | null; issued: number | null; debtLimit: number | null
  }
  sheets?: Record<string, string>
  afterAction?: { id: string; sideA: string; sideB: string; peaceOn: string; briefing: StaffReport }[] | null
  preparations?: { opponent: string; since: string; mode: PreparationMode; readiness: number; present: number; goal: string }[]
  alerts?: { subject: string; on: string; confidence: number; sheet?: string; observation: {
    region: string; personnel: number; equipment: number; supply: number; activity: string
  } }[]
  campaigns?: Record<string, { districts: string[]; historic: string[]; occupied: string[]; separable: string[] }>
  settlement?: { sponsor: string; kind: string; since: string } | null
  wars: { limits?: CampaignLimits | null; briefing?: StaffReport | null; id: string; sideA: string; sideB: string; warSince: string; peaceMode?: PeaceMode | null; truce?: boolean; conference?: boolean
    aim?: { targets?: string[]; goal: string; region?: string; progress: number } | null
    districts?: { regionId: string; sovereign: string; controller: string; disrupted: boolean }[] }[]
  settlements?: { regionId: string; term: string; outcome?: string; respondedOn: string;
    settledOn?: string; effective?: string; partner: string }[]
  conferences?: { id: string; phase: string; opened: string; convenor: string; parties: string[]; votes: number; invited: boolean }[]
  directorate?: Directorate
  intelligence: {
    reviewedOn: string; quality: number
    reports: { subject: string; concerned: string; kind: string; on: string; confidence: number; verified: boolean; age: number }[]
    assessments: { subject: string; on: string; confidence: number; personnel: number | null; readiness: number | null
      stability: number | null; conflicting: boolean; signal: string; age: number }[]
  } | null
}
export type Career = { seat: string; country: string; branch: string; scenario: string; role: string
  availableOn: string | null; ready: boolean; reason: string | null }
export type Appointment = {
  council?: Council
  opinions?: Cabinet['opinions']
  settlement?: BudgetSettlement | null
  currency?: string; flagId?: string
  defence?: Defence
  portfolio: { transferLimit: number; chapters: string[]; emergency: string | null; reliefLimit: number; priority: boolean } | null
  name: string; role: string; party: string; since: string; form: string; term: number; title: string; mandate: number
  incomeTaxRate: number; policy: Policy; powers: Legal[]; executive: boolean
  countries: string[]; wars: { id: string; opponent: string }[]
  restrictions?: { partner: string; kind: string; expires?: string }[]
  truces: { id: string; clause: string; dispute: string; country: string; expires: string }[]
  parties: { id: string; name: string }[]; ministries: { office: string; party: string; occupied: boolean }[]
  chapters: { id: string; total: number }[] | null
  agenda: Pick<Motion, 'id' | 'action' | 'stage' | 'review' | 'target' | 'option' | 'value' | 'quality' | 'region' | 'plan' | 'cost' | 'counterparty'>[]
  minutes: Pick<Note, 'on' | 'action' | 'result' | 'reason'>[]
}
export type Mine = { speed: number; phase: number; branchId: string; date: string; paused: boolean; revision: number; credits: number; enabled: boolean
  career?: Career | null; appointment?: Appointment | null
  available: boolean; story?: Story | null; claim: Claim | null; cabinet: Cabinet | null }
export type IntelligencePolicy = {
  foreign: number; counter: number; military: number; guard: number
  risk: string; focus: string; priorities?: string[] | null; share: boolean; harden: boolean; oversight: boolean
}
export type ServiceOrder = { policy?: IntelligencePolicy; case?: string; response?: string }
export type Directorate = {
  policy?: IntelligencePolicy; allocation: number
  skills?: Record<string, number>
  networks: { country: string; reach: number; exposure: number; since: string; closedUntil?: string }[]
  cases: { id: string; on: string; kind: string; region?: string; evidence: number; closed?: string
    parliamentary: boolean; domestic: boolean; finding?: string; response?: string }[]
  digest: { on: string; country?: string; kind: string; region?: string; confidence?: number; partner?: string; treaty?: string; warnings?: number; activeNetworks?: number }[]
}
export type Decision = { service?: ServiceOrder; preparation?: PreparationMode; warRegions?: string[]; limits?: CampaignLimits; cabinet?: InstructionEdit; action: string; peaceMode?: PeaceMode; plan?: ProgrammeTerm; coalition?: { members: CoalitionSeat[] }; talks?: Talks; region?: string; target?: string; option?: string; value?: number; quality?: number; lobby?: boolean; confirm?: boolean; policy?: Policy }
export type Instruction = Decision & { id: string; branch: string; stateId: string; mandate: number }
export type Response = { id: string; action: string; submitted: string; result: string; reason: string; review: string | null }
