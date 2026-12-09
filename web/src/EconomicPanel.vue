<script setup lang="ts">
import { computed } from 'vue'
import type { BudgetAccounts, MonthlyAccounts } from './api'

const props = defineProps<{
  currency: string
  accounts: MonthlyAccounts | null
  budget: BudgetAccounts | null
  regional: boolean
  nationalOutput: number
}>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const months = new Intl.DateTimeFormat('en-GB', { year: 'numeric', month: 'long', timeZone: 'UTC' })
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
    <div><dt>Monthly GDP</dt><dd>{{ numbers.format(nationalOutput) }}m {{ currency }}</dd></div>
  </dl>
  <section v-if="accounts && regional" aria-label="Regional economic accounts">
    <h3>{{ months.format(new Date(accounts.month + 'T00:00:00Z')) }} economic accounts</h3>
    <p class="comparison-note">Monthly flows in millions of {{ currency }}.</p>
    <table aria-label="Sector accounts">
      <thead><tr><th scope="col">Sector</th><th scope="col">Jobs</th><th scope="col">Hours used</th><th scope="col">Value added</th></tr></thead>
      <tbody>
        <tr v-for="sector in sectors" :key="sector.name">
          <th scope="row">{{ sector.name }}</th>
          <td>{{ numbers.format(Math.round(sector.jobs)) }}</td>
          <td>{{ sector.availableHours ? numbers.format(sector.workedHours * 100 / sector.availableHours) + '%' : '—' }}</td>
          <td>{{ numbers.format(sector.valueAdded) }}</td>
        </tr>
      </tbody>
    </table>
    <dl>
      <div><dt>Production GDP</dt><dd>{{ numbers.format(accounts.production.gdp) }}</dd></div>
      <div><dt>Expenditure GDP</dt><dd>{{ numbers.format(accounts.expenditure.gdp) }}</dd></div>
      <div><dt>Statistical discrepancy</dt><dd>{{ numbers.format(Math.abs(accounts.statisticalDiscrepancy) < 0.005 ? 0 : accounts.statisticalDiscrepancy) }}</dd></div>
      <div><dt>Real GDP</dt><dd>{{ numbers.format(accounts.realGdp) }}</dd></div>
      <div><dt>GDP deflator</dt><dd>{{ numbers.format(accounts.gdpDeflator) }}</dd></div>
    </dl>
    <details>
      <summary>Expenditure and closing balances</summary>
      <dl>
        <div v-for="[label, value] in expenditure" :key="label"><dt>{{ label }}</dt><dd>{{ numbers.format(value) }}</dd></div>
        <div><dt>Household savings</dt><dd>{{ numbers.format(accounts.householdSavings) }}</dd></div>
        <div><dt>Productive capital</dt><dd>{{ numbers.format(accounts.productiveCapital) }}</dd></div>
      </dl>
    </details>
  </section>
  <section v-else-if="budget && !regional" aria-label="National budget accounts">
    <h3>Monthly budget accounts</h3>
    <p class="comparison-note">Monthly flows and closing cash in millions of {{ currency }}.</p>
    <dl>
      <div v-for="[label, value] in fiscal" :key="label"><dt>{{ label }}</dt><dd>{{ numbers.format(value) }}</dd></div>
    </dl>
  </section>
  <p v-else class="comparison-note">Detailed accounts become available after the first month.</p>
</template>
