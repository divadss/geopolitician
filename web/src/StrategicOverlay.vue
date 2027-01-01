<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import type { Map as MapLibreMap } from 'maplibre-gl'
import type { AtlasCountry, AtlasRegion, DepotReport, StrategicSituation } from './api'
import { t } from './observer/locale'
import { compact, displayCountry, prefs, motionLimited } from './observer/preferences'
import { localRegion } from './observer/place-names'
import { numberFormat } from './format'
import { alertLabel, ammunitionTotal, ammunitionTypes, credibilityScore, delivery, lossBreakdown, outcome, scope, severity, tons } from './strategic'
import { hasAmmunitionReports, hasReports, locateReport, positionBadges, situationPoints, storageZoom, warheadReport,
  type LabelCollision, type SituationBadge, type SituationPoint, type StrategicLocation } from './strategic-map'
import { depotFields, depotRoles, depotStage, depotStatus, leadingTransfers, transferRoutes, transferZoom } from './logistics'
import DepotIcon from './DepotIcon.vue'
import DepotDetail from './DepotDetail.vue'
import DepotTransfers from './DepotTransfers.vue'
import LogisticsIndex from './LogisticsIndex.vue'
import type { Box } from './front-layout'

const props = defineProps<{
  map: MapLibreMap
  atlas: ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
  situation: StrategicSituation
  footer?: HTMLElement | null
  nuclear: boolean
  ammunition: boolean
  logistics: boolean
  motion: boolean
  coversName: LabelCollision
}>()
const emit = defineEmits<{
  close: []
  military: [id: string, name: string]
  diplomacy: [id: string, name: string]
}>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const count = numberFormat({ maximumFractionDigits: 0 }).format
const points = computed(() => situationPoints(props.situation, props.atlas, props.nuclear, props.ammunition, props.logistics))
// Keep the report index short. The individual stocks are accessible under
// their owner even when high-zoom markers have to yield to other labels.
const overview = computed(() => points.value.filter(hasReports))
const locations = computed(() => new Set(points.value.filter(p => p.warehouses.length || p.links.length).map(p => p.key)))
const transfers = computed(() => props.logistics ? props.situation.logistics?.transfers ?? [] : [])
const shipment = ref<string>()
const visibleTransfers = computed(() => leadingTransfers(transfers.value, shipment.value))
const focusedTransfers = computed(() => shipment.value ? visibleTransfers.value.filter(t => t.id === shipment.value) : [])
const routes = shallowRef<ReturnType<typeof transferRoutes>>([])
const showReports = computed(() => props.nuclear || props.ammunition && hasAmmunitionReports(props.situation))
const directory = ref(false)
const logisticsView = computed(() => !!locations.value.size && (directory.value || !showReports.value))
const panelTitle = computed(() => t(logisticsView.value ? 'Military logistics' : 'Strategic reports'))
const badges = shallowRef<SituationBadge[]>([])
const storageVisible = ref(false)
const selection = ref<string>()
const detail = ref<HTMLElement>()
const indexButton = ref<HTMLButtonElement>()
const list = ref(false)
const selected = computed(() => points.value.find(p => p.key === selection.value))
const selectedTrips = computed(() => {
  const trips = selected.value?.links ?? []
  const first = trips.find(t => t.id === shipment.value)
  return first && first !== trips[0] ? [first, ...trips.filter(t => t !== first)] : trips
})
const regionalStocks = computed(() => {
  const owner = selected.value?.status?.countryId
  if (!owner) return []
  return points.value.flatMap(entry => entry.stores.filter(s => s.countryId === owner)
    .map(store => ({ entry, store, region: name(entry) })))
    .sort((a, b) => a.region.localeCompare(b.region, prefs.language))
})
const open = computed(() => !!selected.value || list.value)
const opposite = ref(false)
const link = ref('')
const selectedEvent = ref<string>()
const selectedReports = computed(() => {
  const entries = selected.value?.reports ?? []
  const match = selectedEvent.value && entries.find(r => r.eventId === selectedEvent.value)
  return match && match !== entries[0] ? [match, ...entries.filter(r => r !== match)] : entries
})
const report = computed(() => selectedReports.value[0])
const selectedDepots = computed(() => {
  // Combine the two inventories only for the same change of control or
  // evacuation. The destination can differ even on the same day.
  const grouped = new Map<string, { event: DepotReport; warheads?: DepotReport; rounds?: DepotReport }>()
  const entry = selected.value
  if (!entry) return []
  const history = entry.warehouses.length || entry.links.length ? (props.situation.depotReports ?? [])
    .filter(r => r.regionId === entry.key || r.destination === entry.key)
    .sort((a, b) => b.on.localeCompare(a.on)) : entry.depots
  for (const event of history) {
    const key = !event.stage || event.stage === 'Evacuation' || event.stage === 'Overrun'
      ? JSON.stringify([event.on, event.regionId, event.owner, event.enemy, event.destination]) : event.eventId
    if (!grouped.has(key)) grouped.set(key, { event })
    grouped.get(key)![warheadReport(event) ? 'warheads' : 'rounds'] = event
  }
  const items = [...grouped.values()]
  const selectedId = selectedEvent.value
  if (selectedId) items.sort((a, b) => Number(b.rounds?.eventId === selectedId) - Number(a.rounds?.eventId === selectedId))
  return items.map(item => ({
    ...item, incoming: item.event.destination === entry.key,
    target: item.event.destination && item.event.destination !== item.event.regionId ? points.value.find(p => p.key ===
      (item.event.destination === entry.key ? item.event.regionId : item.event.destination)) : undefined,
    fields: item.rounds ? depotFields(item.rounds).flatMap(([label, load]) => load && ammunitionTotal(load) ?
      [{ label, amount: tons(ammunitionTotal(load)), breakdown: lossBreakdown(load) }] : []) : [],
  }))
})
const depotCountries = computed(() => new Set(selectedDepots.value.flatMap(({ event }) =>
  event.destination ? [event.owner] : [event.owner, event.enemy])
  .filter(id => id && !selected.value?.warehouses.some(d => d.owner === id))))
const layer = ref<HTMLElement>()
let trigger: HTMLElement | null = null
let frame = 0
let dirty = true
let obstacles: Box[] = []
let width = 0
let height = 0

function country(id: string) {
  const name = props.atlas.get(id)?.country
  return name ? displayCountry(name) : id
}
function name(entry: SituationPoint) {
  return entry.sea ? t('At sea') : entry.region ? localRegion(entry.region) : country(entry.countryId)
}
function destination(id: string) {
  const region = props.atlas.get(id)?.region
  return region ? localRegion(region) : t('Region unknown')
}
function type(entry: SituationPoint) {
  if (entry.reports.length) return entry.reports[0]?.intercepted ? 'stopped' : 'impact'
  if (entry.area) return 'area'
  if (entry.depots.length) return entry.depots[0]?.destination ? 'evacuation' : 'overrun'
  if (entry.losses.length) return 'loss'
  if (entry.warehouses.length && !entry.status) return 'warehouse'
  if (entry.links.length && !entry.status && !entry.stores.length) return 'transfer'
  if (entry.stores.length) return 'store'
  return 'status'
}
function stock(entry: SituationPoint) {
  return entry.stores.reduce((sum, store) => sum + store.available + store.sealed, 0)
}
function condition(entry: SituationPoint) {
  if (!stock(entry)) return 'depleted'
  if (entry.stores.some(s => s.blocked && s.sealed)) return 'blocked'
  return entry.stores.some(s => s.destroyed) ? 'damaged' : 'intact'
}
function quantity(entry: SituationPoint) {
  return entry.losses.reduce((sum, loss) => sum + loss.tons, 0)
}
function label(entry: SituationPoint) {
  const parts = [name(entry)]
  if (entry.status) {
    parts.push(entry.status.available ? alertLabel(entry.status.alert) : t('No available reserve'))
    if (entry.status.pledged) parts.push(t('No first use'))
    if (entry.status.reviewStarted) parts.push(t('Pledge under review'))
    else if (entry.status.statement) parts.push(t(entry.status.statement.decision))
    if (entry.status.inSession) parts.push(t('Emergency consultations'))
    if (entry.status.warheads != null) parts.push(t('Warheads') + ' ' + count(entry.status.warheads))
    if (entry.status.destroyed) parts.push(t('Destroyed') + ' ' + count(entry.status.destroyed))
  }
  if (entry.reports.length) parts.push(t(entry.reports[0]?.intercepted ? 'Nuclear attack intercepted' : 'Nuclear use confirmed'))
  if (entry.area) parts.push(t('Contamination index') + ' ' + percent(entry.area.contamination))
  for (const node of entry.warehouses)
    parts.push(t(depotRoles[node.role]), country(node.owner), t(depotStatus[node.status].label),
      t(node.role === 'National' ? 'Unassigned' : 'Stock') + ' ' + tons(ammunitionTotal(node.stock)),
      t(node.role === 'National' ? 'Share of stock objective' : 'Supply coverage') + ' ' + percent(node.coverage))
  if (entry.links.length) parts.push(t('Shipments in transit') + ' ' + count(entry.links.length))
  const depot = entry.depots[0]
  if (depot) parts.push(t(depotStage(depot)), country(depot.owner) + ' → ' +
    (depot.destination ? destination(depot.destination) : country(depot.enemy)))
  if (entry.losses.length) parts.push(t('Destroyed ammunition') + ' ' + tons(quantity(entry)))
  for (const store of entry.stores) {
    parts.push(country(store.countryId), t('Warheads') + ' ' + count(store.available + store.sealed))
    if (store.sealed) parts.push(t('Secured') + ' ' + count(store.sealed))
    if (store.sealed && store.blocked) parts.push(t('Loss of territorial control'))
    if (store.destroyed) parts.push(t('Destroyed') + ' ' + count(store.destroyed))
  }
  return parts.join(' · ')
}
function badgeText(entry: SituationPoint) {
  const latest = entry.reports[0]
  if (latest) return latest.intercepted ? t('Stopped') : latest.actor + '›' + latest.other
  if (entry.area) return percent(entry.area.contamination)
  const depot = entry.depots[0]
  if (depot) return depot.destination ? depot.owner : depot.owner + '›' + depot.enemy
  if (entry.losses.length) return quantity(entry) < 1000 ? tons(quantity(entry)) : compact(quantity(entry)) + ' t'
  const node = entry.warehouses[0]
  if (node && !entry.status) {
    const total = ammunitionTotal(node.stock)
    if (!total && (node.pending || node.abandoned)) return node.owner
    return node.role === 'National' ? node.owner : total < 1000 ? tons(total) : compact(total) + ' t'
  }
  if (entry.links.length && !entry.status) return count(entry.links.length)
  return entry.countryId
}
function showProfile(id: string, military = false) {
  const text = props.atlas.get(id)?.country.name ?? id
  close(false)
  if (military) emit('military', id, text)
  else emit('diplomacy', id, text)
}
function close(restore = true) {
  shipment.value = undefined
  selection.value = undefined
  list.value = false
  if (restore) void nextTick(() => {
    const target = trigger?.isConnected ? trigger : indexButton.value
    target?.focus({ preventScroll: true })
  })
}
function toggleIndex(logistics: boolean, event: Event) {
  if (open.value && logisticsView.value === logistics) return close()
  directory.value = logistics
  show(undefined, event)
}
function openMarker(point: SituationPoint, event: Event) {
  if (selection.value === point.key) return close()
  directory.value = !!(point.warehouses.length || point.links.length)
  show(point, event)
}
function openWarehouse(key: string, id: string) {
  const entry = locateReport(points.value, { kind: 'warehouse', id: key })
  if (entry) show(entry, undefined, true, undefined, id)
}
function show(p: SituationPoint | undefined, event?: Event, locate = false, eventId?: string, tripId?: string) {
  const target = event?.currentTarget as HTMLElement | undefined
  if (!target || !detail.value?.contains(target)) trigger = target ?? null
  selectedEvent.value = eventId
  shipment.value = tripId
  opposite.value = !!p && !locate && (badges.value.find(b => b.entry.key === p.key)?.x ?? width) < width / 2
  list.value = !p
  selection.value = p?.key
  if (locate && p) focusLocation(p, tripId, reduced() ? 0 : 360)
  void nextTick(() => {
    detail.value?.focus({ preventScroll: true })
    detail.value?.scrollTo(0, 0)
  })
}
function focusLocation(p: SituationPoint, tripId: string | undefined, duration: number) {
  const mobile = width <= 720
  const minZoom = p.stores.length || p.region && p.warehouses.length ? storageZoom + .4 : p.region ? 5 : 3
  const position = p.position
  const trip = tripId && p.links.find(t => t.id === tripId)
  const other = trip && props.atlas.get(trip.from === p.key ? trip.to : trip.from)?.region
  // Both endpoints and the moving arrow must fit outside the open panel.
  // Keep longitude continuous when the link crosses the date line.
  if (other) {
    const [x, y] = p.position
    const tx = other.longitude + 360 * Math.round((x - other.longitude) / 360)
    const left = mobile ? 0 : (detail.value?.offsetWidth ?? 328) + 66
    const pad = Math.max(12, Math.round((width - left) * .27))
    const camera = props.map.cameraForBounds([[Math.min(x, tx), Math.min(y, other.latitude)],
      [Math.max(x, tx), Math.max(y, other.latitude)]], {
      padding: { left: left + pad, right: pad, top: height * (mobile ? .15 : .2), bottom: height * (mobile ? .6 : .2) },
      maxZoom: 7.8,
    })
    if (camera?.zoom != null)
      props.map.easeTo({ ...camera, duration })
    else focusDepot()
  } else focusDepot()
  function focusDepot() {
    props.map.easeTo({ center: position, zoom: Math.max(props.map.getZoom(), minZoom),
      offset: mobile ? [0, -Math.min(104, height / 5)] : [145, 0], duration })
  }
}
function reduced() {
  return motionLimited.value
}

function pair() {
  const event = report.value
  if (!event) return
  const a = props.atlas.get(event.actor)?.country, b = props.atlas.get(event.other)?.country
  if (!a || !b) return
  const end = b.longitude + 360 * Math.round((a.longitude - b.longitude) / 360)
  return [a.longitude, a.latitude, end, b.latitude] as const
}
function showPair() {
  const ends = pair()
  if (!ends) return
  const [x, y, tx, ty] = ends
  const small = width <= 720
  opposite.value = false
  // Keep the reporting region in view even if it is far from the country's
  // centre. Use the same world copy for all three points at the date line.
  const area = selected.value?.region
  const rx = area ? area.longitude + 360 * Math.round(((x + tx) / 2 - area.longitude) / 360) : tx
  const ry = area?.latitude ?? ty
  const left = small ? 0 : (detail.value?.offsetWidth ?? 328) + 66
  const right = small ? 0 : 56
  const pad = Math.round((width - left - right) * .245)
  props.map.fitBounds([[Math.min(x, tx, rx), Math.min(y, ty, ry)], [Math.max(x, tx, rx), Math.max(y, ty, ry)]], {
    padding: { left: left + pad, right: right + pad, top: Math.min(140, height * .21),
      bottom: small ? Math.round(height * .47) : Math.min(110, height * .2) },
    maxZoom: 5, duration: reduced() ? 0 : 400, linear: true
  })
}

// The dashed link denotes attribution between two governments. It deliberately
// has no launch site, route, interception point or physical radius.
function connection() {
  const ends = pair()
  if (!ends) return ''
  const [x, y, tx, ty] = ends
  const shift = 360 * Math.round((props.map.getCenter().lng - (x + tx) / 2) / 360)
  const a = props.map.project([x + shift, y]), b = props.map.project([tx + shift, ty])
  const dx = b.x - a.x, dy = b.y - a.y
  const length = Math.hypot(dx, dy)
  if (length < 70 || length > width * 3) return ''
  const bend = Math.min(50, length * .14)
  const mx = (a.x + b.x) * .5 + dy / length * bend
  const my = (a.y + b.y) * .5 - dx / length * bend
  return 'M' + a.x + ',' + a.y + ' Q' + mx + ',' + my + ' ' + b.x + ',' + b.y
}

const panelRoom = ref<string>()
function measure() {
  const root = props.map.getContainer()
  const bounds = root.getBoundingClientRect()
  width = bounds.width
  height = bounds.height
  const controls = root.closest('.shell')?.querySelectorAll<HTMLElement>(
    '.map-toolbar,.front-history,.top-controls,.timeline,.map-tools,.map-footer,.rail,.maplibregl-ctrl-group,' +
    '.inspector,.strategic-detail,.unit-counter,.sector-spot,.battle-marker,.military-marker,.army-cluster,.impact-marker,.journey-marker,.map-site')
  obstacles = []
  const panel = detail.value?.getBoundingClientRect()
  let room: string | undefined
  for (const element of controls ?? []) {
    const box = element.getBoundingClientRect()
    if (!box.width || !box.height || box.width >= width && box.height >= height) continue
    if (panel && element.classList.contains('map-footer') && box.right > panel.left && box.left < panel.right)
      room = Math.max(130, Math.floor(box.top - panel.top - 10)) + 'px'
    obstacles.push({ x: box.left + box.width / 2 - bounds.left, y: box.top + box.height / 2 - bounds.top,
      width: box.width, height: box.height })
  }
  panelRoom.value = room
  dirty = false
}
function refreshLayout() {
  dirty = true
  schedule()
}
function locate(target: StrategicLocation) {
  measure()
  directory.value = target.kind === 'warehouse'
  show(locateReport(points.value, target), undefined, true, target.kind === 'report' || target.kind === 'depot' ? target.id : undefined)
}
defineExpose({ refreshLayout, locate })
function repaint() {
  frame = 0
  const previousWidth = width, previousHeight = height
  if (dirty) measure()
  if (shipment.value && selected.value && width && height && (width !== previousWidth || height !== previousHeight))
    focusLocation(selected.value, shipment.value, 0)
  const map = props.map
  const centre = map.getCenter().lng
  const project = ([x, y]: [number, number]) => map.project([x + 360 * Math.round((centre - x) / 360), y])
  const zoom = map.getZoom()
  // Large regions may only fit together at overview zoom. Keep just the selected route there.
  const trips = zoom >= transferZoom ? visibleTransfers.value : focusedTransfers.value
  if (trips.length)
    routes.value = transferRoutes(trips, props.atlas, pos => map.project(pos), centre, width, height, selection.value)
  else if (routes.value.length) routes.value = []
  // The legend changes the map's available space. Keep its visibility
  // independent of whether the last badge happened to fit on this frame.
  storageVisible.value = props.nuclear && !!props.situation.stores?.length && zoom >= storageZoom
  const avoid = routes.value.length ? obstacles.concat(routes.value.map(route => ({ ...route.at, width: 20, height: 20 }))) : obstacles
  const placed = positionBadges(points.value, project, width, height, avoid, zoom,
    selection.value, map.isMoving() ? undefined : props.coversName)
  // Place the selection first, but keep the same DOM order on close so the
  // browser retains keyboard focus on the original button.
  if (selection.value) placed.sort((a, b) => a.order - b.order)
  badges.value = placed
  link.value = connection()
}
function schedule() {
  if (!frame) frame = requestAnimationFrame(repaint)
}
function outside(event: Event) {
  if (open.value && event.target instanceof Node && !layer.value?.contains(event.target) &&
    !(event.target instanceof Element && event.target.closest('.strategic-key'))) close(false)
}
watch([points, selection, shipment], () => {
  if (selection.value && !selected.value) close(false)
  schedule()
})
let observer: ResizeObserver | undefined
watch(detail, (current, previous) => {
  if (previous) observer?.unobserve(previous)
  if (current) observer?.observe(current)
  refreshLayout()
}, { flush: 'post' })
watch(opposite, refreshLayout, { flush: 'post' })
onMounted(() => {
  const map = props.map
  map.on('move', schedule)
  map.on('moveend', refreshLayout)
  map.on('resize', refreshLayout)
  observer = new ResizeObserver(refreshLayout)
  if (props.footer) observer.observe(props.footer)
  document.addEventListener('pointerdown', outside)
  refreshLayout()
})
onBeforeUnmount(() => {
  cancelAnimationFrame(frame)
  props.map.off('move', schedule)
  props.map.off('moveend', refreshLayout)
  props.map.off('resize', refreshLayout)
  observer?.disconnect()
  document.removeEventListener('pointerdown', outside)
})
</script>

<template>
  <div ref="layer" class="strategic-plane" @keydown.esc.stop="close()">
    <svg class="guides" width="100%" height="100%" aria-hidden="true">
      <defs>
        <g id="regional-stock" fill="none" stroke="currentColor" stroke-width="1.7">
          <rect x="2" y="2" width="16" height="15" rx="1" />
          <circle cx="10" cy="9.5" r="3" />
          <path d="M10 5v9M5.5 9.5h9M4 17v2m12-2v2" />
        </g>
      </defs>
      <g
        v-for="{ transfer, from, to, at, angle } in routes" :key="transfer.id"
        class="cargo-route" :data-state="transfer.status"
        :class="{ flowing: motion && transfer.status !== 'Waiting', evacuation: transfer.kind === 'Evacuation',
                  dim: selection && transfer.from !== selection && transfer.to !== selection }"
      >
        <path class="casing" :d="'M'+from.x+','+from.y+' L'+at.x+','+at.y+' L'+to.x+','+to.y" />
        <path class="travelled" :d="'M'+from.x+','+from.y+' L'+at.x+','+at.y" />
        <path class="remaining" :d="'M'+at.x+','+at.y+' L'+to.x+','+to.y" />
        <g :transform="'translate(' + at.x + ' ' + at.y + ')'">
          <circle r="6.8" fill="currentColor" stroke="white" stroke-width="1.5" />
          <path v-if="transfer.status === 'Waiting'" d="M-2 -3v6M2 -3v6" stroke="white" stroke-width="2" />
          <path v-else d="M-2 -3L3 0-2 3Z" fill="white" :transform="'rotate('+angle+')'" />
        </g>
      </g>
      <g v-if="link" fill="none" stroke-linecap="round">
        <path :d="link" stroke="#fff9ee" stroke-width="4" />
        <path :d="link" stroke="#6b3168" stroke-width="2.4" stroke-dasharray="6 5" />
      </g>
      <g v-for="badge in badges" v-show="badge.leader" :key="badge.entry.key" stroke="#253642">
        <line :x1="badge.x" :y1="badge.y" :x2="badge.origin.x" :y2="badge.origin.y" />
        <circle :cx="badge.origin.x" :cy="badge.origin.y" r="2.7" fill="#fffdf3" />
      </g>
    </svg>
    <button
      v-for="{ entry, x, y, width: size, compact: tiny, storage, depot } in badges" :key="entry.key"
      type="button" class="strategic-marker" :data-kind="type(entry)" :data-alert="entry.status?.available ? entry.status.alert : undefined"
      :data-store="storage ? condition(entry) : undefined" :data-depot="depot?.status"
      :data-review="entry.status?.inSession" :class="{ pledged: entry.status?.pledged, pending: entry.status?.reviewStarted, tiny }"
      :style="{ width: size + 'px', transform: 'translate(' + x + 'px,' + y + 'px) translate(-50%,-50%)' }"
      :aria-label="label(entry)" :title="label(entry)" :aria-pressed="selection === entry.key"
      @click.stop="openMarker(entry, $event)"
    >
      <DepotIcon v-if="depot" :status="depot.status" />
      <svg v-if="type(entry) === 'loss'" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
        <path d="M2 5h16v11H2zM2 8h16M6 5v11m8-11v11M8 3h4" />
        <path v-if="entry.sea" d="M1 18l3-1 3 1 3-1 3 1 3-1 3 1" />
      </svg>
      <svg v-else-if="type(entry) === 'overrun'" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
        <path d="M4 19V2M4 3c5-3 8 3 14 0v8c-6 3-9-3-14 0" />
      </svg>
      <svg v-else-if="type(entry) === 'evacuation' || type(entry) === 'transfer'" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
        <path d="M3 14H1V4h11v10H7m5-7h4l3 4v3h-2M3 9h6M6 6l3 3-3 3" />
        <circle cx="5" cy="15" r="2" /><circle cx="15" cy="15" r="2" />
      </svg>
      <svg v-else-if="type(entry) === 'stopped'" viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
        <path d="M10 2l7 3v5q0 5-7 8-7-3-7-8V5zM6 10l3 3 5-6" />
      </svg>
      <svg v-else-if="entry.reports.length || entry.area" viewBox="-10 -10 20 20" fill="currentColor" aria-hidden="true">
        <circle r="2" />
        <path v-for="angle in [0,120,240]" :key="angle" d="M-1.6-2.8l-3-5.2a9.2 9.2 0 0 1 9.2 0l-3 5.2a3.3 3.3 0 0 0-3.2 0" :transform="'rotate('+angle+')'" />
      </svg>
      <span v-else-if="entry.status" class="level">{{ entry.status.available ? entry.status.alert : '–' }}</span>
      <span v-if="!tiny && (!storage || hasReports(entry))">{{ badgeText(entry) }}</span>
      <span v-if="storage" class="store-count">
        <svg class="vault" viewBox="0 0 20 20" aria-hidden="true"><use href="#regional-stock" /></svg>
        {{ count(stock(entry)) }}
      </span>
      <span v-if="entry.status?.inSession" class="session" aria-hidden="true">!</span>
    </button>
    <section
      v-if="open" ref="detail" class="strategic-detail" :class="{ opposite }" :style="{ '--panel-room': panelRoom }"
      role="dialog" :aria-label="panelTitle" tabindex="-1"
    >
      <header>
        <button v-if="selected" type="button" class="back" @click="show(undefined, $event)">‹ {{ t(logisticsView ? 'All depots' : 'All reports') }}</button>
        <strong v-else>{{ panelTitle }}</strong>
        <button type="button" class="dismiss" :aria-label="t('Close')" @click="close()">×</button>
      </header>
      <template v-if="selected">
        <h3>{{ name(selected) }}</h3>
        <template v-if="selected.links.length">
          <h4>{{ t('Shipments in transit') }} · {{ selected.links.length }}</h4>
          <DepotTransfers :key="selected.key" :transfers="selectedTrips" :locations="locations" :selected="selected.key" @locate="openWarehouse" />
        </template>
        <DepotDetail
          v-for="warehouse in selected.warehouses" :key="warehouse.owner" :depot="warehouse" @military="showProfile($event, true)"
        />
        <template v-if="selected.status">
          <div v-if="selected.status.available" class="stat"><span>{{ t('Nuclear readiness') }}</span><b>{{ alertLabel(selected.status.alert) }}</b></div>
          <div v-else>{{ t('No available reserve') }}</div>
          <div v-if="selected.status.inSession">{{ t('Emergency consultations') }}</div>
          <p v-if="selected.status.pledged || !selected.status.statement">{{ t(selected.status.pledged ? 'No first use' : 'No recorded pledge') }}</p>
          <div v-if="selected.status.credibility != null" class="stat">
            <span>{{ t('Pledge credibility') }}</span><b>{{ credibilityScore(selected.status.credibility) }}</b>
          </div>
          <small v-if="selected.status.pledged">{{ t('Even a credible pledge can be broken. A new regime may revise it.') }}</small>
          <p v-if="selected.status.regimeChangedOn">{{ t('Change of regime') }} · {{ t(selected.status.regimeChangedOn) }}</p>
          <p v-if="selected.status.reviewStarted"><b>{{ t('Pledge under review') }}</b> · {{ t(selected.status.reviewStarted) }}</p>
          <p v-else-if="selected.status.statement"><b>{{ t(selected.status.statement.decision) }}</b> · {{ t(selected.status.statement.on) }}</p>
          <p v-if="selected.status.breachOn" class="breach">{{ t('Last breach') }} · {{ t(selected.status.breachOn) }}</p>
          <article v-if="selected.status.warheads != null" class="warhead-total">
            <div class="stat"><strong>{{ t('Nuclear warheads') }}</strong><b>{{ count(selected.status.warheads) }}</b></div>
            <template v-if="selected.status.accessible != null">
              <div class="stat"><span>{{ t('Available') }}</span><b>{{ count(selected.status.accessible) }}</b></div>
              <div v-if="selected.status.inTransit" class="stat"><span>{{ t('In transit') }}</span><b>{{ count(selected.status.inTransit) }}</b></div>
              <div v-if="selected.status.warheads > selected.status.accessible + (selected.status.inTransit ?? 0)" class="stat">
                <span>{{ t('Secured') }}</span><b>{{ count(selected.status.warheads - selected.status.accessible - (selected.status.inTransit ?? 0)) }}</b>
              </div>
            </template>
            <div v-if="selected.status.destroyed" class="stat"><span>{{ t('Destroyed') }}</span><b class="breach">{{ count(selected.status.destroyed) }}</b></div>
            <details v-if="regionalStocks.length">
              <summary>{{ t('Regional stocks') }} · {{ regionalStocks.length }}</summary>
              <button
                v-for="{ entry, store, region } in regionalStocks" :key="entry.key"
                class="stock-link" type="button" @click="show(entry, $event, true)"
              >
                <span>{{ region }}</span>
                <small v-if="store.sealed">{{ t('Secured') }} {{ count(store.sealed) }}</small>
                <small v-if="store.destroyed" class="breach">{{ t('Destroyed') }} {{ count(store.destroyed) }}</small>
                <b>{{ count(store.available + store.sealed) }} →</b>
              </button>
            </details>
          </article>
        </template>
        <h4 v-if="selected.warehouses.length && selectedDepots.length">{{ t('Depot reports') }} · {{ t('7 days') }}</h4>
        <article v-for="({ event, warheads, fields, target, incoming }, index) in selectedDepots" :key="event.eventId" class="depot-change">
          <time :datetime="event.on">{{ t(event.on) }}</time>
          <h4>{{ t(depotStage(event)) }}</h4>
          <p v-if="event.destination">
            {{ country(event.owner) }} · {{ incoming ? '←' : t('Destination') + ' →' }}
            <button v-if="target" type="button" class="text-button" @click="show(target, $event, true)">{{ name(target) }}</button>
            <template v-else>{{ destination(incoming ? event.regionId : event.destination) }}</template>
          </p>
          <p v-else-if="event.stage === 'Recovered'">{{ country(event.owner) }}</p>
          <p v-else-if="event.enemy && event.stage !== 'Expired'">{{ country(event.owner) }} → {{ country(event.enemy) }}</p>
          <details v-for="field in fields" :key="field.label">
            <summary><span>{{ t(field.label) }}</span><b>{{ field.amount }}</b></summary>
            <small>{{ field.breakdown }}</small>
          </details>
          <div v-if="warheads?.moved" class="stat"><span>{{ t(event.stage ? 'Warheads' : 'Warheads evacuated') }}</span><b>{{ count(warheads.moved) }}</b></div>
          <div v-if="warheads?.disabled" class="stat"><span>{{ t('Warheads disabled') }}</span><b class="breach">{{ count(warheads.disabled) }}</b></div>
          <div v-if="warheads?.blocked" class="stat"><span>{{ t('Warheads inaccessible to both sides') }}</span><b>{{ count(warheads.blocked) }}</b></div>
          <div v-if="index === 0 && depotCountries.size" class="depot-links">
            <button v-for="id in depotCountries" :key="id" type="button" class="link" @click="showProfile(id, true)">
              {{ t('Military') }} · {{ country(id) }} →
            </button>
          </div>
        </article>
        <article v-for="store in selected.stores" :key="store.countryId" class="warhead-store">
          <h4>{{ t('Warheads') }} · {{ country(store.countryId) }}</h4>
          <div class="stat"><strong>{{ t('Total stock') }}</strong><b>{{ count(store.available + store.sealed) }}</b></div>
          <div class="stat"><span>{{ t('Available') }}</span><b>{{ count(store.available) }}</b></div>
          <div class="stat"><span>{{ t('Secured') }}</span><b>{{ count(store.sealed) }}</b></div>
          <small v-if="store.blocked && store.sealed" class="blocked">{{ t('Loss of territorial control') }}</small>
          <small v-if="store.custody">{{ t(store.custody.status) }} · {{ t(store.custody.since) }}
            <template v-if="store.custody.controller"> · {{ country(store.custody.controller) }}</template>
          </small>
          <small v-if="store.sealed && store.securedOn">{{ t('Secured since') }} · {{ t(store.securedOn) }}</small>
          <div class="stat"><span>{{ t('Destroyed') }}</span><b :class="{ breach: store.destroyed }">{{ count(store.destroyed) }}</b></div>
          <template v-if="store.lastHit">
            <time :datetime="store.lastHit">{{ t('Last hit') }} · {{ t(store.lastHit) }}</time>
            <div v-if="store.lastDestroyed" class="stat"><span>{{ t('Warheads destroyed') }}</span><b class="breach">{{ count(store.lastDestroyed) }}</b></div>
            <div v-if="store.lastSealed" class="stat"><span>{{ t('Warheads isolated') }}</span><b>{{ count(store.lastSealed) }}</b></div>
          </template>
          <button v-if="!depotCountries.has(store.countryId) && !selected.warehouses.some(w => w.owner === store.countryId)" type="button" class="link" @click="showProfile(store.countryId, true)">
            {{ t('Military') }} · {{ country(store.countryId) }} →
          </button>
        </article>
        <article v-for="item in selectedReports" :key="item.eventId">
          <time :datetime="item.on">{{ t(item.on) }}</time>
          <h4>{{ item.action ? outcome(item.action) : t(item.intercepted ? 'Nuclear attack intercepted' : 'Nuclear use confirmed') }}</h4>
          <p>{{ country(item.actor) }} → {{ country(item.other) }}</p>
          <template v-if="item.action">
            <div class="stat"><span>{{ t('Delivery') }}</span><b>{{ delivery(item.action) }}</b></div>
            <div class="stat"><span>{{ t('Intercepted') }}</span><b>{{ item.action.stopped }} / {{ item.action.committed }}</b></div>
            <div v-if="!item.intercepted" class="stat"><span>{{ t('Severity') }}</span><b>{{ severity(item.action) }}</b></div>
            <div v-if="!item.intercepted" class="stat"><span>{{ t('Cumulative impact') }}</span><b>{{ scope(item.action) }}</b></div>
            <p v-if="item.action.answerTo">{{ t('Response to confirmed use') }}</p>
            <p v-if="item.action.breach" class="breach">{{ t('First-use pledge broken') }}</p>
          </template>
          <p v-if="item.intercepted">{{ t('No impact has been confirmed.') }}</p>
          <template v-if="report?.eventId === item.eventId && pair()">
            <button type="button" class="link" @click="showPair">
              {{ t('Show both countries') }}
              <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5" aria-hidden="true">
                <path d="M1 6V1h5m4 0h5v5m0 4v5h-5m-4 0H1v-5" />
              </svg>
            </button>
            <small>{{ t('The dashed line connects the two countries. It does not show a flight path.') }}</small>
          </template>
        </article>
        <article v-if="selected.area">
          <h4>{{ t('Regional recovery') }}</h4>
          <div class="stat"><span>{{ t('Contamination index') }}</span><b>{{ percent(selected.area.contamination) }}</b></div>
          <template v-if="selected.area.plant">
            <div class="stat"><span>{{ t('Land contamination') }}</span><b>{{ percent(selected.area.plant.land) }}</b></div>
            <div class="stat"><span>{{ t('Water contamination') }}</span><b>{{ percent(selected.area.plant.water) }}</b></div>
            <div v-if="selected.area.plant.exclusion" class="stat"><span>{{ t('Restricted area') }}</span><b>{{ percent(selected.area.plant.exclusion) }}</b></div>
          </template>
          <div class="stat"><span>{{ t('Infrastructure damage') }}</span><b>{{ percent(selected.area.damage) }}</b></div>
          <div class="stat"><span>{{ t('Recovery progress') }}</span><b>{{ percent(selected.area.recovery) }}</b></div>
          <small>{{ t('Purple crosshatching identifies the reporting region. The index is a simulated measure of disruption.') }}</small>
        </article>
        <button v-if="selected.status || selected.area || selected.reports.length" type="button" class="link" @click="showProfile(selected.countryId)">
          {{ t('Diplomacy') }} · {{ country(selected.countryId) }} →
        </button>
        <article v-for="(loss, index) in selected.losses" :key="index">
          <time :datetime="loss.on">{{ t('Latest report') }} · {{ t(loss.on) }}</time>
          <h4>{{ t(loss.shipment ? 'Shipment losses' : 'Depot losses') }} · {{ tons(loss.tons) }}</h4>
          <div class="stat"><span>{{ t('Incidents') }} · {{ t('7 days') }}</span><b>{{ loss.incidents }}</b></div>
          <p v-if="loss.atSea">{{ t('At sea') }} · {{ t('Estimated position along the voyage') }}</p>
          <dl class="loss-mix">
            <template v-for="[key, title] in ammunitionTypes" :key="key">
              <template v-if="loss.rounds[key] > 0">
                <dt>{{ t(title) }}</dt><dd>{{ tons(loss.rounds[key]) }}</dd>
              </template>
            </template>
          </dl>
          <button type="button" class="link" @click="showProfile(loss.countryId, true)">
            {{ t('Ammunition stocks') }} · {{ country(loss.countryId) }} →
          </button>
        </article>
      </template>
      <template v-else-if="logisticsView">
        <small>{{ t('Zoom in for field depots and shipments in transit.') }}</small>
        <details v-if="transfers.length" :open="!situation.logistics?.depots.length" class="shipment-index">
          <summary>{{ t('Shipments in transit') }} · {{ transfers.length }}</summary>
          <small>{{ t('Lines connect regions. Arrows mark shipment progress.') }}</small>
          <DepotTransfers :transfers="transfers" :locations="locations" @locate="openWarehouse" />
        </details>
        <LogisticsIndex v-if="situation.logistics?.depots.length" :points="points" @locate="show($event, undefined, true)" />
      </template>
      <template v-else>
        <p v-if="nuclear && situation.countries.length">{{ t('Readiness ranges from 0 to 3. Underlined badges indicate a no-first-use pledge.') }}</p>
        <p v-if="nuclear && situation.countries.some(c => c.reviewStarted)">{{ t('A dashed underline marks a pledge under review.') }}</p>
        <small v-if="nuclear && situation.stores?.length">{{ t('Zoom in to see warheads by region.') }}</small>
        <small v-if="nuclear">{{ t('Confirmed incidents over 30 days and ongoing recovery') }}</small>
        <small v-if="ammunition">{{ t('Ammunition losses and transfers') }} · {{ t('7 days') }}</small>
        <button v-for="entry in overview" :key="entry.key" type="button" class="row" @click="show(entry, $event, true)">
          <b>{{ name(entry) }}</b>
          <span>{{ label(entry).split(' · ').slice(1).join(' · ') }}</span>
        </button>
        <p v-if="!overview.length">{{ t('No reports for this date.') }}</p>
      </template>
    </section>
  </div>
  <Teleport v-if="footer" :to="footer">
    <div class="legend strategic-key">
      <button v-if="showReports" ref="indexButton" type="button" :aria-expanded="open && !logisticsView" @click="toggleIndex(false, $event)">
        {{ t('Strategic reports') }} · {{ overview.length }} {{ open && !logisticsView ? '−' : '+' }}
      </button>
      <button v-if="locations.size" type="button" :aria-expanded="open && logisticsView" @click="toggleIndex(true, $event)">
        {{ t('Military logistics') }} · {{ locations.size }} {{ open && logisticsView ? '−' : '+' }}
      </button>
      <span v-if="locations.size" class="logistics-key">
        <DepotIcon v-for="(item, key) in depotStatus" :key="key" :status="key" :title="t(item.label)" />
      </span>
      <span v-if="nuclear && situation.countries.length"><b>0–3</b> {{ t('Nuclear readiness') }}</span>
      <span v-if="storageVisible">
        <svg class="vault" viewBox="0 0 20 20" aria-hidden="true"><use href="#regional-stock" /></svg>
        {{ t('Warheads') }}
      </span>
      <span v-if="nuclear && situation.areas.length"><i class="weave" /> {{ t('Regional recovery') }}</span>
      <span v-if="ammunition && hasAmmunitionReports(situation)">{{ t('Ammunition losses and transfers') }} · {{ t('7 days') }}</span>
      <button type="button" :aria-label="t('Hide strategic layers')" :title="t('Hide strategic layers')" @click="emit('close')">×</button>
    </div>
  </Teleport>
</template>

<style scoped>
.strategic-plane { position: absolute; inset: 0; overflow: hidden; z-index: 1; pointer-events: none; font-variant-numeric: tabular-nums; }
.strategic-plane button, .strategic-detail, .strategic-key { pointer-events: auto; }
.guides { position: absolute; inset: 0; }
.cargo-route { color:#12634e; fill:none; }
.cargo-route.evacuation { color:#15599d; }
.cargo-route[data-state=Waiting] { color:#944314; }
.cargo-route.dim { opacity:.32; }
.cargo-route .casing { stroke:#fff8e9; stroke-width:4; opacity:.9; }
.cargo-route .travelled,.cargo-route .remaining { stroke:currentColor; stroke-width:2.4; }
.cargo-route .remaining { stroke-dasharray:6 5; }
@keyframes forward { to { stroke-dashoffset:-22 } }
@media(prefers-reduced-motion:no-preference) {
  .cargo-route.flowing .remaining { animation:forward 1.8s linear infinite; }
}
html[data-theme] .strategic-plane button.strategic-marker {
  --marker: #154e5c;
  position: absolute; inset: 0 auto auto 0; box-sizing: border-box;
  display: flex; justify-content: center; align-items: center; gap: 4px; padding: 2px 3px; height: 26px; min-height: 0;
  background: #fffcef; border: 2px solid var(--marker); border-radius: 2px; color: var(--marker);
  font: bold 11px/1 'Segoe UI', sans-serif; font-variant-numeric: tabular-nums; white-space: nowrap;
  box-shadow: 0 0 0 1px #fffbee, 0 1px 3px 1px #132f383b;
}
html[data-theme] .strategic-plane button[data-alert="1"] { --marker: #635020; }
html[data-theme] .strategic-plane button[data-alert="2"] { --marker: #9a4a0f; }
html[data-theme] .strategic-plane button[data-alert="3"] { --marker: #a73221; }
html[data-theme] .strategic-plane button[data-kind=loss] { --marker: #813908; }
html[data-theme] .strategic-plane button[data-kind=overrun] { --marker: #912d22; background: #ffeae1; }
html[data-theme] .strategic-plane button[data-kind=evacuation] { --marker: #126154; background: #edfff6; }
html[data-theme] .strategic-plane button[data-kind=transfer] { --marker: #195997; background:#ecf6ff; }
html[data-theme] .strategic-plane button[data-kind=area] { --marker: #61286f; }
html[data-theme] .strategic-plane button[data-kind=impact] { --marker: #572452; background: var(--marker); color: #fff5d4; }
html[data-theme] .strategic-plane button[data-kind=stopped] { --marker: #134d78; }
html[data-theme] .strategic-plane button[data-kind=store] { --marker:#254376; }
html[data-theme] .strategic-plane button[data-kind=store][data-store=blocked] { --marker:#574669; background:#f6eeff; }
html[data-theme] .strategic-plane button[data-kind=store][data-store=damaged] { --marker:#984016; }
html[data-theme] .strategic-plane button[data-kind=store][data-store=depleted] { --marker:#863025; background:#ffdfcd; }
.strategic-marker svg { width: 17px; height: 17px; flex-shrink: 0; }
.strategic-marker .depot-icon { width:20px; height:20px; }
.logistics-key .depot-icon { width:16px; height:16px; margin-right:2px; }
.strategic-detail:has(.warehouse) .depot-change { margin-top:.28rem; padding-top:.1rem; }
.strategic-key .vault { width:15px; height:15px; vertical-align:middle; }
.store-count { display:flex; align-items:center; gap:4px; }
.strategic-marker:not([data-kind=store]) .store-count { border-left:1px solid; padding-left:4px; }
.strategic-marker .level { flex: 0 0 17px; height: 17px; display:grid; place-items:center; background: var(--marker); color:white; }
.strategic-marker.pledged .level + span { text-decoration: underline 2px; text-underline-offset: 3px; }
.strategic-marker.pledged.pending .level + span { text-decoration-style: dashed; }
.strategic-marker .session { position:absolute; display:grid; place-items:center; top:-7px; right:-8px; width:15px; height:15px;
  background:#ffdf8a; color:#4e1d11; border:1px solid #6c291c; border-radius:50%; }
html[data-theme] .strategic-plane button.strategic-marker:is(:focus-visible,:hover,[aria-pressed=true]) {
  outline: 2px solid #182e37; outline-offset: 3px; box-shadow: 0 0 0 4px #fffbee; z-index: 2;
}
.strategic-detail {
  position: absolute; z-index: 3; left: 66px; top: calc(var(--toolbar-top, 10px) + 52px); width: min(328px, calc(100% - 78px));
  max-height: min(var(--panel-room, 100%), calc(100% - var(--toolbar-top, 10px) - var(--lower-height, 52px) - 105px));
  padding: 0 14px 12px; font-size: 13px; line-height: 1.4; overflow:auto; overscroll-behavior:contain;
  background: var(--panel); color: var(--text); box-shadow: 0 3px 14px #18242e3b; border: 1px solid var(--line); outline: none;
}
.strategic-detail.opposite { left: auto; right: 56px; }
.shell.inspector-open:not(.inspector-modal,.immersive) .strategic-detail.opposite { right: calc(var(--inspector-width) + 60px); }
.strategic-detail header { display:flex; align-items:center; justify-content:space-between; border-bottom:1px solid var(--line); position: sticky; top: 0; background:var(--panel); color:var(--muted); }
.strategic-detail :is(h3, h4) { margin: .45rem 0 .25rem; }
.strategic-detail h3 { font: 1.35rem var(--serif); }
.strategic-detail h4 { font-size: .9rem; }
.strategic-detail p { margin:.25rem 0; }
.strategic-detail .link svg { vertical-align: middle; margin-left: .25rem; }
.strategic-detail time, .strategic-detail small { color:var(--muted); display:block; font-size: .76rem; margin-block: .25rem; }
.strategic-detail article { border-top: 1px solid var(--line); margin-top:.5rem; padding-top:.35rem; }
.strategic-detail .stat { display:flex; justify-content: space-between; gap:.3rem; padding: .2rem 0; }
.stat span { color:var(--muted); }
.stat b { text-align:right; }
.depot-change { overflow-wrap:anywhere; }
.depot-change time { float:right; margin-left:.35rem; }
.depot-change p { clear:both; }
.depot-change details { margin:0; padding:0; border:0; background:none; }
.depot-change summary { display:flex; align-items:baseline; gap:.3rem; padding:.3rem 0; cursor:pointer; font:inherit; }
.depot-change summary::before { content:'▸'; color:var(--gold); }
.depot-change details[open] summary::before { content:'▾'; }
.depot-change summary::after { display:none; }
.depot-change summary span { color:var(--muted); flex:1; }
.depot-links { display:flex; flex-wrap:wrap; justify-content:space-between; gap:0 .6rem; }
.loss-mix { display:grid; grid-template-columns:1fr auto; gap:.3rem .6rem; margin:.25rem 0; }
.loss-mix:not(:empty) { padding-top:.45rem; border-top:1px solid var(--line); }
.loss-mix dd { margin:0; text-align:right; font-weight:600; }
.breach { color:var(--bad); }
html[data-theme] .strategic-detail button { padding: .4rem 0; min-height: 34px; background:none; color: var(--gold); border: none; text-align:left; font-size: .82rem; }
html[data-theme] .strategic-detail .dismiss { font-size: 1.25rem; padding-inline: .5rem; line-height:1; color:var(--text); }
html[data-theme] .strategic-detail .row { display: grid; width: 100%; padding: .45rem .25rem; border-top: 1px solid var(--line); color:var(--text); }
.strategic-detail .row span { color:var(--muted); font-size:.75rem; }
html[data-theme] .strategic-detail button:hover { color:var(--text); text-decoration:underline; }
html[data-theme] .strategic-detail .row:hover { background:var(--raised); text-decoration:none; }
.warhead-total summary,.shipment-index summary { color:var(--gold); padding-block:.45rem; cursor:pointer; }
html[data-theme] .strategic-detail button.stock-link {
  display:flex; gap:.3rem; align-items:baseline; width:100%; border-top:1px solid var(--line); color:var(--text);
}
.stock-link span { flex:1; overflow-wrap:anywhere; }
.stock-link b { white-space:nowrap; }
.stock-link small.breach { color:var(--bad); margin:0; }
.strategic-detail .warhead-store time { border-top:1px solid var(--line); padding-top:.35rem; }
.strategic-detail .warhead-store .blocked { color:var(--bad); }
.strategic-key { align-items:center; gap: 3px 10px; padding: 1px 4px; font: 12px/1.3 'Segoe UI', sans-serif; }
html[data-theme] .strategic-key button { color: inherit; background: none; border: none; font-size:12px; font-weight:700; padding:2px 5px; min-height:25px; }
html[data-theme] .strategic-key button:hover { text-decoration:underline; }
html[data-theme] .strategic-key button:last-child { font-size:17px; }
.strategic-key .weave { background: repeating-linear-gradient(45deg,#642576 0 1px,transparent 1px 6px),
  repeating-linear-gradient(-45deg,#642576 0 1px,#e6c6df 1px 6px); }
@media(max-width: 720px) {
  .strategic-plane .strategic-detail, .strategic-plane .strategic-detail.opposite {
    inset: auto 8px calc(var(--timeline-height, 52px) + 6px); width:auto; max-height:min(42dvh, 360px);
  }
  .strategic-key > span { display:none; }
  .strategic-marker::after { content:''; position:absolute; inset:-4px; }
  :global(.shell:has(.strategic-detail) .map-footer) { visibility:hidden; }
}
</style>
