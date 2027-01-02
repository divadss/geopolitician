<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { tx } from '../states/catalog'
import { percentLabel } from '../format'
import { t } from '../observer/locale'
import { emptySeat, partyIndices, seatPaths, type Bench } from './seating'
import { ink } from './ink'
import ChartFrame from './ChartFrame.vue'

const props=defineProps<{title:string; groups:Bench[]; total:number; majority?:number; reform?:number|null; previous?:Bench[]; colors?:(id:string)=>string; fixed?:boolean; closed?:boolean}>()
const emit=defineEmits<{select:[id:string]}>()
const mode=ref<'current'|'try'|'before'>('current')
const picked=ref<string[]>([])
const focus=ref('')
function point(event:PointerEvent, id:string){
 if(event.pointerType!=='touch')hover.value=id
}
const hover=ref('')
const before=computed(()=>mode.value==='before')
const planning=computed(()=>mode.value==='try')
const old=computed(()=>new Map(props.previous?.map(g=>[g.id,g.seats])))
const groups=computed(()=>{
 const source=before.value?props.previous??[]:props.groups
 const n=source.reduce((s,g)=>s+g.seats,0)
 const rows=source.filter(g=>g.seats>0).slice()
 if(!before.value&&props.total>n)rows.push({id:'vacant',name:tx('Unassigned','Nepřiřazeno'),seats:props.total-n})
 return rows.sort((a,b)=>Number(emptySeat(a.id))-Number(emptySeat(b.id))||a.id.localeCompare(b.id,'en'))
})
const size=computed(()=>groups.value.reduce((n,g)=>n+g.seats,0))
const majority=computed(()=>props.majority??Math.floor(props.total/2)+1)
const indices=computed(()=>partyIndices([...props.groups,...props.previous??[]].map(g=>g.id)))
const color=(id:string)=>emptySeat(id)?ink(-1):props.colors?.(id)??ink(indices.value.get(id)??-1)
const paths=computed(()=>seatPaths(groups.value,size.value))
const member=(g:Bench)=>planning.value?picked.value.includes(g.id):g.governing
const hasCabinet=computed(()=>groups.value.some(g=>g.governing))
const role=(g:Bench)=>before.value||emptySeat(g.id)?'':planning.value?(member(g)?tx('Selected','Vybráno'):tx('Add','Přidat')):g.governing?tx('Cabinet','Vláda'):g.toleratesGovernment?tx('Tolerates cabinet','Tolerance'):g.supportsGovernment?tx('Outside support','Podpora zvenčí'):props.closed||!hasCabinet.value?'':tx('Opposition','Opozice')
const votes=computed(()=>groups.value.reduce((n,g)=>n+(member(g)&&!emptySeat(g.id)?g.seats:0),0))
const outside=computed(()=>groups.value.reduce((n,g)=>n+(!g.governing&&g.supportsGovernment&&!g.toleratesGovernment?g.seats:0),0))
const active=computed(()=>groups.value.find(g=>g.id===(hover.value||focus.value)))
const delta=(g:Bench)=>g.seats-(old.value.get(g.id)??0)
function choose(id:string){
 if(planning.value){
   hover.value=''
   if(!emptySeat(id))picked.value=picked.value.includes(id)?picked.value.filter(i=>i!==id):[...picked.value,id]
 }else{focus.value=focus.value===id?'':id;if(focus.value&&!before.value)emit('select',id)}
}
function switchTo(m:typeof mode.value){
 mode.value=m;focus.value='';hover.value=''
 picked.value=props.groups.filter(g=>g.governing).map(g=>g.id)
}
watch(()=>props.groups.map(g=>g.id+'='+g.seats).join(','),()=>switchTo('current'))
</script>
<template>
  <ChartFrame v-if="size" v-slot="{table}" :title="title">
    <div v-if="!fixed" class="view-tabs">
      <button type="button" :aria-pressed="mode==='current'" @click="switchTo('current')">{{ tx('Seats','Mandáty') }}</button>
      <button v-if="!closed" type="button" :aria-pressed="planning" @click="switchTo('try')">{{ tx('Try a coalition','Sestavit koalici') }}</button>
      <button v-if="previous?.length" type="button" :aria-pressed="before" @click="switchTo('before')">{{ tx('Before election','Před volbami') }}</button>
    </div>
    <div :class="{'viz-split':!table}">
      <div v-if="!table">
        <svg v-if="size<=5000" class="seating" viewBox="0 0 500 260" role="img" :aria-label="title+' · '+size" @mouseleave="hover=''">
          <g :key="groups.map(g=>g.seats).join('-')" class="arrive">
            <path
              v-for="(row,i) in paths" :key="row.id" :d="row.d" :fill="color(row.id)"
              :opacity="active&&!planning?active.id===row.id?1:.24:planning&&!picked.includes(row.id)?.28:1"
              @pointermove="point($event,row.id)" @click="choose(row.id)"
            >
              <title>{{ t(groups[i]!.name) }} · {{ groups[i]!.seats }}</title>
            </path>
          </g>
          <text x="250" y="218" font-size="46">{{ planning?votes:active?.seats??size }}</text>
          <text x="250" y="246" font-size="20">{{ active||planning?'/ '+size:tx('seats','mandátů') }}</text>
        </svg>
        <div v-else class="strip"><span v-for="g in groups" :key="g.id" :style="{flex:g.seats,background:color(g.id)}" /></div>
        <small class="viz-hint"><template v-if="active">{{ t(active.name) }} · {{ percentLabel(active.seats/size) }}</template><template v-else>{{ planning?tx('Select parties to count their seats','Vyberte strany pro součet mandátů'):tx('Select a party to highlight its seats','Výběrem strany zvýrazníte její křesla') }}</template></small>
      </div>
      <div>
        <button
          v-for="g in groups" :key="g.id" type="button" class="bench"
          :aria-pressed="planning?picked.includes(g.id):focus===g.id" :disabled="planning&&emptySeat(g.id)"
          @click="choose(g.id)" @pointermove="point($event,g.id)" @mouseleave="hover=''"
        >
          <i class="viz-key" :style="{background:color(g.id)}" />
          <span>{{ t(g.name) }}<small v-if="role(g)">{{ role(g) }}</small></span>
          <b>{{ g.seats }}</b>
          <small v-if="previous?.length&&!before">{{ delta(g)>0?'+':'' }}{{ delta(g) }}</small>
        </button>
      </div>
    </div>
    <small v-if="!before && !planning && !hasCabinet">{{ tx('Majority','Většina') }} · {{ majority }}</small>
    <template v-if="!before && (planning || hasCabinet)">
      <div class="readout" aria-live="polite">
        <b>{{ planning?tx('Selection','Výběr'):tx('Cabinet','Vláda') }} · {{ votes }} / {{ size }}</b>
        <span>{{ tx('Majority','Většina') }} · {{ majority }}</span>
      </div>
      <div v-if="!table" class="strip">
        <span :style="{width:100*votes/size+'%',background:'var(--mint)'}" />
        <span v-if="!planning" class="supply" :style="{width:100*outside/size+'%'}" />
        <i :style="{left:100*majority/size+'%'}" />
      </div>
      <small v-if="outside&&!planning">{{ tx('Outside support','Podpora zvenčí') }} +{{ outside }} · </small>
      <small>{{ votes>=majority?tx('Majority margin','Nad hranicí většiny'):tx('Short of a majority by','Do většiny chybí') }} {{ Math.abs(votes-majority) }}</small>
      <small v-if="reform"> · {{ tx('Constitutional reform','Ústavní reforma') }} {{ reform }}</small>
      <small v-if="planning" class="viz-hint">{{ tx('Seat count only. Parties must still agree.','Pouze součet mandátů. Strany musí se vstupem souhlasit.') }}</small>
      <small v-else-if="previous?.length" class="viz-hint">{{ tx('Changes since the last term','Změny proti minulému období') }}</small>
    </template>
  </ChartFrame>
</template>
<style scoped>
.view-tabs,.readout,.strip{display:flex;flex-wrap:wrap;align-items:center;margin-block:8px;gap:4px}
.readout{justify-content:space-between}
.seating{width:100%;display:block;max-height:48vh}
.seating text{fill:currentColor;text-anchor:middle}
.seating path{cursor:pointer;transition:opacity .15s}
:root .atlas-viz .bench{display:grid;grid-template-columns:12px 1fr auto auto;text-align:left;gap:8px;align-items:center;width:100%;border-bottom:1px solid var(--line);line-height:1.3}
.bench span small{display:block;color:var(--muted)}
.strip{position:relative;background:var(--line);height:8px;gap:0;flex-wrap:nowrap}
.strip span{height:100%}.strip i{position:absolute;height:16px;border-left:2px solid var(--text)}
.supply{background:repeating-linear-gradient(45deg,var(--mint) 0 2px,transparent 2px 4px)}
@container(min-width:480px) and (max-width:700px){.atlas-viz .viz-split{grid-template-columns:1fr;gap:6px}.seating{max-height:210px}}
@media(prefers-reduced-motion:no-preference){:root:not(.still) .arrive{animation:seat-change .45s ease-out}}
@keyframes seat-change{from{opacity:.3;transform:translateY(8px)}}
</style>
