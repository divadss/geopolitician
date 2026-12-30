<script setup lang="ts">
import CountryField from './CountryField.vue'
import { reportText } from './observer/reports'
import { computed, ref } from 'vue'
import { t } from './observer/locale'
import { prefs, importance, concerns, priority } from './observer/preferences'
import MigrationReports from './observer/MigrationReports.vue'
import type { WorldEvent } from './api'

const props = defineProps<{
  events: WorldEvent[]
  watched: string[]
  watchedOnly: boolean
  journal: boolean
  locationName: (id: string) => string
  formatDate: (date: string) => string
}>()
const emit = defineEmits<{ open: [entry: WorldEvent]; close: []; trace: [id:string]; edition: []; filter: [watched:boolean] }>()

const minimum = ref(0)
const search = ref('')
const country = ref('')
const region = ref('')
const type = ref('')
const expandedWorldEvent = ref('')

function clearFilters() {
  minimum.value = 0
  emit('filter', false)
  search.value = country.value = region.value = type.value = ''
}

function openDispatch(entry: WorldEvent) {
  if (entry.countryId) emit('open', entry)
  else expandedWorldEvent.value = expandedWorldEvent.value === entry.id ? '' : entry.id
}

function fold(text: string) {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
}

function dispatchType(entry: WorldEvent) {
  return entry.type === 'estimated_migration' || entry.type === 'historical_migration' ? 'cross_border_migration' : entry.type
}

const eventTitles = computed(() => new Map(reports.value.map(e => [e.type, e.title])))
function typeName(key: string) {
  if (prefs.language === 'cs' && key.startsWith('random_')) return eventTitles.value.get(key) ?? key
  if (key === 'cross_border_migration') return 'Cross-border migration'
  return key.replace(/[_-]+/g, ' ').replace(/^./, letter => letter.toUpperCase())
}

function dispatchLocation(entry: WorldEvent) {
  if (!entry.countryId) return 'World'
  const first = props.locationName(entry.regionId ?? entry.countryId)
  return entry.partnerCountryId ? first + ' / ' + props.locationName(entry.partnerCountryId) : first
}

function options(ids: (string | null)[], selection: string, label: (id: string) => string) {
  return [...new Set([...ids, selection])].filter((id): id is string => !!id)
    .map(id => ({ id, label: label(id) })).sort((a, b) => a.label.localeCompare(b.label, prefs.language))
}

// The dispatch search indexes the original region-level entries.
const grouped = computed(()=>props.events.filter(e=>e.reports?.length))
const filtering = computed(()=>!!(search.value || country.value || region.value || type.value || minimum.value || props.watchedOnly))
const reports = computed(() => props.events.flatMap(e => e.reports ?? [e]))
const countryEvents = computed(() => reports.value.filter(entry =>
  !country.value || entry.countryId === country.value || entry.partnerCountryId === country.value))
const countries = computed(() => options(reports.value.flatMap(entry =>
  [entry.countryId, entry.partnerCountryId ?? null]), country.value, props.locationName))
const regions = computed(() => options(countryEvents.value.map(entry => entry.regionId), region.value, props.locationName))
const types = computed(() => options(reports.value.map(dispatchType), type.value, key => t(typeName(key))))
const terms = computed(() => fold(search.value).split(/\s+/).filter(Boolean))
const rows = computed(() => countryEvents.value.filter(entry => {
  if (region.value && entry.regionId !== region.value || type.value && dispatchType(entry) !== type.value) return false
  if (priority(entry)<minimum.value || props.watchedOnly && !concerns(entry,props.watched)) return false
  if (!terms.value.length) return true
  const text = fold([t(entry.title), reportText(entry.explanation), entry.title, entry.explanation, entry.date, t(typeName(dispatchType(entry))), entry.type.replaceAll('_', ' '), entry.countryId,
    entry.partnerCountryId, props.locationName(entry.countryId), entry.regionId, dispatchLocation(entry)].join(' '))
  return terms.value.every(term => text.includes(term))
}))
const ungrouped = computed(() => filtering.value ? rows.value : props.events.filter(e => !e.reports?.length))
const worldEvent = computed(() => rows.value.find(entry => entry.id === expandedWorldEvent.value && !entry.countryId))
</script>

<template>
  <section class="dispatches" aria-label="World dispatches">
    <div class="dispatch-heading">
      <span class="eyebrow">Events</span>
      <button v-if="journal" type="button" class="text-button" @click="emit('edition')">Newspaper</button>
      <span role="status">{{ rows.length }} of {{ reports.length }}</span>
      <button class="dispatch-close" type="button" aria-label="Close dispatches" @click="emit('close')">×</button>
    </div>
    <div v-if="events.length || filtering" class="dispatch-filters">
      <label>Search dispatches <input v-model="search" type="search" placeholder="Search news"></label>
      <label>Country
        <CountryField>
          <select v-model="country" aria-label="Country" @change="region = ''">
            <option value="">All countries</option>
            <option v-for="item in countries" :key="item.id" :value="item.id">{{ item.label }}</option>
          </select>
        </CountryField>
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
      <label>Minimum importance
        <select v-model="minimum"><option v-for="(label,i) in importance" :key="label" :value="i">{{ label }} +</option></select>
      </label>
      <label v-if="journal" class="watch-filter">
        <input type="checkbox" :checked="watchedOnly" @change="emit('filter', !watchedOnly)"> Watchlist only
      </label>
    </div>
    <p v-if="watchedOnly && !watched.length">Star a country in its overview to follow it here.</p>
    <button v-if="filtering" type="button" class="text-button clear-filters" @click="clearFilters">Clear filters</button>
    <template v-if="!filtering">
      <MigrationReports v-for="e in grouped" :key="e.id" :reports="e.reports!" :location-name="locationName" @story="openDispatch" @trace="emit('trace',$event)" />
    </template>
    <div v-if="ungrouped.length" class="dispatch-list">
      <button
        v-for="entry in ungrouped" :key="entry.id" :data-priority="priority(entry)" type="button"
        :aria-expanded="entry.countryId ? undefined : worldEvent?.id === entry.id" @click="openDispatch(entry)"
      >
        <time :datetime="entry.date">{{ formatDate(entry.date) }}</time><strong>{{ entry.title }}</strong>
        <span>{{ dispatchLocation(entry) }} · {{ importance[priority(entry)] }}</span>
      </button>
    </div>
    <p v-else-if="!rows.length">{{ events.length ? 'No dispatches match these filters.' : 'No dispatches for this date.' }}</p>
    <p v-if="worldEvent" class="dispatch-detail">{{ reportText(worldEvent.explanation) }}
      <button v-if="journal && worldEvent.causeId" class="text-button" @click="emit('trace',worldEvent.id)">Trace causes</button>
    </p>
  </section>
</template>
