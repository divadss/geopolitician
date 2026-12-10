<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { request } from './api'
import type { RegionalArmy } from './api'
import { flagAsset } from './map-assets'

const props = defineProps<{
  worldId: string; countryId: string; regionId: string; archiveDate: string; revision: number; paused: boolean
}>()
const emit = defineEmits<{ defense: [id: string, name: string]; updated: [] }>()
const army = shallowRef<RegionalArmy>()
const error = ref('')
const orderError = ref('')
const sending = ref(false)
const selection = ref('')
const destination = ref('')
const splitCount = ref<number | null>(null)
const mergeWith = ref('')
const formation = computed(() => army.value?.formations.find(item => item.id === selection.value) ?? army.value?.formations[0])
const mergeCandidates = computed(() => army.value?.formations.filter(item =>
  item.id !== formation.value?.id && item.branch === formation.value?.branch && !item.movement &&
  (item.mobility ?? 'Infantry') === (formation.value?.mobility ?? 'Infantry') &&
  item.mission?.battleId === formation.value?.mission?.battleId) ?? [])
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

async function submit(kind: 'army-move' | 'army-split' | 'army-merge') {
  if (!formation.value || !army.value?.commandable || !props.paused || sending.value || props.archiveDate) return
  sending.value = true
  orderError.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind, army: {
        countryId: props.countryId, formationId: formation.value.id, expectedRevision: army.value.revision,
        ...(kind === 'army-move' && { destinationRegionId: destination.value }),
        ...(kind === 'army-split' && { personnel: splitCount.value }),
        ...(kind === 'army-merge' && { mergeWith: mergeWith.value }),
      } }),
    })
    destination.value = ''
    splitCount.value = null
    mergeWith.value = ''
    emit('updated')
  } catch (reason) {
    orderError.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    sending.value = false
  }
}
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
          <li v-for="(item, index) in army.formations" :key="item.id">
            {{ index + 1 }} · {{ branches[item.branch] ?? item.branch }} · {{ number.format(item.personnel) }}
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
        <template v-if="army.commandable && formation">
          <p v-if="!paused">Pause the world to issue an order.</p>
          <fieldset class="formation-orders" :disabled="!paused || sending">
            <legend>Formation orders</legend>
            <label>
              Formation
              <select aria-label="Formation" :value="formation.id" @change="selection = ($event.target as HTMLSelectElement).value; destination = ''; mergeWith = ''">
                <option v-for="(item, index) in army.formations" :key="item.id" :value="item.id">
                  {{ index + 1 }} · {{ branches[item.branch] ?? item.branch }} · {{ number.format(item.personnel) }}
                </option>
              </select>
            </label>
            <template v-if="!formation.movement">
              <label>
                Destination
                <select v-model="destination" aria-label="Destination">
                  <option value="">Choose a region</option>
                  <option v-for="region in formation.destinations" :key="region.id" :value="region.id">
                    {{ region.name }} · {{ region.days }} {{ region.days === 1 ? 'day' : 'days' }}
                  </option>
                </select>
              </label>
              <button type="button" :disabled="!destination" @click="submit('army-move')">Order movement</button>
              <label v-if="formation.personnel > 1">
                Personnel to split
                <input v-model.number="splitCount" type="number" min="1" :max="formation.personnel - 1" step="1">
              </label>
              <button
                v-if="formation.personnel > 1" type="button"
                :disabled="splitCount == null || !Number.isInteger(splitCount) || splitCount <= 0 || splitCount >= formation.personnel"
                @click="submit('army-split')"
              >Split formation</button>
              <template v-if="mergeCandidates.length">
                <label>
                  Merge with
                  <select v-model="mergeWith" aria-label="Merge with">
                    <option value="">Choose another formation</option>
                    <option v-for="item in mergeCandidates" :key="item.id" :value="item.id">
                      {{ army.formations.indexOf(item) + 1 }} · {{ branches[item.branch] ?? item.branch }} · {{ number.format(item.personnel) }}
                    </option>
                  </select>
                </label>
                <button type="button" :disabled="!mergeWith" @click="submit('army-merge')">Merge formations</button>
              </template>
            </template>
            <p v-else>This formation has a movement order.</p>
          </fieldset>
          <p v-if="orderError" role="alert">{{ orderError }}</p>
        </template>
      </template>
      <button type="button" class="text-button" @click="emit('defense', army.countryId, army.country)">National defense accounts</button>
    </template>
    <p v-else role="status">Loading regional army…</p>
  </section>
</template>
