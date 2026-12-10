<script setup lang="ts">
import { computed } from 'vue'
import type { AuthorityFacility, BankingEvidence, BankingState, BudgetAccounts, MonthlyAccounts, TechnologyProgress } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  currency: string
  unitsPerDollar: number
  referenceUnitsPerDollar: number
  accounts: MonthlyAccounts | null
  budget: BudgetAccounts | null
  banking: BankingState | null
  authorityFacility: AuthorityFacility | null
  bankingEvidence: BankingEvidence[] | null
  regional: boolean
  nationalOutput: number
  technology: TechnologyProgress | null
}>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const percent = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 2 })
const months = new Intl.DateTimeFormat('en-GB', { year: 'numeric', month: 'long', timeZone: 'UTC' })
function money(value: number, rate = props.unitsPerDollar) {
  return formatMoney(value, props.currency, rate)
}
const sectors = computed(() => {
  const production = props.accounts?.production
  return production ? [
    { name: 'Industry', ...production.industry },
    { name: 'Private services', ...production.services },
  ] : []
})
const expenditure = computed(() => {
  const account = props.accounts?.expenditure
  return account ? [
    ['Household consumption', account.householdConsumption],
    ['Government consumption', account.governmentConsumption],
    ['Fixed investment', account.fixedInvestment],
    ['Inventory change', account.inventoryChange],
    ['Exports', account.exports],
    ['Imports (deducted)', -account.imports],
  ] as const : []
})
const fiscal = computed(() => {
  const account = props.budget
  return account ? [
    ['Revenue', account.revenue],
    ['Public-service purchases', account.publicConsumption],
    ['Household transfers', account.transfers],
    ['Debt interest', account.interest],
    ['Primary balance', account.primaryBalance],
    ['New borrowing', account.newBorrowing],
    ['Principal repaid', account.principalRepaid],
    ['Closing cash reserve', account.cash],
  ] as const : []
})
</script>

<template>
  <dl v-if="!regional" aria-label="National economic output">
    <div><dt>Monthly GDP</dt><dd>{{ money(nationalOutput) }}</dd></div>
  </dl>
  <section v-if="accounts && regional" aria-label="Regional economic accounts">
    <h3>{{ months.format(new Date(accounts.month + 'T00:00:00Z')) }} economic accounts</h3>
    <table aria-label="Sector accounts">
      <thead><tr><th scope="col">Sector</th><th scope="col">Jobs</th><th scope="col">Hours used</th><th scope="col">Value added</th></tr></thead>
      <tbody>
        <tr v-for="sector in sectors" :key="sector.name">
          <th scope="row">{{ sector.name }}</th>
          <td>{{ numbers.format(Math.round(sector.jobs)) }}</td>
          <td>{{ sector.availableHours ? numbers.format(sector.workedHours * 100 / sector.availableHours) + '%' : '—' }}</td>
          <td>{{ money(sector.valueAdded) }}</td>
        </tr>
      </tbody>
    </table>
    <dl>
      <div><dt>Production GDP</dt><dd>{{ money(accounts.production.gdp) }}</dd></div>
      <div v-if="accounts.defensePersonnel > 0"><dt>Defense personnel</dt><dd>{{ numbers.format(Math.round(accounts.defensePersonnel)) }}</dd></div>
      <div v-if="accounts.production.defense > 0"><dt>Defense services</dt><dd>{{ money(accounts.production.defense) }}</dd></div>
      <div><dt>Expenditure GDP</dt><dd>{{ money(accounts.expenditure.gdp) }}</dd></div>
      <div><dt>Statistical discrepancy</dt><dd>{{ money(Math.abs(accounts.statisticalDiscrepancy) < 0.005 ? 0 : accounts.statisticalDiscrepancy) }}</dd></div>
      <div><dt>Real GDP</dt><dd>{{ money(accounts.realGdp, referenceUnitsPerDollar) }}</dd></div>
      <div><dt>GDP deflator</dt><dd>{{ numbers.format(accounts.gdpDeflator) }}</dd></div>
    </dl>
    <details>
      <summary>Expenditure and closing balances</summary>
      <dl>
        <div v-for="[label, value] in expenditure" :key="label"><dt>{{ label }}</dt><dd>{{ money(value) }}</dd></div>
        <div v-if="accounts.investmentBorrowing != null">
          <dt>Investment funded by bank loans</dt><dd>{{ money(accounts.investmentBorrowing) }}</dd>
        </div>
        <div><dt>Household savings</dt><dd>{{ money(accounts.householdSavings) }}</dd></div>
        <div><dt>Productive capital</dt><dd>{{ money(accounts.productiveCapital, referenceUnitsPerDollar) }}</dd></div>
        <div v-if="accounts.conflictCapitalLoss > 0"><dt>Capital lost to conflict</dt><dd>{{ money(accounts.conflictCapitalLoss, referenceUnitsPerDollar) }}</dd></div>
        <template v-if="accounts.capitalRecovery">
          <div><dt>Unrestored conflict damage</dt><dd>{{ money(accounts.capitalRecovery.unrestored, referenceUnitsPerDollar) }}</dd></div>
          <div><dt>Capital restored this month</dt><dd>{{ money(accounts.capitalRecovery.restored, referenceUnitsPerDollar) }}</dd></div>
          <div><dt>Reconstruction spending within fixed investment</dt><dd>{{ money(accounts.capitalRecovery.settledSpending, unitsPerDollar) }}</dd></div>
          <div v-if="accounts.capitalRecovery.externalGrantSpending > 0">
            <dt>Funded by reconstruction grants</dt><dd>{{ money(accounts.capitalRecovery.externalGrantSpending, unitsPerDollar) }}</dd>
          </div>
        </template>
      </dl>
    </details>
  </section>
  <section v-else-if="budget && !regional" aria-label="National budget accounts">
    <h3>Monthly budget accounts</h3>
    <dl>
      <div v-for="[label, value] in fiscal" :key="label"><dt>{{ label }}</dt><dd>{{ money(value) }}</dd></div>
      <div v-if="budget.bankEquityPurchase > 0"><dt>Bank equity purchased this month</dt><dd>{{ money(budget.bankEquityPurchase) }}</dd></div>
      <div v-if="budget.publicBankEquityCost > 0"><dt>Public bank equity at cost</dt><dd>{{ money(budget.publicBankEquityCost) }}</dd></div>
    </dl>
  </section>
  <p v-else-if="regional || !banking" class="comparison-note">Detailed accounts become available after the first month.</p>
  <section v-if="banking && !regional" aria-label="Banking sector">
    <h3>Banking sector</h3>
    <dl>
      <div><dt>Balance dated</dt><dd>{{ banking.balanceOn }}</dd></div>
      <div><dt>Total assets</dt><dd>{{ money(banking.balance.assets) }}</dd></div>
      <div><dt>Loans outstanding</dt><dd>{{ money(banking.balance.loans) }}</dd></div>
      <div><dt>Nonperforming loans</dt><dd>{{ money(banking.balance.nonperformingLoans) }} · {{ percent.format(banking.balance.nonperformingShare) }} of loans</dd></div>
      <div><dt>Liquid assets</dt><dd>{{ money(banking.balance.liquidAssets) }}</dd></div>
      <div><dt>Other assets</dt><dd>{{ money(banking.balance.otherAssets) }}</dd></div>
      <div><dt>Deposits</dt><dd>{{ money(banking.balance.deposits) }}</dd></div>
      <div><dt>Other funding</dt><dd>{{ money(banking.balance.otherFunding) }}</dd></div>
      <div v-if="banking.balance.centralBankBorrowing > 0"><dt>Central bank loans outstanding</dt><dd>{{ money(banking.balance.centralBankBorrowing) }}</dd></div>
      <div v-if="banking.balance.centralBankInterestPayable > 0">
        <dt>Facility interest awaiting payment</dt><dd>{{ money(banking.balance.centralBankInterestPayable) }}</dd>
      </div>
      <div><dt>Equity</dt><dd>{{ money(banking.balance.equity) }}</dd></div>
      <div><dt>Rate on new loans</dt><dd>{{ percent.format(banking.newLoanRate) }}</dd></div>
      <div><dt>Average rate on performing loans</dt><dd>{{ percent.format(banking.portfolioRate) }}</dd></div>
      <div><dt>Deposit rate</dt><dd>{{ percent.format(banking.depositRate) }}</dd></div>
      <div v-if="banking.capitalConstrained"><dt>Credit conditions</dt><dd>Constrained by bank capital</dd></div>
      <div v-if="banking.liquidityConstrained"><dt>Credit conditions</dt><dd>Constrained by liquidity</dd></div>
    </dl>
    <details v-if="banking.flows">
      <summary>{{ months.format(new Date(banking.flows.month + 'T00:00:00Z')) }} banking flows</summary>
      <dl>
        <div><dt>New loans</dt><dd>{{ money(banking.flows.newLoans) }}</dd></div>
        <div><dt>Principal repaid</dt><dd>{{ money(banking.flows.principalPaid) }}</dd></div>
        <div><dt>Loan interest received</dt><dd>{{ money(banking.flows.loanInterestPaid) }}</dd></div>
        <div><dt>Deposit interest credited</dt><dd>{{ money(banking.flows.depositInterest) }}</dd></div>
        <div><dt>New nonperforming loans</dt><dd>{{ money(banking.flows.newNonperforming) }}</dd></div>
        <div><dt>Loans written off</dt><dd>{{ money(banking.flows.writtenOff) }}</dd></div>
        <div v-if="banking.flows.withdrawals > 0"><dt>Withdrawals paid</dt><dd>{{ money(banking.flows.withdrawals) }}</dd></div>
        <div v-if="banking.flows.unpaidWithdrawals > 0"><dt>Withdrawals awaiting payment</dt><dd>{{ money(banking.flows.unpaidWithdrawals) }}</dd></div>
        <div v-if="banking.flows.assetSaleProceeds > 0"><dt>Proceeds from asset sales</dt><dd>{{ money(banking.flows.assetSaleProceeds) }}</dd></div>
        <div v-if="banking.flows.assetSaleLoss > 0"><dt>Loss on asset sales</dt><dd>{{ money(banking.flows.assetSaleLoss) }}</dd></div>
        <template v-if="banking.flows.intervention">
          <div v-if="banking.flows.intervention.liquidityDrawn > 0">
            <dt>Central bank liquidity drawn</dt><dd>{{ money(banking.flows.intervention.liquidityDrawn) }}</dd>
          </div>
          <div v-if="banking.flows.intervention.liquidityRepaid > 0">
            <dt>Central bank principal repaid</dt><dd>{{ money(banking.flows.intervention.liquidityRepaid) }}</dd>
          </div>
          <div v-if="banking.flows.intervention.facilityInterestAccrued > 0">
            <dt>Central bank interest charged</dt><dd>{{ money(banking.flows.intervention.facilityInterestAccrued) }}</dd>
          </div>
          <div v-if="banking.flows.intervention.facilityInterestPaid > 0">
            <dt>Central bank interest paid</dt><dd>{{ money(banking.flows.intervention.facilityInterestPaid) }}</dd>
          </div>
          <div v-if="banking.flows.intervention.treasuryCashUsed > 0">
            <dt>Treasury cash invested</dt><dd>{{ money(banking.flows.intervention.treasuryCashUsed) }}</dd>
          </div>
          <div v-if="banking.flows.intervention.treasuryDebtIssued > 0">
            <dt>Treasury borrowing for bank equity</dt><dd>{{ money(banking.flows.intervention.treasuryDebtIssued) }}</dd>
          </div>
        </template>
      </dl>
    </details>
  </section>
  <section v-if="authorityFacility && !regional" aria-label="Monetary authority liquidity facility">
    <h3>Monetary authority liquidity facility</h3>
    <dl>
      <div><dt>Loans to banks in the monetary area</dt>
        <dd>{{ formatMoney(authorityFacility.accounts.loansToBanks, authorityFacility.currency, authorityFacility.unitsPerDollar) }}</dd></div>
      <div><dt>Net effect on monetary liabilities</dt>
        <dd>{{ formatMoney(authorityFacility.accounts.netMonetaryLiabilities, authorityFacility.currency, authorityFacility.unitsPerDollar) }}</dd></div>
      <div><dt>Interest receivable</dt>
        <dd>{{ formatMoney(authorityFacility.accounts.interestReceivable, authorityFacility.currency, authorityFacility.unitsPerDollar) }}</dd></div>
      <div><dt>Interest earned since opening</dt>
        <dd>{{ formatMoney(authorityFacility.accounts.interestIncome, authorityFacility.currency, authorityFacility.unitsPerDollar) }}</dd></div>
    </dl>
  </section>
  <section v-if="bankingEvidence?.length && !regional" aria-label="Historical banking records">
    <h3>Historical banking records</h3>
    <dl>
      <div v-for="entry in bankingEvidence" :key="entry.on + entry.title">
        <dt>{{ entry.on }} · {{ entry.title }}</dt>
        <dd>{{ entry.detail }} <a :href="entry.source" target="_blank" rel="noopener noreferrer">Source</a></dd>
      </div>
    </dl>
  </section>
  <section v-if="technology" aria-label="Technology">
    <h3>Technology</h3>
    <p class="comparison-note">Opening benchmark 100</p>
    <table aria-label="Sector technology">
      <thead><tr><th>Sector</th><th>In use</th><th>Available</th><th>World frontier</th><th>Share of frontier</th></tr></thead>
      <tbody>
        <tr v-for="[key, label] in ([['industry', 'Industry'], ['services', 'Services']] as const)" :key="key">
          <th scope="row">{{ label }}</th>
          <td>{{ numbers.format(100 * technology.inUse[key]) }}</td>
          <td>{{ numbers.format(100 * technology.knowledge[key]) }}</td>
          <td>{{ numbers.format(100 * technology.frontier[key]) }}</td>
          <td>{{ percent.format(technology.inUse[key] / technology.frontier[key]) }}</td>
        </tr>
      </tbody>
    </table>
    <dl>
      <div><dt>Research funding / GDP last year</dt><dd>{{ percent.format(technology.annualResearchShare) }}</dd></div>
      <div v-if="technology.adoptionRate != null"><dt>Monthly adoption rate</dt><dd>{{ percent.format(technology.adoptionRate) }} · {{ technology.limitation }}</dd></div>
    </dl>
  </section>
</template>
