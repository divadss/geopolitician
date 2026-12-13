<script setup lang="ts">
import { computed, ref } from 'vue'
import type { WorldEvent } from './api'

const props = defineProps<{
  events: WorldEvent[]
  locationName: (id: string) => string
  formatDate: (date: string) => string
}>()
const emit = defineEmits<{ open: [entry: WorldEvent]; close: [] }>()

const search = ref('')
const country = ref('')
const region = ref('')
const type = ref('')
const expandedWorldEvent = ref('')

function clearFilters() {
  search.value = country.value = region.value = type.value = ''
}

function openDispatch(entry: WorldEvent) {
  if (entry.countryId) emit('open', entry)
  else expandedWorldEvent.value = expandedWorldEvent.value === entry.id ? '' : entry.id
}

function fold(text: string) {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
}

function typeName(key: string) {
  return key.replace(/[_-]+/g, ' ').replace(/^./, letter => letter.toUpperCase())
}

function dispatchLocation(entry: WorldEvent) {
  if (!entry.countryId) return 'World'
  const first = props.locationName(entry.regionId ?? entry.countryId)
  return entry.partnerCountryId ? first + ' / ' + props.locationName(entry.partnerCountryId) : first
}

function options(ids: (string | null)[], selection: string, label: (id: string) => string) {
  return [...new Set([...ids, selection])].filter((id): id is string => !!id)
    .map(id => ({ id, label: label(id) })).sort((a, b) => a.label.localeCompare(b.label, 'en'))
}

// The dispatch search indexes the original region-level entries.
const reports = computed(() => props.events.flatMap(e => e.reports ?? [e]))
const countryEvents = computed(() => reports.value.filter(entry =>
  !country.value || entry.countryId === country.value || entry.partnerCountryId === country.value))
const countries = computed(() => options(reports.value.flatMap(entry =>
  [entry.countryId, entry.partnerCountryId ?? null]), country.value, props.locationName))
const regions = computed(() => options(countryEvents.value.map(entry => entry.regionId), region.value, props.locationName))
const types = computed(() => options(props.events.map(entry => entry.type), type.value, typeName))
const terms = computed(() => fold(search.value).split(/\s+/).filter(Boolean))
const rows = computed(() => countryEvents.value.filter(entry => {
  if (region.value && entry.regionId !== region.value || type.value && entry.type !== type.value) return false
  if (!terms.value.length) return true
  const text = fold([entry.title, entry.explanation, entry.date, typeName(entry.type), entry.countryId,
    entry.partnerCountryId, props.locationName(entry.countryId), entry.regionId, dispatchLocation(entry)].join(' '))
  return terms.value.every(term => text.includes(term))
}))
const worldEvent = computed(() => rows.value.find(entry => entry.id === expandedWorldEvent.value && !entry.countryId))
</script>

<template>
  <section class="dispatches" aria-label="World dispatches">
    <div class="dispatch-heading">
      <span class="eyebrow">World dispatches</span>
      <span role="status">{{ rows.length }} of {{ reports.length }}</span>
      <button class="dispatch-close" type="button" aria-label="Close dispatches" @click="emit('close')">×</button>
    </div>
    <div v-if="events.length || search || country || region || type" class="dispatch-filters">
      <label>Search dispatches <input v-model="search" type="search" placeholder="Search news"></label>
      <label>Country
        <select v-model="country" @change="region = ''">
          <option value="">All countries</option>
          <option v-for="item in countries" :key="item.id" :value="item.id">{{ item.label }}</option>
        </select>
      </label>
      <label>Region
        <select v-model="region">
          <option value="">All regions</option>
          <option v-for="item in regions" :key="item.id" :value="item.id">{{ item.label }}</option>
        </select>
      </label>
      <label>Event type
        <select v-model="type">
          <option value="">All event types</option>
          <option v-for="item in types" :key="item.id" :value="item.id">{{ item.label }}</option>
        </select>
      </label>
    </div>
    <button v-if="search || country || region || type" type="button" class="text-button clear-filters" @click="clearFilters">Clear filters</button>
    <div v-if="rows.length" class="dispatch-list">
      <button
        v-for="entry in rows" :key="entry.id" type="button"
        :aria-expanded="entry.countryId ? undefined : worldEvent?.id === entry.id" @click="openDispatch(entry)"
      >
        <time :datetime="entry.date">{{ formatDate(entry.date) }}</time><strong>{{ entry.title }}</strong>
        <span>{{ dispatchLocation(entry) }}</span>
      </button>
    </div>
    <p v-else>{{ events.length ? 'No dispatches match these filters.' : 'No dispatches for this date.' }}</p>
    <p v-if="worldEvent" class="dispatch-detail">{{ worldEvent.explanation }}</p>
  </section>
</template>
