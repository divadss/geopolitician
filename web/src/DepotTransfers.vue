<script setup lang="ts">
import { ref } from 'vue'
import type { LogisticsTransfer } from './api'
import { transitStates } from './logistics'
import { ammunitionTotal, lossBreakdown, tons } from './strategic'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { numberFormat } from './format'

const props = defineProps<{ transfers: LogisticsTransfer[]; locations: Set<string>; selected?: string }>()
const emit = defineEmits<{ locate: [key: string, shipment: string] }>()
const limit = ref(props.selected ? 2 : 16)
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const count = numberFormat().format
function other(move: LogisticsTransfer, selected?: string) {
  return move.from === selected ? move.to : move.from
}
</script>

<template>
  <div v-for="move in transfers.slice(0, limit)" :key="move.id" class="shipment">
    <div>
      <button
        type="button" class="transfer-link"
        :disabled="!locations.has(other(move, selected)) || move.from === move.to"
        @click="emit('locate', other(move, selected), move.id)"
      >
        <template v-if="move.from === move.to">{{ localTerritory(move.from) }}</template>
        <template v-else>{{ localTerritory(move.from) }} → {{ localTerritory(move.to) }}</template>
      </button>
      <b>{{ move.warheads ? t('Warheads') + ' ' + count(move.warheads) : tons(ammunitionTotal(move.rounds)) }}</b>
    </div>
    <small>
      {{ t(move.kind === 'Evacuation' ? 'Evacuation' : 'Resupply') }} · {{ t(transitStates[move.status]) }}
      · {{ percent(move.progress) }} · {{ t(move.departed) }}
    </small>
    <small v-if="selected && !move.warheads">{{ lossBreakdown(move.rounds) }}</small>
  </div>
  <button v-if="transfers.length > limit" type="button" class="transfer-link" @click="limit += 16">
    {{ t('Show more') }} · {{ transfers.length - limit }}
  </button>
</template>

<style scoped>
.shipment { border-top:1px solid var(--line); padding-bottom:.25rem; overflow-wrap:anywhere; }
.shipment > div { display:flex; gap:.3rem; align-items:baseline; justify-content:space-between; }
.shipment b { white-space:nowrap; }
.shipment small { color:var(--muted); font-size:.75rem; display:block; }
html[data-theme] .shipment .transfer-link { color:var(--gold); border:0; background:none; padding:.35rem 0; text-align:left; font-size:.82rem; min-height:32px; }
html[data-theme] .shipment .transfer-link:hover { text-decoration:underline; }
</style>
