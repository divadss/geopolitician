<script setup lang="ts">
import CreditButton from './CreditButton.vue'
import { percentLabel, durationLabel, numberFormat } from './format'
import { computed } from 'vue'
import { localPlace } from './observer/place-names'
import PortDetail from './PortDetail.vue'
import type { CivilTransport, Country, Region, TerminalTraffic, TerminalVolumes } from './api'

const props = defineProps<{
  country: Country
  region: Region | undefined
  transport: CivilTransport | null
  selectedTerminal: string
}>()
const emit = defineEmits<{ cause: [id: string]; terminal: [id: string]; nearby: [id:string, region:string] }>()
const numbers = numberFormat({ maximumFractionDigits: 2 })
const usd = numberFormat({ style: 'currency', currency: 'USD', maximumFractionDigits: 0 })
const scope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(region => region.id)))
const terminals = computed(() => props.transport?.terminals.filter(item => scope.value.has(item.terminal.regionId)) ?? [])
const nearby = computed(() => {
  const regions = new Set(props.country.regions.map(r=>r.id))
  return props.region ? props.transport?.terminals.filter(t=>regions.has(t.terminal.regionId)) ?? [] : []
})
const terminal = computed(() => terminals.value.find(item => item.terminal.id === props.selectedTerminal) ?? terminals.value[0])
const names = computed(() => new Map(props.transport?.terminals.map(item => [item.terminal.id, item.terminal.name])))
const activeId = computed(() => terminal.value?.terminal.id)
const categories: { key: TerminalTraffic; label: string }[] = [
  { key: 'passengers', label: 'Passenger trips' },
  { key: 'energy', label: 'Energy units' },
  { key: 'food', label: 'Food units' },
]
const capacity = computed(() => {
  const view = terminal.value
  return view ? categories.filter(row => view.terminal.monthlyCapacity[row.key] > 0) : []
})
const routes = computed(() => props.transport?.movements.filter(row =>
  row.fromTerminalId === activeId.value || row.toTerminalId === activeId.value) ?? [])
function routeName(from: string, to: string) {
  return localPlace(names.value.get(from) ?? from) + ' → ' + localPlace(names.value.get(to) ?? to)
}
function amount(volumes: TerminalVolumes | undefined, key: TerminalTraffic) {
  return volumes ? numbers.format(volumes[key]) : '—'
}
function utilization(key: TerminalTraffic) {
  const activity = terminal.value?.activity
  const available = activity?.available[key] ?? 0
  return activity && available > 0 ? percentLabel(activity.handled[key] / available) : '—'
}
function label(traffic: TerminalTraffic) {
  return categories.find(item => item.key === traffic)?.label ?? traffic
}
</script>

<template>
  <section aria-label="Civil terminals">
    <template v-if="terminal">
      <label v-if="terminals.length>1" class="territory-picker">
        <span class="eyebrow">Civil terminal</span>
        <select :value="activeId" @change="emit('terminal', ($event.target as HTMLSelectElement).value)">
          <option v-for="item in terminals" :key="item.terminal.id" :value="item.terminal.id">{{ localPlace(item.terminal.name) }}</option>
        </select>
      </label>
      <h3>{{ localPlace(terminal.terminal.name) }}</h3>
      <p class="comparison-note">{{ terminal.terminal.mode === 'port' ? 'Civil port' : 'Civil airport' }}</p>
      <p v-if="terminal.activeRestriction === 'blockade'">Naval blockade in effect</p>
      <p v-else-if="terminal.activeRestriction === 'conflict'">Conflict disruption in effect</p>
      <PortDetail v-if="terminal.terminal.mode==='port' && transport?.maritime" :id="terminal.terminal.id" :month="transport.maritime" :names="names" />
      <table aria-label="Terminal capacity">
        <thead><tr><th scope="col">Traffic</th><th scope="col">Monthly capacity</th><th scope="col">Available</th><th scope="col">Handled</th><th scope="col">Use</th></tr></thead>
        <tbody>
          <tr v-for="row in capacity" :key="row.key">
            <th scope="row">{{ row.label }}</th>
            <td>{{ amount(terminal.terminal.monthlyCapacity, row.key) }}<CreditButton v-if="row.key === 'food' && terminal.terminal.mode === 'port' && terminal.terminal.monthlyCapacity.food" :target="terminal.terminal.id" :subject="terminal.terminal.name" metric="portFood" /></td>
            <td>{{ amount(terminal.activity?.available, row.key) }}</td>
            <td>{{ amount(terminal.activity?.handled, row.key) }}</td>
            <td>{{ utilization(row.key) }}</td>
          </tr>
        </tbody>
      </table>
      <p v-if="!terminal.activity" class="comparison-note">Available capacity and throughput appear after a month closes.</p>
      <button v-if="terminal.activity?.causeId" class="cause-link" @click="emit('cause', terminal.activity.causeId)">
        Why did terminal capacity change? →
      </button>

      <template v-if="routes.length">
        <h3>Connected routes</h3>
        <table aria-label="Connected terminal routes">
          <thead><tr><th scope="col">Route</th><th scope="col">Handled / requested</th></tr></thead>
          <tbody>
            <tr v-for="row in routes" :key="row.traffic + row.fromTerminalId + row.toTerminalId">
              <th scope="row">
                {{ routeName(row.fromTerminalId, row.toTerminalId) }}
                <span class="comparison-note">· {{ label(row.traffic) }}</span>
              </th>
              <td>
                {{ numbers.format(row.delivered) }} / {{ numbers.format(row.requested) }}
                <button v-if="row.causeId" class="text-button" @click="emit('cause', row.causeId)">Why?</button>
                <template v-if="row.withoutRestriction != null">
                  <br>Usual throughput {{ numbers.format(row.withoutRestriction) }}
                  <br>Equivalent handling delay {{ durationLabel(row.equivalentDelayDays, 'day') }}
                  <template v-if="row.foregoneReceiptsMillionsUsd > 0">
                    <br>Gross receipts forgone {{ usd.format(row.foregoneReceiptsMillionsUsd * 1_000_000) }}
                  </template>
                </template>
                <template v-if="row.deferredEnergy > 0"><br>Energy awaiting shipment {{ numbers.format(row.deferredEnergy) }}</template>
                <template v-if="row.recoveredEnergy > 0"><br>Deferred energy delivered {{ numbers.format(row.recoveredEnergy) }}</template>
              </td>
            </tr>
          </tbody>
        </table>
      </template>
    </template>
    <p v-else-if="!transport" role="status">Loading terminals…</p>
    <template v-else>
      <p class="comparison-note">No civil port or airport in this territory.</p>
      <button v-for="{terminal:item} in nearby" :key="item.id" class="desk-row" @click="emit('nearby',item.id,item.regionId)">{{ localPlace(item.name) }} →</button>
    </template>
  </section>
</template>
