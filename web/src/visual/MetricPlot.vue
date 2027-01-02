<script setup lang="ts">
import {computed,ref} from 'vue'
import {numberFormat} from '../format'
import {copy} from '../folio'
import {t} from '../observer/locale'
import ChartFrame from './ChartFrame.vue'
import {ink} from './ink'
import SectorIcon from './SectorIcon.vue'

const props=defineProps<{
 title:string
 rows:{name:string;value:number;detail?:string;color?:string;icon?:string}[]
 kind?:'ring'|'bar'|'tanks'|'line'|'flow'
 format?:(value:number)=>string
 limit?:number
 center?:string
 note?:string
}>()
const emit=defineEmits<{pick:[index:number]}>()
const selected=ref(-1)
function point(event:PointerEvent, index:number){
 if(event.pointerType!=='touch')hover.value=index
}
const hover=ref(-1)
const series=computed(()=>props.rows.filter(x=>Number.isFinite(x.value)))
const max=computed(()=>Math.max(.0000001,props.limit??0,...series.value.map(x=>Math.abs(x.value))))
const sum=computed(()=>series.value.reduce((v,r)=>v+Math.max(0,r.value),0))
const ring=computed(()=>props.kind==='ring'&&sum.value>0&&!series.value.some(x=>x.value<0))
const index=computed(()=>hover.value>=0?hover.value:selected.value)
const data=computed(()=>{
 let offset=0
 const floor=Math.min(...series.value.map(r=>r.value))
 const range=Math.max(...series.value.map(r=>r.value))-floor
 return series.value.map((r,i)=>{
   const share=sum.value?100*r.value/sum.value:0
   const x=8+304*i/Math.max(1,series.value.length-1)
   const result={...r,i,offset,share,x,y:range?96-85*(r.value-floor)/range:52,
    width:100*Math.abs(r.value)/max.value,
    color:r.color??(r.value<0?'var(--bad)':ink(i)),label:(props.format??display)(r.value)}
   offset+=share
   return result
 })
})
const display=numberFormat({maximumFractionDigits:2}).format
const current=computed(()=>data.value[index.value]??(props.kind==='line'?data.value.at(-1):undefined))
function pick(i:number){selected.value=selected.value===i?-1:i;emit('pick',i)}
</script>
<template>
  <ChartFrame v-if="data.length" v-slot="{table,wide}" :title="title">
    <div v-if="table" class="viz-values" :class="{wide}">
      <div v-for="r of data" :key="r.i"><span>{{ t(r.name) }}</span><b>{{ r.label }}</b><small v-if="r.detail">{{ r.detail }}</small></div>
    </div>
    <template v-else-if="kind==='line'">
      <svg viewBox="0 0 320 106" class="curve" role="img" :aria-label="title" @mouseleave="hover=-1">
        <path stroke="var(--line)" d="M8 11H312M8 53H312M8 96H312" />
        <polyline :points="data.map(r=>r.x+','+r.y).join(' ')" fill="none" stroke="var(--blue-ink)" stroke-width="2.4" />
        <line v-if="current" :x1="current.x" :x2="current.x" y1="8" y2="99" stroke="var(--mint)" stroke-dasharray="3 3" />
        <circle v-if="current" :cx="current.x" :cy="current.y" r="4" fill="var(--mint)" />
        <rect v-for="r in data" :key="r.i" :x="r.x-152/Math.max(1,data.length-1)" y="0" :width="304/Math.max(1,data.length-1)" height="104" fill="transparent" @pointermove="point($event,r.i)" @click="pick(r.i)" />
      </svg>
      <input :value="current?.i" :aria-label="title" type="range" min="0" :max="data.length-1" @input="selected=+($event.target as HTMLInputElement).value">
      <div class="ends"><small>{{ data[0]!.name }}</small><small>{{ data.at(-1)!.name }}</small></div>
    </template>
    <div v-else :class="{'viz-split':ring}">
      <svg v-if="ring" viewBox="0 0 200 200" class="ring" :class="{wide}" role="img" :aria-label="title" @mouseleave="hover=-1">
        <circle
          v-for="r in data" :key="r.i" cx="100" cy="100" r="77" :stroke="r.color" fill="none"
          :stroke-width="current?.i===r.i?37:30" :opacity="!current||current.i===r.i?1:.45" pathLength="100"
          :stroke-dasharray="r.share+' 100'" :stroke-dashoffset="-r.offset" transform="rotate(-90 100 100)"
          @pointermove="point($event,r.i)" @click="pick(r.i)"
        ><title>{{ t(r.name) }} · {{ r.label }}</title></circle>
        <text x="100" y="106" text-anchor="middle" fill="currentColor" font-size="18">{{ current?display(current.share)+' %':center??'100 %' }}</text>
      </svg>
      <div class="lanes" :class="{wide,tanks:kind==='tanks'}" @mouseleave="hover=-1">
        <button v-for="r of data" :key="r.i" type="button" :aria-pressed="current?.i===r.i" @click="pick(r.i)" @pointermove="point($event,r.i)" @blur="hover=-1">
          <span>
            <i v-if="ring" class="viz-key" :style="{background:r.color}" />
            <SectorIcon v-if="r.icon" :name="r.icon" />{{ t(r.name) }}
          </span>
          <b>{{ r.label }}</b>
          <span v-if="!ring" class="track" :class="{'viz-flow':kind==='flow'}"><i :style="{width:r.width+'%',background:r.color}" /></span>
        </button>
      </div>
    </div>
    <small v-if="!table" class="viz-hint"><template v-if="current">{{ t(current.name) }} · {{ current.label }} {{ current.detail }}</template></small>
    <small v-if="note" class="viz-hint">{{ note }}</small>
  </ChartFrame>
  <small v-else class="waiting"><svg viewBox="0 0 40 22" width="38" stroke="currentColor" fill="none" aria-hidden="true"><path d="M3 1v18h34M7 14l7-7 6 4 9-7" stroke-dasharray="3 2" /></svg>{{ title }} · {{ copy('No records','Bez záznamů') }}</small>
</template>
<style scoped>
.ring,.curve{display:block;width:100%;margin:auto;max-height:36vh}
.atlas-viz .curve{overflow:hidden}.ring{max-width:215px}.ring circle{cursor:pointer}
input{width:100%;accent-color:var(--mint);margin:0}
.ends{display:flex;justify-content:space-between}
.viz-values,.lanes{max-height:clamp(240px,45vh,510px);overflow:auto;scrollbar-width:thin}
.viz-values.wide,.lanes.wide{max-height:none;overflow:visible}
@container(min-width:660px){.ring.wide{max-width:340px}}
:root .atlas-viz .lanes button,.viz-values>div{box-sizing:border-box;display:grid;grid-template-columns:minmax(0,1fr) fit-content(59%);width:100%;align-items:center;text-align:left;gap:4px 8px;padding:6px 5px;border-bottom:1px solid var(--line)}
.lanes button>span:first-child{min-width:0}.lanes b,.viz-values b{text-align:right;font-size:13px}
.lanes button>span:first-child{display:flex;align-items:center;gap:5px}
.track,.viz-values small{grid-column:1/-1}
.track{display:block;height:6px;background:var(--line)}
.track i{display:block;height:100%}
:root .atlas-viz .tanks button{grid-template-columns:21px 1fr auto;min-height:55px}
.tanks .track{grid-column:1;grid-row:1;transform:rotate(-90deg);height:16px;width:36px;margin-left:-9px;overflow:hidden;border:1px solid var(--muted);border-radius:4px}
.viz-flow{clip-path:polygon(0 10%,97% 10%,97% 0,100% 50%,97% 100%,97% 90%,0 90%);height:9px}
.waiting{display:flex;align-items:center;gap:6px;color:var(--muted)}
@container(max-width:660px){.atlas-viz .viz-split:has(.lanes button:nth-child(5)){grid-template-columns:1fr}}
@media(prefers-reduced-motion:no-preference){:root:not(.still) .track i{transition:width .4s}}
</style>
