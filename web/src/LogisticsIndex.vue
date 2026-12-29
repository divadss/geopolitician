<script setup lang="ts">
import CountryField from './CountryField.vue'
import { computed, ref, watch } from 'vue'
import type { SituationPoint } from './strategic-map'
import { depotRoles, depotStatus } from './logistics'
import { ammunitionTotal, tons } from './strategic'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { prefs } from './observer/preferences'
import DepotIcon from './DepotIcon.vue'

const props = defineProps<{ points: SituationPoint[] }>()
const emit = defineEmits<{ locate: [entry: SituationPoint] }>()
const owner = ref('')
const status = ref('')
const limit = ref(30)
const entries = computed(() => props.points.flatMap(point => point.warehouses.map(depot => ({
  point, depot, country: localTerritory(depot.owner),
  name: depot.role === 'National' ? t(depotRoles.National) : localTerritory(depot.regionId),
}))))
const countries = computed(() => [...new Map(entries.value.map(row => [row.depot.owner, row.country]))]
  .sort((a, b) => a[1].localeCompare(b[1], prefs.language)))
const rows = computed(() => entries.value.filter(row => (!owner.value || row.depot.owner === owner.value)
  && (!status.value || row.depot.status === status.value)))
watch([owner, status], () => { limit.value = 30 })
watch(countries, list => { if (!list.some(([id]) => id === owner.value)) owner.value = '' })
</script>

<template>
  <div class="depot-index">
    <div class="selectors">
      <CountryField>
        <select v-model="owner" :aria-label="t('Country')">
          <option value="">{{ t('All countries') }}</option>
          <option v-for="[id, country] in countries" :key="id" :value="id">{{ country }}</option>
        </select>
      </CountryField>
      <select v-model="status" :aria-label="t('Depot status')">
        <option value="">{{ t('All statuses') }}</option>
        <option v-for="({ label }, key) in depotStatus" :key="key" :value="key">{{ t(label) }}</option>
      </select>
    </div>
    <p v-if="!rows.length">{{ t('No matching depots.') }}</p>
    <button
      v-for="{ point, depot, country, name } in rows.slice(0, limit)" :key="point.key + ':' + depot.owner"
      type="button" class="depot-row" @click="emit('locate', point)"
    >
      <DepotIcon :status="depot.status" />
      <span>{{ name }}<small>{{ country }} · {{ t(depotStatus[depot.status].label) }}</small></span>
      <b v-if="!ammunitionTotal(depot.stock) && (depot.pending || depot.abandoned)">
        {{ tons(depot.pending || depot.abandoned) }}
        <small>{{ t(depot.pending ? 'Awaiting inspection' : 'Abandoned') }}</small>
      </b>
      <b v-else>{{ tons(ammunitionTotal(depot.stock)) }}</b>
    </button>
    <button v-if="rows.length > limit" type="button" class="more" @click="limit += 30">
      {{ t('Show more') }} · {{ rows.length - limit }}
    </button>
  </div>
</template>

<style scoped>
.depot-index { margin:.45rem 0; }
.selectors { display:grid; grid-template-columns:1fr 1fr; gap:.3rem; margin-bottom:.45rem; }
.selectors select { min-width:0; width:100%; padding:.22rem; font-size:.8rem; }
html[data-theme] .depot-index button { border:0; border-top:1px solid var(--line); padding:.38rem .12rem;
  display:flex; gap:.55rem; width:100%; align-items:center; text-align:left; color:var(--text); font-size:.85rem; background:transparent; }
html[data-theme] .depot-index button:hover { background:var(--raised); }
.depot-row span { flex:1; overflow-wrap:anywhere; }
.depot-row b { text-align:right; }
.depot-row small { display:block; font-size:.74rem; color:var(--muted); }
html[data-theme] .depot-index button.more { color:var(--gold); justify-content:center; }
</style>
