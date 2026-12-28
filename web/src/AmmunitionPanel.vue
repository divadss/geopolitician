<script setup lang="ts">
import type { AmmunitionBalance, AmmunitionLoad, DepotReport, LogisticsDepot } from './api'
import { routineReport, shipmentLabel } from './logistics'
import { warheadReport, type StrategicLocation } from './strategic-map'
import { ammunitionTotal, ammunitionTypes, tons } from './strategic'
import { t } from './observer/locale'
import { numberFormat } from './format'
import { computed } from 'vue'

const props = defineProps<{ balance: AmmunitionBalance; countryId: string; reports?: DepotReport[]
  depots?: LogisticsDepot[]; canLocate?: boolean }>()
const emit = defineEmits<{ locate: [target: StrategicLocation] }>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 })
const lost = computed(() => ammunitionTotal(props.balance.lostToday))
const record = computed(() => ammunitionTotal(props.balance.totalLost))
const reserve = computed(() => props.depots?.find(d => d.owner === props.countryId && d.role === 'National'))
const fields = computed(() => ([
  ['free', 'Unassigned'], ['stocked', 'Field depots'], ['inTransit', 'In transit'],
  ['produced', 'Produced today'], ['used', 'Used today'], ['lostToday', 'Lost today'],
  ['totalLost', 'Cumulative losses'], ['target', 'Stock objective'],
] as const).filter(([field]) => !props.balance.estimated || ['free', 'stocked', 'inTransit', 'target'].includes(field)))
const rows = computed(() => ammunitionTypes.filter(([key]) =>
  props.balance.target[key] > 0 || props.balance.stock[key] > 0 || props.balance.totalLost[key] > 0))
const depotTotals = computed(() => {
  const totals = new Map<string, { amount: number; latest: DepotReport }>()
  function add(label: string, load: AmmunitionLoad | undefined, item: DepotReport) {
    if (!load || !item.regionId) return
    const amount = ammunitionTotal(load)
    if (!amount) return
    const prev = totals.get(label)
    totals.set(label, { amount: amount + (prev?.amount ?? 0), latest: prev && prev.latest.on > item.on ? prev.latest : item })
  }
  for (const item of props.reports ?? []) {
    if (warheadReport(item)) continue
    if (item.owner === props.countryId) {
      add(shipmentLabel(item), item.evacuated, item)
      add(item.stage === 'Expired' ? 'Obsolete stock retired' : 'Destroyed by defenders', item.destroyed, item)
      add('Captured by the enemy', item.captured, item)
      add('Abandoned', item.abandoned, item)
      add('Stock recovered', item.recovered, item)
    } else if (item.enemy === props.countryId) {
      add('Sent for inspection', item.pending, item)
      add(item.stage === 'Released' ? 'Cleared for use' : 'Captured ammunition', item.captured, item)
    }
  }
  return [...totals].map(([label, row]) => ({
    label, ...row, warehouse: routineReport(row.latest),
    mapped: !routineReport(row.latest) || props.depots?.some(d => d.regionId === row.latest.regionId),
  }))
})
function width(key: keyof AmmunitionLoad, amount: number) {
  return (amount * 100 / Math.max(.000001, props.balance.target[key], props.balance.stock[key])) + '%'
}
</script>

<template>
  <section v-if="rows.length || depotTotals.length" class="magazines" :aria-label="t('Ammunition stocks')">
    <header>
      <h3>{{ t('Ammunition stocks') }}</h3>
      <time :datetime="balance.on">{{ t(balance.on) }}</time>
    </header>
    <p v-if="balance.estimated" class="estimate">{{ t('Based on current forces and readiness.') }}</p>
    <div class="summary" :class="{ estimated: balance.estimated }">
      <span>{{ t('Total stock') }}<b>{{ tons(ammunitionTotal(balance.stock)) }}</b></span>
      <span v-if="balance.estimated">{{ t('Stock objective') }}<b>{{ tons(ammunitionTotal(balance.target)) }}</b></span>
      <template v-else>
        <span>{{ t('Used today') }}<b>{{ tons(ammunitionTotal(balance.used)) }}</b></span>
        <span :class="{ lost }">{{ t('Lost today') }}<b>{{ tons(lost) }}</b></span>
      </template>
    </div>
    <div v-if="depotTotals.length" class="depot-totals">
      <strong>{{ t('Depot reports') }} · {{ t('7 days') }}</strong>
      <button
        v-for="{ label, amount, latest, warehouse, mapped } in depotTotals" :key="label" type="button" class="text-button"
        :title="mapped ? t('Show latest report on the map') + ' · ' + t(latest.on) : undefined" :disabled="!mapped"
        @click="emit('locate', warehouse ? { kind: 'warehouse', id: latest.regionId } : { kind: 'depot', id: latest.eventId })"
      ><span>{{ t(label) }}</span><b>{{ tons(amount) }}{{ mapped ? ' →' : '' }}</b></button>
    </div>
    <div v-if="rows.length" class="key">
      <span class="free">{{ t('Unassigned') }}</span>
      <span class="field">{{ t('Field depots') }}</span>
      <span class="shipping">{{ t('In transit') }}</span>
    </div>
    <details v-for="[key, label] in rows" :key="key" class="magazine">
      <summary>
        <span>{{ t(label) }}</span>
        <b>{{ tons(balance.stock[key]) }}</b>
        <span :class="{ low: balance.target[key] && balance.stock[key] < .25 * balance.target[key] }">
          {{ balance.target[key] > 0 ? percent.format(balance.stock[key] / balance.target[key]) : '—' }}
        </span>
        <i class="track" aria-hidden="true">
          <i class="free" :style="{ width: width(key, balance.free[key]) }" />
          <i class="field" :style="{ width: width(key, balance.stocked[key]) }" />
          <i class="shipping" :style="{ width: width(key, balance.inTransit[key]) }" />
        </i>
      </summary>
      <dl>
        <div v-for="[field, name] in fields" :key="field">
          <dt>{{ t(name) }}</dt>
          <dd :class="{ low: field === 'lostToday' && balance.lostToday[key] > 0 }">{{ tons(balance[field][key]) }}</dd>
        </div>
      </dl>
    </details>
    <footer>
      <span v-if="rows.length">{{ t('Share of stock objective') }}</span>
      <span v-if="record">{{ t('Cumulative losses') }} · <b>{{ tons(record) }}</b></span>
      <button v-if="reserve" type="button" class="text-button" @click="emit('locate', { kind: 'warehouse', id: countryId })">
        {{ t('Military logistics') }} →
      </button>
      <button v-if="canLocate" type="button" class="text-button" @click="emit('locate', { kind: 'loss', id: countryId })">
        {{ t(depotTotals.length ? 'Show latest air strike loss on the map' : 'Show latest loss on the map') }} →
      </button>
    </footer>
  </section>
</template>

<style scoped>
.magazines { margin-block: 1rem; font-variant-numeric: tabular-nums; container-type: inline-size; }
.magazines header, .magazines footer, .key {
  display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: .35rem .7rem;
}
.magazines header h3 { margin: 0; }
.magazines time, .magazines footer, .key { font-size: .79rem; color: var(--muted); }
.summary { display: grid; grid-template-columns: repeat(3,minmax(0,1fr)); margin-block: .6rem .8rem; }
.summary.estimated { grid-template-columns: repeat(2, minmax(0,1fr)); }
.estimate { color: var(--muted); font-size:.8rem; margin: .25rem 0; }
.depot-totals { border-block:1px solid var(--line); padding-block:.45rem; margin-bottom:.65rem; font-size:.82rem; }
.depot-totals button { display:flex; text-align:left; justify-content:space-between; align-items:baseline; gap:.3rem; width:100%; min-height:1.75rem; padding:.25rem 0; font-size:inherit; }
.depot-totals b { white-space:nowrap; }
.summary span { color: var(--muted); font-size: .8rem; padding-inline: .5rem; border-inline-start: 1px solid var(--line); display: flex; flex-direction: column; justify-content: space-between; gap: .25rem; }
.summary span:first-child { padding-left: 0; border: 0; }
.summary b { display: block; color: var(--text); font: 1.15rem var(--serif); }
.key { justify-content: start; margin-bottom: .35rem; }
.free { --ink-swatch: var(--ok); }
.field { --ink-swatch: #83bfe8; }
.shipping { --ink-swatch: var(--brass); }
.key span::before { content: ''; display: inline-block; margin-right: .25rem; width: .56rem; height: .56rem; background: var(--ink-swatch); }
.magazines .magazine { border: 0; border-top: 1px solid var(--line); margin: 0; padding: 0; border-radius: 0; background: transparent; }
.magazine summary { display: grid; align-items: baseline; grid-template-columns: .65rem 1fr auto 3.2em; gap: .3rem .4rem; padding: .5rem 0; font-size: .9rem; color: var(--text); cursor: pointer; }
.magazine summary::before { content: '▸'; color: var(--gold); }
.magazine[open] summary::before { content: '▾'; }
.magazine summary::after { display: none; }
.magazine summary::-webkit-details-marker { display:none; }
.magazine summary span:nth-child(3) { text-align: right; }
.track { grid-column: 2/-1; display: flex; height: 5px; background: var(--raised); box-shadow: inset 0 0 0 1px var(--line); }
.track i { display: block; background: var(--ink-swatch); }
.magazines .low, .summary .lost b { color: var(--bad); }
.magazines .magazine dl { display: grid; grid-template-columns: repeat(2, minmax(0,1fr)); padding: .5rem; background: var(--raised); gap: 0 1rem; margin: 0 0 .45rem; }
.magazines .magazine dl div { display: flex; justify-content: space-between; gap: .5rem; font-size: .82rem; }
.magazines footer { margin-top: .35rem; }
@container (max-width: 425px) {
  .magazines .magazine dl { grid-template-columns: 1fr; }
  .summary span { padding-inline: .35rem; font-size: .75rem; }
  .summary b { font: 600 .84rem system-ui; overflow-wrap: anywhere; }
}
</style>
