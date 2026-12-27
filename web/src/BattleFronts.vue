<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { BattleDetail } from './api'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { localCountry, localPlace } from './observer/place-names'
import { fold } from './observer/preferences'

const props = defineProps<{ view: BattleDetail; replaying: boolean }>()
const emit = defineEmits<{ inspect: [id: string, regionId: string] }>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const page = 12
const limit = ref(page)
const search = ref('')
const filter = ref<'all' | 'open' | 'combat'>('all')
const fronts = computed(() => props.view.theatre ?? [])
const filters = computed(() => [
  { id: 'all', label: 'All fronts', count: fronts.value.length },
  { id: 'open', label: 'Open fronts', count: fronts.value.filter(f => !f.closedOn).length },
  { id: 'combat', label: 'Fronts in combat', count: fronts.value.filter(f => f.inCombat).length },
] as const)
const matches = computed(() => {
  const query = fold(search.value)
  return fronts.value.filter(f => {
    if (filter.value === 'open' && f.closedOn || filter.value === 'combat' && !f.inCombat) return false
    return !query || [f.regionId, localPlace(f.region), f.region, f.sideACountryId, f.sideBCountryId,
      localCountry(f.sideA), localCountry(f.sideB), f.sideA, f.sideB].some(name => name && fold(name).includes(query))
  })
})
watch([filter, search], () => { limit.value = page })
</script>

<template>
  <details class="security-relation battle-fronts" open>
    <summary>{{ t('All fronts') }} · {{ t(view.date) }}</summary>
    <div class="front-filter">
      <button
        v-for="option of filters" :key="option.id" type="button"
        :aria-pressed="filter === option.id" @click="filter = option.id"
      >
        {{ t(option.label) }} · {{ option.count }}
      </button>
    </div>
    <input
      v-if="fronts.length > page || search" v-model="search" type="search"
      :aria-label="t('Filter fronts by region or country')" :placeholder="t('Filter fronts by region or country')"
    >
    <p v-if="!matches.length" role="status">{{ t('No matching fronts.') }}</p>
    <table v-else :aria-label="t('All fronts')">
      <thead><tr><th>{{ t('Region') }}</th><th>{{ t('Status') }}</th><th>{{ t('Disputed') }}</th></tr></thead>
      <tbody>
        <tr
          v-for="front in matches.slice(0, limit)" :key="front.id"
          :aria-current="front.id === view.battle.id ? 'true' : undefined"
        >
          <th scope="row">
            <button
              v-if="!replaying && front.id !== view.battle.id" type="button" class="text-button"
              @click="emit('inspect', front.id, front.regionId)"
            >{{ localPlace(front.region) }}</button>
            <template v-else>{{ localPlace(front.region) }}</template>
            <small>{{ localCountry(front.sideA) }} · {{ localCountry(front.sideB) }}</small>
          </th>
          <td>{{ t(front.status) }}<template v-if="front.phase"> · {{ t(front.phase) }}</template>
            <small v-if="front.on && front.on !== view.date">{{ t(front.on) }}</small>
            <small v-if="!front.closedOn && front.supply != null && front.supply < .2">{{ t('Critical shortage') }}</small>
          </td>
          <td>{{ front.disputed == null ? '–' : percent.format(front.disputed) }}</td>
        </tr>
      </tbody>
    </table>
    <button v-if="limit < matches.length" type="button" @click="limit += page">
      {{ t('Show more fronts') }} · {{ limit }} / {{ matches.length }}
    </button>
  </details>
</template>

<style scoped>
.front-filter { display: flex; flex-wrap: wrap; gap: .3rem; margin-block: .6rem; }
.front-filter button, .battle-fronts .text-button { margin: 0; font-size: inherit; }
.front-filter button[aria-pressed="true"] { border-color: var(--mint); color: var(--mint); }
.battle-fronts input { box-sizing: border-box; width: 100%; }
.battle-fronts small { display: block; font-weight: normal; }
.battle-fronts th, .battle-fronts td { white-space: normal; overflow-wrap: anywhere; }
.battle-fronts tr[aria-current] th { box-shadow: inset 2px 0 var(--mint); padding-inline-start: .5rem; }
</style>
