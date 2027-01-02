<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'

import { computed } from 'vue'
import { numberFormat } from './format'
import { fieldEquipmentName } from './equipment'
import EquipmentIcon from './EquipmentIcon.vue'
import { isEquipmentSymbol } from './equipment-icons'
import { t } from './observer/locale'
import type { BattleTimelineEntry, FieldFront, FrontTrend } from './api'

const props = defineProps<{ line: FieldFront; flank: 'left' | 'right'; label: string; history: BattleTimelineEntry[] }>()
const side = computed(() => props.line[props.flank])
const report = computed(() => side.value.report)
const number = numberFormat({ maximumFractionDigits: 0 })
const pct = numberFormat({ style: 'percent', maximumFractionDigits: 0 })
const amount = (n: number) => number.format(n)
const role = (key: string) => t(fieldEquipmentName(key))
const ammo: Record<string, string> = { Infantry: 'Infantry', Tank: 'Tanks', Artillery: 'Artillery', Rocket: 'Rockets', Air: 'Aircraft' }
const modes: Record<string, string> = { port: 'By sea', airport: 'By air', land: 'By land' }
const metrics = { mobility: 'Mobility', firepower: 'Artillery support', armour: 'Armoured support', precision: 'Precision',
  coordination: 'Coordination', compatibility: 'Compatibility', distribution: 'Local distribution', suppression: 'Suppressive fire',
  engineers: 'Engineering support', recovery: 'Vehicle recovery', counterBattery: 'Counter-battery fire',
  fpv: 'FPV drones', attackDrones: 'Attack drones' } as const
const log = computed(() => {
  const days = new Map<string, FrontTrend>()
  for (const day of props.history) if (day.line && day.line.on <= props.line.on) days.set(day.line.on, day.line)
  days.set(props.line.on, props.line)
  return [...days.values()].sort((a,b) => a.on.localeCompare(b.on)).map(line => {
    const own = line[props.flank].report
    const losses = own?.incidents ?? []
    const taken = (props.flank === 'left' ? line.right : line.left).report?.incidents.filter(i => i.captor) ?? []
    return { on: line.on, own, losses, taken, lost: losses.reduce((s,i) => s + i.destroyed + i.abandoned, 0),
      damage: losses.reduce((s,i) => s + i.light + i.medium + i.heavy, 0) }
  })
})
const peak = computed(() => Math.max(1, ...log.value.map(d => d.lost + d.damage)))
const stock = computed(() => {
  const rows = new Map<string, { country: string; role: string; ready: number; transit: number; reserve: number;
    repairs: number; destroyed: number; abandoned: number; captured: number; damage: number; failures: number }>()
  function row(country: string, role: string) {
    const key = country + '/' + role
    if (!rows.has(key)) rows.set(key, { country, role, ready: 0, transit: 0, reserve: 0, repairs: 0,
      destroyed: 0, abandoned: 0, captured: 0, damage: 0, failures: 0 })
    return rows.get(key)!
  }
  for (const lot of report.value?.lots ?? []) {
    const entry = row(lot.country, lot.role)
    entry.ready += lot.ready
    entry.transit += lot.transit
    entry.reserve += lot.reserve
  }
  for (const w of report.value?.workshops ?? []) row(w.country, w.role).repairs += w.repairs
  for (const day of log.value) {
    for (const loss of day.losses) {
      const entry = row(loss.country, loss.role)
      entry.destroyed += loss.destroyed
      entry.abandoned += loss.abandoned
      entry.damage += loss.light + loss.medium + loss.heavy
      entry.failures += loss.breakdown
    }
    for (const loss of day.taken) if (loss.captor) row(loss.captor, loss.role).captured += loss.abandoned
  }
  return [...rows.values()].sort((a,b) => a.country.localeCompare(b.country) || b.ready - a.ready)
})
const arrivals = computed(() => log.value.flatMap(day => {
  const countries = new Set([...(day.own?.units ?? []), ...(day.own?.lots ?? [])].map(x => x.country))
  return [...countries].map(country => ({ country, on: day.on,
    people: day.own?.units.filter(u => u.country === country).reduce((s,u) => s + u.arrived, 0) ?? 0,
    equipment: day.own?.lots.filter(l => l.country === country).reduce((s,l) => s + (l.arrived ?? 0), 0) ?? 0
  })).filter(a => a.people || a.equipment)
}).reverse())
const incoming = computed(() => report.value?.units.filter(u => u.incoming > 0)
  .sort((a,b) => (a.days || Infinity) - (b.days || Infinity)) ?? [])
const constraints = computed(() => {
  const s = side.value
  return [[s.delivery < .35, 'Critical shortage'], [s.fuel < .35, 'Fuel'], [s.parts < .35, 'Spare parts'],
    [s.fatigue > .6, 'Fatigue'], [s.isolation > 0, 'Isolation'], [s.congestion && s.congestion > .35, 'Congestion'],
    [s.report && s.report.mobility < .66, 'Difficult terrain'], [s.ammunition < .35, 'Ammunition'],
    [s.report?.units.some(u => u.integrating > 0), 'Integrating reinforcements']]
    .filter(([active]) => active).map(([,label]) => t(String(label)))
})
</script>

<template>
  <details v-if="report" class="security-relation materiel">
    <summary>{{ label }} · {{ t('Equipment and reinforcements') }}</summary>
    <p>{{ t('Current assessment') }} · <strong>{{ t(report.decision) }}</strong></p>
    <p v-if="constraints.length">{{ t('Operational constraints') }} · {{ constraints.join(' · ') }}</p>
    <p>{{ t('Operational reserve') }} {{ amount(report.reservePersonnel ?? 0) }}
      <template v-if="report.requested"> · {{ t('Allied help requested') }} {{ amount(report.requested) }}</template>
    </p>
    <Signals
      v-if="incoming.length" :title="t('Reinforcements')" kind="flow" :format="amount"
      :rows="incoming.map(r=>({name:r.country+' · '+t(modes[r.mode]??r.mode),value:r.incoming,detail:r.days?t('Arrival in days')+' '+r.days:t('Awaiting clearance')}))"
    />
    <table v-if="incoming.length">
      <thead><tr><th>{{ t('Reinforcements') }}</th><th>{{ t('Personnel') }}</th><th>{{ t('Arrival in days') }}</th></tr></thead>
      <tbody>
        <tr v-for="u of incoming" :key="u.country + u.formation">
          <th>{{ u.country }} · {{ t(modes[u.mode] ?? u.mode) }}</th>
          <td>{{ amount(u.incoming) }}</td><td>{{ u.days || t('Awaiting clearance') }}</td>
        </tr>
      </tbody>
    </table>
    <p v-else>{{ t('No reinforcements in transit') }}</p>
    <div v-if="stock.length" class="scroll" tabindex="0">
      <table>
        <caption>{{ t('Opening strength') }} · {{ t(line.on) }}</caption>
        <thead><tr><th>{{ t('Equipment') }}</th><th>{{ t('Allocated') }}</th><th>{{ t('In transit') }}</th>
          <th>{{ t('Combat ready') }}</th><th>{{ t('Reserve') }}</th><th>{{ t('In repair nationwide') }}</th></tr></thead>
        <tbody>
          <tr v-for="r of stock" :key="r.country + r.role">
            <th><EquipmentIcon v-if="isEquipmentSymbol(r.role)" :kind="r.role" compact />{{ r.country }} · {{ role(r.role) }}</th>
            <td>{{ amount(r.ready + r.transit + r.reserve) }}</td>
            <td>{{ amount(r.transit) }}</td><td>{{ amount(r.ready) }}</td><td>{{ amount(r.reserve) }}</td><td>{{ amount(r.repairs) }}</td>
          </tr>
        </tbody>
      </table>
    </div>
    <table>
      <thead><tr><th>{{ t('Ammunition') }}</th><th>{{ t('Stock') }}</th><th>{{ t('Days at current consumption') }}</th></tr></thead>
      <tbody>
        <tr v-for="m of report.ammunition" :key="m.class">
          <th>{{ t(ammo[m.class] ?? m.class) }}</th><td>{{ pct.format(m.balance) }}</td>
          <td>{{ m.used ? m.days.toLocaleString() : '–' }}</td>
        </tr>
      </tbody>
    </table>
    <details>
      <summary>{{ t('Combat effectiveness') }}</summary>
      <dl>
        <div v-for="(labelText, key) of metrics" :key="key">
          <dt><EquipmentIcon v-if="key === 'fpv' || key === 'attackDrones'" :kind="key" compact />{{ t(labelText) }}</dt>
          <dd>{{ pct.format(report[key]) }}</dd>
        </div>
      </dl>
    </details>
    <details>
      <summary>{{ t('Equipment losses') }} · {{ t(log[0]!.on) }} – {{ t(line.on) }}</summary>
      <div class="bars">
        <div v-for="day of log" :key="day.on" :title="t(day.on) + ' · ' + day.lost + ' / ' + day.damage">
          <i :style="{ height: (100 * day.lost / peak) + '%' }" /><i :style="{ height: (100 * day.damage / peak) + '%' }" />
        </div>
      </div>
      <small>{{ t('Red: destroyed or abandoned. Grey: damaged, including breakdowns.') }}</small>
      <div class="scroll" tabindex="0">
        <table>
          <thead><tr><th>{{ t('Equipment') }}</th><th>{{ t('Destroyed') }}</th><th>{{ t('Abandoned') }}</th>
            <th>{{ t('Damaged') }}</th><th>{{ t('Of which breakdowns') }}</th><th>{{ t('Captured equipment') }}</th></tr></thead>
          <tbody>
            <tr v-for="r of stock.filter(x => x.destroyed + x.abandoned + x.damage + x.captured)" :key="r.country + r.role">
              <th><EquipmentIcon v-if="isEquipmentSymbol(r.role)" :kind="r.role" compact />{{ r.country }} · {{ role(r.role) }}</th>
              <td>{{ r.destroyed }}</td><td>{{ r.abandoned }}</td>
              <td>{{ r.damage }}</td><td>{{ r.failures }}</td><td>{{ r.captured }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </details>
    <details v-if="arrivals.length">
      <summary>{{ t('Arrival history') }}</summary>
      <table>
        <thead><tr><th>{{ t('Date') }}</th><th>{{ t('Country') }}</th><th>{{ t('Personnel') }}</th><th>{{ t('Equipment') }}</th></tr></thead>
        <tbody><tr v-for="a of arrivals" :key="a.country + a.on"><th>{{ t(a.on) }}</th><td>{{ a.country }}</td><td>{{ amount(a.people) }}</td><td>{{ amount(a.equipment) }}</td></tr></tbody>
      </table>
    </details>
  </details>
</template>

<style scoped>
.materiel { min-width: 0; font-variant-numeric: tabular-nums; }
.scroll { overflow-x: auto; margin-block: .6rem; }
table { width: 100%; font-size: .84rem; border-collapse: collapse; }
caption, th:first-child { text-align: left; }
th, td { padding: .35rem; text-align: right; white-space: normal; }
tbody th { font-weight: normal; min-width: 8rem; }
tbody tr { border-top: 1px solid #8884; }
details details { margin: .75rem 0; }
.bars { height: 65px; display: flex; gap: 1px; border-bottom: 1px solid #8888; margin-top: .75rem; }
.bars div { flex: 1; display: flex; flex-direction: column-reverse; }
.bars i { background: #b55242; }
.bars i + i { background: #87949b; }
</style>
