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
  hasSecurity: boolean
  hasSeaRegions: boolean
  hasMigration: boolean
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

export interface EuropeanDecision {
  on: string
  outcome: string
  councilYes: number
  councilTotal: number
  parliamentYes: number
  parliamentTotal: number
  objections: string[]
  ratified: number
  ratificationTotal: number
}

export interface EuropeanProfile {
  stage: 'Partner' | 'Candidate' | 'Invited' | 'Negotiating' | 'Suspended' | 'Ratification' | 'Member' | 'ExitVote' | 'Withdrawing' | 'Former'
  since: string
  member: boolean
  singleMarket: boolean
  schengen: boolean
  euro: boolean
  euroSince: string | null
  customs: string | null
  alignment: number
  support: number | null
  members: string[]
  cohesion: number
  dissolved: string | null
  population: number | null
  monthlyOutputUsd: number | null
  councilVotes: number
  councilTotal: number
  parliamentSeats: number
  parliamentTotal: number
  parliamentElected: string | null
  decision: EuropeanDecision | null
  tradeVote: EuropeanDecision | null
  month: string | null
  totalPaid: number | null
  funds: { contribution: number; agriculture: number; regional: number; research: number; disaster: number
    preAccession: number; eligible: number; received: number; net: number } | null
}

export interface TerritoryProfile {
  europe?: EuropeanProfile | null
  identity: { status: string; administration: string | null; flagStatus: string }
  openingAdministration: { opening: string; cases: { id: string; title: string; geographicScope: string;
    civilAreas?: { areaA: number; areaB: number; lastTransfer: string | null } | null
    evidence: { title: string; detail: string; on: string | null; locator: string; source: string; sourceUrl: string }[] }[] } | null
  terrain?: {
    meanElevation: number; highlandShare: number; ruggedShare: number; transportAccess: number; surfaceCapacity: number
    landCover: Record<string, number> | null
    climate: Record<string, number> | null
  }
  currency?: {
    displayUnit?: { code: string; divisor: number } | null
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
    officialCurrency: string | null
    paymentsAuthority: string | null
    deviation: string | null
    policyRate: number
    unitsPerDollar: number
    peg: { anchor: string; ratio: number } | null
    members: string[]
  }
  religion?: Record<string, number> | null
  communities?: import('./communities').PopulationProfile | null
  faith?: import('./faith').FaithBrief | null
  nuclearPolicy?: {
    openingPledge?: { on: string; name: string; url: string } | null
    doctrine?: Pick<NuclearDoctrine, 'posture' | 'since' | 'pledgeOn' | 'breachOn' | 'reviewStarted' | 'credibility' | 'statement'> | null
    publicStatus: string
    nptStatus: string
    simulatedChanges: Record<string, string> | null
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
    active?: boolean
    settlement?: {
      month: string; grantsPaid: number; grantsReceived: number; lent: number; receivable: number; borrowed: number; outstanding: number
      servicePaid: number; serviceReceived: number; projects: string[]; fundDraw: number | null; fundBalance: number | null
      currency: string; quota: number | null; production: number | null; reduction: number | null
    } | null
    actions?: { on: string; decision: string; yes: number; total: number; partner: string | null }[]
    agreementPartner?: string | null
    agreementOn?: string | null
    successorSince?: string | null
    openingTies: { weight: number; limit: number } | null
    councilSeat: 'Permanent' | 'Elected' | null
    blocCohesion: number | null
    pactCredibility: number | null
    programMonths: number | null
    flag: string | null
  }[]
  assurances?: { name: string; kind: string; since: string; provider: boolean; recipient: boolean }[]
}

export interface SectorLearning {
  researchGain: number; transferGain: number; partner?: string | null; contactMonths: number
}
export interface ResearchView {
  through: string; months: number; outputShare: number | null; governmentShare: number | null; unpaidShare: number | null
  review?: {
    year: number; months: number; outputShare: number; governmentShare: number | null
    partners: number; restricted: number; industry: SectorLearning; services: SectorLearning
  } | null
}
export interface TechnologyProgress {
  research?: ResearchView | null
  inUse: { industry: number; services: number }
  knowledge: { industry: number; services: number }
  frontier: { industry: number; services: number }
  annualResearchShare: number
  adoptionRate: number | null
  limitation: string | null
}

export interface Territory {
  industryGroup?: number
  hazardRisk?: number
  hazardImpact?: number
  learningGap?: number
  returnRisk?: number
  livingCost?: number
  realIncome?: number
  damageShare?: number
  presentPopulation?: number
  migration?: { month: string; arrivals: number; departures: number; netPerThousand: number; admissionLimit?: number | null } | null
  technologyProgress?: TechnologyProgress | null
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
    careQuality?: number
    insuredShare?: number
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
  passengerFaresPaid: number
  passengerFareRevenue: number
  passengerFareExports: number
  passengerFareImports: number
  causeId: string | null
}

export interface PassengerTransfer {
  mode: 'road' | 'rail' | 'sea'
  km: number
}

export interface PassengerRoute {
  routeId?: string | null
  departure?: RouteEndpoint | null
  gateway?: RouteEndpoint | null
  from: RouteEndpoint
  to: RouteEndpoint
  operator: RouteEndpoint | null
  flow: {
    mode: 'air' | 'road' | 'sea' | 'rail'
    access?: PassengerTransfer | null
    transfer?: PassengerTransfer | null
    purpose?: string | null
    crossBorder: boolean
    overnightTrips: number
    dayTrips: number
    passengerCapacity: number
    fareRevenueUsd: number
    fareCrossBorder: boolean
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
  inTransit?: number
  restrictedReport?: number
  householdStock?: number
  access?: { lower: number; middle: number; upper: number } | null
  nutrition?: {
    reportedStage: number; months: number; deficit: number; wasting: number
    aidRequested: boolean; aidBlocked: boolean; priorityMeals: number; informalPremium: number
    directDeaths: number; diseaseDeaths: number; totalDirectDeaths: number; totalDiseaseDeaths: number
  }
  islandReserveMonths?: number
  demand: number
  harvest: number
  imports: number
  exports: number
  consumed: number
  closingStock: number
  unitPrice: number
  causeId: string | null
  aidReceived: number
  aidSent: number
  storageLoss?: number
}

export interface FoodMarket {
  unitPriceUsd: number
  routes: { from: RouteEndpoint; to: RouteEndpoint; capacity: number; delivered: number
    shipping?: {fromPort: string; toPort: string; accessKm: number; transferKm: number; emergencyImport?: boolean} }[]
}

export interface MonthlyAccounts {
  defensePersonnel: number
  month: string
  production: {
    gdp: number
    industry: SectorAccounts
    services: SectorAccounts
    agriculture: number
    foodDistribution?: number
    energy: number
    publicServices: number
    defense: number
    productTaxes: number
  }
  expenditure: {
    gdp: number
    householdConsumption: number
    governmentConsumption: number
    localServices?: number
    fixedInvestment: number
    publicInvestment: number
    inventoryChange: number
    exports: number
    imports: number
  }
  realGdp: number
  statisticalDiscrepancy: number
  gdpDeflator: number
  householdSavings: number
  productiveCapital: number
  conflictCapitalLoss: number
  capitalRecovery: { unrestored: number; restored: number; settledSpending: number; externalGrantSpending: number } | null
  investmentBorrowing: number | null
  energyHouseholdDemand?: number
  energyHouseholdUse: number
  domesticEnergyNet?: number
  pensionPayments?: number
  insuredPensions?: number
  pensionArrearsChange?: number
  serviceEqualization?: number
  dominantIndustry?: string
  payrollContributions?: number
  publicServiceWages?: number
  publicMaintenance?: number
  food: FoodAccounts | null
  tourism: TourismAccounts | null
}

export interface BankingState {
  balanceOn: string
  balance: { assets: number; liabilitiesAndEquity: number; loans: number; nonperformingLoans: number;
    liquidAssets: number; otherAssets: number; deposits: number; otherFunding: number; equity: number;
    nonperformingShare: number; capitalRatio: number; liquidityRatio: number | null;
    centralBankBorrowing: number; centralBankInterestPayable: number }
  newLoanRate: number
  portfolioRate: number
  depositRate: number
  capitalConstrained: boolean
  liquidityConstrained: boolean
  flows: { month: string; creditAvailable: number; newLoans: number; principalPaid: number; loanInterestPaid: number;
    depositInterest: number; newNonperforming: number; writtenOff: number; withdrawals: number; unpaidWithdrawals: number;
    assetSaleProceeds: number; assetSaleLoss: number;
    intervention: { liquidityDrawn: number; liquidityRepaid: number; facilityInterestAccrued: number; facilityInterestPaid: number;
      treasuryCashUsed: number; treasuryDebtIssued: number; publicEquityPurchase: number } | null } | null
}

export interface AuthorityFacility {
  currency: string
  unitsPerDollar: number
  accounts: { loansToBanks: number; interestReceivable: number; netMonetaryLiabilities: number; interestIncome: number }
}

export interface BankingEvidence {
  on: string
  title: string
  detail: string
  source: string
}

export interface Ministry { wages: number; operations: number; capital: number; other: number }
export interface PublicReceipts {
  income: number; social: number; health: number; standard: number; reduced: number; excise: number
  company: number; property: number; customs: number; extraction: number; dividends: number; fees: number
  grants: number; recovered: number; production: number
}
export interface Appropriation { chapters: Ministry[]; revenue: PublicReceipts }
export interface BudgetVote {
  date: string; procedure: string; inFavor: number; required: number; seats: number; passed: boolean
  upperVotes?: number | null; upperSeats?: number | null; assent?: string | null
  amendments: { sponsor: string; from: number; to: number; amount: number; adopted: boolean }[]
}
export interface FiscalMandate {
  retirement?: { lastReform?: string | null; phasedMonths: number; addedMonths: number } | null
  reserve?: { established: number; share: number; abroad: number; monthlyDraw: number; paused: boolean } | null
  emergencyUntil?: string | null
  insurance?: { pensionCover: number; premium: number; healthShare: number } | null
  needs?: { schoolFactor: number; careFactor: number; schoolChange: number; careChange: number } | null
  start: string; decided: string; status: string; priority: string; original: Appropriation
  revised?: Appropriation | null; reason?: string | null; revisedOn?: string | null; provisionalMonths: number
  taxes: {
    allowance: number; progression: number; social: number; health: number; standard: number; reduced: number
    concessionShare: number; exemptShare: number; excise: number; company: number; property: number
    fees: number; deductions: number; enforcement: number; pensionIndex: number; limitationMonths: number
    importLevy: number; upperSurcharge: number; resourceRate?: number | null
    personalScale?: {
      pay: number; credit: number; exemption: number; referenceRate: number; additionalRate: number
      bands: { floor: number; rate: number }[]
    } | null
  }
  pensionFactor: number; deficitLimit?: number | null; suspended: boolean; debtLimit?: number | null
  vote?: BudgetVote | null; supplement?: BudgetVote | null; rejections?: BudgetVote[] | null
}
export interface FiscalPeriod {
  first: string; last: string; months: number; charges: Appropriation; openingCash: number; cash: number
  openingDebt: number; debt: number; borrowing: number; redemption: number; assetPurchases: number
  revaluation: number; relief: number; nominalOutput: number; openingOverdue?: number[] | null; overdue?: number[] | null
  insuredPensions?: number; insuredHealth?: number
  resourceDividends?: number
  fishingFees?: number; resortRent?: number; sharedRoyalties?: number; bilateralInterest?: number; officialRelief?: number
  support?: {
    donor?: string | null; operating: number; projects: number; materials: number
    contributions: number; bridgeMonths: number; suspendedMonths: number
    regional?: { services: number; capital: number }
  } | null
  fund?: {
    openingCash: number; cash: number; openingUsd: number; closingUsd: number
    purchases: number; sales: number; investmentUsd: number; returnUsd: number
    cashTransferred: number; transferredUsd: number
  } | null
  pensionRoll?: { recipients: number; recipientMonths: number; paid: number } | null
  localInvestment?: number; localGrantBalance?: number
  localServices: number; cashTransferred: number; debtTransferred: number; arrearsTransferred: number; claimsTransferred?: number
}
export interface PublicAccounts {
  openingPortfolioUsd?: number
  law: FiscalMandate; toDate?: FiscalPeriod | null; months: FiscalPeriod[]; trailing?: FiscalPeriod | null
  archive: { law: FiscalMandate; accounts: FiscalPeriod; promiseGap: number; balances?: { first: string; balance: number }[] | null }[]
  taxes?: {
    month: string; incomeRate: number; standardRate: number; assessed: number; collected: number; relief: number
    recovered: number; writtenOff: number; outstanding: number; households: number; firms: number; byFifth: number[]; transferred?: number
    insuredHealth?: number | null
  } | null
  talks?: { opened: string; phase: string; lead: string; partners: string[]; dispute: string; rounds: number } | null
  promiseGap: number; monthsLate: number
}

export interface BudgetAccounts {
  externalGrantsPaid?: number
  developmentAid?: number
  stabilizationFund?: number
  foreignFundUsd?: number
  foreignFundPurchase?: number
  europeanGrants?: number
  customsSettlement?: number
  compactSponsor?: string; compactPhase?: string
  compactGrants?: number
  compactProjects?: number
  compactMaterials?: number
  compactContribution?: number
  europeanContribution?: number
  revenue: number
  publicConsumption: number
  publicInvestment: number
  transfers: number
  interest: number
  newBorrowing: number
  principalRepaid: number
  cash: number
  primaryBalance: number
  bankEquityPurchase: number
  publicBankEquityCost: number
  pensions?: { payments: number; beneficiaries: number }
  publicMaintenance?: number
  payrollContributions?: number
  debtCoupon?: number
  newBorrowingRate?: number
  borrowingLimit?: number
  paymentArrears?: number
}

export interface EconomicSample {
  month: string
  output: number
  income: number
  price: number
  exportsUsd: number
  importsUsd: number
  reservesUsd: number
}
export interface EconomicLinks {
  series: EconomicSample[]
  growth: GrowthContribution[]
  partners: { country: string; exportsUsd: number; importsUsd: number; reliability: number; months: number }[]
  producers: { name: string; importShare: number; used: number; operable: number; installed: number; risk: number; ageYears: number; equityIndex: number }[]
  baskets: { fifth: number; monthlyInflation: number; realIncome: number; tenantBurden: number; ownerBurden: number; deposits: number; securities: number; property: number; defaults: number }[]
  fx: { reason: string; receiptsUsd: number; paymentsUsd: number; liquidUsd: number; pledgedUsd: number; frozenUsd: number; parallelPremium: number }
  credit: { equityIndex: number; mortgageRate: number; rescue: number }
  bonds: { shortRate: number; mediumRate: number; longRate: number; access: number }
  shocks: { month: string; cause: string; outputChange: number; inflation: number; reserveChangeUsd: number }[]
  defence: { wars: { id: string; spending: number; workers: number; civilCapacityLost: number }[]; rationing: number; warBonds: number }
}

export interface EconomicReport {
  links?: EconomicLinks
  displayUnit?: { code: string; divisor: number } | null
  exportCycle?: {
    risk: number; spread: number; competitiveness: number; orders: number; commodityCycle: number
    investmentFactor: number; flightShare: number; currencyPressure: number
  }
  petroleum?: {
    light: number; heavy: number; extraHeavy: number; diluentCoverage: number; refineryYield: number
    revenueUsd: number; costsUsd: number; publicClaimUsd: number; investmentUsd: number; retainedUsd: number
    maintenance: number; expertise: number; ownership: number; strikeMonths: number; fuelGap: number
    medicine: number; dollarization: number; moneyFinanceUsd: number; removedZeros: number; informal: number
  }
  crisis?: {
    bankingStress: number; currencyStress: number; parallelPremium: number; parallelRate: number
    monthlyInflation: number; hyperinflation: boolean; debtRelief: number; rescheduled: number
  }
  livelihoods?: {
    informalWorkers: number; underemployed: number; foreignValueAddedUsd: number
    profitPaidAbroadUsd: number; profitReceivedUsd: number; residentIncomeUsd: number
    householdIncomeUsd: number; transitCargoUsd: number; transitRevenueUsd: number; transitValueAddedUsd: number
  }
  month: string
  history: EconomicPoint[]
  cycle: string
  annualGrowth: number | null
  quarterGrowth: number | null
  inflation: number | null
  annualWageGrowth: number | null
  realPerCapita: number
  purchasingPowerPerCapita: number
  contributions: GrowthContribution[]
  industries: IndustryBranch[]
  households: LivingStandards
  labour: LabourMarket
  housing: HousingMarket
  treasury: TreasuryReport
  balanceSheet?: {
    banks: number; pensionFunds: number; insurers: number; centralBank: number; otherDomestic: number
    purchases: number; assets: number; netDebtRatio: number; distressedFirms: number
  }
  finance: FinancialSystem
  external: ExternalAccounts
  suppliers: SupplyContract[]
  customs?: {
    authority: string
    manufactures: number
    primary: number
    manufacturesYear: number | null
    primaryYear: number | null
    policyAdjustment: number
    industrialDutyUsd: number
    foodDutyUsd: number
    energyDutyUsd: number
    otherDutyUsd?: number
    redirectedUsd: number
    disputes: {
      initiator: string; respondent: string; sector: string; counterSector: string; stage: string
      round: number; surcharge: number; counterDuty: number; started: string; updated: string
      eventId: string; reason: string
    }[]
  }
  demandFactor: number
  capacityFactor: number
  funding?: {
    vulnerability: number
    stress: number
    partnerStress: number
    transferShare: number
  } | null
}

export interface EconomicPoint {
  month: string
  real: number
  prices: number
  realWage: number
  nominal: number
  industrialOutput: number
  servicesOutput: number
  harvest: number
  energy: number
  importedInputs: number
}

export interface GrowthContribution {
  name: string
  points: number
}

export interface IndustryBranch {
  name: string
  valueAdded: number
  payroll: number
  workers: number
  capital: number
  stock: number
  demand: number
  productivity: number
  profit: number
  publicShare: number
  independentWorkers?: number
  independentOutput?: number
  concentration: number
  small: number
  medium: number
  large: number
  opened: number
  closed: number
  investment: number
}

export interface IncomeGroup {
  fifth: number
  income: number
  expenses: number
  savings: number
  debt: number
  directTax: number
  essentialShare: number
  reserveMonths: number
  debtService: number
}

export interface LivingStandards {
  groups: IncomeGroup[]
  gini: number
  poverty: number
  medianWage: number
  vulnerable: number
  mobility: number
  consumptionPressure: number
}

export interface LabourMarket {
  mobility?: {
    temporaryWorkers: number; workersAbroad: number; visasIssued: number; visasExpired: number
    incomingCommuters: number; outgoingCommuters: number; remittancesReceivedUsd: number
    remittancesPaidUsd: number; commuterIncomeUsd: number
  }
  workforce: number
  unemployed: number
  vacancies: number
  skilledShare: number
  skillShortage: number
  retrained: number
  longTerm: number
  discouraged?: number
  mismatch?: number
  youthRate: number
  commuters: number
  skilledMigration: number
  automated: number
  retirementAge: number
  residents?: {
    citizens: number
    contractWorkers: number
    otherResidents: number
    citizenWorkforce: number
    foreignWorkforce: number
    citizenUnemployed: number
    foreignUnemployed: number
    publicJobs: number
    privateJobs: number
    publicWageIndex: number
    privateWageIndex: number
  }
  retirementMen?: number
  retirementWomen?: number
}

export interface HousingMarket {
  homes: number
  built: number
  vacancy: number
  price: number
  rent: number
  rentBurden: number
  mortgageBurden: number
  phase: string
}

export interface TaxReceipts {
  fees?: number
  production?: number
  recovered?: number
  deductions?: number
  corporation: number
  property: number
  resources: number
  customs: number
  stateDividends: number
  uncollected: number
  total: number
}

export interface TreasuryReport {
  receipts: TaxReceipts
  excise: number
  progressive: boolean
  informalShare: number
  schools: number
  healthcare: number
  administration: number
  subsidies: number
  research: number
  foreignHeld: number
  foreignBidShare?: number
  foreignCurrency: number
  shortBonds: number
  mediumBonds: number
  longBonds: number
  refinanced: number
  rating: string
  distressMonths: number
  fundBalance: number
  fundDraw: number
  programMonths: number
  debtRatio: number
  annualNominal?: number | null
  observedMonths?: number
  externalPrincipal?: { currency: string; principal: number; exchangeRate: number; revaluation: number } | null
  restructured: number
  forcedExtension: number
}

export interface FinancialSystem {
  businessLoans: number
  consumerLoans: number
  mortgages: number
  insuredDeposits: number
  interbankAssetsUsd: number
  interbankFundingUsd: number
  foreignRisk: number
  runShare: number
  defaultPremium: number
  creditBoom: boolean
  condition: string
}

export interface ExternalAccounts {
  other?: { inputs: number; sales: number; inputCoverage: number; exportDemand: number }
  exportsUsd: number
  importsUsd: number
  incomeUsd: number
  transfersUsd: number
  investmentInUsd: number
  investmentOutUsd: number
  portfolioUsd: number
  reservesUsd: number
  interventionUsd: number
  target: number
  independence: number
  credibility: number
  openness: number
  exchangePressure: number
  floatingAfterCrisis: boolean
  electricity: number
  priceRegime: string
  tradeUsd: number
  currentUsd: number
}

export interface SupplyContract {
  supplier: string
  orderedUsd: number
  deliveredUsd: number
  freight: number
  tariff: number
  duties?: { machinery: number; electronics: number; metals: number; vehicles: number }
  agreement?: string
  redirectedUsd?: number
  replacementUsd?: number
  exportDiscountUsd?: number
  quota: number
  historical: boolean
  reviewOn: string
}

export interface ResourceIndex {
  name: string
  price: number
  supply: number
  demand: number
  stock: number
}

export interface CommodityExchange {
  markets: ResourceIndex[]
  energyCost: number
  materialCost: number
}

export interface RegionalTransport {
  motorwayAccess: number
  motorwayQuality: number
  railAccess: number
  railQuality: number
  portImprovement?: number
  carsPerThousand: number
  river: string | null
  activity?: {
    month: string
    carKm: number
    roadTonneKm: number
    railTonneKm: number
    riverTonneKm: number
    fuelLitres: number
    navigability: number
    restriction: 'ice' | 'flood' | 'drought' | 'closed' | 'damage' | 'blockade' | null
    riverSaving: number
    waterway?: {
      capacityTonnes: number
      handledTonnes: number
      throughTonnes: number
      gateway: string | null
      locks: number
      damage: number
      channelAvailability: number
    } | null
  } | null
  project?: {
    kind: 'motorwayQuality' | 'motorwayAccess' | 'railQuality' | 'railAccess' | 'waterway' | 'cargoPort'
    startedOn: string
    constructionMonths: number
    costMillionsUsd: number
    spentMillionsUsd: number
    lastSpendMillionsUsd: number
    completedOn: string | null
  } | null
}

export interface InfrastructureRecovery {
  power: number; transport: number; industry: number; services: number; capitalShare: number
  totalLoss: number; totalRestored: number; totalSpending: number; totalGrants: number
  history: { month: string; loss: number; restored: number; spending: number; grants: number
    outstanding: number; airReports: number; seaReports: number }[]
}

export interface OpeningReference { name: string; url: string; matches: boolean }
export interface RegionalRecreation {
  culture: number
  facilities: number
  participation: number
  culturePaid: number
  sportPaid: number
}
export interface RecreationReport extends RegionalRecreation {
  month: string
  requested: number
  sportStrength: number
  softPower: number
}
export interface Region extends Territory {
  recreation?: RegionalRecreation | null
  specialization?: string
  openingEvidence?: {
    country: string; year: number; outputSource?: string | null; incomeSource?: string | null
    nationalGdp?: OpeningReference | null; education?: OpeningReference | null; consumption?: OpeningReference | null
  }
  infrastructure?: InfrastructureRecovery
  transport?: RegionalTransport
  localCurrency?: { code: string; unitsPerDollar: number; output: number; householdIncome: number; spending: number }
  district?: { market?: { investmentUsd: number; capitalUsd: number; nonlocal: number | null }
    insurance?: { protection: number; reserve: number; premium: number; paid: number } | null
    recovery?: SchoolRecovery | null
    householdSize: number; lifeExpectancy: number; healthBurden: number; damage: number; rebuilt: number
    identity: number; divergence: number; skills: number; assistance: number }
  community?: {
    autonomy?: { government: string; elected: string; support: number; taxRate: number; ownRevenue: number
      blockGrant: number; spending: number; costIndex: number; foodMonths: number; euMember: boolean }
    dryMonths?: number; droughtStress?: number
    resilience?: { risk: number; tension: number; months: number; groundwater: number; irrigation: number; irrigationShortage?: number
      recycling: number; desalination: number; construction: number; electricityShare: number; waterInvestment: number; congestion?: number; visitorWater?: number }
    urban: number; specialization: string; cluster: number; warming: number; rainfall: number; water: number
    stateBudget?: {
      ownReceipts: number; sharedRevenue: number; borrowing: number; interest: number; repayment: number
      debt: number; spending: number; informalWork: number; familyAid: number; coverage: number
    }
    stress: number; resources: number; pollution: number; localBudget: number; federalTransfer?: number; localReceipts?: number; employmentShift?: number; informalHousing?: number; priority: string; delivery: number
  }
  housing?: HousingMarket
  presentPopulation: number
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
  ballot: { eligible: number; turnout: number; allocation: string; districtRegion?: string; districtSizes?: number[]; groups: { affiliation: string; votes: number; listVotes?: number; listSeats?: number; seats: number | null }[] } | null
  stapleCoverage: number | null
  inFoodMarket?: boolean
  localFood?: FoodAccounts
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

interface ServiceReform {
  stage: string
  progress: number
  opposition: number
  poll: string | null
  yes: number | null
}

export interface InstitutionProfile {
  constitution?: import('./institutions').ConstitutionalReport
  serviceReform?: ServiceReform | null
  regionalContracts?: Record<string, ServiceReform> | null
  access?: {
    isolation: number; exit: number; entry: number; residence: number; censorship: number
    planning: number; rationing: number; fear: number; grievance: number; informalShare: number
    exchangePremium: number; malnutrition: number; powerShortage: number; patronDependence: number
    statisticalConfidence: number; financialAccess: number; politicalExits: number; zoneShare: number
  } | null
  tradePartner?: string | null
  economicZone?: string | null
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

interface Politician {
  name: string
  age: number
  health: number
  experience: number
  ambition: number
  appeal: number
}

export interface PartyOrganization {
  ideology: string; character: string; home: string | null; since: string; origin: string; status: string; evidence: string
  members: number; activists: number; memberAge: number; dues: number; publicGrant: number; donations: number
  spending: number; cash: number; debt: number; reputation: number; core: number; opposition: number; weakMonths: number
  parent: string | null; defectors: number; listPartner: string | null; bloc?: string | null
  wings: { name: string; share: number; candidate: string; rank: number; patron: string; loyalty: number }[]
  congress: { held: string; winner: string; votes: number; chair: string } | null
}
export interface PartySystem {
  undecided: number
  relations: { a: string; b: string; trust: number; rivalry?: number }[]
  archive: { id: string; name: string; since: string; until: string; reason: string }[]
  samples: { date: string; support: Record<string, number>; undecided: number }[]
  flows: { from: string; to: string; points: number }[]
  changes: { party: string; change: number; performance: number; organization: number; programme: number; other: number }[]
  cabinets: { since: string; term: number; arrangement: string; parties: string[]; premier: string | null }[]
  pact: { term: number; months: number; disputes: number; budget: string; confidenceVotes: number | null; partners: string[]; priorities: string[] }
  commitments: { sponsor: string; policy: string; start: number; target: number; actual: number; announced: string; status: string; reason: string | null; term: number; agreed: boolean }[]
  policies: Record<string, number>
}

interface LocalMandate { elected?: string; postponed?: string }

export interface PoliticalReport {
  order?: {
    level: string
    form: string
    system: string
    authority: string
    suspended: boolean
    since: string
    armyLoyalty: number
    officerAmbition: number
    securityLoyalty: number
    resilience: number
    protest: number
    organization: number
    strikeMonths: number
    rivalControl: number
    recognition: number
    exile: boolean
    suppressedParty?: string | null
    unlimitedTerms: boolean
    electoralBias: number
    settlement?: string
    transitionTerm?: { review: string; flexible: boolean }
    history: {
      date: string
      reason: string
      level: string
      form: string
      authority: string
      councilVote?: { regions: number; approving: number; eligible: number; represented: number }
    }[]
  } | null
  officeParty: string
  defenseMandate: boolean | null
  congress?: {
    appropriations?: string
    houseBudgetVotes?: number | null
    senateBudgetVotes?: number | null
    primaries?: { year: number; party: string; name: string; office: string; home?: string | null; delegates: number; states: number; campaigns: number }[] | null
    censusYear: number
    districts: Record<string, number>
    separateElectors?: Record<string, number> | null
    senateTerm: number
    senators: { state: string; class: number; party: string; pollYear: number }[]
  } | null
  presidentialElection?: {
    poll: string
    states: { state: string; electors: Record<string, number>; votes: Record<string, number> }[]
    candidates: Record<string, string>
    winner: string
    houseDecision: boolean
    division?: {
      round: number
      states: number
      present: number
      required: number
      quorum: boolean
      delegations: Record<string, string>
      votes: Record<string, number>
    } | null
  } | null
  mandate?: {
    polarization: number; resistance: number; militias: number; veto: boolean; draft: boolean | null; crisisMonths: number
  } | null
  partiesDetail?: PartySystem | null
  asOf: string
  system: { method: string; threshold: number; upperSeats: number; preferential: boolean }
  districtThreshold?: boolean
  roundedThreshold?: boolean
  presidentialPact?: {
    president: string; partners: string[]; seats: number; majority: number; minorityMonths: number; pressure: number; crisis: boolean
  }
  agreement: string
  issue: string
  trust: number
  memory: number
  services: number
  transfers: number
  payroll: number
  turnout: number | null
  pollDate: string | null
  senate: Record<string, number> | null
  power: {
    regime: string; pillar: string; legitimacy: number; loyalty: number; stability: number; mediaControl: number
    patronage: number; corruption: number; approval: number; declared: number; competition: number
    lobby: string; leader: Politician; crisisMonths: number; reformPressure: number
    charterMonths?: number; charterAdopted?: string | null
    blocs: { name: string; influence: number; loyalty: number; cohesion: number; ambition: number; ally: string }[]
  }
  parties: {
    id: string; name: string; leader: Politician; program: Record<string, number>
    support: number; poll: number; campaign: number; credibility: number; cohesion: number
    reformWing: number; loyalty: number; admitted: boolean; votes: number | null; organization?: PartyOrganization | null
  }[]
  groups: { name: string; share: number; approval: number; preference: string; undecided: number }[]
  regions: {
    id: string; name: string; eligible: number; support: number[]; authority: number
    regionalVote?: LocalMandate; municipalVote?: LocalMandate; sharedCouncil?: boolean
    council: string | null; mayor: string | null; branches?: number[]; votes?: Record<string, number> | null; seats?: Record<string, number> | null; undecided: number
  }[]
  ministers: { office: string; party: string; name: string; skill: number; integrity: number }[]
  bills: {
    title: string; proposed: string; decided: string | null; yes: number; total: number; status: string
    implementation: number; referendum: number | null; upperYes: number | null
    publicVote?: { kind: string; deadline: string; signatures: number; cantonsYes?: number | null; cantonsTotal?: number | null }
    review?: string | null; assent?: boolean | null; delegationsYes?: number | null
    sponsor?: string; amendment?: string; division?: Record<string, number>
  }[]
  history: { date: string; kind: string; detail: string }[]
}

export interface WorldRecord { metric: string; holder: string; value: number; achieved: string }
export interface NationalCourse {
  priority: string; secondary: string; adopted: string; reviews: number; improvement: number
  mandate?: { party: string; started: string; delivery: number; reviews: number; taxChange: number; welfareChange: number } | null
  trackRecord: { party: string; kept: number; missed: number; confidence: number }[]
  reformCost: number; importStress: number; flight: number; exposure: number; rebuilding: number
  sequence?: { trigger: string; stage: number; months: number } | null
  sectors: { sector: string; advantage: number; orders: number; expansion: number }[]
  changes?: { output: number; employment: number; productivity: number; population: number
    births: number; deaths: number; netMigration: number; otherPopulation: number
    exportsUsd: number; importsUsd: number; reservesUsd: number; approval: number } | null
}
interface Movement {
  children: number; working: number; seniors: number; educated: number; skilled: number
}
export interface NationalReview {
  affairs?: {
    doctrine: string; adopted: string; goal: string; complement: string; failedReviews: number
    patron?: string | null; rival?: string | null; dependence: number; credibility: number
    production: { disruption: number; knowHow: number; reliance: number; ownership: number; defaults: number; correction: number }
    claims: { creditor: string; currency: string; outstanding: number; remainingMonths: number; nextPrincipal: number; arrears: number }[]
    history: { on: string; kind: string; score: number; factors: { name: string; points: number; partner?: string | null }[] }[]
  } | null
  strategy: { goal: string; adopted: string; baseline: number; current: number; target: number
    reform: string; enacted: string; implementation: number }
  industries: { sector: string; inflow: number; capital: number; relocatedIn: number; relocatedOut: number
    transfer: number; efficiency: number }[]
  partners: { country: string; weight: number; economic: number; security: number }[]
  productivity: number; borrowing: number; redemption: number; revaluation: number; relief: number; reserveCover: number
  annual?: { year: number; population: number; births: number; deaths: number; migration: number; output: number
    employment: number; imports: number; exports: number; investment: number; reserves: number; debtRatio: number
    shortfall: number; life: number; support: number; growth?: number | null; skilledBalance: number
    crisisMonths: number; warMonths: number } | null
}
export interface DevelopmentPeriod {
  through: string; months: number; openingPopulation: number; population: number
  workingAge: number; seniors: number; births: number; deaths: number; netMigration: number
  territoryChange: number; otherChange: number; turned15: number; turned65: number
  realOutputUsd: number; residentMonths: number; lifeExpectancy: number; technologyShare: number
  pupilGap: number; workerGap: number; displaced: number; returned: number
  affectedRegions: number; repairSpendingUsd: number; boundaryChange: boolean
}
export interface SchoolRecovery {
  pupilGap: number; workerGap: number; missed: number; caughtUp: number; insecurity: number; quietMonths: number
}
export interface DevelopmentHistory { current: DevelopmentPeriod; years: DevelopmentPeriod[] }
export interface CountryProgress {
  history?: DevelopmentHistory | null
  review?: NationalReview | null
  mobility?: { arrivals: Movement; departures: Movement } | null
  course?: NationalCourse | null
  council?: {
    startYear: number; targetGrowth: number; months: number; performance: number
    reformers: number; planners: number; social: number; industryShift: number; childLimit: number | null
  }
  industry?: {
    name: string; sector: string; progress: number; operatingShare: number; investmentUsd: number
    spentUsd: number; outputTwh: number; capacityGain: number; budgetUsd: number
  }
  reconstruction?: {
    displaced: number; returned: number; recoveringRegions: number; restoredShare: number; repairSpendingUsd: number
  }
  published: string; reputation: number; skillBalance: number; crisisMemory: number; regionalGap: number
  lifeExpectancy: number; householdSize: number; healthBurden: number; damage: number
  upwardMoves: number; downwardMoves: number; growthMonths: number
  diaspora: { host: string; residents: number; qualified: number; returned: number; skilledDepartures: number
    skilledReturns: number; savingsBroughtHomeUsd: number; temporaryWorkers?: number; pendingReturns?: number; integrating?: number }[]
  care?: { hiv: number; tuberculosis: number; treatment: number }
  farmDisruption?: number
  minerals: { worldPrice?: number; mineral: string; reserves: number; extracted: number; discovery: number; unitCost: number
    depletion?: number; capacity?: number
    demand: number; imported: number; exported: number; inventory: number; used: number
    processing?: { refiningCapacity:number; recycled:number; substituted:number; strategicStock:number; targetDays:number; released:number
      criticalDemand:number; criticalUsed:number; defenceDemand:number; defenceDelivered:number; componentOutput:number; shortageMonths:number
      coordinatedCut?:boolean; quota?:number; emergency?:boolean }
    sites?: { region:string; economic:number; geological:number; grade:number; output:number; pollution:number; opposition:number
      buildMonths:number; capacity:number; investor?:string; foreignShare:number; nationalised:boolean; occupied:boolean; modernisation:number }[]
    deliveries?: { supplier:string; delivered:number; contract:number; spot:number; until:string; route:string; diverted:number }[] }[]
  chains: { sector: string; productionTonnes?:number; materialCoverage: number; supplierCoverage: number; capacity: number }[]
  finance: {
    capitalUsd: number; contagion: number; financialCentre?: string; shiftedUsd: number; hostedUsd: number
    loanBalanceUsd: number; aidUsd: number; projectFundingUsd?: number; serviceUsd: number; investmentAppeal: number; netBorrowingUsd: number
    investors: { partner: string; capitalUsd: number; newInvestmentUsd: number; exposureUsd: number; stress: number; influence: number }[]
    programs: { organization?: string; recipient: string; started: string; purpose: string; outstandingUsd: number; disbursedUsd: number
      principalUsd: number; interestUsd: number; grantUsd: number; months: number; arrears: number }[]
  }
}
export interface DisasterImpact {
  incident: string; date: string; region: string; kind: string; strength: number
  deaths: number; injured: number; evacuated: number; homeless: number
  damage: number; assetsUsd: number; response: number; waterLoss: number
  emergency: boolean; industrialAccident: boolean; rescuers: number
}

export interface TerritorialMandate {
  kind: 'International' | 'Interim' | 'Disputed' | 'Autonomy'
  civil: string
  military: string
  sovereign?: string | null
  claimant?: string | null
  externalDefense: boolean
  externalDiplomacy: boolean
}

export interface Country extends Territory {
  ownership?: {
    shares: { industry: import('./states/production').Equity; services: import('./states/production').Equity }
    planning?: number | null; labourShare?: number | null; hiddenUnemployment?: number | null
    strategicControl?: number | null; fulfilment?: number | null
  } | null
  recreation?: RecreationReport | null
  mandate?: TerritorialMandate | null
  separatePopulation?: number
  rural?: {
    electricity?: number | null
    drinkingWater?: number | null
    underFiveDeaths: number
    underFiveRisk?: number | null
    ownConsumption: number
    lowerCoverage: number
    middleCoverage: number
    upperCoverage: number
    gateway?: string | null
    transitAvailability: number
  }
  disasters?: DisasterImpact[]
  progress?: CountryProgress
  blocs?: { id:string; name?:string; members:string[]; former:string[]; cohesion:number; fractureYears:number; dissolved?:string|null }[]
  ageBands?: number[]
  succession?: { establishment: string; challenger: string; challengerSupport: number; opened: string; winner?: string; forced?: boolean }
  economyReport?: EconomicReport
  politics?: PoliticalReport
  commodities?: CommodityExchange
  presentPopulation: number
  accounting: { population: number; nominalOutput: number; foodStock: number
    realOutputUsd: number; employed: number; workforce: number; satisfactionTotal: number } | null
  flag: string
  currency: string
  unitsPerDollar: number
  referenceUnitsPerDollar: number
  policyRate: number
  canSetPolicyRate?: boolean
  regime: string
  form?: string
  politicalAxes: number[]
  institutions: InstitutionProfile | null
  isState: boolean
  usesMoney: boolean
  governmentSupport: number
  governmentTerm: number
  energy: { origin?:EnergyOrigin;physical?:PowerAccount;prices?:number[];sales?:{buyer:string;flow:PowerFlow}[];coverage: number; stock: number; imports: number; exports: number; household?: { demand: number; use: number } }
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
    previous?: {id:string; name:string; seats:number}[]
    groups: { id: string; name: string; seats: number; governing: boolean; supportsGovernment: boolean; toleratesGovernment?: boolean }[]
    appointment: string | null
    proposedParties: string[] | null
    confidence: { parties: string[]; active: boolean; effectiveOn: string | null; seatsWithSupport: number; abstainOnly: boolean; toleratingSeats: number } | null
    caretaker: boolean
    outgoingSince?: string
    correctiveSeats?: number
    supplementary?: { due: string; districtSeats: number; listSeats: number }
    lastSupplementary?: { on: string; unfilled: number; gains: { party: string; seats: number }[] }
    nonresident?: { registered: number; votes: number; seats: number; reserved: number; byTurnout: boolean }
    confidenceLostOn: string | null
    provisional: boolean
    constituent?: boolean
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
    ballot?: {
      method: 'Electors' | 'Plurality' | 'Majority' | 'Territorial' | 'Congress' | 'Preference' | 'Confirmation'
      threshold: number | null
      inclusive: boolean
      alternative: number | null
      alternativeInclusive: boolean
      margin: number
      districts: number
      of: number
      interval: number
      firstRound: string | null
      firstShare: number | null
      secondShare: number | null
      registrationClosed?: boolean
    }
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
  hasAppropriation?: boolean
  publicAccounts?: PublicAccounts
  banking: BankingState | null
  authorityFacility: AuthorityFacility | null
  bankingEvidence: BankingEvidence[] | null
  publicProjects: PublicProject[] | null
  publicMaintenance?: PublicMaintenance[]
}

export interface PublicProject {
  id: string
  name: string
  regionId: string
  regionName: string
  kind: 'Education' | 'Healthcare' | 'Passengers' | 'Energy' | 'Food'
  startedOn: string
  completedOn: string | null
  spentMillionsUsd: number
  lastSpendMillionsUsd: number
  addedCapacity: number | null
}

export interface PublicMaintenance {
  name: string
  account: {
    targetId: string
    kind: PublicProject['kind']
    month: string
    condition: number
    requiredMillionsUsd: number
    spentMillionsUsd: number
  }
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
  priority?: number
  reports?: WorldEvent[]
  id: string
  type: string
  date: string
  countryId: string
  regionId: string | null
  title: string
  explanation: string
  causeId: string | null
  partnerCountryId?: string | null
}

export interface RouteEndpoint {
  portId?: string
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
  airport?: {
    connections: string[]
    transfers: { regionId: string; leg: PassengerTransfer }[]
  } | null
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
  smallLanding?: boolean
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
  activeRestriction: 'blockade' | 'conflict' | null
}

export interface TerminalMovement {
  traffic: TerminalTraffic
  fromTerminalId: string
  toTerminalId: string
  requested: number
  delivered: number
  causeId: string | null
  withoutRestriction: number | null
  equivalentDelayDays: number
  foregoneReceiptsMillionsUsd: number
  deferredEnergy: number
  recoveredEnergy: number
}

export interface Shipyard { regionId: string; jobs: number; capacityUsd: number; outputUsd: number }
export interface NavalPosition { home: string; location: string; personnel: number; shoreOnly: boolean }
export interface NavyLedger {
  ageCost: number | null
  localOrders: number | null
  yards: Shipyard[]
  fleets: { id: string; home: string; personnel: number; ageYears: number; since: string
    history: { month: string; location: string; personnel: number; ageYears: number; spending: number | null }[] }[]
}
export interface MaritimeMonth {
  month: string
  passages: { id: string; capacity: number; available: number; used: number; feesUsd: number; waitDays: number; restrictedShare: number
    channel?: { operator?: string; shores: string[]; regime: string; policy: string; target?: string; fee: number
      draft: number; beam: number; improvement: number; damage: number; mines: number; blockade: number; escort: number
      water: number; waterUsed: number; status: string; navalBans: string[]; tradeBans: string[]
      detours?: { via: string[]; cargoUsd: number }[]
      history: { month: string; status: string; used: number; feesUsd: number; loss: number }[]
      exposure: { country: string; share: number; cargoUsd: number }[] } }[]
  ports: { terminalId: string; countryId: string; capacity: number; handled: number; waiting: number
    waitDays: number; receiptsUsd: number; jobs: number; yard: Shipyard | null; congestedMonths?: number }[]
  shipments: { traffic: string; from: string; to: string; valueUsd: number; slots: number; via: string[]
    days: number; feesUsd: number; rerouted: boolean; heldUsd: number; arrivedUsd?: number
    divertedUsd?: number; seller?: string; buyer?: string }[]
}
export type FreightKind = 'industry' | 'food' | 'oil' | 'lng' | 'coal' | 'products' | 'energy'
export interface FreightLane {
  traffic: FreightKind; from: string; to: string; seller: string; buyer: string; via: string[]
  sent: number; arrived: number; afloat: number; held?: number; waiting?: number
  waitDays?: number; diverted?: boolean; progress?: number; sailingDays?: number
  turn?: { longitude: number; latitude: number; passed: number; progress: number }
}
export interface FreightPort {
  id: string; country: string; name: string; longitude: number; latitude: number; load: number
  waitingUsd: number; waitDays: number; congestedMonths: number
  closed?: boolean; extraCapacity?: number; expansionPaid?: number
}
export interface StockCover {
  country: string; industry: number | null; food: number | null; oil: number | null
  gas: number | null; coal: number | null; products: number | null
}
export type FreightDirection = 'imports' | 'exports' | 'transit' | 'domestic'
export interface FreightTotals {
  directions?: Partial<Record<FreightDirection, FreightTotals>>
  traffic: FreightKind; count: number; sent: number; arrived: number; afloat: number
  held: number; waiting: number; diverted: number
}
export type PipeKind = 'oilLine' | 'gasLine'
export interface PipelineDelivery {
  seller: string; buyer: string; via: string[]; valueUsd: number; volume: number
  busySections: number[]; peak?: { from: string; to: string; used: number; capacity: number } | null
}
export interface PipelineView {
  count: number; valueUsd: number; volume: number; busy: number; deliveries: PipelineDelivery[]
  local?: { imports: number; exports: number; transit: number } | null
}
export interface OverlandJourney { regions: string[]; distanceKm: number; days: number }
export interface RegionalFoodDelivery {
  from: string; to: string; seller: string; buyer: string; units: number; capacity: number; destinationDays?: number
}
export interface StockMovement {
  opening: number; production: number; arrived: number; sent: number; demand: number
  used: number; closing: number; inTransit: number; aidReceived?: number; aidSent?: number
  aidInTransit?: number; loss?: number; target?: number; released?: number
}
export interface FreightView {
  foodDays?: Record<string, number>
  foodLand?: {
    count: number; units: number; domestic: number; imports?: number; exports?: number
    deliveries: RegionalFoodDelivery[]
  }
  movements?: Partial<Record<FreightKind, StockMovement>>
  pipelines?: Partial<Record<PipeKind, PipelineView>>
  month: string; country: string | null
  totals: FreightTotals[]; through: Record<string, FreightTotals[]>
  lanes: FreightLane[]; ports: FreightPort[]; passages: MaritimeMonth['passages']
  direct: {
    count: number; valueUsd: number; deliveries: { seller: string; buyer: string; via?: string; valueUsd: number; journey?: OverlandJourney }[]
    local?: { imports: number; exports: number; transit: number }
  }
  reserves: StockCover[]
  inputs: { openingUsd: number; dispatchedUsd: number; arrivedUsd: number; inTransitUsd: number
    demandUsd: number; usedUsd: number; closingUsd: number; strategicUsd: number; releasedUsd: number
    adaptingUsd?: number; adaptedUsd?: number
    days: number; targetDays: number; dependence: number; reliability: number; concentration: number
    mainSupplier: string | null; mainShare: number; pressure: number; shortMonths: number; replacementUsd: number } | null
}
export interface CivilTransport {
  maritime?: MaritimeMonth | null
  terminals: CivilTerminalView[]
  movements: TerminalMovement[]
}

export interface PowerFlow {
  via?: string[]; invoiceUsd?: number; transitUsd?: number; minimum?: number
  supplier:string;carrier:number;mode:string;volume:number;capacity:number;price:number;fee:number;transit?:string;contractMonths:number
}
export interface EnergyOrigin {
  source:string;estimatedFuels:boolean;generation:number[];demand:number;extraction:number[];use:number[]
  fuelSource?:string|null;oilReserves?:number|null;gasReserves?:number|null
}
export interface PowerAccount {
  trade?: { purchasesUsd:number; salesUsd:number; transitUsd:number; netUsd:number }
  lines?: {carrier:number; a:string; b:string; capacity:number; used:number; added:number; constructionMonths:number; pendingCapacity?:number}[]
  terminal?: {region:string; export:boolean; capacity:number; fundedMonths:number; duration:number} | null
  gasBuildMonths?: number
  wholesalePrice?:number; gasPrice?:number; lngImportCapacity?:number; lngExportCapacity?:number
  restrictions?: { stage:number; industry:number; households:number; essential:number }
  nuclear?: {
    expertise:number; staffing:number; legacyTonnes?:number; releasedTonnes?:number; extensionUsd:number; decommissionUsd:number; emergencyUsd:number
    stations:{name:string;region:string;capacity:number;age:number;life:number;output:number;recoveryMonths:number;evacuated:number;refuelling:boolean;safety?:PlantSafety|null}[]
    fuel:{opening:number;feed:number;processed:number;imports:number;exports:number;used:number;closing:number;pending:number;salesUsd:number
      contract?:{supplier:string;remaining:number;volume:number;delivered:number;price:number}|null}
  }
  plants:{maintenanceBacklog?:number;region:string;output:number;capacity:number;age:number;offline:number;retired:number;building:number;progress:number;cost:number;jobs:number}[]
  fuels:{opening:number;production:number;imports:number;exports:number;demand:number;used:number;closing:number;reserveDays:number;targetStock?:number;released?:number;inTransit?:number;deposit:number;discovery:number;capacity:number
    wells?:{capacity:number;fundedMonths:number;duration:number}}[]
  purchases:PowerFlow[]
  sectors:number[]
  storage:{capacity:number;opening:number;charge:number;discharge:number;closing:number;efficiency:number}[]
  regions:{region:string;generation:number;demand:number;netIn:number;lost:number;unserved:number;capacity:number;price:number;
    tie?:{peer:string;capacityMw:number;congestedMonths:number;buildingMw:number;fundedMonths:number}|null}[]
  history:{month:string;price:number;generation:number;demand:number;fuel:number;weather:number;currency:number;grid:number;regulation:number}[]
  generation:number;demand:number;used:number;imports:number;exports:number;lost:number;spill:number;unserved:number
  price:number;efficiency:number;poverty:number;reliefShare:number;investmentUsd:number;jobs:number;independence:number
  concentration:number;lngCapacity:number;lngSent:number;atSea:number;transitRevenue:number;quota:number;compliance:number
  basins?: { name:string; inflow:number; release:number; stored:number; drought:number }[]
  temperatureAnomaly:number;runoff:number;accident?:string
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

export interface PopulationBalance {
  playerPopulation?: number
  regions: number; calibratedRegions: number; settledRegions: number; month: string | null
  births: number | null; baselineDeaths: number | null; militaryDeaths: number | null
  baselines: { evidence: { areaId: string; area: string; year: number; source: string; regional: boolean;
    publisher: string | null; publication: string | null; coverage: string | null }; regions: number;
    birthsPerThousand: number; deathsPerThousand: number }[]
}

export interface StatusBallot {
  region: string; parent: string; name: string; movement: string; recipient?: string | null
  opened: string; changed: string; stage: string; reason?: string | null; peaceSettlement: boolean
  observers: string[]; decisions: { country: string; term: number; approved: boolean; votes: number; seats: number }[]
  vote?: { on: string; electorate: number; displaced: number; inaccessible: number; yes: number; no: number
    invalid: number; cast: number } | null
  interrupted?: string | null; quietSince?: string | null
}
export interface TerritorialOrder {
  ballots?: StatusBallot[] | null
  governments: {
    id: string; name: string; flag: string; status: string; since: string; claimant?: string; guarantor?: string
    recognition: string[]; unitedNations: boolean; host?: string; predecessor?: string; lost: boolean
  }[]
  movements: {
    id: string; parent: string; name: string; region: string; identity: number; localLanguage: number; localCommunity: number
    autonomy: number; support: number; dependency: number; phase: string; control: number; sponsor?: string
    defectors: number; disarmed: number; resourceShare: number; transit: boolean; localRevenueUsd: number
  }[]
  zones: { region: string; sovereign: string; controller: string; share: number; since: string; status: string
    claims: string[]; demilitarized: boolean; civilAuthority?: string }[]
}

export interface Constitution {
  order?: TerritorialOrder | null
  states: { id: string; name: string; parent: string; flag: string; regions: string[]; since: string
    terms?: { resourceShare: number; transitPartner?: string; hasPort: boolean } | null }[]
  federations: { id: string; name: string; flag: string; chair: string; members: string[]; since: string; cohesion: number; incomeTaxTarget: number }[]
  processes: {
    id: string; name: string; kind: string; stage: string; updated: string; members: string[]
    regions: string[]; reason: string; eventId: string; observerMission?: string | null
    mandates: { member: string; support: number; turnout: number; consent: boolean }[]
  }[]
}

export interface World {
  recognitionReviews?: Record<string, string> | null
  currencyUnits?: Record<string, { code: string; divisor: number }>
  regionValues?: Record<string, number | null>
  branchId: string
  records?: WorldRecord[] | null
  constitution?: Constitution | null
  populationBalance?: PopulationBalance | null
  displacementRoutes?: { id: string; from: string; to: string; fromId?: string; toId?: string; away: number; displaced: number; returned: number }[]
  civicMarkers: CivicMarker[]
  impacts: { territoryId: string; on: string; kind: 'air' | 'sea' | 'missile' | 'nuclear' }[]
  battleMarkers: BattleMarker[]
  migrationRoutes: { id: string; from: string; to: string; fromId?: string; toId?: string; requested: number; moved: number; causeId: string | null }[]
  militaryMarkers: MilitaryMarker[]
  journeys: Journey[]
  administration: RegionalAdministration[]
  formerSovereignty?: { regionId: string; sovereign: string; since: string; untilExclusive: string }[]
  occupations: RegionalOccupation[]
  contestedControl: { regionId: string; since: string; claimants: string[] }[]
  oppositionRegions?: string[]
  nuclearReserves: NuclearReserveMarker[]
  strategic?: StrategicSituation | null
  settledMonth?: string | null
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
  freight?: FreightView | null
}
export interface RegionalAdministration {
  regionId: string; recognizedTerritory: string; administrator: string; accountingAuthority: string;
  agreementId: string; effectiveOn: string; basis: string; sovereign: string | null
}
export interface RegionalOccupation {
  resistance?: number; disrupted?: boolean; withdrawalOn?: string | null
  regionId: string; sovereign: string; controller: string; since: string; cessionOn: string | null
}
export interface NuclearReserveMarker {
  territory: RouteEndpoint; available: number
}

export interface FrontControl {
  nonSovereign?: 'A' | 'B' | null; domestic: boolean; limited: boolean
}
export interface ContactView {
  countryA?: string; countryB?: string | null
  phase: string; bearing: number; widthKm: number; lanes: number[]
  control?: FrontControl; gaps?: number[]
  on: string; hours: number[]; hasPositions: boolean
  weekLine?: { widthKm: number; lanes: number[] } | null
  monthLine?: { widthKm: number; lanes: number[] } | null
  quarterLine?: { widthKm: number; lanes: number[] } | null
  quarter?: number | null; loadA?: number; loadB?: number; scale?: string
  dividedDays?: number; infrastructureA?: number; infrastructureB?: number
  routeA?: string[]; routeB?: string[]; exposure?: number
  intensity: number; supplyA: number; supplyB: number; week: number | null; month: number | null
}
export interface FieldPoint {
  along: number; depth: number
}
export interface FieldPosition {
  point: FieldPoint; previous?: FieldPoint; number?: number; first: number; strength: number[]
  support: number; forming: number; reserve: number; strain: number
}
export interface DeployedUnit {
  country: string | null; formation: string | null; home: string | null; mobility: string | null
  readiness: number | null; present: number; arrived: number; position: FieldPosition; equipment: Record<string, number> | null
}
export interface DeployedSide {
  name: string; delivery: number; ammunition: number; fuel: number; cutOffDays: number; units: DeployedUnit[]
  supplyRoute?: string[]
}
export interface ContactSector {
  a: number; b: number; worksA: number; worksB: number; pocketA?: number; pocketB?: number; momentum?: number
  engagedA?: number; engagedB?: number; hours?: number; intensity?: number
}
export interface FrontDeployment {
  countryA?: string; countryB?: string | null
  id: string; on: string; openedOn: string; status: string; phase: string; bearing: number; widthKm: number; intensity: number
  left: DeployedSide; right: DeployedSide; sectors: ContactSector[]; control?: FrontControl
}
export interface FrontReview {
  id: string; region: RouteEndpoint; openedOn: string; start: string; through: string
}
export interface FrontFrame {
  marker: BattleMarker; deployment: FrontDeployment
}
// Share only the last successful live view with the history bar. A new
// snapshot owns its own source, so leaving a replay can never restore the
// wrong branch or day. Older frames are held by the open replay itself.
export function deploymentSource(world: string, branch: string, today: string, revision: number) {
  let live: { regions: string; rows: FrontDeployment[] } | undefined
  async function load(date: string, regions: string, signal: AbortSignal) {
    if (date === today && live?.regions === regions) return live.rows
    const query = new URLSearchParams({ date, branch, regions })
    const rows = await request<FrontDeployment[]>('/' + encodeURIComponent(world) + '/front-deployments?' + query, { signal })
    if (date === today && !signal.aborted && rows.length && rows.every(r => r.on === date)) live = { regions, rows }
    return rows
  }
  return { world, branch, today, revision, load }
}
export type DeploymentSource = ReturnType<typeof deploymentSource>
export interface BattleMarker {
  id: string; territory: RouteEndpoint; status: string; count: number
  battles: { id: string; war: string; status: string; line?: ContactView | null }[]
}
export interface MovementCosts {
  repatriation: number; transport: number; allowances: number; lodging: number; civil: number; transit: number; total: number
}
export interface Journey {
  battleId?: string | null
  id: string; countryId: string; country: string; formationId: string; branch: string; personnel: number
  purpose: 'Deployment' | 'Return' | 'Cruise' | 'Transfer'; path: RouteEndpoint[]; destination: RouteEndpoint
  legIndex: number; legProgress: number; distanceKm: number; mode: string | null; waiting: string | null
  waitingDays: number; elapsedDays: number; reroutes: number; fatigue: number; costs: MovementCosts
  currencyId: string; unitsPerDollar: number; transit: { countryId: string; basis: string }[]
}
export interface MilitaryMarker {
  countryId: string; country: string; flag: string; territory: RouteEndpoint; service: string
  personnel: number; national: boolean; approximateSite: boolean; administrator: string | null
  sharedTerminalId: string | null; siteName: string | null; submarines: number | null; aircraftCarriers?: number | null; offshoreEstimate?: boolean
}
export type EquipmentCategory = 'Tanks' | 'ArmoredVehicles' | 'Aircraft' | 'SurfaceShips' | 'AircraftCarriers' | 'Submarines' | 'Artillery'
export type EquipmentType = 'MainBattleTanks' | 'LightTanks' | 'InfantryFightingVehicles' | 'ArmoredPersonnelCarriers'
  | 'ArmoredReconnaissanceVehicles' | 'TowedArtillery' | 'SelfPropelledArtillery' | 'RocketArtillery' | 'Bombers'
  | 'LightTransport' | 'TacticalTransport' | 'HeavyTransport' | 'OutsizeTransport'
  | 'TankerAircraft' | 'EarlyWarningAircraft' | 'UtilityAircraft' | 'SupportHelicopters'
  | 'Fighters' | 'TransportAircraft' | 'TrainerAircraft' | 'ReconnaissanceAircraft' | 'AttackHelicopters'
  | 'SurfaceCombatants' | 'PatrolAndSupportShips' | 'AircraftCarriers' | 'Submarines'
export interface ArmyEquipment {
  category: EquipmentCategory; count: number | null; level: number | null; model: string | null
  groups: { type: EquipmentType; count: number; techPower: number; readyCount?: number | null }[] | null
  type?: EquipmentType | null; observedOn?: string | null; evidence?: string | null; source?: string | null; levelSource?: string | null
  purchased?: boolean
}
export interface RegionalAirDefense {
  systems: number; level: number; missileDefenseSystems: number; missileDefenseLevel: number
}

export interface InterceptionOutcome {
  committed: number; intercepted: number; reached: number; defenseLevel: number
  engagements: { regionId: string; region: string; source: 'AirDefense' | 'Fighters' | 'MissileDefense'; shipborne?: boolean;
    defenseTechPower: number; targetTechPower: number; chance: number; attempts: number; shotDown: number }[] | null
}
export interface CarrierAirGroup {
  ship: number; formationId: string; regionId: string; location: string; fighters: number; aboard: number
  flight: { count: number; regionId: string; area: string; departed: string; returning: boolean } | null
  completedFlights: number; lastReturn: string | null
}
export interface RegionalArmy {
  carrierAirGroups: CarrierAirGroup[]
  countryId: string; country: string; flag: string; regionId: string; region: string; date: string
  revision: number; personnel: number; nationalPersonnel: number | null; commandable: boolean; seaAreaKm2: number | null
  units: { branch: string; personnel: number }[]
  nationalEquipment: ArmyEquipment[]
  equipment: ArmyEquipment[]
  airDefense: RegionalAirDefense | null
  formations: { id: string; branch: string; personnel: number; mobility: 'Infantry' | 'Mechanized' | null; home: string; detachment: boolean;
    homeRegionId: string; hasDetachments: boolean; serviceType: string | null;
    equipmentCrew: boolean; fatigue: number; resting: boolean;
    mission: { battleId: string; defending: boolean; region: string } | null;
    movement: { destinationRegionId: string; destination: string; orderId: string; purpose: 'Transfer' | 'Deployment' | 'Return' | 'Cruise' } | null }[]
}
export interface MilitaryService {
  plan: { branch: string; personnel: number | null; reserves: number | null; budgetShare: number;
    personnelEvidence: string | null; infantry: number | null; surfaceFleet: number | null;
    submarinePersonnel: number | null; submarines: number | null; submarineEvidence: string | null;
    aircraft: number | null; strategicStatus: string | null; includedSubmarineShare: number | null; includedStrategicShare: number | null }
  approved: number | null; spent: number | null; payroll: number | null; operations: number | null; investment: number | null
  spentYearAgo: number | null
}
export interface DefenseAuthorization { id: string; approvedOn: string; effectiveMonth: string; reason: string; ceiling: number | null }
export interface EscalationAssessment { risk: number; level: string; politicalCost: number; reason: string; change: number | null }
export type TradeAction = 'trade-request' | 'trade-reply' | 'trade-talk' | 'trade-agree' | 'trade-panel'
  | 'trade-appeal' | 'trade-implement' | 'trade-review'

export interface TradeDocket {
  consultationPartners?: { id: string; name: string }[]
  archive: { id: string; title: string; complainant: string; respondent: string; requestedOn: string;
    milestones: { on: string; title: string; source: string; detail: string | null }[] }[]
  forums: { id: string; name: string; member: boolean; memberSince: string | null; source: string | null }[]
  cases: { id: string; title: string; forum: string; historicalRequest: boolean; source: string | null;
    complainant: string; complainantName: string; respondent: string; respondentName: string;
    counterpartId: string; counterpart: string; standing: boolean; actions: TradeAction[];
    elapsedDays: number | null; implementationOverdue: boolean;
    impact: { month: string; capacity: number; delivered: number; capacityWithoutRestriction: number;
      deliveredWithoutRestriction: number; lostExportReceiptsUsd: number; extraReplacementCostUsd: number } | null;
    progress: { requestedOn: string; repliedOn: string | null; talksOn: string | null; panelEligibleOn: string;
      complainantAgreedOn: string | null; respondentAgreedOn: string | null; panelRequestedOn: string | null;
      settledOn: string | null; panel: { establishedOn: string; reportedOn: string | null; finding: string | null;
        adoptedOn: string | null; implementationDueOn: string | null; implementationOrderedOn: string | null;
        implementedOn: string | null; closedOn: string | null;
        appeal: { filedOn: string; filedBy: string; reportedOn: string | null; finding: string | null } | null;
        reviews: { filedOn: string; reportedOn: string | null; compliant: boolean | null }[] | null } | null } | null }[]
}

export type TerritorialTerm = 'ReturnControl' | 'Cede' | 'CivilAdministration'

export interface LinkedFront {
  id: string; sideA: string; sideB: string; internal: boolean
  battleId?: string; regionId?: string; region?: string
}

export interface ConflictNetwork {
  reviewed: string
  invite?: { dispute: string; count: number; parties: string[] }
  connections: {
    first: LinkedFront; second: LinkedFront; since: string; belligerents: string[]; suppliers: string[]; adjacent: boolean
  }[]
  borders: {
    country: string; belligerent: string; incidents: number; pressure: number; since: string; region: string; front: LinkedFront
  }[]
  missions: {
    donor: string; recipient: string; departure: string; delivered: boolean; kits: number; volunteers: number; trainees: number
    defenceOnly: boolean; proxy: boolean; front: LinkedFront
  }[]
  conferences: {
    id: string; convenor: string; parties: string[]; opened: string; changed: string; phase: string; objection?: string
    dispute: string; count: number; effective?: string; until?: string; signed: string[]; canVote: boolean
  }[]
}

export interface CeasefireCase {
  id: string
  name: string
  counterpartId: string
  counterpart: string
  canPropose: boolean
  scopes: { id: string | null; name: string }[]
  offers: { offer: { id: string; days: number; proposedOn: string; respondBy: string;
    startsOn: string | null; endsOn: string | null }; proposer: string; recipient: string; scope: string;
    status: string; canRespond: boolean }[]
}

export interface ServiceMonth {
  regulars: number; mobilized: number; recruits: number; graduates: number; departures: number; training: number
  professionalism: number; experience: number; morale: number; weariness: number; recoveryBurden: number
  reserveStatus: string; spendingShare: number; activeDays: number; deaths: number; displaced: number; extraCost: number
}

export interface AmmunitionLoad {
  smallArms: number; tank: number; tube: number; rocket: number; aviation: number
}

export interface AmmunitionBalance {
  estimated: boolean
  on: string; stock: AmmunitionLoad; target: AmmunitionLoad; stocked: AmmunitionLoad; inTransit: AmmunitionLoad
  free: AmmunitionLoad; produced: AmmunitionLoad; used: AmmunitionLoad; lostToday: AmmunitionLoad; totalLost: AmmunitionLoad
}

export interface WarheadStore {
  regionId: string | null; available: number; sealed: number; destroyed: number
  lastHit?: string | null; lastDestroyed?: number; lastSealed?: number
  blocked?: boolean; securedOn?: string | null
  custody?: { controller: string | null; since: string; reviewedOn: string; status: string } | null
}

export interface WarheadInventory {
  opening: number; produced?: number; used: number; migrated: boolean; legacyLost?: number; legacyUsed?: number
  stores: (WarheadStore & { region: string | null })[]
  transfers?: { eventId: string; departed: string; origin: string; destination: string; count: number
    updated: string; paused: boolean; supervised: boolean; withdrawal?: boolean; diverted: boolean; returning: boolean }[]
}

export interface NuclearDoctrine {
  inTransit?: number
  reviewStarted: string | null
  regimeChangedOn: string | null
  statement?: { on: string; decision: string } | null
  posture: string; since: string; pledgeOn: string | null; breachOn: string | null; credibility: number
  reserve: number; available: number; sealed: number; retired: number; lost: number; inspectionMonths: number; alert: number
  inventory?: WarheadInventory | null
}

export interface NuclearAction {
  actor: string; delivery: 'Bomber' | 'Ballistic missile' | 'Submarine'; committed: number; stopped: number
  magnitude: number; scope: string; regionId: string | null; answerTo: string | null; breach: boolean
}

export interface DepotReport {
  eventId: string; on: string; owner: string; regionId: string; enemy: string; destination?: string | null
  moved: number; disabled: number; blocked: number
  evacuated?: AmmunitionLoad; destroyed?: AmmunitionLoad; captured?: AmmunitionLoad; abandoned?: AmmunitionLoad
  stage?: 'Evacuation' | 'Overrun' | 'Delivered' | 'Diverted' | 'Returned' | 'Released' | 'Recovered' | 'Expired' | 'Supply' | 'Supplied' | 'Waiting' | null
  pending?: AmmunitionLoad; recovered?: AmmunitionLoad
}

export interface LogisticsDepot {
  owner: string; regionId: string; role: 'National' | 'Regional' | 'Field'
  status: 'Operational' | 'Shortage' | 'Threatened' | 'Evacuating' | 'CutOff' | 'Occupied' | 'Ruined'
  stock: AmmunitionLoad; capacity: number; condition: number; coverage: number; shortageDays: number
  incoming: number; pending: number; abandoned: number; building: boolean; carried?: number
}

export interface LogisticsTransfer {
  id: string; owner: string; from: string; to: string; departed: string; progress: number
  rounds: AmmunitionLoad; warheads: number; kind: 'Supply' | 'Evacuation'
  status: 'Moving' | 'Waiting' | 'Diverted' | 'Returning'
}

interface PlantExposure {
  on: string; originRegion: string; land: number; water: number; exclusion: number; shelter: number
}

interface PlantSafety {
  generation: number; standards: number; staffing: number; warDamage: number; condition: string
  controller: string | null; protectedZone: boolean; shutdown: boolean; inspected: string | null; release: number
  history: { on: string; kind: string; condition: string; damage: number; release: number; shelter: number; controller: string | null }[]
}

export interface StrategicSituation {
  countries: { countryId: string; alert: number; pledged: boolean; inSession: boolean; available: boolean
    warheads?: number; accessible?: number; destroyed?: number; inTransit?: number
    credibility: number | null; reviewStarted: string | null; breachOn: string | null
    regimeChangedOn?: string | null; statement?: NuclearDoctrine['statement'] }[]
  stores?: (WarheadStore & { countryId: string; regionId: string })[]
  depotReports?: DepotReport[]
  logistics?: { depots: LogisticsDepot[]; transfers: LogisticsTransfer[] } | null
  reports: { eventId: string; on: string; actor: string; other: string; regionId: string | null
    intercepted: boolean; action: NuclearAction | null }[]
  areas: { countryId: string; regionId: string; eventId: string; on: string; contamination: number; damage: number; recovery: number; plant?: PlantExposure | null }[]
  losses: { countryId: string; regionId: string | null; atSea: { from: string; to: string; progress: number } | null
    on: string; tons: number; rounds: AmmunitionLoad; incidents: number; shipment: boolean }[]
}

export interface NuclearAffairs {
  restrictionUntil?: string | null
  doctrine?: NuclearDoctrine | null
  councils?: { eventId: string; since: string; partner: string; level: number; decided: boolean; reason: string }[]
  decisions?: { eventId: string; on: string; decision: string; reason: string; partner: string | null
    regionId?: string | null; destroyed?: number; sealed?: number }[]
  reports?: { eventId: string; diplomaticAlert?: boolean; usedBy?: string | null; on: string; partner: string | null
    carePressure: number; action?: NuclearAction | null; region?: string | null; actor?: string | null }[]
  climateStress?: number
  harvestLoss?: number
  settledMonth: string | null
  marketShock: number
  position: {
    programme?: { policy:string; status:string; fundedMonths:number; requiredMonths?:number; materialAccess?:number; scrutiny?:number; spending:number; renewed:number; added:number; withdrawn:number; pressure:number; reviewed:string }
    countryId: string; posture: string; concern: number; disarmamentSupport: number; assuranceConfidence: number
    approvalChange: number; demonstrations: boolean; policySpending: number; reliefContribution: number; lastDecision: string | null
    treaties: { id: string; name: string; status: string; changedOn: string | null }[]
  }
  crises: { name: string; response: string; openedOn: string; resolvedOn: string | null; eventId: string }[]
  emergencies: { region: string; regionId: string; on: string; burden: number; displaced: number; awaitingCare: number
    lastMonthReliefTreatments: number; causeId: string; plant?: PlantExposure | null
    aftermath?: { contamination: number; damage: number; initialBurden: number; lastReview: string; recovery: number } | null }[]
}

export interface MissileLedger {
  since: string
  stocks: {
    kind: 'AirDefense' | 'AirToAir' | 'AirToGround' | 'AntiShip' | 'Cruise' | 'Ballistic' | 'AntiTank'
    quantity: number
    grade: number
    opening: number
    made: number
    licensed: number
    exported: number
    imported: number
    used: number
    expired: number
    shortfall: number
    netTransfers: number
    lostInTransit: number
    order?: { mode: 'Domestic' | 'License' | 'Import'; supplier: string; plant: string; remaining: number; held: number } | null
    incoming?: { supplier: string; quantity: number; grade: number; sent: string } | null
  }[]
}

export interface ArmamentPlan {
  on:string; drones:number; newSites:number
  lines:{region:string;family:string;capacity:number;used:number;inputs:number}[]
  orders:{type:EquipmentType;quantity:number;grade:number;supplier:string;mode:string;plant:string;price:number;paid:number;stages:number;held:number;inTransit:boolean}[]
  receipts:{on:string;type:EquipmentType;quantity:number;supplier:string;mode:string;plant:string;restored:number;grade:number}[]
  history:{on:string;built:number;delivered:number;exported:number;imported:number;retired:number;missiles:number;drones:number;value:number;stalled:number;writtenOff?:number}[]
}

export interface DefenseIndustryMonth {
  month:string;budget:number;domestic:number;imports:number;exports:number;otherInvestment:number;costIndex:number
  firms:{id:string;regionId:string;public:boolean;capacity:number;jobs:number;revenue:number;costs:number;equity:number;lossMonths:number;cancelled:number;change?:string}[]
  deals:{seller:string;buyer:string;value:number;months:number}[]
  restrictions:{seller:string;buyer:string;reason:string}[]
  program?:{first:string;second:string;since:string;firstShare:number;secondShare:number}
  review:{
    cabinetPreference:number;publicSupport:number;businessPressure:number;unionPressure:number
    schoolGap:number;healthGap:number;infrastructureGap:number;serviceCut:number;projectCut:number
    vote?:{authority:string;yes:number;total:number;upperYes?:number;upperTotal?:number;requested:number;approved:number;reason:string}
  }
}

export interface Site {
  id:string; country:string; host:string; region:string; branch:string; permanent:number; temporary:number
  capacity:number; condition:number; status:string; shared:boolean; operationsUsd:number; constructionUsd:number
  civilJobs:number; publicSupport:number; history:{date:string; personnel:number; status:string}[]
}
interface CampaignAim { goal: string; region?: string | null; fulfilment: number; acceptance: number }
interface WarObjective { goal: string; region?: string | null; priority: number; progress: number }
export interface FrontMonth {
  month: string; battle: string; region: string; days: number; quietDays?: number; personDays: number; peak: number
  contactHours: number; offensiveDays: number; killed: number; wounded: number
  minor: number; critical: number; missing: number; captured: number
  diedOfWounds: number; crewCases: number; shellingDeaths: number; crewDeaths: number
}
export interface WarStrategy {
  scale?: string | null; reviewed: string; accepted: boolean; disagreement: number; frozenSince?: string | null; reopenings: number
  members: {
    country: string; side: string; joined: string; left?: string | null; primary: WarObjective; secondary: WarObjective
    support: number; exhaustion: number; perceived: number; radicalization: number; prestigeCost: number
    minimum: number; willingness: number; position: string; revisions: number; stalledMonths: number
    killed: number; wounded: number; civilDeaths: number; costUsd: number
    transportDeaths?: number; nonCombatDeaths?: number; diedOfWounds?: number; baseDeaths?: number
    navyDeaths?: number; airDeaths?: number; shipsSunk?: number; shipsDamaged?: number; aircraftLost?: number
  }[]
  bids: {
    on: string; author: string; shareA: number; observers: boolean; payer?: string | null
    reparationsUsd: number; response: string
  }[]
}
export interface SupplyPath { country: string; mode: string; regions: string[] }
export interface CampaignReview {
  command?: { leader: string; friction: number; members: { country: string; role: string; hub?: string; claim?: string; priority: boolean }[] }
  stage?: string; settlementBarrier?: string; deliveredKits?: number; volunteers?: number; aidUsd?: number
  deployments?: { country: string; front: number; travelling: number; waiting: number; constraint?: string;
    nationalUsed: number; nationalCapacity: number; cargoInTransit: number; supplyInTransit: number }[]
  activity?: { month: string; killed: number; peakDeployed: number; fronts: number }[]
  milestones?: { on: string; kind: string; detail?: string }[]
  paths?: SupplyPath[]
  on: string; lastProgress: string; idleDays: number; phase: string; posture: string
  obstacle?: string | null; talks?: string | null; standDown?: string | null; partner?: string | null
  role?: string | null; hub?: string | null; rivalClaim: boolean; replans: number
  coordinationDays: number; supportDays: number; airDays: number; navalDays: number; economicDays: number; transitDays: number
}
export interface ConflictEpisode {
  terms?: { sideA: CampaignAim; sideB: CampaignAim; observers: boolean; payer?: string | null; reparationsUsd: number } | null
  initiator?: string | null
  partners?: { countryId: string; ally: string; sponsor: string; on: string; basis: string; jointDeclaration: boolean
    leftOn?: string | null; exitReason?: string; consent?: number; jointPeace?: boolean }[]
  assistance?: { countryId: string; decision: string }[]
  refusals?: { countryId: string; ally: string; on: string; reason: string }[]
  participants?: string[]
  onNationalTerritory: boolean
  id:string; name:string; sideA:string; sideB:string; start?:string; end?:string; domestic:boolean; underwayAtOpening?:boolean
  fronts:{id:string; regionId:string; status:string; activeDays:number; localParties?: {sideA:string; sideB:string}; openedOn?:string; closedOn?:string; outcome?:string; pauseReason?:string}[]
  chronicle?:{
    operation?: CampaignReview | null
    openingActions?:string
    strategy?: WarStrategy | null
    frontMonths?: FrontMonth[] | null
    participants?: string[]
    seaContactDays?: number; lastSeaContact?: string
    firstContact?:string; lastContact?:string; phase:string; days:number; frontDays:number; rounds:number; grievance:number
    pauses:number; resumptions:number; consentA:number; consentB:number; serviceDeaths:number; civilDeaths:number
    injured:number; displaced:number; costUsd:number; capitalLossUsd:number; quietDays:number
    factions:{name:string; support:number; consent:number}[]
    timeline:{date:string; days:number; intensity:number; phase:string; costUsd:number}[]
    agreement?:{terms:string; autonomy:boolean; observers:boolean; recognition:number; reparationsUsd:number; paidUsd:number; payer?:string
      demilitarizedUntil?:string|null; bufferRegions?:string[]|null; guarantors?:string[]|null}
  }
}
export interface DefenseCouncil {
  treaty: string
  on: string
  defender: string
  activated: boolean
  decisions: { countryId: string; decision: string }[]
}

export interface DefensePact {
  id: string
  name: string
  since: string
  credibility: number
  member: boolean
  dissolvedOn: string | null
  members: string[]
  changes: { on: string; countryId: string; joined: boolean }[]
  review?: {
    suspensions: { country: string; defender: string; since: string; quietSince?: string | null }[]
    notices: { country: string; on: string; months: number }[]
    applications: {
      applicant: string; opened: string; reviewed: string; stage: string; reason?: string
      votes?: { country: string; approved: boolean; votes: number; seats: number }[] | null
    }[]
  } | null
  sessions: (DefenseCouncil & { id: string; initiator: string })[]
}

export interface Agreement {
  partner: string; requested: boolean; topic: string; stage: string; offer: number; round: number
  opened: string; updated: string; reason: string; eventId: string
  terms?: {
    reference: number; carrier?: number | null; duration: number; safeguard: string; proposedBy: string
    private: boolean; signedOn?: string | null; disclosedOn?: string | null; reviewedOn?: string | null
    months: number; due: number; received: number; lastDelivery: number; delay: number; excused: number
    outcome?: string | null; settledOn?: string | null; amendedOn?: string | null; originalMinimum?: number | null
    previousOffer?: { on: string; proposedBy: string; minimum: number; duration: number; safeguard: string } | null
  } | null
}
export interface DiplomaticContact {
  partner: string; trust: number; honoured: number; breaches: number; lastContact: string
  experiences: { on: string; kind: string; topic: string; confidential: boolean; effect: number; eventId?: string | null }[]
}
export interface ForeignOffice {
  published: string; reliability: number; honoured: number; reneged: number; reviewedOn?: string | null
  guarantees: { sponsor: string; protected: string; against: string; from: string; until: string
    credibility: number; publicCredibility: number }[]
  agenda: Agreement[]; contacts: DiplomaticContact[]
}
export interface CountryIndicators {
  subject: string; personnel: number | null; readiness: number | null; stability: number | null
}
export interface CountryAssessment extends CountryIndicators {
  on: string; confidence: number; margin: number; signal: string; sharedBy?: string | null; conflicting: boolean
  alternatePersonnel?: number | null; alternateReadiness?: number | null; alternateStability?: number | null
}
export interface CountryPerspective {
  date: string; branchId: string; revision: number; countryId: string; quality: number; reviewedOn?: string | null
  assessments: CountryAssessment[]; confidential: Agreement[]; contacts: DiplomaticContact[]
  initiatives: { partner: string; topic: string; opened: string
    review: { observedOn: string | null; confidence: number | null; stability: number | null
      conflicting: boolean; trust: number; reliability: number; reason: string } }[]
  claims: { target: string; request: string }[]
}
export interface CountryComparison {
  date: string; branchId: string; revision: number; countries: CountryIndicators[]
}
export interface IntelligenceService {
  crises: { since: string; country: string; partner: string }[]
  quality: number
  reviewedOn: string
  reports: {
    subject: string
    subjectName: string
    concerned: string
    concernedName: string
    kind: 'warning' | 'activity'
    firstOn: string
    on: string
    confidence: number
    source: string
    sourceName: string
    treaty?: string | null
    preparedOn?: string | null
    confirmedOn?: string | null
    activityMonth?: string | null
  }[]
}

export interface FieldInventory {
  category: EquipmentCategory; destroyed: number; inRepair: number; repaired: number
  abandoned: number; replaced: number; salvaged?: number
}
export interface RegionalAgreement {
  id: string; name: string; members: string[]; suspended: string[]; member: boolean; former: boolean
  cohesion: number; fractureYears: number; dissolved?: string | null
  terms?: { effective: string; industrialRelief: number; primaryRelief: number; labourAccess: boolean } | null
  sessions: {
    motion: string; sponsor: string; opened: string; reviewed: string; stage: string; reason?: string | null
    parties: string[]
    votes?: { country: string; approved: boolean; votes: number; seats: number }[] | null
  }[]
}
export interface SecurityProfile {
  directOrders: { army: boolean; peace: boolean; trade: boolean }
  agreements?: RegionalAgreement[] | null
  office?: ForeignOffice | null
  intelligence?: IntelligenceService | null
  defensePacts?: DefensePact[]
  overseas?: { id: string; personnel: number; mode: 'airport' | 'port'; cargo: number; arrived: boolean; equipped?: boolean
    status?: { stage: 'return' | 'approach' | 'loading' | 'inland' | 'landing' | 'transit' | 'staged' | 'deployed'
      regionId: string | null; destination: string | null } | null
    returning: boolean; defending: boolean; campaign: { defender: string; initiators: string[] } | null }[]
  stations?:Site[]
  stationAgreements?:{host:string; guest:string; region:string; from:string; until:string; basis:string; support:number; feeUsd:number; ended?:string; reason?:string}[]
  postings?:{formation:string; region:string; since:string; personnel:number}[]
  episodes?:ConflictEpisode[]
  fledAbroad?:number
  sheltered?:number
  burden?:{trauma:number; protests:number; informality:number; recovery:number; missing:number; captive:number; disabled:number
    indirectDeaths:number; aidUsd:number; reparationsUsd:number; hostFeesUsd:number; emergencyDebtUsd:number} | null
  nuclearAffairs: NuclearAffairs | null
  ammunition?: AmmunitionBalance | null
  conventionalMissiles?: MissileLedger | null
  civilConflicts?: {
    warId: string; country: string; phase: string; objective: string; opposition: string
    since: string; asOf: string; transferOn?: string; restorationOn?: string; resolvedOn?: string
    viability: number; recognition: number
    regions: { regionId: string; region: string; government: number; opposition: number; foreign: number
      support: number; administration: number; infrastructure: number; safety: number; intensity: number }[]
  }[]
  peers?: { countryId: string; name: string; activePersonnel: number | null; reserves: number | null;
    readiness: number; spendingShare: number | null; weariness: number | null }[]
  equipment: ArmyEquipment[]
  navalPositions?: NavalPosition[]
  carrierAirGroups: CarrierAirGroup[]
  fleetReadiness?: {
    corvettes: number; frigates: number; destroyers: number; cruisers: number; replenishment: number
    landing: number; auxiliary: number; sweepers: number; patrol: number; diesel: number; nuclearAttack: number; strategic: number; coastalSubs: number
    carriers: number; carrierType: string | null; deckCapacity: number; mines: number; interdiction: number
  } | null
  navalInventory: { effectiveOn: string; observedOn: string | null; surfaceFleet: number | null;
    submarines: number | null; aircraftCarriers: number | null; evidence: string; source: string }[]
  date: string
  revision: number
  countryId: string
  currencyId: string
  unitsPerDollar: number
  defense: { armaments?:ArmamentPlan; industry?:DefenseIndustryMonth; navy?: NavyLedger | null; activePersonnel: number | null; reserves: number | null; approvedMonthlyBudget: number | null;
    service?: ServiceMonth
    budgetHistory?: { month: string; spending: number | null; service?: ServiceMonth }[] | null
    stores?: { closing: number; availability: number; conversion: number; administrationSpending: number } | null
    lastMonthlySpending: number | null; lastPayroll: number | null; readiness: number; settledMonth: string | null;
    lastCallups: number; lastReleases: number; mobilizedPersonnel: number; serviceSystem: string | null; commitmentMonths: number | null;
    spendingYearAgo: number | null; pendingBudget: DefenseAuthorization | null; budgetAuthority: DefenseAuthorization | null;
    lastVeteranBenefits: number;
    travel?: { accrued: MovementCosts; lastMonth: MovementCosts }
    fieldInventory?: FieldInventory[]
    equipmentPurchases?: { fieldLoss?: FieldInventory }[]
    deploymentSupply: { accruedCost: number; lastMonthSpending: number } | null;
    capacity: { equipmentIndex: number; trainingCoverage: number; maintenanceCoverage: number;
      trainingSpending: number; maintenanceSpending: number; investmentCommissioned: number;
      pendingInvestments: { availableMonth: string; millions: number }[] } | null;
    governance: { authority: 'Civilian' | 'Caretaker' | 'MilitaryAdministration' | 'Transition' | 'NoAuthority';
      since: string; approver: 'Executive' | 'Legislature'; officeholder: string | null; canAuthorize: boolean;
      canContinue: boolean; reason: string; commander: string; commanderSince: string;
      pendingAppointment: { effectiveOn: string; commander: string } | null } | null;
    regionalStaff?: {regionId:string; personnel:number}[]
    composition: { services: MilitaryService[]; unassignedPersonnel: number | null; source: string; evidence: string;
      lastPresenceChange: string | null; lastStaffingChange: string | null } | null } | null
  spendingShare: number | null
  deploymentRegions: { region: string; personnel: number; coverage: number; withdrawUntil: string | null }[]
  transportRestrictions: { id: string; terminal: string; issuer: string | null; lostShare: number;
    until: string | null; active: boolean; changedOn: string }[]
  civilianControl: number | null
  crisisInvestmentRisk: number
  presence: { countryId: string; owner: string; regionId: string; region: string; branch: string; personnel: number; approximateSite: boolean;
    sharedTerminalId: string | null; siteName: string | null }[]
  guarantees: { title: string; provider: string; recipient: string; since: string; until: string | null;
    credibility: number; source: string; active: boolean }[]
  proposals: { id: string; title: string; body: string; sponsor: string; proposedOn: string; voteOn: string;
    rule: string; version: number; legalEffect: string; membershipSource: string; status: string;
    requiredFor: number | null; vetoes: string[]; mediationOffered: boolean | null;
    votes: { countryId: string; country: string; choice: string; permanent: boolean; reason: string }[] }[]
  memberships: { organization: string; record: { id: string; bodyId: string; effectiveOn: string; status: string;
    admittedOn: string | null; reason: string; source: string; historical: boolean } }[]
  foodAid: { id: string; pledgedOn: string; donor: string; recipient: string; origin: string; destination: string;
    purpose: string; pledgedUnits: number; delivered: number; monthlyCapacity: number; status: string;
    recipientTrust: number; deliveries: { month: string; reportedOn: string; units: number }[] }[]
  sanctions: { issuer: string; target: string; purpose: string; restrictedShare: number; reviewOn: string; scheduledEnd: string;
    instrument: 'Energy' | 'Staples'; exemptions: string; record: { id: string; approvedOn: string; implementedOn: string | null; endedOn: string | null;
      reviewedOn: string | null; lastSettledMonth: string | null; lastContractUnitsRestricted: number } }[]
  administration: { regionId: string; region: string; recognizedTerritory: string; administrator: string;
    accountingAuthority: string; effectiveOn: string; basis: string; sovereign: string }[]
  occupations: (RegionalOccupation & { region: string; negotiable: boolean; battleId: string })[]
  contestedControl: { regionId: string; region: string; since: string; claimants: string[] }[]
  mediationChannels: { channel: { id: string; mediator: string; title: string; from: string; until: string | null;
    politicalSupport: number; source: string }; dispute: string; active: boolean }[]
  territorialOffers: { offer: { id: string; battleId: string; regionId: string; proposer: string; recipient: string;
    term: TerritorialTerm; proposedOn: string; respondedOn: string | null; accepted: boolean | null;
    settledOn: string | null; canRespond: boolean }; region: string; proposer: string; recipient: string; status: string }[]
  nuclearReserves: { regionId: string; region: string; available: number }[]
  airDefenses: (RegionalAirDefense & { region: string })[]
  aircraftCount?: number | null
  civilBulletins?: { eventId: string; on: string; source: string; region: string | null }[]
  strategicHistory: { id: string; kind: 'Bombardment' | 'NuclearUse'; on: string; regionId: string; region: string; country: string;
    targetCountryId?: string | null; underway?: boolean; hits?: number | null
    suppliesLost?: { ammunition: number; rounds?: AmmunitionLoad } | null
    airRaid: InterceptionOutcome | null; navalMissile?: boolean; ballistic?: boolean; missileFlight: InterceptionOutcome | null }[]
  hasOlderIncidents?: boolean
  civilianImpacts: { regionId: string; weightedDays: number; battleIds: string[]; lastExposure: number;
    lastSettledMonth: string | null; lastCauseId: string | null }[]
  displacement: { originRegionId: string; hostRegionId: string; away: number;
    lastMonthDisplaced: number; lastMonthReturned: number }[]
  civilianCasualties: { regionId: string; deaths: number; injuries: number; awaitingCare: number;
    lastMonthTreated: number }[]
  serviceLosses: { deserted?: number; missing: number; captive: number; disabled: number; released: number; located: number
    branch: string; personnelUnavailable: number; lastRecordedOn: string; deaths: number | null;
    injuries: number | null; recovering: number | null; returnedToService: number | null; returnedToCivilianLife: number | null }[]
  trade: TradeDocket | null
  network?: ConflictNetwork
  ceasefires: CeasefireCase[]
  populationBalance: PopulationBalance | null
  vitalBalances: { region: string; record: { regionId: string; lastMonthBirths: number; lastMonthDeaths: number; month: string } }[]
  basingPermits: { country: string; region: string; from: string; until: string; basis: string; active: boolean }[]
  reconstructionGrants: { id: string; region: string; authorizedOn: string; pledgedMillionsUsd: number; source: string;
    record: { spentMillionsUsd: number; lastMonthSpentMillionsUsd: number; month: string } | null }[]
  periodEvidence: { kind: string; on: string; title: string; source: string }[]
  coalitionInvolvement: { battleId: string; war: string; regionId: string; region: string; status: string; ally: string;
    joinedOn: string; leftOn: string | null; reason: string }[]
  geopolitics?: {
    international?: {
      date: string; frozen: number | null; liquid: number | null; payments: number | null; restrictions: number | null; components: number | null; chipShare: number | null
      channels: { partner: string; status: string }[]
      missions: { host: string; contributor: string; kind: string; personnel: number; costUsd: number }[]
      factions: { region: string; control: number; proclaimed: boolean; recognition: string | null }[]
      union: { members: string[]; settlementShare: number } | null
      rivers: { partner: string; shortfall: number; treaty: boolean }[]
    } | null
    reviewedOn: string; majorPower: boolean; revisionism: number; orientation: number; influence: number
    partner: string | null; partners: string[]
    areas?: { name: string; kind: string; share: number; tension: number; control: number; partner: string }[]
    incidents?: { on: string; cause: string; organization: string | null; region: string; partner: string }[]
    groups?: { name: string; region: string; strength: number; support: number; lastIncident: string | null }[]
    protection?: { stage: string; since: string; reliefUsd: number; region: string; intervention: string | null }[]
    issues: { actor: string; target: string; region: string | null; claim: number; baseValue: number
      accessLoss: number; minorityGrievance: number; alliancePressure: number; realignment: number
      exposed: boolean; sponsoring: boolean }[]
  } | null
  relationships?: { countryId: string; country: string; towardPartner: number; fromPartner: number }[]
  relations: { id: string; name: string; partner: string; towardPartner: number; fromPartner: number; modeled?: boolean;
    objective: string; counterpartObjective: string
    initiator?: string | null
    signatories?: string[]
    councils?: DefenseCouncil[] | null
    politics?: { cause: string; pressure: number; months: number; regionalStrain: number
      acute?: boolean; lastBlock?: { on: string; reason: string } | null
      demand?: { issuer: string; target: string; request: string; status: string; deadline: string } | null
      backing?: { sponsor: string; recipient: string; months: number } | null
      timeline: { on: string; decision: string }[]
      responses: { countryId: string; decision: string; basis: string; on: string }[] }
    surrender?: { country: string; kind: string; since: string; signedOn: string | null; territoryLost: number; populationLost: number }
    decision: string; warSince: string | null; warStartKnown: boolean; peaceOn: string | null;
    underwayAtOpening?: boolean; firstContact?: string | null; openingActions?: string | null
    campaign?: { id: string; initiators: string[]; allies: string[]; maritimeDays: number; contactDays: number
      operation?: string | null; destination?: string | null; stagingCountry?: string | null
      airDays?: number; landingDays?: number } | null
    noFront?: boolean; phase?: string; quietDays?: number; rounds?: number; seaContactDays?: number
    lastConsultation: string | null; openingSource: string | null;
    escalation: { on: string; towardPartner: EscalationAssessment; fromPartner: EscalationAssessment }[]
    battles: { id: string; regionId: string; region: string; status: string; activeDays: number; pauseReason?: string; openedOn: string; warId: string }[] }[]
}
export interface BattleDetail {
  theatre?: { id: string; regionId: string; region: string; status: string; score: number; closedOn?: string | null
    sideA: string; sideB: string; sideACountryId: string; sideBCountryId: string | null; inCombat: boolean
    phase?: string | null; on?: string | null; disputed?: number | null; supply?: number | null }[]
  date: string; war: string; region: string; sideA: string; sideB: string; administrator: string
  sideACountryId: string; sideBCountryId: string | null; sideAFlag: string | null; sideBFlag: string | null
  objectiveA: string; objectiveB: string
  previousBattleId: string | null
  openingAgreement: { name: string; signedOn: string; reviewOn: string; source: string } | null
  civilianEffects: { source: string; settledMonth: string | null; productionCapacityLoss: number | null;
    treatmentCapacityLoss: number | null; linkedBattles: number; deaths: number | null; injuries: number | null;
    awaitingCare: number | null; displaced: number | null } | null
  coalition: { countryId: string; country: string; flag: string | null; side: 'A' | 'B'; joinedOn: string; leftOn: string | null; reason: string }[]
  battle: { id: string; openedOn: string; status: string; score: number; activeDays: number; calendarDays: number
    ceasefireUntil: string | null; closedOn: string | null; outcome: string | null; latest: BattleDay | null }
}
export interface FieldEquipmentReport {
  lots: { country: string; formation: string; role: string; grade: number; ready: number; transit: number; reserve: number; arrived?: number }[]
  units: { country: string; formation: string; present: number; incoming: number; arrived: number; mode: string; days: number; integrating: number; position?: FieldPosition }[]
  unassigned?: FieldPosition
  incidents: { country: string; role: string; destroyed: number; abandoned: number; light: number; medium: number; heavy: number; breakdown: number; captor?: string }[]
  ammunition: { class: string; balance: number; days: number; used: number }[]
  workshops?: { country: string; role: string; repairs: number }[]
  decision: string; mobility: number; protection: number; compatibility: number; distribution: number
  counterBattery: number; firepower: number; armour: number; suppression: number; coordination: number
  attackDrones: number; fpv: number; engineers: number; recovery: number; precision: number
  reservePersonnel?: number; requested?: number
}
export interface FieldForce {
  report?: FieldEquipmentReport | null
  posture?: string; doctrine?: string; supplyRoute?: string[]; travelDays?: number
  nightShare?: number; drones?: number; jamming?: number; airDefence?: number; airDefenceSystems?: number; escort?: number; sorties?: number
  cutOffDays?: number; congestion?: number
  committed: number; engaged: number; delivery: number; ammunition: number; fuel: number; parts: number
  fatigue: number; experience: number; air: number; sea: number; recon: number; equipment: number
  damage: number; repair: number; isolation: number; rest: number; routes: number; distance: number
  aid: number; stress: number; desertion: number; aircraft: number; vehicles: number; guns: number; ships: number
}
export interface FieldFront {
  on: string; phase: string; widthKm: number; urban: number; weather: number; terrain: number
  intensity: number; left: FieldForce; right: FieldForce; controlA: number; controlB: number
  populationA: number; populationB: number; disputed: number; mines: number; damage: number; civiliansAtRisk: number
  sectors: ContactSector[]
}
type FlankTrend = Pick<FieldForce, 'cutOffDays' | 'delivery' | 'rest' | 'fatigue' | 'posture'> & {
  report?: {
    incidents: FieldEquipmentReport['incidents']
    units: Pick<FieldEquipmentReport['units'][number], 'country' | 'arrived'>[]
    lots: Pick<FieldEquipmentReport['lots'][number], 'country' | 'arrived'>[]
  } | null
}

export type FrontTrend = Pick<FieldFront, 'on' | 'phase' | 'controlA' | 'controlB'> & {
  left: FlankTrend; right: FlankTrend
}

export type BattleTimelineEntry = Pick<BattleDay, 'date' | 'status' | 'score' | 'decision'> & {
  line?: FrontTrend | null
}

export interface BattleDay {
  line?: FieldFront | null
  date: string; status: string; score: number; change: number; decision: string
  intensity: string | null
  participation: { countryId: string; side: 'A' | 'B'; allocatedShare: number; readiness: number; morale: number; actorName: string | null; deployedPersonnel: number | null }[] | null
  calculation: { previousScore: number; participation: number; readiness: number; morale: number; exhaustion: number;
    noise: number; availability: number; baseChange: number; difference: number; standingAvailability: number | null;
    fieldAdjustment?: number; equipmentAdjustment: number; equipment: {
      category: EquipmentCategory; opposingCategory: EquipmentCategory | null; type: EquipmentType | null;
      unitsA: number | null; unitsB: number | null; sideA: number; sideB: number; adjustment: number
    }[] | null;
    accessRestrictions: { id: string; from: string; until: string; factor: number; reason: string }[] | null } | null
}

export type Command = 'play' | 'pause' | 'step' | 'month' | 'speed'

export interface PlayerAccount {
  id: string
  provider: string
  name: string
  createdAt: string
  lastSignInAt: string
  credits: number
}

export interface AccountSession {
  account: (PlayerAccount & { providerSubject: string }) | null
  providers: { id: string; name: string }[]
  localSignInSetup: boolean
  isAdministrator: boolean
  csrfToken: string | null
  dailyCredits: number
  creditTimeZone: string
  observedAt: string
  nextCreditAt: string
}

export interface AccountSummary extends PlayerAccount {
  totalGranted: number
  totalAdjusted: number
  reserved: number
  totalSpent: number
  purchaseCount: number
}

export interface AccountHistory {
  account: AccountSummary
  payments: {
    appliedAt: string
    cost: number
    eventId: string
    world: string
    date: string
    country: string
    region?: string | null
    regionName?: string | null
    partner?: string | null
    party?: string | null
    partyName?: string | null
    targetName?: string | null
    direction: number
    metric: string
    label: string
    changes: { label: string; before: number; after: number; unit: string }[]
  }[]
  nextBefore: number | null
}

export interface AccountsPage {
  accounts: AccountSummary[]
  nextOffset: number | null
}

let csrfToken: string | null = null

export class ApiError extends Error {
  constructor(message: string, readonly status: number) { super(message) }
}

async function fetchApi(path: string, init?: RequestInit) {
  if (csrfToken && init?.method === 'POST') {
    const headers = new Headers(init.headers)
    headers.set('X-WorldSim-CSRF', csrfToken)
    init = { ...init, headers }
  }
  const response = await fetch('/api/v1' + path, init)
  if (!response.ok) {
    const problem = await response.json().catch(() => null) as { detail?: string } | null
    throw new ApiError(problem?.detail ?? 'The server returned HTTP ' + response.status + '.', response.status)
  }
  return response
}

export async function accountSession(): Promise<AccountSession> {
  const session = await (await fetchApi('/session')).json() as AccountSession
  csrfToken = session.csrfToken
  return session
}

export interface BackendPerformance {
  residentBytes: number; managedBytes: number; uptimeSeconds: number; collections: number
  connected: number; failures: number; full: number; patches: number; unchanged: number
  timings: { name: string; count: number; median: number; p95: number }[]
  worlds: { scenarioId: string; date: string; paused: boolean; speed: number; daysPerSecond: number }[]
}

export async function backendPerformance(signal: AbortSignal): Promise<BackendPerformance> {
  return (await fetchApi('/admin/performance', { signal, cache: 'no-store' })).json()
}

export async function listAccounts(offset: number, search = '', signal?: AbortSignal): Promise<AccountsPage> {
  const params = new URLSearchParams({ offset: String(offset), search })
  return (await fetchApi('/admin/accounts?' + params, { signal })).json() as Promise<AccountsPage>
}

export async function accountHistory(id: string, before: number | null, signal?: AbortSignal): Promise<AccountHistory> {
  const path = '/admin/accounts/' + encodeURIComponent(id) + '/spending'
  return (await fetchApi(before == null ? path : path + '?before=' + before, { signal })).json() as Promise<AccountHistory>
}

export async function setAccountCredits(account: AccountSummary, credits: number): Promise<AccountSummary> {
  const response = await fetchApi('/admin/accounts/' + encodeURIComponent(account.id) + '/credits', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ expectedCredits: account.credits, credits }),
  })
  return response.json()
}

export async function signOut(): Promise<void> {
  await fetchApi('/session/sign-out', { method: 'POST' })
  csrfToken = null
}

export async function request<T>(path: string, init?: RequestInit, queued?: () => void): Promise<T> {
  let response = await fetchApi('/worlds' + path, init)
  if (response.status === 202) {
    // The durable receipt is scoped to the signed-in account. Poll only that
    // receipt. Losing connectivity must never cause a second purchase.
    const { queued: id } = await response.json() as { queued: string }
    const url = '/worlds/' + path.split('/')[1] + '/pending/' + encodeURIComponent(id)
    queued?.()
    let delay = 180
    while (response.status === 202) {
      await new Promise(resolve => setTimeout(resolve, delay))
      init?.signal?.throwIfAborted()
      response = await fetchApi(url, { signal: init?.signal, cache: 'no-store' })
      delay = Math.min(2500, Math.round(delay * 1.5))
    }
  }
  return response.json() as Promise<T>
}
