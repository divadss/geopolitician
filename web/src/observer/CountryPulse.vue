<script setup lang="ts">
import { copy } from '../folio'
import CountryCompare from './CountryCompare.vue'
import { budgetTotals } from '../budget'
import { computed, ref } from 'vue'
import { numberFormat, periodLabel, dateFormat } from '../format'
import { type Country, type World, type WorldEvent } from '../api'
import type { Pulse } from './atlas'
import { indicators, rankCountries, formatValue, type Indicator, type RankedCountry } from '../rankings'
import TerritoryIcon from '../TerritoryIcon.vue'
import Spark from './AtlasSpark.vue'
import { displayCountry, currency, priority, concerns } from './preferences'
import { t } from './locale'
const props = defineProps<{ country:Country; rows:RankedCountry[]; comparisons?: Pulse['comparisons']; world:World }>()
defineEmits<{ budget:[]; trend:[key:Indicator]; story:[item:WorldEvent] }>()
// Only build the charts, rankings and supplier breakdown while expanded.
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
  return keys.flatMap(k=>{
    if(r[k]==null) return []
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
    const rank = comparison ? comparison.higher + 1 : rankCountries(props.rows,k,false).find(a=>a.row===r)?.rank
    const dates = r.history.map(h => h.published)
    const monthly = relativeChange(series, dates, 1)
    const yearly = relativeChange(series, dates, 12)
    return [{ k,line,rank,monthly,yearly,label:indicators[k][0],value: k==='gdp'||k==='debt'||k==='perCapita'
      ?currency(r[k]!*(k==='perCapita'?1:1e6),props.world.countries):formatValue(r,k) }]
  })
})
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
    <div class="folio ledger-strip">
      <div class="cap">{{ copy('World rank · monthly change','Světové pořadí · změna za měsíc') }}</div>
      <button v-for="c in cards" :key="c.k" @click="$emit('trend',c.k)">
        <span>{{ t(c.label) }}</span><b>{{ c.rank==null?'—':'#'+c.rank }}</b>
        <span><Spark v-if="c.line.length>1" :values="c.line.slice(-12)" :label="t(c.label)" /></span>
        <span :class="direction(c.k,c.monthly)">{{ c.monthly!=null?delta.format(c.monthly):'—' }}</span>
      </button>
      <p v-if="strengths[0]?.length"><b class="bad">{{ t('Relative pressures') }}</b> · {{ strengths[0].map(s=>t(indicators[s.k][0])).join(' · ') }}</p>
      <p v-if="improved.length"><b class="good">{{ copy('Improved','Zlepšení') }}</b> · {{ improved.map(c=>t(c.label)).join(' · ') }}</p>
    </div>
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
            <small>{{ t(c.label) }}<template v-if="c.rank!=null"> · #{{ c.rank }}</template></small>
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
