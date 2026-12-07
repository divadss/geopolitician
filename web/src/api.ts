export interface Scenario {
  id: string
  name: string
  map: 'earth' | 'fiction'
  hasFoodMarket: boolean
  hasHarvestComparison: boolean
  hasTourism: boolean
  hasTourismComparison: boolean
  hasPublicServices: boolean
  hasHistoricalInfrastructure: boolean
  hasCivilTransport: boolean
  hasTerminalComparison: boolean
}

export interface AtlasRegion {
  id: string
  name: string
  longitude: number
  latitude: number
}

export interface AtlasCountry extends AtlasRegion {
  population: number | null
  areaKm2: number | null
  gdpPerCapita: number | null
  regions: AtlasRegion[]
}

export interface AtlasDirectory {
  referenceYear: number
  countries: AtlasCountry[]
}

export interface Territory {
  id: string
  name: string
  population: number
  areaKm2: number
  gdpPerCapita: number
  employment: number
  purchasingPower: number
  satisfaction: number
  tourism: TourismIndicators | null
  services: ServiceIndicators | null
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

interface ServiceComparisonRow {
  regionId: string
  month: string
  observed: number
  baseline: number
}

export interface ServiceComparison {
  staffing: ServiceComparisonRow[]
  access: ServiceComparisonRow[]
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

export interface TourismComparisonMonth {
  date: string
  routes: {
    fromRegionId: string
    toRegionId: string
    observed: number
    baseline: number
    passengerCapacity: number
    baselineCapacity: number
  }[]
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

export interface FoodComparisonMonth {
  date: string
  regions: { id: string; observed: FoodAccounts; baseline: FoodAccounts; purchasingPowerDifference: number }[]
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
  nominalOutput: number
  realOutput: number
  foodStock: number
  educationCoverage: number
  healthCoverage: number
  technology: number
  tourismOutput: number
  causeId: string | null
  accounts: MonthlyAccounts | null
  publicServices: RegionalPublicServices | null
}

export interface Country extends Territory {
  flag: string
  currency: string
  policyRate: number
  regime: string
  governmentSupport: number
  nextElection: string
  election: { chamber: string; termYears: number; projected: boolean; lawSource: string; electionSource: string } | null
  incomeTaxRate: number
  referenceIncomeTaxRate: number
  incomeTaxCollected: number
  salesTaxCollected: number
  budgetBalance: number
  debt: number
  regions: Region[]
  budget: BudgetAccounts | null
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
  note: string | null
  sources: { name: string; url: string }[]
  containerVesselCalls: number | null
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

export interface TerminalComparisonMonth {
  date: string
  routes: {
    traffic: TerminalTraffic
    fromTerminalId: string
    toTerminalId: string
    observed: number
    baseline: number
  }[]
}

export interface EnergyRoute {
  from: RouteEndpoint
  to: RouteEndpoint
  contracted: number
  delivered: number
}

export interface World {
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

export interface EnergyMonth {
  date: string
  regions: {
    id: string
    energyCoverage: number
    baselineCoverage: number
    employmentDifference: number
    purchasingPowerDifference: number
    industryOutputChange: number | null
    serviceOutputChange: number | null
  }[]
}

export interface TaxEstimate {
  month: number
  revenue: number
  lower: number
  upper: number
  rateEffect: number
  baseEffect: number
}

export type Command = 'play' | 'pause' | 'step' | 'month' | 'speed' | 'save'

export async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch('/api/v1/worlds' + path, init)
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { detail?: string } | null
    throw new Error(problem?.detail ?? 'The server returned HTTP ' + response.status + '.')
  }
  return response.json() as Promise<T>
}
