<script setup lang="ts">
import { computed } from 'vue'
import type { RegionalArmy } from './api'
import EquipmentIcon from './EquipmentIcon.vue'
import EquipmentTable from './EquipmentTable.vue'
import { equipmentNames } from './equipment'
import { t } from './observer/locale'
import { prefs } from './observer/preferences'

const props = defineProps<{ army: RegionalArmy }>()
const personnel = computed(() => props.army.units
  .filter(unit => unit.branch === 'Navy').reduce((total, unit) => total + unit.personnel, 0))
const formations = computed(() => props.army.formations.filter(item => item.branch === 'Navy' && item.personnel > 0))
const categories = ['SurfaceShips', 'AircraftCarriers', 'Submarines'] as const
const vessels = computed(() => categories.map(category => {
  const entries = props.army.equipment.filter(item => item.category === category)
  const count = entries.some(item => item.count != null)
    ? entries.reduce((sum, item) => sum + (item.count ?? 0), 0) : null
  return { category, count, entries }
}))
const inventory = computed(() => vessels.value.flatMap(item => item.entries)
  .filter(item => item.count != null ? item.count > 0 : item.level != null))
// The game tracks aircraft by air service, without individual deck assignments.
// Never count a nearby airfield's inventory as part of this fleet.
const carrierAviation = computed(() =>
  inventory.value.some(item => item.category === 'AircraftCarriers' && (item.count ?? 0) > 0) &&
  props.army.nationalEquipment.some(item => item.category === 'Aircraft' && (item.count ?? 0) > 0))
const number = (value: number) => value.toLocaleString(prefs.language)
</script>

<template>
  <p v-if="!personnel" role="status">No fleet from this country is present in this area.</p>
  <template v-else>
    <dl class="fleet-summary">
      <div><dt>Naval personnel</dt><dd>{{ number(personnel) }}</dd></div>
      <div v-for="item in vessels" :key="item.category">
        <dt>{{ t(equipmentNames[item.category]) }}</dt>
        <dd>{{ item.count == null ? '—' : number(item.count) }}</dd>
      </div>
    </dl>
    <div v-if="carrierAviation" class="carrier-aviation">
      <EquipmentIcon category="Aircraft" :model="null" />
      <div>
        <strong>Carrier aircraft</strong>
        <span>Estimated presence</span>
        <p>The simulation does not track the number of aircraft on board.</p>
      </div>
    </div>
    <section v-if="inventory.length" class="fleet-equipment" aria-label="Fleet equipment">
      <h3>Fleet equipment</h3>
      <EquipmentTable :equipment="inventory" by-group />
    </section>
    <template v-if="formations.length">
      <h4>Naval formations</h4>
      <table aria-label="Naval formations">
        <thead><tr><th>Home base</th><th>Personnel</th><th>Status</th></tr></thead>
        <tbody>
          <tr v-for="item in formations" :key="item.id">
            <th scope="row">{{ item.home }}</th>
            <td>{{ number(item.personnel) }}</td>
            <td>
              <template v-if="item.movement">Sailing to {{ item.movement.destination }}</template>
              <template v-else-if="item.mission">Deployed</template>
              <template v-else-if="item.resting">Resting</template>
              <template v-else>Stationed</template>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </template>
</template>

<style scoped>
.fleet-summary { margin: 0 0 1.25rem; font-size: .9rem; font-variant-numeric: tabular-nums; }
.fleet-summary dd { font-weight: 600; }
.fleet-equipment { margin-block: 1.15rem; }
.carrier-aviation { display: flex; align-items: center; gap: .65rem; padding: .65rem; background: var(--raised); border-radius: .45rem; font-size: .85rem; }
.carrier-aviation svg { flex: none; width: 2rem; height: 1.75rem; padding: .2rem; border-radius: .35rem; background: #29444a; color: #b6e3d3; }
.carrier-aviation span { display: inline-block; margin-inline-start: .45rem; color: var(--gold); font-size: .75rem; }
.carrier-aviation p { margin: .2rem 0 0; color: var(--muted); font-size: .78rem; }
table { font-size: .85rem; overflow-wrap: anywhere; }
td:nth-child(2) { white-space: nowrap; }
</style>
