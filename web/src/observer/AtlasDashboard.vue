<script setup lang="ts">
import type { AtlasSummary } from './atlas'
import { computed } from 'vue'
import { numberFormat } from '../format'
import { type World } from '../api'
import { type Indicator, type RankedCountry, type RankingTarget, formatValue, rankCountries } from '../rankings'
import Spark from './AtlasSpark.vue'
import { compact, currency, displayCountry } from './preferences'
import { t } from './locale'
import { copy } from '../folio'
import { flagAsset } from '../map-assets'
function memberName(id: string) {
  return displayCountry(props.world.countries.find(c => c.id === id) ?? { id, name: id })
}
const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[] }>()
const emit = defineEmits<{ inspect: [id:string]; ranks: [target:RankingTarget] }>()
type Reading = { label:string; value:string | number; count?:number; metric?:Indicator }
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
  const months = [...history.entries()].filter(([,m]) => m.count === rows.length)
    .sort(([a],[b]) => a.localeCompare(b)).map(([,m]) => m)
  const cash = (n:number) => currency(n*1e6, props.world.countries)
  const social = rows.filter(r=>r.regime.toLowerCase().includes('democra') && !r.regime.toLowerCase().includes('autocra'))
  const headline = [
    { label:'World population', value:compact(people), count:rows.filter(r=>r.population!=null).length, line:months.map(m=>m.total), metric:'population' },
    { label:'Annualized GDP', value:rows.some(r=>r.gdp!=null) ? cash(sum(r=>r.gdp ?? 0)) : '—', count:rows.filter(r=>r.gdp!=null).length, line:months.map(m=>m.gdp), metric:'gdp' },
  ] as const
  const economy: Reading[] = [
    { label:'Reported exports · monthly', count:rows.filter(r=>r.exports!=null).length, value:rows.some(r=>r.exports!=null) ? cash(sum(r=>r.exports ?? 0)) : '—', metric:'exports' },
    { label:'Global unemployment', value:props.summary?.unemployment==null?'—':ratio(props.summary.unemployment) },
    { label:'Recessions and depressions', value:props.summary?.recessions ?? '—' },
  ]
  if (growth.length) economy.push(
    { label:'Real growth · comparable countries', value:ratio(gdp/earlier-1), count:growth.length, metric:'growth' },
    { label:'Economies contracting year on year', value:growth.filter(r=>r.growth!<0).length },
  )
  const society: Reading[] = [
    { label:'Sovereign entities', value:rows.length },
    { label:'Active conflicts', value:props.summary?.wars ?? '—', metric:'warCount' },
    { label:'Population in democracies', value:ratio(social.reduce((n,r)=>n+(r.population ?? 0),0)/people) },
  ]
  return { headline, sections:[{ title:'Economy', entries:economy },{ title:'Society', entries:society }] }
})
const growth = computed(() => {
  const ranked = rankCountries(props.rows,'growth',false).filter(r=>r.rank!=null)
  return ranked.length ? [
    { label:'Fastest growth', rows:ranked.slice(0,5) },
    { label:'Slowest growth', rows:ranked.slice(-5).reverse() },
  ] : []
})
const rankingsHint = (label:string) => copy('Rank countries','Žebříček zemí') + ' · ' + t(label)
</script>
<template>
  <div class="world-digest">
    <div class="coverage">
      <time :datetime="world.date">{{ world.date }}</time>
      <span>World coverage · {{ rows.length }}</span>
    </div>
    <div class="headlines">
      <button
        v-for="k in totals.headline" :key="k.metric" type="button" :title="rankingsHint(k.label)"
        @click="emit('ranks',{metric:k.metric})"
      >
        <span>{{ t(k.label) }}</span>
        <strong>{{ k.value }}</strong>
        <Spark :values="k.line" :label="t(k.label)" />
        <small v-if="k.count < rows.length">Reporting countries · {{ k.count }} / {{ rows.length }}</small>
        <span class="rank-link">{{ t('Rankings') }} <span aria-hidden="true">→</span></span>
      </button>
    </div>
    <div class="spreads">
      <section v-for="section in totals.sections" :key="section.title">
        <h3>{{ t(section.title) }}</h3>
        <template v-for="item in section.entries" :key="item.label">
          <button v-if="item.metric" class="reading" type="button" :title="rankingsHint(item.label)" @click="emit('ranks',{metric:item.metric})">
            <span>
              {{ t(item.label) }}
              <small v-if="item.count!=null && item.count < rows.length">Reporting countries · {{ item.count }} / {{ rows.length }}</small>
            </span>
            <strong>{{ item.value }}</strong><span aria-hidden="true">→</span>
          </button>
          <div v-else class="reading"><span>{{ t(item.label) }}</span><strong>{{ item.value }}</strong></div>
        </template>
      </section>
      <section v-for="group in growth" :key="group.label">
        <h3>{{ t(group.label) }}</h3>
        <button v-for="{row} in group.rows" :key="row.id" type="button" class="reading" @click="emit('inspect',row.chair ?? row.id)">
          <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(row.flag)" width="100%" height="100%" /></svg>
          <span>{{ displayCountry(row) }}</span><strong :class="row.growth! < 0 ? 'negative':'positive'">{{ formatValue(row,'growth') }}</strong>
        </button>
      </section>
    </div>
    <div v-if="!growth.length" class="annual note">
      <div>
        {{ copy('Annual comparisons are available after 13 monthly reports.', 'Meziroční srovnání bude dostupné po 13 měsíčních zprávách.') }}
        <b>{{ historyLength }} / 13</b>
      </div>
      <progress :value="historyLength" max="13" aria-label="Available reports" />
    </div>
    <p class="note">Totals use published accounts. Charts compare months with full territorial coverage.</p>
    <h3>Changes of sovereignty</h3>
    <p v-if="!world.constitution?.states.length && !world.constitution?.federations.length">No new states or federations recorded.</p>
    <button v-for="s of world.constitution?.states" :key="s.id" class="desk-row" @click="$emit('inspect',s.id)">{{ memberName(s.parent) }} → {{ displayCountry(s) }} <time>{{ s.since }}</time></button>
    <button v-for="f of world.constitution?.federations" :key="f.id" class="desk-row" @click="$emit('inspect',f.chair)">{{ f.members.map(memberName).join(' · ') }} → {{ displayCountry(f) }} <time>{{ f.since }}</time></button>
  </div>
</template>

<style scoped>
.world-digest { container:digest / inline-size; font-size:var(--copy); font-variant-numeric:tabular-nums }
.coverage { display:flex; flex-wrap:wrap; gap:4px 12px; justify-content:space-between; color:var(--muted); margin:0 0 10px }
.headlines,.spreads { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:0 24px }
.headlines { border-block:1px solid var(--text); gap:0 }
.headlines button, .reading {
  color:var(--text); background:none; border:none; border-radius:0; text-align:left; font-size:inherit;
  min-width:0; white-space:normal; overflow-wrap:anywhere; line-height:1.35
}
.headlines button { display:flex; flex-direction:column; padding:14px 8px; align-items:start; gap:6px; justify-content:space-between }
.headlines button + button { border-left:1px solid var(--line); padding-left:20px }
.headlines strong { font:600 clamp(21px,4cqw,31px)/1.15 var(--serif); letter-spacing:-.03em }
.headlines .spark { width:100%; color:var(--mint); height:36px }
.headlines small,.reading small { display:block; font-size:var(--caption); color:var(--muted) }
.rank-link { color:var(--mint); margin-top:auto; font-size:var(--caption); font-weight:600 }
.world-digest h3 { font-size:19px; margin:18px 0 5px }
.reading { width:100%; padding:8px 4px; display:flex; align-items:center; gap:8px; min-height:40px; border-bottom:1px solid var(--line) }
.reading svg { width:23px; flex:none }
.reading strong { margin-left:auto; text-align:right; min-width:30%; overflow-wrap:normal }
.reading span[aria-hidden] { color:var(--mint) }
.headlines button:hover, button.reading:hover { background:var(--hover) }
.annual { margin:18px 0 0 }
.annual > div { display:flex; align-items:baseline; gap:8px; justify-content:space-between }
.annual b { white-space:nowrap; color:var(--text) }
.annual progress { display:block; accent-color:var(--mint); width:100%; height:6px; margin:6px 0 }
.world-digest .note { line-height:1.45; font-size:var(--caption) }
@container digest (max-width:560px) {
  .spreads { grid-template-columns:minmax(0,1fr) }
  .headlines button { padding:10px 6px 10px 0 }
  .headlines button + button { padding-left:10px }
  .headlines strong { font-size:clamp(18px,5.6cqw,23px) }
  .reading { min-height:44px }
}
@container digest (max-width:335px) {
  .headlines { grid-template-columns:minmax(0,1fr) }
  .headlines button,.headlines button + button { display:grid; grid-template-columns:minmax(0,1fr) auto; align-items:center; padding:9px 0; gap:4px }
  .headlines button + button { border-left:none; border-top:1px solid var(--line) }
  .headlines button > span:first-child { grid-column:1/-1 }
  .headlines strong { overflow-wrap:normal }
  .reading { flex-wrap:wrap; gap:4px; padding:8px 0 }
  .reading strong { flex:none; min-width:0 }
  .reading > span:first-child { flex:1 0 118px }
  .headlines .spark { grid-column:1/-1; grid-row:3; height:24px }
}
</style>
