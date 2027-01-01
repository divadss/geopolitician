export type ProductionPolicy = {
  strategy: string; sector: string; priority: string; method: string; rescue: string
  planning: number; priceControl: number; foreignLimit: number; years: number; antitrust: boolean
}
export type Equity = { private: number; public: number; cooperative: number; common: number }
export type ProductionOrder = {
  month: string; started: string; review: string; planning: number; prices: number; quality: number
  strategicControl: number; fulfilment: number; scarcity: number; excess: number; queueHours: number
  hiddenUnemployment: number; rescue: number; capitalFlight: number; displacement: number
  labourShare: number; wealth: number; mobility: number; bargaining: number; opposition: number
  housingAccess: number; schoolAccess: number; healthAccess: number; reversed: boolean
  aggregate: { industry: Equity; services: Equity }
  sectors: { sector: string; equity: Equity; foreign: number; quota: number; output: number; reported: number
    rescue: number; labourDividend: number; restitutable: number; retainedJobs: number }[]
  history: { month: string; public: number; cooperative: number; planning: number }[]
}
