import type { Appropriation, BudgetAccounts, FiscalPeriod, Ministry, PublicReceipts } from './api'

// Same recognition rules as BudgetAccounts.Balance. Financing and purchases
// of financial assets do not enter the current month's balance.
export function budgetTotals(b: BudgetAccounts) {
  const income = Math.max(0, b.customsSettlement ?? 0) + b.revenue + (b.europeanGrants ?? 0)
    + (b.compactGrants ?? 0) + (b.compactProjects ?? 0) + Math.max(0, b.developmentAid ?? 0)
  const spending = Math.max(0, -(b.customsSettlement ?? 0)) + b.publicConsumption + b.publicInvestment
    + b.transfers + b.interest + (b.europeanContribution ?? 0) + (b.compactContribution ?? 0)
    + (b.externalGrantsPaid ?? 0) + Math.max(0, -(b.developmentAid ?? 0))
  return { income, spending, balance: b.primaryBalance - b.interest }
}

// In BudgetChapter order. The server sends dense arrays rather than a key
// for every chapter in every close.
export const chapters = [
  'Education', 'Healthcare', 'Public order', 'Administration', 'Research', 'Economic affairs',
  'Maintenance', 'Construction and equipment', 'Defence', 'Pensions', 'Social benefits',
  'Emergency relief', 'Debt interest', 'International transfers',
]
export const incomeLines: Record<keyof PublicReceipts, string> = {
  income: 'Personal income tax', social: 'Social insurance', health: 'Health insurance',
  standard: 'Standard sales tax', reduced: 'Reduced sales tax', excise: 'Excise duties',
  company: 'Corporate tax', production: 'Production taxes', property: 'Property tax',
  customs: 'Customs', extraction: 'Resource royalties', dividends: 'State dividends', fees: 'Fees and services',
  grants: 'Grants and settlements', recovered: 'Recovered tax arrears',
}
const revenueKeys = Object.keys(incomeLines) as (keyof PublicReceipts)[]
export const outlayKinds: Record<keyof Ministry, string> = {
  wages: 'Wages', operations: 'Running costs', capital: 'Investment', other: 'Transfers and interest',
}
const kinds = Object.keys(outlayKinds) as (keyof Ministry)[]
const total = (a: Ministry) => a.wages + a.operations + a.capital + a.other
export const sum = (values?: number[] | null) => values?.reduce((a, v) => a + v, 0) ?? 0

export function statement(b: Appropriation) {
  const spending = b.chapters.reduce((sum, line) => sum + total(line), 0)
  const income = revenueKeys.reduce((sum, key) => sum + b.revenue[key], 0)
  const balance = income - spending
  return {
    income, spending, balance,
    summary: [income, spending, balance],
    revenue: revenueKeys.map(key => b.revenue[key]),
    costs: b.chapters.map(total),
    categories: kinds.map(key => b.chapters.reduce((sum, line) => sum + line[key], 0)),
  }
}

export function cashFlow(p: FiscalPeriod) {
  const overdue = sum(p.overdue)
  const unpaid = overdue - sum(p.openingOverdue) + p.arrearsTransferred
  const { spending, balance } = statement(p.charges)
  return { overdue, unpaid, paid: spending - unpaid, cashBalance: balance + unpaid }
}

export function fiscalYear(start: string) {
  const year = start.slice(0, 4)
  return start.slice(5, 7) === '01' ? year : year + '/' + String(+year + 1).slice(-2)
}
