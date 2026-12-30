<script setup lang="ts">
import { reportText } from './reports'
import { computed, ref, shallowRef, onMounted, watch } from 'vue'
import { type AtlasCountry, type World, type WorldEvent, type Scenario, type HistoricalInfrastructure } from '../api'
import { loadPlaces, loadInfrastructure, type Place } from './geography-data'
import { localPlace, localRegion, czechPlaces, localLocation } from './place-names'
import { metricAvailable, metrics, type Metric } from '../map-metrics'
import { organizations } from './geography'
import { czechName, displayCountry, fold, prefs } from './preferences'
import { t } from './locale'

const props = defineProps<{ scenario:Scenario; world: World; directory?: {id:string;names:string[]}[]; atlas: AtlasCountry[]; news: WorldEvent[]; earth: boolean; worldId: string; infrastructure: boolean }>()
const emit = defineEmits<{ inspect: [id:string, politics?:boolean]; story:[item:WorldEvent]; metric:[key:Metric]; site:[site:HistoricalInfrastructure['sites'][number], all:HistoricalInfrastructure['sites']]; place:[x:number,y:number]; organization:[id:string] }>()
const input = ref<HTMLInputElement>()
const query = ref('')
const error = ref(false)
const pending = ref(props.earth && props.infrastructure ? 2 : 1)
function done() { pending.value-- }
const cities = shallowRef<Place[]>([])
const sites = shallowRef<HistoricalInfrastructure['sites']>([])
onMounted(() => {
  input.value?.focus()
  const failed = () => { error.value = true }
  void loadPlaces(props.earth).then(value => { cities.value = value }, failed).finally(done)
  if (props.earth && props.infrastructure) void loadInfrastructure(props.worldId).then(value => { sites.value = value.sites }, failed).finally(done)
})
function entry(name: string, hint: string, go: () => void, aliases = '') {
  const key = fold(name)
  return { name, hint, go, key, text: key + ' ' + fold(aliases) }
}
const primary = computed(() => {
  const list = props.atlas.map(c => {
    const alt = czechName(c.id)
    const name = displayCountry(c)
    return entry(name, [t('Country'),c.id,name===c.name ? alt : c.name].filter(Boolean).join(' · '),
      () => emit('inspect',c.id),[c.id,c.name, alt,...(c.aliases ?? [])].join(' '))
  })
  for (const [k,v] of Object.entries(metrics))
    if (k !== 'thematic' && k !== 'none' && metricAvailable(k as Metric,props.scenario)) list.push(entry(t(v.label), t('Map indicator'), () => emit('metric',k as Metric),v.label))
  return list
})
const regions = computed(() => props.atlas.flatMap(c => {
  const hint = t('Region') + ' · ' + displayCountry(c)
  return c.regions.map(r => entry(localRegion(r), hint, () => emit('inspect',r.id),
    [r.name,czechPlaces[r.name],r.id,...(r.aliases ?? [])].join(' ')))
}))
const parties = computed(() => {
  const names = new Map(props.world.countries.map(c => [c.id, displayCountry(c)]))
  return (props.directory ?? []).flatMap(p => p.names.map(name =>
    entry(t(name),t('Party')+' · '+(names.get(p.id) ?? p.id),()=>emit('inspect',p.id,true),name)))
})
const groups = computed(() => [
  ...(props.world.constitution?.federations ?? []).map(f => entry(displayCountry(f),f.id,()=>emit('inspect',f.chair),f.name)),
  ...(props.worldId === 'world-2000' ? Object.keys(organizations).map(org => entry(org,t('Opening membership'),()=>emit('organization',org))) : []),
])
const news = computed(() => props.news.map(e => entry(t(e.title),e.date,()=>emit('story',e),[e.title,e.explanation,reportText(e.explanation)].join(' '))))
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
    return entry(localPlace(p.name), label + location, () => emit('place', ...geometry.coordinates),
      [p.name, czechPlaces[p.name], ...(p.aliases ?? []), p.territory, location].join(' '))
  })
})
const siteTypes = { airport:'Airport', rail:'Rail infrastructure', canal:'Canal', port:'Seaport' }
const locations = computed(() => sites.value.map(s =>
  entry(localPlace(s.name),t(siteTypes[s.kind])+' · '+localLocation(s.location, props.atlas),()=>emit('site',s,sites.value),
    [s.name,czechPlaces[s.name],s.location].join(' '))))
const sources = [primary, regions, parties, groups, news, places, locations]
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

const results = computed(() => {
  const q = fold(query.value)
  if (!q) return primary.value.slice(0,40)
  const exact: ReturnType<typeof entry>[] = []
  const prefixes: typeof exact = []
  const matches: typeof exact = []
  for (const source of sources) {
    for (const item of source.value) {
      if (item.key === q) {
        exact.push(item)
        if (exact.length === 40) return exact
      } else if (prefixes.length < 40 && item.key.startsWith(q)) prefixes.push(item)
      else if (matches.length < 40 && item.text.includes(q)) matches.push(item)
    }
  }
  return exact.concat(prefixes,matches).slice(0,40)
})
</script>
<template>
  <input ref="input" v-model="query" type="search" class="finder" aria-label="Search atlas" placeholder="Country, city, party, event or indicator…" @keydown.enter="results[0]?.go()">
  <p v-if="error">Some geographic records are unavailable.</p>
  <p v-if="pending" role="status">Loading places…</p>
  <p v-else-if="!results.length">No matches</p>
  <button v-for="(r,i) in results" :key="i" class="desk-row" @click="r.go"><strong>{{ r.name }}</strong><small>{{ r.hint }}</small></button>
</template>
