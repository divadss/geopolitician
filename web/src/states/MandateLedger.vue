<script setup lang="ts">
import {computed,ref} from 'vue'
import {dated,decimal,tx} from './catalog'
import {term} from './actions'
import {label} from './standing'
import type {Cabinet} from './model'
const props=defineProps<{cabinet:Cabinet}>()
const office=computed(()=>props.cabinet.office)
const people=computed(()=>props.cabinet.people)
const ledger=computed(()=>office.value.continuity?.log??[])
const key=ref('')
const items=computed(()=>ledger.value.filter(r=>!key.value||r.key===key.value).reverse())
const partners=computed(()=>people.value.parties?.filter(p=>people.value.coalition?.includes(p.id)||p.id===people.value.party)??[])
const seats=computed(()=>partners.value.reduce((sum,p)=>sum+p.seats,0))
function progress(start:number,current:number,end:number){
  return Math.max(0,Math.min(100,end===start?(current===end?100:0):100*(current-start)/(end-start)))
}
</script>
<template>
  <details v-if="office.goals.length || partners.length || people.ministries?.length">
    <summary>{{ tx('Programme and coalition','Program a koalice') }}</summary>
    <div v-if="people.seats && partners.length" class="chart-block">
      <b>{{ tx('Government parties','Vládní strany') }} · {{ seats }} / {{ people.seats }}</b>
      <span class="axis"><i :style="{width:Math.min(100,seats*100/people.seats)+'%'}" /></span>
      <span v-for="p in partners" :key="p.id">{{ p.name }} · {{ p.seats }} </span>
    </div>
    <div v-for="m of people.ministries" :key="m.office" class="panel-line">
      <span>{{ term(m.office) }}</span>
      <b>{{ m.occupied ? people.parties?.find(p=>p.id===m.party)?.name??tx('Independent','Nezávislí') : '—' }}</b>
    </div>
    <div v-for="g of office.goals" :key="g.metric+g.started" class="chart-block">
      <b>{{ label(g.metric) }} · {{ label(g.status) }}</b>
      <p>{{ term(g.office) }} · {{ dated(g.deadline) }}</p>
      <template v-if="!g.unavailable">
        <span>{{ decimal(g.opening) }} → <b>{{ decimal(g.current) }}</b> / {{ decimal(g.target) }}</span>
        <span class="axis"><i :style="{width:progress(g.opening,g.current,g.target)+'%'}" /></span>
      </template>
    </div>
  </details>
  <details v-if="ledger.length">
    <summary>{{ tx('Instruction history','Historie pokynů') }} · {{ ledger.length }}</summary>
    <select v-model="key" :aria-label="tx('Order','Pokyn')">
      <option value="">{{ tx('All orders','Všechny pokyny') }}</option>
      <option v-for="k in new Set(ledger.map(e=>e.key))" :key="k" :value="k">{{ label(k) }}</option>
    </select>
    <div v-for="(e,i) of items" :key="i" class="panel-line">
      <span>{{ dated(e.on) }} · {{ label(e.key) }}</span>
      <b>{{ label(e.result) }} · {{ label(e.reason) }}</b>
      <small v-if="e.metric&&e.observed!=null">{{ label(e.metric) }} · {{ decimal(e.observed) }}</small>
    </div>
  </details>
</template>
