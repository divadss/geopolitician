<script setup lang="ts">
import {computed,inject,watch} from 'vue'
import {atlasContext} from './atlas-context'
import {followedWars,relevant} from './conflict-watch'
import InsetAtlas from './InsetAtlas.vue'
import {copy} from './folio'
import {t} from './observer/locale'
import {numberFormat} from './format'
import type {ConflictEpisode} from './api'
import Spark from './observer/AtlasSpark.vue'
const props=defineProps<{episode:ConflictEpisode;location:(id:string)=>string}>()
const geo=inject(atlasContext)
const e=computed(()=>props.episode)
const n=numberFormat({maximumFractionDigits:0}).format
const review=computed(()=>e.value.chronicle?.operation)
const bell=computed(()=>({id:e.value.id,branch:geo?.world.value?.branchId??'',title:e.value.name,
  start:e.value.start,end:e.value.end,regions:e.value.fronts.map(f=>f.regionId),
  countries:[...new Set([e.value.sideA,e.value.sideB,...e.value.chronicle?.participants??[],...e.value.participants??[]])]}))
const index=computed(()=>followedWars.value.findIndex(w=>w.id===bell.value.id&&w.branch===bell.value.branch))
watch(bell,b=>{if(index.value>=0 && !geo?.world.value?.historical)followedWars.value[index.value]=b},{immediate:true})
function toggle(){
  if(index.value>=0)followedWars.value.splice(index.value,1)
  else followedWars.value.push(bell.value)
}
const reports=computed(()=>geo?.world.value?.events.filter(r=>relevant(bell.value,r)).slice(0,5))
const routes=computed(()=>review.value?.paths?.map(p=>p.regions)??[])
const sides=computed(()=>[e.value.sideA,e.value.sideB].map((id,i)=>{
  const members=e.value.chronicle?.strategy?.members.filter(m=>m.side===id)??[]
  const data=review.value?.deployments?.filter(d=>d.country===id||members.some(m=>m.country===d.country))
  const terms=i?e.value.terms?.sideB:e.value.terms?.sideA
  const consent=i?e.value.chronicle?.consentB:e.value.chronicle?.consentA
  return {id,consent,front:data?.length?data.reduce((s,d)=>s+d.front,0):null,
    killed:members.length?members.reduce((s,m)=>s+m.killed,0):null,
    goal:members.find(m=>m.country===id)?.primary ?? (terms && {goal:terms.goal,progress:100*terms.fulfilment})}
}))
const events=computed(()=>[
  ...e.value.fronts.flatMap(f=>[
    ...(f.openedOn?[{on:f.openedOn,text:t('Battle in')+' '+props.location(f.regionId)}]:[]),
    ...(f.closedOn?[{on:f.closedOn,text:props.location(f.regionId)+' · '+t(f.outcome??f.status)}]:[])]),
  ...(review.value?.milestones??[]).map(m=>({on:m.on,text:t(m.kind)+(m.detail?' · '+props.location(m.detail):'')})),
].sort((a,b)=>a.on.localeCompare(b.on)))
</script>
<template>
  <div class="folio situation">
    <div class="line"><strong>{{ copy('Situation report','Situační přehled') }}</strong>
      <button v-if="!geo?.world.value?.historical" :aria-pressed="index>=0" @click="toggle">{{ index>=0?copy('★ Following','★ Sleduji'):copy('☆ Follow conflict','☆ Sledovat konflikt') }}</button>
    </div>
    <InsetAtlas wide :ids="bell.regions.length?bell.regions:[e.sideA,e.sideB]" :routes="routes" :label="e.name" />
    <small v-if="routes.length">{{ copy('Dashed lines connect reported supply stops','Čárkovaně jsou spojeny hlášené zásobovací uzly') }}</small>
    <div class="teams">
      <div v-for="(side,i) of sides" :key="i" class="side">
        <h4>{{ e.domestic?copy('Side','Strana')+' '+(i?'B':'A'):location(side.id) }}</h4>
        <template v-if="side.goal">
          {{ t(side.goal.goal) }} · {{ n(side.goal.progress) }} %
          <span class="bar"><i :style="{width:side.goal.progress+'%'}" /></span>
        </template>
        <template v-else-if="side.consent!=null">
          {{ copy('Consent to peace','Souhlas s mírem') }} · {{ n(side.consent) }} %
          <span class="bar"><i :style="{width:side.consent+'%'}" /></span>
        </template>
      </div>
    </div>
    <template v-for="k in (['front','killed'] as const)" :key="k">
      <div v-if="sides.some(s=>s[k]!=null)" class="forces">
        <div class="line"><b>{{ sides[0]?.[k]==null?'—':n(sides[0][k]) }}</b>
          <span>{{ k==='front'?copy('Reported at front','Hlášeno na frontě'):copy('Total killed','Padlí celkem') }}</span>
          <b>{{ sides[1]?.[k]==null?'—':n(sides[1][k]) }}</b></div>
        <div v-if="sides.every(s=>s[k]!=null)" class="ratio">
          <i v-for="(s,i) of sides" :key="i" :style="{flexGrow:s[k]??0}" />
        </div>
      </div>
    </template>
    <div v-if="review?.activity?.length" class="teams">
      <div>{{ copy('Peak deployment','Nejvyšší nasazení') }}<Spark :values="review.activity.map(a=>a.peakDeployed)" label="Deployed personnel" /></div>
      <div>{{ copy('Monthly deaths','Padlí po měsících') }}<Spark :values="review.activity.map(a=>a.killed)" label="Killed" /></div>
    </div>
    <details v-if="events.length">
      <summary>{{ copy('Battles and milestones','Bitvy a milníky') }} · {{ events.length }}</summary>
      <div class="milestones"><p v-for="(item,i) in events" :key="i">{{ item.on }} · {{ item.text }}</p></div>
    </details>
    <div v-if="index>=0&&reports?.length">
      <strong>{{ copy('Related news','Související zprávy') }}</strong>
      <p v-for="r of reports" :key="r.id">{{ r.date }} · {{ r.title }}</p>
    </div>
  </div>
</template>
<style scoped>
.teams{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:16px;margin-block:12px;font-size:var(--caption)}
.teams .side h4{margin:0 0 6px;border:0;padding:0}
.teams .side{padding-top:6px;border-top:3px solid #b96043}
.teams .side:nth-child(2){border-color:#52799a}
.teams .bar{margin-top:5px}
.teams .side:nth-child(2) i,.ratio i:last-child{background:#52799a}
.teams .side:first-child i,.ratio i:first-child{background:#b96043}
.teams .spark{width:100%;height:44px;color:var(--mint)}
.ratio{display:flex;height:7px;gap:2px}
.milestones{border-left:2px solid var(--gold);padding-left:12px;max-height:300px;overflow:auto}
</style>
