<script setup lang="ts">
import type { AtlasSummary } from './atlas'
import { computed } from 'vue'
import { numberFormat } from '../format'
import { type World } from '../api'
import { type RankedCountry, formatValue, rankCountries } from '../rankings'
import Spark from './AtlasSpark.vue'
import { compact, currency, displayCountry } from './preferences'
import { t } from './locale'
function memberName(id: string) {
  return displayCountry(props.world.countries.find(c => c.id === id) ?? { id, name: id })
}
const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[] }>()
defineEmits<{ inspect: [id:string] }>()
const historyLength = computed(() => Math.max(0, ...props.rows.map(r => r.history.length)))
const percent = numberFormat({style:'percent',maximumFractionDigits:1})
const totals = computed(() => {
  const rows = props.rows
  const sum = (pick:(r:RankedCountry)=>number) => rows.reduce((v,r)=>v+pick(r),0)
  const people = sum(r=>r.population ?? 0)
  const growth = rows.filter(r=>r.growth != null && r.realGdp != null)
  const gdp = growth.reduce((n,r)=>n+r.realGdp!,0)
  const earlier = growth.reduce((n,r)=>n+r.realGdp!/(1+r.growth!),0)
  const ratio = (value:number) => Number.isFinite(value) ? percent.format(value) : '—'
  const history = new Map<string,{ total:number; gdp:number; count:number }>()
  for (const r of rows) for (const v of r.history) {
    const rec = history.get(v.published) ?? { total:0,gdp:0,count:0 }
    rec.total += v.population
    rec.gdp += v.nominalOutputUsd
    rec.count++
    history.set(v.published,rec)
  }
  const months = [...history.values()].filter(m=>m.count===rows.length)
  const conflicts = new Set(props.world.battleMarkers.flatMap(m=>m.battles.map(b=>b.war)))
  const cash = (n:number) => currency(n*1e6, props.world.countries)
  const social = rows.filter(r=>r.regime.toLowerCase().includes('democra') && !r.regime.toLowerCase().includes('autocra'))
  return [
    { label:'World population', value:compact(people), count:rows.filter(r=>r.population!=null).length, line:months.map(m=>m.total) },
    { label:'Annualized GDP', value:rows.some(r=>r.gdp!=null) ? cash(sum(r=>r.gdp ?? 0)) : '—', count:rows.filter(r=>r.gdp!=null).length, line:months.map(m=>m.gdp) },
    { label:'Real growth · comparable countries', value:ratio(gdp/earlier-1), count:growth.length },
    { label:'Sovereign entities', value:rows.length },
    { label:'Active conflicts', value:props.summary?.wars ?? conflicts.size },
    { label:'Recessions and depressions', value:props.summary?.recessions ?? '—' },
    { label:'Economies contracting year on year', value:growth.length ? growth.filter(r=>r.growth!<0).length : '—' },
    { label:'Global unemployment', value:props.summary?.unemployment==null?'—':ratio(props.summary.unemployment) },
    { label:'Population in democracies', value:ratio(social.reduce((n,r)=>n+(r.population ?? 0),0)/people) },
    { label:'Reported exports · monthly', count:rows.filter(r=>r.exports!=null).length, value:rows.some(r=>r.exports!=null) ? cash(sum(r=>r.exports ?? 0)) : '—' },
  ]
})
const growth = computed(()=>rankCountries(props.rows,'growth',false).filter(r=>r.rank!=null))
</script>
<template>
  <p class="scope-note">World coverage · {{ rows.length }}</p>
  <div class="tile-grid">
    <article v-for="k in totals" :key="k.label" class="data-tile">
      <small>{{ t(k.label) }}</small><strong>{{ k.value }}</strong>
      <small v-if="k.count!=null">Reporting countries · {{ k.count }} / {{ rows.length }}</small>
      <Spark v-if="k.line" :values="k.line" :label="t(k.label)" />
    </article>
  </div>
  <p class="note">Totals use published accounts. Charts compare months with full territorial coverage.</p>
  <p v-if="!growth.length" class="scope-note">Annual comparisons appear after 13 monthly reports. <span>Available reports</span> · {{ historyLength }} / 13</p>
  <div v-if="growth.length" class="duo">
    <section v-for="descending in [true,false]" :key="String(descending)">
      <h3>{{ t(descending ? 'Fastest growth' : 'Slowest growth') }}</h3>
      <button v-for="{row} in (descending ? growth : [...growth].reverse()).slice(0,5)" :key="row.id" class="desk-row" @click="$emit('inspect',row.chair ?? row.id)">
        {{ displayCountry(row) }} <strong :class="row.growth! < 0 ? 'negative':'positive'">{{ formatValue(row,'growth') }}</strong>
      </button>
    </section>
  </div>
  <h3>Changes of sovereignty</h3>
  <p v-if="!world.constitution?.states.length && !world.constitution?.federations.length">No new states or federations recorded.</p>
  <button v-for="s of world.constitution?.states" :key="s.id" class="desk-row" @click="$emit('inspect',s.id)">{{ memberName(s.parent) }} → {{ displayCountry(s) }} <time>{{ s.since }}</time></button>
  <button v-for="f of world.constitution?.federations" :key="f.id" class="desk-row" @click="$emit('inspect',f.chair)">{{ f.members.map(memberName).join(' · ') }} → {{ displayCountry(f) }} <time>{{ f.since }}</time></button>
</template>
