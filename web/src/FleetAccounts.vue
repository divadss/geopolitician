<script setup lang="ts">
import type { MilitaryService, NavyLedger, NavalPosition } from './api'
import { formatMoney } from './money'
import { prefs } from './observer/preferences'
const props = defineProps<{ service: MilitaryService; ledger: NavyLedger; positions?: NavalPosition[]; currency: string; rate: number }>()
const cost = (v: number | null) => v == null ? '—' : formatMoney(v, props.currency, props.rate)
const n = (v: number) => v.toLocaleString(prefs.language, { maximumFractionDigits: 1 })
</script>
<template>
  <section class="books" aria-label="Fleet accounts">
    <h4>Monthly naval budget</h4>
    <dl>
      <div><dt>Approved</dt><dd>{{ cost(service.approved) }}</dd></div>
      <div><dt>Total spent</dt><dd>{{ cost(service.spent) }}</dd></div>
      <div><dt>Payroll</dt><dd>{{ cost(service.payroll) }}</dd></div>
      <div><dt>Operations</dt><dd>{{ cost(service.operations) }}</dd></div>
      <div><dt>Of which age premium</dt><dd>{{ cost(ledger.ageCost) }}</dd></div>
      <div><dt>Investment</dt><dd>{{ cost(service.investment) }}</dd></div>
      <div><dt>Of which domestic yard orders</dt><dd>{{ cost(ledger.localOrders) }}</dd></div>
    </dl>
    <template v-if="positions?.length">
      <h4>Naval personnel by location</h4>
      <div class="scroll">
        <table>
          <thead><tr><th>Home base</th><th>Current location</th><th>Personnel</th></tr></thead>
          <tbody>
            <tr v-for="(row, index) in positions" :key="index">
              <th>{{ row.home }}</th>
              <td>{{ row.location }}<small v-if="row.shoreOnly"> · Shore service</small></td>
              <td>{{ n(row.personnel) }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </template>
    <h4>Fleet register · {{ ledger.fleets.length }}</h4>
    <p class="comparison-note">Modelled divisions and mean age. Personnel and expenditure are already in national totals.</p>
    <details v-for="(f,i) in ledger.fleets" :key="f.id">
      <summary>Fleet {{ i+1 }} · {{ f.home }} · {{ n(f.personnel) }} · {{ n(f.ageYears) }} yr</summary>
      <p>{{ f.id }} · Since {{ f.since }}</p>
      <p v-if="!f.history.length">No monthly close yet.</p>
      <div v-else class="scroll">
        <table>
          <thead><tr><th>Month</th><th>Location</th><th>Personnel</th><th>Age</th><th>Spending</th></tr></thead>
          <tbody><tr v-for="h in [...f.history].reverse()" :key="h.month">
            <th>{{ h.month.slice(0,7) }}</th><td>{{ h.location }}</td><td>{{ n(h.personnel) }}</td>
            <td>{{ n(h.ageYears) }}</td><td>{{ cost(h.spending) }}</td>
          </tr></tbody>
        </table>
      </div>
    </details>
    <details v-if="ledger.yards.length">
      <summary>Shipyards · {{ ledger.yards.length }}</summary>
      <p class="comparison-note">Estimated share of existing regional industry. Output and capacity in monthly USD.</p>
      <dl v-for="y in ledger.yards" :key="y.regionId">
        <div><dt>{{ y.regionId }} · Jobs</dt><dd>{{ n(y.jobs) }}</dd></div>
        <div><dt>Output / capacity</dt><dd>{{ formatMoney(y.outputUsd,'USD',1) }} / {{ formatMoney(y.capacityUsd,'USD',1) }}</dd></div>
      </dl>
    </details>
  </section>
</template>
<style scoped>
.books {margin-block:12px;min-width:0}
.books details {background:var(--raised);border:1px solid var(--line);border-radius:8px;padding:10px;margin-bottom:5px}
.books summary {cursor:pointer;font-weight:600;overflow-wrap:anywhere}
.books h4 {margin:14px 0 6px;color:var(--mint)}
.books dd {overflow-wrap:anywhere}
.scroll {max-width:100%;overflow:auto}
.scroll table {min-width:400px}
</style>
