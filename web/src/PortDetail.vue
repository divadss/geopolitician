<script setup lang="ts">
import { passageName } from './passage-name'
import { computed } from 'vue'
import { numberFormat, percentLabel, periodLabel } from './format'
import type { MaritimeMonth } from './api'
import { t } from './observer/locale'
import { formatMoney } from './money'
import { cargoNames, type FreightFilter } from './freight-summary'

const props = defineProps<{ id:string; month:MaritimeMonth; names:Map<string,string> }>()
const n = numberFormat({ maximumFractionDigits: 2 }).format
const cash = (v:number) => formatMoney(v,'USD',1)
const port = computed(()=>props.month.ports.find(p=>p.terminalId===props.id))
type Shipment = MaritimeMonth['shipments'][number]
const discharged = (s: Shipment) => s.arrivedUsd ?? s.valueUsd
const handled = (s: Shipment) => (s.from === props.id ? s.valueUsd : 0) + (s.to === props.id ? discharged(s) : 0)
const lines = computed(()=>props.month.shipments.filter(s=>(s.from===props.id || s.to===props.id)
    && (handled(s) > 0 || s.heldUsd || s.valueUsd || s.divertedUsd))
  .sort((a,b)=>handled(b)+b.heldUsd-handled(a)-a.heldUsd))
const total = computed(()=>lines.value.reduce((sum,s)=>sum+handled(s),0))
const held = computed(()=>lines.value.reduce((sum,s)=>sum+s.heldUsd,0))
const passages = computed(() => {
  const loads = new Map<string, number>()
  for (const shipment of lines.value) {
    if (shipment.slots <= 0) continue
    for (const id of shipment.via) loads.set(id, (loads.get(id) ?? 0) + shipment.slots)
  }
  return [...loads].sort((a, b) => b[1] - a[1])
})
const partners = computed(()=>{
  const owners = new Map(props.month.ports.map(p=>[p.terminalId,p.countryId]))
  const sums = new Map<string,number>()
  for (const route of lines.value) {
    const partner = owners.get(route.from===props.id ? route.to : route.from)
    const amount = handled(route)
    if (partner && amount>0) sums.set(partner,(sums.get(partner) ?? 0)+amount)
  }
  return [...sums].sort((a,b)=>b[1]-a[1]).slice(0,5)
})
const load = computed(()=>port.value?.capacity ? 100*port.value.handled/port.value.capacity : 0)
const cargo = (s: Shipment) => t(cargoNames[s.traffic as FreightFilter] ?? s.traffic)
</script>

<template>
  <section v-if="port" aria-label="Port activity" class="port">
    <div class="status">
      <strong>{{ periodLabel(month.month) }} · {{ port.countryId }}</strong>
      <span>{{ !port.capacity?'Closed':port.waiting>0?'Queue':load>=85?'Busy':'Open' }}</span>
    </div>
    <div class="meter"><i :style="{width:Math.min(100,load)+'%'}" /></div>
    <div class="figures">
      <div><small>Capacity used</small><b>{{ port.capacity ? percentLabel(load/100) : '—' }}</b></div>
      <div><small>Handled cargo</small><b>{{ cash(total) }}</b></div>
      <div><small>Waiting loads</small><b>{{ n(port.waiting) }}</b></div>
      <div><small>Waiting time</small><b>{{ n(port.waitDays) }} d</b></div>
      <div><small>Port jobs</small><b>{{ n(port.jobs) }}</b></div>
      <div><small>Handling receipts</small><b>{{ cash(port.receiptsUsd) }}</b></div>
    </div>
    <p>Handled / available loads · {{ n(port.handled) }} / {{ n(port.capacity) }}</p>
    <p v-if="held>0">Unshipped orders · {{ cash(held) }}</p>
    <p class="comparison-note">Monthly cargo volume. One load represents USD 10 million in cargo.</p>
    <div v-if="port.yard">
      <h4>Regional shipyards</h4>
      <p>{{ n(port.yard.jobs) }} · Jobs</p>
      <p>Output / capacity · {{ cash(port.yard.outputUsd) }} / {{ cash(port.yard.capacityUsd) }}</p>
    </div>
    <template v-if="partners.length">
      <h4>Leading partners by cargo value</h4>
      <div v-for="[code,value] in partners" :key="code" class="partner">
        <b>{{ code }}</b><div class="meter"><i :style="{width:100*value/total+'%'}" /></div>
        <span>{{ n(100*value/total) }}%</span>
      </div>
    </template>
    <details v-if="lines.length">
      <summary>Sea freight · {{ lines.length }}</summary>
      <article v-for="(row,i) in lines" :key="i">
        <b>{{ names.get(row.from) }} → {{ names.get(row.to) }}</b>
        <p>{{ cargo(row) }} · {{ cash(row.valueUsd || discharged(row) || row.divertedUsd || row.heldUsd) }}</p>
        <p v-if="row.arrivedUsd != null">
          {{ t('Dispatched') }} · {{ cash(row.valueUsd) }} · {{ t('Discharged') }} · {{ cash(discharged(row)) }}
        </p>
        <strong v-if="row.heldUsd">Unshipped</strong>
        <template v-else>
          <strong v-if="row.rerouted">Rerouted</strong>
          <p>{{ row.via.length ? row.via.map(t).join(' → ') : 'Regional route' }}</p>
          <small>{{ n(row.days) }} d · Passage fees · {{ cash(row.feesUsd) }}</small>
        </template>
      </article>
    </details>
    <details v-if="passages.length">
      <summary><span>Passages used by this port</span> · {{ passages.length }}</summary>
      <p class="comparison-note">Loads to and from this port. A shipment can use several passages.</p>
      <div v-for="[passage,loads] in passages" :key="passage" class="partner">
        <b>{{ passageName(passage) }}</b><span>{{ n(loads) }}</span>
      </div>
    </details>
    <p v-else class="comparison-note">No shipments used a recorded passage this month.</p>
    <details :key="id">
      <summary>Global passage traffic</summary>
      <p class="comparison-note">Loads used / available.</p>
      <article v-for="p in month.passages" :key="p.id">
        <b>{{ passageName(p.id) }} · {{ n(p.used) }} / {{ n(p.available) }}</b>
        <p v-if="p.restrictedShare">Capacity unavailable · {{ n(p.restrictedShare*100) }}%</p>
        <small>{{ n(p.waitDays) }} d · Passage fees · {{ cash(p.feesUsd) }}</small>
      </article>
    </details>
  </section>
</template>

<style scoped>
.port {margin:14px 0;padding:14px;background:var(--raised);border:1px solid var(--line);border-radius:12px;overflow-wrap:anywhere}
.port h4 {margin:16px 0 8px}
.status,.partner {display:flex;align-items:center;justify-content:space-between;gap:12px}
.status span,.port article strong {color:var(--gold)}
.meter {margin:10px 0;flex:1;background:var(--panel);height:6px;border-radius:4px;overflow:hidden}
.meter i {display:block;height:100%;background:var(--mint)}
.figures {display:grid;grid-template-columns:repeat(auto-fit,minmax(125px,1fr));gap:7px}
.figures div {background:var(--panel);padding:10px;border-radius:9px}
.figures small,.port article small {color:var(--muted)}
.figures b {display:block;margin-top:3px}
.port summary {font-weight:600;cursor:pointer;padding:9px 0}
.port details,.port article {border-top:1px solid var(--line);margin-top:7px}
.port article {padding-top:8px}
.port p {margin:6px 0}
</style>
