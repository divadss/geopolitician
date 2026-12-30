<script setup lang="ts">
import { computed, ref } from 'vue'
import { dated, place, tx } from './catalog'
import { label, secondsLeft, timeLeft } from './standing'
import type { Cabinet, CabinetVisit } from './model'
import { topic } from './actions'
import { agenda } from './desk'

const props = defineProps<{ cabinet: Cabinet; since: string; settings: CabinetVisit }>()
const emit = defineEmits<{ jump: [page: string, id: string]; toggle: [id: string, status:string]; locate: [id: string] }>()
const show = ref(false)
const recentOnly = ref(true)
type Row = { id: string; page: string; on: string; text: string; level: number; due?: string; region?: string }
const entries = computed(() => {
  const c = props.cabinet
  const p = c.office.continuity
  const rows: Row[] = []
  function add(id: string, page: string, on: string, text: string, due?: string, region?: string, urgent = false) {
    const level = urgent || due && secondsLeft(c, due) <= 86400 ? 3 : due ? 2 : 1
    if (due || !recentOnly.value || on > props.since) rows.push({ id, page, on, text, due, level, region })
  }
  for (const item of agenda(c).required) add(item.key,'desk',c.today.on,'motion' in item ? topic(item.motion.action) :
    'offer' in item ? tx('Offer','Nabídka') + ' · ' + place(item.offer.sender.country) : label('confidence'), item.on)
  for (const w of c.wars) add('war-'+w.id,'war',w.warSince,tx('War','Válka')+' · '+place(w.sideA===c.state.id?w.sideB:w.sideA),undefined,undefined,true)
  for (const d of p?.civic?.matters ?? []) if (d.kind==='demand'&&!d.result) add(d.id,'petition',d.on,label(d.kind)+' · '+label(d.target),d.due)
  for (const m of c.meetings ?? []) if (m.status==='pending' && !m.votes.includes(c.state.id)) add(m.id,'meetings',m.on,tx('Conference','Konference')+' · '+place(m.sponsor),m.due)
  for (const r of p?.scheme.rules ?? []) if (r.asked) add(r.id, 'build', r.asked, label(r.key), r.replyBy)
  for (const a of p?.accords ?? []) if (a.status === 'pending' && a.proposer !== c.state.id)
    add(a.id, 'letters', a.offered, label(a.kind) + ' · ' + place(a.proposer), a.due)
  for (const n of p?.letters ?? []) if (n.recipient === c.state.id && !n.reply) add(n.id, 'letters', n.on, place(n.sender), n.expires)
  for (const i of p?.dilemmas ?? []) if (!i.choice && !i.result) add(i.id, 'session', i.on, label(i.issue), i.due,
    c.points?.some(r => r.id === i.subject) ? i.subject : undefined, (i.urgency ?? 0)>=75 || ['coupRisk','warCouncil'].includes(i.issue))
  for (const n of c.office.minutes) add([n.on,n.action,n.result,n.region,n.target].join('/').slice(0,120), 'history', n.on, topic(n.action) + ' · ' + label(n.result), undefined,n.region)
  for (const n of p?.log ?? []) add([n.on,n.key,n.reason,n.result,n.subject].join('/').slice(0,120), 'report', n.on,
    label(n.key) + ' · ' + label(n.reason) + ' · ' + label(n.result), undefined, n.reason === 'measure' ? n.subject : undefined)
  return rows.sort((a,b) => b.level - a.level || (a.due && b.due ? a.due.localeCompare(b.due) : b.on.localeCompare(a.on)))
})
const calendar=computed(()=>{
  const dates=new Map<string,Row[]>()
  function placeRow(r:Row){
    if(!r.due)return
    if(!dates.has(r.due))dates.set(r.due,[])
    dates.get(r.due)!.push(r)
  }
  entries.value.forEach(placeRow)
  for(const g of props.cabinet.office.goals)if(g.deadline>=props.cabinet.today.on&&!g.unavailable)placeRow({id:g.metric,page:'desk',on:g.started,level:2,due:g.deadline,text:label(g.metric)})
  const now=Date.now()
  return Array.from(dates,([day,rows])=>{
    const secs=secondsLeft(props.cabinet,day)
    return {day,rows,urgent:secs<86400,local:Number.isFinite(secs)?new Date(now+secs*1000).toLocaleString(undefined,{dateStyle:'short',timeStyle:'short'}):''}
  }).sort((a,b)=>a.day.localeCompare(b.day))
})
const groups = computed(() => [3,2,1].map(level => entries.value.filter(x => x.level === level && (show.value || !props.settings.handled.includes(x.id) && (level===3 || !props.settings.handled.includes('later/'+x.id))))))
function status(id:string){
  const flags=props.settings.handled
  return flags.includes(id)?'done':flags.includes('later/'+id)?'later':flags.includes('read/'+id)?'read':'open'
}
defineExpose({ first: (id?:string) => id ? entries.value.find(r=>r.id===id) : groups.value.flat().find(r=>r.due || r.level===3) })
const points = computed(() => {
  const places = props.cabinet.points ?? []
  const changed = new Set(entries.value.map(e => e.region))
  if (!places.some(p => changed.has(p.id))) return []
  const x = places.map(p => p.longitude)
  const y = places.map(p => p.latitude)
  const midX = (Math.min(...x) + Math.max(...x))/2
  const midY = (Math.min(...y) + Math.max(...y))/2
  const aspect = Math.cos(midY * Math.PI / 180)
  const scale = Math.min(280 / Math.max(.1,(Math.max(...x)-Math.min(...x))*aspect),110 / Math.max(.1,Math.max(...y)-Math.min(...y)))
  return places.map(p => ({id:p.id,x:150+(p.longitude-midX)*aspect*scale,y:65-(p.latitude-midY)*scale,changed:changed.has(p.id)}))
})
</script>
<template>
  <details class="cabinet-timeline">
    <summary>{{ tx('Decision timeline', 'Časová osa rozhodnutí') }} · {{ dated(since) }} — {{ dated(cabinet.today.on) }}</summary>
    <details v-if="calendar.length">
      <summary>{{ tx('Calendar','Kalendář') }} · {{ calendar.length }}</summary>
      <small>{{ tx('Local time at the current speed','Místní čas při současné rychlosti') }}</small>
      <div v-for="d in calendar" :key="d.day" class="panel-line">
        <strong :class="{decline:d.urgent}">{{ dated(d.day) }} · {{ d.local||timeLeft(cabinet,d.day) }}</strong>
        <button v-for="(r,i) in d.rows" :key="i" type="button" class="state-text" @click="emit('jump',r.page,r.id)">{{ r.text }} →</button>
      </div>
    </details>
    <div><label><input v-model="recentOnly" type="checkbox">{{ tx('Since last visit', 'Od návštěvy') }}</label>
      <label><input v-model="show" type="checkbox">{{ tx('Include handled', 'Včetně vyřízených') }}</label></div>
    <p>{{ tx('Marking an entry only changes your reading list.', 'Označení vyřízené položky nemění rozhodnutí vlády.') }}</p>
    <svg v-if="points.length" viewBox="0 0 300 130" role="img" :aria-label="tx('Regional changes','Změny v regionech')">
      <circle v-for="p in points" :key="p.id" :cx="p.x" :cy="p.y" :r="p.changed ? 5 : 2" :fill="p.changed ? 'var(--gold)' : 'currentColor'" @click="emit('locate',p.id)"><title>{{ place(p.id) }}</title></circle>
    </svg>
    <template v-for="(rows,i) in groups" :key="i">
      <h4 v-if="rows.length">{{ [tx('Urgent','Naléhavé'),tx('For decision','K rozhodnutí'),tx('Record','Záznam')][i] }} · {{ rows.length }}</h4>
      <div v-for="(r,j) in rows" :key="r.id+j" class="timeline-row">
        <time>{{ dated(r.on) }}</time>
        <button type="button" class="state-text" @click="status(r.id)==='open' && emit('toggle',r.id,'read'); emit('jump',r.page,r.id)">{{ r.text }} <b v-if="r.due">{{ timeLeft(cabinet,r.due) }}</b> →</button>
        <button v-if="r.region" type="button" @click="emit('locate',r.region)">{{ place(r.region) }}</button>
        <select :aria-label="tx('Status','Stav')+' · '+r.text" :value="status(r.id)" @change="emit('toggle',r.id,($event.target as HTMLSelectElement).value)">
          <option value="open">{{ tx('Unread','Nepřečteno') }}</option><option value="read">{{ tx('Read','Přečteno') }}</option>
          <option value="later">{{ tx('Until urgent','Do naléhavosti') }}</option><option value="done">{{ tx('Handled','Vyřízeno') }}</option>
        </select>
      </div>
    </template>
    <p v-if="groups.every(g => !g.length)">{{ tx('Nothing outstanding','Žádné nevyřízené položky') }}</p>
  </details>
</template>
<style scoped>
.cabinet-timeline { margin: 8px 0 12px; font-size: 13px }
summary { cursor: pointer; color: var(--office-blue); padding-block: 6px }
svg { max-width: 380px; width: 100%; background: #102535; border-radius: 4px; cursor: pointer }
.cabinet-timeline div { display:flex; flex-wrap:wrap; gap:8px; align-items:center; padding: 5px 0 }
.timeline-row { border-top: 1px solid #ffffff25 }
.timeline-row .state-text { flex: 1 1 170px; text-align:left; overflow-wrap:anywhere }
</style>
