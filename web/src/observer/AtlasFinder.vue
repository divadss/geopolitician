<script setup lang="ts">
import { computed, ref, shallowRef, onMounted } from 'vue'
import { type AtlasCountry, type World, type WorldEvent, type HistoricalInfrastructure, request } from '../api'
import { mapAsset } from '../map-assets'
import { metrics, type Metric } from '../map-metrics'
import { organizations } from './geography'
import { czechName, displayCountry, fold } from './preferences'
import { t } from './locale'

const props = defineProps<{ world: World; directory?: {id:string;names:string[]}[]; atlas: AtlasCountry[]; news: WorldEvent[]; earth: boolean; worldId: string; infrastructure: boolean }>()
const emit = defineEmits<{ inspect: [id:string, politics?:boolean]; story:[item:WorldEvent]; metric:[key:Metric]; site:[site:HistoricalInfrastructure['sites'][number], all:HistoricalInfrastructure['sites']]; place:[x:number,y:number]; organization:[id:string] }>()
const input = ref<HTMLInputElement>()
const query = ref('')
const error = ref(false)
type Place = { properties:{name:string; territory:string}; geometry:{ coordinates:[number,number] } }
const cities = shallowRef<Place[]>([])
const sites = shallowRef<HistoricalInfrastructure['sites']>([])
onMounted(async () => {
  input.value?.focus()
  if (!props.earth) return
  try {
    cities.value = (await (await fetch(mapAsset('places.geojson'))).json()).features
    if (props.infrastructure) sites.value = (await request<HistoricalInfrastructure>('/' + encodeURIComponent(props.worldId) + '/infrastructure')).sites
  } catch { error.value = true }
})
const results = computed(() => {
  const q = fold(query.value)
  const list: { name:string; hint:string; go:()=>void; match:number }[] = []
  function add(name:string, hint:string, go:()=>void, aliases='') {
    const n = fold(name)
    if (!q || fold([n,aliases].join(' ')).includes(q)) list.push({ name,hint,go,match:n===q ? 0 : n.startsWith(q) ? 1 : 2 })
  }
  for (const c of props.atlas) {
    const alt = czechName(c.flag,c.id)
    add(displayCountry(c), [c.id,displayCountry(c)===c.name ? alt : c.name].filter(Boolean).join(' · '), () => emit('inspect',c.id),[c.id,c.name, alt,...(c.aliases ?? [])].join(' '))
  }
  for (const [k,v] of Object.entries(metrics))
    if (k !== 'thematic' && k !== 'none') add(t(v.label), t('Map indicator'), () => emit('metric',k as Metric),v.label)
  if (q) {
    for (const c of props.atlas) for (const r of c.regions)
      add(r.name,displayCountry(c),() => emit('inspect',r.id),[r.id,...(r.aliases ?? [])].join(' '))
    for (const entry of props.directory ?? []) {
      const country = props.world.countries.find(c=>c.id===entry.id)
      for (const name of entry.names) add(name,country?.name ?? entry.id,()=>emit('inspect',entry.id,true))
    }
    for (const f of props.world.constitution?.federations ?? []) add(f.name,f.id,()=>emit('inspect',f.chair))
    if (props.worldId === 'world-2000') for (const org of Object.keys(organizations)) add(org,t('Opening membership'),()=>emit('organization',org))
    for (const e of props.news) add(e.title,e.date,()=>emit('story',e),e.explanation)
    for (const p of cities.value) add(p.properties.name,p.properties.territory,()=>emit('place',...p.geometry.coordinates))
    for (const site of sites.value) add(site.name,site.location,()=>emit('site',site,sites.value))
  }
  return list.sort((a,b)=>a.match-b.match).slice(0,40)
})
</script>
<template>
  <input ref="input" v-model="query" type="search" class="finder" aria-label="Search atlas" placeholder="Country, city, party, event or indicator…" @keydown.enter="results[0]?.go()">
  <p v-if="error">Some geographic records are unavailable.</p>
  <p v-if="!results.length">No matches</p>
  <button v-for="(r,i) in results" :key="i" class="desk-row" @click="r.go"><strong>{{ r.name }}</strong><small>{{ r.hint }}</small></button>
</template>
