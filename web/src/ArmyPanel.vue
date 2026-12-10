<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { request } from './api'
import type { RegionalArmy } from './api'
import { flagAsset } from './map-assets'
import EquipmentIcon from './EquipmentIcon.vue'
import { equipmentNames } from './equipment'

const props = defineProps<{
  worldId: string; countryId: string; regionId: string; archiveDate: string; revision: number
}>()
const emit = defineEmits<{ defense: [id: string, name: string] }>()
const army = shallowRef<RegionalArmy>()
const error = ref('')
const traveling = computed(() => army.value?.formations.reduce((sum, item) => sum + (item.movement ? item.personnel : 0), 0) ?? 0)
const number = new Intl.NumberFormat('en')
const branches: Record<string, string> = {
  Land: 'Ground forces', Navy: 'Naval forces', Air: 'Air forces', Joint: 'Joint services',
  Strategic: 'Strategic personnel', Unallocated: 'Service unclassified',
}
const movements = { Transfer: 'Moving to', Deployment: 'Deploying to', Return: 'Returning to' }
const unitTypes: Record<string, string> = {
  Land: 'Infantry, engineers and ground support',
  Navy: 'Crews and shore support',
  Air: 'Aircrew and ground support',
  Joint: 'Command, logistics and medical support',
}

watch(() => [props.worldId, props.countryId, props.regionId, props.archiveDate, props.revision],
  async (keys, previous, onCleanup) => {
    const controller = new AbortController()
    onCleanup(() => controller.abort())
    if (!previous || keys.slice(0, 4).some((value, index) => value !== previous[index])) army.value = undefined
    error.value = ''
    const base = '/' + [props.worldId, 'armies', props.countryId, props.regionId].map(encodeURIComponent).join('/')
    const query = props.archiveDate ? '?' + new URLSearchParams({ date: props.archiveDate }) : ''
    try {
      army.value = await request<RegionalArmy>(base + query, { signal: controller.signal })
    } catch (reason) {
      if (!controller.signal.aborted) error.value = reason instanceof Error ? reason.message : String(reason)
    }
  }, { immediate: true })

</script>

<template>
  <section class="security-panel" aria-label="Regional army">
    <p v-if="error" role="status">{{ error }}</p>
    <template v-else-if="army">
      <h3 class="battle-participant">
        <svg v-if="army.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(army.flag)" width="100%" height="100%" /></svg>
        {{ army.country }} · {{ army.region }}
      </h3>
      <p v-if="army.personnel">
        <strong>{{ number.format(army.personnel - traveling) }}</strong> stationed in the region
        <template v-if="traveling"> · {{ number.format(traveling) }} in transit</template>
      </p>
      <p v-else>No active personnel from this country in the region.</p>
      <section v-if="army.equipment.length || army.airDefense" class="army-equipment" aria-label="Equipment">
        <h3>Equipment</h3>
        <table aria-label="Equipment inventory">
          <thead>
            <tr>
              <th scope="col">Type</th>
              <th scope="col">Quantity</th>
              <th scope="col">Strength</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="item in army.equipment" :key="item.category + '/' + (item.model ?? '')">
              <th scope="row">
                <span class="equipment-type">
                  <EquipmentIcon :category="item.category" :model="item.model" />
                  <span>
                    {{ item.model ?? equipmentNames[item.category] }}
                    <small v-if="item.model">{{ equipmentNames[item.category] }}</small>
                  </span>
                </span>
              </th>
              <td>{{ item.count == null ? '—' : number.format(item.count) }}</td>
              <td>
                <span v-if="item.level != null" class="equipment-score">
                  {{ item.level }}<span> / 100</span>
                </span>
                <span v-else>—</span>
              </td>
            </tr>
            <tr v-if="army.airDefense">
              <th scope="row">
                <span class="equipment-type">
                  <EquipmentIcon category="AirDefense" :model="null" />
                  Air defense systems
                </span>
              </th>
              <td>{{ number.format(army.airDefense.systems) }}</td>
              <td class="equipment-score">{{ army.airDefense.level }}<span> / 100</span></td>
            </tr>
          </tbody>
        </table>
      </section>
      <table v-if="army.units.length" aria-label="Types of units">
        <thead>
          <tr>
            <th scope="col">Service</th>
            <th scope="col">Unit types</th>
            <th scope="col">Personnel</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="unit in army.units" :key="unit.branch">
            <th scope="row">{{ branches[unit.branch] ?? unit.branch }}</th>
            <td>{{ unitTypes[unit.branch] ?? 'Unspecified' }}</td>
            <td>{{ number.format(unit.personnel) }}</td>
          </tr>
        </tbody>
      </table>
      <p v-if="army.nationalPersonnel != null">Total national force · {{ number.format(army.nationalPersonnel) }}</p>
      <template v-if="army.formations.length">
        <h3>Formations</h3>
        <ul aria-label="Formation roster">
          <li v-for="item in army.formations" :key="item.id">
            {{ branches[item.branch] ?? item.branch }}<template v-if="item.detachment"> detachment</template> · {{ number.format(item.personnel) }}
            <template v-if="item.movement">
              · {{ movements[item.movement.purpose] }} {{ item.movement.destination }} · arrival {{ item.movement.arrivesOn }}
            </template>
            <template v-else-if="item.mission">
              · {{ item.branch !== 'Land' ? 'Supporting' : item.mission.defending ? 'Defending' : 'Deployed in' }} {{ item.mission.region }}
            </template>
            <template v-else> · Based in {{ item.home }}</template>
            <template v-if="item.branch === 'Land'"> · {{ item.mobility ?? 'Infantry' }}</template>
          </li>
        </ul>
      </template>
      <button type="button" class="text-button" @click="emit('defense', army.countryId, army.country)">National defense accounts</button>
    </template>
    <p v-else role="status">Loading regional army…</p>
  </section>
</template>

<style scoped>
.army-equipment {
  margin-block: 1.15rem;
}
.army-equipment h3 {
  margin-bottom: .45rem;
}
.army-equipment th + th,
.army-equipment td {
  text-align: right;
}
.army-equipment td {
  vertical-align: middle;
  font-variant-numeric: tabular-nums;
}
.equipment-type {
  display: flex;
  align-items: center;
  gap: .55rem;
}
.equipment-type small {
  display: block;
  color: var(--muted);
  font-weight: normal;
}
.equipment-type svg {
  flex: none;
  width: 2rem;
  height: 1.75rem;
  padding: .2rem;
  border-radius: .35rem;
  background: #29444a;
  color: #b6e3d3;
}
.equipment-score {
  white-space: nowrap;
}
.equipment-score span {
  color: var(--muted);
}
</style>
