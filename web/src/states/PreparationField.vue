<script setup lang="ts">
import { computed } from 'vue'
import { tx } from './catalog'
import { preparationLabel } from './actions'
import { preparationModes, type PreparationMode } from './model'

const preparation = defineModel<PreparationMode>({ required: true })
const preparationHint = computed(() => ({
  immediate: tx('Declare upon approval, without waiting for troops or supplies.', 'Vyhlásit po schválení i bez přesunu vojáků a zásob.'),
  rapid: tx('A smaller force with less time to build reserves.', 'Menší síly s kratším časem na doplnění zásob.'),
  standard: tx('Wait for units and supplies to assemble.', 'Počkat na soustředění jednotek a zásob.'),
  thorough: tx('Larger forces require more time and spending.', 'Větší síly vyžadují delší přípravu a vyšší výdaje.'),
  covert: tx('Smaller, slower movements reduce the risk of detection.', 'Menší a pomalejší přesuny snižují riziko odhalení.'),
  automatic: tx('The staff considers readiness and may call off the attack if the defence is too strong.', 'Štáb posoudí připravenost a při silné obraně může útok odvolat.'),
})[preparation.value])
</script>

<template>
  <label>{{ tx('Start of hostilities', 'Zahájení války') }}
    <select v-model="preparation" data-testid="war-preparation">
      <option v-for="mode in preparationModes" :key="mode" :value="mode">{{ preparationLabel(mode) }}</option>
    </select>
  </label>
  <small>{{ preparationHint }}</small>
</template>
