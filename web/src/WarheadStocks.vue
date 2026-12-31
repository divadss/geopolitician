<script setup lang="ts">
import { copy } from './folio'
import { computed } from 'vue'
import type { NuclearDoctrine, StrategicSituation } from './api'
import { warheadReport, type StrategicLocation } from './strategic-map'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { localRegion, localTerritory } from './observer/place-names'
import { depotDispatch } from './logistics'

const props = defineProps<{
  doctrine: NuclearDoctrine; countryId: string; strategic?: StrategicSituation | null; regionId?: string
}>()
const emit = defineEmits<{ locate: [target: StrategicLocation] }>()
const count = numberFormat().format
const inventory = computed(() => props.doctrine.inventory)
const inTransit = computed(() => props.regionId ? 0 : props.doctrine.inTransit ?? 0)
const transfers = computed(() => (inventory.value?.transfers ?? []).filter(move =>
  !props.regionId || props.regionId === move.origin || props.regionId === move.destination))
const changes = computed(() => {
  const recent = new Map<string, { moved: number; disabled: number; blocked: number }>()
  for (const event of props.strategic?.depotReports ?? []) {
    if (event.owner !== props.countryId || !warheadReport(event)) continue
    const total = recent.get(event.regionId) ?? { moved: 0, disabled: 0, blocked: 0 }
    if (depotDispatch(event)) total.moved += event.moved
    total.disabled += event.disabled
    total.blocked += event.blocked
    recent.set(event.regionId, total)
  }
  return recent
})
const mapped = computed(() => new Set(props.strategic?.stores
  ?.filter(s => s.countryId === props.countryId && (s.available || s.sealed || s.destroyed || s.lastHit))
  .map(s => s.regionId)))
const stores = computed(() => (inventory.value?.stores ?? [])
  .filter(s => !props.regionId || s.regionId === props.regionId)
  .map(s => ({ ...s, recent: s.regionId && changes.value.get(s.regionId),
    name: s.regionId ? localRegion({ id: s.regionId, name: s.region ?? s.regionId }) : t('Region unknown') })))
const balance = computed(() => {
  if (props.regionId) return stores.value[0]
  const { available, sealed, lost } = props.doctrine
  return { available, sealed, destroyed: lost }
})
</script>

<template>
  <section v-if="inventory && balance" class="warheads" :aria-label="t('Nuclear warheads')">
    <header>
      <strong>{{ t('Nuclear warheads') }} <b>{{ count(balance.available + balance.sealed + inTransit) }}</b></strong>
      <span v-if="!regionId">{{ copy('Opening stock','Počáteční zásoba') }} {{ count(inventory.opening) }}</span>
    </header>
    <div class="stock">
      <span>{{ t('Available reserve') }}<b>{{ count(balance.available) }}</b></span>
      <span :class="{ secured: balance.sealed }">{{ t('Secured') }}<b>{{ count(balance.sealed) }}</b></span>
      <span :class="{ damaged: balance.destroyed }">
        {{ t(!regionId && inventory.legacyLost ? 'Lost' : 'Destroyed') }}<b>{{ count(balance.destroyed) }}</b>
      </span>
    </div>
    <details v-if="transfers.length" class="warhead-stores">
      <summary>{{ t('In transit') }} · {{ count(transfers.reduce((sum, move) => sum + move.count, 0)) }}</summary>
      <div v-for="move in transfers" :key="move.eventId" class="store">
        <div class="region">
          <span>{{ localTerritory(move.origin) }} → {{ localTerritory(move.destination) }}</span>
          <b>{{ count(move.count) }}</b>
        </div>
        <small>
          {{ t(move.departed) }} · {{ t(move.paused ? 'Awaiting passage' : move.returning ? 'Returning' : move.diverted ? 'Diverted' : 'In transit') }}
          <template v-if="move.withdrawal"> · {{ t('Withdrawal before independence') }}</template>
          <template v-if="move.supervised"> · {{ t('International supervision') }}</template>
        </small>
      </div>
    </details>
    <small v-else-if="inTransit">{{ t('In transit') }} · {{ count(inTransit) }}</small>
    <div v-if="!regionId && (inventory.used || doctrine.retired || inventory.produced)" class="changes">
      <span>{{ t('Used') }} <b>{{ count(inventory.used) }}</b></span>
      <span v-if="inventory.produced">{{ copy('Produced','Vyrobeno') }} <b>{{ count(inventory.produced) }}</b></span>
      <span>{{ t('Dismantled') }} <b>{{ count(doctrine.retired) }}</b></span>
    </div>
    <small v-if="!regionId && inventory.migrated">
      {{ t('Counts reflect the proportions in the older save.') }}
      <template v-if="inventory.legacyLost || inventory.legacyUsed">
        {{ t('Of which before conversion') }} · {{ t('Used') }} {{ count(inventory.legacyUsed ?? 0) }}
        · {{ t('Lost') }} {{ count(inventory.legacyLost ?? 0) }}
      </template>
    </small>
    <details v-if="stores.length" :key="regionId ?? countryId" class="warhead-stores" :open="!!regionId">
      <summary>{{ t('Regional stocks') }} · {{ stores.length }}</summary>
      <div v-for="store in stores" :key="store.regionId ?? 'unknown'" class="store">
        <div class="region">
          <button
            v-if="store.regionId && (mapped.has(store.regionId) || store.recent)" type="button" class="text-button"
            :aria-label="t('Show on map') + ' · ' + store.name"
            @click="emit('locate', { kind: 'store', id: store.regionId })"
          >{{ store.name }} →</button>
          <span v-else>{{ store.name }}</span>
          <b>{{ count(store.available + store.sealed) }}</b>
        </div>
        <div v-if="!regionId && (store.sealed || store.destroyed)" class="changes">
          <span>{{ t('Available') }} {{ count(store.available) }}</span>
          <span v-if="store.sealed" class="secured">{{ t('Secured') }} {{ count(store.sealed) }}</span>
          <span v-if="store.destroyed" class="damaged">{{ t('Destroyed') }} {{ count(store.destroyed) }}</span>
        </div>
        <small v-if="store.custody">
          {{ t(store.custody.status) }} · {{ t(store.custody.since) }}
          <template v-if="store.custody.controller"> · {{ localTerritory(store.custody.controller) }}</template>
        </small>
        <small v-else-if="store.sealed && store.blocked" class="blocked">{{ t('Loss of territorial control') }}</small>
        <small v-if="store.sealed && store.securedOn">
          {{ t('Secured since') }} <time :datetime="store.securedOn">{{ t(store.securedOn) }}</time>
        </small>
        <small v-if="store.recent && (store.recent.moved || store.recent.disabled || store.recent.blocked)">
          {{ t('7 days') }}
          <template v-if="store.recent.moved"> · {{ t('Warheads evacuated') }} {{ count(store.recent.moved) }}</template>
          <template v-if="store.recent.disabled"> · {{ t('Warheads disabled') }} {{ count(store.recent.disabled) }}</template>
          <template v-if="store.recent.blocked"> · {{ t('Blocked') }} {{ count(store.recent.blocked) }}</template>
        </small>
        <small v-if="store.lastHit">
          {{ t('Last hit') }} · <time :datetime="store.lastHit">{{ t(store.lastHit) }}</time>
          <template v-if="store.lastDestroyed"> · {{ t('Destroyed') }} {{ count(store.lastDestroyed) }}</template>
          <template v-if="store.lastSealed"> · {{ t('Secured') }} {{ count(store.lastSealed) }}</template>
        </small>
      </div>
    </details>
  </section>
</template>

<style scoped>
.warheads { font-size:.84rem; font-variant-numeric:tabular-nums; margin:.4rem 0; border-top:1px solid var(--line); padding-top:.55rem; }
.warheads header, .changes, .region { display:flex; align-items:baseline; flex-wrap:wrap; gap:.2rem .7rem; }
.warheads header, .region { justify-content:space-between; }
.warheads header b { color:var(--text); font:1.13rem var(--serif); margin-left:.25rem; }
.warheads header span, .warheads small, .changes { color:var(--muted); font-size:.78rem; }
.warheads small { display:block; margin-top:.24rem; }
.stock { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); margin:.45rem 0; }
.stock span { display:flex; flex-direction:column; justify-content:space-between; padding-inline:.45rem; color:var(--muted); border-left:1px solid var(--line); overflow-wrap:anywhere; font-size:.79rem; }
.stock span:first-child { border:0; padding-left:0; }
.stock b { color:var(--text); font-size:.9rem; }
.changes .damaged, .damaged b, .store .blocked { color:var(--bad); }
.changes .secured, .secured b { color:var(--gold); }
.warheads .warhead-stores { border-block:1px solid var(--line); margin:.4rem 0; }
.warhead-stores summary { padding:.42rem 0; }
.store { padding:.28rem 0; border-top:1px solid var(--line); }
.region > :first-child { flex:1 1 7rem; overflow-wrap:anywhere; text-align:left; }
.region button { padding:0; font-size:inherit; min-height:1.8rem; }
.store .changes { gap:.1rem .5rem; }
</style>
