<script setup lang="ts">
import { localRegion } from './observer/place-names'
import { percentLabel } from './format'
import { computed, ref, shallowRef } from 'vue'
import type { PoliticalReport } from './api'
import { mapAsset } from './map-assets'
import type { FeatureCollection, Polygon, MultiPolygon } from 'geojson'

const props = defineProps<{ life: PoliticalReport; color: (id: string) => string }>()
type Atlas = FeatureCollection<Polygon | MultiPolygon, { id: string }>
const geo = shallowRef<Atlas>()
const error = ref(false)
const busy = ref(false)
const current = ref('')
const mode = ref('votes')
const counted = computed(() => mode.value === 'votes' && !!props.life.pollDate)
async function load(e: Event) {
  if (!(e.target as HTMLDetailsElement).open || geo.value || busy.value) return
  busy.value = true
  error.value = false
  try {
    const response = await fetch(mapAsset('regions.geojson'))
    if (!response.ok) throw new Error('Map unavailable')
    geo.value = await response.json()
  } catch { error.value = true }
  finally { busy.value = false }
}
const results = computed(() => props.life.regions.map(r => {
  const values = counted.value ? Object.entries(r.votes ?? {}).map(([id, total]) => ({
    id, total, name: props.life.parties.find(p => p.id === id)?.name ??
      props.life.partiesDetail?.archive.find(p => p.id === id)?.name ?? id,
  })) : props.life.parties.map((p, i) => ({ id: p.id, name: p.name, total: r.support[i] ?? 0 }))
  values.sort((a, b) => b.total - a.total)
  const total = values.reduce((n, p) => n + p.total, 0)
  const winner = total && values[0]?.total !== values[1]?.total ? values[0] : null
  return { id: r.id, name: localRegion(r), winner, share: winner ? 100 * winner.total / total : 0 }
}))
const selected = computed(() => results.value.find(r => r.id === current.value) ?? results.value[0])
const shapes = computed(() => {
  const byId = new Map(results.value.map(r => [r.id, r]))
  const regions = (geo.value?.features ?? []).filter(f => byId.has(f.properties.id))
  const polygons = regions.map(f => ({
    data: byId.get(f.properties.id)!,
    rings: f.geometry.type === 'Polygon' ? f.geometry.coordinates : f.geometry.coordinates.flat(),
  }))
  const points = polygons.flatMap(p => p.rings.flat())
  if (!points.length) return []
  // Project around the circular mean to keep island groups across the date line together.
  const rad = Math.PI / 180
  const sum = (fn: (v: number) => number) => points.reduce((s, p) => s + fn(p[0]! * rad), 0)
  const center = Math.atan2(sum(Math.sin), sum(Math.cos)) / rad
  const scale = Math.cos(points.reduce((s, p) => s + p[1]!, 0) * rad / points.length)
  const x = (n: number) => (((n - center + 540) % 360) - 180) * scale
  let left = Infinity, right = -Infinity, top = -Infinity, bottom = Infinity
  for (const p of points) {
    left = Math.min(left, x(p[0]!)); right = Math.max(right, x(p[0]!))
    top = Math.max(top, p[1]!); bottom = Math.min(bottom, p[1]!)
  }
  const zoom = Math.min(308 / Math.max(.001, right - left), 186 / Math.max(.001, top - bottom))
  return polygons.map(({ data, rings }) => ({
    ...data,
    d: rings.map(ring => 'M' + ring.map(p => (160 + (x(p[0]!) - (left + right) / 2) * zoom).toFixed(2) + ',' +
      (100 + ((top + bottom) / 2 - p[1]!) * zoom).toFixed(2)).join('L') + 'Z').join(''),
  }))
})
</script>
<template>
  <details class="assembly" @toggle="load">
    <summary>Regional voting map</summary>
    <label v-if="life.pollDate">Map data
      <select v-model="mode">
        <option value="votes">Last counted ballot</option>
        <option value="survey">Current preferences</option>
      </select>
    </label>
    <small v-if="counted">Last counted ballot · {{ life.pollDate }}</small>
    <small v-else>Current preferences · {{ life.asOf }}</small>
    <p v-if="busy">Loading boundaries…</p>
    <p v-if="error">Map unavailable. Select a region below.</p>
    <svg v-if="shapes.length" viewBox="0 0 320 200" role="img" aria-label="Leading party by region">
      <path
        v-for="r in shapes" :key="r.id" :d="r.d" fill-rule="evenodd" :fill="r.winner ? color(r.winner.id) : '#75818b'"
        :stroke="r.id === selected?.id ? '#fff' : '#162630'" :stroke-width="r.id === selected?.id ? 1.4 : 0.45"
        @pointerenter="current = r.id" @click="current = r.id"
      >
        <title>{{ r.name }} · {{ r.winner?.name ?? '—' }} {{ percentLabel(r.share / 100) }}</title>
      </path>
    </svg>
    <label>Region
      <select :value="selected?.id" @change="current = ($event.target as HTMLSelectElement).value">
        <option v-for="r in results" :key="r.id" :value="r.id">{{ r.name }}</option>
      </select>
    </label>
    <p v-if="selected?.winner">
      <i :style="{ background: color(selected.winner.id) }" />{{ selected.winner.name }} · {{ percentLabel(selected.share / 100) }}
    </p>
    <p v-else>No unique winner</p>
  </details>
</template>
<style scoped>
svg { width: 100%; background: #142630; border-radius: 8px; margin-top: 8px; }
path { cursor: pointer; }
i { display: inline-block; width: 10px; height: 10px; border-radius: 50%; margin-right: 6px; }
label, select { display: block; width: 100%; margin-top: 6px; }
</style>
