<script setup lang="ts">
import {ref,computed} from 'vue'
import {copy} from '../folio'
import type {PoliticalReport} from '../api'
import ChartFrame from './ChartFrame.vue'
const props=defineProps<{life:PoliticalReport;color:(id:string)=>string}>()
const emit=defineEmits<{select:[id:string]}>()
const selected=ref('')
const parties=computed(()=>props.life.parties.filter(p=>Number.isFinite(p.program.market)&&Number.isFinite(p.program.progress))
 .map(p=>({...p,x:20+2.8*p.program.market!,y:190-1.6*p.program.progress!})))
const current=computed(()=>parties.value.find(p=>p.id===selected.value)??parties.value[0])
const ties=computed(()=>parties.value.map(p=>{
 const a=current.value!
 const tie=props.life.partiesDetail?.relations.find(r=>r.a===a.id&&r.b===p.id||r.b===a.id&&r.a===p.id)
 const keys=Object.keys(a.program).filter(k=>Number.isFinite(p.program[k]))
 return {...p,trust:tie?.trust,gap:Math.round(keys.reduce((n,k)=>n+Math.abs(a.program[k]!-p.program[k]!),0)/keys.length)}
}))
</script>
<template>
  <details v-if="current">
    <summary>{{ copy('Party landscape','Politická mapa stran') }}</summary>
    <ChartFrame v-slot="{table}" :title="copy('Programme distance and trust','Programová vzdálenost a důvěra')">
      <svg v-if="!table" viewBox="0 0 320 223" width="100%" role="img" :aria-label="current.name">
        <path stroke="var(--line)" d="M12 110H308M160 18V200" />
        <g fill="currentColor" font-size="11">
          <text x="160" y="12" text-anchor="middle">{{ copy('Progressive','Progresivní') }}</text>
          <text x="160" y="218" text-anchor="middle">{{ copy('Conservative','Konzervativní') }}</text>
          <text x="7" y="105">{{ copy('State','Stát') }}</text><text x="313" y="105" text-anchor="end">{{ copy('Market','Trh') }}</text>
        </g>
        <line v-for="p in ties.filter(a=>a.trust!=null)" :key="p.id" :x1="current.x" :y1="current.y" :x2="p.x" :y2="p.y" :stroke="color(p.id)" :stroke-width=".5+p.trust!/35" :stroke-dasharray="p.trust!<50?'4 3':undefined" />
        <circle v-for="p in ties" :key="p.id" :cx="p.x" :cy="p.y" :r="p.id===current.id?8:5" :fill="color(p.id)" stroke="var(--panel)" style="cursor:pointer" @click="selected=p.id;emit('select',p.id)"><title>{{ p.name }}</title></circle>
      </svg>
      <small>{{ current.name }} · {{ copy('Mean programme gap / trust (0–100)','Průměrný rozdíl programů / důvěra (0–100)') }}</small>
      <button v-for="p in ties" :key="p.id" type="button" class="peer" :aria-pressed="current.id===p.id" @click="selected=p.id;emit('select',p.id)">
        <span><i class="viz-key" :style="{background:color(p.id)}" />{{ p.name }}</span><b v-if="p.id!==current.id">{{ p.gap }} / {{ p.trust==null?'—':Math.round(p.trust) }}</b>
      </button>
    </ChartFrame>
  </details>
</template>
<style scoped>
.peer{display:flex;width:100%;justify-content:space-between;text-align:left;gap:8px}.peer b{white-space:nowrap}
</style>
