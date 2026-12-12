<script setup lang="ts">
import type { AtlasSummary } from './atlas'
import { computed } from 'vue'
import { type World } from '../api'
import { type RankedCountry, formatValue, rankCountries } from '../rankings'
import Spark from './AtlasSpark.vue'
import { compact, currency, displayCountry } from './preferences'
import { t } from './locale'
const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[] }>()
defineEmits<{ inspect: [id:string] }>()
const totals = computed(() => {
  const rows = props.rows
  const sum = (pick:(r:RankedCountry)=>number) => rows.reduce((v,r)=>v+pick(r),0)
  const people = sum(r=>r.population ?? 0)
  const growth = rows.filter(r=>r.growth != null && r.realGdp != null)
  const gdp = growth.reduce((n,r)=>n+r.realGdp!,0)
  const earlier = growth.reduce((n,r)=>n+r.realGdp!/(1+r.growth!),0)
  const ratio = (value:number) => Number.isFinite(value) ? (value*100).toFixed(1)+'%' : '—'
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
    { label:'World population', value:compact(people), line:months.map(m=>m.total) },
    { label:'Annualized GDP', value:cash(sum(r=>r.gdp ?? 0)), line:months.map(m=>m.gdp) },
    { label:'Real growth · comparable countries', value:ratio(gdp/earlier-1) },
    { label:'Sovereign entities', value:rows.length },
    { label:'Active conflicts', value:props.summary?.wars ?? conflicts.size },
    { label:'Recessions and depressions', value:props.summary?.recessions ?? '—' },
    { label:'Economies contracting year on year', value:growth.length ? growth.filter(r=>r.growth!<0).length : '—' },
    { label:'Global unemployment', value:props.summary?.unemployment==null?'—':ratio(props.summary.unemployment) },
    { label:'Population in democracies', value:ratio(social.reduce((n,r)=>n+(r.population ?? 0),0)/people) },
    { label:'Reported exports · monthly', value:rows.some(r=>r.exports!=null) ? cash(sum(r=>r.exports ?? 0)) : '—' },
  ]
})
const growth = computed(()=>rankCountries(props.rows,'growth',false).filter(r=>r.rank!=null))
</script>
<template>
  <div class="tile-grid">
    <article v-for="k in totals" :key="k.label" class="data-tile">
      <small>{{ t(k.label) }}</small><strong>{{ k.value }}</strong>
      <Spark v-if="k.line" :values="k.line" :label="t(k.label)" />
    </article>
  </div>
  <p class="note">Published data only. Totals exclude missing accounts. Charts use months with complete territorial coverage.</p>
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
  <button v-for="s of world.constitution?.states" :key="s.id" class="desk-row" @click="$emit('inspect',s.id)">{{ s.parent }} → {{ s.name }} <time>{{ s.since }}</time></button>
  <button v-for="f of world.constitution?.federations" :key="f.id" class="desk-row" @click="$emit('inspect',f.chair)">{{ f.members.join(' · ') }} → {{ f.name }} <time>{{ f.since }}</time></button>
</template>
