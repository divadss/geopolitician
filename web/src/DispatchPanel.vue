<script setup lang="ts">
import CountryField from './CountryField.vue'
import { reportText } from './observer/reports'
import { computed, onActivated, onDeactivated, ref } from 'vue'
import { copy } from './folio'
import Glyph from './observer/AtlasGlyph.vue'
import { t } from './observer/locale'
import { prefs, importance, concerns, priority, fold } from './observer/preferences'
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

const compact = matchMedia('(max-width:790px), (max-height:680px)')
const expanded = ref(!compact.matches)
const panel = ref<HTMLElement>()
const query = ref<HTMLInputElement>()
let narrow = compact.matches
function resize() {
  if (narrow === compact.matches) return
  narrow = compact.matches
  expanded.value = !narrow
}
onActivated(() => {
  resize()
  compact.addEventListener('change',resize)
})
onDeactivated(() => compact.removeEventListener('change',resize))
function toggleFilters() {
  expanded.value = !expanded.value
  panel.value?.scrollTo(0,0)
}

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
  panel.value?.scrollTo(0,0)
  query.value?.focus({preventScroll:true})
}

function openDispatch(entry: WorldEvent) {
  if (entry.countryId) emit('open', entry)
  else expandedWorldEvent.value = expandedWorldEvent.value === entry.id ? '' : entry.id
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
  if (!entry.countryId) return t('World')
  const first = props.locationName(entry.regionId ?? entry.countryId)
  return entry.partnerCountryId ? first + ' / ' + props.locationName(entry.partnerCountryId) : first
}

function options(ids: (string | null)[], selection: string, label: (id: string) => string) {
  return [...new Set([...ids, selection])].filter((id): id is string => !!id)
    .map(id => ({ id, label: label(id) })).sort((a, b) => a.label.localeCompare(b.label, prefs.language))
}

// The dispatch search indexes the original region-level entries.
const grouped = computed(()=>props.events.filter(e=>e.reports?.length))
const filters = computed(() => [
  country.value && props.locationName(country.value),
  region.value && props.locationName(region.value),
  type.value && t(typeName(type.value)),
  minimum.value && t(importance[minimum.value]!) + ' +',
  props.watchedOnly && t('Watchlist only'),
].filter(Boolean))
const filtering = computed(() => !!search.value.trim() || filters.value.length > 0)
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
  const text = fold([t(entry.title), reportText(entry.explanation), entry.title, entry.explanation, entry.date, props.formatDate(entry.date), t(typeName(dispatchType(entry))), entry.type.replaceAll('_', ' '), entry.countryId,
    entry.partnerCountryId, props.locationName(entry.countryId), entry.regionId, dispatchLocation(entry)].join(' '))
  return terms.value.every(term => text.includes(term))
}))
const ungrouped = computed(() => filtering.value ? rows.value : props.events.filter(e => !e.reports?.length))
</script>

<template>
  <section ref="panel" class="dispatches" :class="{ 'has-reports':reports.length || filtering }" aria-label="World dispatches">
    <div class="dispatch-tools">
      <div class="dispatch-heading">
        <h2>Events</h2>
        <span role="status">{{ rows.length }} of {{ reports.length }}</span>
        <button v-if="journal" type="button" class="edition" @click="emit('edition')"><Glyph name="news" />Newspaper</button>
        <button class="dispatch-close" type="button" aria-label="Close dispatches" @click="emit('close')"><Glyph name="close" /></button>
      </div>
      <div v-if="events.length || filtering" class="dispatch-search">
        <label>
          <Glyph name="search" />
          <input
            ref="query" v-model="search" aria-label="Search dispatches" type="search" placeholder="Search news"
            @input="panel?.scrollTo(0,0)" @keydown.esc="search && $event.stopPropagation()"
          >
        </label>
        <button :aria-expanded="expanded" aria-controls="dispatch-options" @click="toggleFilters">
          <Glyph name="settings" />{{ copy('Filters','Filtry') }}<b v-if="filters.length">{{ filters.length }}</b>
        </button>
      </div>
      <div v-if="filtering" class="dispatch-applied">
        <span :title="filters.join(' · ')">{{ filters.join(' · ') }}</span>
        <button type="button" class="text-button clear-filters" @click="clearFilters">Clear filters</button>
      </div>
    </div>
    <div v-if="events.length || filtering" v-show="expanded" id="dispatch-options" class="dispatch-filters">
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
    <p v-if="watchedOnly && !watched.length" class="empty">Star a country in its overview to follow it here.</p>
    <template v-if="!filtering">
      <MigrationReports v-for="e in grouped" :key="e.id" :reports="e.reports!" :location-name="locationName" @story="openDispatch" @trace="emit('trace',$event)" />
    </template>
    <div v-if="ungrouped.length" class="dispatch-list">
      <template v-for="entry in ungrouped" :key="entry.id">
        <button
          :data-priority="priority(entry)" type="button" class="dispatch-row"
          :aria-expanded="entry.countryId ? undefined : expandedWorldEvent === entry.id" @click="openDispatch(entry)"
        >
          <strong>{{ entry.title }}</strong>
          <span>{{ dispatchLocation(entry) }} · {{ importance[priority(entry)] }}</span>
          <time :datetime="entry.date">{{ formatDate(entry.date) }}</time>
        </button>
        <p v-if="!entry.countryId && expandedWorldEvent===entry.id" class="dispatch-detail">
          {{ reportText(entry.explanation) }}
          <button v-if="journal && entry.causeId" class="text-button" @click="emit('trace',entry.id)">Trace causes</button>
        </p>
      </template>
    </div>
    <p v-else-if="!rows.length && !(watchedOnly && !watched.length)" class="empty">
      {{ events.length ? 'No dispatches match these filters.' : 'No dispatches for this date.' }}
    </p>
  </section>
</template>

<style scoped>
.dispatches {
  grid-row:1;min-width:0;max-height:calc(100dvh - var(--toolbar-top) - var(--timeline-height,54px));
  overflow:auto;overscroll-behavior:contain;scroll-padding-block:139px 6px;padding:0 12px 6px;
  font-size:calc(13px * var(--reading-scale,1));container:dispatch / inline-size
}
.dispatches.has-reports {height:min(64dvh,600px)}
.dispatch-tools {position:sticky;z-index:1;top:0;background:var(--panel);padding:6px 0;border-bottom:1px solid var(--line)}
.dispatch-heading,.dispatch-heading button,.dispatch-search,.dispatch-search button,.dispatch-applied,.watch-filter {
  display:flex;align-items:center;gap:8px
}
.dispatch-heading h2 {font:700 1.45em var(--serif);margin:0;letter-spacing:-.02em}
.dispatch-heading [role=status] {color:var(--muted);margin-right:auto;white-space:nowrap;font-size:.95em}
.dispatch-heading button {padding:5px 7px;justify-content:center;min-height:36px}
.dispatch-heading .edition {color:var(--mint);background:transparent;border-color:transparent}
.dispatch-heading .edition:hover {text-decoration:underline}
.dispatch-close {width:36px;flex:none}
.dispatch-search {padding:5px 0 2px}
.dispatch-search label {min-width:0;flex:1;position:relative}
.dispatch-search label svg {position:absolute;left:8px;top:50%;transform:translateY(-50%);color:var(--muted);width:17px;pointer-events:none}
.dispatch-search input {width:100%;padding:6px 6px 6px 30px;background:var(--raised);border:1px solid var(--line);font:inherit;color:var(--text);min-height:38px}
.dispatch-search input::placeholder {color:var(--muted);opacity:1}
.dispatch-search button {min-height:38px;gap:5px}
.dispatch-search button[aria-expanded=true] {color:var(--mint);border-color:var(--mint)}
.dispatch-search button b {font-variant-numeric:tabular-nums}
.dispatch-applied {justify-content:space-between;font-size:.95em}
.dispatch-applied span {white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.clear-filters {flex:none;font-size:inherit;color:var(--mint);min-height:30px}
.dispatch-filters {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px 10px;padding:9px 0;border-bottom:1px solid var(--line)}
.dispatch-filters label:not(.watch-filter) {display:grid;gap:4px;min-width:0;color:var(--muted)}
.dispatch-filters select {width:100%;min-width:0;font:inherit;text-overflow:ellipsis}
.dispatch-filters .watch-filter {align-self:end;min-height:34px;cursor:pointer}
.watch-filter input {width:18px;height:18px;margin:0;accent-color:var(--mint);cursor:pointer}
.dispatch-list {display:grid;grid-template-columns:minmax(0,1fr)}
.dispatch-row {
  display:grid;grid-template-columns:minmax(0,1fr) auto;
  align-items:center;gap:5px 6px;font-size:inherit;padding:10px 6px;overflow-wrap:anywhere
}
.dispatch-row strong {grid-column:1/-1;font-size:1.04em}
.dispatch-row :is(time,span) {color:var(--muted);font-size:max(.91em,12px)}
:root .dispatch-list .dispatch-row:is([data-priority="3"],[data-priority="4"]) strong {font-size:1.27em}
:root .dispatch-list .dispatch-row:is(:hover,[aria-expanded=true],:focus-visible) {background:var(--raised);box-shadow:inset 3px 0 var(--mint)}
.dispatch-detail {margin:0;padding:10px;line-height:1.5;border-inline-start:3px solid var(--mint);background:var(--raised)}
.empty {padding-block:16px;text-align:center;color:var(--muted);line-height:1.45}
.dispatches details {margin:0;border-bottom:1px solid var(--line);padding-block:8px}
@container dispatch (max-width:430px) {
  .dispatch-heading .edition svg {display:none}
  .dispatch-heading,.dispatch-search {gap:5px}
  .dispatch-heading h2 {font-size:1.26em}
  .dispatch-heading [role=status] {font-size:13px}
  .dispatch-search button {padding:4px 8px}
  .dispatch-search button svg {width:16px}
  .dispatch-heading button,.dispatch-search input,.dispatch-search button,.dispatch-filters select,.watch-filter {min-height:40px}
  .dispatch-heading .dispatch-close {width:40px}
  .dispatch-search input,.dispatch-filters select {font-size:16px}
  .dispatch-filters {grid-template-columns:minmax(0,1fr)}
  .dispatch-row {padding-inline:4px}
}
@container dispatch (max-width:340px) {
  .dispatch-heading button.edition {padding-inline:2px;font-size:13px}
  .dispatch-search button svg {display:none}
  .dispatch-row :is(time,span) {font-size:12px}
}
@media (max-height:480px) {
  .dispatch-tools {display:contents}
  .dispatch-heading {position:sticky;top:0;z-index:1;background:var(--panel);padding:3px 0;border-bottom:1px solid var(--line)}
  .dispatches {scroll-padding-top:48px}
}
</style>
