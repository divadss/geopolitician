<script setup lang="ts">
import { durationLabel, numberFormat } from './format'
import type { Journey } from './api'
import { formatMoney } from './money'
import { localPlace } from './observer/place-names'

defineProps<{ items: Journey[]; active?: string; compact?: boolean }>()
defineEmits<{ follow: [item: Journey]; unfollow: [] }>()
const number = numberFormat({ maximumFractionDigits: 0 })
const percent = numberFormat({ style: 'percent' })
const modes: Record<string, string> = { Sea: 'By sea', Air: 'By air', Foot: 'On foot', Rail: 'By rail', Road: 'By road' }
</script>

<template>
  <section v-if="items.length" aria-label="Formation journeys" class="journeys">
    <h3 v-if="!compact">In transit · {{ number.format(items.reduce((sum, item) => sum + item.personnel, 0)) }} personnel</h3>
    <article v-for="item in items" :key="item.id" :class="{ tracked: active === item.id }">
      <div class="journey-heading">
        <strong>{{ item.branch }} · {{ item.purpose }} · {{ number.format(item.personnel) }}</strong>
        <button type="button" class="text-button" @click="active === item.id ? $emit('unfollow') : $emit('follow', item)">
          {{ active === item.id ? 'Stop following' : 'Follow on map' }}
        </button>
      </div>
      <div>{{ localPlace(item.path[item.legIndex]?.name ?? '') }} → {{ localPlace(item.destination.name) }}</div>
      <strong v-if="item.waiting" class="journey-wait">{{ item.waiting }}</strong>
      <template v-else-if="item.path[item.legIndex + 1]">
        <progress :value="item.legProgress" max="1" aria-label="Current leg" />
        <small>
          <template v-if="item.mode">{{ modes[item.mode] ?? item.mode }} · </template>
          {{ percent.format(item.legProgress) }} to {{ localPlace(item.path[item.legIndex + 1]?.name ?? '') }}
        </small>
      </template>
      <small>
        {{ durationLabel(item.elapsedDays, 'day') }} · {{ number.format(item.distanceKm) }} km · Fatigue {{ number.format(item.fatigue) }} / 100
      </small>
      <details>
        <summary>Route and costs · {{ formatMoney(item.costs.total, item.currencyId, item.unitsPerDollar) }}</summary>
        <p>{{ item.path.map(point => localPlace(point.name)).join(' → ') }}</p>
        <p>{{ item.reroutes }} route changes · {{ item.waitingDays }} days waiting or resting</p>
        <p v-for="permit in item.transit" :key="permit.countryId">{{ permit.countryId }} · {{ permit.basis }} transit</p>
        <dl>
          <div v-for="key in (['transport', 'allowances', 'lodging', 'civil', 'transit'] as const)" :key="key">
            <dt>{{ key.charAt(0).toUpperCase() + key.slice(1) }}</dt>
            <dd>{{ formatMoney(item.costs[key], item.currencyId, item.unitsPerDollar) }}</dd>
          </div>
        </dl>
      </details>
    </article>
  </section>
</template>

<style scoped>
.journeys article { display: grid; gap: .38rem; background: var(--raised); border: 1px solid var(--line); padding: .8rem; border-radius: 8px; margin: .55rem 0; overflow-wrap: anywhere; }
.journeys article.tracked { border-color: var(--mint); }
.journey-heading { display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: .25rem; }
.journeys progress { width: 100%; height: .55rem; accent-color: #69d7c0; }
.journeys small { color: var(--muted); }
.journeys summary { cursor: pointer; font-size: .88rem; }
.journey-wait { color: var(--gold); }
</style>
