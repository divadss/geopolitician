<script setup lang="ts">
import { computed, ref, useId, useTemplateRef, watch } from 'vue'
import { t } from '../observer/locale'
import { politicalFill } from '../country-colors'
import { place } from './catalog'
import type { Frontier } from './model'
import { useRegionSheets } from './regionSheets'

const props = defineProps<{ frontier: Frontier; sheets: Record<string, string>; home: string; country: string }>()
const emit = defineEmits<{ locate: [id: string] }>()
const pattern = 'occupied-' + useId()
const occupation = {
  local: { label: 'Occupied by our forces', angle: -42 },
  foreign: { label: 'Occupied by foreign forces', angle: 42 },
}
const chosen = ref(props.home)
const focus = ref('')
const districts = computed(() => new Map(props.frontier.districts.map(d => [d.region, d])))
const region = computed(() => districts.value.has(chosen.value) ? chosen.value : props.frontier.districts[0]!.region)
const connections = computed(() => (props.frontier.crossings ?? []).filter(c => c.from === region.value)
  .sort((a,b) => place(a.to).localeCompare(place(b.to))))
const openCount = computed(() => connections.value.reduce((sum, c) => sum + Number(!c.obstacle), 0))
const list = useTemplateRef<HTMLDivElement>('crossingList')
const adjacent = computed(() => new Map(connections.value.map(c => [c.to, c])))
const neighbour = computed(() => adjacent.value.get(focus.value))
const crossing = {
  war: 'Closed by war', occupation: 'Closed by occupation', contested: 'Contested control',
  administration: 'Separate civil administration',
}
watch(region, () => {
  focus.value = ''
  if (list.value) list.value.scrollTop = 0
})
// Selecting a neighbour on the map should reveal its crossing without
// scrolling the government office or moving the map out of view.
watch(focus, id => {
  const box = list.value
  const row = id && box?.querySelector('button[aria-pressed=true]')
  if (!row || !box || box.scrollHeight <= box.clientHeight) return
  const item = row.getBoundingClientRect()
  const bounds = box.getBoundingClientRect()
  if (item.top < bounds.top) box.scrollTop += item.top - bounds.top
  else if (item.bottom > bounds.bottom) box.scrollTop += item.bottom - bounds.bottom
}, { flush: 'post' })
function select(id: string) {
  if (adjacent.value.has(id)) focus.value = focus.value === id ? '' : id
  else if (districts.value.has(id)) { chosen.value = id; focus.value = '' }
}
const sheets = useRegionSheets(() => [props.sheets[region.value], ...connections.value.map(c => props.sheets[c.to])])
const chart = computed(() => {
  const local = sheets.value.get(props.sheets[region.value] ?? '')
  const base = local?.[0]?.projection
  const centre = local?.find(a => a.id === region.value)
  if (!base || !centre) return
  const longitude = base.west + (centre.x0 + centre.x1) / (2000 * base.cos)
  let { x0, y0, x1, y1 } = centre
  const paths = []
  const marks = new Map<keyof typeof occupation, string>()
  for (const group of sheets.value.values()) {
    const source = group[0]?.projection
    if (!source) continue
    const scale = base.cos / source.cos
    const dy = (base.north - source.north) * 1000
    for (const a of group) {
      // Work in the selected district's projection. Choose the closest copy
      // of each sheet when a land boundary crosses the 180th meridian.
      const mid = source.west + (a.x0 + a.x1) / (2000 * source.cos)
      const dx = (source.west + 360 * Math.round((longitude - mid) / 360) - base.west) * 1000 * base.cos
      const district = districts.value.get(a.id)
      const link = adjacent.value.get(a.id)
      const selected = a.id === neighbour.value?.to
      if (selected) {
        x0 = Math.min(x0, dx + a.x0 * scale)
        x1 = Math.max(x1, dx + a.x1 * scale)
        y0 = Math.min(y0, dy + a.y0)
        y1 = Math.max(y1, dy + a.y1)
      }
      const own = district?.sovereign === props.country
      const occupier = district?.occupier
      const custody = occupier ? occupier === props.country ? 'local' : 'foreign' : null
      const fill = occupier ? politicalFill(occupier) : undefined
      if (custody && fill) marks.set(custody, marks.has(custody) && marks.get(custody) !== fill ? 'var(--raised)' : fill)
      const status = link?.obstacle ? t(crossing[link.obstacle]) : link ? t('Accessible') : ''
      paths.push({
        id: a.id, d: a.d, transform: 'translate(' + dx + ' ' + dy + ') scale(' + scale + ' 1)',
        label: [place(a.id), link && place(link.country), status, occupier && t('Occupation') + ' · ' + place(occupier)].filter(Boolean).join(' · '),
        custody, fill, priority: selected ? 4 : a.id === region.value ? 3 : district ? 2 : link ? 1 : 0,
        classes: { own, occupied: !!occupier, administered: district?.administrator === props.country && !own && !occupier, local: a.id === region.value,
          blocked: link?.obstacle || district?.contested, linked: !!link, selected, selectable: !!district || !!link },
      })
    }
  }
  const span = Math.max(12, (x1 - x0) / 1.65, y1 - y0) * (neighbour.value ? 1.15 : 2.95)
  const view = [(x0 + x1) / 2 - span, (y0 + y1 - span) / 2, span * 2, span].join(' ')
  return { paths: paths.sort((a,b) => a.priority - b.priority), view, stripe: span / 26, marks: [...marks] }
})
</script>

<template>
  <section class="territorial" data-testid="territory-map" aria-label="Land connections">
    <div v-if="chart" class="cutout">
      <svg :viewBox="chart.view" role="img" :aria-label="place(region)">
        <defs>
          <pattern
            v-for="[key] in chart.marks" :id="pattern + key" :key="key" :width="chart.stripe" :height="chart.stripe"
            patternUnits="userSpaceOnUse" :patternTransform="'rotate(' + occupation[key].angle + ')'"
          >
            <rect :width="chart.stripe * .24" :height="chart.stripe" fill="rgba(0,0,0,.45)" />
          </pattern>
        </defs>
        <g v-for="a in chart.paths" :key="a.id" :transform="a.transform" fill-rule="evenodd">
          <path :d="a.d" :class="a.classes" :style="{ fill: a.fill }" vector-effect="non-scaling-stroke" @click="select(a.id)">
            <title>{{ a.label }}</title>
          </path>
          <path v-if="a.custody" :d="a.d" :fill="'url(#' + pattern + a.custody + ')'" pointer-events="none" />
        </g>
      </svg>
      <button
        type="button" class="state-text" :title="t('Show on map')"
        :aria-label="t('Show on map') + ' · ' + place(neighbour?.to ?? region)" @click="emit('locate', neighbour?.to ?? region)"
      >
        {{ place(neighbour?.to ?? region) }}
        <svg viewBox="0 0 16 16" aria-hidden="true">
          <path d="M3 13 13 3M5 3h8v8" fill="none" stroke="currentColor" stroke-width="1.7" />
        </svg>
      </button>
    </div>
    <div class="detail">
      <select v-if="districts.size > 1" :value="region" aria-label="Region" @change="chosen = ($event.target as HTMLSelectElement).value">
        <option v-for="d in frontier.districts" :key="d.region" :value="d.region">{{ place(d.region) }}</option>
      </select>
      <b v-else>{{ place(region) }}</b>
      <small v-if="districts.get(region)?.occupier" class="state-negative">{{ 'Occupation' }} · {{ place(districts.get(region)?.occupier) }}</small>
      <small v-else-if="districts.get(region)?.contested" class="state-negative">Contested control</small>
      <template v-if="connections.length">
        <small data-testid="open-crossings">{{ 'Open land connections' }} · {{ openCount }} / {{ connections.length }}</small>
        <div ref="crossingList" class="connections">
          <button
            v-for="c in connections" :key="c.to" type="button" :aria-pressed="neighbour?.to === c.to"
            :disabled="!chart" @click="select(c.to)"
          >
            <span>{{ place(c.to) }}<small>{{ place(c.country) }}</small></span>
            <span :class="c.obstacle ? 'state-negative' : 'state-positive'">
              {{ c.obstacle ? t(crossing[c.obstacle]) : t('Accessible') }}
            </span>
          </button>
        </div>
      </template>
      <small v-else>No land border in this region.</small>
    </div>
    <small v-if="chart?.marks.length" class="district-occupation-key">
      <span v-for="[key, fill] in chart.marks" :key="key">
        <i aria-hidden="true" :style="{ '--angle': 90 + occupation[key].angle + 'deg', '--occupier': fill }" />
        {{ t(occupation[key].label) }}
      </span>
    </small>
  </section>
</template>

<style scoped>
.territorial { display:grid; grid-template-columns:minmax(0, 1.24fr) minmax(0, 1fr); align-items:center;
  gap:var(--state-space); margin-block:var(--state-space); border-block:1px solid var(--line); padding-block:10px }
.cutout { position:relative; border:1px solid var(--line); background:var(--raised); overflow:hidden }
.cutout > svg { display:block; width:100%; height:clamp(148px,21dvh,220px) }
.cutout button svg { display:inline-block; width:1em; height:1em; vertical-align:middle }
path:not([fill]) { fill:color-mix(in srgb,var(--muted) 15%,var(--raised)); stroke:var(--panel); stroke-width:1.25 }
path.linked { fill:color-mix(in srgb,var(--ok) 13%,var(--raised)); stroke:var(--ok) }
path.blocked { fill:color-mix(in srgb,var(--bad) 9%,var(--raised)); stroke:var(--bad); stroke-dasharray:5 3 }
path.administered { fill:color-mix(in srgb,var(--gold) 35%,var(--raised)) }
path.own { fill:color-mix(in srgb,var(--mint) 47%,var(--raised)); stroke:var(--mint) }
path.local, path.selected { stroke:var(--text); stroke-width:1.8 }
path.own.local:not(.occupied) { fill:var(--mint) }
.territorial .district-occupation-key { display:flex; flex-wrap:wrap; gap:4px 16px; grid-column:1/-1 }
.district-occupation-key span { display:inline-flex; align-items:center; gap:6px }
.district-occupation-key i { width:20px; height:12px; border:1px solid var(--line);
  background:repeating-linear-gradient(var(--angle),rgba(0,0,0,.45) 0 1.5px,transparent 1.5px 6px) var(--occupier) }
path.selectable { cursor:pointer }
path.selectable:hover, path.selected { stroke:var(--gold); stroke-width:2.4 }
:root .state-panel .cutout button.state-text { position:absolute; left:0; bottom:0; padding:3px 8px; max-width:76%;
  font-size:.9em; background:var(--panel); border:1px solid var(--line) }
.detail { display:grid; min-width:0; align-content:center; gap:5px }
.detail:only-child { grid-column:1/-1 }
.connections { max-height:clamp(100px,16dvh,166px); overflow:auto }
.connections button { display:flex; justify-content:space-between; align-items:center; gap:10px; width:100%;
  border:none; border-top:1px solid var(--line); background:transparent; text-align:left; font-size:.94em; padding:6px 8px; border-radius:0 }
.connections button span:last-child { text-align:right }
.connections button[aria-pressed=true] { box-shadow:inset 3px 0 var(--gold); background:var(--raised) }
@media (max-width:730px) {
  .territorial { grid-template-columns:1fr; gap:8px }
  .connections { max-height:164px }
}
</style>
