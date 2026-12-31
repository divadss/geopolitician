<script setup lang="ts">
import { reportText } from './reports'
import { computed, nextTick, ref, shallowRef, onMounted, onUnmounted, watch } from 'vue'
import { type AtlasCountry, type World, type WorldEvent, type Scenario, type HistoricalInfrastructure } from '../api'
import { loadPlaces, loadInfrastructure, type Place } from './geography-data'
import { localPlace, localRegion, czechPlaces, localLocation } from './place-names'
import { metricAvailable, metrics, type Metric } from '../map-metrics'
import { organizations } from './geography'
import { czechName, displayCountry, fold, prefs } from './preferences'
import { t } from './locale'
import { copy } from '../folio'
import { regionCodes } from './region-codes'
import { flagAsset } from '../map-assets'
import { useVisibleFlags } from './visible-flags'
import Glyph from './AtlasGlyph.vue'

const props = defineProps<{ scenario:Scenario; world: World; directory?: {id:string;names:string[]}[]; recent:string[]; atlas: AtlasCountry[]; news: WorldEvent[]; earth: boolean; worldId: string; infrastructure: boolean }>()
const emit = defineEmits<{ inspect: [id:string, politics?:boolean]; story:[item:WorldEvent]; metric:[key:Metric]; site:[site:HistoricalInfrastructure['sites'][number], all:HistoricalInfrastructure['sites']]; place:[x:number,y:number]; organization:[id:string] }>()
const input = ref<HTMLInputElement>()
const list = ref<HTMLElement>()
const query = ref('')
const category = ref<Kind | 'all'>('all')
const cursor = ref(0)
let navigated = false
const batch = 40
const limit = ref(batch)

const { visibleFlags, vBadge } = useVisibleFlags()

// When a touch keyboard opens, keep the results inside the visible part of the window.
function fitKeyboard() {
  const box = input.value?.closest('dialog')
  if (box && window.visualViewport) box.style.setProperty('--finder-height', window.visualViewport.height + 'px')
}
onUnmounted(() => window.visualViewport?.removeEventListener('resize', fitKeyboard))
const error = ref(false)
const pending = ref(props.earth && props.infrastructure ? 2 : 1)
function done() { pending.value-- }
const cities = shallowRef<Place[]>([])
const sites = shallowRef<HistoricalInfrastructure['sites']>([])
onMounted(() => {
  fitKeyboard()
  window.visualViewport?.addEventListener('resize', fitKeyboard)
  input.value?.focus({ preventScroll: true })
  const failed = () => { error.value = true }
  void loadPlaces(props.earth).then(value => { cities.value = value }, failed).finally(done)
  if (props.earth && props.infrastructure) void loadInfrastructure(props.worldId).then(value => { sites.value = value.sites }, failed).finally(done)
})
const categories = computed(() => ({
  countries: t('Countries'), regions: t('Regions'), cities: copy('Cities','Města'),
  sites: t('Infrastructure'), measures: copy('Map indicators','Ukazatele na mapě'),
  politics: copy('Parties and alliances','Strany a aliance'), news: t('Events'),
}))
type Kind = keyof typeof categories.value
const symbols = {
  countries:'atlas', regions:'atlas', cities:'pin', sites:'pin', measures:'economy', politics:'office', news:'news',
} as const
function entry(kind: Kind, name: string, hint: string, go: () => void, aliases = '', id = '', flag?: string | null) {
  const key = fold(name)
  const shortCode = kind === 'countries' ? fold(regionCodes[id] ?? '') : ''
  return { kind, name, hint, go, key, id, flag, code:fold(id), shortCode, text:key + ' ' + fold(aliases) }
}
type Entry = ReturnType<typeof entry>
const countries = computed(() => props.atlas.map(c => {
  const alt = czechName(c.id)
  const name = displayCountry(c)
  return entry('countries', name, [t('Country'),c.id,name===c.name ? alt : c.name].filter(Boolean).join(' · '),
    () => emit('inspect',c.id),[c.id,c.name, alt,...(c.aliases ?? [])].join(' '),c.id,c.flag)
}))
const measures = computed(() => Object.entries(metrics).flatMap(([k,v]) =>
  k !== 'thematic' && k !== 'none' && metricAvailable(k as Metric,props.scenario)
    ? [entry('measures',t(v.label),t('Map indicator'),()=>emit('metric',k as Metric),v.label)] : []))
const regions = computed(() => props.atlas.flatMap(c => {
  const hint = t('Region') + ' · ' + displayCountry(c)
  return c.regions.map(r => entry('regions',localRegion(r), hint, () => emit('inspect',r.id),
    [r.name,czechPlaces[r.name],r.id,...(r.aliases ?? []),c.name,displayCountry(c)].join(' '),r.id))
}))
const parties = computed(() => {
  const names = new Map(props.world.countries.map(c => [c.id, displayCountry(c)]))
  return (props.directory ?? []).flatMap(p => p.names.map(name =>
    entry('politics',t(name),t('Party')+' · '+(names.get(p.id) ?? p.id),()=>emit('inspect',p.id,true),[name,names.get(p.id)].join(' '))))
})
const groups = computed(() => [
  ...(props.world.constitution?.federations ?? []).map(f => entry('politics',displayCountry(f),f.id,()=>emit('inspect',f.chair),f.name)),
  ...(props.worldId === 'world-2000' ? Object.keys(organizations).map(org => entry('politics',org,t('Opening membership'),()=>emit('organization',org))) : []),
])
const news = computed(() => props.news.map(e => entry('news',t(e.title),t(e.date),()=>emit('story',e),[e.title,e.explanation,reportText(e.explanation)].join(' '))))
const places = computed(() => {
  const label = t('City') + ' · '
  const territories = new Map<string, string>()
  for (const country of props.atlas) {
    const name = displayCountry(country)
    if (!country.regions.length) territories.set(country.id, name)
    for (const region of country.regions) territories.set(region.id, t(localRegion(region)) + ' · ' + name)
  }
  return cities.value.map(({ properties: p, geometry }) => {
    const location = territories.get(p.id) ?? localPlace(p.territory)
    return entry('cities',localPlace(p.name), label + location, () => emit('place', ...geometry.coordinates),
      [p.name, czechPlaces[p.name], ...(p.aliases ?? []), p.territory, location].join(' '))
  })
})
const siteTypes = { airport:'Airport', rail:'Rail infrastructure', canal:'Canal', port:'Seaport' }
const locations = computed(() => sites.value.map(s => {
  const location = localLocation(s.location,props.atlas)
  return entry('sites',localPlace(s.name),t(siteTypes[s.kind])+' · '+location,()=>emit('site',s,sites.value),
    [s.name,czechPlaces[s.name],s.location,location].join(' '))
}))
const sources = [countries, measures, regions, groups, parties, news, places, locations]
// Warm the same computed lists used by the search. Immediate typing always
// has a synchronous path, even before idle time or while assets are arriving.
watch([() => props.atlas, () => props.directory, cities, sites, () => prefs.language], (_, __, clean) => {
  if (query.value) return
  const queue = sources.slice(1)
  let cancel: () => void
  function schedule() {
    if (typeof requestIdleCallback === 'function') {
      const id = requestIdleCallback(warm, { timeout: 100 })
      cancel = () => cancelIdleCallback(id)
    } else {
      const id = window.setTimeout(warm, 0)
      cancel = () => clearTimeout(id)
    }
  }
  function warm(deadline?: IdleDeadline) {
    if (query.value) return
    do {
      void queue.shift()!.value
    } while (queue.length && deadline && deadline.timeRemaining() > 5)
    if (queue.length) schedule()
  }
  schedule()
  clean(() => cancel())
}, { immediate: true, flush: 'post' })

// Keep the initial view useful before the optional geography data has arrived.
// Selection history is local to this scenario and entries that no longer exist are skipped.
const suggestions = computed(() => {
  const featured: Entry[] = []
  const ids = new Set([...props.recent, ...prefs.stars])
  for (const id of ids) {
    const row = countries.value.find(c => c.id === id) ?? regions.value.find(r => r.id === id)
    if (row) featured.push(row)
    if (featured.length >= 6) break
  }
  const rest = countries.value.filter(c => !featured.includes(c))
  const collator = new Intl.Collator(prefs.language)
  return [...featured,...rest.sort((a,b) => collator.compare(a.name,b.name))]
})
const term = computed(() => fold(query.value).replace(/\s+/g,' '))
const results = computed(() => {
  const q = term.value
  if (!q && category.value === 'all') return suggestions.value
  const exact: Entry[] = []
  const prefixes: Entry[] = []
  const names: Entry[] = []
  const matches: Entry[] = []
  const words = q.split(' ')
  for (const source of sources) {
    const items = source.value
    if (category.value !== 'all' && items[0]?.kind !== category.value) continue
    for (const item of items) {
      if (!q || item.key === q || item.code === q || item.shortCode === q) exact.push(item)
      else if (item.key.startsWith(q)) prefixes.push(item)
      else if (item.key.includes(q)) names.push(item)
      else if (words.every(word => item.text.includes(word))) matches.push(item)
    }
  }
  return exact.concat(prefixes,names,matches)
})
const shown = computed(() => results.value.slice(0,limit.value))
const active = computed(() => shown.value[cursor.value])
watch([term, category], () => {
  navigated = false
  cursor.value = 0
  limit.value = batch
  list.value?.scrollTo(0,0)
})
// A downloaded group of results can insert rows while the user is navigating.
watch(shown, (items, old) => {
  if (!navigated) return
  const current = old[cursor.value]
  if (!current) return
  cursor.value = Math.max(0,items.indexOf(current))
  if (cursor.value !== old.indexOf(current)) reveal()
})
function reveal() {
  void nextTick(() => list.value?.querySelector('[aria-selected=true]')?.scrollIntoView({block:'nearest'}))
}
function navigate(event: KeyboardEvent) {
  if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return
  if (event.key === 'Escape' && query.value) {
    event.preventDefault()
    query.value = ''
    input.value?.focus({ preventScroll:true })
    return
  }
  const inList = event.currentTarget !== input.value
  if (event.key === 'Enter' || (inList && event.key === ' ')) {
    event.preventDefault()
    active.value?.go()
    return
  }
  const page = event.key === 'PageDown' || event.key === 'PageUp'
  const edge = inList && (event.key === 'Home' || event.key === 'End')
  if (!page && !edge && event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return
  event.preventDefault()
  if (!results.value.length) return
  const by = event.key === 'ArrowDown' || event.key === 'PageDown' ? 1 : -1
  const step = page ? Math.max(1, Math.floor((list.value?.clientHeight ?? 0) / 50) - 1) : 1
  const next = edge ? (event.key === 'Home' ? 0 : shown.value.length - 1)
    : Math.max(0, Math.min(results.value.length - 1, cursor.value + step * by))
  if (next >= limit.value) limit.value += batch
  navigated = true
  cursor.value = next
  reveal()
}
function reset() {
  query.value = ''
  category.value = 'all'
  input.value?.focus({preventScroll:true})
}
</script>

<template>
  <div class="finder-search">
    <Glyph name="search" />
    <input
      ref="input" v-model="query" type="search" class="finder" aria-label="Search atlas" autocomplete="off" spellcheck="false"
      :placeholder="copy('Name, code, metric…','Název, kód, údaj…')" enterkeyhint="go"
      aria-autocomplete="list" aria-controls="finder-options" :aria-activedescendant="active ? 'finder-'+cursor : undefined"
      @keydown="navigate"
    >
    <button v-if="query" type="button" :aria-label="copy('Clear search','Vymazat hledání')" @click="query='';input?.focus()">×</button>
    <small v-if="pending" role="status" class="visually-hidden">Loading places…</small>
  </div>
  <div class="finder-filters">
    <select v-model="category" :aria-label="copy('Result type','Druh výsledku')">
      <option value="all">{{ copy('All types','Všechny typy') }}</option>
      <template v-for="(label,k) in categories" :key="k">
        <option v-if="k!=='sites' || earth && infrastructure" :value="k">{{ label }}</option>
      </template>
    </select>
    <span aria-live="polite">{{ term || category!=='all' ? copy('Results','Výsledky') : copy('Quick access','Rychlý výběr') }} · {{ results.length }}</span>
  </div>
  <small v-if="error" class="finder-error">Some geographic records are unavailable.</small>
  <div ref="list" class="finder-scroll">
    <div
      id="finder-options" role="listbox" :aria-label="copy('Search results','Výsledky hledání')"
      :tabindex="shown.length ? 0 : -1" :aria-activedescendant="active ? 'finder-'+cursor : undefined"
      @focus="reveal" @keydown="navigate"
    >
      <button
        v-for="(row,i) in shown" :id="'finder-'+i" :key="i" type="button" role="option"
        class="desk-row" tabindex="-1" :aria-selected="cursor===i" @click="row.go"
      >
        <svg v-if="row.flag" v-badge :data-row="i" class="finder-flag" viewBox="0 0 640 480" aria-hidden="true">
          <use v-if="visibleFlags.has(i)" :href="flagAsset(row.flag)" width="100%" height="100%" />
        </svg>
        <Glyph v-else :name="symbols[row.kind]" />
        <span><strong>{{ row.name }}</strong><small>{{ row.hint }}</small></span>
        <Glyph v-if="row.id && prefs.stars.includes(row.id)" name="watch" />
        <Glyph v-else-if="row.id && recent.includes(row.id)" name="timeline" />
        <span v-else aria-hidden="true" class="finder-go">↵</span>
      </button>
    </div>
    <div v-if="!shown.length" class="finder-empty">
      <span v-if="pending">Loading places…</span>
      <template v-else>
        <strong>No matches</strong>
        <p>{{ category==='all' ? copy('Try a shorter name or a country code.','Zkuste kratší název nebo kód státu.') : copy('Try searching across all types.','Zkuste hledat ve všech typech výsledků.') }}</p>
        <button v-if="category!=='all'" @click="category='all';input?.focus()">{{ copy('Search all types','Prohledat všechny typy') }}</button>
        <button v-else @click="reset">{{ copy('Clear search','Vymazat hledání') }}</button>
      </template>
    </div>
    <button v-else-if="limit < results.length" type="button" class="finder-more" @click="limit+=batch">
      {{ copy('Show more','Zobrazit další') }} · {{ limit }} / {{ results.length }}
    </button>
  </div>
  <div class="finder-keys" aria-hidden="true">
    <span><kbd>↑ ↓</kbd> {{ copy('Select','Vybrat') }}</span>
    <span><kbd>Enter</kbd> {{ copy('Open','Otevřít') }}</span>
    <span><kbd>Esc</kbd> {{ query ? copy('Clear','Vymazat') : t('Close') }}</span>
  </div>
</template>

<style>
dialog.desk.finder-desk[open] {
  --offset: min(8dvh, 68px);
  display: flex;
  flex-direction: column;
  width: min(600px, 96vw);
  max-height: min(84dvh, calc(var(--finder-height, 100dvh) - var(--offset) - 8px));
  margin: var(--offset) auto auto;
  overflow: hidden;
}
.finder-desk header { padding: 14px 20px; flex: none }
.finder-desk .desk-content { display:flex; flex-direction:column; padding: 14px 20px 0; min-height:0 }
.finder-desk .finder-search { display:flex; flex:none; position:relative; align-items:center }
.finder-search > svg { position:absolute; left:12px; color:var(--muted); pointer-events:none }
.finder-desk input.finder {
  width:100%; min-width:0; padding: 12px 40px; font-size:max(16px,1em);
  background:var(--raised); border:1px solid var(--line); color:var(--text)
}
.finder-desk input.finder::-webkit-search-cancel-button { display:none }
.finder-desk input.finder::placeholder { color:var(--muted); opacity:1 }
.finder-desk .finder-search > button {
  position:absolute; right:3px; width:38px; min-height:38px; padding:0; font-size:22px; background:none; border:none;
}
.finder-search .visually-hidden { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden }
.finder-filters, .finder-keys { display:flex; align-items:center; gap:12px; font-size:13px; color:var(--muted) }
.finder-filters { justify-content:space-between; padding:8px 0; border-bottom:1px solid var(--line) }
.finder-filters select { flex:0 1 auto; min-width:0; text-overflow:ellipsis }
.finder-filters span { overflow-wrap:anywhere; text-align:end; text-wrap:balance }
.finder-filters span[aria-live] { font-variant-numeric:tabular-nums }
.finder-keys { border-top:1px solid var(--line); padding:12px 0; gap:20px; flex-wrap:wrap }
.finder-keys kbd { color:var(--text); font:600 13px var(--body); margin-right:4px }
.finder-scroll:has(#finder-options:focus-visible) { outline:2px solid var(--gold); outline-offset:-2px }
.finder-scroll { overflow:auto; min-height:0; overscroll-behavior:contain; scrollbar-gutter:stable }
:root .finder-scroll .desk-row {
  display:grid; grid-template-columns:24px minmax(0,1fr) 18px; gap:12px; padding:10px;
  min-height:48px; border-radius:0; background:none; text-align:left; white-space:normal;
}
.finder-scroll .desk-row > span:first-of-type { display:flex; align-items:baseline; gap:4px 12px; flex-wrap:wrap; justify-content:space-between }
.finder-scroll .desk-row strong { font-size:calc(15px * var(--reading-scale)); line-height:1.35 }
.finder-scroll .desk-row small { font-size:calc(12px * var(--reading-scale)); text-align:left; line-height:1.4 }
.finder-scroll svg { width:20px; color:var(--blue-ink); justify-self:center }
.finder-scroll svg:last-child { width:16px; color:var(--gold) }
.finder-scroll .finder-flag { width:24px; height:18px; outline:1px solid var(--line) }
.finder-go { visibility:hidden; color:var(--mint); font-size:19px }
:root .finder-scroll .desk-row[aria-selected=true] { background:var(--raised); box-shadow:inset 3px 0 var(--mint) }
.finder-scroll .desk-row[aria-selected=true] .finder-go { visibility:visible }
:root .finder-scroll .desk-row:hover { background:var(--hover) }
.finder-error { color:var(--bad); padding:4px 0 }
.finder-empty { padding-block:22px; text-align:center }
.finder-empty p { color:var(--muted) }
.finder-more { width:100%; margin:8px 0 }
@media (max-width:620px), (max-height:540px) {
  dialog.desk.finder-desk[open] { --offset:max(8px,env(safe-area-inset-top)); max-height:calc(var(--finder-height,100dvh) - var(--offset) - 8px) }
  .finder-desk .desk-content { padding:10px 12px 0 }
  .finder-desk header { padding:6px 12px }
  .finder-desk header small, .finder-keys { display:none }
  .finder-desk header h2 { font-size:21px }
  .finder-scroll { scrollbar-gutter:auto }
  :root .finder-scroll .desk-row { gap:10px; padding:9px 8px; grid-template-columns:24px minmax(0,1fr) 16px }
  .finder-scroll .desk-row > span:first-of-type { display:grid; gap:2px }
  .finder-go { display:none }
  .finder-filters { padding-block:6px }
}
@media (max-height:460px) and (min-width:540px) {
  .finder-desk .desk-content { display:grid; grid-template-columns:minmax(0,1fr) minmax(120px,32%); gap:6px 10px }
  .finder-desk .finder-scroll, .finder-desk .finder-error { grid-column:1/-1 }
  .finder-filters { padding:0; border:0 }
  .finder-filters span { display:none }
  .finder-filters select { width:100%; max-width:none }
}
</style>
