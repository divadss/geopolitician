<script setup lang="ts">
import { computed, ref } from 'vue'
import type { AtlasRegion, CivilTerminal, CivilTransport, HistoricalTransportSite } from './api'
import { numberFormat, percentLabel, periodLabel } from './format'
import { distanceKm } from './observer/geography-data'
import { localPlace } from './observer/place-names'
import { legLabel } from './passenger-legs'

const props = defineProps<{
  site: HistoricalTransportSite
  transport: CivilTransport | null
  regions: Map<string, { region?: AtlasRegion }>
  date: string
}>()
const emit = defineEmits<{ open: [terminal: CivilTerminal] }>()
const numbers = numberFormat({ maximumFractionDigits: 0 })
const expanded = ref(false)
const airports = computed(() => new Map(props.transport?.terminals
  .filter(row => row.terminal.mode === 'airport').map(row => [row.terminal.id, row])))
const airport = computed(() => airports.value.get(props.site.id))
const activity = computed(() => airport.value?.activity)
const month = computed(() => {
  const date = new Date(props.date + 'T00:00:00Z')
  date.setUTCDate(0)
  return periodLabel(date.toISOString())
})
const transfers = computed(() => props.site.airport?.transfers.map(({ regionId, leg }) => ({
  regionId, name: localPlace(props.regions.get(regionId)?.region?.name ?? regionId), leg,
})) ?? [])
const connections = computed(() => {
  const totals = new Map<string, number>()
  for (const row of props.transport?.movements ?? []) {
    if (row.traffic !== 'passengers') continue
    const other = row.fromTerminalId === props.site.id ? row.toTerminalId
      : row.toTerminalId === props.site.id ? row.fromTerminalId : null
    if (other) totals.set(other, (totals.get(other) ?? 0) + row.delivered)
  }
  const ids = new Set([...(props.site.airport?.connections ?? []), ...totals.keys()])
  return [...ids].flatMap(id => {
    const terminal = airports.value.get(id)?.terminal
    return terminal ? [{ terminal, name: localPlace(terminal.name), passengers: totals.get(id) ?? 0 }] : []
  }).sort((a, b) => b.passengers - a.passengers || a.name.localeCompare(b.name))
})
// A catalogue site can share a region with a different passenger terminal.
const nearest = computed(() => [...airports.value.values()]
  .map(({ terminal }) => ({ terminal, km: distanceKm(props.site, terminal) }))
  .sort((a, b) => a.km - b.km).slice(0, 3))
</script>

<template>
  <section class="airport-detail" aria-label="Passenger transport">
    <p v-if="!transport" role="status">Loading terminals…</p>
    <template v-else-if="airport">
      <div class="capacity">
        <div>
          <div class="eyebrow">Monthly passenger capacity</div>
          <strong>{{ numbers.format(airport.terminal.monthlyCapacity.passengers) }}</strong>
        </div>
        <button class="overview-link" @click="emit('open', airport.terminal)">Open terminal <span>→</span></button>
      </div>
      <p v-if="airport.activeRestriction === 'conflict'">Conflict disruption in effect</p>
      <template v-if="activity">
        <h3>Passenger traffic · {{ month }}</h3>
        <dl>
          <div><dt>Passengers handled</dt><dd>{{ numbers.format(activity.handled.passengers) }}</dd></div>
          <div><dt>Available capacity</dt><dd>{{ numbers.format(activity.available.passengers) }}</dd></div>
          <div v-if="activity.available.passengers > 0">
            <dt>Capacity utilisation</dt><dd>{{ percentLabel(activity.handled.passengers / activity.available.passengers) }}</dd>
          </div>
        </dl>
      </template>
      <template v-if="transfers.length">
        <h3>Regional transfers</h3>
        <dl>
          <div v-for="row in transfers" :key="row.regionId">
            <dt>{{ row.name }}</dt><dd>{{ legLabel(row.leg) }}</dd>
          </div>
        </dl>
      </template>
      <template v-if="connections.length">
        <h3>Flight connections <small>· {{ connections.length }}</small></h3>
        <p v-if="activity" class="comparison-note">Passengers in both directions · {{ month }}</p>
        <button
          v-for="row in expanded ? connections : connections.slice(0, 5)" :key="row.terminal.id"
          class="overview-link connection" @click="emit('open', row.terminal)"
        >
          <span>{{ row.name }}</span><span>{{ activity ? numbers.format(row.passengers) : '' }} →</span>
        </button>
        <button v-if="connections.length > 5" class="text-button" :aria-expanded="expanded" @click="expanded = !expanded">
          {{ expanded ? 'Show fewer connections' : 'Show all connections' }}
        </button>
      </template>
    </template>
    <template v-else-if="nearest.length">
      <h3>Nearest passenger terminals</h3>
      <button
        v-for="{ terminal, km } in nearest" :key="terminal.id"
        class="overview-link connection" @click="emit('open', terminal)"
      >
        <span>{{ localPlace(terminal.name) }}</span><span>{{ numbers.format(km) }} km →</span>
      </button>
    </template>
  </section>
</template>

<style scoped>
.airport-detail { margin-top: 16px; font-variant-numeric: tabular-nums; }
.capacity, .connection { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
.capacity { flex-wrap: wrap; padding-bottom: 12px; border-bottom: 1px solid var(--line); }
.capacity strong { display: block; font-size: 24px; margin-top: 3px; }
h3 { margin-top: 16px; }
small { color: var(--muted); }
.connection { width: 100%; text-align: left; padding: 6px 0; border-bottom: 1px solid var(--line); border-radius: 0; }
.connection span { margin: 0; }
.connection span:last-child, dd { white-space: nowrap; }
.text-button { margin-top: 6px; }
</style>
