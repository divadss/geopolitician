export interface Scenario {
  id: string
  name: string
  map: 'earth' | 'fiction'
  hasFoodMarket: boolean
  hasTourism: boolean
  hasPublicServices: boolean
  hasHistoricalInfrastructure: boolean
  hasHistoricalProfile: boolean
  hasPhysicalAtlas: boolean
  hasCivilTransport: boolean
  hasPublicSafety: boolean
}

export interface AtlasRegion {
  id: string
  name: string
  longitude: number
  latitude: number
  flag?: string | null
  flagSprite?: 'territorial'
  aliases?: string[]
}

export interface AtlasCountry extends AtlasRegion {
  administration?: string
  flagStatus?: string
  population: number | null
  areaKm2: number | null
  gdpPerCapita: number | null
  regions: AtlasRegion[]
}

export interface AtlasDirectory {
  referenceYear: number
  countries: AtlasCountry[]
  territories: AtlasRegion[]
}

export interface TerritoryProfile {
  identity: { status: string; administration: string | null; flagStatus: string }
  terrain?: {
    meanElevation: number; highlandShare: number; ruggedShare: number; transportAccess: number; surfaceCapacity: number
    landCover: Record<string, number> | null
    climate: Record<string, number> | null
  }
  currency?: {
    id: string
    activeName: string
    authority: string
    regime: string
    historicalRegime: string | null
    historicalCode: string
    historicalName: string
    historicalAuthority: string | null
    openingCashIssuer: string | null
    cash: string[]
    deviation: string | null
    policyRate: number
    unitsPerDollar: number
    peg: { anchor: string; ratio: number } | null
    members: string[]
  }
  religion?: Record<string, number> | null
  nuclearPolicy?: {
    publicStatus: string
    nptStatus: string
    confidence: string
    ctbtStatus: string | null
    regionalTreaties: { id: string; name: string; status: string }[] | null
  }
  organizations?: {
    id: string
    name: string
    governance: string | null
    memberCount: number
    memberSince: string | null
    participationStatus: string | null
    participationStatusSince: string | null
    flag: string | null
  }[]
  assurances?: { name: string; kind: string; since: string; provider: boolean; recipient: boolean }[]
}

export interface Territory {
  id: string
  name: string
  population: number
  areaKm2: number
  gdpPerCapita: number
  nominalOutput: number
  realOutput: number
  foodStock: number
  employment: number
  purchasingPower: number
  satisfaction: number
  tourism: TourismIndicators | null
  services: ServiceIndicators | null
  safetySummary?: SafetySummary | null
}

export interface ServiceIndicators {
  educationCoverage: number | null
  healthcareCoverage: number | null
}

export interface ServiceCapacity {
  demand: number
  fundedUnits: number
  physicalUnits: number
  staffedUnits: number
  staffFte: number
  usableUnits: number
  monthlyAppropriation: number
}

export interface RegionalPublicServices {
  education: {
    intakeMonth: string
    capacity: ServiceCapacity
    admitted: number
    unmetDemand: number
    causeId: string | null
  } | null
  healthcare: {
    month: string
    capacity: ServiceCapacity
    treatedLocally: number
    treatedElsewhere: number
    incomingTreatments: number
    residentTreatments: number
    careProvided: number
    unusedCapacity: number
    unmetDemand: number
    causeId: string | null
  } | null
}

export interface HealthcareRoute {
  residence: RouteEndpoint
  provider: RouteEndpoint
  capacity: number
  travelMinutes: number
  treated: number
}

export interface TourismIndicators {
  bedNights: number
  availableBedNights: number
  foreignReceiptsUsd: number
  visitorValueAdded: number
  grossValueAdded: number
}

export interface TourismAccounts {
  overnightTrips: number
  dayTrips: number
  visitorValueAdded: number
  visitorTaxes: number
  foreignSpending: number
  causeId: string | null
}

export interface PassengerRoute {
  from: RouteEndpoint
  to: RouteEndpoint
  flow: {
    mode: 'air' | 'road' | 'sea'
    crossBorder: boolean
    overnightTrips: number
    dayTrips: number
    passengerCapacity: number
  }
}

export interface SectorAccounts {
  jobs: number
  availableHours: number
  workedHours: number
  valueAdded: number
  wages: number
}

export interface FoodAccounts {
  demand: number
  harvest: number
  imports: number
  exports: number
  consumed: number
  closingStock: number
  unitPrice: number
  causeId: string | null
}

export interface FoodMarket {
  unitPriceUsd: number
  routes: { from: RouteEndpoint; to: RouteEndpoint; capacity: number; delivered: number }[]
}

export interface MonthlyAccounts {
  month: string
  production: {
    gdp: number
    industry: SectorAccounts
    services: SectorAccounts
    agriculture: number
    energy: number
    publicServices: number
    productTaxes: number
  }
  expenditure: {
    gdp: number
    householdConsumption: number
    governmentConsumption: number
    fixedInvestment: number
    inventoryChange: number
    exports: number
    imports: number
  }
  realGdp: number
  statisticalDiscrepancy: number
  gdpDeflator: number
  householdSavings: number
  productiveCapital: number
  food: FoodAccounts | null
  tourism: TourismAccounts | null
}

export interface BudgetAccounts {
  revenue: number
  publicConsumption: number
  transfers: number
  interest: number
  newBorrowing: number
  principalRepaid: number
  cash: number
  primaryBalance: number
}

export interface Region extends Territory {
  longitude: number
  latitude: number
  energyCoverage: number
  energyStock: number
  energyImports: number
  energyExports: number
  educationCoverage: number
  healthCoverage: number
  technology: number
  tourismOutput: number
  causeId: string | null
  accounts: MonthlyAccounts | null
  publicServices: RegionalPublicServices | null
  preferences: PoliticalPreferences | null
  ballot: { eligible: number; turnout: number; allocation: string; groups: { affiliation: string; votes: number; seats: number | null }[] } | null
  stapleCoverage: number | null
}

export interface PoliticalPreferences {
  economicFreedom: number
  familyChoices: number
  genderRoles: number
  personalChoices: number
  socialChange: number
  socialProgress: number
  disagreement: number
}

export interface PoliticalRules {
  authority: 'state' | 'community' | 'contract'
  axes: Record<string, number | Record<string, number>> & { economic: Record<string, number> }
  ownership: Record<'industry' | 'services', Record<'private' | 'public' | 'cooperative' | 'common', number>>
  financing: Record<'tax' | 'fees' | 'voluntary' | 'common', number>
  providerChoice: number
}

export interface InstitutionProfile {
  form: string
  succession: string
  legislature: string
  executive: string
  estimated: boolean
  hasHistoricalEvidence: boolean
  capacity: number
  laws: PoliticalRules
  practice: PoliticalRules
  since: string
  arrangement: string | null
  preferences: PoliticalPreferences
  programs: { affiliation: string; economicFreedom: number; socialProgress: number }[]
  coalitionProgramme: { economicFreedom: number; socialProgress: number } | null
  effectiveOn: string | null
  transitionProgress: number | null
  causeId: string | null
}

interface ElectionCandidate {
  affiliation: string
}

interface ParliamentaryOffice {
  title: string
  affiliation: string
  inOfficeSince: string
  termYears: number | null
}

export interface Country extends Territory {
  flag: string
  currency: string
  policyRate: number
  regime: string
  politicalAxes: number[]
  institutions: InstitutionProfile | null
  isState: boolean
  usesMoney: boolean
  governmentSupport: number
  governmentTerm: number
  energy: { coverage: number; stock: number; imports: number; exports: number }
  election: {
    chamber: string
    termYears: number
    nextElection: string | null
    recordedPollingDate: boolean
    earlyElection: boolean
    rerun: boolean
    termIsMaximum: boolean
    termIsEstimated: boolean
    renewsInParts: boolean
    formsGovernment: boolean
    winner: ElectionCandidate | null
    candidates: ElectionCandidate[] | null
  } | null
  assembly: {
    chamber: string
    formed: string
    seats: number
    majority: number
    governmentSeats: number | null
    groups: { id: string; name: string; seats: number; governing: boolean; supportsGovernment: boolean }[]
    appointment: string | null
    proposedParties: string[] | null
    confidence: { parties: string[]; active: boolean; effectiveOn: string | null; seatsWithSupport: number } | null
    caretaker: boolean
    confidenceLostOn: string | null
    provisional: boolean
  } | null
  assemblyOpening: { chamber: string; date: string } | null
  safety: PublicSafety | null
  leader: ParliamentaryOffice | null
  parliamentary: {
    headOfGovernment: ParliamentaryOffice
    headOfState: ParliamentaryOffice
    governingParties: string[]
  } | null
  executive: {
    office: string
    affiliation: string
    termStarted: string
    termYears: number
    nextTermYears: number | null
    maximumTerms: number | null
    lifetimeLimit: boolean
    runoff: boolean
    nextElection: string | null
    recordedPollingDate: boolean
    inauguration: string | null
    presidentElect: ElectionCandidate | null
    candidates: ElectionCandidate[] | null
  } | null
  incomeTaxRate: number
  salesTaxRate: number
  incomeTaxCollected: number
  salesTaxCollected: number
  budgetBalance: number
  debt: number
  regions: Region[]
  budget: BudgetAccounts | null
}

export interface SafetySummary {
  recordedPer100k: number | null
  coveredMonths: number
  openIssues: number
}

export interface SafetyMonth {
  month: string
  published: string
  crime: { category: string; incidents: number; reports: number; recorded: number; risk: number }[]
  policeFte: number
  policeCapacity: number
  policeClosed: number
  policeCleared: number
  policeOpen: number
  courtReferred: number
  courtClosed: number
  courtOpen: number
  policeTrust: number
  courtTrust: number
  senseOfSafety: number
  reporting: number
  recording: number
  cohortIntake: number | null
  cohortCleared: number | null
  funding: number
  courtOtherIntake: number
  courtCapacity: number
  courtConvictions: number
  courtAcceptedReferrals: number
}

export interface CivicIssue {
  id: string
  regionId: string
  request: string
  authority: string
  status: string
  reviewOn: string
  committedFunding: number
  fulfilledFunding: number
  timeline: {
    date: string
    kind: string
    detail: string
    causeId: string | null
    interruptedHours: number
    lowAttendance: number | null
    highAttendance: number | null
  }[]
}

export interface PublicSafety {
  territory: string
  population: number
  asOf: string
  summary: SafetySummary
  months: SafetyMonth[]
  issues: CivicIssue[]
}

export interface WorldEvent {
  id: string
  date: string
  countryId: string
  regionId: string | null
  title: string
  explanation: string
  causeId: string | null
}

export interface RouteEndpoint {
  id: string
  name: string
  longitude: number
  latitude: number
}

export type InfrastructureKind = 'port' | 'airport' | 'rail' | 'canal'

export const infrastructureLabels: Record<InfrastructureKind, string> = {
  port: 'Seaports',
  airport: 'Airports',
  rail: 'Rail infrastructure',
  canal: 'Canals',
}

export interface HistoricalTransportSite {
  id: string
  kind: InfrastructureKind
  name: string
  location: string
  longitude: number
  latitude: number
  containerVesselCalls: number | null
  traffic: {
    year: number
    passengers: number | null
    internationalPassengers: number | null
    movements: number | null
    passengerBoardings: number | null
    commercialMovements: number | null
  } | null
  containerThroughput: { year: number; containerTeu: number } | null
  cargoThroughput: { year: number; cargoTonnes: number } | null
}

export interface HistoricalInfrastructure {
  referenceYear: number
  sites: HistoricalTransportSite[]
}

export type TerminalTraffic = 'passengers' | 'energy' | 'food'
export type TerminalVolumes = Record<TerminalTraffic, number>

export interface CivilTerminal {
  id: string
  name: string
  mode: 'port' | 'airport'
  regionId: string
  longitude: number
  latitude: number
  monthlyCapacity: TerminalVolumes
}

export interface TerminalActivity {
  available: TerminalVolumes
  handled: TerminalVolumes
  causeId: string | null
}

export interface CivilTerminalView {
  terminal: CivilTerminal
  activity: TerminalActivity | null
}

export interface TerminalMovement {
  traffic: TerminalTraffic
  fromTerminalId: string
  toTerminalId: string
  requested: number
  delivered: number
  causeId: string | null
}

export interface CivilTransport {
  terminals: CivilTerminalView[]
  movements: TerminalMovement[]
}

export interface EnergyRoute {
  from: RouteEndpoint
  to: RouteEndpoint
  contracted: number
  delivered: number
}

export interface CivicMarker {
  id: string
  territory: RouteEndpoint
  kind: string
  status: string
}

export interface World {
  civicMarkers: CivicMarker[]
  date: string
  revision: number
  historical: boolean
  paused: boolean
  speed: number
  dayProgress: number
  achievedSpeed: number
  countries: Country[]
  events: WorldEvent[]
  energyRoutes: EnergyRoute[]
  foodMarket: FoodMarket | null
  passengerRoutes: PassengerRoute[]
  healthcareRoutes: HealthcareRoute[]
  civilTransport: CivilTransport | null
}

export type Command = 'play' | 'pause' | 'step' | 'month' | 'speed'

export async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch('/api/v1/worlds' + path, init)
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { detail?: string } | null
    throw new Error(problem?.detail ?? 'The server returned HTTP ' + response.status + '.')
  }
  return response.json() as Promise<T>
}
