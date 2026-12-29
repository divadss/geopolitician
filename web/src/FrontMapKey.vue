<script setup lang="ts">
import { computed, ref } from 'vue'
import type { BattleMarker } from './api'
import { controlPercent } from './format'
import { atRegionEdge } from './map-overlays'
import { controlReading, occupyingCountry } from './front-surface'
import { t } from './observer/locale'

const props = defineProps<{
  fronts: BattleMarker[]
  countryFill: (id: string) => string
  borders: boolean
  deployment: boolean
  control: boolean
  closeUp: boolean
}>()
defineEmits<{ focus: [sector: number] }>()
const open = ref(false)
const active = computed(() => props.fronts.some(m => m.battles.some(b => b.line && !atRegionEdge(b.line.lanes))))
const zones = computed(() => {
  const signs = new Map<string, { side: string; caption: string; value: string; focus?: number; color?: string }>()
  if (!props.control) return []
  for (const m of props.fronts) {
    const line = m.battles.length === 1 ? m.battles[0]?.line : undefined
    if (!line) continue
    const reading = controlReading(line)
    if (!reading) continue
    const { side, domestic, occupied, gap, sector } = reading
    const occupier = occupyingCountry(line)
    function add(side: string, caption: string, share: number, focus?: number) {
      if (share <= 1e-9) return
      const color = side !== 'gap' && occupier ? props.countryFill(occupier) : undefined
      const previous = signs.get(side + caption)
      signs.set(side + caption, { side, caption, value: props.fronts.length === 1 ? controlPercent(share) : '',
        color: previous && previous.color !== color ? '#bcbab2' : color,
        focus: props.fronts.length === 1 ? focus : undefined })
    }
    if (side) add(side, domestic ? 'Opposition control' : 'Occupied ground', occupied, atRegionEdge(line.lanes) ? undefined : sector)
    add('gap', 'Unheld ground', gap)
  }
  return [...signs.values()]
})
</script>

<template>
  <div v-if="active || zones.length" class="legend front-map-key" :class="{ open }" role="group" :aria-label="t('Map symbols')">
    <button class="more" type="button" :aria-expanded="open" @click="open = !open">{{ t('Map symbols') }} {{ open ? '−' : '+' }}</button>
    <span v-if="borders" class="border">{{ t('Country borders') }}</span>
    <span v-if="active" class="line">{{ t('Front line') }}</span>
    <span v-if="deployment" class="route" :title="t('The solid line shows the distance travelled. Dashes mark the route ahead.')">
      <svg width="26" height="12" viewBox="0 0 26 12" fill="none" stroke="currentColor" stroke-width="2.4" aria-hidden="true">
        <path d="M0 6h13m2 0h5m2 0h4M8 1l5 5-5 5" />
      </svg>{{ t('Troop movement') }}
    </span>
    <span
      v-for="z in zones" :key="z.side + z.caption" :class="['band', z.side, { occupied: z.color }]"
      :style="{ '--occupier': z.color }" :title="t('Share of the battlefield, not a change of sovereignty.')"
    >
      <button
        v-if="z.focus != null" class="focus-ground" type="button"
        :title="closeUp ? t('Show the whole front') : t('Zoom to the largest foothold') + ' · ' + t('Front sector') + ' ' + (z.focus + 1)"
        :aria-label="t(z.caption) + ' ' + z.value + ' · ' + (closeUp ? t('Show the whole front') : t('Zoom to the largest foothold'))"
        @click="$emit('focus', z.focus)"
      >
        {{ t(z.caption) }} <b>{{ z.value }}</b>
        <svg width="14" height="14" viewBox="0 0 16 16" stroke="currentColor" stroke-width="1.5" fill="none" aria-hidden="true">
          <circle cx="6.5" cy="6.5" r="5.25" /><path d="M10 10l5 5M3.5 6.5h6" /><path v-if="!closeUp" d="M6.5 3.5v6" />
        </svg>
      </button>
      <template v-else>{{ t(z.caption) }} <b v-if="z.value">{{ z.value }}</b></template>
    </span>
  </div>
</template>

<style scoped>
.shell .front-map-key { align-items: center; gap: 5px 13px; font-variant-numeric: tabular-nums; }
.front-map-key .more { display: none; }
html[data-theme] .front-map-key button { font: inherit; color: var(--text); background: transparent; padding: 0;
  min-height: 0; border: 0; pointer-events: auto; }
html[data-theme] .front-map-key button.focus-ground { display: inline-flex; align-items: center; gap: 5px;
  margin: -4px 0; min-height: 24px; }
.front-map-key button.focus-ground:hover { text-decoration: underline; }
.front-map-key span { display: inline-flex; gap: 5px; align-items: center; pointer-events: auto; }
.front-map-key span:not(.route)::before { content: ''; width: 21px; height: 2px; background: #253b42; box-shadow: 0 0 0 1px #fff9e9; }
.front-map-key span.line::before { background: #c7321e; height: 4px; }
.front-map-key span.band::before { height: 12px; box-shadow: inset 0 0 0 1px #253b4233;
  background: repeating-linear-gradient(45deg, #17679a 0 2px, #b0d1df 2px 6px); }
.front-map-key span.B::before { background: repeating-linear-gradient(-45deg, #b94420 0 2px, #f3bea0 2px 6px); }
.front-map-key span.occupied::before {
  background: repeating-linear-gradient(var(--angle, 45deg), rgba(0,0,0,.45) 0 1.5px, transparent 1.5px 7px) var(--occupier);
}
.front-map-key span.occupied.B { --angle: -45deg; }
.front-map-key span.gap::before { background: radial-gradient(circle, #73572a 1px, transparent 1.4px) 0 0 / 5px 5px #f4d288; }
.front-map-key .route svg { filter: drop-shadow(0 1px #fff9e9) drop-shadow(0 -1px #fff9e9); }
@media (max-width: 720px), (max-height: 510px) {
  .shell .front-map-key { padding-block: 0; gap: 2px 10px; font-size: 11px; }
  html[data-theme] .front-map-key button.more { display: block; min-height: 30px; color: var(--mint); }
  html[data-theme] .front-map-key button.focus-ground { margin: 0; min-height: 30px; }
  .front-map-key:not(.open) span { display: none; }
  .front-map-key:not(.open) .band:not(.gap):last-of-type,
  .front-map-key:not(.open) .band:not(.gap):has(+ .gap) { display: inline-flex; }
  .shell .front-map-key.open { padding-bottom: 6px; gap: 6px 12px; }
}
</style>
