<script setup lang="ts">
import { computed, ref, shallowRef, onMounted } from 'vue'
import { type AtlasCountry, type World, type WorldEvent, type HistoricalInfrastructure } from '../api'
import { loadPlaces, loadInfrastructure, type Place } from './geography-data'
import { metrics, type Metric } from '../map-metrics'
import { organizations } from './geography'
import { czechName, displayCountry, fold } from './preferences'
import { t } from './locale'

const props = defineProps<{ world: World; directory?: {id:string;names:string[]}[]; atlas: AtlasCountry[]; news: WorldEvent[]; earth: boolean; worldId: string; infrastructure: boolean }>()
const emit = defineEmits<{ inspect: [id:string, politics?:boolean]; story:[item:WorldEvent]; metric:[key:Metric]; site:[site:HistoricalInfrastructure['sites'][number], all:HistoricalInfrastructure['sites']]; place:[x:number,y:number]; organization:[id:string] }>()
const input = ref<HTMLInputElement>()
const query = ref('')
const error = ref(false)
const cities = shallowRef<Place[]>([])
const sites = shallowRef<HistoricalInfrastructure['sites']>([])
onMounted(() => {
  input.value?.focus()
  if (!props.earth) return
  const failed = () => { error.value = true }
  void loadPlaces().then(value => { cities.value = value }, failed)
  if (props.infrastructure) void loadInfrastructure(props.worldId).then(value => { sites.value = value.sites }, failed)
})
function entry(name: string, hint: string, go: () => void, aliases = '') {
  const key = fold(name)
  return { name, hint, go, key, text: key + ' ' + fold(aliases) }
}
const primary = computed(() => {
  const list = props.atlas.map(c => {
    const alt = czechName(c.id)
    return entry(displayCountry(c), [c.id,displayCountry(c)===c.name ? alt : c.name].filter(Boolean).join(' · '),
      () => emit('inspect',c.id),[c.id,c.name, alt,...(c.aliases ?? [])].join(' '))
  })
  for (const [k,v] of Object.entries(metrics))
    if (k !== 'thematic' && k !== 'none') list.push(entry(t(v.label), t('Map indicator'), () => emit('metric',k as Metric),v.label))
  return list
})
const regions = computed(() => props.atlas.flatMap(c => c.regions.map(r =>
  entry(r.name, displayCountry(c), () => emit('inspect',r.id), [r.id,...(r.aliases ?? [])].join(' ')))))
const parties = computed(() => {
  const names = new Map(props.world.countries.map(c => [c.id, c.name]))
  return (props.directory ?? []).flatMap(p => p.names.map(name =>
    entry(name,names.get(p.id) ?? p.id,()=>emit('inspect',p.id,true))))
})
const groups = computed(() => [
  ...(props.world.constitution?.federations ?? []).map(f => entry(f.name,f.id,()=>emit('inspect',f.chair))),
  ...(props.worldId === 'world-2000' ? Object.keys(organizations).map(org => entry(org,t('Opening membership'),()=>emit('organization',org))) : []),
])
const news = computed(() => props.news.map(e => entry(e.title,e.date,()=>emit('story',e),e.explanation)))
const places = computed(() => cities.value.map(p => entry(p.properties.name,p.properties.territory,()=>emit('place',...p.geometry.coordinates))))
const locations = computed(() => sites.value.map(s => entry(s.name,s.location,()=>emit('site',s,sites.value))))
const results = computed(() => {
  const q = fold(query.value)
  if (!q) return primary.value.slice(0,40)
  const exact: ReturnType<typeof entry>[] = []
  const prefixes: typeof exact = []
  const matches: typeof exact = []
  for (const source of [primary, regions, parties, groups, news, places, locations]) {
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
  <p v-if="!results.length">No matches</p>
  <button v-for="(r,i) in results" :key="i" class="desk-row" @click="r.go"><strong>{{ r.name }}</strong><small>{{ r.hint }}</small></button>
</template>
