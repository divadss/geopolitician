<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { dateFormat, durationLabel, numberFormat } from './format'
import { copy } from './folio'
import LedgerTable from './LedgerTable.vue'
import { t } from './observer/locale'
import { localPlace, localTerritory } from './observer/place-names'
import { fold } from './observer/preferences'
import RoutePages, { routePageSize } from './RoutePages.vue'
import type { MilitaryService, NavyLedger, NavalPosition } from './api'
import { formatMoney } from './money'
const props = defineProps<{ service: MilitaryService; ledger: NavyLedger; positions?: NavalPosition[]; currency: string; rate: number }>()
const cost = (v: number | null) => v == null ? '—' : formatMoney(v, props.currency, props.rate)
const n = numberFormat({ maximumFractionDigits: 1 }).format
const dates = dateFormat({day:'numeric', month:'short', year:'numeric', timeZone:'UTC'})
const since = (value:string) => dates.format(new Date(value+'T00:00:00Z'))
const query=ref('')
const page=ref(1)
const expanded=ref(new Set<string>())
const fleetList=computed(()=>props.ledger.fleets.map((fleet,index)=>{
  const home=localTerritory(fleet.home)
  const name=t('Fleet')+' '+(index+1)
  return {fleet,name,home,key:fold([name,home,fleet.home,fleet.id].join(' '))}
}))
const rows=computed(()=>{
  const words=fold(query.value).split(/\s+/).filter(Boolean)
  return fleetList.value.filter(row=>words.every(word=>row.key.includes(word)))
})
watch(query,()=>page.value=1)
function toggle(id:string,event:Event) {
  if ((event.target as HTMLDetailsElement).open) expanded.value.add(id)
  else expanded.value.delete(id)
}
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
      <table class="naval-locations" aria-label="Naval personnel by location">
        <thead><tr><th scope="col">Home base</th><th scope="col">Current location</th><th scope="col">Personnel</th></tr></thead>
        <tbody>
          <tr v-for="(row, index) in positions" :key="index">
            <th scope="row">{{ localPlace(row.home) }}</th>
            <td>{{ localPlace(row.location) }}<small v-if="row.shoreOnly">Shore service</small></td>
            <td>{{ n(row.personnel) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
    <h4>{{ copy('Fleet register','Registr flotil') }}</h4>
    <p class="comparison-note">Personnel and expenditure are included in national totals.</p>
    <div v-if="ledger.fleets.length" class="route-reader fleet-register">
      <div v-if="ledger.fleets.length>routePageSize || query" class="route-filters">
        <input v-model="query" type="search" :aria-label="copy('Search fleets','Hledat flotilu')" :placeholder="copy('Home base, fleet number or ID','Základna, číslo nebo označení flotily')">
      </div>
      <RoutePages v-slot="{start,end}" v-model="page" kind="fleets" :count="rows.length" :total="ledger.fleets.length" :active="!!query" @reset="query=''">
        <p v-if="!rows.length">{{ copy('No matching fleets.','Žádná odpovídající flotila.') }}</p>
        <details v-for="{fleet:f,home,name} in rows.slice(start,end)" :key="f.id" :open="expanded.has(f.id)" @toggle="toggle(f.id,$event)">
          <summary>
            {{ name }} · {{ home }}
            <span class="fleet-key">
              <span>{{ t('Personnel') }} <b>{{ n(f.personnel) }}</b></span>
              <span>{{ copy('Age','Stáří') }} <b>{{ durationLabel(Math.round(f.ageYears*10)/10,'year') }}</b></span>
            </span>
          </summary>
          <template v-if="expanded.has(f.id)">
            <p class="fleet-id">{{ f.id }} · {{ copy('Since','Od') }} {{ since(f.since) }}</p>
            <p v-if="!f.history.length">No monthly close yet.</p>
            <LedgerTable v-else :label="t('Fleet history')+' · '+name">
              <thead><tr><th>Month</th><th>Location</th><th>Personnel</th><th>{{ copy('Age (yr)','Stáří (let)') }}</th><th>Spending</th></tr></thead>
              <tbody><tr v-for="h in [...f.history].reverse()" :key="h.month">
                <th scope="row">{{ h.month.slice(0,7) }}</th><td>{{ localTerritory(h.location) }}</td><td>{{ n(h.personnel) }}</td>
                <td>{{ n(h.ageYears) }}</td><td>{{ cost(h.spending) }}</td>
              </tr></tbody>
            </LedgerTable>
          </template>
        </details>
      </RoutePages>
    </div>
    <details v-if="ledger.yards.length">
      <summary>Shipyards · {{ ledger.yards.length }}</summary>
      <p class="comparison-note">Share of regional industry. Monthly output and capacity in USD.</p>
      <dl v-for="y in ledger.yards" :key="y.regionId">
        <div><dt>{{ localTerritory(y.regionId) }} · {{ t('Jobs') }}</dt><dd>{{ n(y.jobs) }}</dd></div>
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
.books .naval-locations {width:100%;min-width:0;table-layout:fixed}
.naval-locations :is(th,td) {text-align:left;overflow-wrap:anywhere;vertical-align:top}
.naval-locations :is(th,td):last-child {width:28%;text-align:right;font-variant-numeric:tabular-nums}
.naval-locations small {display:block}
.fleet-register {margin-block:8px}
.fleet-key {display:flex;flex-wrap:wrap;justify-content:space-between;align-items:baseline;gap:3px 12px;color:var(--muted);font-weight:400;font-size:.94em}
.fleet-key b {color:var(--text);font-variant-numeric:tabular-nums}
.fleet-id {overflow-wrap:anywhere;color:var(--muted)}
@container (max-width:450px) {
  .naval-locations :is(th,td) {padding:6px 3px}
}
</style>
