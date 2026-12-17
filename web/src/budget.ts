import type { BudgetAccounts } from './api'

// Same recognition rules as BudgetAccounts.Balance. Financing and purchases
// of financial assets do not enter the current month's balance.
export function budgetTotals(b: BudgetAccounts) {
  const income = Math.max(0, b.customsSettlement ?? 0) + b.revenue + (b.europeanGrants ?? 0) + (b.compactGrants ?? 0) + (b.compactProjects ?? 0)
  const spending = Math.max(0, -(b.customsSettlement ?? 0)) + b.publicConsumption + b.publicInvestment + b.transfers + b.interest + (b.europeanContribution ?? 0) + (b.compactContribution ?? 0)
  return { income, spending, balance: b.primaryBalance - b.interest }
}
