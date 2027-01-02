<script setup lang="ts">
import {computed,inject,watch,ref} from 'vue'
import {atlasContext} from './atlas-context'
import {followedWars,relevant,isolatedWar} from './conflict-watch'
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
const fronts=computed(()=>new Set(e.value.fronts.map(f=>f.id)))
const isolated=computed(()=>isolatedWar.value?.id===e.value.id)
function isolate(){
  isolatedWar.value=isolated.value?undefined:{id:e.value.id,title:e.value.name,branch:bell.value.branch,fronts:fronts.value}
}
watch(fronts,ids=>{if(isolated.value&&isolatedWar.value)isolatedWar.value={...isolatedWar.value,fronts:ids}})
const theatres=computed(()=>{
  const map=new Map<string,typeof e.value.fronts>()
  for(const f of e.value.fronts){
    const group=map.get(f.regionId)??[]
    group.push(f)
    map.set(f.regionId,group)
  }
  return Array.from(map,([region,group])=>({region,group}))
})
const allLines=computed(()=>new Map(geo?.world.value?.battleMarkers.flatMap(r=>r.battles.map(b=>[b.id,b.line] as const))))
const blockades=computed(()=>geo?.world.value?.civilTransport?.terminals.filter(t=>t.activeRestriction==='blockade'&&bell.value.countries.includes(geo?.points.value.get(t.terminal.regionId)?.country.id??'')))
const transit=computed(()=>geo?.world.value?.journeys.filter(j=>j.battleId&&fronts.value.has(j.battleId))??[])
const reports=computed(()=>geo?.world.value?.events.filter(r=>relevant(bell.value,r)).slice(0,5))
const routes=computed(()=>review.value?.paths?.map(p=>p.regions)??[])
const sides=computed(()=>[e.value.sideA,e.value.sideB].map((id,i)=>{
  const members=e.value.chronicle?.strategy?.members.filter(m=>m.side===id)??[]
  const data=review.value?.deployments?.filter(d=>d.country===id||members.some(m=>m.country===d.country))
  const terms=i?e.value.terms?.sideB:e.value.terms?.sideA
  const consent=i?e.value.chronicle?.consentB:e.value.chronicle?.consentA
  const loss=(k:'wounded'|'aircraftLost'|'shipsSunk'|'shipsDamaged')=>members.length&&members.every(m=>m[k]!=null)?members.reduce((s,m)=>s+m[k]!,0):null
  return {id,consent,wounded:loss('wounded'),planes:loss('aircraftLost'),sunk:loss('shipsSunk'),damaged:loss('shipsDamaged'),front:data?.length?data.reduce((s,d)=>s+d.front,0):null,
    killed:members.length?members.reduce((s,m)=>s+m.killed,0):null,
    goal:members.find(m=>m.country===id)?.primary ?? (terms && {goal:terms.goal,progress:100*terms.fulfilment})}
}))
const events=computed(()=>[
  ...e.value.fronts.flatMap(f=>[
    ...(f.openedOn?[{on:f.openedOn,text:t('Battle in')+' '+props.location(f.regionId)}]:[]),
    ...(f.closedOn?[{on:f.closedOn,text:props.location(f.regionId)+' · '+t(f.outcome??f.status)}]:[])]),
  ...(review.value?.milestones??[]).map(m=>({on:m.on,text:t(m.kind)+(m.detail?' · '+props.location(m.detail):'')})),
].sort((a,b)=>a.on.localeCompare(b.on)))
const measures=computed(()=>({front:copy('At front','Na frontě'),killed:copy('Total killed','Padlí celkem'),wounded:copy('Wounded','Zranění'),planes:copy('Aircraft lost','Ztracená letadla'),sunk:copy('Ships sunk','Potopené lodě'),damaged:copy('Ships damaged','Poškozené lodě')}))
const play=ref(false)
const step=ref(0)
watch(()=>props.episode.id,()=>{step.value=0;play.value=false})
watch([play,step],(_,__,clean)=>{
  if(!play.value)return
  const timer=setTimeout(()=>{
    if(step.value<events.value.length-1)step.value++
    else play.value=false
  },1600)
  clean(()=>clearTimeout(timer))
})
const now=computed(()=>events.value[step.value])
const active=computed(()=>e.value.fronts.filter(f=>f.openedOn&&now.value&&f.openedOn<=now.value.on&&(!f.closedOn||f.closedOn>now.value.on)))
</script>
<template>
  <div class="folio situation">
    <div class="line"><strong>{{ copy('Situation report','Situační přehled') }}</strong>
      <button v-if="!geo?.world.value?.historical" :aria-pressed="index>=0" @click="toggle">{{ index>=0?copy('★ Following','★ Sleduji'):copy('☆ Follow conflict','☆ Sledovat konflikt') }}</button>
    </div>
    <button v-if="!e.end && fronts.size && !e.domestic" :aria-pressed="isolated" @click="isolate">{{ isolated?copy('All conflicts','Všechny konflikty'):copy('Only these fronts on the map','Na mapě jen tyto fronty') }}</button>
    <InsetAtlas wide moving directed :ids="bell.regions.length?bell.regions:[e.sideA,e.sideB]" :routes="routes" :label="e.name" />
    <small v-if="routes.length">{{ copy('Dashed lines connect reported supply stops','Čárkovaně jsou spojeny hlášené zásobovací uzly') }}</small>
    <div class="teams">
      <div v-for="(side,i) of sides" :key="i" class="side">
        <h4>{{ e.domestic?copy('Side','Strana')+' '+(i?'B':'A'):location(side.id) }}</h4>
        <small v-if="e.initiator && !e.domestic && [e.sideA,e.sideB].includes(e.initiator)">{{ e.initiator===side.id?copy('Attacker','Útočník'):copy('Defender','Obránce') }}</small>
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
    <template v-for="(caption,k) in measures" :key="k">
      <div v-if="sides.some(s=>s[k]!=null)" class="forces">
        <div class="line"><b>{{ sides[0]?.[k]==null?'—':n(sides[0][k]) }}</b>
          <span>{{ caption }}</span>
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
    <details v-if="theatres.length">
      <summary>{{ copy('Theatres','Bojiště') }} · {{ theatres.length }} / {{ e.fronts.length }}</summary>
      <div v-for="r of theatres" :key="r.region" class="chart-block">
        <b>{{ location(r.region) }}</b>
        <div v-for="f of r.group" :key="f.id" class="panel-line">
          <span>{{ t(f.status) }} · {{ f.activeDays }} {{ copy('days','dní') }}</span>
          <small v-if="f.pauseReason">{{ t(f.pauseReason) }}</small>
          <template v-for="v of [allLines.get(f.id)]" :key="v?.on">
            <span v-if="v">{{ t(v.phase) }} · {{ t('Intensity') }} {{ v.intensity }} · {{ t('Supply A / B') }} {{ v.supplyA }} / {{ v.supplyB }} %</span>
            <small v-if="v?.scale">{{ t(v.scale) }} · {{ copy('Infrastructure','Infrastruktura') }} A / B
              {{ v.infrastructureA }} / {{ v.infrastructureB }} %
              <template v-if="v.dividedDays"> · {{ copy('Divided for','Rozděleno') }} {{ v.dividedDays }} {{ copy('days','dní') }}</template>
            </small>
            <small v-if="v?.week != null">{{ t('Side A change in points') }} · 7 d {{ v.week }}
              <template v-if="v.month != null"> · 30 d {{ v.month }}</template>
              <template v-if="v.quarter != null"> · 90 d {{ v.quarter }}</template>
            </small>
          </template>
        </div>
      </div>
      <p v-for="j in transit" :key="j.id">{{ location(j.countryId) }} · {{ n(j.personnel) }} · {{ t(j.mode??j.purpose) }} → {{ location(j.destination.id) }}</p>
      <p v-for="(path,i) in review?.paths" :key="i">{{ t(path.mode) }} · {{ path.regions.map(location).join(' → ') }}</p>
      <p v-for="port in blockades" :key="port.terminal.id" class="decline">{{ t('Naval blockade') }} · {{ port.terminal.name }}</p>
    </details>
    <details v-if="events.length" @toggle.self="!($event.target as HTMLDetailsElement).open && (play=false)">
      <summary>{{ copy('Battles and milestones','Bitvy a milníky') }} · {{ events.length }}</summary>
      <div v-if="now && events.length>1" class="chart-block">
        <button :aria-pressed="play" @click="if(step===events.length-1)step=0;play=!play">{{ play?copy('Stop','Zastavit'):copy('Play campaign','Přehrát tažení') }}</button>
        <input v-model.number="step" :aria-label="e.name" type="range" min="0" :max="events.length-1" @input="play=false">
        <p>{{ now.on }} · {{ now.text }}</p>
        <InsetAtlas v-if="active.length" wide :label="now.on" :ids="active.map(f=>f.regionId)" />
      </div>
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
