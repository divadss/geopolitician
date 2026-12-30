<script setup lang="ts">
import {computed,inject,ref,onUnmounted} from 'vue'
import {rankingKey} from './atlas'
import {continents} from './geography'
import {copy,localList} from '../folio'
import {indicators,formatValue,type RankedCountry,type Indicator} from '../rankings'
import {displayCountry} from './preferences'
import {t} from './locale'
import {localRegion} from './place-names'
import type {Country} from '../api'

const props=defineProps<{country:Country;row:RankedCountry}>()
const {data,compareOpen,failed,refresh}=inject(rankingKey)!
onUnmounted(()=>compareOpen.value=false)
const compare=ref('world')
const pinned=localList<Indicator>('indicators')
const keys=computed(()=>[...new Set<Indicator>([...pinned.value.filter(k=>Object.hasOwn(indicators,k)),'population','perCapita','growth','inflation','debtRatio','employment','satisfaction','support','energy','foodShortfall','warCount'])])
const continent=computed(()=>Object.entries(continents).find(([,ids])=>ids.split(' ').includes(props.country.id)))
const options=computed(()=>data.value?.rows.filter(r=>r.id!==props.country.id).sort((a,b)=>displayCountry(a).localeCompare(displayCountry(b))))
const other=computed(()=>{
  const rows=data.value?.rows??[]
  if(!['world','area'].includes(compare.value))return rows.find(r=>r.id===compare.value)
  const ids=new Set(continent.value?.[1].split(' '))
  const sample=rows.filter(r=>!r.members?.length&&(compare.value==='world'||ids.has(r.id)))
  const out:Partial<RankedCountry>={}
  for(const k of keys.value){
    const values=sample.map(r=>r[k]).filter((n):n is number=>n!=null)
    if(values.length)out[k]=values.reduce((sum,n)=>sum+n,0)/values.length
  }
  return out
})
const spread=computed(()=> (['gdpPerCapita','employment','satisfaction','population'] as const).flatMap(k=>{
  const list=props.country.regions.filter(r=>Number.isFinite(r[k])).sort((a,b)=>a[k]-b[k])
  const low=list[0],high=list.at(-1)
  if(!low||!high||low[k]===high[k])return []
  const label:Indicator=k==='gdpPerCapita'?'perCapita':k
  return [{label,low,high,key:k}]
}))
function toggle(k:Indicator){pinned.value=pinned.value.includes(k)?pinned.value.filter(v=>v!==k):[...pinned.value,k]}
</script>
<template>
  <div class="folio compare-folio">
    <div v-for="k in pinned.filter(i=>Object.hasOwn(indicators,i))" :key="k" class="line"><button @click="toggle(k)">★ {{ t(indicators[k][0]) }}</button><b>{{ formatValue(row,k) }}</b></div>
    <details @toggle.self="compareOpen=($event.target as HTMLDetailsElement).open">
      <summary>{{ copy('Compare countries and regions · pin indicators','Porovnat státy a regiony · připnout ukazatele') }}</summary>
      <template v-if="compareOpen">
        <select v-model="compare" :aria-label="t('Comparison country')">
          <option value="world">{{ copy('World average','Světový průměr') }}</option>
          <option v-if="continent" value="area">{{ t(continent[0]) }} · {{ copy('average','průměr') }}</option>
          <option v-for="r of options" :key="r.id" :value="r.id">{{ displayCountry(r) }}</option>
        </select>
        <select :aria-label="copy('Pin indicator','Připnout ukazatel')" value="" @change="toggle(($event.target as HTMLSelectElement).value as Indicator);($event.target as HTMLSelectElement).value=''">
          <option disabled value="">★ {{ copy('Pin indicator','Připnout ukazatel') }}</option>
          <option v-for="(label,k) in indicators" :key="k" :value="k">{{ pinned.includes(k)?'★ ':'' }}{{ t(label[0]) }}</option>
        </select>
        <button v-if="failed" @click="refresh()">Retry</button>
        <p v-else-if="!data" role="status">{{ copy('Loading…','Načítání…') }}</p>
        <table v-else-if="other">
          <thead><tr><th>{{ copy('Indicator','Ukazatel') }}</th><th>{{ displayCountry(country) }}</th><th>{{ other.id?displayCountry(other as RankedCountry):copy('Mean per country','Průměr na stát') }}</th></tr></thead>
          <tbody><tr v-for="k in keys" :key="k"><th><button :aria-pressed="pinned.includes(k)" @click="toggle(k)">{{ pinned.includes(k)?'★':'☆' }} {{ t(indicators[k][0]) }}</button></th><td>{{ formatValue(row,k) }}</td><td>{{ formatValue(other,k) }}</td></tr></tbody>
        </table>
        <template v-if="spread.length">
          <h4>{{ copy('Regional range · lowest to highest','Rozdíly regionů · od minima po maximum') }}</h4>
          <div v-for="r in spread" :key="r.key" class="line">
            <b>{{ t(indicators[r.label][0]) }}</b>
            <span v-for="area of [r.low,r.high]" :key="area.id">{{ localRegion(area) }} · {{ formatValue({[r.label]:area[r.key]},r.label) }}</span>
          </div>
        </template>
      </template>
    </details>
  </div>
</template>
<style scoped>
select{margin:8px 4px 0 0;width:47%}
table{width:100%;table-layout:fixed;margin:12px 0;font-size:var(--caption);overflow-wrap:anywhere}
th,td{text-align:end;padding:5px;border-bottom:1px solid var(--ruling)}
th:first-child{width:38%;text-align:start}
th button{text-align:start;padding:2px;background:none;border:0}
</style>
