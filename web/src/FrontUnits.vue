<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import type { Map as MapLibreMap } from 'maplibre-gl'
import type { AtlasCountry, AtlasRegion, BattleMarker, DeploymentSource, FrontDeployment } from './api'
import { atRegionEdge, clipFront, frontAxis, onLand, unitZoom, type LngLat, type Shape } from './map-overlays'
import { frontSurface } from './front-surface'
import { counterReading, counterSize, describeUnit, indicators, overlaps, placeCounters, sideTotals, symbolNames,
  type Box, type Flank, type Indicator, type SideTotals, type Spot, type UnitDescription } from './front-layout'
import { numberFormat } from './format'
import { localCountry, localPlace } from './observer/place-names'
import { t } from './observer/locale'
import FrontUnitDetail from './FrontUnitDetail.vue'

const props = defineProps<{
  unitColor: (id: string) => string
  map: MapLibreMap
  land: Shape[]
  terrainFailed: boolean
  day: string
  source: DeploymentSource
  motion: boolean
  replay?: FrontDeployment
  battles: BattleMarker[]
  atlas: ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
}>()
const emit = defineEmits<{
  battle: [id: string, region: string, name: string]
  retryLand: []
  review: [id: string, openedOn: string, date: string]
}>()
const layer = ref<HTMLElement>()
const plane = ref<HTMLElement>()
const detail = ref<HTMLElement>()
const footer = shallowRef<HTMLElement>()
const numbers = numberFormat({ maximumFractionDigits: 0 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const indicator = defineModel<Indicator>('indicator', { required: true })
const shortLabels = { fighting: 'In combat', readiness: 'Readiness', fatigue: 'Fatigue', supply: 'Side supply' }
const reports = shallowRef<FrontDeployment[]>([])
const reportFailed = ref(false)
const animate = ref(false)
const retry = ref(0)
const selection = ref<{ battle: string; unit?: string; along?: number; stack?: string[] }>()
let trigger: HTMLElement | undefined

function viewport(size?: { width: number; height: number }) {
  const view = props.map
  const width = size?.width ?? view.getCanvas().clientWidth
  const height = size?.height ?? view.getCanvas().clientHeight
  const { lng: longitude, lat: latitude } = view.getCenter()
  const { top = 0, bottom = 0, left = 0, right = 0 } = view.getPadding()
  return { width, height, zoom: view.getZoom(), longitude, latitude, bearing: view.getBearing(),
    pitch: view.getPitch(), roll: view.getRoll(), x: (width + left - right) / 2, y: (height + top - bottom) / 2 }
}
const camera = shallowRef(viewport())
function project([x, y]: LngLat, view = camera.value): Spot {
  const p = props.map.project([x + 360 * Math.round((view.longitude - x) / 360), y])
  return { x: p.x, y: p.y }
}
function inside(p: Spot, margin = 0, view = camera.value) {
  const { width, height } = view
  return p.x >= -margin && p.y >= -margin && p.x <= width + margin && p.y <= height + margin
}

const regions = computed(() => props.battles.filter(m => m.battles.some(({ line }) =>
  line?.hasPositions && line.on === props.day)).map(m => m.territory.id).sort().join(','))
watch([regions, () => props.day, () => props.source.branch, () => props.replay, retry, () => !props.replay && props.source],
  async ([ids, date, branch, replay], [prior, before, previous, oldReplay], cleanup) => {
    reportFailed.value = false
    animate.value = false
    if (oldReplay && !replay) selection.value = undefined
    if (!ids || branch !== previous || date !== before) reports.value = []
    if (!ids) return
    const abort = new AbortController()
    cleanup(() => abort.abort())
    try {
      const rows = replay ? [replay] : await props.source.load(date, ids, abort.signal)
      if (abort.signal.aborted) return
      animate.value = ids === prior && branch === previous && !!before && Date.parse(date) - Date.parse(before) === 86400000
      reports.value = rows.filter(row => row.on === date)
      reportFailed.value = !reports.value.length
      if (selection.value && !reports.value.some(row => row.id === selection.value?.battle)) selection.value = undefined
    } catch {
      if (!abort.signal.aborted) reportFailed.value = true
    }
  }, { immediate: true })

// Keep expensive geographic clipping independent of the animation frame.
const locations = computed(() => reports.value.flatMap(report => {
  const marker = props.battles.find(m => m.battles.some(b => b.id === report.id))
  const line = marker?.battles.find(b => b.id === report.id)?.line
  const area = props.land.find(s => s.properties.id === marker?.territory.id)
  if (!marker || !line || !area || line.on !== report.on || line.lanes.length !== report.sectors.length) return []
  const point = frontAxis(marker.territory, line)
  const surface = frontSurface(area, point, line)
  const locate = (p: { depth: number; along: number }, side?: Flank) =>
    surface?.at(p, side === 'left' ? 'A' : side === 'right' ? 'B' : undefined) ?? onLand(area, point, p)
  const units = (['left', 'right'] as const).flatMap(side => report[side].units.map(unit => {
    const { point: location, previous } = unit.position
    const at = locate(location, side)
    // A stationary unit needs no second polygon search. Two different
    // model positions can also project to the same point on the coast.
    const moved = previous && (previous.along !== location.along || previous.depth !== location.depth)
    const before = moved && locate(previous)
    const trail = before && at && (before[0] !== at[0] || before[1] !== at[1]) ? clipFront(area, before, at) : []
    const description = describeUnit(unit, side, report)
    const { code, symbol, echelon, fighting, trapped } = description
    const cut = report[side].cutOffDays > 0 || trapped > 0
    const title = [code, t(symbolNames[symbol]), t(echelon), numbers.format(unit.present), cut ? t('Cut off') : '',
      fighting ? t('In direct combat') + ' ' + numbers.format(fighting) : t('No direct fighting')].filter(Boolean).join(' · ')
    return { ...description, at, trail, cut, title }
  }))
  const totals = (side: Flank) => ({
    ...sideTotals(units, side, id => localCountry(id ? props.atlas.get(id)?.country.name ?? id : t(report[side].name))),
    color: groupColor(units.filter(u => u.side === side), side),
  })
  const sides = { left: totals('left'), right: totals('right') }
  const edge = atRegionEdge(line.lanes)
  const sectors = line.lanes.flatMap((depth, index) => {
    const at = locate({ along: (index + .5) / line.lanes.length, depth })
    if (!at) return []
    const lane = report.sectors[index]!
    const hours = lane.hours ?? 0
    const label = [t('Front sector') + ' ' + (index + 1), hours ? hours + ' h' : t('No direct fighting'),
      sides.left.label + ' ' + numbers.format(lane.engagedA ?? 0), sides.right.label + ' ' + numbers.format(lane.engagedB ?? 0)]
    if (edge) label.push(t('Sectors at the region’s edge'))
    return [{ at, index, hours, label: label.join(' · ') }]
  })
  const normal = (depth: number) => edge && surface?.at({ depth, along: .5 }) || point(depth, .5)
  return [{ marker, report, sectors, units, normal, sides, edge }]
}))

const exclusions = shallowRef<Box[]>([])
const controls = shallowRef<Box[]>([])
const panel = shallowRef<Box>()
function relativeBox(r: DOMRect, origin: DOMRect): Box {
  return { x: r.x + r.width / 2 - origin.x, y: r.y + r.height / 2 - origin.y, width: r.width, height: r.height }
}
function sameBoxes(a: Box[], b: Box[]) {
  return a.length === b.length && a.every(({ x, y, width, height }, i) => {
    const other = b[i]!
    return x === other.x && y === other.y && width === other.width && height === other.height
  })
}
let measurement = 0
function scheduleMeasure() {
  if (!measurement && locations.value.length) measurement = requestAnimationFrame(measure)
}
function measure() {
  measurement = 0
  if (!locations.value.length) return
  const canvas = props.map.getContainer()
  const origin = canvas.getBoundingClientRect()
  function boxes(nodes: NodeListOf<Element> | undefined) {
    return [...(nodes ?? [])].map(button => relativeBox(button.getBoundingClientRect(), origin)).filter(b => b.width && b.height)
  }
  const markers = boxes(canvas.querySelectorAll('.battle-marker,.impact-marker,.military-marker,.journey-marker,.civic-marker'))
  const fixed = boxes(canvas.closest('.shell')?.querySelectorAll(
    '.map-toolbar,.front-history,.top-controls,.timeline,.map-tools,.map-footer,.rail,.maplibregl-ctrl-group,.inspector'))
  if (!sameBoxes(markers, exclusions.value)) exclusions.value = markers
  if (!sameBoxes(fixed, controls.value)) controls.value = fixed
  if (panel.value && detail.value) {
    const cover = relativeBox(detail.value.getBoundingClientRect(), origin)
    if (!sameBoxes([cover], [panel.value])) panel.value = cover
  }
}
type Projected = UnitDescription & Spot & {
  battle: string; normal: Spot; trail: { a: Spot; b: Spot; head: boolean }[]; cut: boolean; title: string
}
type SectorBadge = Box & { index: number; hours: number; battle: string; label: string }
const layout = computed(() => {
  const { width, height } = camera.value
  const items: Projected[] = []
  const badges: SectorBadge[] = []
  const keys: { report: FrontDeployment; sides: Record<Flank, SideTotals & { color: string }>; edge: boolean }[] = []
  const blocked: Box[] = [...controls.value, ...exclusions.value]
  if (panel.value) blocked.push(panel.value)
  // The actual selected point can be very close to a sector number, even
  // when its counter is readable. Keep space for the point inside stacks.
  const spot = selected.value?.at && project(selected.value.at)
  const pin = spot && inside(spot) ? { ...spot, width: 16, height: 16 } : undefined
  const leaders: { at: Spot; badge: SectorBadge }[] = []
  for (const { marker, normal: axis, report, units, sectors, sides, edge } of locations.value) {
    const battle = report.id
    const centre = project([marker.territory.longitude, marker.territory.latitude])
    let seen = inside(centre)
    blocked.push({ ...centre, width: 42, height: 44 })
    const from = project(axis(.4)), to = project(axis(.6))
    const normal = { x: to.x - from.x, y: to.y - from.y }
    const opposite = { x: -normal.x, y: -normal.y }
    const focus = selection.value?.battle === battle ? sector.value : undefined
    // At low density every number fits. When two are too close, keep the
    // inspected one and fill in the remaining labels around it.
    const lanes = focus == null ? sectors : [...sectors].sort((a, b) => Number(b.index === focus) - Number(a.index === focus))
    for (const lane of lanes) {
      const spot = project(lane.at)
      if (!inside(spot)) continue
      seen = true
      const box: SectorBadge = { ...spot, width: 24, height: 24, index: lane.index, hours: lane.hours, label: lane.label, battle }
      // The pin and the sector number are circular. Make room for both
      // outlines, moving only the label and keeping its true anchor.
      if (pin) {
        const dx = spot.x - pin.x, dy = spot.y - pin.y
        const distance = Math.hypot(dx, dy)
        if (distance < 26) {
          box.x = pin.x + (distance ? 26 * dx / distance : 26)
          box.y = pin.y + (distance ? 26 * dy / distance : 0)
          if (!inside(box, -12)) continue
        }
      }
      if (blocked.some(b => overlaps(b, box, 2))) continue
      if (box.x !== spot.x || box.y !== spot.y) leaders.push({ at: spot, badge: box })
      badges.push(box)
      blocked.push(box)
    }
    for (const item of units) {
      if (!item.at) continue
      const spot = project(item.at)
      if (!inside(spot, 1)) continue
      seen = true
      const trail = item.trail.map(([start, end]) => {
        const a = project(start), b = project(end)
        return { a, b, head: (b.x - spot.x) ** 2 + (b.y - spot.y) ** 2 < .25 }
      }).filter(({ a, b }) => (a.x - b.x) ** 2 + (a.y - b.y) ** 2 >= 225)
      const row = { ...item, ...spot, battle, normal: item.side === 'left' ? opposite : normal, trail }
      if (panel.value && item.id === selection.value?.unit) items.unshift(row)
      else items.push(row)
    }
    if (seen) keys.push({ report, sides, edge })
  }
  if (pin) blocked.push(pin)
  const counters = placeCounters(items, width, height, blocked).map(box => {
    const first = box.members[0]!
    const total = box.members.reduce((n, m) => n + m.unit.present, 0)
    const reading = counterReading(box.members, indicator.value)
    const title = box.members.map(m => m.title)
      .concat(t(indicators[indicator.value]) + ' ' + (reading == null ? '—' : percent(reading))).join('\n')
    const country = box.members.every(m => m.unit.country === first.unit.country) ? first.unit.country : null
    const label = box.members.length === 1 ? first.code : (country ?? 'Σ') + ' ×' + box.members.length
    // A group can disperse as the legend folds. Reusing its button for
    // the first member would transfer a pending click to another selection.
    const key = JSON.stringify([first.battle, ...box.members.map(m => m.id)])
    return { ...box, key, first, title, label, total, reading, country, color: groupColor(box.members, first.side) }
  })
  const trailColors = [...new Set(items.filter(m => m.trail.length).map(unitTint))]
  return { counters, badges, leaders, keys, pin, trailColors }
})

const current = computed(() => locations.value.find(r => r.report.id === selection.value?.battle))
const selected = computed(() => current.value?.units.find(u => u.id === selection.value?.unit))
const stack = computed(() => current.value?.units.filter(u => selection.value?.stack?.includes(u.id)))
// A widened front can have twice as many sectors on the next day. Track
// the same stretch of terrain when the player steps across that change.
const sector = computed(() => {
  const along = selection.value?.along
  const length = current.value?.report.sectors.length
  return along === undefined || !length ? undefined : Math.floor(along * length)
})
function selectSector(battle: string, index: number) {
  const count = reports.value.find(r => r.id === battle)?.sectors.length
  if (count) selection.value = { battle, along: (index + .5) / count }
}
function occupied(index: number, position = selected.value?.unit.position) {
  return !!position?.strength[index - position.first]
}
function relevant(member: Projected) {
  return sector.value !== undefined && member.battle === selection.value?.battle && occupied(sector.value, member.unit.position)
}
const onRight = ref(false)
const onTop = ref(false)
const clearance = ref('100%')
function placeDetail(anchor: HTMLElement) {
  const r = anchor.getBoundingClientRect()
  const map = props.map.getCanvas().getBoundingClientRect()
  onRight.value = r.x + r.width / 2 < map.left + map.width / 2
  onTop.value = r.y + r.height / 2 > map.top + map.height * .57
  clearance.value = (onTop.value ? r.top - map.top : map.bottom - r.bottom) - 10 + 'px'
}
function open(event: Event, battle: string, target?: { unit?: string; stack?: string[]; sector?: number }) {
  trigger = event.currentTarget as HTMLElement
  panel.value = undefined
  placeDetail(trigger)
  if (target?.sector === undefined) selection.value = { battle, unit: target?.unit, stack: target?.stack }
  else selectSector(battle, target.sector)
}
// Only an explicit choice inside the inspector can move the camera. Playback
// and manual pans must never keep pulling the player back to a selected unit.
async function pick(target: string | number) {
  const battle = current.value?.report.id
  if (!battle) return
  if (typeof target === 'number') selectSector(battle, target)
  else selection.value = { battle, unit: target, stack: selection.value?.stack?.includes(target) ? selection.value.stack : undefined }
  const choice = selection.value
  await nextTick()
  if (!detail.value || selection.value !== choice) return
  const at = typeof target === 'string' ? selected.value?.at : current.value?.sectors.find(s => s.index === target)?.at
  if (!at) return
  const badge = typeof target === 'string' ? layout.value.counters.find(c => c.members.some(m => m.id === target)) :
    layout.value.badges.find(b => b.battle === battle && b.index === target)
  const { width } = camera.value
  const origin = props.map.getCanvas().getBoundingClientRect()
  const r = detail.value.getBoundingClientRect()
  const cover = relativeBox(r, origin)
  const pin = { ...project(at), width: 16, height: 16 }
  if (panel.value) panel.value = cover
  if (badge && inside(pin) && !overlaps(pin, cover) && !overlaps(badge, cover) && !controls.value.some(b => overlaps(pin, b))) return
  panel.value = cover
  const narrow = r.width > width * .7
  const left = !narrow && !onRight.value ? r.right - origin.x : 0
  const right = !narrow && onRight.value ? r.left - origin.x : width
  const toolbar = layer.value?.closest('.shell')?.querySelector(props.replay ? '.front-history' : '.map-toolbar')
  const top = narrow && onTop.value ? r.bottom - origin.y : (toolbar?.getBoundingClientRect().bottom ?? origin.y) - origin.y
  const bottom = narrow && !onTop.value ? r.top - origin.y : (footer.value?.getBoundingClientRect().top ?? origin.bottom) - origin.y
  props.map.panBy([pin.x - (left + right) / 2, pin.y - (top + bottom) / 2], { duration: props.motion ? 250 : 0 })
}
watch(selection, async target => {
  if (!target?.unit && target?.along == null) panel.value = undefined
  if (!target) return
  await nextTick()
  detail.value?.scrollTo(0, 0)
  detail.value?.focus({ preventScroll: true })
})
async function close() {
  selection.value = undefined
  await nextTick()
  if (selection.value) return
  const back = trigger?.isConnected ? trigger : footer.value?.querySelector<HTMLElement>('.front-key .unit-list')
  back?.focus({ preventScroll: true })
}
function inspect() {
  if (!current.value) return
  const { marker, report } = current.value
  selection.value = undefined
  emit('battle', report.id, marker.territory.id, marker.territory.name)
}
function outside(event: Event) {
  if (event.target instanceof Element && event.target.closest('.front-history,.clock-actions,.front-key .strip-key')) return
  if (event.target instanceof Node && !layer.value?.contains(event.target)) selection.value = undefined
}
// A flat Mercator pan translates every point by the same CSS offset.
// Reuse the whole plane for short moves, keeping the legend and inspector
// fixed. Reproject at edges, on rotation/zoom and when the gesture ends.
function updateCamera(final: boolean) {
  const old = camera.value
  const view = viewport(final ? undefined : old)
  const sameScale = old.width === view.width && old.height === view.height && old.zoom === view.zoom &&
    old.bearing === view.bearing && old.pitch === view.pitch && old.roll === view.roll && old.x === view.x && old.y === view.y
  const same = sameScale && old.longitude === view.longitude && old.latitude === view.latitude
  const surface = plane.value
  if (!same && !final && surface && sameScale && !view.pitch && props.map.isMoving()) {
    const p = project([old.longitude, old.latitude], view)
    const dx = p.x - old.x, dy = p.y - old.y
    if (Math.abs(dx) < counterSize.width / 2 && Math.abs(dy) < counterSize.height / 2) {
      surface.style.transform = 'translate3d(' + dx + 'px,' + dy + 'px,0)'
      return
    }
  }
  if (surface?.style.transform) surface.style.transform = ''
  if (!same) camera.value = view
}
function move() { if (locations.value.length) updateCamera(false) }
function start() {
  if (exclusions.value.length) exclusions.value = []
  animate.value = false
}
function end() { updateCamera(true); scheduleMeasure() }
watch([locations, controls, exclusions, indicator, panel], () => {
  if (plane.value?.style.transform) updateCamera(true)
})
watch(() => !!locations.value.length, ready => { if (ready) scheduleMeasure() }, { flush: 'post' })
watch([() => camera.value.width, () => camera.value.height], () => {
  if (selection.value && trigger?.isConnected) placeDetail(trigger)
}, { flush: 'post' })
let resize: ResizeObserver | undefined
watch(detail, (next, old) => {
  if (old) resize?.unobserve(old)
  if (next) resize?.observe(next)
})
watch(() => props.source.branch, () => { selection.value = undefined })
watch(regions, ids => { if (!ids) selection.value = undefined })
onMounted(() => {
  footer.value = props.map.getContainer().parentElement?.querySelector<HTMLElement>('.map-footer') ?? undefined
  if (footer.value) {
    // ResizeObserver already runs after layout, before paint. Waiting one
    // extra frame lets a badge change under the pointer when a
    // player folds the map key and immediately selects a grouped unit.
    resize = new ResizeObserver(() => {
      if (measurement) cancelAnimationFrame(measurement)
      measure()
    })
    resize.observe(footer.value)
  }
  scheduleMeasure()
  props.map.on('move', move)
  props.map.on('movestart', start)
  props.map.on('moveend', end)
  props.map.on('idle', scheduleMeasure)
  props.map.on('resize', end)
  document.addEventListener('pointerdown', outside)
})
onBeforeUnmount(() => {
  cancelAnimationFrame(measurement)
  resize?.disconnect()
  props.map.off('move', move)
  props.map.off('movestart', start)
  props.map.off('moveend', end)
  props.map.off('idle', scheduleMeasure)
  props.map.off('resize', end)
  document.removeEventListener('pointerdown', outside)
})

const translate = (p: Spot) => 'translate(' + p.x + 'px,' + p.y + 'px) translate(-50%,-50%)'
function tint(side: Flank) { return side === 'left' ? '#185879' : '#a13f21' }
function unitTint(row: UnitDescription) {
  return row.unit.country ? props.unitColor(row.unit.country) : tint(row.side)
}
function groupColor(rows: UnitDescription[], side: Flank) {
  const colors = [...new Set(rows.map(unitTint))]
  if (colors.length < 2) return colors[0] ?? tint(side)
  const bands = colors.map((color, i) => color + ' ' + i * 100 / colors.length + '% ' + (i + 1) * 100 / colors.length + '%')
  return 'linear-gradient(90deg, ' + bands.join(', ') + ')'
}
function stripColor(value: number) {
  if (indicator.value === 'fighting') return 'var(--side)'
  const health = indicator.value === 'fatigue' ? 1 - value : value
  return health < .35 ? '#ae2917' : health < .7 ? '#a45a10' : '#15664e'
}
function travel(m: Projected) {
  const path = m.trail[0]
  if (!props.motion || !animate.value || !path?.head || m.trail.length !== 1) return
  const x = path.a.x - m.x, y = path.a.y - m.y
  if (Math.hypot(x, y) <= 200) return { '--dx': x + 'px', '--dy': y + 'px', '--duration': '420ms' }
}
</script>

<template>
  <div v-if="camera.zoom >= unitZoom" ref="layer" class="front-units" @keydown.esc.stop="close">
    <div v-if="locations.length" ref="plane" class="unit-plane">
      <svg v-if="layout.counters.length || layout.pin" class="unit-guides" width="100%" height="100%" aria-hidden="true">
        <defs>
          <marker
            v-for="(color, index) in layout.trailColors" :id="'moved-' + index" :key="color"
            markerWidth="7" markerHeight="7" refX="12" refY="3.5" orient="auto" markerUnits="userSpaceOnUse"
          >
            <path :fill="color" d="M0 0L7 3.5 0 7 2 3.5Z" />
          </marker>
        </defs>
        <g v-for="box in layout.counters" :key="box.key">
          <g v-for="m in box.members" :key="m.id" :stroke="unitTint(m)">
            <line
              v-for="({ a, b, head }, index) in m.trail" :key="index" class="unit-move"
              :x1="a.x" :y1="a.y" :x2="b.x" :y2="b.y" :marker-end="head ? 'url(#moved-' + layout.trailColors.indexOf(unitTint(m)) + ')' : undefined"
            />
            <line :x1="box.x" :y1="box.y" :x2="m.x" :y2="m.y" :stroke-width="m.id === selected?.id ? 2.6 : 1.4" />
            <circle
              :key="day" :cx="m.x" :cy="m.y" :r="m.id === selected?.id ? 5 : 3.5" class="unit-point" :style="travel(m)"
              stroke="#fff9e9" stroke-width="1.5" :fill="unitTint(m)"
            />
          </g>
        </g>
        <line
          v-for="{ at, badge } in layout.leaders" :key="badge.battle + '/' + badge.index" stroke="#394644" stroke-width="1.5"
          :x1="at.x" :y1="at.y" :x2="badge.x" :y2="badge.y"
        />
        <g v-if="layout.pin && selected" class="unit-pin" :transform="'translate(' + layout.pin.x + ' ' + layout.pin.y + ')'">
          <circle r="7" stroke="#142932" fill="#fff9e9" stroke-width="1.5" />
          <circle r="4.5" :fill="unitTint(selected)" />
        </g>
      </svg>
      <button
        v-for="s in layout.badges" :key="s.battle + '/' + s.index"
        type="button" class="sector-spot"
        :class="{ quiet: !s.hours, hot: s.hours >= 10, linked: selection?.battle === s.battle && occupied(s.index) }"
        :aria-pressed="selection?.battle === s.battle && sector === s.index"
        :style="{ transform: translate(s), '--side': selected && unitTint(selected) }"
        :title="s.label" :aria-label="s.label"
        @click="open($event, s.battle, { sector: s.index })"
      >{{ s.index + 1 }}</button>
      <button
        v-for="box in layout.counters" :key="box.key"
        type="button" class="unit-counter" :data-side="box.first.side" :data-country="box.country"
        :class="{ reserve: !box.first.forward, second: box.first.echelon === 'Second line', cut: box.members.some(m => m.cut), linked: box.members.some(relevant) }"
        :aria-pressed="box.members.some(m => m.id === selected?.id || !selected && selection?.stack?.includes(m.id))"
        :title="box.title" :aria-label="box.title"
        :style="{ transform: translate(box), '--side': box.country ? unitTint(box.first) : tint(box.first.side), width: counterSize.width + 'px', height: counterSize.height + 'px' }"
        @click="open($event, box.first.battle, box.members.length === 1 ? { unit: box.first.id } : { stack: box.members.map(m => m.id) })"
      >
        <span class="unit-code" :style="{ background: box.color }">
          <svg viewBox="0 0 24 16" aria-hidden="true">
            <rect x="1" y="1" width="22" height="14" :stroke-dasharray="box.first.forward ? undefined : '3 2'" />
            <path v-if="box.members.length > 1" d="M4 5H20M4 8H20M4 11H20" />
            <template v-else>
              <path v-if="box.first.symbol === 'infantry' || box.first.symbol === 'mechanized'" d="M1 1L23 15M1 15L23 1" />
              <ellipse v-if="box.first.symbol === 'armour' || box.first.symbol === 'mechanized'" cx="12" cy="8" rx="8" ry="4.3" />
              <circle v-if="box.first.symbol === 'artillery'" cx="12" cy="8" r="3" fill="currentColor" />
              <path v-if="box.first.symbol === 'aggregate'" d="M6 8H18" stroke-dasharray="2 2" stroke-width="3" />
            </template>
          </svg>
          <span>{{ box.label }}</span>
        </span>
        <strong>{{ numbers.format(box.total) }}</strong>
        <span class="unit-strip" :class="{ unknown: box.reading == null }">
          <i v-if="box.reading != null" :style="{ width: 100 * box.reading + '%', background: stripColor(box.reading) }" />
        </span>
      </button>
    </div>
    <Teleport v-if="footer && layout.keys.length" :to="footer">
      <div class="legend front-key">
        <div v-for="{ report: r, sides } of layout.keys" :key="r.id" class="key-buttons">
          <button
            type="button" class="unit-list"
            :title="sides.left.label + ' / ' + sides.right.label"
            :aria-label="t('Front deployment') + ' · ' + sides.left.label + ' / ' + sides.right.label"
            @click="open($event, r.id)"
          >
            <span v-for="s of (['left', 'right'] as const)" :key="s" :style="{ '--side': sides[s].color }">
              {{ camera.width <= 720 && sides[s].label.length > 10 ? sides[s].compact : sides[s].label }}
            </span>
            <span aria-hidden="true">›</span>
          </button>
          <button
            v-if="!replay && r.openedOn < r.on" class="review-front" type="button"
            :aria-label="t('Show front history')" @click="emit('review', r.id, r.openedOn, r.on)"
          >{{ t('Front history') }}</button>
        </div>
        <span class="clash">{{ t('Fighting') }}</span><span class="still">{{ t('Quiet sector') }}</span>
        <span v-if="layout.keys.length === 1 && layout.keys[0]?.edge">{{ t('Sectors at the region’s edge') }}</span>
        <label class="strip-key" :title="t(indicators[indicator])">
          <select v-model="indicator" :aria-label="t('Indicator on unit counters')">
            <option v-for="(label, value) in shortLabels" :key="value" :value="value">{{ t(label) }}</option>
          </select>
        </label>
        <span v-if="layout.trailColors.length">↝ {{ t('Movement since yesterday') }}</span>
      </div>
    </Teleport>
    <aside
      v-if="current" ref="detail" class="front-popover" :class="{ right: onRight, top: onTop }"
      tabindex="-1" :aria-label="t('Front deployment')" :style="{ '--clearance': clearance }"
    >
      <header>
        <button
          v-if="selected || stack?.length || sector !== undefined" type="button"
          :aria-label="t(selected && stack?.length ? 'Grouped units' : 'Front deployment')"
          @click="selection = { battle: current.report.id, stack: selected ? selection?.stack : undefined }"
        >←</button>
        <span>{{ localPlace(current.marker.territory.name) }} · {{ t(current.report.on) }}</span>
        <button v-if="!replay" type="button" class="full-report" :aria-label="t('Battle report')" @click="inspect">{{ t('Report') }} →</button>
        <button type="button" :aria-label="t('Close')" @click="close">×</button>
      </header>
      <FrontUnitDetail
        :unit-tint="unitTint"
        :report="current.report" :units="current.units" :sides="current.sides" :selected="selected" :sector="sector" :stack="stack" :atlas="atlas"
        @unit="pick" @sector="pick"
      />
    </aside>
    <button v-if="(terrainFailed || reportFailed) && regions" type="button" class="retry-front" @click="retry++; emit('retryLand')">{{ t('Reload unit positions') }}</button>
  </div>
</template>

<style scoped>
.front-units { position: absolute; inset: 0; z-index: 1; pointer-events: none; overflow: hidden; font-variant-numeric: tabular-nums; }
.front-units button, .front-popover { pointer-events: auto; }
.unit-plane, .unit-guides { position: absolute; inset: 0; }
.unit-guides { overflow: visible; filter: drop-shadow(0 1px 0 #fff8dfbb); }
.map-canvas.moving + .front-units .unit-plane { will-change: transform; }
.unit-move { stroke-width: 2.2; stroke-dasharray: 4 2; }
@media (prefers-reduced-motion: no-preference) {
  .unit-point { animation: advance var(--duration, 0s) ease-out; }
  @keyframes advance { from { transform: translate(var(--dx, 0), var(--dy, 0)); } to { transform: translate(0,0); } }
}
.front-units .unit-counter, .front-units .sector-spot { position: absolute; inset: 0 auto auto 0; padding: 0; min-height: 0;
  display: grid; align-items: center; user-select: none; cursor: pointer; touch-action: manipulation;
  box-shadow: 0 1px 3px #132f3940, 0 0 0 1px #fff9ebbc; }
html[data-theme] .front-units button.unit-counter { border: 2px solid var(--side); color: #172f36; background: #fffcf0;
  font: 700 12px/1 'Segoe UI', sans-serif; grid-template-rows: 18px 17px 3px; border-radius: 2px; }
.unit-code { display: flex; align-items: center; justify-content: center; gap: 5px; background: var(--side);
  height: 100%; color: #fff; font-size: 11px; letter-spacing: .02em; }
.unit-code svg { width: 19px; height: 13px; fill: none; stroke: currentColor; stroke-width: 1.4; }
.unit-code span { text-overflow: ellipsis; overflow: hidden; white-space: nowrap; }
.unit-strip { width: 100%; height: 3px; background: #c5c6b8; }
.unit-strip i { display: block; height: 100%; }
.unit-strip.unknown { background: repeating-linear-gradient(90deg, #77796f 0 3px, transparent 3px 6px); }
.unit-counter.second .unit-code { border-bottom: 2px dashed #fff8df; }
.unit-counter.reserve strong { color: #545950; font-weight: 500; }
.unit-counter.cut::after { content: '!'; font-size: 12px; color: #281500; background: #ffcb62; border: 1px solid #63350b;
  position: absolute; right: -7px; top: -8px; width: 15px; line-height: 15px; border-radius: 50%; }
html[data-theme] .front-units button.sector-spot { border-radius: 50%; font: bold 11px/1 'Segoe UI', sans-serif; width: 23px; height: 23px;
  border: 2px solid #fff9ea; color: white; background: #9c4d15; }
html[data-theme] .front-units button.sector-spot.hot { background: #9c2a15; }
html[data-theme] .front-units button.sector-spot.quiet { color: #363b37; border: 1px solid #555c59; background: #fbf8eb; }
.front-units :is(.sector-spot, .unit-counter):is(:hover, :focus-visible, [aria-pressed=true]) {
  outline: 2px solid #102f36; outline-offset: 3px; box-shadow: 0 0 0 4px #fffbee; z-index: 2; }
.front-units .linked { outline: 2px solid var(--side); outline-offset: 2px; box-shadow: 0 0 0 2px #fff9e9; }
.front-popover { position: absolute; z-index: 3; left: 66px; top: calc(var(--toolbar-top, 10px) + 52px);
  width: min(324px, calc(100% - 80px)); max-height: calc(100% - var(--toolbar-top, 10px) - var(--lower-height, 52px) - 68px); overflow: auto;
  font-size: 13px; line-height: 1.4; background: var(--panel); color: var(--text); border: 1px solid var(--line);
  padding: 0 14px 12px; box-shadow: 0 3px 14px #18242e3b; outline: none; overscroll-behavior: contain; }
.front-popover.right { left: auto; right: 58px; }
.shell.inspector-open:not(.inspector-modal,.immersive) .front-popover.right { right: calc(var(--inspector-width) + 60px); }
.front-popover header { display: flex; align-items: center; justify-content: space-between; gap: 6px; color: var(--muted);
  border-bottom: 1px solid var(--line); font-size: 12px; position: sticky; top: 0; background: var(--panel); }
.front-popover header span { margin-right: auto; }
html[data-theme] .front-popover header button { font-size: 20px; line-height: 1; padding: 6px 9px; background: transparent; border: 0; color: var(--text); }
html[data-theme] .front-popover header button:hover { background: var(--hover); }
html[data-theme] .front-popover header button.full-report { font-size: 12px; color: var(--mint); white-space: nowrap; padding-inline: 4px; }
.retry-front { position: absolute; top: calc(var(--toolbar-top) + 50px); left: 50%; transform: translateX(-50%); }
.shell .front-key { align-items: center; padding: 0 8px; gap: 4px 12px; font-variant-numeric: tabular-nums; }
.key-buttons { min-width: 0; max-width: 100%; display: flex; gap: 6px; align-items: center; }
html[data-theme] .front-key button.review-front { font-size: 12px; color: var(--mint); white-space: nowrap; border: 0;
  padding: 6px 2px; min-height: 28px; pointer-events: auto; background: none; }
html[data-theme] .front-key button.review-front:hover { text-decoration: underline; }
html[data-theme] .front-key button.unit-list { pointer-events: auto; border: 0; background: none; color: var(--text);
  display: flex; align-items: center; font-size: 12px; font-weight: 600; min-width: 0; padding: 6px 2px; min-height: 28px; gap: 10px; }
html[data-theme] .front-key button.unit-list:hover { text-decoration: underline; }
.front-key span { overflow: hidden; white-space: nowrap; text-overflow: ellipsis; }
.unit-list span:last-child { flex: none; }
.front-key span::before { display: inline-block; vertical-align: middle; margin-right: 4px; }
.unit-list span:not(:last-child)::before { content: ''; width: 13px; height: 10px; background: var(--side); box-shadow: 0 0 0 1px #fff9eb55; }
.clash::before, .still::before { content: ''; width: 11px; height: 11px; border-radius: 50%; }
.clash::before { background: #9c3717; border: 1px solid #fff9ea; }
.still::before { background: #fbf8eb; border: 1px solid #555c59; }
.strip-key { display: flex; align-items: center; gap: 5px; pointer-events: auto; min-width: 0; }
.strip-key::before { content: ''; width: 22px; height: 4px; background: linear-gradient(to right,#185879 62%,#c5c6b8 62%); }
.front-key .strip-key select { field-sizing: content; min-height: 26px; padding: 2px 4px; font-size: 12px; }
@media (max-width: 960px), (max-height: 680px) {
  .front-popover { left: 10px; }
  .shell .front-key { padding-block: 0 6px; gap: 2px 8px; }
  .front-key .key-buttons { flex-basis: 100%; justify-content: space-between; }
}
@media (max-width: 720px) and (min-height: 521px), (max-width: 520px) {
  /* The bottom sheet covers the legend. Keep its controls out of the
     tab order until they are visible again. */
  :global(.shell:has(.front-popover:not(.top)) .map-footer) { visibility: hidden; }
  .front-popover, .front-popover.right {
    --above: calc(var(--toolbar-top) + 50px);
    --below: calc(var(--lower-height, 52px) + 10px);
    --edge: var(--below);
    inset: auto 8px var(--below); width: auto;
    max-height: min(48%, max(130px, calc(100% - var(--above) - var(--below) - 154px)), max(130px, calc(var(--clearance) - var(--edge))));
  }
  .front-popover.top { --edge: var(--above); top: var(--above); bottom: auto; }
  .front-popover header button { min-width: 40px; min-height: 40px; }
  .shell .front-key { font-size: 11px; }
  .strip-key::before { width: 15px; }
  .front-key .strip-key select { font-size: 11px; }
  .front-units .sector-spot::after { content: ''; position: absolute; inset: -4px; }
}
@media (min-width: 521px) and (max-width: 720px) and (max-height: 520px) {
  .front-popover { width: min(300px, 48%); }
}
@media (max-width: 720px) {
  /* Keep the front selector, but free the rows of explanatory text while
     inspecting a unit. Short phones still need space for both counters. */
  :global(.shell:has(.front-popover.top) .map-footer > :not(.front-key)),
  .shell:has(.front-popover.top) .front-key > :not(.key-buttons) { display: none; }
}
@media (max-width: 650px) {
  .shell:has(.front-history) .front-popover { --above: calc(var(--toolbar-top) + 80px); }
}
@media (max-width: 380px) {
  html[data-theme] .front-key button.unit-list { gap: 5px; font-size: 11px; }
  .unit-list span:not(:last-child)::before { width: 9px; margin-right: 3px; }
}
</style>
