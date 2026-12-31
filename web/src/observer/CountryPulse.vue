<script setup lang="ts">
import InsetAtlas from '../InsetAtlas.vue'
import { nationalSeats, type seatIndex } from '../capital-places'
import {localPlace} from './place-names'
import {watch,shallowRef} from 'vue'
import { copy,localList } from '../folio'
import CountryCompare from './CountryCompare.vue'
import { budgetTotals } from '../budget'
import { computed, ref } from 'vue'
import { numberFormat, periodLabel, dateFormat } from '../format'
import { type Country, type World, type WorldEvent } from '../api'
import type { Pulse } from './atlas'
import { indicators, formatValue, type Indicator, type RankedCountry } from '../rankings'
import TerritoryIcon from '../TerritoryIcon.vue'
import Spark from './AtlasSpark.vue'
import { displayCountry, currency, priority, concerns } from './preferences'
import { t } from './locale'
const props = defineProps<{ country:Country; membershipError?:boolean; profile?:import('../api').TerritoryProfile; rows:RankedCountry[]; comparisons?: Pulse['comparisons']; world:World }>()
defineEmits<{ memberships:[]; budget:[]; trend:[key:Indicator]; story:[item:WorldEvent] }>()
declare const __ATLAS_SEATS__: ReturnType<typeof seatIndex>
const seats = __ATLAS_SEATS__
const capital = computed(() => nationalSeats(seats, props.country.id, props.country.regions).map(localPlace).join(' · '))
const memberships = computed(() => props.profile?.organizations?.filter(org => org.active !== false))
type Visit={key:string;date:string;values:Partial<Record<Indicator,number>>}
const visits=localList<Visit>('visits')
const prior=shallowRef<Visit>()
let seen=''
const trendsOpen = ref(false)
const budgetOpen = ref(false)
const row = computed(()=>props.rows.find(r=>r.id===props.country.id))
function relativeChange(values: (number | null | undefined)[], dates: string[], months: number) {
  const current = values.at(-1)
  const last = dates.at(-1)
  if (current == null || !last) return null
  const month = (day: string) => Number(day.slice(0,4)) * 12 + Number(day.slice(5,7))
  const prior = values[dates.findIndex(day => month(last) - month(day) === months)]
  return prior == null || prior <= 0 ? null : current / prior - 1
}
const cards = computed(()=>{
  const r=row.value
  if (!r) return []
  const keys:Indicator[]=['gdp','population','perCapita','employment','debt','support']
  const dates = r.history.map(h => h.published)
  return keys.flatMap(k=>{
    const current = r[k]
    if(current==null) return []
    const series = r.history.map(h=>{
      switch(k) {
        case 'gdp': return h.nominalOutputUsd*12
        case 'perCapita': return h.nominalOutputUsd*12e6/Math.max(1,h.population)
        case 'debt': return h.debtUsd
        case 'employment': return h.employment
        case 'support': return h.support
        default:return h.population
      }
    })
    const line = series.filter((v):v is number=>v!=null)
    const comparison = props.comparisons?.[k]
    // Match the server's competition ranks (ties share a place) without
    // sorting the whole table for each of the six indicators.
    let rank = (comparison?.higher ?? 0) + 1
    let count = comparison?.count ?? 0
    if (!comparison) for (const other of props.rows) {
      const value = other[k]
      if (value == null) continue
      count++
      if (value > current) rank++
    }
    const monthly = relativeChange(series, dates, 1)
    const yearly = relativeChange(series, dates, 12)
    return [{ k,line,rank,count,monthly,yearly,label:indicators[k][0],value: k==='gdp'||k==='debt'||k==='perCapita'
      ?currency(current*(k==='perCapita'?1:1e6),props.world.countries):formatValue(r,k) }]
  })
})
const hasMonth = computed(() => cards.value.some(c => c.monthly != null))
watch(cards,list=>{
  if(!list.length||props.world.historical)return
  const key=props.world.branchId+'/'+props.country.id
  if(seen!==key){seen=key;prior.value=visits.value.find(r=>r.key===key&&r.date<=props.world.date)}
  const values=Object.fromEntries(list.map(c=>[c.k,row.value![c.k]]))
  const last=visits.value.find(r=>r.key===key)
  if(last?.date===props.world.date && list.every(c=>last.values[c.k]===values[c.k]))return
  visits.value=[{key,date:props.world.date,values},...visits.value.filter(r=>r.key!==key)].slice(0,320)
},{immediate:true})
const changes=computed(()=>cards.value.flatMap(({k,label})=>{
  const before=prior.value?.values[k],current=row.value?.[k]
  return before&&current!=null&&before!==current?[{k,label,diff:(current-before)/Math.abs(before)}]:[]
}))
const advantages: Partial<Record<Indicator,string>> = {
  corruption:'Relatively low corruption', waterStress:'Relatively low water stress', foodShortfall:'Relatively small food shortfall',
}
const strengths = computed(()=>{
  const r=row.value
  if(!r) return []
  const keys:Indicator[]=['growth','employment','education','health','stability','energy','satisfaction','foodShortfall','waterStress','livingStandard','corruption']
  const scores=keys.flatMap(k=>{
    if (r[k] == null) return []
    const lower=['foodShortfall','waterStress','corruption'].includes(k)
    const comparison = props.comparisons?.[k]
    if (comparison) {
      const direction = lower ? -1 : 1
      return comparison.count < 4 ? [] : [{ k, score: direction * (comparison.lower - comparison.higher) / comparison.count }]
    }
    const available=props.rows.filter(row=>row[k]!=null)
    if(available.length<4) return []
    const better=available.filter(c=>lower?c[k]!<r[k]!:c[k]!>r[k]!).length
    const worse=available.filter(c=>lower?c[k]!>r[k]!:c[k]!<r[k]!).length
    return [{k,score:(worse-better)/available.length}]
  }).sort((a,b)=>a.score-b.score)
  return [scores.filter(s=>s.score<-.2).slice(0,3),scores.filter(s=>s.score>.2).reverse().slice(0,3)]
})
function direction(key: Indicator, change: number|null) {
  if (!change || !['employment','support','debt'].includes(key)) return ''
  return (key === 'debt' ? change < 0 : change > 0) ? 'good' : 'bad'
}
const improved=computed(()=>cards.value.filter(c=>direction(c.k,c.monthly)==='good')
  .sort((a,b)=>Math.abs(b.monthly!)-Math.abs(a.monthly!)).slice(0,3))
const delta = numberFormat({ style: 'percent', signDisplay: 'exceptZero', maximumFractionDigits: 2 })
const percent = numberFormat({ style:'percent', maximumFractionDigits:2 })
const date = dateFormat({ day:'numeric', month:'short', year:'numeric', timeZone:'UTC' })
const recent = computed(() => {
  const start = props.country.economyReport?.month.slice(0,7)
  return props.world.events.filter(e => (!start || e.date >= start) && e.date <= props.world.date && concerns(e,[props.country.id]))
    .sort((a,b) => b.date.localeCompare(a.date) || priority(b)-priority(a)).slice(0,3)
})
const spending = computed(()=>{
  const b=props.country.budget
  if(!b) return []
  const { income, spending } = budgetTotals(b)
  return [{label:'Total revenue',v:income},{label:'Total spending',v:spending}]
    .map(s=>({...s,width:100*s.v/Math.max(.001,spending,income)}))
})
const waterfall=computed(()=>{
  const b=props.country.budget
  if(!b)return []
  const {income,spending,balance}=budgetTotals(b)
  const max=Math.max(.001,income,spending)
  const min=Math.min(balance,0)
  let running=0
  return ([
    ['Total revenue',income],['Public consumption',-b.publicConsumption],['Public investment',-b.publicInvestment],
    ['Transfers',-b.transfers],['Debt interest',-b.interest],
    ['International transfers',-spending+b.publicConsumption+b.publicInvestment+b.transfers+b.interest],['Balance',balance]
  ] as const).map(([label,v])=>{
    if(label==='Balance')running=0
    const start=running
    running+=v
    return {label,v,left:100*(Math.min(start,running)-min)/(max-min),width:100*Math.abs(v)/(max-min)}
  }).filter(r=>Math.abs(r.v)>.000001||r.label==='Balance')
})
const sectors = computed(()=>{
  const p = row.value?.sectors
  if(!p) return []
  const v = [
    { label:'Industry', color:'#64b5ad', value:p.industry },
    { label:'Services', color:'#779cda', value:p.services },
    { label:'Agriculture', color:'#ebb66e', value:p.agriculture },
    { label:'Energy', color:'#ce8ce2', value:p.energy },
    { label:'Defense', color:'#bc828b', value:p.defense },
  ]
  if (v.some(s=>s.value<0)) return []
  const total=v.reduce((n,k)=>n+k.value,0)
  let pos=0
  return total>0 ? v.map(s=>{
    const start=pos
    pos+=100*s.value/total
    return {...s,share:percent.format((pos-start)/100),fill:s.color+' '+start+'% '+pos+'%'}
  }) : []
})
const names = computed(()=>new Map(props.world.countries.map(c=>[c.id,displayCountry(c)])))
const suppliers = computed(()=>[...props.country.economyReport?.suppliers ?? []].filter(s=>s.deliveredUsd>0).sort((a,b)=>b.deliveredUsd-a.deliveredUsd).slice(0,5))
</script>
<template>
  <section v-if="row" class="pulse">
    <div class="country-id">
      <InsetAtlas :ids="[country.id]" :label="displayCountry(country)" />
      <div>
        <template v-if="capital">
          <small>{{ copy('Seat of government','Sídlo vlády') }}</small>
          <b>{{ capital }}</b>
        </template>
        <small v-else>{{ t(country.regime) }}</small>
        <details class="pulse-membership" @toggle.self="($event.target as HTMLDetailsElement).open && $emit('memberships')">
          <summary><span>{{ copy('Memberships','Členství') }}</span><template v-if="memberships"> · {{ memberships.length }}</template></summary>
          <p v-if="membershipError" role="status">{{ copy('Memberships unavailable','Členství nelze načíst') }}</p>
          <p v-else-if="!profile" role="status">{{ copy('Loading…','Načítání…') }}</p>
          <ul v-else-if="memberships?.length">
            <li v-for="org of memberships" :key="org.id">
              {{ t(org.name) }}
              <small v-if="org.participationStatus">{{ t(org.participationStatus) }}</small>
              <small v-if="org.memberSince">
                {{ t('Member since') }} <time :datetime="org.memberSince">{{ date.format(new Date(org.memberSince)) }}</time>
              </small>
            </li>
          </ul>
          <p v-else>{{ copy('No active memberships','Žádné aktivní členství') }}</p>
        </details>
      </div>
    </div>
    <div v-if="cards.length" class="folio ledger-strip" :class="{ 'with-month': hasMonth }">
      <div class="ledger-head">
        <span>{{ copy('Indicator','Ukazatel') }}</span>
        <span>{{ copy('Value','Hodnota') }}</span>
        <span>{{ copy('World rank','Ve světě') }}</span>
        <span v-if="hasMonth">{{ copy('Month','Za měsíc') }}</span>
      </div>
      <button
        v-for="c in cards" :key="c.k" :data-chapter="t(c.label)" :title="copy('View history','Zobrazit vývoj')+' · '+t(c.label)"
        @click="$emit('trend',c.k)"
      >
        <span class="ledger-name">{{ t(c.label) }}</span>
        <b class="ledger-value">{{ c.value }}</b>
        <span class="ledger-rank">#{{ c.rank }} <small>/ {{ c.count }}</small></span>
        <span v-if="hasMonth" class="ledger-change" :class="direction(c.k,c.monthly)">
          <Spark v-if="c.line.length>1" :values="c.line.slice(-12)" :label="t(c.label)" />
          <span v-if="c.monthly!=null"><span class="ledger-period">{{ copy('Month','Měs.') }}</span>{{ delta.format(c.monthly) }}</span>
          <span v-else>—</span>
        </span>
        <span aria-hidden="true" class="ledger-open">›</span>
      </button>
      <p v-if="strengths[0]?.length"><b class="bad">{{ t('Relative pressures') }}</b> · {{ strengths[0].map(s=>t(indicators[s.k][0])).join(' · ') }}</p>
      <p v-if="improved.length"><b class="good">{{ copy('Improved','Zlepšení') }}</b> · {{ improved.map(c=>t(c.label)).join(' · ') }}</p>
    </div>
    <details v-if="prior && changes.length">
      <summary>{{ copy('Since your visit','Od poslední návštěvy') }} · {{ date.format(new Date(prior.date)) }}</summary>
      <button v-for="c in changes" :key="c.k" class="desk-row" @click="$emit('trend',c.k)">{{ t(c.label) }}<b :class="direction(c.k,c.diff)">{{ delta.format(c.diff) }}</b></button>
    </details>
    <CountryCompare :country="country" :row="row" />
    <section v-if="recent.length" class="latest-reports">
      <h4>Recent reports</h4>
      <button v-for="e of recent" :key="e.id" class="desk-row" @click="$emit('story',e)">{{ e.title }}<small>{{ date.format(new Date(e.date)) }}</small></button>
    </section>
    <details class="overview-disclosure" @toggle="trendsOpen = ($event.target as HTMLDetailsElement).open">
      <summary><TerritoryIcon name="economy" />Trends and global ranks</summary>
      <template v-if="trendsOpen">
        <p v-if="cards.some(c=>c.line.length>1)" class="note">Select a chart for its history. Changes compare the last published month with the previous month and the same month last year.</p>
        <div class="tile-grid">
          <button v-for="c in cards" :key="c.k" class="data-tile" @click="$emit('trend',c.k)">
            <small>{{ t(c.label) }} · #{{ c.rank }} / {{ c.count }}</small>
            <strong>{{ c.value }}</strong>
            <Spark :values="c.line" :label="t(c.label)" />
            <span v-if="c.monthly != null" class="movement">Monthly change · {{ delta.format(c.monthly) }}</span>
            <span v-if="c.yearly != null" class="movement">Yearly change · {{ delta.format(c.yearly) }}</span>
          </button>
        </div>
        <p class="note">Compared with countries reporting each indicator.</p>
        <div class="duo">
          <div v-for="(group,i) of strengths" :key="i">
            <h4 :class="i?'positive':'negative'">{{ t(i?'Relative strengths':'Relative pressures') }}</h4>
            <p v-for="s of group" :key="s.k">{{ t(i && advantages[s.k] || indicators[s.k][0]) }} · {{ formatValue(row,s.k) }}</p>
            <span v-if="!group.length">—</span>
          </div>
        </div>
      </template>
    </details>
    <details v-if="spending.length || suppliers.length || sectors.length" class="overview-disclosure" @toggle="budgetOpen = ($event.target as HTMLDetailsElement).open">
      <summary><TerritoryIcon name="perCapita" />Budget, sectors and suppliers</summary>
      <template v-if="budgetOpen">
        <small v-if="country.economyReport">{{ periodLabel(country.economyReport.month) }}</small>
        <div v-for="s of spending" :key="s.label" class="flow">{{ t(s.label) }} · {{ currency(s.v*1e6/country.unitsPerDollar,world.countries) }}<i :style="{width:s.width+'%'}" /></div>
        <div v-for="r in waterfall" :key="r.label" class="chart-block budget-step">
          <span>{{ t(r.label) }} · {{ currency(r.v*1e6/country.unitsPerDollar,world.countries) }}</span>
          <span class="axis"><i :style="{marginLeft:r.left+'%',width:r.width+'%',background:r.v<0?'var(--bad)':'var(--ok)'}" /></span>
        </div>
        <button v-if="spending.length" class="overview-link" @click="$emit('budget')">Open public finances →</button>
        <h4 v-if="sectors.length">Gross value added by sector</h4>
        <div v-if="sectors.length" class="duo composition">
          <div class="donut" :style="{background:'conic-gradient('+sectors.map(s=>s.fill).join(',')+')'}" />
          <div><p v-for="s in sectors" :key="s.label"><b :style="{color:s.color}">●</b> {{ t(s.label) }} · {{ s.share }}</p></div>
        </div>
        <h4 v-if="suppliers.length">Top suppliers</h4>
        <div v-for="s of suppliers" :key="s.supplier" class="flow">{{ names.get(s.supplier) ?? s.supplier }} → {{ displayCountry(country) }} · {{ currency(s.deliveredUsd*1e6,world.countries) }}<i :style="{width:s.deliveredUsd/suppliers[0]!.deliveredUsd*100+'%'}" /></div>
      </template>
    </details>
  </section>
</template>
