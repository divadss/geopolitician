<script setup lang="ts">
import { computed,ref,shallowRef,watch } from 'vue'
import { shapes } from './atlas-silhouette'
import { request,type AtlasCountry,type AtlasRegion } from './api'
import { mapAsset } from './map-assets'
import { numberFormat } from './format'
import { localTerritory as name } from './observer/place-names'
import { t } from './observer/locale'
import { tx } from './states/catalog'

const props=defineProps<{names:string[];country:string;atlas:AtlasCountry[];snapshot:string;scenario?:string;period:string}>()
type Row={id:string;extracted:number;exported:number;reserves:number;inventory:number
 sites?:{region:string;economic:number;output:number}[];flows?:{supplier:string;delivered:number;route:string}[]}
type Metric='extracted'|'exported'|'reserves'|'inventory'
const metric=ref<Metric>('extracted')
const opened=ref(false)
const material=ref(props.names[0]??'')
const focus=ref('')
const rows=shallowRef<Row[]>([])
const mode=ref('deposits')
const failed=ref(false)
const busy=ref(false)
const retry=ref(0)
const land=ref('')
const selected=ref('')
const zoom=ref(1)
const centre=ref({x:360,y:180})
const viewport=computed(()=>{
 const w=720/zoom.value,h=360/zoom.value
 return [Math.max(0,Math.min(720-w,centre.value.x-w/2)),Math.max(0,Math.min(360-h,centre.value.y-h/2)),w,h].join(' ')
})
function enlarge(d:{x:number;y:number;id:string}){
 selected.value=d.id;centre.value=d;zoom.value=Math.min(8,zoom.value*2)
}
watch([material,mode,focus],()=>zoom.value=1)
const shown=ref(10)
const tonnes=numberFormat({maximumSignificantDigits:4}).format
watch([opened,material,()=>props.scenario,()=>props.snapshot,()=>props.period,retry],async([open,ore,world,at],_,cleanup)=>{
  if(!open||!ore||!world) return
  const controller=new AbortController()
  const signal=controller.signal
  cleanup(()=>controller.abort())
  rows.value=[]
  selected.value=''
  failed.value=false
  busy.value=true
  try{
    const query=new URLSearchParams({mineral:ore})
    if(at) query.set('date',at)
    const [result,geo]=await Promise.all([
      request<{rows:Row[]}>('/'+encodeURIComponent(world)+'/minerals?'+query.toString(),{signal}),
      land.value?null:fetch(mapAsset('countries.geojson'),{signal}).then(r=>r.json()),
    ])
    if(signal.aborted) return
    if(geo) land.value=shapes(geo)
    rows.value=result.rows
  }catch{ if(!signal.aborted) failed.value=true }
  finally{ if(!signal.aborted) busy.value=false }
})
watch([mode,focus,material,metric],()=>{selected.value='';shown.value=10})
const places=computed(()=>new Map(props.atlas.flatMap(c=>[c,...c.regions]).map(p=>[p.id,p])))
function project(p:AtlasRegion){return {x:(180+p.longitude)*2,y:(90-p.latitude)*2}}
const dots=computed(()=>rows.value.flatMap(r=>(r.sites??[]).flatMap(s=>{
  const point=places.value.get(s.region)
  if(!point||s.economic<=0||focus.value&&focus.value!==r.id) return []
  return [{...project(point),id:s.region,amount:s.economic,label:name(s.region)+' · '+name(r.id)}]
})).sort((a,b)=>b.amount-a.amount))
const routes=computed(()=>rows.value.flatMap(r=>(r.flows??[]).flatMap(d=>{
  if(focus.value&&focus.value!==r.id&&focus.value!==d.supplier) return []
  const a=places.value.get(d.supplier),b=places.value.get(r.id)
  if(!a||!b) return []
  const from=project(a),to=project(b)
  const dx=to.x-from.x
  const end=to.x+(dx>360?-720:dx< -360?720:0)
  const path='M'+from.x+','+from.y+' Q'+(from.x+end)/2+','+Math.max(3,Math.min(from.y,to.y)-Math.abs(end-from.x)/5)+' '+end+','+to.y
  return [{path,offset:to.x-end,...to,amount:d.delivered,id:d.supplier+'-'+r.id,label:name(d.supplier)+' → '+name(r.id)}]
})).sort((a,b)=>b.amount-a.amount))
const lines=computed(()=>routes.value.slice(0,focus.value?200:32))
const ranking=computed(()=>rows.value.filter(r=>r[metric.value]>0).sort((a,b)=>b[metric.value]-a[metric.value]))
const items=computed(()=>mode.value==='deposits'?dots.value:routes.value)
const legend=computed(()=>items.value.find(item=>item.id===selected.value)??items.value[0])
const keys=computed(()=>rows.value.map(r=>r.id).sort((a,b)=>name(a).localeCompare(name(b))))
</script>

<template>
  <details class="mineral-atlas" @toggle="opened=($event.target as HTMLDetailsElement).open">
    <summary>{{ tx('World map and rankings','Mapa světa a žebříčky') }}</summary>
    <div v-if="opened" class="controls">
      <select v-model="material" :aria-label="tx('Mineral','Surovina')">
        <option v-for="ore in names" :key="ore" :value="ore">{{ t(ore) }}</option>
      </select>
      <select v-model="mode" :aria-label="tx('Map layer','Vrstva mapy')">
        <option value="deposits">{{ tx('Deposits','Ložiska') }}</option>
        <option value="flows">{{ tx('Trade flows','Obchodní toky') }}</option>
      </select>
      <select v-model="focus" :aria-label="tx('Map filter','Filtr mapy')">
        <option value="">{{ tx('Whole world','Celý svět') }}</option>
        <option v-for="id in keys" :key="id" :value="id">{{ name(id) }}</option>
      </select>
      <button type="button" class="state-text" @click="focus=country">{{ name(country) }}</button>
    </div>
    <p v-if="busy" role="status">{{ tx('Loading map…','Načítám mapu…') }}</p>
    <button v-else-if="failed" type="button" @click="retry++">{{ tx('Reload map','Znovu načíst mapu') }}</button>
    <template v-else-if="opened">
      <div v-if="mode==='deposits'">
        <button type="button" :disabled="zoom===1" @click="zoom=1">{{ tx('Whole world','Celý svět') }}</button>
        <select :aria-label="tx('Zoom to deposit','Přiblížit ložisko')" :value="selected" @change="enlarge(dots.find(d=>d.id===($event.target as HTMLSelectElement).value)!)">
          <option value="" disabled>{{ tx('Zoom to deposit','Přiblížit ložisko') }}</option><option v-for="d in dots" :key="d.id" :value="d.id">{{ d.label }}</option>
        </select>
      </div>
      <svg :viewBox="viewport" role="img" :aria-label="t(material)">
        <path :d="land" fill="#435563" fill-rule="evenodd" stroke="#1b2b35" stroke-width=".6" />
        <g v-if="mode==='deposits'">
          <circle
            v-for="(d,i) in dots" :key="i" :cx="d.x" :cy="d.y" :r="(4+10*Math.sqrt(d.amount/(dots[0]?.amount??1)))/zoom"
            :fill="d.id===legend?.id?'#fff':'#fac76e'" fill-opacity=".85" stroke="#4c3824" @click="enlarge(d)"
          >
            <title>{{ d.label }} · {{ tonnes(d.amount) }} t</title>
          </circle>
          <g v-if="zoom>1" fill="none" stroke="#262f39" stroke-width="1.4" style="pointer-events:none">
            <path v-for="d in dots" :key="d.id" :transform="'translate('+d.x+' '+d.y+') scale('+(1/zoom)+')'" d="M-4-4Q1-5 5 1L1-1 -4 5 -5 4 0-2Z" />
          </g>
        </g>
        <g v-else>
          <g
            v-for="d in lines" :key="d.id" :stroke="d.id===legend?.id?'#ffcd76':'#80d9cf'" fill="none"
            :stroke-width="1+4*Math.sqrt(d.amount/(lines[0]?.amount??1))" @click="selected=d.id"
          >
            <title>{{ d.label }} · {{ tonnes(d.amount) }} t</title>
            <path :d="d.path" /><path v-if="d.offset" :d="d.path" :transform="'translate('+d.offset+' 0)'" />
            <circle :cx="d.x" :cy="d.y" r="3" fill="#162834" />
          </g>
        </g>
      </svg>
      <small>{{ mode==='deposits'?tx('Circle size shows recoverable reserves.','Velikost bodu vyjadřuje vytěžitelné zásoby.'):tx('The circle marks the buyer. Line width shows the volume delivered.','Kruh označuje odběratele. Tloušťka čáry vyjadřuje objem dodávky.') }}</small>
      <small v-if="mode==='flows'&&lines.length<routes.length">{{ tx('Largest flows shown','Zobrazeny největší toky') }} · {{ lines.length }} / {{ routes.length }}</small>
      <p v-if="legend">{{ legend.label }} · <b>{{ tonnes(legend.amount) }} t</b></p>
      <p v-else>{{ tx('No activity in this selection','Pro tento výběr nejsou záznamy') }}</p>
      <select v-model="metric" :aria-label="tx('World ranking','Světový žebříček')">
        <option value="extracted">{{ tx('Monthly extraction','Měsíční těžba') }}</option>
        <option value="exported">{{ tx('Monthly exports','Měsíční vývoz') }}</option>
        <option value="reserves">{{ tx('Recoverable reserves','Vytěžitelné zásoby') }}</option>
        <option value="inventory">{{ tx('Stored material','Skladové zásoby') }}</option>
      </select>
      <ol>
        <li v-for="(r,i) in ranking.slice(0,shown)" :key="r.id">
          <button type="button" :aria-pressed="focus===r.id" @click="focus=focus===r.id?'':r.id">
            <span>{{ i+1 }}. {{ name(r.id) }}</span><b>{{ tonnes(r[metric]) }} t</b>
          </button>
        </li>
      </ol>
      <button v-if="ranking.length>10" class="state-text" type="button" @click="shown=shown===10?ranking.length:10">{{ shown===10?tx('Show all','Zobrazit vše'):tx('Show top ten','Prvních deset') }}</button>
    </template>
  </details>
</template>

<style scoped>
.mineral-atlas{margin:8px 0 12px;min-width:0}
summary{cursor:pointer;font-weight:600}
.controls{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:6px;margin:10px 0}
.mineral-atlas select{width:100%;min-width:0;box-sizing:border-box;font:inherit;color:inherit;background:var(--panel,#182633);border:1px solid var(--line);padding:7px}
svg{display:block;width:100%;background:#10232f}
svg g{cursor:pointer}
small{display:block;margin:6px 0;color:var(--muted)}
ol{padding:0;list-style:none;max-height:300px;overflow:auto}
li button{width:100%;box-sizing:border-box;display:flex;justify-content:space-between;text-align:left;gap:8px;font:inherit;color:inherit;padding:6px;background:transparent;border:0;border-bottom:1px solid var(--line);cursor:pointer}
li b{white-space:nowrap;font-variant-numeric:tabular-nums}
li button:hover,li button[aria-pressed=true]{color:var(--mint)}
</style>
