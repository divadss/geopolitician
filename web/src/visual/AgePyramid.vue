<script setup lang="ts">
import {computed,ref} from 'vue'
import {copy} from '../folio'
import {numberFormat} from '../format'
import ChartFrame from './ChartFrame.vue'
import shares from './age-2000.json'
const props=defineProps<{country:string;bands:number[]}>()
const rows=computed(()=>{
 const profile=(shares as Record<string,number[]>)[props.country]??shares.WLD
 return props.bands.map((count,i)=>{
   const n=Math.round(count)
   const female=Math.round(n*profile[Math.min(i,16)]!/10000)
   return {label:i===17?'85+':5*i+'–'+(5*i+4),female,male:n-female}
 }).reverse()
})
const peak=computed(()=>Math.max(1,...rows.value.flatMap(r=>[r.male,r.female])))
const current=ref('')
const fmt=numberFormat({maximumFractionDigits:0}).format
</script>
<template>
  <ChartFrame v-if="bands.length" v-slot="{table}" :title="copy('Population pyramid','Věková pyramida')">
    <div class="pyramid"><b>{{ copy('Men','Muži') }}</b><b>{{ copy('Age','Věk') }}</b><b>{{ copy('Women','Ženy') }}</b></div>
    <button v-for="r of rows" :key="r.label" type="button" class="pyramid" :aria-pressed="current===r.label" @click="current=current===r.label?'':r.label">
      <span><i v-if="!table" :style="{width:100*r.male/peak+'%'}" />{{ fmt(r.male) }}</span>
      <b>{{ r.label }}</b>
      <span><i v-if="!table" :style="{width:100*r.female/peak+'%'}" />{{ fmt(r.female) }}</span>
    </button>
    <small v-if="current" aria-live="polite">{{ current }} · {{ copy('Total','Celkem') }} {{ fmt(rows.filter(r=>r.label===current).reduce((s,r)=>s+r.male+r.female,0)) }}</small>
  </ChartFrame>
</template>
<style scoped>
:root .atlas-viz .pyramid{display:grid;grid-template-columns:1fr 50px 1fr;width:100%;text-align:center;min-height:27px;padding:1px 0;font-size:13px;align-items:center;line-height:1.35;overflow:hidden}
.pyramid span{position:relative;isolation:isolate;text-align:right;padding:1px 4px}
.pyramid span:last-child{text-align:left}
.pyramid i{position:absolute;inset:2px 0 2px auto;border-radius:1px;background:var(--blue-ink);opacity:.37;z-index:-1}
.pyramid span:last-child i{inset:2px auto 2px 0;background:var(--amber-ink)}
</style>
