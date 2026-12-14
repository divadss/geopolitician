<script setup lang="ts">
import { numberFormat } from './format'
import { computed, ref, shallowRef, watch } from 'vue'
import { request } from './api'
import type { RegionalArmy } from './api'
import { flagAsset } from './map-assets'
import { t } from './observer/locale'
import { displayCountry } from './observer/preferences'
import FleetDetail from './FleetDetail.vue'
import EquipmentTable from './EquipmentTable.vue'

const props = defineProps<{
  worldId: string; countryId: string; regionId: string; archiveDate: string; revision: number; canControl: boolean; paused: boolean
  fleetOnly?: boolean
}>()
const emit = defineEmits<{ defense: [id: string, name: string]; ordered: [] }>()
const army = shallowRef<RegionalArmy>()
const error = ref('')
const splitPersonnel = ref<number>()
const mergePartner = ref('')
const selectedAction = ref<{ id: string; kind: 'army-split' | 'army-merge' }>()
type Formation = RegionalArmy['formations'][number]
const orderMessage = ref('')
const orderPending = ref(false)
const traveling = computed(() => army.value?.formations.reduce((sum, item) => sum + (item.movement ? item.personnel : 0), 0) ?? 0)
const number = numberFormat()
const branches: Record<string, string> = {
  Land: 'Ground forces', Navy: 'Naval forces', Air: 'Air forces', Joint: 'Joint services',
  Strategic: 'Strategic personnel', Unallocated: 'Service unclassified',
}
const movements = { Transfer: 'Moving to', Deployment: 'Deploying to', Return: 'Returning to', Cruise: 'Sailing to' }
const unitTypes: Record<string, string> = {
  Land: 'Infantry, engineers and ground support',
  Navy: 'Crews and shore support',
  Air: 'Aircrew and ground support',
  Joint: 'Command, logistics and medical support',
}

function partners(item: Formation) {
  return army.value?.formations.filter(other => other.id !== item.id && other.branch === item.branch &&
    other.mobility === item.mobility && other.home === item.home && !other.movement && !other.mission &&
    !other.equipmentCrew && !other.detachment) ?? []
}

async function sendOrder(kind: 'army-split' | 'army-merge', item: Formation, fields: {
  personnel?: number; mergeWith?: string
}) {
  if (!props.canControl || !army.value?.commandable || !props.paused || orderPending.value) return
  orderPending.value = true
  orderMessage.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        id: crypto.randomUUID(), kind, army: {
          countryId: props.countryId, formationId: item.id, expectedRevision: army.value.revision, ...fields,
        },
      }),
    })
    selectedAction.value = undefined
    orderMessage.value = 'Formation order recorded.'
    emit('ordered')
  } catch (reason) {
    orderMessage.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    orderPending.value = false
  }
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
      const result = await request<RegionalArmy>(base + query, { signal: controller.signal })
      if (!controller.signal.aborted) army.value = result
    } catch (reason) {
      if (!controller.signal.aborted) error.value = reason instanceof Error ? reason.message : String(reason)
    }
  }, { immediate: true })

</script>

<template>
  <section class="security-panel" :aria-label="t(fleetOnly ? 'Naval fleet' : 'Regional army')">
    <p v-if="error" role="status">{{ error }}</p>
    <template v-else-if="army">
      <h3 class="battle-participant" :class="{ 'fleet-country': fleetOnly }">
        <svg v-if="army.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(army.flag)" width="100%" height="100%" /></svg>
        <template v-if="fleetOnly">{{ displayCountry({ id: army.countryId, name: army.country }) }}</template>
        <template v-else>{{ army.country }} · {{ army.region }}</template>
      </h3>
      <p v-if="army.seaAreaKm2">Sea region · {{ number.format(Math.round(army.seaAreaKm2)) }} km²</p>
      <FleetDetail v-if="fleetOnly" :army="army" />
      <template v-else>
        <p v-if="army.personnel">
          <strong>{{ number.format(army.personnel - traveling) }}</strong> stationed in the region
          <template v-if="traveling"> · {{ number.format(traveling) }} in transit</template>
        </p>
        <p v-else>No active personnel from this country in the region.</p>
        <template v-if="army.formations.length">
          <h3>Formations</h3>
          <ul aria-label="Formation roster">
            <li v-for="item in army.formations" :key="item.id">
              {{ item.equipmentCrew ? 'Equipment crew' : (branches[item.branch] ?? item.branch) }}<template v-if="item.detachment"> detachment</template> · {{ number.format(item.personnel) }}
              <template v-if="item.movement">
                · {{ movements[item.movement.purpose] }} {{ item.movement.destination }}
              </template>
              <template v-else-if="item.mission">
                · {{ item.branch !== 'Land' ? 'Supporting' : item.mission.defending ? 'Defending' : 'Deployed in' }} {{ item.mission.region }}
              </template>
              <template v-else> · Stationed in {{ item.home }}</template>
              <template v-if="item.fatigue > 0"> · Fatigue {{ Math.round(item.fatigue) }} / 100</template>
              <template v-if="item.resting"> · Resting</template>
              <template v-if="item.branch === 'Land' && !item.equipmentCrew"> · {{ item.mobility ?? 'Infantry' }}</template>
              <template v-if="canControl && army.commandable && !item.movement && !item.mission">
                <template v-if="paused && !item.equipmentCrew && !item.detachment">
                  <button
                    v-if="item.personnel > 1" type="button" class="text-button" :disabled="orderPending"
                    @click="selectedAction = { id: item.id, kind: 'army-split' }; splitPersonnel = undefined"
                  >Split</button>
                  <button
                    v-if="partners(item).length" type="button" class="text-button" :disabled="orderPending"
                    @click="selectedAction = { id: item.id, kind: 'army-merge' }; mergePartner = ''"
                  >Merge</button>
                  <form
                    v-if="selectedAction?.id === item.id && selectedAction.kind === 'army-split'"
                    @submit.prevent="sendOrder('army-split', item, { personnel: splitPersonnel })"
                  >
                    <label>Personnel to split off <input v-model.number="splitPersonnel" type="number" min="1" :max="item.personnel - 1" required></label>
                    <button type="submit" :disabled="orderPending">Confirm split</button>
                  </form>
                  <form
                    v-if="selectedAction?.id === item.id && selectedAction.kind === 'army-merge'"
                    @submit.prevent="sendOrder('army-merge', item, { mergeWith: mergePartner })"
                  >
                    <label>Formation to merge
                      <select v-model="mergePartner" required>
                        <option value="" disabled>Choose a formation</option>
                        <option v-for="other in partners(item)" :key="other.id" :value="other.id">
                          {{ branches[other.branch] }} · {{ number.format(other.personnel) }}
                        </option>
                      </select>
                    </label>
                    <button type="submit" :disabled="orderPending">Confirm merge</button>
                  </form>
                </template>
              </template>
            </li>
          </ul>
          <p v-if="orderMessage" role="status">{{ orderMessage }}</p>
        </template>
        <details v-if="army.units.length" class="security-relation">
          <summary>Personnel by service</summary>
          <table aria-label="Types of units">
            <thead><tr><th scope="col">Service</th><th scope="col">Unit types</th><th scope="col">Personnel</th></tr></thead>
            <tbody>
              <tr v-for="unit in army.units" :key="unit.branch">
                <th scope="row">{{ branches[unit.branch] ?? unit.branch }}</th>
                <td>{{ unitTypes[unit.branch] ?? 'Support personnel' }}</td>
                <td>{{ number.format(unit.personnel) }}</td>
              </tr>
            </tbody>
          </table>
        </details>
        <section v-if="army.equipment.length || army.airDefense" class="army-equipment" aria-label="Regional equipment">
          <h3>Regional equipment</h3>
          <EquipmentTable :equipment="army.equipment" :air-defense="army.airDefense" />
        </section>
      </template>
      <button type="button" class="overview-link" @click="emit('defense', army.countryId, army.country)">
        <template v-if="fleetOnly">National military overview</template>
        <template v-else>{{ army.country }} military overview</template>
        <span aria-hidden="true">&rarr;</span>
      </button>
    </template>
    <p v-else role="status">{{ t(fleetOnly ? 'Loading fleet…' : 'Loading regional army…') }}</p>
  </section>
</template>

<style scoped>
.fleet-country { margin-block: 1rem .5rem; font-size: 1rem; gap: .55rem; }
.fleet-country svg { width: 24px; height: 18px; }
.army-equipment {
  margin-block: 1.15rem;
}
.army-equipment h3 {
  margin-bottom: .45rem;
}
</style>
