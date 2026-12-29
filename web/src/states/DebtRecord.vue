<script setup lang="ts">
import { computed } from 'vue'
import { dated, decimal, place } from './catalog'
import type { DebtHandover } from './model'

const props = defineProps<{ ledger: DebtHandover; code: string; original: string; parent: string }>()
const names: Record<string, string> = {
  official: 'Government loans', agencies: 'Public lenders', fund: 'Fund facility',
  external: 'External bondholders', domestic: 'Domestic bondholders',
}
const causes: Record<string, string> = {
  conflict: 'Outstanding conflict', arrears: 'Payment arrears', burden: 'Debt burden',
  recognition: 'Recognition or payment access', ratification: 'Creditor approval withheld',
}
const sum = computed(() => props.ledger.claims.reduce((n, c) => n + c.balance, 0))
</script>

<template>
  <div data-testid="debt-handover">
    <h4>{{ 'Inherited debt' }} · {{ 'million' }} {{ code }}
      <template v-if="ledger.settled"> · {{ dated(ledger.settled) }}</template>
    </h4>
    <dl class="state-facts">
      <div><dt>Outstanding principal</dt><dd>{{ decimal(sum) }}</dd></div>
      <div><dt>{{ 'Payable to predecessor' }} · {{ place(parent) }}</dt><dd>{{ decimal(ledger.intergovernmental) }}</dd></div>
      <div v-if="ledger.advances > .000001"><dt>Of which advanced interest</dt><dd class="state-negative">{{ decimal(ledger.advances) }}</dd></div>
      <div v-if="ledger.overdue > .000001"><dt>Unpaid interest</dt><dd class="state-negative">{{ decimal(ledger.overdue) }}</dd></div>
    </dl>
    <small>Until the lender agrees, the former treasury pays on behalf of the successor. This principal is already included in public debt.</small>
    <table>
      <thead><tr><th>Creditor</th><th>Transfer of liability</th><th>Principal</th></tr></thead>
      <tbody>
        <tr v-for="line in ledger.claims" :key="line.creditor ?? line.group">
          <th scope="row">
            {{ line.creditor ? place(line.creditor) : names[line.group] }}
            <small>{{ 'At separation' }} · {{ decimal(line.original) }} {{ 'million' }} {{ original }}</small>
          </th>
          <td>
            {{ line.balance <= .000001 ? 'Settled' : line.consent == null ? 'Awaiting consent' : line.consent ? 'Accepted' : 'Refused' }}
            <small v-if="line.reviewed">{{ dated(line.reviewed) }}</small>
            <small v-if="line.reason && line.balance > .000001">{{ causes[line.reason] }}</small>
          </td>
          <td>
            <details>
              <summary>{{ decimal(line.balance) }}</summary>
              <small>{{ 'Principal repaid' }} · {{ decimal(line.principalPaid) }}</small>
              <small>{{ 'Interest paid' }} · {{ decimal(line.interestPaid) }}</small>
              <small v-if="line.writtenOff">{{ 'Debt relief' }} · {{ decimal(line.writtenOff) }}</small>
              <small v-if="line.revaluation">{{ 'Revaluation' }} · {{ decimal(line.revaluation) }}</small>
              <small v-if="line.viaPredecessor">{{ 'Paid through former treasury' }} · {{ decimal(line.viaPredecessor) }}</small>
            </details>
          </td>
        </tr>
      </tbody>
    </table>
  </div>
</template>
