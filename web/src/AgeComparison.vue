<script setup lang="ts">
import AgePyramid from './visual/AgePyramid.vue'
import {computed,ref,watch} from 'vue'
import {type Country,request,type World} from './api'
import {copy} from './folio'
import {numberFormat} from './format'
const props=defineProps<{country:Country;dates:string[];snapshot:string}>()
const then=ref('')
const past=ref<number[]>()
const error=ref(false)
const count=numberFormat({maximumFractionDigits:0})
watch([then,()=>props.country.id,()=>props.snapshot],async([day,id],_,cleanup)=>{
  past.value=undefined
  if(then.value && props.snapshot && then.value >= props.snapshot)then.value=''
  error.value=false
  if(!day||props.snapshot && day>=props.snapshot)return
  const ctl=new AbortController()
  cleanup(()=>ctl.abort())
  try{
    const view=await request<World>('/world-2000?'+new URLSearchParams({territory:id,date:day,panel:'politics',layers:'0'}),{signal:ctl.signal})
    if(!ctl.signal.aborted){
      past.value=view.countries.find(c=>c.id===id)?.ageBands
      error.value=!past.value?.length
    }
  }catch{if(!ctl.signal.aborted)error.value=true}
})
const play=ref(false)
const datesList=computed(()=>props.dates.filter(d=>!props.snapshot||d<props.snapshot).sort())
watch([play,past,error],(_,__,cleanup)=>{
  if(!play.value)return
  const list=datesList.value
  if(!list.length||error.value){play.value=false;return}
  if(!then.value){then.value=list[0]!;return}
  if(!past.value)return
  const timer=setTimeout(()=>{
    const next=list.find(d=>d>then.value)
    if(next)then.value=next
    else play.value=false
  },1200)
  cleanup(()=>clearTimeout(timer))
})
const bands=computed(()=>{
  const values=props.country.ageBands??[]
  const max=Math.max(1,...values,...(past.value??[]))
  return values.map((n,i)=>({label:i===17?'85+':5*i+'–'+(5*i+4),width:100*n/max,n,prior:past.value?.[i],other:100*(past.value?.[i]??0)/max})).reverse()
})
</script>
<template>
  <AgePyramid v-if="country.ageBands" :country="country.id" :bands="country.ageBands" />
  <button v-if="datesList.length>1" :aria-pressed="play" @click="if(!play&&then===datesList.at(-1))then='';play=!play">{{ play?copy('Stop','Zastavit'):copy('Play archive','Přehrát archiv') }}</button>
  <select v-if="dates.length" v-model="then" :aria-label="copy('Age structure comparison','Porovnání věkové struktury')">
    <option value="">{{ copy('Compare with a saved date','Porovnat s uloženým datem') }}</option>
    <option v-for="d in dates.filter(d=>!snapshot||d<snapshot)" :key="d" :value="d">{{ d }}</option>
  </select>
  <p v-if="error">{{ copy('No age data for this date','Věková struktura pro toto datum není k dispozici') }}</p>
  <div class="age"><span>{{ copy('Age','Věk') }}</span><b v-if="past">{{ then }}</b><b>{{ snapshot || copy('Current','Nyní') }}</b></div>
  <div v-for="row in bands" :key="row.label" class="age">
    <span>{{ row.label }}</span>
    <span v-if="past" class="earlier"><i :style="{width:row.other+'%'}" />{{ row.prior==null?'':count.format(row.prior) }}</span>
    <span><i :style="{width:row.width+'%'}" />{{ count.format(row.n) }}</span>
  </div>
</template>
<style scoped>
.age{display:grid;grid-template-columns:52px 1fr 1fr;gap:4px;font-size:var(--caption);padding:2px}
.age span{position:relative;isolation:isolate}
.age > :last-child{grid-column:auto / -1}
.age > :nth-child(2):last-child{grid-column:2 / -1}
.age .earlier,.age b:not(:last-child){text-align:end}
.age i{position:absolute;background:#529a94;inset:1px auto 1px 0;opacity:.34;z-index:-1}
.age .earlier i{right:0;left:auto;background:var(--gold)}
</style>
