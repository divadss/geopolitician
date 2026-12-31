<script setup lang="ts">
import StaffBrief from './StaffBrief.vue'
import MandateLedger from './MandateLedger.vue'
import {computed,ref} from 'vue'
import {dated,decimal,place,tx} from './catalog'
import {label,timeLeft} from './standing'
import {topic} from './actions'
import type {Cabinet,Checkpoint} from './model'
const props=defineProps<{cabinet:Cabinet;last?:Checkpoint}>()
const emit=defineEmits<{decide:[key:string];jump:[page:string,id:string]}>()
const c=computed(()=>props.cabinet)
const p=computed(()=>c.value.office.continuity)
const b=computed(()=>c.value.briefing!)
const from = computed(() => props.last?.on ?? c.value.office.leader.since)
const military = computed(() => [...c.value.wars, ...(c.value.afterAction ?? [])]
  .filter(w => w.briefing && w.briefing.on > from.value))
const top=computed(()=>{
  const a=props.last??c.value.office.checkpoint
  const n=c.value.today
  const changes=[
    {name:tx('Food','Potraviny'),amount:100*(n.food-a.food),key:'emergency'},
    {name:tx('Electricity','Elektřina'),amount:100*(n.power-a.power),key:'emergency'},
    {name:tx('Approval','Podpora'),amount:n.approval-a.approval,key:'prioritize'},
    {name:tx('Output','Produkce'),amount:100*(n.output-a.output)/Math.max(1,a.output),key:'tax'},
    {name:tx('Debt','Dluh'),amount:100*(n.debt-a.debt)/Math.max(1,a.debt),key:'budget'},
    {name:tx('Cash','Hotovost'),amount:100*(n.cash-a.cash)/Math.max(1,a.cash),key:'budget'},
    {name:tx('Fronts','Fronty'),amount:n.fronts-a.fronts,key:'peace'},
  ]
  return changes.filter(r=>Math.abs(r.amount)>.005).sort((a,b)=>Math.abs(b.amount)*(b.key==='peace'?30:1)-Math.abs(a.amount)*(a.key==='peace'?30:1)).slice(0,5)
})
const upcoming=computed(()=>{
  const x=c.value
  const entries=x.office.agenda.map(m=>({on:m.review,text:topic(m.action)}))
  if(x.office.emergencyUntil&&x.office.emergency)entries.push({on:x.office.emergencyUntil,text:label(x.office.emergency)})
  for(const aid of x.office.additionalRelief??[])entries.push({on:aid.until,text:label(aid.kind)})
  if(p.value?.remit)entries.push({on:p.value.remit.until,text:label('remit')})
  if(x.poll)entries.push({on:x.poll,text:tx('Election','Volby')})
  for(const t of b.value.dates) entries.push({on:t.on,text:label(t.kind)+' · '+place(t.peer)})
  for(const a of p.value?.accords??[])if(['pending','ratifying','active'].includes(a.status))entries.push({on:a.due,text:label(a.kind)+' · '+place(a.from===x.state.id?a.to:a.from)})
  for(const m of x.meetings??[])if(['pending','ratifying','active'].includes(m.status))entries.push({on:m.due,text:label(m.kind)+' · '+place(m.sponsor)})
  for(const m of p.value?.civic?.matters??[])if(!m.result)entries.push({on:m.due,text:label(m.kind)})
  for(const a of p.value?.assignments??[])if(!a.status)entries.push({on:a.review,text:label(a.key)})
  for(const e of p.value?.politics?.promises??[])if(!e.judged)entries.push({on:e.due,text:label(e.metric)})
  return entries.sort((a,b)=>a.on.localeCompare(b.on))
})
const recent=computed(()=>(p.value?.log??[]).filter(e=>e.on>=(props.last?.on??c.value.office.leader.since) && (e.motion || ['skipped','failed','rejected','expired','unfunded','breached'].includes(e.result))).reverse())
const charts=computed(()=>[
  {name:tx('Real output','Reálná produkce'),data:b.value.physical,action:'tax'},
  {name:tx('Price index','Cenová hladina'),data:b.value.prices,action:'budget'},
  {name:tx('Employment','Zaměstnanost'),data:b.value.jobs,action:'prioritize'}])
function line(values:number[]){
  const min=Math.min(...values)
  const span=Math.max(...values)-min
  return values.map((y,i)=>[100*i/Math.max(1,values.length-1),span?29-26*(y-min)/span:16].join(',')).join(' ')
}
const pct=(v?:number)=>v==null?'—':decimal(100*v)+' %'
const automatic=computed(()=>p.value?.log.filter(e=>e.on>(props.last?.on??c.value.office.checkpoint.on)&&!e.motion&&e.result==='implemented')??[])
const missed=computed(()=>recent.value.filter(r=>['skipped','failed','rejected','expired','unfunded','breached'].includes(r.result)))
const compact=ref(!(recent.value.length||automatic.value.length||p.value?.dilemmas?.some(i=>!i.choice&&!i.result)||top.value.some(e=>Math.abs(e.amount)>=5)))
</script>
<template>
  <section v-if="cabinet.briefing" class="return">
    <button class="state-text quick" type="button" @click="compact=!compact">{{ compact?tx('Quick review','Rychlé vyřízení'):tx('Close','Zavřít') }}</button>
    <details :open="!compact">
      <summary>{{ tx('Since last visit','Od poslední návštěvy') }} · {{ dated(last?.on??cabinet.office.leader.since) }} · {{ tx('Entries','Záznamy') }} {{ recent.length+automatic.length }}</summary>
      <div v-if="missed.length" class="decline">
        <strong>{{ tx('Not carried out','Neprovedeno') }} · {{ missed.length }}</strong>
        <p v-for="(r,i) in missed.slice(0,4)" :key="i">{{ dated(r.on) }} · {{ label(r.key) }} · {{ label(r.reason) }} · {{ label(r.result) }}</p>
      </div>
      <strong v-if="top.length">{{ tx('Key changes','Důležité změny') }}</strong>
      <div class="changes">
        <button v-for="r in top" :key="r.name" type="button" class="state-text" @click="emit('decide',r.key)">{{ r.name }} <strong>{{ r.amount>0?'+':'' }}{{ decimal(r.amount) }} {{ r.key==='peace'?'':r.key==='emergency'||r.key==='prioritize'?'p. b.':'%' }}</strong></button>
      </div>
      <button v-for="d in p?.dilemmas?.filter(i=>!i.choice&&!i.result).sort((a,b)=>(b.urgency??0)-(a.urgency??0))" :key="d.id" type="button" class="state-text" @click="emit('jump','session',d.id)">{{ label(d.issue) }} · {{ timeLeft(cabinet,d.due) }} →</button>
      <strong v-if="automatic.length">{{ tx('Standing orders executed','Provedené stálé pokyny') }} · {{ automatic.length }}</strong>
      <p v-for="(e,i) in automatic.slice(-5).reverse()" :key="'done'+i">{{ dated(e.on) }} · {{ label(e.key) }} · {{ label(e.reason) }}</p>
      <strong v-if="recent.length">{{ tx('Cabinet record','Zápisy vlády') }}</strong>
      <p v-for="(e,i) in recent.filter(e=>!missed.includes(e)).slice(0,5)" :key="i">{{ dated(e.on) }} · {{ label(e.key) }} · {{ label(e.reason) }} · {{ label(e.result) }}</p>
      <button v-if="recent.length" type="button" class="state-text" @click="emit('jump','report','')">{{ tx('All cabinet actions','Všechny kroky kabinetu') }} →</button>
    </details>
    <details><summary>{{ tx('Economic changes and peer countries','Vývoj ekonomiky a srovnatelné země') }}</summary>
      <div class="charts">
        <button v-for="row in charts" :key="row.action" type="button" class="state-text" @click="emit('decide',row.action)">
          {{ row.name }} → {{ topic(row.action) }}
          <svg v-if="row.data.length>1" viewBox="0 0 100 32"><polyline :points="line(row.data)" fill="none" stroke="currentColor" stroke-width="1.5" /></svg>
        </button>
      </div>
      <p>{{ tx('Monthly growth contributions','Příspěvky k měsíčnímu růstu') }} · <span v-for="i in b.factors" :key="i.name">{{ label(i.name) }} {{ decimal(i.points) }} p. b. </span></p>
      <p v-if="b.drivers">{{ tx('Prices','Ceny') }} · {{ tx('Change in energy supply','Změna dodávek energie') }} {{ pct(b.drivers.energy) }} · {{ tx('Harvest','Sklizeň') }} {{ pct(b.drivers.harvest) }} · {{ tx('Imported inputs','Dovezené vstupy') }} {{ pct(b.drivers.inputs) }}</p>
      <p v-if="b.drivers">{{ tx('Labour market','Trh práce') }} · {{ tx('Employment change','Změna zaměstnanosti') }} {{ decimal(b.drivers.employment) }} · {{ tx('Retrained','Rekvalifikováno') }} {{ decimal(b.drivers.retrained) }} · {{ tx('Automation','Automatizace') }} {{ decimal(b.drivers.automated) }}</p>
      <p>{{ tx('Vacancies','Volná místa') }} {{ decimal(b.vacancies) }} · {{ tx('Labour force','Pracovní síla') }} {{ decimal(b.workers) }} · {{ tx('Energy coverage','Pokrytí energie') }} {{ pct(cabinet.today.power) }}</p>
      <p v-for="i in cabinet.office.interests.slice().sort((a,b)=>a.trust-b.trust).slice(0,2)" :key="i.id">{{ label(i.id) }} · {{ tx('Trust','Důvěra') }} {{ decimal(i.trust) }} · {{ label(i.demand) }}</p>
      <div class="table-wrap">
        <table><thead><tr><th>{{ tx('Country','Země') }}</th><th>{{ tx('Growth','Růst') }}</th><th>{{ tx('Inflation','Inflace') }}</th><th>{{ tx('Unemployment','Nezaměstnanost') }}</th><th>{{ tx('Approval','Podpora') }}</th></tr></thead>
          <tbody><tr v-for="s in [{...b,id:cabinet.state.id,support:cabinet.today.approval},...b.peers]" :key="s.id"><td>{{ place(s.id) }}</td><td>{{ pct(s.growth) }}</td><td>{{ pct(s.inflation) }}</td><td>{{ decimal(s.unemployment) }} %</td><td>{{ decimal(s.support) }} %</td></tr></tbody>
        </table>
      </div>
    </details>
    <details><summary>{{ tx('Calendar and costs','Kalendář a náklady') }} · {{ upcoming.length }}</summary>
      <p v-if="cabinet.office.emergency">{{ label(cabinet.office.emergency) }} · {{ decimal(cabinet.office.monthlyEmergency) }} {{ cabinet.currency }} / {{ tx('month','měsíc') }}</p>
      <p v-for="a in cabinet.office.additionalRelief??[]" :key="a.kind">{{ label(a.kind) }} · {{ decimal(a.monthly) }} {{ cabinet.currency }} / {{ tx('month','měsíc') }}</p>
      <p v-for="m in cabinet.meetings?.filter(m=>m.amount>0 && m.status==='active' && m.target!==cabinet.state.id && m.kind!=='loan')" :key="m.id">{{ label(m.kind) }} · {{ m.amount }} ‰ {{ tx('of monthly output','měsíční produkce') }} · {{ m.stage }}/{{ m.months }}</p>
      <p v-for="a in p?.accords?.filter(t=>t.status==='active')" :key="a.id">{{ label(a.kind) }} · {{ decimal(a.principal) }} mil. USD / 31 {{ tx('days','dní') }} · {{ decimal(a.paidUsd) }} {{ tx('paid','uhrazeno') }}</p>
      <p v-for="a in p?.assignments?.filter(t=>!t.status)" :key="a.id">{{ label(a.key) }} · {{ decimal(a.paid) }} / {{ decimal(a.contract??0) }} {{ cabinet.currency }}</p>
      <p v-for="a in p?.outcomes?.filter(t=>t.annualService>0)" :key="a.key+a.on">{{ label(a.key) }} · {{ decimal(a.annualService) }} {{ cabinet.currency }} / {{ tx('year','rok') }}</p>
      <p v-for="(e,i) in upcoming" :key="i">{{ dated(e.on) }} · {{ e.text }} · {{ timeLeft(cabinet,e.on) }}</p>
    </details>
    <details v-if="military.length" :open="military.some(w => w.briefing?.limited)">
      <summary>{{ tx('Updated military reports', 'Nová vojenská hlášení') }} · {{ military.length }}</summary>
      <p>{{ tx('Since last visit', 'Od poslední návštěvy') }} · {{ dated(from) }}</p>
      <p v-if="last">{{ tx('Change in casualties', 'Změna celkových ztrát') }} · {{ decimal(cabinet.today.losses - last.losses) }}
        · {{ tx('Fronts', 'Fronty') }} {{ last.fronts }} → {{ cabinet.today.fronts }}</p>
      <small>{{ tx('The following totals cover each entire campaign.', 'Údaje níže zahrnují vždy celé tažení.') }}</small>
      <article v-for="war in military" :key="war.id" class="state-file">
        <b>{{ place(war.sideA) }} / {{ place(war.sideB) }}</b>
        <StaffBrief v-if="war.briefing" :report="war.briefing" />
      </article>
    </details>
    <MandateLedger :cabinet="cabinet" />
  </section>
</template>
<style scoped>
.return{border-block-end:1px solid var(--line);padding:.25rem 0 .4rem}.return summary{font-weight:600;cursor:pointer;color:var(--office-blue);padding:.3rem 0}.return .charts,.return .changes{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));gap:.5rem}.return button{font-size:.875rem;text-align:left;overflow-wrap:anywhere}.return .quick{float:right}.return strong{display:block;color:var(--text);font-variant-numeric:tabular-nums}.return .table-wrap{overflow:auto}.return td,.return th{padding:.35rem;text-align:right;white-space:nowrap}.return svg{display:block;max-height:70px;width:100%}.return p{font-size:.86rem}.return details{clear:both}@media (min-width:720px){.return .quick{display:none}}@media(max-width:719px){.return .quick{float:none;min-height:44px}.return button{min-height:42px}}
</style>
