<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { SecurityProfile } from './api'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { localCountry } from './observer/place-names'
import { fold } from './observer/preferences'

type Groups = NonNullable<SecurityProfile['overseas']>
type Group = Groups[number]
const props = defineProps<{ items: Groups; location: (id: string) => string }>()
const numbers = numberFormat({ maximumFractionDigits: 0 })
const stages = {
  approach: 'To departure terminal', loading: 'Loading personnel and equipment', transit: 'In transit',
  inland: 'Moving inland', landing: 'Landing troops', staged: 'Staged offshore', deployed: 'Deployed',
  return: 'Returning home',
}
function label(group: Group) {
  if (!group.status) return group.returning ? 'Returning home' : group.arrived ? 'Arrived' : 'In transit'
  if (group.status.stage === 'staged' && group.mode !== 'port') return 'At staging area'
  return stages[group.status.stage]
}

const page = ref(0)
const size = 12
const stage = ref('')
const search = ref('')
const options = computed(() => [...new Set(props.items.map(label))])
const selected = computed(() => {
  const query = fold(search.value.trim())
  return props.items.filter(group => {
    if (stage.value && label(group) !== stage.value) return false
    return !query || [group.status?.regionId, group.status?.destination].some(id =>
      id && (fold(id).includes(query) || fold(props.location(id)).includes(query)))
  })
})
const personnel = computed(() => selected.value.reduce((sum, group) => sum + group.personnel, 0))
const pages = computed(() => Math.ceil(selected.value.length / size))
const visible = computed(() => selected.value.slice(page.value * size, (page.value + 1) * size))
watch([stage, search], () => { page.value = 0 })
watch(pages, n => { page.value = Math.max(0, Math.min(page.value, n - 1)) })
watch(options, values => { if (!values.includes(stage.value)) stage.value = '' })
</script>

<template>
  <section :aria-label="t('Overseas transport')" class="expeditions">
    <h3>Overseas transport</h3>
    <p>These detachments are included in active personnel and excluded from local garrisons.</p>
    <div v-if="items.length > size || stage || search" class="controls">
      <select v-model="stage" :aria-label="t('Transport stage')">
        <option value="">{{ t('All stages') }}</option>
        <option v-for="name in options" :key="name" :value="name">{{ t(name) }}</option>
      </select>
      <input v-model="search" type="search" :aria-label="t('Search by region')" :placeholder="t('Search by region')">
    </div>
    <p aria-live="polite">
      {{ t('Transport groups') }} {{ selected.length }} / {{ items.length }} · {{ t('Personnel') }} {{ numbers.format(personnel) }}
    </p>
    <div v-if="pages > 1" class="controls">
      <button type="button" :disabled="page === 0" @click="page--">{{ t('Previous') }}</button>
      <span>{{ page + 1 }} / {{ pages }}</span>
      <button type="button" :disabled="page + 1 >= pages" @click="page++">{{ t('Next') }}</button>
    </div>
    <section v-for="group in visible" :key="group.id" class="notice">
      <strong>{{ t(group.mode === 'airport' ? 'Airlift' : 'Sea transport') }}</strong> · {{ t(label(group)) }}
      <p v-if="group.arrived && !group.returning && group.equipped === false">Equipment in transit</p>
      <dl>
        <div v-if="group.status?.regionId">
          <dt>{{ t('Location') }}</dt><dd>{{ location(group.status.regionId) }}</dd>
        </div>
        <div v-if="group.status?.destination && group.status.destination !== group.status.regionId">
          <dt>{{ t('Destination') }}</dt><dd>{{ location(group.status.destination) }}</dd>
        </div>
        <div><dt>Personnel</dt><dd>{{ numbers.format(group.personnel) }}</dd></div>
        <div v-if="group.cargo"><dt>Equipment load units</dt><dd>{{ numbers.format(group.cargo) }}</dd></div>
      </dl>
      <details v-if="group.campaign">
        <summary>{{ t('Campaign participants') }}</summary>
        {{ group.campaign.initiators.map(localCountry).join(' + ') }} · {{ localCountry(group.campaign.defender) }}
      </details>
    </section>
  </section>
</template>

<style scoped>
.expeditions { overflow-wrap: anywhere; }
.controls { display: flex; flex-wrap: wrap; align-items: center; gap: .5rem; }
.controls > * { min-width: 0; max-width: 100%; }
</style>
