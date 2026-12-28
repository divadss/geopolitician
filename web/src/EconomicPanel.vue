<script setup lang="ts">
import BudgetPanel from './BudgetPanel.vue'
import ResearchPanel from './ResearchPanel.vue'
import CreditButton from './CreditButton.vue'
import { numberFormat, dateFormat, periodLabel } from './format'
import TerritoryIcon from './TerritoryIcon.vue'
import { budgetTotals } from './budget'
import { computed, ref, watch } from 'vue'
import type { AuthorityFacility, BankingEvidence, BankingState, BudgetAccounts, EuropeanProfile, InfrastructureRecovery, MonthlyAccounts, PublicAccounts, PublicMaintenance, PublicProject, TechnologyProgress } from './api'
import { shortMoney, formatMoney } from './money'

const props = defineProps<{
  europe?: EuropeanProfile | null
  currency: string
  unitsPerDollar: number
  referenceUnitsPerDollar: number
  damageShare?: number
  infrastructure?: InfrastructureRecovery
  accounts: MonthlyAccounts | null
  budget: BudgetAccounts | null
  ledger?: PublicAccounts
  partnerLabel: (id: string) => string
  countryId: string
  month?: string
  openBudget?: boolean
  banking: BankingState | null
  authorityFacility: AuthorityFacility | null
  bankingEvidence: BankingEvidence[] | null
  publicProjects: PublicProject[] | null
  publicMaintenance?: PublicMaintenance[]
  regional: boolean
  fullFigures?: boolean
  nationalOutput: number
  technology: TechnologyProgress | null
}>()
const budgetSection = ref<HTMLElement>()
watch([budgetSection, () => props.openBudget], ([element, open]) => {
  if (open) element?.scrollIntoView({ block: 'start' })
}, { flush: 'post' })
const numbers = numberFormat({ maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 2 })
const damagePercent = numberFormat({ style: 'percent', maximumFractionDigits: 4 })
const months = dateFormat({ year: 'numeric', month: 'long', timeZone: 'UTC' })
const projectUnits: Record<PublicProject['kind'], string> = {
  Education: 'school places', Healthcare: 'treatments per month', Passengers: 'passenger trips per month',
  Energy: 'energy units per month', Food: 'food units per month',
}
function headline(value: number) {
  return props.fullFigures ? money(value) : shortMoney(value, props.currency)
}
function money(value: number, rate = props.unitsPerDollar) {
  return formatMoney(value, props.currency, rate)
}
const damagedSectors = computed((): Record<string, number> => {
  const d = props.infrastructure
  return d ? { Electricity: d.power, Transport: d.transport, Industry: d.industry, 'Public services': d.services } : {}
})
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
    ...(account.localServices ? [['Locally funded services', account.localServices] as const] : []),
    ['Fixed investment', account.fixedInvestment],
    ['Inventory change', account.inventoryChange],
    ['Exports', account.exports],
    ['Imports (deducted)', -account.imports],
  ] as const : []
})
const fiscal = computed(() => {
  const account = props.budget
  if (!account) return []
  const totals = budgetTotals(account)
  return [
    ['Revenue', account.revenue],
    ...((account.developmentAid ?? 0) > 0 ? [['Development aid received', account.developmentAid!] as const] : []),
    ...(account.europeanGrants ? [['EU grants received', account.europeanGrants] as const] : []),
    ...(account.compactGrants ? [['Compact operating grants', account.compactGrants] as const] : []),
    ...(account.compactProjects ? [['Compact project funding', account.compactProjects] as const] : []),
    ...((account.customsSettlement ?? 0) > 0 ? [['SACU receipts', account.customsSettlement!] as const] : []),
    ['Total revenue', totals.income],
    ...((account.customsSettlement ?? 0) < 0 ? [['SACU contribution', -account.customsSettlement!] as const] : []),
    ...(account.compactContribution ? [['Compact contributions', account.compactContribution] as const] : []),
    ...(account.europeanContribution ? [['EU budget contribution', account.europeanContribution] as const] : []),
    ...((account.developmentAid ?? 0) < 0 ? [['Development aid paid', -account.developmentAid!] as const] : []),
    ...(account.externalGrantsPaid ? [['Emergency grants paid abroad', account.externalGrantsPaid] as const] : []),
    ['Public-service purchases', account.publicConsumption],
    ...(account.publicInvestment ? [['Public construction spending', account.publicInvestment] as const] : []),
    ['Household transfers', account.transfers],
    ['Debt interest', account.interest],
    ['Total spending', totals.spending],
    ['Primary balance', account.primaryBalance],
    ['Budget balance', totals.balance],
    ['New borrowing', account.newBorrowing],
    ['Principal repaid', account.principalRepaid],
    ...(account.foreignFundPurchase ? [['Net foreign fund purchases', account.foreignFundPurchase] as const] : []),
    ['Closing cash reserve', account.cash],
    ...(account.compactMaterials ? [['Materials paid for by the donor', account.compactMaterials] as const] : []),
    ...(account.foreignFundUsd ? [['Foreign fund assets', account.foreignFundUsd * props.unitsPerDollar] as const] : []),
    ...(account.stabilizationFund ? [['Of which, stabilization fund', account.stabilizationFund] as const] : []),
  ] as const
})
</script>

<template>
  <dl v-if="!regional" aria-label="National economic output">
    <div><dt>Monthly GDP</dt><dd>{{ headline(nationalOutput) }}</dd></div>
    <div v-if="damageShare">
      <dt>Unrepaired war damage (% of capital)</dt><dd>{{ damagePercent.format(damageShare) }}</dd>
    </div>
  </dl>
  <section v-if="regional && infrastructure" class="recovery">
    <h3><TerritoryIcon name="development" />Infrastructure recovery</h3>
    <dl>
      <div><dt>Unrepaired war damage (% of capital)</dt><dd>{{ damagePercent.format(infrastructure.capitalShare) }}</dd></div>
      <div v-for="(value, label) in damagedSectors" :key="label">
        <dt>{{ label }}</dt><dd>{{ money(value, referenceUnitsPerDollar) }}</dd>
      </div>
      <div><dt>Total capital lost</dt><dd>{{ money(infrastructure.totalLoss, referenceUnitsPerDollar) }}</dd></div>
      <div><dt>Total capital restored</dt><dd>{{ money(infrastructure.totalRestored, referenceUnitsPerDollar) }}</dd></div>
      <div><dt>Total repair spending</dt><dd>{{ money(infrastructure.totalSpending) }}</dd></div>
      <div><dt>Of which grants</dt><dd>{{ money(infrastructure.totalGrants) }}</dd></div>
    </dl>
    <details class="overview-disclosure">
      <summary>Monthly damage and repairs</summary>
      <div class="repair-history">
        <details v-for="entry in [...infrastructure.history].reverse()" :key="entry.month">
          <summary>{{ entry.month.slice(0, 7) }} · {{ money(entry.outstanding, referenceUnitsPerDollar) }}</summary>
          <dl>
            <div><dt>Air raid reports</dt><dd>{{ entry.airReports }}</dd></div>
            <div><dt>Naval bombardment reports</dt><dd>{{ entry.seaReports }}</dd></div>
            <div><dt>Capital lost to conflict</dt><dd>{{ money(entry.loss, referenceUnitsPerDollar) }}</dd></div>
            <div><dt>Capital restored this month</dt><dd>{{ money(entry.restored, referenceUnitsPerDollar) }}</dd></div>
            <div><dt>Repair spending</dt><dd>{{ money(entry.spending) }}</dd></div>
            <div><dt>Of which grants</dt><dd>{{ money(entry.grants) }}</dd></div>
          </dl>
        </details>
      </div>
    </details>
  </section>
  <div v-if="(ledger || budget) && !regional" ref="budgetSection" class="budget-accounts">
    <BudgetPanel v-if="ledger" :key="countryId" :partner-label="partnerLabel" :ledger="ledger" :currency="currency" :rate="unitsPerDollar" :full="fullFigures" />
    <section v-if="budget" aria-label="National budget accounts">
      <h3 tabindex="-1"><TerritoryIcon name="perCapita" />Monthly budget accounts</h3>
      <p v-if="month" class="comparison-note">{{ periodLabel(month) }}</p>
      <dl>
        <div v-for="[label, value] in fiscal" :key="label"><dt>{{ label }}</dt><dd>{{ money(value) }}</dd></div>
        <div v-if="budget.payrollContributions != null"><dt>Payroll contributions within revenue</dt><dd>{{ money(budget.payrollContributions) }}</dd></div>
        <div v-if="budget.debtCoupon != null"><dt>Average interest rate on outstanding debt</dt><dd>{{ percent.format(budget.debtCoupon) }}</dd></div>
        <div v-if="budget.borrowingLimit != null"><dt>Access to new borrowing</dt><dd>{{ budget.borrowingLimit > 0 ? money(budget.borrowingLimit) : 'Market closed' }}</dd></div>
        <div v-if="budget.newBorrowingRate != null && budget.borrowingLimit"><dt>Rate on new borrowing</dt><dd>{{ percent.format(budget.newBorrowingRate) }}</dd></div>
        <div v-if="budget.paymentArrears"><dt>Overdue payments</dt><dd>{{ money(budget.paymentArrears) }}</dd></div>
        <template v-if="budget.pensions">
          <div><dt>Old-age pensions within transfers</dt><dd>{{ money(budget.pensions.payments) }}</dd></div>
          <div><dt>Pension recipients</dt><dd>{{ numbers.format(budget.pensions.beneficiaries) }}</dd></div>
        </template>
        <div v-if="budget.publicMaintenance != null"><dt>Maintenance within public-service purchases</dt><dd>{{ money(budget.publicMaintenance) }}</dd></div>
        <div v-if="budget.bankEquityPurchase > 0"><dt>Bank equity purchased this month</dt><dd>{{ money(budget.bankEquityPurchase) }}</dd></div>
        <div v-if="budget.publicBankEquityCost > 0"><dt>Public bank equity at cost</dt><dd>{{ money(budget.publicBankEquityCost) }}</dd></div>
      </dl>
      <details v-if="europe?.funds && europe.month">
        <summary>EU payments · {{ europe.month.slice(0, 7) }}</summary>
        <dl>
          <div><dt>Eligible funding</dt><dd>{{ formatMoney(europe.funds.eligible, 'USD', 1) }}</dd></div>
          <div v-if="europe.funds.preAccession"><dt>Pre-accession assistance</dt><dd>{{ formatMoney(europe.funds.preAccession, 'USD', 1) }}</dd></div>
          <div v-if="europe.funds.agriculture"><dt>Agricultural support</dt><dd>{{ formatMoney(europe.funds.agriculture, 'USD', 1) }}</dd></div>
          <div v-if="europe.funds.regional"><dt>Regional investment</dt><dd>{{ formatMoney(europe.funds.regional, 'USD', 1) }}</dd></div>
          <div v-if="europe.funds.research"><dt>Research and innovation</dt><dd>{{ formatMoney(europe.funds.research, 'USD', 1) }}</dd></div>
          <div v-if="europe.funds.disaster"><dt>Disaster assistance</dt><dd>{{ formatMoney(europe.funds.disaster, 'USD', 1) }}</dd></div>
          <div><dt>Net EU transfers</dt><dd>{{ formatMoney(europe.funds.net, 'USD', 1) }}</dd></div>
          <div v-if="europe.totalPaid != null"><dt>Total paid across the EU budget</dt><dd>{{ formatMoney(europe.totalPaid, 'USD', 1) }}</dd></div>
        </dl>
      </details>
    </section>
  </div>
  <slot name="markets" />
  <section v-if="accounts && regional" aria-label="Regional economic accounts">
    <h3><TerritoryIcon name="economy" />{{ months.format(new Date(accounts.month + 'T00:00:00Z')) }} economic accounts</h3>
    <table aria-label="Sector accounts">
      <thead><tr><th scope="col">Sector</th><th scope="col">Jobs</th><th scope="col">Hours used</th><th scope="col">Value added</th></tr></thead>
      <tbody>
        <tr v-for="sector in sectors" :key="sector.name">
          <th scope="row">{{ sector.name }}</th>
          <td>{{ numbers.format(Math.round(sector.jobs)) }}</td>
          <td>{{ sector.availableHours ? percent.format(sector.workedHours / sector.availableHours) : '—' }}</td>
          <td>{{ money(sector.valueAdded) }}</td>
        </tr>
      </tbody>
    </table>
    <dl>
      <div><dt>Production GDP</dt><dd>{{ money(accounts.production.gdp) }}</dd></div>
      <div v-if="accounts.production.foodDistribution"><dt>Food distribution value added</dt><dd>{{ money(accounts.production.foodDistribution) }}</dd></div>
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
        <div v-if="accounts.publicServiceWages != null"><dt>Public-service wages</dt><dd>{{ money(accounts.publicServiceWages) }}</dd></div>
        <div v-if="accounts.payrollContributions != null"><dt>Payroll contributions</dt><dd>{{ money(accounts.payrollContributions) }}</dd></div>
        <div v-if="accounts.serviceEqualization"><dt>Net regional funding adjustment</dt><dd>{{ money(accounts.serviceEqualization) }}</dd></div>
        <div v-if="accounts.dominantIndustry"><dt>Dominant local industry</dt><dd>{{ accounts.dominantIndustry }}</dd></div>
        <div v-if="accounts.pensionPayments != null || accounts.insuredPensions || accounts.pensionArrearsChange">
          <dt>Pensions received by households</dt>
          <dd>{{ money((accounts.pensionPayments ?? 0) + (accounts.insuredPensions ?? 0) - (accounts.pensionArrearsChange ?? 0)) }}</dd>
        </div>
        <div v-if="accounts.insuredPensions"><dt>Paid directly by social insurance</dt><dd>{{ money(accounts.insuredPensions) }}</dd></div>
        <div v-if="accounts.publicMaintenance != null"><dt>Public maintenance spending</dt><dd>{{ money(accounts.publicMaintenance) }}</dd></div>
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
  <p v-else-if="regional || (!budget && !banking)" class="comparison-note">Detailed accounts become available after the first month.</p>
  <slot name="jurisdiction" />
  <slot name="currency" />
  <section v-if="publicProjects?.length" aria-label="Public construction">
    <h3><TerritoryIcon name="politics" />Public construction</h3>
    <details v-for="project in publicProjects" :key="project.id" class="ballot">
      <summary>{{ project.name }} · {{ project.completedOn ? 'In service' : 'Under construction' }}</summary>
      <dl>
        <div><dt>Region</dt><dd>{{ project.regionName }}</dd></div>
        <div><dt>Started</dt><dd>{{ project.startedOn }}</dd></div>
        <div><dt>Paid to date</dt><dd>{{ formatMoney(project.spentMillionsUsd, 'USD', 1) }}</dd></div>
        <div v-if="project.lastSpendMillionsUsd > 0"><dt>Paid at last close</dt><dd>{{ formatMoney(project.lastSpendMillionsUsd, 'USD', 1) }}</dd></div>
        <template v-if="project.completedOn && project.addedCapacity != null">
          <div><dt>Opened</dt><dd>{{ project.completedOn }}</dd></div>
          <div><dt>Capacity added</dt><dd>{{ numbers.format(project.addedCapacity) }} {{ projectUnits[project.kind] }}</dd></div>
        </template>
      </dl>
    </details>
  </section>
  <section v-if="publicMaintenance?.length" aria-label="Public maintenance">
    <h3><TerritoryIcon name="politics" />Public maintenance</h3>
    <details v-for="{ name, account } in publicMaintenance" :key="account.targetId + '/' + account.kind" class="ballot">
      <summary>{{ name }} · {{ percent.format(account.condition) }} of physical capacity available</summary>
      <dl>
        <div><dt>Accounting month</dt><dd>{{ months.format(new Date(account.month + 'T00:00:00Z')) }}</dd></div>
        <div><dt>Routine upkeep cost</dt><dd>{{ formatMoney(account.requiredMillionsUsd, 'USD', 1) }}</dd></div>
        <div><dt>Upkeep and repairs paid</dt><dd>{{ formatMoney(account.spentMillionsUsd, 'USD', 1) }}</dd></div>
      </dl>
    </details>
  </section>
  <section v-if="banking && !regional" aria-label="Banking sector">
    <h3><TerritoryIcon name="politics" />Banking sector</h3>
    <dl>
      <div><dt>Balance dated</dt><dd>{{ banking.balanceOn }}</dd></div>
      <div><dt>Total assets</dt><dd>{{ headline(banking.balance.assets) }}</dd></div>
      <div><dt>Loans outstanding</dt><dd>{{ headline(banking.balance.loans) }}</dd></div>
      <div><dt>Nonperforming loans</dt><dd>{{ headline(banking.balance.nonperformingLoans) }} · {{ percent.format(banking.balance.nonperformingShare) }} of loans</dd></div>
      <div><dt>Liquid assets</dt><dd>{{ headline(banking.balance.liquidAssets) }}</dd></div>
      <div><dt>Other assets</dt><dd>{{ headline(banking.balance.otherAssets) }}</dd></div>
      <div><dt>Deposits</dt><dd>{{ headline(banking.balance.deposits) }}</dd></div>
      <div><dt>Other funding</dt><dd>{{ headline(banking.balance.otherFunding) }}</dd></div>
      <div v-if="banking.balance.centralBankBorrowing > 0"><dt>Central bank loans outstanding</dt><dd>{{ headline(banking.balance.centralBankBorrowing) }}</dd></div>
      <div v-if="banking.balance.centralBankInterestPayable > 0">
        <dt>Facility interest awaiting payment</dt><dd>{{ headline(banking.balance.centralBankInterestPayable) }}</dd>
      </div>
      <div><dt>Equity</dt><dd>{{ headline(banking.balance.equity) }}</dd></div>
      <div><dt>Rate on new loans</dt><dd>{{ percent.format(banking.newLoanRate) }}<CreditButton metric="loanPremium" /></dd></div>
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
    <h3><TerritoryIcon name="perCapita" />Monetary authority liquidity facility</h3>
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
  <details v-if="bankingEvidence?.length && !regional">
    <summary>Banking events</summary>
    <dl>
      <div v-for="entry in bankingEvidence" :key="entry.on + entry.title">
        <dt><time :datetime="entry.on">{{ entry.on }}</time> · {{ entry.title }}</dt>
        <dd>{{ entry.detail }}</dd>
      </div>
    </dl>
  </details>
  <section v-if="technology" aria-label="Technology">
    <h3><TerritoryIcon name="technology" />Technology</h3>
    <p class="comparison-note">Opening benchmark 100</p>
    <table aria-label="Sector technology">
      <thead><tr><th scope="col">Sector</th><th scope="col">Industry</th><th scope="col">Services</th></tr></thead>
      <tbody>
        <tr v-for="[key, label] in ([['inUse', 'In use'], ['knowledge', 'Available'], ['frontier', 'World frontier']] as const)" :key="key">
          <th scope="row">{{ label }}</th>
          <td>{{ numbers.format(100 * technology[key].industry) }}</td>
          <td>{{ numbers.format(100 * technology[key].services) }}</td>
        </tr>
        <tr>
          <th scope="row">Share of frontier</th>
          <td v-for="sector in (['industry', 'services'] as const)" :key="sector">{{ percent.format(technology.inUse[sector] / technology.frontier[sector]) }}</td>
        </tr>
      </tbody>
    </table>
    <dl>
      <div v-if="!technology.research && technology.annualResearchShare > 0"><dt>Research funding / GDP last year</dt><dd>{{ percent.format(technology.annualResearchShare) }}</dd></div>
      <div v-if="technology.adoptionRate != null"><dt>Monthly adoption rate</dt><dd>{{ percent.format(technology.adoptionRate) }} · {{ technology.limitation }}</dd></div>
    </dl>
    <ResearchPanel v-if="technology.research" :funding="technology.research" />
  </section>
</template>

<style scoped>
.repair-history { max-height: 22rem; overflow: auto; }
.repair-history summary { cursor: pointer; padding: .5rem; font-variant-numeric: tabular-nums; }
</style>
