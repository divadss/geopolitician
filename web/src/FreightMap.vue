<script setup lang="ts">
import type { Map as MapLibreMap, MapMouseEvent } from 'maplibre-gl'
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import type { AtlasCountry, AtlasRegion, FreightDirection, FreightLane, FreightPort, FreightView } from './api'
import { durationLabel, numberFormat, periodLabel } from './format'
import { shortMoney } from './money'
import { t } from './observer/locale'
import { localPlace, localTerritory } from './observer/place-names'
import { displayCountry, prefs, motionLimited } from './observer/preferences'
import { portPoint } from './port-points'
import { passageCargo, passageName } from './passage-name'
import PassageDetail from './PassageDetail.vue'
import FreightPortRow from './FreightPortRow.vue'
import { borderLink, passages, type Point, type Sailing } from './freight-course'
import { drawFreight, freightHits, installFreight, removeFreight } from './freight-drawing'
import { cargoNames, coverBounds, coverFor, coverLabels, physicalLedger, reserveColors, reserveKind, reserveLabel, type FreightFilter } from './freight-summary'
import { isPipeline, laneId, neighbors, ranked, sampleLanes, stressed, type DisplayLane } from './freight-lanes'

const props = defineProps<{
  map: MapLibreMap; report: FreightView | null; loading?: boolean
  atlas: ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
}>()
const filter = defineModel<FreightFilter>({ required: true })
const emit = defineEmits<{ close: []; select: [id: string, name: string] }>()
const panel = ref<HTMLElement>()
const collapsed = ref(false)
const alerts = ref(false)
const passage = ref('')
const selected = ref('')
const tab = ref<'routes' | 'stocks' | 'passages' | 'ports' | ''>('')
const terminal = ref('')
const warehouse = ref('')
const pending = ref(false)
const failed = ref(false)
const courses = shallowRef(new Map<string, Point[]>())
const n = numberFormat({ maximumFractionDigits: 1 }).format
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const cash = (usd: number) => usd > 0 ? shortMoney(usd, 'USD') : '0 USD'
const days = (v: number) => durationLabel(Math.round(v * 10) / 10, 'day')
const country = (id: string) => {
  const c = props.atlas.get(id)?.country
  return c ? displayCountry(c) : id
}
const ports = computed(() => new Map((props.report?.ports ?? [])
  .map(p => [p.id, portPoint(p, p.id) ?? p])))
const portFocus = computed(() => ports.value.get(terminal.value))
const terminals = computed(() => [...ports.value.values()].sort((a, b) =>
  Number(!!b.closed) - Number(!!a.closed) || b.waitingUsd - a.waitingUsd ||
  b.congestedMonths - a.congestedMonths || b.load - a.load))
const port = (id: string) => localPlace(ports.value.get(id)?.name ?? id)
const foodLand = computed(() => filter.value === 'foodLand' ? props.report?.foodLand : undefined)
const inland = computed(() => filter.value === 'direct' || filter.value === 'foodLand' || isPipeline(filter.value))
const pipeline = computed(() => isPipeline(filter.value) ? props.report?.pipelines?.[filter.value] : undefined)
const energy = (volume: number) => (volume > 0 && volume < .05 ? '< ' + n(.1) : n(volume)) + ' TWh'
const selectedCover = computed(() => props.report?.reserves.find(r => r.country === props.report?.country))
const types = computed(() => (Object.keys(cargoNames) as FreightFilter[])
  .filter(key => isPipeline(key) ? !!props.report?.pipelines?.[key]
    : key === 'foodLand' ? !!props.report?.foodLand : key !== 'energy' || props.report?.totals.some(row => row.traffic === key)))
const otherMode = computed(() => {
  const view = props.report
  if (!view || passage.value) return undefined
  const swap = { industry: 'direct', food: 'foodLand', oil: 'oilLine', lng: 'gasLine' } as const
  const product = reserveKind(filter.value)
  if (product !== 'industry' && product !== 'food' && product !== 'oil' && product !== 'lng') return undefined
  const kind = inland.value ? product : swap[product]
  const count = kind === 'foodLand' ? view.foodLand?.count : kind === 'direct' ? view.direct.count : isPipeline(kind) ? view.pipelines?.[kind]?.count
    : view.totals.find(t => t.traffic === kind)?.count
  return count ? { kind, count, text: inland.value ? 'By sea' : cargoNames[kind] } : undefined
})
function switchMode() {
  if (!otherMode.value) return
  alerts.value = false
  filter.value = otherMode.value.kind
}
const direction = ref<FreightDirection | 'all'>('all')
const directions = { imports: 'Imports', exports: 'Exports', transit: 'Transit', domestic: 'Domestic' } as const
const seaTotals = computed(() => {
  const source = passage.value ? props.report?.through[passage.value] : props.report?.totals
  return source?.filter(item => filter.value === 'all' || filter.value === item.traffic) ?? []
})
const available = computed(() => (Object.keys(directions) as FreightDirection[])
  .filter(key => seaTotals.value.some(row => row.directions?.[key]?.count)))
const seaLabel = computed(() => {
  const side = available.value.length === 1 ? available.value[0] : direction.value
  return !side || side === 'all' ? 'By sea' : { imports: 'Imports by sea', exports: 'Exports by sea',
    transit: 'Transit by sea', domestic: 'Domestic shipping' }[side]
})
function matches(l: FreightLane) {
  const id = props.report?.country
  if (!id || direction.value === 'all') return true
  const side = l.buyer === id ? l.seller === id ? 'domestic' : 'imports' : l.seller === id ? 'exports' : 'transit'
  return side === direction.value
}
const total = computed(() => {
  if (inland.value && props.report) {
    const { count, valueUsd } = foodLand.value ? { count: foodLand.value.count, valueUsd: 0 }
      : pipeline.value ?? props.report.direct
    return { count, sent: valueUsd, arrived: valueUsd, afloat: 0, waiting: 0, held: 0, diverted: 0 }
  }
  const side = direction.value
  const rows = side === 'all' ? seaTotals.value
    : seaTotals.value.flatMap(row => row.directions?.[side] ?? [])
  const sum = (field: 'count' | 'sent' | 'arrived' | 'afloat' | 'waiting' | 'held' | 'diverted') =>
    rows.reduce((v, t) => v + t[field], 0)
  return { count: sum('count'), sent: sum('sent'), arrived: sum('arrived'), afloat: sum('afloat'),
    waiting: sum('waiting'), held: sum('held'), diverted: sum('diverted') }
})
const restrictions = computed(() => inland.value ? [] :
  props.report?.passages.filter(p => tab.value === 'passages' || p.waitDays >= 1 || p.restrictedShare > 0 || p.id === passage.value) ?? [])
const focusPassage = computed(() => restrictions.value.find(p => p.id === passage.value))
const laneIndex = computed(() => {
  const slowed = new Set(restrictions.value.filter(p => p.waitDays >= 1 || !p.available).map(p => p.id))
  return (props.report?.lanes ?? []).filter(l => matches(l) && (!passage.value || l.via.includes(passage.value)))
    .map(l => l.via.some(name => slowed.has(name)) ? { ...l, slowed: true } : l)
})
const lanes = computed(() => inland.value && props.report
  ? neighbors(props.report, filter.value) : ranked(laneIndex.value, filter.value, alerts.value))
const active = computed(() => lanes.value.find(l => laneId(l) === selected.value))
const localCover = computed(() => {
  const end = active.value?.regional
  return end && (end.destinationDays ?? props.report?.foodDays?.[end.to])
})
// Transit terminals are not necessarily in either trading country. Compare
// stocks of the same commodity at both ends and show a domestic balance once.
const partners = computed(() => {
  const lane = active.value
  if (!lane) return []
  const ids = lane.seller === lane.buyer ? [lane.buyer] : [lane.buyer, lane.seller]
  return ids.flatMap(id => {
    const stock = props.report?.reserves.find(r => r.country === id)
    const cover = stock && coverFor(stock, lane.traffic)
    return cover == null ? [] : [{ id, kind: lane.traffic, cover, buyer: id === lane.buyer }]
  })
})
function showStocks(id: string, kind: FreightFilter) {
  if (filter.value === 'all' || filter.value === 'energy') filter.value = kind
  alerts.value = false
  passage.value = requestedFocus = selected.value = ''
  tab.value = 'stocks'
  if (id !== props.report?.country) emit('select', id, country(id))
}
const locations = computed(() => active.value && !active.value.direct ? [ports.value.get(active.value.from), ports.value.get(active.value.to)]
  .filter((p): p is FreightPort => !!p) : [])
const capacity = computed(() => props.report?.passages.slice().sort((a, b) =>
  b.restrictedShare - a.restrictedShare || b.used / b.capacity - a.used / a.capacity) ?? [])
const reserves = computed(() => {
  const kind = filter.value === 'all' || filter.value === 'energy' ? 'industry' : filter.value
  return (props.report?.reserves ?? []).flatMap(row => {
    const value = coverFor(row, kind)
    return value == null ? [] : [{ country: row.country, days: value }]
  }).sort((a, b) => a.days - b.days)
})
const stocks = computed(() => props.report?.inputs)
const commodity = computed(() => reserveKind(filter.value))
const movement = computed(() => commodity.value === 'all' ? undefined : props.report?.movements?.[commodity.value])
const warehouses = computed(() => commodity.value === 'food' && props.report?.foodDays
  ? Object.entries(props.report.foodDays).sort((a, b) => a[1] - b[1]) : [])
const warehouseFocus = computed(() => {
  const id = warehouse.value
  const cover = props.report?.foodDays?.[id]
  const at = id && anchor(id)
  if (commodity.value !== 'food' || cover == null || !at || tab.value !== 'stocks') return
  return { id, at, label: localTerritory(id) + ' · ' + days(cover) }
})
// Keep the basemap's own labels for places without a focused marker.
const coveredNames = computed(() => {
  const lane = active.value
  if (lane?.direct) return [lane.from, ...(lane.pipe ? lane.via : []), lane.to]
  return warehouseFocus.value ? [warehouseFocus.value.id] : []
})
const quantity = numberFormat({ maximumFractionDigits: 2 }).format
const units = (amount: number) => amount > 0 && amount < .005 ? '< ' + quantity(.01) : quantity(amount)
const reserveLabels = computed(() => coverLabels(filter.value))
const stockColor = (value: number, kind = filter.value) => reserveColors[coverBounds(kind).filter(b => value >= b - 1e-10).length]
const corridor = (l: DisplayLane) => l.regional ? localTerritory(l.from) + ' → ' + localTerritory(l.to) : l.direct ? country(l.seller) + ' → ' + country(l.buyer) :
  port(l.from) + ' → ' + port(l.to)
const note = (l: DisplayLane) => corridor(l) + ' · ' + t(cargoNames[l.pipe ? filter.value : l.traffic]) + ' · ' +
  (l.regional ? t('Food units') + ' ' + units(l.regional.units) : l.pipe ? energy(l.pipe.volume) : l.direct ? cash(l.sent) : l.waiting ? t('Waiting in transit') + ' ' + cash(l.waiting) : l.held ? t('Awaiting dispatch') + ' ' + cash(l.held) :
    l.afloat ? t('In transit') + ' ' + cash(l.afloat) : t('Discharged') + ' ' + cash(l.arrived))

const tier = () => props.map.getZoom() < 2.8 ? 0 : props.map.getZoom() < 4.5 ? 1 : 2
const detail = ref(tier())
const bounds = shallowRef(detail.value ? props.map.getBounds() : undefined)
function moved() {
  detail.value = tier()
  bounds.value = detail.value ? props.map.getBounds() : undefined
}
function nearby(l: DisplayLane) {
  const box = bounds.value
  if (!box) return false
  const contains = (p?: Point) => !!p && box.contains(p)
  if (l.regional) return contains(anchor(l.from)) || contains(anchor(l.to))
  if (l.journey?.regions.length) return l.journey.regions.some(id => contains(anchor(id)))
  if (l.direct) return contains(anchor(l.seller)) || contains(anchor(l.buyer)) || l.via.some(id => contains(anchor(id)))
  const a = ports.value.get(l.from), b = ports.value.get(l.to)
  return contains(a && point(a)) || contains(b && point(b)) || l.via.some(id => contains(passages[id]))
}
const visible = computed<DisplayLane[]>(previous => {
  const count = detail.value === 2 ? 110 : detail.value === 1 ? 46 : 20
  const limit = prefs.saver ? Math.ceil(count * .65) : count
  const top = sampleLanes(lanes.value, limit, detail.value ? nearby : undefined)
  if (active.value && !top.includes(active.value)) {
    if (top.length === limit) top.pop()
    top.unshift(active.value)
  }
  return previous?.length === top.length && top.every((row, i) => row === previous[i]) ? previous : top
})
const markedPassage = computed(() => restrictions.value.some(p =>
  p.id === passage.value || (!props.report?.country && filter.value === 'all') || visible.value.some(l => l.via.includes(p.id))))
const point = (p: FreightPort): Point => [p.longitude, p.latitude]
let worker: Worker | undefined
let revision = 0
let mounted = false
let requestedFocus = ''
function anchor(id: string): Point | undefined {
  const entry = props.atlas.get(id)
  const c = entry?.region ?? entry?.country
  return c && [c.longitude, c.latitude]
}
const names = { port, country, region: localTerritory, passage: passageName }
function render() {
  if (!mounted) return
  drawFreight(props.map, visible.value, courses.value, ports.value, selected.value, prefs.theme !== 'light',
    anchor, !!props.report?.country || filter.value !== 'all', restrictions.value, passage.value, portFocus.value, names, warehouseFocus.value)
}
function prepare() {
  if (!mounted) return
  revision++
  const cached = courses.value
  const next = new Map<string, Point[]>()
  const paths: [string, Sailing][] = []
  for (const lane of visible.value) {
    const id = laneId(lane)
    if (lane.direct) {
      let stops = lane.regional ? [anchor(lane.from), anchor(lane.to)] : lane.journey?.regions.map(anchor)
      if (!stops?.length || stops.some(p => !p)) stops = [lane.seller, ...lane.via, lane.buyer].map(anchor)
      if (stops.every(p => p !== undefined)) {
        const path = [stops[0]!]
        for (let i = 1; i < stops.length; i++) path.push(...borderLink(stops[i - 1]!, stops[i]!).slice(1))
        next.set(id, path)
      }
      continue
    }
    const a = ports.value.get(lane.from), b = ports.value.get(lane.to)
    if (!a || !b) continue
    const saved = cached.get(id)
    if (saved) next.set(id, saved)
    else paths.push([id, { from: point(a), to: point(b), via: [...lane.via], turn: lane.turn }])
  }
  courses.value = next
  pending.value = paths.length > 0 && !failed.value
  if (paths.length && !failed.value) {
    if (!worker) {
      worker = new Worker(new URL('./freight-worker.ts', import.meta.url), { type: 'module' })
      worker.onmessage = ({ data }: MessageEvent<{ revision: number; courses: [string, Point[]][] }>) => {
        if (revision !== data.revision || !mounted) return
        courses.value = new Map([...courses.value, ...data.courses])
        pending.value = false
        render()
        if (requestedFocus) focus(requestedFocus)
      }
      worker.onerror = () => {
        failed.value = true
        pending.value = false
        worker?.terminate()
        worker = undefined
      }
    }
    worker.postMessage({ revision, paths })
  }
  render()
}
function focus(id: string) {
  const path = courses.value.get(id)
  if (!path?.length) { requestedFocus = id; return }
  requestedFocus = ''
  const line = [...path]
  const lane = active.value
  if (lane && !lane.direct) {
    const a = anchor(lane.seller), b = anchor(lane.buyer)
    if (a && lane.seller !== ports.value.get(lane.from)?.country) line.unshift(a)
    if (b && lane.buyer !== ports.value.get(lane.to)?.country) line.push(b)
  }
  let west = line[0]![0], east = west, south = line[0]![1], north = south, last = west
  for (const [x, y] of line) {
    last += (x - last + 540) % 360 - 180
    west = Math.min(west, last)
    east = Math.max(east, last)
    south = Math.min(south, y)
    north = Math.max(north, y)
  }
  const frame = props.map.getCanvas().getBoundingClientRect()
  const shell = panel.value?.closest('.shell')
  const inspector = shell?.querySelector('.inspector')?.getBoundingClientRect()
  const card = panel.value?.getBoundingClientRect()
  const toolbar = shell?.querySelector('.map-toolbar')?.getBoundingClientRect()
  const lower = shell?.querySelector('.lower')?.getBoundingClientRect()
  const docked = inspector?.width && !shell?.classList.contains('inspector-modal') ? frame.right - inspector.left : 0
  // Include space for two lines and half of a 10 em endpoint name. The
  // country inspector and the freight panel are outside MapLibre collisions.
  const margin = Math.min(82, frame.width * .17)
  const top = Math.min(Math.max(100, (toolbar?.bottom ?? 0) - frame.top + 52), frame.height * .38)
  const right = Math.min(docked + (lane?.direct && frame.width > 850 ? 118 : margin), frame.width * .68)
  const leftEdge = Math.min(frame.width - right - 64, frame.width > 750 ? 92 : margin)
  const beside = card ? card.right - frame.left + margin : leftEdge
  const below = lower?.top ? frame.bottom - lower.top + 52 : 76
  const above = Math.min(card ? frame.bottom - card.top + 52 : below, frame.height - top - 80)
  // Fit to whichever free rectangle gives the route more room. Compare
  // longitude to projected Mercator height so vertical lanes can use the side.
  const projected = (lat: number) => Math.asinh(Math.tan(lat * Math.PI / 180)) * 180 / Math.PI
  const size = (l: number, b: number) => Math.min((frame.width - l - right) / Math.max(.001, east - west),
    (frame.height - top - b) / Math.max(.001, projected(north) - projected(south)))
  const room = frame.width - beside - right > 180 && size(beside, below) > size(leftEdge, above)
  const left = room ? beside : leftEdge, bottom = room ? below : above
  props.map.fitBounds([[west, south], [east, north]], { maxZoom: 7.5,
    padding: { left, right, top, bottom }, duration: motionLimited.value ? 0 : 400 })
}
function hit(at: MapMouseEvent['point']) {
  if (!mounted || (!visible.value.length && !restrictions.value.length && !portFocus.value && !warehouseFocus.value)) return
  const { x, y } = at
  const match = props.map.queryRenderedFeatures([[x - 3, y - 3], [x + 3, y + 3]], { layers: freightHits })[0]
  if (!match) return
  if (match.properties.warehouse && warehouseFocus.value)
    return { warehouse: warehouseFocus.value, title: warehouseFocus.value.label }
  if (match.properties.harbor && portFocus.value) {
    const p = portFocus.value
    return { harbor: p, title: localPlace(p.name) + ' · ' + (p.closed ? t('Closed') : percent(p.load)) }
  }
  if (match.properties.passage) {
    const p = restrictions.value.find(p => p.id === match.properties.passage)
    if (p) return { passage: p.id, title: passageName(p.id) + ' · ' +
      (p.available ? percent(p.used / p.available) + ' · ' + days(p.waitDays) : t('Closed')) }
  }
  const lane = visible.value.find(l => laneId(l) === match.properties.id)
  if (!lane) return
  const p = ports.value.get(match.properties.port)
  return { lane, title: p ? localPlace(p.name) + ' · ' + t('Port utilization') + ' ' + percent(p.load) : note(lane) }
}
function selectAt(at: MapMouseEvent['point']) {
  const picked = hit(at)
  if (!picked) return false
  if (picked.warehouse) locate(picked.warehouse.at, 6)
  else if (picked.harbor) locatePort(picked.harbor)
  else if (picked.lane) select(picked.lane)
  else openPassage(picked.passage)
  return true
}
function openPassage(id: string) {
  if (inland.value) filter.value = 'all'
  alerts.value = false
  selected.value = requestedFocus = ''
  passage.value = id
  collapsed.value = false
  tab.value = 'routes'
}
function warehouseToggled(event: Event) {
  if (!(event.currentTarget as HTMLDetailsElement).open) warehouse.value = ''
}
function locateWarehouse(id: string) {
  warehouse.value = id
  locate(anchor(id), 6)
}
function locatePort(p: FreightPort) {
  terminal.value = p.id
  locate(point(p), 6)
}
function locate(at: Point | undefined, minZoom = 4) {
  if (!at) return
  const width = props.map.getCanvas().clientWidth
  const inspector = panel.value?.closest('.shell')?.querySelector('.inspector')?.getBoundingClientRect()
  const docked = inspector?.width && inspector.width < width * .8 ? inspector.width : 0
  const left = width - docked > 750 ? panel.value?.getBoundingClientRect().right ?? 340 : 0
  props.map.easeTo({ center: at, zoom: Math.max(minZoom, Math.min(7, props.map.getZoom())),
    offset: [(left - docked) / 2, left ? 0 : -Math.min(180, props.map.getCanvas().clientHeight * .18)],
    duration: motionLimited.value ? 0 : 360 })
}
function select(lane: DisplayLane) {
  selected.value = laneId(lane)
  collapsed.value = false
  requestedFocus = ''
  tab.value = ''
}
defineExpose({ hit, selectAt, coveredNames })
function openRoutes() {
  if (tab.value !== 'routes' && total.value.count === 0 && otherMode.value) switchMode()
  switchTab('routes')
}
function switchTab(name: typeof tab.value) {
  selected.value = ''
  requestedFocus = ''
  tab.value = tab.value === name ? '' : name
}
watch([filter, () => props.report?.country], () => { direction.value = 'all' })
watch(available, options => {
  if (options.length < 2 || direction.value !== 'all' && !options.includes(direction.value)) direction.value = 'all'
})
watch([filter, direction, alerts, () => props.report?.country], () => {
  if (inland.value) passage.value = ''
  requestedFocus = selected.value = ''
})
watch(() => props.report, report => {
  if (!active.value) requestedFocus = selected.value = ''
  if (report && !types.value.includes(filter.value)) filter.value = 'all'
  if (report && passage.value && !focusPassage.value) passage.value = ''
})
watch([visible, ports], prepare)
watch([() => props.report?.country, tab, selected, filter, passage], () => { terminal.value = warehouse.value = '' })
watch([selected, restrictions, passage, portFocus, warehouseFocus, () => prefs.theme, () => prefs.language], render)
onMounted(() => {
  installFreight(props.map)
  mounted = true
  props.map.on('moveend', moved)
  prepare()
})
onBeforeUnmount(() => {
  mounted = false
  worker?.terminate()
  props.map.off('moveend', moved)
  if (props.map.getStyle()) removeFreight(props.map)
})
</script>

<template>
  <section ref="panel" class="freight" :class="{ collapsed }" :aria-label="t('Supply chains')" :aria-busy="pending || !!loading">
    <header>
      <button class="headline" :aria-expanded="!collapsed" @click="collapsed=!collapsed">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
          <path d="M3 12l9-3 9 3-3 6H6zM7 11V5h10v6M12 9v9m0-16v3M2 21h20" />
        </svg>
        <span>{{ t('Supply chains') }}</span>
        <span v-if="report" class="period">{{ periodLabel(report.month) }}</span>
        <span aria-hidden="true">{{ collapsed ? '+' : '−' }}</span>
      </button>
      <button class="close" :aria-label="t('Hide supply chains')" @click="$emit('close')">×</button>
    </header>
    <template v-if="!collapsed">
      <p v-if="!report" role="status">{{ loading ? t('Loading data…') : t('Freight is recorded at the first monthly close.') }}</p>
      <template v-else>
        <div class="scope">
          <button
            v-if="report.country" type="button" class="scope-back" :title="t('All countries')"
            :aria-label="t('All countries')" @click="$emit('select','','')"
          >
            <span aria-hidden="true">←</span> <b>{{ country(report.country) }}</b>
          </button>
          <b v-else>{{ t('World') }}</b>
          <select v-model="filter" :aria-label="t('Cargo type')">
            <option v-for="kind in types" :key="kind" :value="kind">{{ t(cargoNames[kind]) }}</option>
          </select>
        </div>
        <div v-if="filter !== 'all' && filter !== 'energy'" class="scale">
          <span>{{ t('Days of cover') }}<b v-if="selectedCover"> · {{ coverFor(selectedCover,filter) == null ? '—' : n(coverFor(selectedCover,filter)!) }}</b></span>
          <span v-for="(label,i) in reserveLabels" :key="label" :style="{ borderColor: reserveColors[i] }">{{ label }}</span>
        </div>
        <p v-if="report.country && warehouses.length && detail >= 2" class="local-key">
          {{ t('Regional stocks') }} · {{ country(report.country) }}
        </p>
        <div v-if="active" class="detail">
          <button type="button" class="back" @click="switchTab('routes')">← {{ t('Routes') }}</button>
          <h3>{{ corridor(active) }}</h3>
          <template v-if="active.pipe">
            <p>{{ t(cargoNames[filter]) }} · <b>{{ energy(active.pipe.volume) }}</b> · {{ cash(active.sent) }}</p>
            <p v-if="active.via.length" class="via">{{ t('Transit') }} · {{ active.via.map(country).join(' → ') }}</p>
            <template v-if="active.pipe.peak">
              <h3>{{ t('Busiest section') }}</h3>
              <div class="row">
                <span>{{ country(active.pipe.peak.from) }} → {{ country(active.pipe.peak.to) }}
                  <small>{{ energy(active.pipe.peak.used) }} / {{ energy(active.pipe.peak.capacity) }}</small>
                </span>
                <b :class="{warn:stressed(active)}">{{ percent(active.pipe.peak.used/active.pipe.peak.capacity) }}</b>
              </div>
              <p class="hint">{{ t('Section use includes all suppliers and both directions.') }}</p>
            </template>
          </template>
          <template v-else-if="active.regional">
            <p>{{ active.seller === active.buyer ? country(active.seller) : country(active.seller) + ' → ' + country(active.buyer) }}</p>
            <div class="row">{{ t('Food units') }} <b>{{ units(active.regional.units) }}</b></div>
            <div v-if="active.regional.capacity" class="row">
              {{ t('Route capacity used') }}
              <b>{{ percent(active.regional.units / active.regional.capacity) }}</b>
            </div>
            <div v-if="localCover != null" class="row local-cover">
              <span>{{ t('Food stock') }} · {{ localTerritory(active.to) }}</span>
              <b class="value" :style="{borderColor:stockColor(localCover,'food')}">{{ days(localCover) }}</b>
            </div>
            <p class="hint">{{ t('Schematic routes between regions.') }}</p>
          </template>
          <template v-else-if="active.direct">
            <p>{{ t('Industrial inputs') }} · <b>{{ cash(active.sent) }}</b></p>
            <p v-if="active.journey" class="duration">
              {{ t('Journey') }} · {{ n(Math.round(active.journey.distanceKm)) }} km · {{ days(active.journey.days) }}
            </p>
            <p v-if="active.via.length" class="via">{{ t('Transit') }} · {{ active.via.map(country).join(' → ') }}</p>
          </template>
          <p v-else>{{ country(active.seller) }} → {{ country(active.buyer) }} · {{ t(cargoNames[active.traffic]) }}</p>
          <div v-if="!active.direct" class="strip">
            <span>{{ t('Dispatched') }}<b>{{ cash(active.sent) }}</b></span>
            <span>{{ t('In transit') }}<b>{{ cash(active.afloat) }}</b></span>
            <span>{{ t('Discharged') }}<b>{{ cash(active.arrived) }}</b></span>
          </div>
          <div v-if="active.afloat" class="voyage">
            <span>{{ t('Voyage progress') }}</span>
            <progress :value="active.progress ?? 0" max="1" :aria-label="t('Voyage progress')" />
            <b>{{ percent(active.progress ?? 0) }}</b>
          </div>
          <p v-if="active.afloat && active.sailingDays" class="hint">{{ t('Average sailing time so far') }} · {{ days(active.sailingDays) }}</p>
          <p v-if="!active.direct && active.via.length" class="via">{{ active.via.map(passageName).join(' · ') }}</p>
          <p v-for="p in restrictions.filter(p => active?.via.includes(p.id) && p.waitDays >= 1)" :key="p.id" class="warn">
            {{ passageName(p.id) }} · {{ t('Waiting time') }} · {{ days(p.waitDays) }}
          </p>
          <p v-if="active.diverted" class="via">{{ t('Rerouted') }}</p>
          <p v-if="active.held" class="warn">{{ t('Awaiting dispatch') }} · {{ cash(active.held) }}</p>
          <p v-if="active.waiting" class="warn">{{ t('Waiting in transit') }} · {{ cash(active.waiting) }} · {{ days(active.waitDays ?? 0) }}</p>
          <button
            v-for="partner in partners" :key="partner.id" type="button" class="row partner"
            :class="partner.buyer ? 'receiver' : 'sender'" @click="showStocks(partner.id, partner.kind)"
          >
            <span>{{ t(partner.buyer ? 'Stock at destination' : 'Stock at supplier') }} · {{ country(partner.id) }} <span aria-hidden="true">→</span></span>
            <b class="value" :style="{borderColor:stockColor(partner.cover,partner.kind)}">{{ days(partner.cover) }}</b>
          </button>
          <FreightPortRow
            v-for="p in locations" :key="p.id" :port="p" :country="country(p.country)" :marked="terminal===p.id"
            @click="locatePort(p)"
          />
          <p v-if="locations.length" class="hint">{{ t('Port utilization') }} · {{ t('Share of monthly capacity used') }}</p>
          <button class="link" @click="focus(selected)">{{ t('Fit route to map') }}</button>
          <button class="link" @click="selected=''; requestedFocus=''">{{ t('Clear selection') }}</button>
        </div>
        <template v-else>
          <template v-if="tab !== 'stocks'">
            <div v-if="available.length > 1" role="group" :aria-label="t('Sea freight direction')" class="directions">
              <button type="button" :aria-pressed="direction==='all'" @click="direction='all'">{{ t('All by sea') }}</button>
              <button v-for="key in available" :key="key" type="button" :aria-pressed="direction===key" @click="direction=key">
                {{ t(directions[key]) }}
              </button>
            </div>
            <template v-if="pipeline">
              <div v-if="pipeline.local" class="strip">
                <span>{{ t('Imports') }}<b>{{ energy(pipeline.local.imports) }}</b></span>
                <span>{{ t('Exports') }}<b>{{ energy(pipeline.local.exports) }}</b></span>
                <span>{{ t('Transit') }}<b>{{ energy(pipeline.local.transit) }}</b></span>
              </div>
              <div v-else class="strip">
                <span>{{ t('Delivered') }}<b>{{ energy(pipeline.volume) }}</b></span>
                <span>{{ t('Value') }}<b>{{ cash(pipeline.valueUsd) }}</b></span>
                <span>{{ t('Busy routes') }}<b>{{ pipeline.busy }} / {{ pipeline.count }}</b></span>
              </div>
            </template>
            <div v-else-if="foodLand" class="strip">
              <template v-if="report.country">
                <span>{{ t('Imports') }}<b>{{ units(foodLand.imports ?? 0) }}</b></span>
                <span>{{ t('Exports') }}<b>{{ units(foodLand.exports ?? 0) }}</b></span>
              </template>
              <span v-else>{{ t('Cross-border') }}<b>{{ units(foodLand.units - foodLand.domestic) }}</b></span>
              <span>{{ t('Domestic') }}<b>{{ units(foodLand.domestic) }}</b></span>
            </div>
            <template v-else-if="inland">
              <div v-if="report.direct.local" class="strip">
                <span>{{ t('Imports') }}<b>{{ cash(report.direct.local.imports) }}</b></span>
                <span>{{ t('Exports') }}<b>{{ cash(report.direct.local.exports) }}</b></span>
                <span>{{ t('Transit') }}<b>{{ cash(report.direct.local.transit) }}</b></span>
              </div>
              <div class="strip land-total">
                <span v-if="!report.direct.local">{{ t('Industrial inputs') }}<b>{{ cash(total.sent) }}</b></span>
                <span>{{ t('Industrial deliveries by land and river, excluding sea freight.') }}</span>
              </div>
            </template>
            <div v-else class="strip">
              <span>{{ t('Dispatched') }}<b>{{ cash(total.sent) }}</b></span>
              <span>{{ t('In transit') }}<b>{{ cash(total.afloat) }}</b></span>
              <span>{{ t('Discharged') }}<b>{{ cash(total.arrived) }}</b></span>
            </div>
            <div v-if="total.held || total.waiting" class="queue">
              <span v-if="total.held">{{ t('Awaiting dispatch') }} <b>{{ cash(total.held) }}</b></span>
              <span v-if="total.waiting">{{ t('Waiting in transit') }} <b>{{ cash(total.waiting) }}</b></span>
            </div>
            <div class="key">
              <template v-if="pipeline">
                <span><i class="lane" />{{ t('Volume') }}</span>
                <span><i class="delay pipe" />{{ t('Section at 85% or more') }}</span>
                <span>{{ t('Schematic routes') }}</span>
              </template>
              <span v-else-if="foodLand">{{ t('Food units') }} · {{ units(foodLand.units) }}</span>
              <template v-else-if="!inland">
                <span><i class="lane" />{{ t(seaLabel) }}</span>
                <span><i class="load" />{{ t('Cargo') }}</span>
                <span><i class="via-icon" />{{ t('Detour') }}</span>
                <span><i class="delay" />{{ t('Delay') }}</span>
                <span v-if="markedPassage"><i class="ring" />{{ t('Passage') }}</span>
              </template>
              <span v-if="!pipeline && (inland || report.country)"><i class="land" />{{ t('Inland link') }}</span>
            </div>
          </template>
          <div v-if="focusPassage" class="passage">
            <button type="button" class="link" :title="t('Locate on map')" @click="locate(passages[passage])">
              {{ passageName(focusPassage.id) }}
            </button>
            <b>{{ focusPassage.available ? percent(focusPassage.used / focusPassage.available) + ' · ' + days(focusPassage.waitDays) : t('Closed') }}</b>
            <button type="button" class="link" :aria-label="t('Clear passage filter')" @click="passage=''">×</button>
          </div>
          <div class="links">
            <button type="button" :aria-pressed="tab==='routes'" @click="openRoutes">
              {{ t('Routes') }} <b>{{ tab !== 'routes' && !total.count && otherMode ? otherMode.count : total.count }}</b>
            </button>
            <button type="button" :aria-pressed="tab==='stocks'" @click="switchTab('stocks')">{{ t('Reserves') }}</button>
            <button type="button" :aria-pressed="tab==='passages'" @click="switchTab('passages')">{{ t('Sea passages') }}</button>
            <button type="button" :aria-pressed="tab==='ports'" @click="switchTab('ports')">{{ t('Ports') }}</button>
          </div>
          <div v-if="tab==='routes'" class="drawer">
            <PassageDetail v-if="focusPassage?.channel" :key="focusPassage.id" :channel="focusPassage.channel" :country="country" :focus="report.country" />
            <button v-if="otherMode" type="button" class="link mode" @click="switchMode">
              {{ t(otherMode.text) }} · {{ t('Routes') }} {{ otherMode.count }} <span aria-hidden="true">→</span>
            </button>
            <label v-if="!inland"><input v-model="alerts" type="checkbox"> {{ t('Only delays and detours') }}</label>
            <p class="hint">{{ t(foodLand ? 'Main routes by food units' : pipeline ? 'Main routes by delivered energy' : 'Main routes by cargo value') }} · {{ lanes.length }} / {{ total.count }}</p>
            <button v-for="l in lanes" :key="laneId(l)" class="row" :title="note(l)" @click="select(l)">
              <span>
                {{ corridor(l) }}
                <small v-if="l.pipe?.peak">
                  {{ t('Busiest section') }} · <strong :class="{warn:stressed(l)}">{{ percent(l.pipe.peak.used/l.pipe.peak.capacity) }}</strong>
                </small>
                <small v-else-if="l.regional">{{ l.seller === l.buyer ? country(l.seller) : country(l.seller) + ' → ' + country(l.buyer) }}</small>
                <small v-else-if="l.direct && l.via.length">{{ t('Transit') }} · {{ l.via.map(country).join(' → ') }}</small>
                <small v-else-if="!l.direct">{{ t(cargoNames[l.traffic]) }} · {{ l.waiting ? t('Waiting in transit') : l.held ? t('Awaiting dispatch') : l.slowed ? t('Delay') : l.diverted ? t('Rerouted') : l.afloat ? t('In transit') : t('Discharged') }}</small>
              </span>
              <b>{{ l.regional ? units(l.regional.units) : l.pipe ? energy(l.pipe.volume) : cash(l.waiting || l.held || l.afloat || l.arrived) }}</b>
            </button>
            <p v-if="!lanes.length">{{ t('No matching routes this month.') }}</p>
          </div>
          <div v-if="tab==='stocks'" :key="report.country || 'world'" class="drawer">
            <p class="hint">{{ t('Stock on hand at the last rate of use. Cargo at sea is excluded.') }}</p>
            <template v-if="selectedCover">
              <button
                v-for="kind in types.filter(key => key !== 'all' && key !== 'energy' && key !== 'direct' && key !== 'foodLand' && !isPipeline(key))" :key="kind"
                type="button" class="row commodity" :aria-pressed="reserveKind(filter) === kind" @click="filter=kind"
              >
                <span>{{ t(kind === 'lng' ? 'Natural gas' : cargoNames[kind]) }}</span>
                <b v-if="coverFor(selectedCover,kind) != null" class="value" :style="{borderColor:stockColor(coverFor(selectedCover,kind)!, kind)}">
                  {{ days(coverFor(selectedCover,kind)!) }}
                </b>
                <b v-else>—</b>
              </button>
              <template v-if="movement">
                <h3>{{ t(reserveLabel(filter)) }} · {{ commodity === 'food' ? t('Food units') : 'TWh' }}</h3>
                <div v-if="movement.demand" class="row">{{ t('Demand covered') }} <b>{{ percent(movement.used / movement.demand) }}</b></div>
                <div v-if="movement.target != null" class="row">{{ t('Stock target') }} <b>{{ units(movement.target) }}</b></div>
                <div v-if="movement.released" class="row">{{ t('Reserve released') }} <b>{{ units(movement.released) }}</b></div>
                <div class="row">{{ t('In transit') }} <b>{{ units(movement.inTransit) }}</b></div>
                <div v-if="movement.aidInTransit" class="row">{{ t('Aid in transit') }} <b>{{ units(movement.aidInTransit) }}</b></div>
                <details :key="commodity" class="balance physical">
                  <summary>{{ t('Stock movements') }} · {{ commodity === 'food' ? t('Food units') : 'TWh' }}</summary>
                  <div v-for="row in physicalLedger(movement,commodity === 'food')" :key="row.label" class="row">
                    {{ t(row.label) }} <b>{{ row.sign }} {{ units(row.amount) }}</b>
                  </div>
                  <p v-if="commodity === 'food'" class="hint">{{ t('Transfers between regions count as both dispatches and receipts.') }}</p>
                  <p v-else class="hint">{{ t('Released reserves come from opening stock.') }}</p>
                  <div class="row">{{ t('Monthly requirement') }} <b>{{ units(movement.demand) }}</b></div>
                  <div v-if="movement.demand - movement.used > 1e-8" class="row warn">
                    {{ t('Unmet demand') }} <b>{{ units(movement.demand - movement.used) }}</b>
                  </div>
                </details>
                <details v-if="warehouses.length" class="balance-regions" @toggle="warehouseToggled">
                  <summary>{{ t('Regional stocks') }} · {{ warehouses.length }}</summary>
                  <button
                    v-for="[id, cover] in warehouses" :key="id" class="row" type="button"
                    :aria-pressed="warehouse === id" :title="t('Show on map')" @click="locateWarehouse(id)"
                  >
                    <span>{{ localTerritory(id) }}</span>
                    <b class="value" :style="{borderColor:stockColor(cover,'food')}">{{ days(cover) }}</b>
                  </button>
                </details>
              </template>
              <template v-else-if="stocks && stocks.demandUsd && (commodity === 'industry' || commodity === 'all' || commodity === 'energy')">
                <h3>{{ t('Industrial inputs') }}</h3>
                <div class="row">{{ t('Stock target') }} <b>{{ days(stocks.targetDays) }}</b></div>
                <div class="row">{{ t('Business inventories') }} <b>{{ cash(stocks.closingUsd - stocks.strategicUsd) }}</b></div>
                <div class="row">{{ t('Strategic reserve') }} <b>{{ cash(stocks.strategicUsd) }}</b></div>
                <div v-if="stocks.releasedUsd" class="row">{{ t('Reserve released') }} <b>{{ cash(stocks.releasedUsd) }}</b></div>
                <div class="row">{{ t('Demand covered') }} <b>{{ percent(Math.min(1, stocks.usedUsd / stocks.demandUsd)) }}</b></div>
                <div v-if="stocks.shortMonths" class="row warn">{{ t('Consecutive months with shortages') }} <b>{{ stocks.shortMonths }}</b></div>
                <details class="balance">
                  <summary>{{ t('Stock movements') }}</summary>
                  <div class="row">{{ t('Opening stock') }} <b>{{ cash(stocks.openingUsd) }}</b></div>
                  <div class="row">{{ t('Received this month') }} <b>+ {{ cash(stocks.arrivedUsd) }}</b></div>
                  <div v-if="stocks.adaptedUsd" class="row">{{ t('Adapted parts received') }} <b>+ {{ cash(stocks.adaptedUsd) }}</b></div>
                  <div class="row">{{ t('Used in production') }} <b>− {{ cash(stocks.usedUsd) }}</b></div>
                  <div class="row">{{ t('Closing stock') }} <b>{{ cash(stocks.closingUsd) }}</b></div>
                  <p class="hint">{{ t('Inbound cargo is counted only after delivery.') }}</p>
                  <div class="row">{{ t('In transit') }} <b>{{ cash(stocks.inTransitUsd) }}</b></div>
                  <div v-if="stocks.adaptingUsd" class="row">{{ t('Parts being adapted') }} <b>{{ cash(stocks.adaptingUsd) }}</b></div>
                  <div class="row">{{ t('Monthly requirement') }} <b>{{ cash(stocks.demandUsd) }}</b></div>
                  <div v-if="stocks.demandUsd - stocks.usedUsd > 1e-8" class="row warn">
                    {{ t('Unmet demand') }} <b>{{ cash(stocks.demandUsd - stocks.usedUsd) }}</b>
                  </div>
                </details>
                <div class="row">{{ t('Delivery reliability') }} <b>{{ percent(stocks.reliability) }}</b></div>
                <button
                  v-if="stocks.mainSupplier" type="button" class="row supplier" :title="t('Stock at supplier')"
                  @click="showStocks(stocks.mainSupplier, 'industry')"
                >
                  <span>{{ t('Main supplier') }}</span>
                  <b>{{ country(stocks.mainSupplier) }} · {{ percent(stocks.mainShare) }} <span aria-hidden="true">→</span></b>
                </button>
                <div v-if="stocks.replacementUsd" class="row">{{ t('Replacement purchases') }} <b>{{ cash(stocks.replacementUsd) }}</b></div>
              </template>
            </template>
            <template v-else>
              <h3>{{ t(reserveLabel(filter)) }}</h3>
              <button
                v-for="stock in reserves" :key="stock.country" class="row" type="button"
                @click="$emit('select',stock.country,country(stock.country))"
              >
                <span>{{ country(stock.country) }}</span>
                <b class="value" :style="{borderColor:stockColor(stock.days)}">{{ days(stock.days) }}</b>
              </button>
            </template>
          </div>
          <div v-if="tab==='ports'" class="drawer">
            <p class="hint">{{ t('Main ports and bottlenecks · all cargo types') }}</p>
            <FreightPortRow
              v-for="p in terminals" :key="p.id" :port="p" :country="country(p.country)" :marked="terminal===p.id"
              @click="locatePort(p)"
            />
            <p v-if="!terminals.length">{{ t('No seaport activity this month.') }}</p>
          </div>
          <div v-if="tab==='passages'" class="drawer">
            <p class="hint">{{ t('Global traffic · capacity used and delays') }}</p>
            <button v-for="p in capacity" :key="p.id" class="row" :title="t('Show routes through this passage')" @click="openPassage(p.id)">
              <span>{{ passageName(p.id) }}
                <small v-if="p.channel">{{ passageCargo(p.used) }}</small>
                <small v-if="report.country && p.channel?.exposure.some(e => e.country === report?.country && e.share >= .5)" class="warn">{{ t('High dependence') }}</small>
                <small v-if="p.restrictedShare > 0">{{ t('Capacity lost') }} · {{ percent(p.restrictedShare) }}</small></span>
              <b :class="{warn:p.restrictedShare>0}">{{ p.available ? percent(p.used/p.available) : t('Closed') }} · {{ days(p.waitDays) }}</b>
            </button>
          </div>
          <p v-if="!inland && alerts && !tab" class="hint">
            {{ t('Only delays and detours') }} <button class="link" @click="alerts=false">{{ t('Show all') }}</button>
          </p>
          <div v-else-if="!total.count && !tab" class="hint">
            {{ t('No matching routes this month.') }}
            <PassageDetail v-if="focusPassage?.channel" :key="focusPassage.id" :channel="focusPassage.channel" :country="country" :focus="report.country" />
            <button v-if="otherMode" type="button" class="link" @click="openRoutes">{{ t(otherMode.text) }} →</button>
          </div>
        </template>
        <p v-if="failed" class="warn">
          {{ t('Route drawing failed.') }}
          <button class="link" @click="failed=false; prepare()">{{ t('Retry') }}</button>
        </p>
      </template>
    </template>
  </section>
</template>

<style scoped>
.freight {
  position:absolute; bottom:var(--lower-height,52px); left:12px; z-index:2;
  width:min(340px, calc(100% - 78px)); max-height:calc(100dvh - var(--panel-top) - var(--lower-height,52px));
  overflow:auto; overscroll-behavior:contain;
  background:var(--panel); color:var(--text); border:1px solid var(--line); box-shadow:var(--shadow);
  font-size:12px; line-height:1.35; font-variant-numeric:tabular-nums;
}
:global(.shell.immersive .freight),:global(.shell.inspector-modal .freight) {visibility:hidden}
:global(.shell:has(.sheet-summon) .freight) {bottom:calc(var(--lower-height,52px) + 60px)}
.freight header {display:flex;align-items:center;background:var(--ink);color:var(--ivory);position:sticky;top:0;z-index:1}
.freight header svg {width:18px;height:18px;color:var(--brass);flex:none}
section.freight header button.headline,section.freight header button.close {
  display:flex;align-items:center;justify-content:center;gap:7px;
  min-height:36px;border:0;border-radius:0;color:inherit;background:transparent;padding:4px 10px;
}
section.freight header button.headline:hover,section.freight header button.close:hover {background:#294753}
.headline {flex:1;font:bold 16px var(--serif);text-align:left}
.headline span:first-of-type {flex:1}
.headline .period {font:12px/1.2 'Segoe UI',sans-serif;color:#d4dedf}
section.freight header button.close {font-size:19px;border-left:1px solid #ffffff3d}
.freight .scope,.freight .row,.freight .links,.freight .strip,.key,.scale,.voyage {
  display:flex;align-items:center;justify-content:space-between;gap:8px;
}
.freight .scope {padding:8px 10px 6px}
.scope b {font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap;font-size:13px}
.freight .scope-back {display:flex;align-items:center;gap:4px;padding:3px 0;min-width:0;background:transparent;color:var(--mint);border:0}
.freight .scope-back:hover b {text-decoration:underline}
section.freight .drawer .balance-regions button[aria-pressed=true],section.freight .drawer .commodity[aria-pressed=true] {color:var(--mint);font-weight:600}
.scope select {font-size:12px;min-width:45%;max-width:62%;min-height:28px;padding:3px 6px}
.directions {display:flex;align-items:stretch;margin:0 10px;gap:4px;flex-wrap:wrap}
section.freight .directions button {
  flex:auto;min-height:28px;padding:2px 3px;color:var(--text);font:inherit;
  background:transparent;border:0;border-bottom:2px solid transparent;border-radius:0
}
section.freight .directions button:hover {background:var(--hover)}
.freight .directions button[aria-pressed=true] {border-bottom-color:var(--mint);color:var(--mint);font-weight:600}
.freight .strip {align-items:stretch;padding:6px 0;margin:0 10px;border-block:1px solid var(--line);gap:0}
.strip span {flex:1;color:var(--muted);font-size:11px}
.strip span+span {padding-left:8px;border-left:1px solid var(--line)}
.strip b {display:block;color:var(--text);font-size:12px;font-weight:600;margin-top:3px}
.land-total span+span {flex:1.55}
.key {flex-wrap:wrap;font-size:11px;color:var(--muted);padding:7px 10px}
.key span {display:flex;align-items:center;gap:4px}
.key i {display:inline-block;width:16px;border-top:3px solid #14576e}
:global(:root[data-theme=dark] .freight .key i.lane) {border-color:#66d5c9}
:global(:root[data-theme=dark] .freight .key .land) {border-color:#edd0a3}
:global(:root[data-theme=dark] .freight .key .delay),:global(:root[data-theme=dark] .freight .key .ring) {border-color:#ff8b6a}
:global(:root[data-theme=dark] .freight .key .via-icon) {border-color:#d8a4fa}
.key .load {width:8px;height:8px;border:1.5px solid var(--ink);background:#ffcb5c;border-radius:50%}
.key .land {border-top:2px dashed #745a3d}
.key .delay {border-top:2px dashed #b83720}
.key .delay.pipe {border-top-style:solid}
.key .ring {border:2px solid #ad451d;border-radius:50%;width:10px;height:10px}
.passage {display:flex;align-items:center;justify-content:space-between;padding:0 10px;gap:6px;border-top:1px solid var(--line)}
.passage b {font-weight:600;white-space:nowrap;margin-left:auto}
section.freight .passage button.link {margin:0;text-align:left}
section.freight .passage button:last-child {width:24px;text-align:right;font-size:18px}
.key .via-icon {border-color:#78419a}
.freight .links {border-top:1px solid var(--line);gap:0}
section.freight .links button {flex:1;min-height:33px;padding:4px 2px;font:inherit;border:0;border-radius:0;background:transparent}
.freight .links button+button {border-left:1px solid var(--line)}
.freight .links button[aria-pressed=true] {box-shadow:inset 0 -2px var(--mint);color:var(--mint);font-weight:600}
.freight .links button:hover,.freight button.row:hover,.freight .link:hover {background:var(--hover)}
.freight button:focus-visible {outline:2px solid var(--mint);outline-offset:-3px}
.freight .scale {gap:4px;padding:0 10px 7px;font-size:11px;color:var(--muted)}
.scale span:not(:first-child) {border-top:5px solid;text-align:center;padding:1px 0 0;flex:1;white-space:nowrap}
.freight .scale:has(b) {flex-wrap:wrap}
.freight .scale:has(b) span:first-child {width:100%}
.scale span:first-child {margin-right:4px}
.drawer {border-top:1px solid var(--line);padding:5px 10px 8px;max-height:min(30vh,310px);overflow:auto;overscroll-behavior:contain}
.drawer label {display:flex;align-items:center;gap:6px;min-height:28px}
section.freight .drawer .mode {display:block;width:100%;margin:0;text-align:left;border-bottom:1px solid var(--line);min-height:28px}
.mode span {float:right}
section.freight .drawer .row,.freight .detail .row {border:0;border-top:1px solid var(--line);border-radius:0;text-align:left;width:100%;padding:5px 0;font:inherit;background:transparent}
.row b {flex:none}
.freight .detail button.partner {color:var(--mint);min-height:32px}
.freight .detail button.partner.receiver {margin-top:5px}
.partner .value {color:var(--text)}
.row.supplier b {flex:0 1 auto;text-align:right;overflow-wrap:anywhere}
.balance summary,.balance-regions summary {border-top:1px solid var(--line);padding:7px 0;color:var(--mint);cursor:pointer;font-weight:600}
.balance[open] {padding-bottom:5px}
.local-key {margin:0 10px 5px;text-align:right}
.row small,.hint,.via,.local-key {color:var(--muted);font-size:11px}
.row small {display:block}
.row .value {padding-right:7px;border-right:6px solid}
.freight p {margin:8px 10px;overflow-wrap:anywhere}
.freight .drawer p,.freight .detail p {margin:4px 0 7px}
.detail {padding:0 10px 8px}
.freight .detail .strip {margin:6px 0}
.freight h3 {font:bold 16px/1.2 var(--serif);margin:7px 0;overflow-wrap:anywhere}
section.freight button.link,section.freight button.back {font-size:12px;font-weight:600;color:var(--mint);background:transparent;padding:4px 0;border:none;margin-right:12px}
.voyage span {font-size:11px;color:var(--muted)}
.voyage progress {flex:1;min-width:0;height:8px;accent-color:var(--ok)}
.warn,.queue {color:var(--bad);font-weight:600}
.queue {padding:6px 10px 0}
.queue span {display:block}
.queue b {float:right}
@media (min-width:761px) and (max-height:960px) {
  .freight:has(.drawer,.detail) {left:64px}
}
@media (max-width:760px), (max-height:690px) {
   .freight {left:8px;width:min(330px,calc(100% - 60px));max-height:min(52dvh,calc(100dvh - var(--panel-top) - var(--lower-height,52px)));font-size:12px}
  .freight .headline {font-size:14px}
  .freight .scope select,.freight .scope-back,.freight .links button,.freight .row,.freight .link {min-height:35px}
  section.freight header button.headline,section.freight header button.close {min-height:39px}
  .drawer {max-height:28vh}
}
@media (max-width:420px) {
  .freight .strip b {font-size:11px}
  .freight .strip span+span {padding-left:4px}
  .key {gap:3px;flex-wrap:wrap}
  .key i {width:10px}
  .freight .scale {flex-wrap:wrap}
  .freight .scale span:first-child {width:100%}
}
</style>
