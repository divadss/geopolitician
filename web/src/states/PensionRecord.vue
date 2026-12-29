<script setup lang="ts">
import { amount, dated, decimal } from './catalog'
import type { PensionDivision, PensionSettlement } from './model'
defineProps<{ division: PensionDivision; payments?: PensionSettlement | null; currency: string }>()
const ages: Record<string, string> = { early: 'Under 65', regular: '65–74', older: '75+' }
</script>

<template>
  <div data-testid="pension-report">
    <h4>{{ 'Pension rights at separation' }} · {{ 'million' }} {{ currency }}</h4>
    <dl class="state-facts">
      <div><dt>Successor</dt><dd>{{ amount(division.recipients) }} · {{ decimal(division.monthly) }}</dd></div>
      <div><dt>Predecessor</dt><dd>{{ amount(division.retained) }} · {{ decimal(division.retainedMonthly) }}</dd></div>
    </dl>
    <small>Recipients and monthly awards. The month already paid stays with the former treasury.</small>
    <details>
      <summary>Recipients by age and years insured</summary>
      <table>
        <thead><tr><th>Age</th><th>&lt; 15</th><th>15–29</th><th>30+</th><th>Monthly</th></tr></thead>
        <tbody>
          <tr v-for="group in division.cohorts" :key="group.band">
            <th scope="row">{{ ages[group.band] }}</th>
            <td>{{ amount(group.shortService) }}</td><td>{{ amount(group.standard) }}</td>
            <td>{{ amount(group.longService) }}</td><td>{{ decimal(group.monthly) }}</td>
          </tr>
        </tbody>
      </table>
    </details>
    <template v-if="payments">
      <h4>{{ 'Pension settlement' }} · {{ 'million' }} {{ currency }} · {{ dated(payments.through) }}</h4>
      <small>The treasury pays residents. Both governments offset rights earned across the new border.</small>
      <dl class="state-facts">
        <div><dt>Rights earned abroad</dt><dd>{{ decimal(payments.foreignRights) }}</dd></div>
        <div><dt>Rights owed abroad</dt><dd>{{ decimal(payments.domesticRights) }}</dd></div>
        <div><dt>{{ payments.transfer < 0 ? 'Remitted' : 'Received' }}</dt><dd>{{ decimal(Math.abs(payments.transfer)) }}</dd></div>
        <div v-if="Math.abs(payments.balance) > .000001">
          <dt>{{ payments.balance > 0 ? 'Receivable' : 'Outstanding payment' }}</dt>
          <dd class="state-negative">{{ decimal(Math.abs(payments.balance)) }}</dd>
        </div>
      </dl>
    </template>
  </div>
</template>
