<script setup lang="ts">
import {computed,ref,shallowRef,watch} from 'vue'
import {copy} from '../folio'
import {t} from '../observer/locale'
import {localCountry} from '../observer/place-names'
import {request,type SecurityProfile} from '../api'
import {ink} from './ink'
import ChartFrame from './ChartFrame.vue'
import InsetAtlas from '../InsetAtlas.vue'
import Signals from './MetricPlot.vue'

const props=defineProps<{profile:SecurityProfile; dates:string[]; worldId:string; on:string; name:(id:string)=>string}>()
const opened=ref(false)
const mode=ref('relations')
const focus=ref('')
const day=ref('')
const prior=shallowRef<SecurityProfile['relationships']>()
const failure=ref(false)
const pending=ref(false)
const home=computed(()=>props.profile.countryId)
const dates=computed(()=>props.dates.filter(d=>d<props.on).sort().reverse())
watch([home,()=>props.worldId],()=>{focus.value='';day.value='';mode.value='relations'})
watch([day,home,()=>props.worldId,()=>dates.value.includes(day.value)],async([d,id,world,exists],_,cleanup)=>{
 prior.value=undefined;failure.value=false;pending.value=false
 if(!d||!exists)return
 const abort=new AbortController()
 cleanup(()=>abort.abort())
 pending.value=true
 try{
  const args=new URLSearchParams({territory:id,view:'diplomacy',date:d})
  const result=await request<SecurityProfile>('/'+encodeURIComponent(world)+'/security?'+args,{signal:abort.signal})
  if(!abort.signal.aborted)prior.value=result.relationships
 }catch{if(!abort.signal.aborted)failure.value=true}
 finally{if(!abort.signal.aborted)pending.value=false}
})
const pacts=computed(()=>props.profile.defensePacts?.filter(p=>p.member&&!p.dissolvedOn)??[])
const options=computed(()=>[
 ['relations',copy('Bilateral relations','Vzájemné vztahy')],
 ['influence',copy('Sphere of influence','Sféra vlivu')],
 ...pacts.value.map(p=>[p.id,t(p.name)])
])
const rows=computed(()=>{
 const sphere=props.profile.geopolitics
 const allies=pacts.value.find(p=>p.id===mode.value)?.members??[]
 const ids=mode.value==='relations'?props.profile.relationships?.map(r=>r.countryId)??[]:mode.value==='influence'?
  [sphere?.partner,...sphere?.partners??[]].flatMap(item=>{
    const peer=props.profile.relationships?.find(r=>r.country===item||r.countryId===item)
    return peer?[peer.countryId]:[]
  }):allies
 const ratings=new Map(props.profile.relationships?.map(r=>[r.countryId,r]))
 return [...new Set(ids)].filter(id=>id!==home.value).map(id=>{
   const r=ratings.get(id)
   return {id,label:r?localCountry(r.country):props.name(id),out:r?.towardPartner,in:r?.fromPartner}
 }).sort((a,b)=>(b.in??-101)-(a.in??-101)||a.label.localeCompare(b.label))
})
const peer=computed(()=>rows.value.find(r=>r.id===focus.value)??rows.value[0])
const peers=computed(()=>peer.value?[peer.value,...rows.value.filter(p=>p.id!==peer.value?.id).slice(0,11)]:[])
const old=computed(()=>prior.value?.find(r=>r.countryId===peer.value?.id))
const timeline=computed(()=>{
 const p=props.profile
 return [
 ...p.memberships.flatMap(m=>m.record.admittedOn?[{on:m.record.admittedOn,text:m.organization}]:[]),
 ...p.guarantees.map(g=>({on:g.since,text:g.title})),
 ...p.sanctions.map(s=>({on:s.record.approvedOn,text:copy('Sanctions','Sankce')+' · '+localCountry(s.target)})),
 ...p.relations.flatMap(r=>(r.politics?.timeline??[]).map(u=>({on:u.on,text:localCountry(r.partner)+' · '+t(u.decision)}))),
 ...pacts.value.flatMap(a=>a.changes.map(c=>({on:c.on,text:t(a.name)+' · '+props.name(c.countryId)+' · '+(c.joined?copy('Joined','Vstup'):copy('Left','Odchod'))})))
 ].filter(r=>r.on<=props.on).sort((a,b)=>b.on.localeCompare(a.on))
})
const limit=ref(8)
</script>
<template>
  <details @toggle.self="opened=($event.currentTarget as HTMLDetailsElement).open">
    <summary>{{ copy('Diplomatic network and timeline','Diplomatické vazby a časová osa') }}</summary>
    <template v-if="opened">
      <ChartFrame v-slot="{table}" :title="name(home)">
        <div class="filters">
          <select v-model="mode" :aria-label="copy('Network','Síť')"><option v-for="[key,label] of options" :key="key" :value="key">{{ label }}</option></select>
          <select v-if="peer" :value="peer.id" :aria-label="copy('Partner state','Partnerská země')" @change="focus=($event.target as HTMLSelectElement).value">
            <option v-for="r of rows" :key="r.id" :value="r.id">{{ r.label }}</option>
          </select>
        </div>
        <template v-if="peer">
          <InsetAtlas
            v-if="!table" wide interactive :ids="[home,...peers.map(r=>r.id)]" :routes="peers.map(p=>[home,p.id])"
            :label="peer.label" :colors="Object.fromEntries([[home,'#163749'],...peers.map(p=>[p.id,p===peer?'#ffcd56':ink((p.in??0)<0?1:0)])])" @choose="focus=$event"
          />
          <small v-if="!table">{{ copy('Selection in gold and up to 11 other states, ranked by their view of us','Zlatě výběr a až 11 dalších států podle jejich postoje k nám') }}</small>
          <div v-if="table" class="peer-table">
            <small>{{ copy('Our view / their view','Náš postoj / jejich postoj') }}</small>
            <button v-for="p of rows" :key="p.id" type="button" @click="focus=p.id">{{ p.label }} · {{ p.out??'—' }} / {{ p.in??'—' }}</button>
          </div>
          <h4>{{ peer.label }}</h4>
          <select v-if="dates.length" v-model="day" :aria-label="copy('Compare relations','Porovnat vztahy')">
            <option value="">{{ copy('Compare with saved date','Porovnat s uloženým datem') }}</option><option v-for="d in dates" :key="d" :value="d">{{ d }}</option>
          </select>
          <small v-if="pending">Loading…</small>
          <small v-else-if="failure||day&&!old">{{ copy('No comparison available','Srovnání není k dispozici') }}</small>
          <div v-for="direction in (['out','in'] as const)" :key="direction">
            <template v-if="peer[direction]!=null">
              <div class="attitude">{{ direction==='out'?copy('Our view','Náš postoj'):copy('Their view','Jejich postoj') }}
                <b><template v-if="old">{{ Math.round(direction==='out'?old.towardPartner:old.fromPartner) }} → </template>{{ Math.round(peer[direction]!) }}</b>
              </div>
              <div v-if="!table" class="scale"><i :style="{left:50+peer[direction]!/2+'%'}" /></div>
            </template>
          </div>
        </template>
        <small v-else>{{ copy('No partners recorded','Žádní evidovaní partneři') }}</small>
      </ChartFrame>
      <Signals
        v-if="profile.guarantees.some(g=>g.active)" kind="flow" :limit="1" :title="copy('Credibility of active guarantees','Důvěryhodnost platných záruk')"
        :format="v=>Math.round(100*v)+' %'" :rows="profile.guarantees.filter(g=>g.active).map(g=>({name:localCountry(g.provider)+' → '+localCountry(g.recipient),value:g.credibility}))"
      />
      <div v-if="timeline.length" class="diplomatic-log">
        <p v-for="(e,i) in timeline.slice(0,limit)" :key="i"><time>{{ e.on }}</time> {{ e.text }}</p>
        <button v-if="timeline.length>limit" type="button" @click="limit+=12">Show more</button>
      </div>
    </template>
  </details>
</template>
<style scoped>
.filters{display:flex;flex-wrap:wrap;gap:6px}.filters select{flex:1 1 155px}
select{max-width:100%;min-width:0;font:inherit}
.peer-table{max-height:38vh;overflow:auto;display:grid}
.attitude{display:flex;justify-content:space-between;margin:9px 0}
.scale{height:6px;margin:6px 6px 12px;background:linear-gradient(to right,var(--bad),var(--line),var(--blue-ink));position:relative}
.scale i{position:absolute;height:12px;width:12px;border-radius:50%;border:2px solid var(--text);background:var(--panel);transform:translate(-50%,-3px)}
.diplomatic-log{border-left:1px solid var(--line);padding-left:12px;margin-left:5px}
.diplomatic-log time{color:var(--mint)}.diplomatic-log p:before{content:'';display:inline-block;width:7px;height:7px;background:var(--mint);border-radius:50%;margin:0 10px 0 -16px}
</style>
