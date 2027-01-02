<script setup lang="ts">
import {computed,ref,shallowRef,watch} from 'vue'
import {request,type AtlasCountry} from './api'
import {mapAsset} from './map-assets'
import {shapes} from './atlas-silhouette'
import {controlPercent,durationLabel,numberFormat,percentLabel as pct} from './format'
import {localTerritory as name} from './observer/place-names'
import {tx} from './states/catalog'
import {valueRanks} from './value-ranking'

const props=defineProps<{country:string;region?:string;atlas:AtlasCountry[];snapshot:string;scenario?:string;period:string}>()
type Ledger={opening:number;produced:number;used:number;demand:number;imports:number;exports:number;closing:number;price:number;coverage:number;storageLoss?:number
  deliveries:{supplier:string;delivered:number}[]}
type Month={date:string;food:number;demand:number;fish:number;logs:number;forest:number;stock:number;volume:number}
type Report={
  timber:Ledger;nitrogen:Ledger;feed:Ledger;history:Month[];balance:number;stock:number;storage:number;reserve:number
  consumption:number;cropOutput:number;animalOutput:number;fishOutput:number;catch:number;fishJobs:number;fishValue:number
  water:number;pumping:number;foodImportShare:number;feedImportShare:number;timberImportShare:number;fertiliserImportShare:number
  forest:number;volume:number;growth:number;damage:number;millCapacity:number;sawn:number;pulp:number;paper:number;recycled:number
  fuelwood:number;bioenergy:number;concessions:number;farmJobsLost:number;protests:number;emergency:boolean
}
type District={
  id:string;irrigationShortage?:number;harvest:number;damage:number;hazard?:string;planted:number;cleared:number;carbonChange:number;illegal:number;fishTonnes:number;fishingStock:number;need:number
  land:{area:number;fields:number;permanent:number;pasture:number;woods:number;built:number;protected:number;young:number;fertility:number
    salt:number;erosion:number;irrigation:number;water:number;pumping:number;farmWaterStress:number}
  farm:{machinery:number;seed:number;skills:number;age:number;labour:number;credit:number;debt:number;failures:number;protest:number;herd:number;affectedJobs?:number
    recovery:number;cost:number;gate:number;damage:number;storage:number;storageQuality:number;crops:number;animals:number;fish:number}
}
type Metric='irrigation'|'waterStress'|'farmJobsLost'|'output'|'productivity'|'fertility'|'cover'|'clearing'|'balance'|'stock'|'logs'|'fishing'|'exports'|'foodExports'
type Row=Partial<Record<Metric,number|null>>&{id:string}
type View={date:string;report?:Report;rows:Row[];districts:District[]}
const fmt=numberFormat({maximumSignificantDigits:4}).format
const data=shallowRef<View>()
const report=computed(()=>data.value?.report)
const opened=ref(false)
const retry=ref(0)
const failed=ref(false)
const mapError=ref(false)
const selected=ref('')
const focus=ref('')
const land=ref('')
const layer=ref<Metric>('balance')
const showAll=ref(false)
const metric=ref<'food'|'stock'|'fish'|'forest'|'volume'|'logs'>('food')
watch([opened,()=>props.scenario,()=>props.country,()=>props.snapshot,()=>props.period,retry],async([open,world,country,at],_,cleanup)=>{
  if(!open||!world)return
  const ctl=new AbortController()
  const signal=ctl.signal
  cleanup(()=>ctl.abort())
  failed.value=false
  data.value=undefined
  const query=new URLSearchParams({country})
  if(at)query.set('date',at)
  try {
    const view=await request<View>('/'+encodeURIComponent(world)+'/rural?'+query,{signal})
    if(!signal.aborted)data.value=view
  } catch { if(!signal.aborted)failed.value=true }
})
watch([()=>props.region,()=>props.country],()=>{selected.value=props.region??''},{immediate:true})
const districts=computed(()=>data.value?.districts??[])
const district=computed(()=>districts.value.find(d=>d.id===selected.value)??districts.value[0])
// In older reports a positive national figure has no district breakdown.
const localJobs=computed(()=>{
  const count=district.value?.farm.affectedJobs
  if(count!=null)return count
  if(report.value?.farmJobsLost===0||districts.value.some(d=>d.farm.affectedJobs!=null))return 0
  return undefined
})
const equipped=computed(()=>districts.value.reduce((sum,d)=>sum+d.land.fields*d.land.irrigation,0))
const worldMap=ref(false)
watch([worldMap,opened,retry],async([expanded,open],_,cleanup)=>{
  if(!open||!expanded||land.value)return
  const ctl=new AbortController()
  cleanup(()=>ctl.abort())
  mapError.value=false
  try {
    const geo=await (await fetch(mapAsset('countries.geojson'),{signal:ctl.signal})).json()
    if(!ctl.signal.aborted)land.value=shapes(geo)
  } catch { if(!ctl.signal.aborted)mapError.value=true }
})
const metrics=computed<Record<Metric,string>>(()=>({
  balance:tx('Food self-sufficiency','Potravinová soběstačnost'),stock:tx('Days of food','Dní zásob potravin'),
  output:tx('Food production','Produkce potravin'),productivity:tx('Crops per 1,000 ha','Rostlinná produkce na 1 000 ha'),
  fertility:tx('Soil fertility','Úrodnost půdy'),cover:tx('Forest cover','Lesnatost'),clearing:tx('Net loss of forest since opening','Čistý úbytek lesa od začátku'),
  irrigation:tx('Fields equipped for irrigation','Pole vybavená závlahami'),
  waterStress:tx('Water stress on cropland','Nedostatek vody na polích'),
  farmJobsLost:tx('Farm jobs affected by failures','Pracovní místa dotčená úpadky farem'),
  logs:tx('Roundwood production','Produkce kulatiny'),fishing:tx('Fish production','Produkce ryb'),
  foodExports:tx('Food exports','Vývoz potravin'),exports:tx('Roundwood exports','Vývoz kulatiny'),
}))
function amount(v:number){
  switch(layer.value){
    case 'balance':return pct(v)
    case 'cover': case 'irrigation': case 'waterStress':return v>0&&v<.0001?'< '+pct(.0001):controlPercent(v)
    case 'farmJobsLost':return v>0&&v<.5?'< 1':fmt(Math.round(v))
    case 'stock':return fmt(v*30)+' '+tx('days','dní')
    case 'clearing':return fmt(v)+' ha'
    case 'exports': case 'logs':return fmt(v)+' m³'
    case 'fishing':return fmt(v)+' t'
    default:return fmt(v)
  }
}
watch([layer,()=>props.country],()=>{focus.value='';showAll.value=false})
const adverse=computed(()=>layer.value==='waterStress'||layer.value==='farmJobsLost')
const ranking=computed(()=>valueRanks(data.value?.rows??[],row=>row[layer.value],amount,adverse.value))
const places=computed(()=>new Map(props.atlas.map(c=>[c.id,c])))
const current=computed(()=>ranking.value.find(r=>r.id===(focus.value||props.country)))
const dots=computed(()=>ranking.value.flatMap(row=>{
  const loc=places.value.get(row.id)
  if(!loc)return []
  const size=row.rank==null?2:2+5*(1-(row.rank-1)/ranking.value.length)
  const colour=row.rank==null?'#9aafb9':adverse.value?'#ff9576':'#82d6b7'
  return [{...row,x:2*(180+loc.longitude),y:2*(90-loc.latitude),size,colour}]
}).reverse())
const selectedDot=computed(()=>dots.value.find(d=>d.id===current.value?.id))
const goods=computed(()=>{
  const a=report.value
  return a?[
    {label:tx('Nitrogen','Dusík'),unit:'t',ledger:a.nitrogen,share:a.fertiliserImportShare},
    {label:tx('Feed grain','Krmné obilí'),unit:'kt',ledger:a.feed,share:a.feedImportShare},
    {label:tx('Roundwood','Kulatina'),unit:'m³',ledger:a.timber,share:a.timberImportShare},
  ]:[]
})
const history=computed(()=>report.value?.history??[])
const trend=computed(()=>history.value.map(m=>m[metric.value]))
const max=computed(()=>Math.max(.0000001,...trend.value,...(metric.value==='food'?history.value.map(m=>m.demand):[])))
const bars=computed(()=>{
  const d=district.value
  if(!d)return []
  const a=d.land
  return [
    {label:tx('Cropland','Pole a sady'),ha:a.fields,colour:'#d9ac54'},
    {label:tx('Pasture','Pastviny'),ha:a.pasture,colour:'#a6c38c'},
    {label:tx('Forest','Les'),ha:a.woods,colour:'#398269'},
    {label:tx('Built-up','Zástavba'),ha:a.built,colour:'#c08476'},
    {label:tx('Other','Ostatní'),ha:Math.max(0,a.area-a.fields-a.pasture-a.woods-a.built),colour:'#85949e'},
  ]
})
const risks=computed(()=>{
  const a=report.value
  if(!a)return []
  return [
    a.emergency?tx('Emergency measures active','Platí krizová opatření'):null,
    a.stock<.66&&a.balance<1?tx('Low food stocks','Nízké zásoby potravin'):null,
    a.protests>.2?tx('Farm protests','Protesty zemědělců'):null,
    ...goods.value.filter(g=>g.ledger.coverage<.95).map(g=>g.label+' · '+pct(g.ledger.coverage)+' '+tx('of needs met','pokrytí potřeby')),
  ].filter(Boolean)
})
</script>

<template>
  <details class="rural" @toggle="opened=($event.target as HTMLDetailsElement).open">
    <summary>{{ tx('Agriculture, fisheries and forests','Zemědělství, rybolov a lesy') }}</summary>
    <p v-if="failed" role="alert">{{ tx('Report unavailable','Přehled není dostupný') }} <button type="button" @click="retry++">{{ tx('Retry','Zkusit znovu') }}</button></p>
    <p v-else-if="!data" role="status">{{ tx('Loading accounts…','Načítám bilanci…') }}</p>
    <p v-else-if="!report">{{ tx('No month closed yet.','Žádný uzavřený měsíc.') }}</p>
    <div v-else class="rural-body">
      <dl class="headline">
        <div><dt>{{ tx('Self-sufficiency','Soběstačnost') }}</dt><dd>{{ pct(report.balance) }}</dd></div>
        <div><dt>{{ tx('Days of food','Dní zásob') }}</dt><dd>{{ fmt(report.stock*30) }}</dd></div>
        <div><dt>{{ tx('Import share','Podíl dovozu') }}</dt><dd>{{ pct(report.foodImportShare) }}</dd></div>
      </dl>
      <small>{{ tx('Production / needs','Produkce vůči potřebě') }} · {{ durationLabel(Math.min(12,history.length),'month') }} · {{ data.date }}</small>
      <ul v-if="risks.length" class="alerts"><li v-for="risk in risks" :key="String(risk)">{{ risk }}</li></ul>
      <label>{{ tx('Monthly history','Měsíční vývoj') }}
        <select v-model="metric">
          <option value="food">{{ tx('Food and demand','Produkce a potřeba jídla') }}</option>
          <option value="stock">{{ tx('Food stocks','Zásoby potravin') }}</option>
          <option value="fish">{{ metrics.fishing }} (t)</option>
          <option value="logs">{{ metrics.logs }} (m³)</option>
          <option value="forest">{{ tx('Forest area','Plocha lesů') }} (ha)</option>
          <option value="volume">{{ tx('Standing volume','Zásoba dříví v lese') }} (m³)</option>
        </select>
      </label>
      <details v-if="history.length">
        <summary>{{ tx('Seasonal calendar','Sezónní kalendář') }}</summary>
        <div class="crop-calendar">
          <div v-for="m of history.slice(-12)" :key="m.date">
            <time>{{ m.date.slice(0,7) }}</time>
            <meter min="0" :max="Math.max(1,m.food,m.demand)" :value="m.food" :aria-label="tx('Food production','Výroba potravin')" />
            <strong :class="m.food<m.demand?'decline':'growth'">{{ fmt(m.food) }} / {{ fmt(m.demand) }}</strong>
          </div>
        </div>
        <small>{{ tx('Food production / demand by settled month','Výroba potravin a poptávka po uzavřených měsících') }}</small>
      </details>
      <p v-if="trend.length < 2" class="folio-note">{{ tx("Trend starts with the second monthly report","Vývoj se zobrazí po druhé měsíční uzávěrce") }} · {{ fmt(trend[0]??0) }}</p>
      <svg v-else viewBox="0 0 300 65" class="history" role="img" :aria-label="tx('Monthly values','Měsíční hodnoty')">
        <g v-for="(v,i) in trend" :key="i">
          <rect :x="300*i/trend.length+1" :width="Math.min(22,300/trend.length-2)" :y="64-61*v/max" :height="61*v/max" fill="#65bfa1">
            <title>{{ history[i]?.date }} · {{ fmt(v) }}</title>
          </rect>
          <path v-if="metric==='food'" :d="'M'+300*i/trend.length+','+(64-61*(history[i]?.demand??0)/max)+'h'+300/trend.length" stroke="#f4cb73" stroke-width="1.5" />
        </g>
      </svg>
      <small v-if="trend.length>1">{{ history[0]?.date }} · {{ fmt(trend[0]??0) }} → {{ history.at(-1)?.date }} · {{ fmt(trend.at(-1)??0) }}
        <template v-if="metric==='food'"> · {{ tx('Demand in gold','Žlutě potřeba') }} {{ fmt(history.at(-1)?.demand??0) }}</template>
      </small>
      <dl>
        <div><dt>{{ tx('Crops','Rostlinná produkce') }}</dt><dd>{{ fmt(report.cropOutput) }}</dd></div>
        <div><dt>{{ tx('Livestock','Živočišná produkce') }}</dt><dd>{{ fmt(report.animalOutput) }}</dd></div>
        <div><dt>{{ tx('Fish in food supply','Ryby v potravinách') }}</dt><dd>{{ fmt(report.fishOutput) }}</dd></div>
        <div><dt>{{ tx('Food consumed / need','Spotřeba / potřeba') }}</dt><dd>{{ fmt(report.consumption) }} / {{ fmt(history.at(-1)?.demand??0) }}</dd></div>
        <div><dt>{{ tx('Reserved / storage capacity','Rezerva / kapacita skladů') }}</dt><dd>{{ fmt(report.reserve) }} / {{ fmt(report.storage) }}</dd></div>
      </dl>
      <details>
        <summary>{{ tx('Farm inputs and trade','Vstupy a obchod') }}</summary>
        <dl>
          <div><dt>{{ metrics.irrigation }}</dt><dd>{{ fmt(equipped) }} ha</dd></div>
          <div><dt>{{ tx('Water use','Odběr vody') }}</dt><dd>{{ fmt(report.water) }} m³</dd></div>
          <div><dt>{{ tx('Pumping','Čerpání vody') }}</dt><dd>{{ fmt(report.pumping*1000) }} GWh</dd></div>
          <div><dt>{{ metrics.farmJobsLost }}</dt><dd>{{ fmt(Math.round(report.farmJobsLost)) }}</dd></div>
          <div><dt>{{ tx('Farm protest pressure','Tlak zemědělských protestů') }}</dt><dd>{{ pct(report.protests) }}</dd></div>
        </dl>
        <div v-for="g in goods" :key="g.label" class="book">
          <strong>{{ g.label }} · {{ pct(g.ledger.coverage) }} {{ tx('of needs met','pokrytí potřeby') }}</strong>
          <dl>
            <div><dt>{{ tx('Production / use','Výroba / spotřeba') }} ({{ g.unit }})</dt><dd>{{ fmt(g.ledger.produced) }} / {{ fmt(g.ledger.used) }}</dd></div>
            <div><dt>{{ tx('Imports / exports','Dovoz / vývoz') }} ({{ g.unit }})</dt><dd>{{ fmt(g.ledger.imports) }} / {{ fmt(g.ledger.exports) }}</dd></div>
            <div><dt>{{ tx('Opening / closing stock','Počáteční / konečná zásoba') }} ({{ g.unit }})</dt><dd>{{ fmt(g.ledger.opening) }} / {{ fmt(g.ledger.closing) }}</dd></div>
            <div v-if="g.ledger.storageLoss"><dt>{{ tx('Storage losses','Ztráty při skladování') }}</dt><dd>{{ fmt(g.ledger.storageLoss) }} {{ g.unit }}</dd></div>
            <div><dt>{{ tx('Price index','Cenový index') }}</dt><dd>{{ fmt(100*g.ledger.price) }}</dd></div>
            <div><dt>{{ tx('Import dependence','Dovozní závislost') }}</dt><dd>{{ pct(g.share) }}</dd></div>
          </dl>
          <small v-for="f in g.ledger.deliveries.filter(s=>s.delivered>0)" :key="f.supplier">{{ name(f.supplier) }} · {{ fmt(f.delivered) }} {{ g.unit }}</small>
        </div>
      </details>
      <details>
        <summary>{{ tx('Forestry, wood processing and fisheries','Lesnictví, zpracování dřeva a rybolov') }}</summary>
        <dl>
          <div><dt>{{ tx('Forest','Lesy') }}</dt><dd>{{ fmt(report.forest) }} ha</dd></div>
          <div><dt>{{ tx('Standing volume','Zásoba dříví v lese') }}</dt><dd>{{ fmt(report.volume) }} m³</dd></div>
          <div><dt>{{ tx('Growth / damage','Přírůst / škody') }}</dt><dd>{{ fmt(report.growth) }} / {{ fmt(report.damage) }} m³</dd></div>
          <div><dt>{{ tx('Fuelwood','Palivové dříví') }}</dt><dd>{{ fmt(report.fuelwood) }} m³</dd></div>
          <div><dt>{{ tx('Processing capacity','Zpracovatelská kapacita') }}</dt><dd>{{ fmt(report.millCapacity) }} m³</dd></div>
          <div><dt>{{ tx('Forestry fees','Lesní poplatky') }}</dt><dd>{{ fmt(report.concessions) }} {{ tx('M USD','mil. USD') }}</dd></div>
          <div><dt>{{ tx('Sawn wood','Řezivo') }}</dt><dd>{{ fmt(report.sawn) }} m³</dd></div>
          <div><dt>{{ tx('Pulp / paper','Buničina / papír') }}</dt><dd>{{ fmt(report.pulp) }} / {{ fmt(report.paper) }} t</dd></div>
          <div><dt>{{ tx('Recovered fibre','Recyklovaná vlákna') }}</dt><dd>{{ fmt(report.recycled) }} t</dd></div>
          <div><dt>{{ tx('Biomass energy','Energie biomasy') }}</dt><dd>{{ fmt(report.bioenergy*1000) }} GWh</dd></div>
          <div><dt>{{ metrics.fishing }}</dt><dd>{{ fmt(report.catch) }} t</dd></div>
          <div><dt>{{ tx('Fishing jobs','Pracovní místa v rybolovu') }}</dt><dd>{{ fmt(Math.round(report.fishJobs)) }}</dd></div>
        </dl>
      </details>
      <details v-if="district">
        <summary>{{ tx('Land use by region','Využití půdy podle regionu') }}</summary>
        <label>{{ tx('District','Oblast') }}
          <select :value="district.id" @change="selected=($event.target as HTMLSelectElement).value">
            <option v-for="d in districts" :key="d.id" :value="d.id">{{ name(d.id) }}</option>
          </select>
        </label>
        <div class="strip" aria-hidden="true">
          <span v-for="b in bars" :key="b.label" :style="{background:b.colour,flexGrow:b.ha}" />
        </div>
        <dl>
          <div v-for="b in bars" :key="b.label"><dt><i :style="{background:b.colour}" /> {{ b.label }}</dt><dd>{{ fmt(b.ha) }} ha</dd></div>
          <div><dt>{{ tx('Permanent crops','Trvalé kultury') }}</dt><dd>{{ fmt(district.land.permanent) }} ha</dd></div>
          <div><dt>{{ metrics.fertility }}</dt><dd>{{ fmt(district.land.fertility) }}</dd></div>
          <div><dt>{{ tx('Erosion / salinity','Eroze / zasolení') }}</dt><dd>{{ pct(district.land.erosion) }} / {{ pct(district.land.salt) }}</dd></div>
          <div><dt>{{ metrics.irrigation }}</dt><dd>{{ fmt(district.land.fields*district.land.irrigation) }} ha · {{ pct(district.land.irrigation) }}</dd></div>
          <div v-if="district.land.fields>0"><dt>{{ metrics.waterStress }}</dt><dd>{{ pct(district.land.farmWaterStress) }}</dd></div>
          <div v-if="district.land.irrigation>0&&district.irrigationShortage!=null"><dt>{{ tx('Irrigation shortfall','Nepokrytá potřeba závlah') }}</dt><dd>{{ pct(district.irrigationShortage) }}</dd></div>
          <div><dt>{{ tx('Water use','Odběr vody') }}</dt><dd>{{ fmt(district.land.water) }} m³</dd></div>
          <div><dt>{{ tx('Pumping','Čerpání vody') }}</dt><dd>{{ fmt(district.land.pumping*1000) }} GWh</dd></div>
          <div><dt>{{ tx('Protected forest','Chráněný les') }}</dt><dd>{{ fmt(district.land.protected) }} ha</dd></div>
          <div><dt>{{ tx('Planted / cleared','Zalesněno / odlesněno') }}</dt><dd>{{ fmt(district.planted) }} / {{ fmt(district.cleared) }} ha</dd></div>
          <div><dt>{{ tx('Timber harvest / of which illegal','Těžba / z toho nelegální') }}</dt><dd>{{ fmt(district.harvest) }} / {{ fmt(district.illegal) }} m³</dd></div>
          <div><dt>{{ tx('Carbon change','Změna zásob uhlíku') }}</dt><dd>{{ fmt(district.carbonChange) }} t C</dd></div>
          <div><dt>{{ tx('Mechanisation','Mechanizace') }}</dt><dd>{{ pct(district.farm.machinery) }}</dd></div>
          <div><dt>{{ tx('Available labour','Dostupnost pracovníků') }}</dt><dd>{{ pct(district.farm.labour) }}</dd></div>
          <div><dt>{{ tx('Costs / farm-gate prices','Náklady / výkupní ceny') }}</dt><dd>{{ fmt(100*district.farm.cost) }} / {{ fmt(100*district.farm.gate) }}</dd></div>
          <div><dt>{{ tx('Herd index','Index stavu stád') }}</dt><dd>{{ fmt(100*district.farm.herd) }}</dd></div>
          <div><dt>{{ tx('Debt pressure','Dluhová zátěž') }}</dt><dd>{{ pct(district.farm.debt) }}</dd></div>
          <div><dt>{{ tx('Farms in distress','Farmy v potížích') }}</dt><dd>{{ pct(district.farm.failures) }}</dd></div>
          <div v-if="localJobs!=null"><dt>{{ tx('Local jobs affected','Dotčená pracovní místa v regionu') }}</dt><dd>{{ fmt(Math.round(localJobs)) }}</dd></div>
          <div><dt>{{ tx('Damage on farms','Škody na farmách') }}</dt><dd>{{ pct(district.farm.damage) }}</dd></div>
          <div v-if="district.fishTonnes>0"><dt>{{ metrics.fishing }}</dt><dd>{{ fmt(district.fishTonnes) }} t</dd></div>
        </dl>
        <p v-if="district.hazard" class="alerts">{{ district.hazard==='fire'?tx('Fire','Požár'):district.hazard==='wind'?tx('Windthrow','Polomy'):tx('Pests','Škůdci') }} · {{ fmt(district.damage) }} m³</p>
      </details>
      <details class="rural-map" @toggle="worldMap=($event.target as HTMLDetailsElement).open">
        <summary>{{ tx('Compare countries','Porovnat země') }}</summary>
        <label>{{ tx('Indicator','Ukazatel') }}
          <select v-model="layer">
            <option v-for="(title,key) in metrics" :key="key" :value="key">{{ title }}</option>
          </select>
        </label>
        <small>{{ ['output','logs','fishing','productivity','balance'].includes(layer)?tx('Last 12 closed months or available history','Posledních 12 uzavřených měsíců nebo dostupná historie'):tx('Latest closed month','Poslední uzavřený měsíc') }}</small>
        <svg v-if="land" viewBox="0 0 720 360" role="img" :aria-label="metrics[layer]">
          <path :d="land" fill="#435a65" fill-rule="evenodd" stroke="#273d47" stroke-width=".6" />
          <circle
            v-for="p in dots" :key="p.id" :cx="p.x" :cy="p.y" :r="p.size"
            :fill="p.colour" stroke="#10252e" stroke-width=".8" @click="focus=p.id"
          >
            <title>{{ name(p.id) }} · {{ p.label }}</title>
          </circle>
          <circle
            v-if="selectedDot" :cx="selectedDot.x" :cy="selectedDot.y" r="10"
            fill="none" stroke="#ffd581" stroke-width="3" pointer-events="none" aria-hidden="true"
          />
        </svg>
        <p v-if="mapError" role="alert">{{ tx('Map unavailable','Mapa není dostupná') }} <button type="button" @click="retry++">{{ tx('Retry','Zkusit znovu') }}</button></p>
        <small v-if="land">
          {{ tx('Larger dots indicate a higher rank.','Větší bod znamená vyšší pořadí.') }}
          <span v-if="adverse">{{ tx('Grey dots show zero.','Šedé body označují nulu.') }}</span>
          {{ tx('The gold ring marks the selection.','Zlatý kroužek označuje výběr.') }}
        </small>
        <p v-if="current" aria-live="polite"><span v-if="current.rank">{{ current.rank }}. </span>{{ name(current.id) }} · {{ current.label }}</p>
        <p v-else-if="data" aria-live="polite">{{ name(focus||country) }} · {{ tx('No data','Bez údajů') }}</p>
        <ol>
          <li v-for="row in ranking.slice(0,showAll?ranking.length:10)" :key="row.id">
            <button type="button" :aria-pressed="current?.id===row.id" @click="focus=row.id">
              <span><template v-if="row.rank">{{ row.rank }}. </template>{{ name(row.id) }}</span><b>{{ row.label }}</b>
            </button>
          </li>
        </ol>
        <button v-if="ranking.length>10" type="button" class="state-text" @click="showAll=!showAll">{{ showAll?tx('Top ten','Prvních deset'):tx('Show all','Zobrazit vše') }}</button>
      </details>
    </div>
  </details>
</template>

<style scoped>
.crop-calendar{display:grid;grid-template-columns:repeat(auto-fit,minmax(115px,1fr));gap:7px}.crop-calendar div{padding:6px;border:1px solid var(--line);font-size:13px}.crop-calendar meter{width:100%;display:block}
.rural,.rural-body,.rural details{min-width:0;overflow-wrap:anywhere}
.rural-body{font-variant-numeric:tabular-nums;padding:.5rem 0}
summary{cursor:pointer;font-weight:600}
dl,dd,ol{margin:0}
dl>div{display:flex;justify-content:space-between;align-items:baseline;gap:.45rem;padding:.32rem 0;border-bottom:1px solid var(--line)}
dd{text-align:right;font-weight:600}
.headline{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.5rem}
.headline>div{display:grid;align-content:space-between;font-size:.92em}
.headline dd{text-align:left;font-size:1.16em;color:var(--mint)}
small{display:block;color:var(--muted);margin:.5rem 0}
.alerts{color:var(--gold);padding-left:1rem}
label{display:block;margin:.6rem 0}
select{display:block;box-sizing:border-box;width:100%;font:inherit;margin-top:.3rem;color:inherit;border:1px solid var(--line);background:var(--panel,#182633);padding:.45rem}
.book{padding-top:.8rem}
.strip{display:flex;height:12px;margin:.6rem 0}
i{display:inline-block;width:.65em;height:.65em}
svg{display:block;width:100%;background:#10232f}
circle{cursor:pointer}
ol{list-style:none;padding:0;max-height:17rem;overflow:auto}
li button{display:flex;gap:.5rem;align-items:baseline;justify-content:space-between;text-align:left;width:100%;font:inherit;color:inherit;border:0;border-bottom:1px solid var(--line);background:transparent;padding:.42rem;cursor:pointer}
li button[aria-pressed=true],li button:hover{color:var(--mint)}
</style>
