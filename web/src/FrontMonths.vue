<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { copy } from './folio'
import { computed } from 'vue'
import type { FrontMonth } from './api'

const props = defineProps<{ reports: FrontMonth[]; location: (id: string) => string }>()
const months = computed(() => [...props.reports].reverse())
const n = Math.round
const causes=computed(()=>{
 const sum=(k:'killed'|'diedOfWounds'|'shellingDeaths'|'crewDeaths')=>months.value.reduce((n,r)=>n+r[k],0)
 return [{name:copy('Shelling','Ostřelování'),value:sum('shellingDeaths')},{name:copy('Vehicle crews','Posádky vozidel'),value:sum('crewDeaths')},
 {name:copy('Died of wounds','Úmrtí na zranění'),value:sum('diedOfWounds')},
 {name:copy('Other combat deaths','Ostatní bojové ztráty'),value:sum('killed')-sum('shellingDeaths')-sum('crewDeaths')-sum('diedOfWounds')}]
})
</script>

<template>
  <details v-if="months.length" class="front-months">
    <summary><strong>Monthly ground losses</strong> · <span>{{ months.length }}</span></summary>
    <p>Both sides combined. Deaths from wounds are counted in the month of injury.</p>
    <Signals v-if="causes.some(r=>r.value)" kind="ring" :title="copy('Causes of death · reported months','Příčiny úmrtí za vykázané měsíce')" :rows="causes" />
    <details v-for="r in months" :key="r.battle + r.month">
      <summary>
        <time :datetime="r.month.slice(0, 7)">{{ r.month.slice(0, 7) }}</time>
        <strong>{{ location(r.region) }}</strong>
        <b>{{ r.killed }} <span>killed</span> · {{ r.wounded }} <span>wounded</span></b>
      </summary>
      <p>Days in contact / offensive days <b>{{ r.days }} / {{ r.offensiveDays }}</b></p>
      <p v-if="r.quietDays">Days without direct fighting <b>{{ r.quietDays }}</b></p>
      <p v-if="r.days">Average / peak in combat <b>{{ n(r.personDays / r.days) }} / {{ r.peak }}</b></p>
      <p>Combat hours across sectors <b>{{ r.contactHours }}</b></p>
      <p>Shelling / vehicle crew deaths <b>{{ r.shellingDeaths }} / {{ r.crewDeaths }}</b></p>
      <p>Other direct combat deaths <b>{{ r.killed - r.diedOfWounds - r.shellingDeaths - r.crewDeaths }}</b></p>
      <p>Of all fatalities, died of wounds <b>{{ r.diedOfWounds }}</b></p>
      <p>Minor / serious / critical injuries <b>{{ r.minor }} / {{ r.wounded - r.minor - r.critical }} / {{ r.critical }}</b></p>
      <p>Reported missing / taken prisoner <b>{{ r.missing }} / {{ r.captured }}</b></p>
    </details>
  </details>
</template>

<style scoped>
.front-months time { font-variant-numeric: tabular-nums; color: var(--muted); }
.front-months details summary b { white-space: normal; }
.front-months p { flex-wrap: wrap; gap: .3em; }
.front-months summary { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 10px; cursor: pointer; }
.front-months summary::before { content: '▸'; }
.front-months[open] > summary::before, .front-months details[open] > summary::before { content: '▾'; }
.front-months details { padding-block: 6px; border-block-end: 1px solid var(--line); }
.front-months b { margin-inline-start: auto; font-variant-numeric: tabular-nums; }
</style>
