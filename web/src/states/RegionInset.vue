<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { mapAsset } from '../map-assets'
import { t } from '../observer/locale'
import { place } from './catalog'
type Area = { id: string; d: string; x0: number; x1: number; y0: number; y1: number }
const props = defineProps<{ country: string; caption?: string; region: string; available: Set<string> }>()
const overview = ref(false)
const emit = defineEmits<{ pick: [region: string] }>()
const shapes = shallowRef<Area[]>([])
watch(() => props.country, async (id, _, cleanup) => {
  shapes.value = []
  overview.value = false
  if (!id || !/^[\w-]+$/.test(id)) return
  const stop = new AbortController()
  cleanup(() => stop.abort())
  try {
    const response = await fetch(mapAsset('insets/' + id + '.json'), { signal: stop.signal })
    if (!response.ok) return
    const sheet: Area[] = await response.json()
    if (!stop.signal.aborted) shapes.value = sheet
  } catch { /* The full region list remains available without the inset. */ }
}, { immediate: true })
const current = computed(() => shapes.value.find(s => s.id === props.region))
const frame = computed(() => {
  const x = Math.min(...shapes.value.map(s => s.x0)), y = Math.min(...shapes.value.map(s => s.y0))
  const width = Math.max(12, Math.max(...shapes.value.map(s => s.x1)) - x)
  const height = Math.max(12, Math.max(...shapes.value.map(s => s.y1)) - y)
  const padding = Math.max(width, height) * .04
  return { view: [x - padding, y - padding, width + padding * 2, height + padding * 2].join(' '), size: Math.max(width, height) }
})
const bounds = computed(() => {
  const centre = current.value
  if (!centre) return
  const w = Math.max(12, centre.x1 - centre.x0)
  const h = Math.max(12, centre.y1 - centre.y0)
  const x = (centre.x0 + centre.x1) / 2, y = (centre.y0 + centre.y1) / 2
  const size = Math.max(w / 2, h) * 2.95
  return [x - size, y - size / 2, size * 2, size].join(' ')
})
</script>

<template>
  <div v-if="current" class="state-cutout">
    <svg class="local" :viewBox="overview ? frame.view : bounds" :preserveAspectRatio="overview ? 'xMidYMid meet' : 'xMidYMid slice'" role="img" :aria-label="place(region)">
      <g fill-rule="evenodd">
        <path
          v-for="area in shapes" :key="area.id" :d="area.d" vector-effect="non-scaling-stroke"
          :class="{ unavailable: !available.has(area.id) }" @click="available.has(area.id) && emit('pick', area.id)"
        >
          <title>{{ place(area.id) }}</title>
        </path>
        <path :d="current.d" class="chosen" vector-effect="non-scaling-stroke" />
      </g>
    </svg>
    <button type="button" :aria-label="overview ? t('Show nearby regions') : t('Show entire country')" :aria-pressed="overview" @click="overview = !overview">
      <svg :viewBox="overview ? bounds : frame.view" aria-hidden="true">
        <path v-for="area in shapes" :key="area.id" :d="area.d" stroke="none" fill-rule="evenodd" />
        <path :d="current.d" class="chosen" stroke="none" fill-rule="evenodd" />
        <circle v-if="!overview" :cx="(current.x0 + current.x1) / 2" :cy="(current.y0 + current.y1) / 2" :r="frame.size * .05" />
      </svg>
    </button>
    <div>{{ place(caption ?? country) }}<b>{{ place(region) }}</b></div>
  </div>
</template>

<style scoped>
.state-cutout { position:relative; border:1px solid var(--line); background:var(--raised); isolation:isolate; overflow:hidden }
.state-cutout .local { display:block; width:100%; height:clamp(128px,20dvh,212px) }
path { fill:color-mix(in srgb,var(--muted) 32%,var(--raised)) }
.local path { cursor:pointer; stroke:var(--panel); stroke-width:1.25; fill:color-mix(in srgb,var(--muted) 32%,var(--raised)) }
.local path.unavailable { fill:var(--line); cursor:default; opacity:.5 }
.local path:not(.unavailable):hover { fill:color-mix(in srgb,var(--mint) 42%,var(--raised)) }
.state-cutout path.chosen { stroke:var(--text); fill:var(--mint); pointer-events:none; stroke-width:1.6 }
.state-cutout button { position:absolute; inset:6px 6px auto auto; width:24%; max-width:110px; height:37%; padding:0; background:var(--panel) }
.state-cutout button svg { width:100%; height:100%; display:block; pointer-events:none }
.state-cutout circle { fill:none; stroke:var(--gold); stroke-width:2; vector-effect:non-scaling-stroke }
.state-cutout div { position:absolute; inset:auto auto 0 0; display:grid; background:var(--panel); padding:4px 9px;
  pointer-events:none; line-height:1.35; color:var(--muted); font-size:12px; max-width:76% }
.state-cutout div b { color:var(--text); font-size:14px }
</style>
