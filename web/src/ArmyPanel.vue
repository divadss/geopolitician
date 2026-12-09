<script setup lang="ts">
import { ref, shallowRef, watch } from 'vue'
import { request } from './api'
import type { RegionalArmy } from './api'
import { flagAsset } from './map-assets'

const props = defineProps<{
  worldId: string; countryId: string; regionId: string; archiveDate: string; currentDate: string
}>()
const emit = defineEmits<{ defense: [id: string, name: string] }>()
const army = shallowRef<RegionalArmy>()
const error = ref('')
const number = new Intl.NumberFormat('en')
const branches: Record<string, string> = {
  Land: 'Ground forces', Navy: 'Naval forces', Air: 'Air forces', Joint: 'Joint services',
  Strategic: 'Strategic personnel', Unallocated: 'Service unclassified',
}
const estimatedTypes: Record<string, string> = {
  Land: 'Infantry, engineers and ground support',
  Navy: 'Crews and shore support',
  Air: 'Aircrew and ground support',
  Joint: 'Command, logistics and medical support',
}

watch(() => [props.worldId, props.countryId, props.regionId, props.archiveDate, props.currentDate],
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
      <p><strong>{{ number.format(army.personnel) }}</strong> active personnel in the region</p>
      <table aria-label="Types of units">
        <thead>
          <tr>
            <th scope="col">Service</th>
            <th v-if="army.evidence === 'Estimated'" scope="col">Modeled unit types</th>
            <th scope="col">Personnel</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="unit in army.units" :key="unit.branch">
            <th scope="row">{{ branches[unit.branch] ?? unit.branch }}</th>
            <td v-if="army.evidence === 'Estimated'">{{ estimatedTypes[unit.branch] ?? 'Unspecified' }}</td>
            <td>{{ number.format(unit.personnel) }}</td>
          </tr>
        </tbody>
      </table>
      <p v-if="army.nationalPersonnel != null">Total national force · {{ number.format(army.nationalPersonnel) }}</p>
      <p>{{ army.source }}</p>
      <button type="button" class="text-button" @click="emit('defense', army.countryId, army.country)">National defense accounts</button>
    </template>
    <p v-else role="status">Loading regional army…</p>
  </section>
</template>
