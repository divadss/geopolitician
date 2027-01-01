<script setup lang="ts">
import { contactLines, deploymentEnd, fieldPaths, frontAxis, groupArmies, intensity, regionInView, sectorLines, unitZoom,
  type FrontLayer, type MapExtent, type Shape } from './map-overlays'
import type { Indicator } from './front-layout'
import { frontLand } from './front-land'
import { frontSurface } from './front-surface'
import { addChevron, addControlPatterns, occupationPattern } from './front-symbols'
import { unitInk } from './unit-colors'
import { colorWeight, tint, inkAdjustments } from './political-palette'
import { adjacent, contrastPalette } from './adjacency'
import { additionalColors, atlasColors, earthFills, politicalFill } from './country-colors'
import FrontMapKey from './FrontMapKey.vue'
import CountryMap from './CountryMap.vue'
import { countryPickKey } from './country-select'
import type { World, FreightView } from './api'
import type { FreightFilter } from './freight-summary'
import { hasAmmunitionReports, type StrategicLocation } from './strategic-map'
import { groupMarkers, ScreenIndex } from './screen-index'
import { RouteSource, routePosition, supplyRoutes } from './map-routes'
import { numberFormat } from './format'
import { czechPlaces, localPlace } from './observer/place-names'
import { prefs, currency, compact, displayCountry, deviceReducedMotion, motionLimited } from './observer/preferences'
import type { MapRow, Theme } from './observer/atlas'
import { t } from './observer/locale'
import { formatValue } from './rankings'
import { indicatorColors, regionOnly } from './map-metrics'
import { supplyLayer } from './campaignReview'
import { inject, computed, defineAsyncComponent, onBeforeUnmount, onMounted, ref, shallowReactive, shallowRef, watch } from 'vue'
import { badgeBatch, badgeLayers, Spacing, symbols, type Badge } from './map-badges'
import { Map as MapLibreMap, NavigationControl, ScaleControl, Marker } from 'maplibre-gl'
import type { LayerSpecification, MapMouseEvent } from 'maplibre-gl'
import type { ExpressionSpecification, FilterSpecification, GeoJSONSource, GeoJSONSourceSpecification, LineLayerSpecification, LngLatBounds, SymbolLayerSpecification } from 'maplibre-gl'
import type { FeatureCollection } from 'geojson'
import 'maplibre-gl/dist/maplibre-gl.css'
import type { AtlasCountry, AtlasRegion, BattleMarker, CivicMarker, CivilTransport, Country, EnergyRoute, HistoricalTransportSite, Journey, MilitaryMarker, PassengerRoute, Constitution, RegionalOccupation, RouteEndpoint, Scenario } from './api'
import { metrics, nationalMetric } from './map-metrics'
import { tiled, vector, detailLayers } from './vector-tiles'
import { detailZoom } from './atlas-tile'
import { flagAsset, mapAsset, territoryPoint, unitIconPath } from './map-assets'
import { siteImage, siteScale, type SiteKind } from './infrastructure-icons'
import { addCivicIcons, addSiteIcons, civicBadge, civicPoints, infrastructureZoom, pointLayers, sitePoints } from './map-points'
import { inlandExits, portPoint, sitePosition, terminalPosition } from './port-points'
import { eventImage } from './event-icons'
import { activitySize, armyBadges, hubLimit, terminalRanks, worldFrame } from './map-scale'
import { capitalPlaces } from './capital-places'
import { labelInset, labelLineHeight, visibleNames } from './map-labels'
import { itinerary, passengerLegs } from './passenger-legs'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'
import type { NuclearReserveMarker } from './api'
import { request } from './api'
import { observerColor, unknownColor } from './observer/perspective'

const FreightMap = defineAsyncComponent(() => import('./FreightMap.vue'))
const freightFilter = defineModel<FreightFilter>('freightFilter', { default: 'all' })
const freightMap = ref<InstanceType<typeof FreightMap>>()
const props = defineProps<{
  freight?: FreightView | null
  freightLoading?: boolean
  theme?: Theme
  recognition?: string
  rows: MapRow[]
  scenario: Scenario
  countries: Country[]
  atlasCountries: AtlasCountry[]
  atlasIndex: ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
  selected: string
  basemap: Basemap
  physicalLayer: PhysicalLayer | ''
  metric: Metric
  level: MapLevel
  opacity: number
  powerRoutes: (EnergyRoute & { mode: string; infrastructure?: boolean; pendingCapacity?: number })[]
  graticule: boolean
  rivers: boolean
  lakes: boolean
  landscapeNames: boolean
  showPlaces: boolean
  politicalBorders: boolean
  politicalNames: boolean
  passengerRoutes: PassengerRoute[]
  showPassengers: boolean
  civilTransport: CivilTransport | null
  showTerminals: boolean
  civicMarkers: CivicMarker[]
  showCivic: boolean
  battleMarkers: BattleMarker[]
  impacts: World['impacts']
  showBattles: boolean
  showFrontControl: boolean
  showFrontUnits: boolean
  frontFrame?: import('./api').FrontFrame
  frontSource?: import('./api').DeploymentSource
  frontLayer: FrontLayer
  journeys: Journey[]
  activeJourney?: string
  regionValues?: Record<string, number | null>
  militaryMarkers: MilitaryMarker[]
  showMilitary: boolean
  showStations: boolean
  showMilitaryPorts: boolean
  showMilitaryAirfields: boolean
  showSeaRegions: boolean
  showAdministration: boolean
  administrationRegions: string[]
  occupations: RegionalOccupation[]
  contestedRegions: string[]
  oppositionRegions: string[]
  openingCountries: AtlasCountry[]
  cessions: import('./state-borders').Transfer[]
  constitution?: Constitution | null
  nuclearReserves: NuclearReserveMarker[]
  strategic?: World['strategic']
  showStrategic: boolean
  showAmmunition: boolean
  showLogistics: boolean
  infrastructureSites: HistoricalTransportSite[]
  focusedInfrastructure: HistoricalTransportSite | undefined
  animateTraffic: boolean
}>()
const waters:[number,number,string,string,number][]=[
  [-151,20,'Pacific Ocean','Tichý oceán',0],[-114,-26,'Pacific Ocean','Tichý oceán',1],
  [-38,33,'North Atlantic','Severní Atlantik',1],[-19,-25,'South Atlantic','Jižní Atlantik',1],
  [78,-22,'Indian Ocean','Indický oceán',1],[65,82,'Arctic Ocean','Severní ledový oceán',1],
  [17,35,'Mediterranean Sea','Středozemní moře',4],[34,43,'Black Sea','Černé moře',5],
  [3,56,'North Sea','Severní moře',5],[19.8,57,'Baltic Sea','Baltské moře',6],
  [113,14,'South China Sea','Jihočínské moře',4],[-74,15,'Caribbean Sea','Karibské moře',4],
  [63,14,'Arabian Sea','Arabské moře',3],[157,-38,'Tasman Sea','Tasmanovo moře',3],
]
const emit = defineEmits<{
  context: [id:string,x:number,y:number]
  recognitionHome: []
  zoom: [value: number]
  preview: [countryId?: string]
  select: [id: string, name: string, click?: MapMouseEvent['point']]
  passenger: [id: string, name: string]
  terminal: [id: string, regionId: string]
  infrastructure: [id: string]
  visibleCivic: [count:number]
  civic: [id: string, regionId: string, name: string]
  battle: [id: string, regionId: string, name: string]
  reviewFront: [id: string, openedOn: string, date: string]
  military: [id: string, name: string]
  diplomacy: [id: string, name: string]
  closeStrategic: []
  closeFreight: []
  fleet: [marker: MilitaryMarker]
  journey: [item: Journey]
  army: [countryId: string, regionId: string, regionName: string]
  sea: [regionId: string, name: string, area: number]
}>()
const container = ref<HTMLDivElement>()
const countryMap = ref<InstanceType<typeof CountryMap>>()
const picking = inject(countryPickKey)!
const hoveredCountry = shallowRef<AtlasCountry>()
const error = ref('')
const zoom = ref(2)
const hover = ref<{ id:string; x:number; y:number }>()
const regionsVisible = computed(() => props.level === 'region' || (props.level === 'auto' && zoom.value >= 4.5))
const detailedTheme = computed(() => regionsVisible.value ? props.theme?.regional : undefined)
const hoverId = computed(() => hover.value?.id)
watch(hoverId, id => emit('preview', id && props.atlasIndex.get(id)?.country.id === id ? id : undefined))
let hoverFrame = 0
let hoverPoint: MapMouseEvent['point'] | undefined
const ownerId = (id: string) => props.atlasIndex.get(id)?.country.id
const profile = computed(()=>{
  if (!hoverId.value) return
  const id = ownerId(hoverId.value) ?? hoverId.value
  const c = props.countries.find(n=>n.id===id)
  if(!c) return
  const r = props.rows.find(n=>n.id===id)
  if (regionOnly(props.metric)) {
    const value = props.regionValues?.[hoverId.value]
    const metric = metrics[props.metric]
    const display = value == null ? '—' : props.metric === 'industryGroup'
      ? t(metric.legend[value] ?? '—') : numberFormat({ maximumFractionDigits: 2 }).format(value)
    return { c, r, value: display, label: metric.label }
  }
  const value = metrics[props.metric].value(c)
  if (props.metric === 'regime' || props.metric === 'form') {
    const title = props.metric === 'form' ? c.form : c.regime
    return { c, r, value: t(title ?? '—'), label: metrics[props.metric].label }
  }
  if (detailedTheme.value) {
    const display = detailedTheme.value.display
    return { c, r, value: display.get(hoverId.value) ?? display.get(id) ?? '—', label: props.theme!.label }
  }
  return { c, r, value:props.theme?.display.get(id) ?? (value==null?'—':Number(value.toFixed(3))),
    label:props.theme?.label ?? metrics[props.metric].label }
})
let map: MapLibreMap | undefined
const FrontUnits = defineAsyncComponent(() => import('./FrontUnits.vue'))
const StrategicOverlay = defineAsyncComponent(() => import('./StrategicOverlay.vue'))
const strategicOverlay = ref<{ refreshLayout(): void; locate(target: StrategicLocation): void }>()
const pendingLocation = shallowRef<StrategicLocation>()
// A jump from a profile may be the first time this optional layer is loaded.
watch([strategicOverlay, pendingLocation], ([overlay, target]) => {
  if (overlay && target) {
    pendingLocation.value = undefined
    overlay.locate(target)
  }
}, { flush: 'post' })
const unitIndicator = ref<Indicator>('fighting')
const frontMap = shallowRef<MapLibreMap>()
const mapFooter = computed(() => frontMap.value?.getContainer().parentElement?.querySelector<HTMLElement>('.map-footer'))
const frontShapes = shallowRef<Shape[]>([])
let fictionalBounds: LngLatBounds | undefined
let ready = false
let labelsVisible = true
type Position = Pick<RouteEndpoint, 'longitude' | 'latitude'>
interface TrafficMarker { marker?: Marker; badge: Badge; from: Position; to: Position; moves: boolean }
const terminalChoices = shallowRef<Badge[]>([])
const routeChoices = shallowRef<Badge[]>([])
const choices = computed(() => [...terminalChoices.value, ...routeChoices.value])
const browsing = ref(false)
const badgeMenu = ref<HTMLDetailsElement>()
const badgeIndex = ref(0)
function openBadgeChoice() {
  const choice = choices.value[badgeIndex.value]
  if (!choice) return
  if (badgeMenu.value) badgeMenu.value.open = false
  activateBadge(choice)
}
function activateBadge(item: Pick<Badge, 'kind' | 'id' | 'name' | 'regionId'>) {
  if (item.kind === 'terminal' && item.regionId) emit('terminal', item.id, item.regionId)
  else if (item.kind === 'passenger') emit('passenger', item.id, item.name)
  else choose(item.id, item.name)
}
let tradeMarkers: TrafficMarker[] = []
let passengerMarkers: TrafficMarker[] = []
let foodMarkers: TrafficMarker[] = []
const terminalMarkers = new Map<string, Marker>()
let civicMarker: Marker | undefined
type BattleGroup = { marker: Marker; entries: BattleMarker[]; language: string }
let battleMapMarkers = new Map<string, BattleGroup>()
let militaryMapMarkers = new Map<string, Marker>()
const unitLabels = new WeakMap<Marker, { item: MilitaryMarker; language: string }>()
let reserveMarkers = new Map<string, Marker>()
let focusedSite: Marker | undefined
let lastSite: HistoricalTransportSite | undefined
let iconsReady = false
let sitesLoaded = false
let tradeFrame = 0
// Use the same subdued palette for the base fill, transfers and occupation stripes.
const atlasColor: ExpressionSpecification = ['to-color', ['get', ['get','color'], ['literal',inkAdjustments]], ['get','color'], '#41565c']
const politicalColor: ExpressionSpecification = props.scenario.map === 'earth'
  ? ['interpolate', ['linear'], colorWeight, 0, ['to-color', tint], 1, atlasColor] : atlasColor

let regionsRequested = false
let landscapeRequested = false
let regionalLakesRequested = false
let placesRequested = false
let seaRegionsRequested = false
let seaRegionsApplied = false
let seaRegionGeometry: FeatureCollection | undefined
const missingColor = unknownColor
const geographicLandColor = '#887d69'
const labelLayers = ['sovereign-labels', 'region-labels', 'country-labels', 'territory-labels']
const detailIds = new Map<string, string>()
const landLayers = ['occupation-fill', 'cession-fill', 'administration-fill', 'regions-fill', 'countries-fill', 'neutral-land']
const pointHits = [...badgeLayers, 'civic', 'civic-cluster', 'infrastructure']
const hitLayers = [...pointHits, 'passenger-links', 'places', ...labelLayers, ...landLayers]
const hitLayersWithoutLabels = [...pointHits, 'passenger-links', ...landLayers]
const riverTiers = [[1, 25, 0], [26, 90, 2.8], [91, 190, 3.8], [191, 320, 4.8], [321, 500, 5.8]] as const
const riverLayers: LineLayerSpecification[] = riverTiers.map(([first, last, minzoom], index) => ({
  id: 'rivers-' + index, type: 'line', source: 'rivers', minzoom,
  filter: ['all', ['>=', ['get', 'rank'], first], ['<=', ['get', 'rank'], last]],
  layout: { 'line-cap': 'round', 'line-join': 'round' },
  paint: {
    'line-color': waterColors.rivers, 'line-opacity': 0.68,
    'line-width': ['interpolate', ['linear'], ['zoom'], 0, 0.55, 2, 0.75, 6, 1.15, 10, 2.4],
  },
}))

// Precomputed place labels already have fitted line breaks. Live names do not.
function balancedName(name:string){
  if(name.length<14 || name.includes('\n'))return name
  const words=name.split(' ')
  let width=name.length,text=name
  for(let i=1;i<words.length;i++){
    const left=words.slice(0,i).join(' '),right=words.slice(i).join(' ')
    const longest=Math.max(left.length,right.length)
    if(longest<width && Math.min(left.length,right.length)>=4){
      width=longest
      text=left+'\n'+right
    }
  }
  return text
}
function territoryLabels(id: string, country: boolean): SymbolLayerSpecification {
  const largest = country ? 46 : 29
  const baseTracking = country ? 0.155 : 0.045
  const inset = country ? labelInset.country : labelInset.region
  const sizeStops: (number | ExpressionSpecification)[] = []
  const trackingStops: (number | ExpressionSpecification)[] = []
  // The lowest GeoJSON tile starts at zoom 0. Its size stops must also cover the zoomed-out views below 0.
  for (const level of [-2, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]) {
    const fitted: ExpressionSpecification = ['*', ['number', ['get', 'size']], 2 ** level]
    const extraTracking: ExpressionSpecification = ['*', 0.32, ['-', ['/', fitted, largest], 1]]
    sizeStops.push(level, ['min', largest, fitted])
    trackingStops.push(level, ['+', baseTracking, ['min', 0.34, ['max', 0, extraTracking]]])
  }
  return {
    id, type: 'symbol', source: id,
    layout: {
      'text-field': ['get', 'text'],
      'text-font': country ? ['Georgia', 'serif'] : ['Arial', 'sans-serif'],
      'text-transform': country ? 'uppercase' : 'none',
      'text-letter-spacing': ['interpolate', ['exponential', 2], ['zoom'], ...trackingStops],
      'text-size': ['interpolate', ['exponential', 2], ['zoom'], ...sizeStops],
      'text-max-width': 64,
      'text-line-height': labelLineHeight,
      'text-rotate': ['get', 'angle'],
      'text-rotation-alignment': 'map',
      'text-pitch-alignment': 'map',
      'text-padding': country ? 3 : 1,
      // Try the cartographer's preferred centre first. Alternatives only
      // move by a fraction of a line, to stay near the territorial anchor.
      'text-variable-anchor-offset': ['center', [0, 0], 'top', [0, -inset], 'bottom', [0, inset]],
      'text-allow-overlap': false,
      'symbol-sort-key': ['-', ['number', ['get', 'size']]],
      visibility: id === 'region-labels' ? 'none' : 'visible',
    },
    paint: {
      'text-color': country ? '#fff2d6' : '#f5f5ee',
      'text-halo-color': '#18242d',
      'text-halo-width': ['interpolate', ['linear'], ['zoom'], 0, 0.65, 6, country ? 1.35 : 1],
      'text-halo-blur': 0.35,
      'text-opacity-transition': { duration: 0, delay: 0 },
    },
  }
}

function colorScale() {
  const bounds = props.theme?.bounds ?? metrics[props.metric].bounds
  const ramp = props.theme?.colors ?? indicatorColors(props.metric, prefs.contrast)
  return (value: number | null) => {
    if (value === null || !Number.isFinite(value)) return missingColor
    let bin = 0
    for (const bound of bounds) if (value >= bound - 1e-10) bin++
    return ramp[bin]!
  }
}

// Keep the political overlay independent of the optional wartime layers.
// Reuse the country tiles, including at low zoom, without loading region data.
const mandateAreas = computed<{ id: string; sovereign?: string | null }[]>(previous => {
  const next = props.countries.flatMap(c => c.mandate ? [{ id: c.id, sovereign: c.mandate.sovereign }] : [])
  return previous && previous.length === next.length &&
    next.every((m, i) => previous[i]?.id === m.id && previous[i].sovereign === m.sovereign) ? previous : next
})
const countryShades = computed(() => {
  const result = new Map<string, string>()
  if (props.metric === 'none') {
    for (const area of mandateAreas.value)
      result.set(area.id, area.sovereign ? countryFill(area.sovereign) : '#c8c8bc')
    return result
  }
  const shade = colorScale()
  const metric = metrics[props.metric]
  for (const item of props.countries) {
    if (item.id === props.theme?.observer && !props.theme.actual) {
      result.set(item.id, observerColor)
      continue
    }
    result.set(item.id, shade(props.theme ? (detailedTheme.value ?? props.theme).values.get(item.id) ?? null : metric.value(item)))
  }
  for (const item of props.atlasCountries) {
    if (result.has(item.id)) continue
    const density = item.population !== null && item.areaKm2 && item.areaKm2 > 0 ? item.population / item.areaKm2 : null
    result.set(item.id, shade(props.metric === 'gdp' ? item.gdpPerCapita : props.metric === 'density' ? density : null))
  }
  return result
})
const regionShades = computed(() => {
  const result = new Map<string, string>()
  if (detailedTheme.value) {
    const shade = colorScale()
    for (const [id, value] of detailedTheme.value.values) {
      if (props.atlasIndex.get(id)?.region) result.set(id, shade(value))
    }
    return result
  }
  if (props.metric === 'none' || nationalMetric(props.metric) || !props.regionValues) return result
  const shade = colorScale()
  for (const [id, value] of Object.entries(props.regionValues)) result.set(id, shade(value))
  return result
})

// Keep the paint expression constant. Replacing a data-driven expression
// makes MapLibre rebuild every visible tile, including the border geometry.
const applied = { countries: new Map<string, string>(), regions: new Map<string, string>() }
function applyShades(view: MapLibreMap, source: keyof typeof applied, next: Map<string, string>) {
  const previous = applied[source]
  if (previous === next) return
  const targets = useTiles ? [{ source, sourceLayer: 'atlas' }] : [{ source }]
  if (useTiles && source === 'regions') targets.push({ source: 'countries', sourceLayer: 'regions' })
  for (const [id, shade] of next) {
    if (previous.get(id) === shade) continue
    for (const target of targets) view.setFeatureState({ ...target, id }, { shade })
  }
  for (const id of previous.keys()) {
    if (next.has(id)) continue
    for (const target of targets) view.removeFeatureState({ ...target, id }, 'shade')
  }
  applied[source] = next
}

const controlPatterns = computed(() => !props.showAdministration ? [] : [
  ...props.occupations.filter(o => !detailedControl.value.has(o.regionId)).map(o => ({ ...o, width: 8 })),
  ...(props.constitution?.order?.zones ?? []).filter(z => z.share > 0 && !detailedControl.value.has(z.region) &&
      !props.occupations.some(o => o.regionId === z.region))
    .map(z => ({ regionId: z.region, sovereign: z.sovereign, controller: z.controller,
      width: z.share >= 1 ? 8 : Math.min(7, Math.max(1, Math.round(8 * z.share))) })),
])
const countryPalette = shallowReactive(new Map(props.scenario.map === 'earth' ? earthFills : additionalColors))
function countryFill(id: string) {
  return politicalFill(id, countryPalette)
}
const unitPalette = new Map(Array.from(additionalColors, ([id, color]) => [id, unitInk(id, color)]))
if (props.scenario.map === 'earth') {
  for (const [id, color] of Object.entries(atlasColors)) unitPalette.set(id, unitInk(id, color))
}
function unitColor(id: string) {
  return unitPalette.get(id) ?? unitInk(id)
}
const mapPath = (name: string) => mapAsset((props.scenario.map === 'fiction' ? 'fiction/' : '') + name)

let appliedInks=new Map<string,string>()
const adjustments=computed(()=>{
  const ids=props.cessions.flatMap(c=>c.sovereign?[c.sovereign]:[])
  return ids.length && props.scenario.map==='earth'?contrastPalette(earthFills,
    adjacent(props.atlasIndex,new Map(props.cessions.map(t=>[t.regionId,t.sovereign]))),ids):new Map<string,string>()
})
function styleTerritorialControl() {
  if (!map || !ready) return
  const active = map
  if(appliedInks!==adjustments.value){
    for(const id of appliedInks.keys()){
      active.removeFeatureState(countryTarget(id),'newInk')
      if(earthFills.has(id))countryPalette.set(id,earthFills.get(id)!)
      else countryPalette.delete(id)
    }
    appliedInks=adjustments.value
    for(const [id,color] of appliedInks){
      countryPalette.set(id,color)
      active.setFeatureState(countryTarget(id),{newInk:color})
    }
  }
  for (const entity of [...props.constitution?.states ?? [], ...props.constitution?.federations ?? []]) {
    if (countryPalette.has(entity.id)) continue
    countryPalette.set(entity.id, countryFill(entity.id))
  }
  const occupationIds: string[] = []
  for (const item of controlPatterns.value) {
    const controller = countryFill(item.controller)
    if (item.width === 8) {
      occupationIds.push(item.regionId, occupationPattern(active, controller))
      continue
    }
    // At overview scale only the share is known, so show both countries.
    const sovereign = countryFill(item.sovereign)
    const pattern = 'occupation-' + sovereign + '-' + controller + '-' + item.width
    if (!active.hasImage(pattern)) {
      const size = 16
      const canvas = document.createElement('canvas')
      canvas.width = canvas.height = size
      const context = canvas.getContext('2d')
      if (!context) continue
      for (let y = 0; y < size; y++) {
        for (let x = 0; x < size; x++) {
          context.fillStyle = (x + y) % 8 < item.width ? controller : sovereign
          context.fillRect(x, y, 1, 1)
        }
      }
      active.addImage(pattern, context.getImageData(0, 0, size, size))
    }
    occupationIds.push(item.regionId, pattern)
  }
  const [first, pattern, ...patterns] = occupationIds
  filterLayer('occupation-fill', ['in', ['get', 'id'], ['literal', occupationIds.filter((_, index) => index % 2 === 0)]])
  if (first && pattern)
    paint('occupation-fill', 'fill-pattern', ['image', ['match', ['get', 'id'], first, pattern, ...patterns, pattern]])

  const cessions = props.cessions.filter(item => item.sovereign && countryPalette.has(item.sovereign))
  const [region, color, ...shades] = cessions.flatMap(item => [item.regionId, props.metric === 'none'
    ? countryPalette.get(item.sovereign)! : countryShades.value.get(ownerId(item.regionId) ?? item.sovereign) ?? missingColor])
  filterLayer('cession-fill', ['in', ['get', 'id'], ['literal', cessions.map(item => item.regionId)]])
  if (region && color) {
    paint('cession-fill', 'fill-color', ['match', ['get', 'id'], region, color, ...shades, color])
    paint('cession-fill', 'fill-opacity', props.metric === 'none'
      ? props.basemap === 'political' ? 1 : props.basemap === 'combined' ? props.opacity : 0
      : nationalMetric(props.metric) ? 1 : 0)
  }
}

// MapLibre invalidates tiles even for some repeated style writes.
const styles = new Map<string, string>()
function changed(key: string, value: unknown) {
  const serialized = JSON.stringify(value)
  if (styles.get(key) === serialized) return false
  styles.set(key, serialized)
  return true
}
type PaintArgs = Parameters<MapLibreMap['setPaintProperty']>
function paint(layer: string, name: PaintArgs[1], value: PaintArgs[2]) {
  if (!changed(layer + ':' + name, value)) return
  map?.setPaintProperty(layer, name, value)
  const detail = detailIds.get(layer)
  if (detail) map?.setPaintProperty(detail, name, value)
}
type LayoutArgs = Parameters<MapLibreMap['setLayoutProperty']>
function layout(layer: string, name: LayoutArgs[1], value: LayoutArgs[2]) {
  if (!changed(layer + ':' + name, value)) return
  map?.setLayoutProperty(layer, name, value)
  const detail = detailIds.get(layer)
  if (detail) map?.setLayoutProperty(detail, name, value)
}
function filterLayer(layer: string, filter: FilterSpecification) {
  if (!changed(layer + ':filter', filter)) return
  map?.setFilter(layer, filter)
  const detail = detailIds.get(layer)
  if (detail) map?.setFilter(detail, filter)
}
let sovereignKey = ''
const labelSources = new Map<string, { url: string; ready: boolean }>()
let coversName: ReturnType<typeof visibleNames> = () => false
const coversMapLabel = (x: number, y: number, w: number, h: number) => coversName(x, y, w, h)
let namesChanged = true
// Country totals stay within the country even when a label displaces them.
// The polygons only need to be queried once per candidate in a settled view.
const summaryPositions = new Map<string, boolean>()
function insideCountry(view: MapLibreMap, id: string, x: number, y: number) {
  const key = id + '/' + x + '/' + y
  const cached = summaryPositions.get(key)
  if (cached !== undefined) return cached
  const inside = view.queryRenderedFeatures([x, y], { layers: ['countries-fill'] })
    .some(feature => feature.properties.id === id)
  summaryPositions.set(key, inside)
  return inside
}
function loadLabels(layer: 'country-labels' | 'region-labels') {
  // The text, line breaks, size, angle and coordinates belong to one layout.
  const suffix = props.scenario.map === 'earth' && prefs.language === 'cs' ? '.cs' : ''
  const url = mapPath(layer + suffix + '.geojson')
  const source = map?.getSource<GeoJSONSource>(layer)
  const previous = labelSources.get(layer)
  if (previous?.url === url) return previous.ready
  if (source) {
    // Do not lay out or hit-test tiles from the previous language or empty source.
    const request = { url, ready: false }
    labelSources.set(layer, request)
    void source.setData(url).then(() => {
      if (!map || !ready || labelSources.get(layer) !== request) return
      request.ready = true
      namesChanged = true
      queueDraw(styleMap)
    })
  }
  return false
}
// Only touch two individual features on a country switch. Filtering a
// vector layer for each selection would reparse its visible tiles.
function countryTarget(id:string){return useTiles ? {source:'countries',sourceLayer:'atlas',id}:{source:'countries',id}}
watch(hoverId,(id,old)=>{
  if(!map||!ready)return
  if(old)map.removeFeatureState(countryTarget(ownerId(old)??old),'peek')
  if(id && !revised?.selection(ownerId(id)??id,props.constitution?.federations))map.setFeatureState(countryTarget(ownerId(id)??id),{peek:true})
})
let highlighted: string | undefined
let outlined: string | undefined
let revised: ReturnType<typeof import('./state-borders').holdings> | undefined
function styleSelection(view: MapLibreMap, owner?: string) {
  const target = useTiles ? { source: 'countries', sourceLayer: 'atlas' } : { source: 'countries' }
  const country = owner === props.selected ? owner : undefined
  if (highlighted !== owner) {
    if (highlighted) view.removeFeatureState({ ...target, id: highlighted }, 'owner')
    if (owner) view.setFeatureState({ ...target, id: owner }, { owner: true })
    highlighted = owner
  }
  if (outlined !== country) {
    if (outlined) view.removeFeatureState({ ...target, id: outlined }, 'outlined')
    if (country) view.setFeatureState({ ...target, id: country }, { outlined: true })
    outlined = country
  }
  const selection = owner ? revised?.selection(owner, props.constitution?.federations) : undefined
  const ink = props.recognition ? '#fff7de' : '#9b361c'
  paint('countries-selected', 'line-color', ['case', ['boolean', ['feature-state', 'outlined'], false], ink, 'transparent'])
  const areas = selection?.areas
  const shade = owner && props.metric === 'none'
  paint('selection-shade', 'fill-opacity', shade && !areas ? .18 : 0)
  paint('countries-rim','line-opacity',country && !areas ? .85 : 0)
  paint('countries-selected', 'line-opacity', country && !areas ? 1 : 0)
  layout('revised-shade', 'visibility', shade && areas?.length ? 'visible' : 'none')
  if (shade && areas?.length) filterLayer('revised-shade', ['!', ['in', ['get', 'id'], ['literal', areas]]])
  if (view.getSource('revised-borders')) {
    paint('revised-selected', 'line-color', ink)
    for(const layer of ['revised-rim','revised-selected']){
      layout(layer, 'visibility', country && areas?.length ? 'visible' : 'none')
      if (country && selection) filterLayer(layer, ['any',
        ['==', ['get', 'left'], selection.sovereign], ['==', ['get', 'right'], selection.sovereign]])
    }
  }
  filterLayer('regions-selected', ['==', ['get', 'id'], owner && !country ? props.selected : ''])
  filterLayer('neutral-selected', ['==', ['get', 'id'], owner ? '' : props.selected])
}
function coordinates(): FeatureCollection {
  const lines: FeatureCollection['features'] = []
  function line(points: number[][]) {
    lines.push({ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: points } })
  }
  for (let lon = -180; lon < 180; lon += 10) line([[lon, -85], [lon, 85]])
  for (let lat = -80; lat <= 80; lat += 10) line([[-180, lat], [0, lat], [180, lat]])
  return { type: 'FeatureCollection', features: lines }
}

function styleMap() {
  if (!map || !ready) return
  container.value?.classList.toggle('map-detail',zoom.value>=4)
  const paper = props.basemap === 'political' && props.metric === 'none' && props.scenario.map === 'earth'
  const lightOcean = paper ? '#78a5b4' : '#aac9d1'
  container.value?.style.setProperty('--map-water', prefs.theme==='light'?lightOcean:'#18333e')
  const depth=paper && !prefs.saver && !prefs.contrast
  if(depth && !map.getSource('bathymetry')){
    map.addSource('bathymetry',{type:'image',url:mapAsset('bathymetry.png'),coordinates:[[-179.99,85.051],[179.99,85.051],[179.99,-85.051],[-179.99,-85.051]]})
    map.addLayer({id:'bathymetry',type:'raster',source:'bathymetry'},'sea-regions-fill')
    const grain=new Uint8ClampedArray(64*64*4)
    let seed=7361
    for(let i=3;i<grain.length;i+=4){
      seed=(Math.imul(seed,1664525)+1013904223)>>>0
      grain[i]=seed>>>27
    }
    map.addImage('paper',new ImageData(grain,64))
    map.addLayer({id:'paper',type:'fill',source:'countries',...vectorLayer,paint:{'fill-pattern':'paper'}},'regions-fill')
  }
  if(map.getSource('bathymetry')){
    paint('bathymetry','raster-opacity',depth?(prefs.theme==='light' ? .74 : .18):0)
    paint('paper','fill-opacity',depth ? .24 : 0)
  }
  paint('shelf','line-opacity',depth ? .09 : 0)
  layout('ocean-names','visibility',earthMapLabels()?'visible':'none')
  layout('ocean-names','text-field',['get',prefs.language==='cs'?'cs':'en'])
  function earthMapLabels(){return props.scenario.map==='earth' && props.politicalNames && props.landscapeNames && props.metric==='none'}
  paint('ocean', 'background-color', prefs.theme === 'light' ? lightOcean : '#18333e')
  if (props.graticule && !map.getSource('graticule')) {
    map.addSource('graticule', { type: 'geojson', data: coordinates() })
    map.addLayer({ id: 'graticule', source: 'graticule', type: 'line',
      paint: { 'line-width': 1, 'line-opacity': .24, 'line-color': '#64797d' } }, 'countries-halo')
  }
  if (map.getSource('graticule')) layout('graticule', 'visibility', props.graticule ? 'visible' : 'none')
  for (const layer of [...labelLayers, 'places']) {
    paint(layer, 'text-color', paper ? '#223136' : '#fff6e3')
    paint(layer, 'text-halo-color', paper ? '#f5efdd' : '#18242d')
  }
  paint('regions-border', 'line-color', paper ? '#705f4d' : '#edede3')
  const outline = paper ? '#903617' : '#ffcb65'
  for (const layer of ['regions-selected', 'neutral-selected']) paint(layer, 'line-color', outline)
  const regionVisible = regionsVisible.value
  const owner = ownerId(props.selected)
  const regionSelected = !!owner && owner !== props.selected
  for (const [layer, show] of [
    ['administration-fill', props.administrationRegions.length], ['administration-outline', props.administrationRegions.length],
    ['occupation-fill', controlPatterns.value.length], ['cession-fill', props.cessions.length],
    ['contested-outline', props.contestedRegions.length], ['opposition-outline', props.oppositionRegions.length], ['regions-selected', regionSelected],
  ] as const) layout(layer, 'visibility', show ? 'visible' : 'none')
  if ((regionVisible || regionSelected || props.administrationRegions.length || controlPatterns.value.length || props.cessions.length || props.contestedRegions.length || props.oppositionRegions.length) && !regionsRequested) {
    regionsRequested = true
    if (!useTiles) map.getSource<GeoJSONSource>('regions')?.setData(mapPath('regions.geojson'))
  }
  const countriesReady = loadLabels('country-labels')
  const regionsReady = regionVisible && props.politicalNames && loadLabels('region-labels')
  const earth = props.scenario.map === 'earth'
  const physical = earth && props.basemap !== 'political'
  const landscapeVisible = physical && props.landscapeNames
  const regionalLakesVisible = earth && props.lakes && zoom.value >= 4
  const placesVisible = props.showPlaces
  if (changed('visible-names', [regionVisible, props.politicalNames, placesVisible, prefs.language])) namesChanged = true
  if (landscapeVisible && !landscapeRequested) {
    landscapeRequested = true
    map.getSource<GeoJSONSource>('landscape-labels')?.setData(mapAsset('landscape-labels.geojson'))
  }
  if (regionalLakesVisible && !regionalLakesRequested && (!useTiles || zoom.value < detailZoom)) {
    regionalLakesRequested = true
    map.getSource<GeoJSONSource>('regional-lakes')?.setData(mapAsset('regional-lakes.geojson'))
  }
  if (placesVisible && !placesRequested) {
    placesRequested = true
    // Keep the settlement on its actual coordinates even when the name moves.
    const canvas = document.createElement('canvas')
    canvas.width = canvas.height = 24
    const context = canvas.getContext('2d')!
    context.arc(12, 12, 7, 0, Math.PI * 2)
    context.fillStyle = '#f5f5ee'
    context.fill()
    context.lineWidth = 3
    context.strokeStyle = '#18242d'
    context.stroke()
    map.addImage('settlement', context.getImageData(0, 0, 24, 24), { pixelRatio: 3 })
    context.beginPath()
    context.arc(12, 12, 4.5, 0, Math.PI * 2)
    context.fillStyle = '#18242d'
    context.fill()
    map.addImage('capital', context.getImageData(0, 0, 24, 24), { pixelRatio: 2 })
    map.getSource<GeoJSONSource>('places')?.setData(mapPath('places.geojson'))
  }
  const colorVisible = props.basemap !== 'physical' || props.metric !== 'none'
  const engraved=paper && zoom.value>=2.6 && !prefs.saver && !prefs.contrast
  const alpha = props.basemap === 'political' ? (engraved ? .92 : 1) : props.basemap === 'combined' ? props.opacity : 0.72
  applyShades(map, 'countries', countryShades.value)
  applyShades(map, 'regions', regionShades.value)
  paint('neutral-land', 'fill-opacity', props.basemap === 'physical' ? 0 : alpha)
  paint('countries-fill', 'fill-opacity', colorVisible ? alpha : 0)
  const hatching = props.metric === 'none' && colorVisible && mandateAreas.value.length > 0
  layout('mandate-fill', 'visibility', hatching ? 'visible' : 'none')
  if (hatching) {
    filterLayer('mandate-fill', ['in', ['get', 'id'], ['literal', mandateAreas.value.map(a => a.id)]])
    paint('mandate-fill', 'fill-opacity', alpha)
  }
  // Keep the regions available for hit testing without drawing transparent polygons.
  paint('regions-fill', 'fill-opacity', regionShades.value.size ? alpha : 0)
  if ((physical||engraved) && !map.getSource('relief')) {
    map.addSource('relief', { type: 'image', url: mapAsset('relief.jpg'),
      coordinates: [[-179.99, 85.051], [179.99, 85.051], [179.99, -85.051], [-179.99, -85.051]] })
    map.addLayer({ id: 'relief', type: 'raster', source: 'relief' },
      props.scenario.hasPhysicalAtlas ? Object.keys(physicalLayers)[0] : 'sea-regions-fill')
  }
  if (map.getSource('relief')) paint('relief', 'raster-opacity', physical ? 0.84 : engraved ? .72 : 0)
  if (props.scenario.hasPhysicalAtlas) {
    for (const layer of Object.keys(physicalLayers)) {
      layout(layer, 'visibility', props.physicalLayer === layer ? 'visible' : 'none')
      paint(layer, 'raster-opacity', props.metric === 'none' ? 0.88 : 0.36)
    }
  }
  layout('regions-fill', 'visibility', regionVisible ? 'visible' : 'none')
  const bordersVisible = styleBorders()
  layout('regions-border', 'visibility', regionVisible && bordersVisible ? 'visible' : 'none')
  const administrationFilter: FilterSpecification = ['in', ['get', 'id'], ['literal', props.administrationRegions]]
  filterLayer('administration-fill', administrationFilter)
  filterLayer('administration-outline', administrationFilter)
  filterLayer('contested-outline', ['in', ['get', 'id'], ['literal', props.contestedRegions]])
  filterLayer('opposition-outline', ['in', ['get', 'id'], ['literal', props.oppositionRegions]])
  styleTerritorialControl()
  styleSelection(map, owner)
  for (const layer of riverLayers) {
    layout(layer.id, 'visibility', props.rivers ? 'visible' : 'none')
  }
  layout('port-rivers', 'visibility', earth && props.rivers ? 'visible' : 'none')
  layout('lakes', 'visibility', earth && props.lakes ? 'visible' : 'none')
  layout('regional-lakes', 'visibility', regionalLakesVisible ? 'visible' : 'none')
  if (regionalLakesVisible) filterLayer('regional-lakes', ['<=', ['get', 'zoom'], zoom.value])
  if (placesVisible) layout('places', 'text-field', prefs.language === 'cs'
    ? ['coalesce', ['get', ['get', 'name'], ['literal', czechPlaces]], ['get', 'name']] : ['get', 'name'])
  layout('country-labels', 'visibility', countriesReady && !regionVisible && props.politicalNames ? 'visible' : 'none')
  layout('region-labels', 'visibility', regionsReady ? 'visible' : 'none')
  layout('territory-labels', 'visibility', props.politicalNames ? 'visible' : 'none')
  layout('landscape-labels', 'visibility', landscapeVisible ? 'visible' : 'none')
  const hiddenNames = [...(props.rivers ? [] : ['river']), ...(props.lakes ? [] : ['lake'])]
  if (landscapeVisible) filterLayer('landscape-labels', [
    'all', ['<=', ['get', 'zoom'], zoom.value], ['!', ['in', ['get', 'kind'], ['literal', hiddenNames]]],
  ])
  layout('places', 'visibility', placesVisible ? 'visible' : 'none')
  if (placesVisible) filterLayer('places', ['<=', ['get', 'zoom'], zoom.value])
  paintLabelOpacity()
  const pixelsPerWorldPixel = 2 ** zoom.value
  const identities = props.constitution?.order?.governments ?? []
  const members = [...props.constitution?.federations.flatMap(f => f.members) ?? [], ...identities.map(g => g.id)]
  const moved = revised?.replaced ?? []
  const formed = new Set(props.constitution?.states.map(state => state.id))
  layout('sovereign-labels', 'visibility', !regionVisible && props.politicalNames ? 'visible' : 'none')
  if (props.politicalNames) {
    const namedStops = freightMap.value?.coveredNames ?? []
    if (regionVisible) filterLayer('region-labels', ['all', ['>=', ['get', 'size'], 9.2 / pixelsPerWorldPixel],
      ['!', ['in', ['get', 'id'], ['literal', namedStops]]]])
    else {
      filterLayer('country-labels', ['all', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel],
        ['!', ['in', ['get', 'id'], ['literal', [...members, ...moved, ...namedStops]]]]])
      filterLayer('sovereign-labels', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel])
    }
    filterLayer('territory-labels', ['>=', ['get', 'size'], 8.5 / pixelsPerWorldPixel])
  }
  const labels = [
    ...moved.filter(id => !members.includes(id)).map(id => ({
      id, name: displayCountry(props.openingCountries.find(c => c.id === id) ?? { id, name: id }), size: .95,
    })),
    ...(props.constitution?.states ?? []).filter(s => !members.includes(s.id)).map(s => ({ id: s.id, name: displayCountry(s), size: 0.95 })),
    ...identities.filter(g => !g.lost && !props.constitution?.federations.some(f => f.members.includes(g.id)))
      .map(g => ({ id: g.id, name: displayCountry(g), size: 0.95 })),
    ...(props.constitution?.federations ?? []).map(f => ({ id:f.id, name:f.name, size:1.15, chair:f.chair })),
  ].flatMap(label => {
    const changed=formed.has(label.id)||revised?.labels.has(label.id)
    const site=revised?.labels.get(label.id)
    const seatId = 'chair' in label && typeof label.chair === 'string' ? label.chair : label.id
    const seat = changed ? site : props.atlasIndex.get(seatId)?.country
    if (!seat) return []
    const text=balancedName(label.name)
    const longest=Math.max(4,...text.split('\n').map(s=>s.length))
    const size = site ? Math.min(4, .68 * site.width / longest) : label.size
    return [{ ...label, text, size, point: [seat.longitude, seat.latitude] }]
  })
  // The flag points to the capital. Leave the lettering underneath it free
  // once the state is wide enough to show its name at this zoom.
  if (recognitionPin) {
    const own = props.politicalNames && !regionVisible && labels.find(l => l.id === props.recognition)
    const height = own ? own.size * pixelsPerWorldPixel : 0
    const offset = height < 6.8 ? 0 : -Math.ceil(7 + .65 * Math.min(height, 48))
    if (recognitionPin.getOffset().y !== offset) recognitionPin.setOffset([0, offset])
  }
  const source = map.getSource<GeoJSONSource>('sovereign-labels')
  const key = JSON.stringify(labels)
  if (source && key !== sovereignKey) {
    sovereignKey = key
    source.setData({ type: 'FeatureCollection', features: labels.map(({ point, ...l }) => ({
      type: 'Feature', geometry: { type: 'Point', coordinates: point }, properties: { ...l, angle: 0 },
    })) })
  }
}

function showLabels(visible: boolean) {
  if (!map || !ready || labelsVisible === visible) return
  labelsVisible = visible
  paintLabelOpacity()
}

function paintLabelOpacity() {
  const political = props.basemap === 'physical' ? 0.6 : 1
  for (const layer of labelLayers) paint(layer, 'text-opacity', labelsVisible ? political : 0)
  paint('landscape-labels', 'text-opacity', labelsVisible ? 1 : 0)
  paint('places', 'text-opacity', labelsVisible ? 1 : 0)
  paint('places', 'icon-opacity', labelsVisible ? 1 : 0)
}

function choose(id: string, name: string, click?: MapMouseEvent['point']) {
  emit('select', id, name, click)
}

function clearHover() {
  cancelAnimationFrame(hoverFrame)
  hoverFrame = 0
  hoverPoint = undefined
  hoveredCountry.value = undefined
  hover.value = undefined
  if (map) {
    map.getCanvas().style.cursor = ''
    map.getCanvas().title = ''
  }
}

function resizeForPick() {
  clearHover()
  map?.resize()
}

function countryAt(view: MapLibreMap, point: MapMouseEvent['point']) {
  // Ignore symbols, routes and labels. A region can now belong to a different
  // country than the one in the original map tiles.
  const land = view.queryRenderedFeatures(point, { layers: [...landLayers, 'lakes', 'regional-lakes'] })[0]
  if (!land || !landLayers.includes(land.layer.id)) return
  return props.atlasIndex.get(String(land.properties.id))?.country
}

// At overview zoom keep a 24 px target even when the symbol is smaller.
// Only widen the search for stationary symbols, never for borders or routes.
function nearbySite(view: MapLibreMap, { x, y }: MapMouseEvent['point']) {
  const pad = 12 * (1 - siteScale(view.getZoom()))
  if (pad <= 0 || (!props.showTerminals && !props.infrastructureSites.length)) return
  return view.queryRenderedFeatures([[x - pad, y - pad], [x + pad, y + pad]],
    { layers: ['terminal-badges', 'infrastructure'] })[0]
}

function updateHover() {
  hoverFrame = 0
  if (!map || !hoverPoint || map.isMoving()) return
  if (picking.value) {
    hoveredCountry.value = countryAt(map, hoverPoint)
    map.getCanvas().style.cursor = hoveredCountry.value ? 'crosshair' : 'grab'
    return
  }
  const layers = labelsVisible ? hitLayers : hitLayersWithoutLabels
  const freight = freightMap.value?.hit(hoverPoint)
  if (freight) {
    map.getCanvas().style.cursor = 'pointer'
    map.getCanvas().title = freight.title
    hover.value = undefined
    return
  }
  const hits = map.queryRenderedFeatures(hoverPoint, { layers: props.showSeaRegions ? [...layers, 'sea-regions-fill', 'lake-sectors'] : layers })
  const point = hits.find(f => pointHits.includes(f.layer.id)) ?? nearbySite(map, hoverPoint)
  map.getCanvas().style.cursor = hits.length || point ? 'pointer' : ''
  map.getCanvas().title = point?.properties?.point_count
    ? point.properties.point_count + ' · ' + t('Zoom in to see civic events') : point?.properties?.title ?? point?.properties?.name ?? ''
  if (point) { hover.value = undefined; return }
  const lake = hits.find(f => f.layer.id === 'lake-sectors')
  if (lake) {
    map.getCanvas().title = localPlace(String(lake.properties.name))
    hover.value = undefined
    return
  }
  const id = hits.find(f => landLayers.includes(f.layer.id))?.properties?.id
  const { x, y } = hoverPoint
  hover.value = id && window.matchMedia('(hover:hover)').matches ? { id,
    x: x + 268 > window.innerWidth ? x - 258 : x + 18, y: Math.max(4, Math.min(window.innerHeight - 247, y + 16)) } : undefined
}

function showSeaRegionLayer() {
  if (!props.scenario.hasSeaRegions) return
  if (props.showSeaRegions && !seaRegionsRequested) {
    seaRegionsRequested = true
    void request<FeatureCollection>('/' + encodeURIComponent(props.scenario.id) + '/sea-regions').then(geometry => {
      seaRegionGeometry = geometry
      showSeaRegionLayer()
    }).catch(() => {
      seaRegionsRequested = false
      if (map) error.value = 'Sea regions could not be loaded.'
    })
  }
  if (!map || !ready) return
  if (seaRegionGeometry && !seaRegionsApplied) {
    map.getSource<GeoJSONSource>('sea-regions')?.setData(seaRegionGeometry)
    seaRegionsApplied = true
  }
  for (const layer of ['sea-regions-fill', 'sea-regions-border', 'lake-sectors'])
    layout(layer, 'visibility', props.showSeaRegions ? 'visible' : 'none')
}

function drawNuclearReserves() {
  if (!map || !ready) return
  const next = new Map<string, Marker>()
  for (const { territory, available } of props.nuclearReserves) {
    const key = JSON.stringify([territory, available, prefs.language])
    const existing = reserveMarkers.get(key)
    if (existing) {
      next.set(key, existing)
      continue
    }
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker nuclear-reserve-marker'
    button.textContent = '◆ ' + available
    button.title = localPlace(territory.name) + ' ' + t('· Nuclear reserve ·') + ' ' + t('Warheads') + ' ' + available
    button.setAttribute('aria-label', button.title)
    button.addEventListener('click', event => {
      event.stopPropagation()
      choose(territory.id, territory.name)
    })
    next.set(key, new Marker({ element: button }).setLngLat([territory.longitude, territory.latitude]).addTo(map))
  }
  for (const [key, marker] of reserveMarkers) if (!next.has(key)) marker.remove()
  reserveMarkers = next
}

type JourneyMarker = {
  marker: Marker; item: Journey; language: string; selected: boolean; column: number; atBattle: boolean
}
const journeyMarkers = new Map<string, JourneyMarker>()
const journeyLines = new RouteSource()
const foodLines = new RouteSource()
const shipping = new RouteSource()
const powerLines = new RouteSource()
const powerAmount = numberFormat({ maximumSignificantDigits: 3 })
const passengerLines = new RouteSource()
const trafficPoints = new RouteSource()
let journeyFrame = 0

// Use the same positions for the route arrows and for placing unit labels.
const visibleBattles = computed<BattleMarker[]>(previous => {
  const rows = props.showBattles ? props.battleMarkers : []
  return previous && previous.length === rows.length && rows.every((b, i) => sameBattle(b, previous[i]!)) ? previous : rows
})
const visibleJourneys = computed<Journey[]>(previous => {
  const rows = props.showMilitary ? props.journeys : []
  if (!previous || previous.length !== rows.length) return rows
  return rows.every((row, i) => {
    const old = previous[i]!
    return row === old || (row.id === old.id && row.countryId === old.countryId && row.country === old.country &&
      row.purpose === old.purpose && row.branch === old.branch && row.mode === old.mode && row.waiting === old.waiting &&
      row.reroutes === old.reroutes && row.legIndex === old.legIndex && row.legProgress === old.legProgress &&
      row.battleId === old.battleId && row.destination.id === old.destination.id &&
      row.destination.name === old.destination.name && (row.path === old.path ||
        (row.path.length === old.path.length && row.path.every((p, index) => {
          const prior = old.path[index]!
          return p.id === prior.id && p.name === prior.name && p.latitude === prior.latitude && p.longitude === prior.longitude
        }))))
  }) ? previous : rows
})
const journeyLayout = computed(() => {
  if (!visibleJourneys.value.length) return []
  const stacks = new Map<string, number>()
  const battles = new Map(props.battleMarkers.map(item => [item.territory.id, item]))
  const shapes = new Map(frontShapes.value.map(shape => [shape.properties.id, shape]))
  return visibleJourneys.value.flatMap(item => {
    const current = item.path[item.legIndex]
    if (!current) return []
    const end = deploymentEnd(item, battles.get(item.destination.id), shapes.get(item.destination.id))
    const next = end && item.legIndex === item.path.length - 2 ? end : item.path[item.legIndex + 1] ?? current
    const [lon, latitude] = routePosition(current, next, item.legProgress)
    const key = lon.toFixed(3) + ',' + latitude.toFixed(3)
    const stack = stacks.get(key) ?? 0
    stacks.set(key, stack + 1)
    const column = Math.ceil(stack / 2) * (stack % 2 === 0 ? 1 : -1)
    const atBattle = props.showBattles && item.legProgress === 0 && battles.has(current.id)
    return [{ item, current, next, end, lon, latitude, column, atBattle }]
  })
})

function drawJourneys() {
  if (!map || !ready) return
  cancelAnimationFrame(journeyFrame)
  const items = journeyLayout.value
  const view = map
  const moving = canAnimate()
  const onScreen = moving ? intersectsViewport(map) : undefined
  const language = prefs.language
  const selection = props.activeJourney
  const active = new Set(items.map(({ item }) => item.id))
  for (const [id, entry] of journeyMarkers) {
    if (!active.has(id)) {
      entry.marker.remove()
      journeyMarkers.delete(id)
    }
  }
  const transitions: ((fraction: number) => void)[] = []
  const inks = new Set<string>()
  for (const { item, current, next, end, lon, latitude, column, atBattle } of items) {
    const id = item.id
    const selected = selection === id
    const color = unitColor(item.countryId)
    inks.add(color)
    const here = { longitude: ((lon + 540) % 360) - 180, latitude }
    const width = selected ? 5 : 2.5, opacity = !selection || selected ? 1 : .45
    journeyLines.journey(id, item.path, item.legIndex, here, { color, width, opacity }, end)
    if (end) {
      const start = item.legIndex === item.path.length - 2 ? here : item.path.at(-2)!
      const dx = routePosition(start, end, 1)[0] - start.longitude
      const mercator = (lat: number) => Math.asinh(Math.tan(lat * Math.PI / 180)) * 180 / Math.PI
      const dy = mercator(start.latitude) - mercator(end.latitude)
      if (dx || dy) journeyLines.put(id + '/front', end, undefined, { color, opacity, angle: Math.atan2(dy, dx) * 180 / Math.PI })
    }
    let entry = journeyMarkers.get(id)
    const previous = entry?.item
    if (!entry) {
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'journey-marker'
      button.append(document.createElement('span'))
      button.addEventListener('click', event => {
        event.stopPropagation()
        const journey = props.journeys.find(j => j.id === id)
        if (journey) emit('journey', journey)
      })
      const marker = new Marker({ element: button }).setLngLat([lon, latitude]).addTo(map)
      entry = { marker, item, language, selected, column, atBattle }
      journeyMarkers.set(id, entry)
    }
    const { marker } = entry
    const button = marker.getElement()
    // A movement step usually changes only the position. Reuse the label
    // and arrow even when the journey object was replaced by a live patch.
    if (!previous || entry.language !== language || previous.countryId !== item.countryId || previous.country !== item.country ||
      previous.branch !== item.branch || previous.purpose !== item.purpose || previous.waiting !== item.waiting ||
      previous.mode !== item.mode || previous.destination.name !== item.destination.name || previous.path[previous.legIndex]?.name !== current.name) {
      const title = [displayCountry({ id: item.countryId, name: item.country }), t(item.branch), t(item.purpose), localPlace(current.name) + ' → ' + localPlace(item.destination.name),
        t(item.waiting ?? item.mode ?? '')].filter(Boolean).join(' · ')
      button.title = title
      button.setAttribute('aria-label', t('Inspect journey') + ' · ' + title)
      entry.language = language
    }
    if (!previous || entry.column !== column) button.style.setProperty('--stack', String(column))
    if (!previous || entry.selected !== selected) button.classList.toggle('selected', selected)
    button.style.setProperty('--journey-color', color)
    button.dataset.country = item.countryId
    button.dataset.transport=item.mode??''
    if (!previous || !!previous.waiting !== !!item.waiting) button.classList.toggle('waiting', !!item.waiting)
    if (!previous || entry.atBattle !== atBattle) button.classList.toggle('at-battle', atBattle)
    const arrow = button.firstElementChild as HTMLElement
    const from = view.project([lon, latitude])
    const to = view.project(routePosition(current, next, 1))
    arrow.style.transform = item.waiting ? '' : 'rotate(' + Math.atan2(to.y - from.y, to.x - from.x) + 'rad)'
    entry.column = column
    entry.selected = selected
    entry.atBattle = atBattle
    entry.item = item
    if (!previous) continue
    // Read the rendered position because an interrupted animation can
    // leave the marker between two snapshots, even on an unchanged leg.
    const position = marker.getLngLat()
    if (position.lat === latitude && (position.lng - lon) % 360 === 0) continue
    if (onScreen && previous.reroutes === item.reroutes &&
      previous.legIndex === item.legIndex && previous.legProgress < item.legProgress && onScreen(current, next)) {
      const start = previous.legProgress
      // HTML markers snap to whole CSS pixels. Keep exact geographic
      // coordinates for future zooms, but skip invisible intermediate steps.
      const from = view.project(routePosition(current, next, start)).round()
      const to = view.project([lon, latitude]).round()
      if (!from.equals(to)) {
        transitions.push(t => marker.setLngLat(routePosition(current, next, start + t * (item.legProgress - start))))
      } else marker.setLngLat([lon, latitude])
    } else marker.setLngLat([lon, latitude])
  }
  for (const ink of inks) addChevron(map, ink)
  const source = map.getSource<GeoJSONSource>('journeys')
  if (source) {
    const visibility = journeyLines.size ? 'visible' : 'none'
    for (const id of ['journey-done', 'journey-planned', 'journey-done-halo', 'journey-planned-halo', 'journey-direction', 'journey-end'])
      layout(id, 'visibility', visibility)
    journeyLines.publish(source)
  } else if (journeyLines.size) {
    map.addSource('journeys', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } })
    journeyLines.publish(map.getSource<GeoJSONSource>('journeys')!)
    for (const halo of [true, false]) for (const completed of [true, false]) {
      const ratio = halo ? 1.8 : 1
      map.addLayer({ id: (completed ? 'journey-done' : 'journey-planned') + (halo ? '-halo' : ''), type: 'line', source: 'journeys',
        filter: ['==', ['get', 'completed'], completed], paint: {
          'line-color': halo ? '#fffdf1' : ['get', 'color'],
          'line-opacity': halo ? ['*', .8, ['get', 'opacity']] : ['get', 'opacity'],
          'line-width': ['interpolate', ['linear'], ['zoom'], 1, ['*', .5, ['get', 'width']], 6.4, ['*', ratio, ['get', 'width']]],
          ...(!completed ? { 'line-dasharray': [3.6 / ratio, 1.8 / ratio] } : {}),
        } }, 'front-past')
    }
    map.addLayer({ id: 'journey-direction', type: 'symbol', source: 'journeys', minzoom: 6,
      filter: ['!', ['has', 'angle']],
      layout: { 'symbol-placement': 'line', 'symbol-spacing': 150, 'icon-ignore-placement': true,
        'icon-image': ['concat', 'travel-', ['get', 'color']], 'icon-rotation-alignment': 'map',
        'icon-keep-upright': false }, paint: { 'icon-opacity': ['get', 'opacity'] } }, 'front-past')
    map.addLayer({ id: 'journey-end', type: 'symbol', source: 'journeys', minzoom: 4, filter: ['has', 'angle'],
      layout: { 'icon-image': ['concat', 'travel-', ['get', 'color']], 'icon-rotation-alignment': 'map',
        // Keep the tip outside the numbered sector pin at unit zoom.
        'icon-rotate': ['get', 'angle'], 'icon-size': 1.25, 'icon-offset': [-14, 0],
        'icon-allow-overlap': true, 'icon-ignore-placement': true }, paint: { 'icon-opacity': ['get', 'opacity'] } }, 'front-past')
  }
  if (transitions.length) {
    const start = performance.now()
    const frame = (now: number) => {
      const fraction = canAnimate() ? Math.min(1, Math.max(0, now - start) / 400) : 1
      for (const update of transitions) update(fraction)
      if (fraction < 1) journeyFrame = requestAnimationFrame(frame)
    }
    journeyFrame = requestAnimationFrame(frame)
  }
}

const supply = inject(supplyLayer, null)
const supplyLines = new RouteSource()
function drawSupply() {
  if (!map || !ready) return
  const paths = supply?.value?.paths ?? []
  let source = map.getSource<GeoJSONSource>('field-supply')
  if (!source && !paths.length) return
  if (!source) {
    map.addSource('field-supply', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } })
    source = map.getSource<GeoJSONSource>('field-supply')!
    map.addLayer({ id: 'supply-lines', source: 'field-supply', type: 'line',
      filter: ['==', ['geometry-type'], 'LineString'], paint: {
        'line-color': ['get', 'color'], 'line-width': 2.5, 'line-dasharray': [3, 1.5],
      } })
    map.addLayer({ id: 'supply-nodes', source: 'field-supply', type: 'circle',
      filter: ['==', ['geometry-type'], 'Point'], paint: {
        'circle-radius': 4, 'circle-color': '#fff9e3', 'circle-stroke-width': 2, 'circle-stroke-color': '#263743',
      } })
  }
  supplyRoutes(supplyLines, paths, id => props.atlasIndex.get(id)?.region)
  supplyLines.publish(source)
}

function drawPowerRoutes() {
  if (!map || !ready) return
  const old = tradeMarkers
  tradeMarkers = []
  const routes = props.powerRoutes.filter(route => route.delivered > 0 || route.infrastructure)
  layout('power-routes', 'visibility', routes.length ? 'visible' : 'none')
  const peak = routes.reduce((v, r) => Math.max(v, r.delivered), 0)
  for (const route of routes) {
    const key = route.from.id + '/' + route.to.id + '/' + route.mode
    powerLines.put(key, route.from, route.to, { delivered: route.delivered, contracted: route.contracted, intensity: intensity(route.delivered, peak),
      usage: route.infrastructure ? (route.contracted ? route.delivered / route.contracted : -2) : -1 })
    let title: string, symbol: string
    if (route.infrastructure) {
      const usage = route.contracted ? Math.round(100 * route.delivered / route.contracted) + '%' : t('Under construction')
      symbol = route.contracted ? usage : '…'
      title = localPlace(route.from.name) + ' ↔ ' + localPlace(route.to.name) + ' · ' + t(route.mode) + ' · ' + usage
      if (route.contracted) title += ' · ' + powerAmount.format(route.delivered) + ' / ' + powerAmount.format(route.contracted) + ' TWh'
      else if (route.pendingCapacity) title += ' · ' + t('Design capacity') + ' ' + powerAmount.format(route.pendingCapacity) + ' ' + t('TWh per month')
    } else {
      symbol = route.mode === 'grid' ? '⚡' : route.mode === 'rail' ? '🚆' : route.mode === 'pipeline' ? '⇢' : '⛴'
      title = localPlace(route.from.name) + ' → ' + localPlace(route.to.name) + ' · ' + powerAmount.format(route.delivered) + ' TWh · ' + t(route.mode)
    }
    const badge: Badge = { kind: 'trade', id: route.to.id, name: route.to.name, title, symbol }
    // Small sets from the energy panel stay directly tabbable.
    let marker: Marker | undefined
    if (routes.length <= 24) {
      const existing = old.find(item => item.marker && item.badge.id === badge.id &&
        item.badge.title === title && item.badge.name === badge.name && 'symbol' in item.badge && item.badge.symbol === symbol)
      if (existing) {
        marker = existing.marker
        existing.marker = undefined
      } else {
        const label = document.createElement('button')
        label.type = 'button'
        label.className = 'trade-marker'
        label.textContent = symbol
        label.title = title
        label.setAttribute('aria-label', title)
        label.addEventListener('click', event => { event.stopPropagation(); activateBadge(badge) })
        marker = new Marker({ element: label }).setLngLat(routePosition(route.from, route.to, .55)).addTo(map)
      }
    }
    tradeMarkers.push({ marker, badge, from: route.from, to: route.to, moves: !route.infrastructure })
  }
  for (const item of old) item.marker?.remove()
  powerLines.publish(map.getSource<GeoJSONSource>('power-routes')!)
  queueDraw(restartMotion)
}

function drawPassengers() {
  if (!map || !ready) return
  passengerMarkers = []
  const routes = props.showPassengers ? props.passengerRoutes.map(route => {
    if (route.flow.mode !== 'sea') return route
    const dock = (point: PassengerRoute['from']) => portPoint(point, point.portId ?? point.id) ?? point
    return { ...route, from: route.departure ? route.from : dock(route.from), to: route.gateway ? route.to : dock(route.to),
      departure: route.departure && dock(route.departure), gateway: route.gateway && dock(route.gateway) }
  }) : []
  for (const route of routes) {
    for (const leg of passengerLegs(route)) {
      const key = (route.routeId ?? '') + '/' + leg.from.id + '/' + leg.to.id + '/' + leg.mode
      passengerLines.put(key, leg.from, leg.to, { id: route.to.id, name: route.to.name, mode: leg.mode })
    }
  }
  layout('passenger-links', 'visibility', passengerLines.size ? 'visible' : 'none')
  passengerLines.publish(map.getSource<GeoJSONSource>('passengers')!)
  const seats = (route: PassengerRoute) => route.flow.overnightTrips + route.flow.dayTrips
  for (const route of routes.filter(item => seats(item) > 0).sort((a, b) => seats(b) - seats(a))) {
    const symbol = route.flow.mode === 'air' ? '✈' : route.flow.mode === 'sea' ? '⛴' : '⇢'
    const title = itinerary(route) + ' · ' + seats(route) + ' / ' + route.flow.passengerCapacity + ' ' + t('Passenger seats')
    const badge: Badge = { kind: 'passenger', id: route.to.id, name: route.to.name, title, symbol }
    passengerMarkers.push({ badge, from: route.departure ?? route.from, to: route.gateway ?? route.to, moves: route.flow.mode !== 'road' })
  }
  queueDraw(restartMotion)
}

function countCivic() {
  if (!map || !ready || !props.showCivic) return
  const { project, width, height, nearby } = viewport(map)
  let visible = 0
  for (const { territory } of props.civicMarkers) {
    if (!nearby(territory)) continue
    const { x, y } = project(territory)
    if (x >= 0 && x < width && y >= 0 && y < height) visible++
  }
  emit('visibleCivic', visible)
}

function drawCivic() {
  if (!map || !ready) return
  countCivic()
  const items = props.showCivic ? props.civicMarkers : []
  const grouped = items.length > 1
  if (grouped) addCivicIcons(map, items)
  const points = civicPoints(grouped ? items : [])
  if (changed('civic-points', points.features)) map.getSource<GeoJSONSource>('civic')?.setData(points)
  for (const layer of ['civic', 'civic-cluster', 'civic-label']) layout(layer, 'visibility', grouped ? 'visible' : 'none')

  // Give a single event its own keyboard target. Multiple events also have
  // an accessible picker, independent of clustering and camera position.
  const item = items.length === 1 ? items[0] : undefined
  if (!changed('civic-marker', [item, prefs.language])) return
  civicMarker?.remove()
  civicMarker = undefined
  if (!item) return
  const { territory } = item
  const { symbol, name } = civicBadge(item)
  const badge = document.createElement('button')
  badge.type = 'button'
  badge.className = 'civic-marker'
  const icon = new Image(24, 24)
  icon.alt = ''
  icon.src = eventImage(symbol)
  badge.append(icon)
  badge.title = name
  badge.setAttribute('aria-label', name)
  badge.addEventListener('click', event => {
    event.stopPropagation()
    emit('civic', item.id, territory.id, territory.name)
  })
  civicMarker = new Marker({ element: badge }).setLngLat([territory.longitude, territory.latitude]).addTo(map)
}

function sameBattle(a: BattleMarker, b: BattleMarker) {
  return a === b || (a.id === b.id && a.status === b.status && a.count === b.count &&
    a.territory.id === b.territory.id && a.territory.name === b.territory.name &&
    a.territory.longitude === b.territory.longitude && a.territory.latitude === b.territory.latitude &&
    a.battles.length === b.battles.length && a.battles.every((entry, i) => {
      const other = b.battles[i]!
      return entry.id === other.id && entry.war === other.war && entry.status === other.status &&
        JSON.stringify(entry.line) === JSON.stringify(other.line)
    }))
}

let impactMarkers = new Map<string, Marker>()
function drawImpacts() {
  if (!map || !ready) return
  if (!props.showBattles || !props.impacts.length) {
    for (const marker of impactMarkers.values()) marker.remove()
    impactMarkers.clear()
    return
  }
  const { project } = viewport(map)
  const battles = new Set(props.battleMarkers.map(b => b.territory.id))
  const seen = new Set<string>()
  const labels = { sea: 'Naval bombardment', air: 'Air raid', missile: 'Missile impact', nuclear: 'Nuclear strike' }
  // Reports arrive newest first. Count each affected territory only once.
  const hits = props.impacts.flatMap(impact => {
    const { territoryId: id, on, kind } = impact
    const location = props.atlasIndex.get(id)
    const point = location?.region ?? location?.country
    if (!point || seen.has(id)) return []
    seen.add(id)
    const title = [t(labels[kind]), location?.region ? localPlace(point.name) : displayCountry(point), t(on)].join(' · ')
    const offset: [number, number] = battles.has(id) ? [20, -17] : [0, 0]
    const { x, y } = project(point)
    return [{ id, point, title, kind, offset, x: x + offset[0], y: y + offset[1] }]
  })
  const next = new Map<string, Marker>()
  // Allow room for the count beside the 24 px star.
  for (const group of groupMarkers(hits, hit => hit, 34)) {
    const { id, point, title, kind, offset } = group[0]!
    const key = JSON.stringify(group.map(hit => [hit.id, hit.title]))
    const old = impactMarkers.get(key)
    if (old) {
      if (old.getOffset().x !== offset[0]) old.setOffset(offset)
      next.set(key, old)
      continue
    }
    const badge = document.createElement(group.length === 1 ? 'button' : 'summary')
    badge.className = 'impact-marker'
    badge.dataset.kind = group.some(hit => hit.kind === 'nuclear') ? 'nuclear' : kind
    badge.textContent = '✶'
    let element = badge
    if (badge instanceof HTMLButtonElement) {
      badge.type = 'button'
      badge.title = title
      badge.onclick = event => {
        event.stopPropagation()
        choose(id, point.name)
      }
    } else {
      const details = document.createElement('details')
      details.className = 'impact-group'
      const count = document.createElement('span')
      count.textContent = String(group.length)
      badge.append(count)
      badge.title = t('Territories hit in the last three days') + ' · ' + group.length
      const menu = document.createElement('div')
      for (const hit of group) {
        const choice = document.createElement('button')
        choice.type = 'button'
        choice.textContent = hit.title
        choice.onclick = () => {
          details.open = false
          choose(hit.id, hit.point.name)
        }
        menu.append(choice)
      }
      details.append(badge, menu)
      details.onclick = event => event.stopPropagation()
      element = details
    }
    badge.setAttribute('aria-label', badge.title)
    next.set(key, new Marker({ element, offset }).setLngLat([point.longitude, point.latitude]).addTo(map))
  }
  for (const [key, marker] of impactMarkers) if (!next.has(key)) marker.remove()
  impactMarkers = next
}

const activeLines = computed(() => props.frontFrame ? [props.frontFrame.marker] :
  visibleBattles.value.filter(b => b.battles.some(entry => entry.line)))
// Load complete outlines at regional scale, independently of the unit
// roster. Tile fragments do not contain the opposite edge of a region.
const terrainView = shallowRef<MapExtent & { regions: Set<string> }>()
function locateTerrain() {
  const view = map
  if (!view || view.getZoom() < detailZoom || !activeLines.value.length) {
    terrainView.value = undefined
    return
  }
  const bounds = view.getBounds()
  const box = { west: bounds.getWest(), east: bounds.getEast(), south: bounds.getSouth(), north: bounds.getNorth() }
  const regions = new Set<string>()
  for (const shape of frontShapes.value)
    if (shape.properties.id && regionInView(shape, box)) regions.add(shape.properties.id)
  terrainView.value = { ...box, regions }
}
watch(activeLines, locateTerrain)
const nearbyFronts = computed<BattleMarker[]>(previous => {
  const view = terrainView.value
  if (!view) return []
  const centre = (view.west + view.east) / 2
  const rows = activeLines.value.filter(({ territory, battles }) => {
    if (view.regions.has(territory.id)) return true
    const lat = territory.latitude, lon = territory.longitude + 360 * Math.round((centre - territory.longitude) / 360)
    const dy = Math.max(...battles.map(b => b.line?.widthKm ?? 0)) * 1.5 / 111
    const dx = dy / Math.max(.05, Math.cos(lat * Math.PI / 180))
    return lon >= view.west - dx && lon <= view.east + dx && lat >= view.south - dy && lat <= view.north + dy
  })
  return previous && previous.length === rows.length && rows.every((m, i) => previous[i] === m) ? previous : rows
})
const detailedControl = computed(() => {
  const ids = new Set<string>()
  if (!props.showFrontControl || props.frontLayer === 'civil' && !props.frontFrame) return ids
  for (const m of nearbyFronts.value) {
    const line = m.battles[0]?.line
    if (m.battles.length === 1 && line?.control?.nonSovereign && line.gaps?.length === line.lanes.length &&
        frontShapes.value.some(area => area.properties.id === m.territory.id)) ids.add(m.territory.id)
  }
  return ids
})
const terrainFailed = ref(false)
const mappedFronts = computed(() => nearbyFronts.value.filter(m =>
  frontShapes.value.some(area => area.properties.id === m.territory.id)))
const closeUp = shallowRef<{ id: string; center: [number, number]; zoom: number }>()
watch([() => mappedFronts.value[0]?.id, () => props.showFrontControl], () => { closeUp.value = undefined })
function focusGround(index: number) {
  const marker = mappedFronts.value[0]
  if (!map || !marker || mappedFronts.value.length !== 1) return
  const duration = reducedMotion() ? 0 : 360
  if (closeUp.value?.id === marker.id) {
    const { center, zoom } = closeUp.value
    closeUp.value = undefined
    map.easeTo({ center, zoom, duration })
    return
  }
  const area = frontShapes.value.find(a => a.properties.id === marker.territory.id)
  const line = marker.battles[0]?.line
  const depth = line?.lanes[index], gap = line?.gaps?.[index]
  if (!area || !line?.control?.nonSovereign || depth == null || gap == null) return
  const point = frontAxis(marker.territory, line)
  const edge = depth + (line.control.nonSovereign === 'A' ? -gap : gap) / 2
  const along = (index + .5) / line.lanes.length
  const center = frontSurface(area, point, line)?.at({ depth: edge, along })
  if (!center) return
  const canvas = map.getCanvas()
  const available = Math.max(220, Math.min(canvas.clientWidth - 80, canvas.clientHeight - 190))
  const scale = 40075 * Math.cos(center[1] * Math.PI / 180) * available * line.lanes.length / (512 * Math.max(.25, line.widthKm))
  closeUp.value = { id: marker.id, center: map.getCenter().toArray(), zoom: map.getZoom() }
  map.easeTo({ center, zoom: Math.min(map.getMaxZoom(), Math.max(map.getZoom(), Math.log2(scale))), duration })
}
const terrainRetry = ref(0)
watch([() => nearbyFronts.value.map(m => m.territory.id).sort().join(','), terrainRetry], async ([ids], _, cleanup) => {
  let valid = true
  cleanup(() => { valid = false })
  terrainFailed.value = false
  if (!ids) {
    if (frontShapes.value.length) frontShapes.value = []
    return
  }
  const known = new Map(frontShapes.value.map(s => [s.properties.id, s]))
  const rows = await Promise.allSettled(nearbyFronts.value.map(m =>
    known.get(m.territory.id) ?? frontLand(m.territory, useTiles, props.scenario.map === 'fiction')))
  if (!valid) return
  frontShapes.value = rows.flatMap(r => r.status === 'fulfilled' && r.value ? [r.value] : [])
  terrainFailed.value = frontShapes.value.length < rows.length
})
const fronts = computed(() => {
  if (!props.showAdministration) return []
  const active = new Set(props.battleMarkers.filter(b => b.battles.some(entry => entry.line)).map(b => b.territory.id))
  const rows = props.occupations.filter(o => !active.has(o.regionId))
  const ids = new Set(rows.map(o => o.regionId))
  return [...rows, ...(props.constitution?.order?.zones ?? []).filter(z =>
    z.status === 'Front' && z.share > 0 && !ids.has(z.region) && !active.has(z.region)).map(z => ({
    regionId: z.region, sovereign: z.sovereign, controller: z.controller
  }))]
})
const frontLayers = ['front-lines', 'front-halo', 'front-past', 'front-heat', 'front-exposure', 'front-control', 'front-supply', 'front-movement']
// Only the missing regions depend on which vector tiles are in view.
const tiledFronts = computed(() => {
  const ids = new Set(activeLines.value.map(m => m.territory.id))
  for (const shape of frontShapes.value) if (shape.properties.id) ids.delete(shape.properties.id)
  return ids
})
let frontDirty = true
let hasFronts = false
let publishedFullShapes = false
function drawFronts(view: MapLibreMap) {
  if (!frontDirty || view.isMoving()) return
  const source = view.getSource<GeoJSONSource>('front-lines')
  if (!source) return
  if ((!fronts.value.length && !activeLines.value.length) || view.getZoom() < 3) {
    if (hasFronts) {
      for (const id of frontLayers) layout(id, 'visibility', 'none')
      source.setData({ type: 'FeatureCollection', features: [] })
    }
    frontDirty = hasFronts = publishedFullShapes = false
    return
  }
  const detail = useTiles && view.getZoom() >= detailZoom
  const layer = detail ? 'countries' : 'regions'
  const needsTiles = fronts.value.length || tiledFronts.value.size
  if (needsTiles && !view.isSourceLoaded(layer)) return
  const shapes = needsTiles ? view.querySourceFeatures(layer, useTiles ? { sourceLayer: detail ? 'regions' : 'atlas' } : {}) : []
  const partial = tiledFronts.value.size ? shapes.filter(s => tiledFronts.value.has(s.properties.id)) : []
  // A pan can enter the tip of a long region before its centre approaches
  // the screen. Reuse the tiles already needed for the initial line.
  const box = terrainView.value
  if (box && partial.length && view.getZoom() >= detailZoom) {
    const regions = new Set(box.regions)
    for (const area of partial)
      if (!regions.has(area.properties.id) && regionInView(area, box)) regions.add(area.properties.id)
    if (regions.size > box.regions.size) terrainView.value = { ...box, regions }
  }
  // A pan inside a complete region changes screen coordinates only. No
  // fresh clipping, worker data transfer or source invalidation is needed.
  const fullOnly = !fronts.value.length && !partial.length
  frontDirty = false
  if (fullOnly && publishedFullShapes) return
  publishedFullShapes = fullOnly
  const layerMode = props.showBattles ? props.frontLayer : 'current'
  const historical = layerMode === 'week' || layerMode === 'month' || layerMode === 'quarter'
  const lines = contactLines(fronts.value.length ? shapes : [], fronts.value, ownerId)
  if (activeLines.value.length) {
    const local = partial.length ? [...frontShapes.value, ...partial] : frontShapes.value
    if (historical) lines.features.push(...sectorLines(local, activeLines.value, layerMode).features)
    const today = sectorLines(local, activeLines.value, historical ? 'current' : layerMode)
    for (const feature of today.features) {
      const { control, controller } = feature.properties ?? {}
      if (!control) lines.features.push(feature)
      else if (props.showFrontControl) {
        const pattern = controller ? occupationPattern(view, countryFill(controller), control) : 'control-' + control
        // The surface is cached independently of the active map palette.
        lines.features.push({ ...feature, properties: { ...feature.properties, pattern } })
      }
    }
    for (const feature of fieldPaths(activeLines.value, layerMode, id => props.atlasIndex.get(id)?.region, local)) {
      if (feature.properties?.country) feature.properties.color = unitColor(feature.properties.country)
      lines.features.push(feature)
    }
  }
  if (hasFronts || lines.features.length) source.setData(lines)
  if (hasFronts !== !!lines.features.length) {
    for (const id of frontLayers) layout(id, 'visibility', lines.features.length ? 'visible' : 'none')
  }
  hasFronts = !!lines.features.length
}
const gains = computed(() => new Map(props.showAdministration ?
  (props.constitution?.order?.zones ?? []).filter(z => z.status === 'Front' && z.share > 0)
    .map(z => [z.region, Math.round(100 * z.share)]) : []))

function drawBattles() {
  if (!map || !ready) return
  // Only merge markers whose hit areas would overlap, with room for their count.
  const separation = Math.max(24, activitySize(map.getZoom())) + 4
  const { project } = viewport(map)
  const groups = groupMarkers(props.showBattles ? props.battleMarkers : [], battle => project(battle.territory), separation)
  const next = new Map<string, BattleGroup>()
  for (const group of groups) {
    const key = group[0]!.territory.id
    const existing = battleMapMarkers.get(key)
    const gain = gains.value.get(key)
    const progress = gain == null || group.length > 1 ? '' : gain + '%'
    if (existing && existing.marker.getElement().dataset.gain === progress &&
        existing.language === prefs.language && existing.entries.length === group.length &&
        group.every((battle, i) => sameBattle(battle, existing.entries[i]!))) {
      next.set(key, existing)
      continue
    }
    const { id, territory, status } = group[0]!
    const count = group.reduce((sum, item) => sum + item.count, 0)
    const icon = new Image(30, 30)
    icon.alt = ''
    icon.src = eventImage('battle')
    let element: HTMLElement
    if (count === 1) {
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'battle-marker'
      button.dataset.status = status
      button.append(icon)
      button.title = t('Battle in') + ' ' + localPlace(territory.name) + ' · ' + t(status)
      const line = group[0]?.battles[0]?.line
      if (line) {
        button.style.setProperty('--heat',String(Math.min(1,line.intensity/100)))
        button.title += ' · ' + t(line.phase) + ' · ' + t('Intensity') + ' ' + line.intensity + '%' +
          ' · ' + t('Supply A / B') + ' ' + line.supplyA + '% / ' + line.supplyB + '%'
        if (line.hours?.length) button.title += ' · ' + t('Sectors in combat') + ' ' +
          line.hours.filter(h => h > 0).length + '/' + line.hours.length
        if (line.week != null) button.title += ' · ' + t('Side A change in points') + ' · 7 d ' + line.week
        if (line.month != null) button.title += ' · 30 d ' + line.month
        if (line.quarter != null) button.title += ' · 90 d ' + line.quarter
        if (props.frontLayer === 'supply') button.title += ' · ' + t('Route congestion') + ' ' +
          (line.loadA ?? 0) + '% / ' + (line.loadB ?? 0) + '%'
      }
      button.setAttribute('aria-label', button.title)
      button.addEventListener('click', event => {
        event.stopPropagation()
        emit('battle', id, territory.id, territory.name)
      })
      element = button
    } else {
      const details = document.createElement('details')
      details.className = 'battle-group'
      const summary = document.createElement('summary')
      summary.className = 'battle-marker'
      summary.dataset.status = group.some(b => b.status === 'Active') ? 'Active' : status
      const total = document.createElement('span')
      total.textContent = String(count)
      summary.append(icon, total)
      summary.title = t('Active battles') + ' · ' + count + ' · ' + group.map(b => localPlace(b.territory.name)).join(', ')
      summary.setAttribute('aria-label', summary.title)
      const menu = document.createElement('div')
      details.append(summary, menu)
      details.addEventListener('click', event => event.stopPropagation())
      for (const item of group) for (const battle of item.battles) {
        const choice = document.createElement('button')
        choice.type = 'button'
        choice.textContent = [localPlace(item.territory.name), battle.war, t(battle.status)].join(' · ')
        choice.addEventListener('click', () => {
          details.open = false
          emit('battle', battle.id, item.territory.id, item.territory.name)
        })
        menu.append(choice)
      }
      element = details
    }
    element.dataset.gain = progress
    if (progress) {
      const trigger = element.querySelector('summary') ?? element
      const amount = document.createElement('small')
      amount.textContent = progress
      amount.className = 'front-share'
      trigger.append(amount)
      trigger.title += ' · ' + t('Partial control') + ' ' + progress
      trigger.setAttribute('aria-label', trigger.title)
    }
    const marker = new Marker({ element }).setLngLat([territory.longitude, territory.latitude]).addTo(map)
    next.set(key, { marker, entries: group, language: prefs.language })
  }
  for (const [key, entry] of battleMapMarkers) if (next.get(key) !== entry) entry.marker.remove()
  battleMapMarkers = next
}

function militarySiteVisible(entry: MilitaryMarker) {
  return entry.approximateSite && zoom.value >= 4 &&
    (entry.service === 'Navy' ? props.showMilitaryPorts : entry.service === 'Air' ? props.showMilitaryAirfields : props.showStations)
}

function siteSymbol(kind: SiteKind, use: 'military' | 'shared' | 'infrastructure', restricted = false) {
  const image = new Image(24, 24)
  image.alt = ''
  image.draggable = false
  image.src = siteImage(kind, use, restricted)
  return image
}

function militarySiteKind(service: string): SiteKind {
  if (service === 'Air') return 'airport'
  if (service === 'Navy') return 'port'
  return service === 'Joint' ? 'joint' : 'base'
}

// Read the backing buffer instead of forcing layout after each group of DOM markers.
function viewport(view: MapLibreMap) {
  const canvas = view.getCanvas()
  const ratio = view.getPixelRatio()
  const width = canvas.width / ratio
  const height = canvas.height / ratio
  const center = view.getCenter().lng
  const longitude = (point: Position) => point.longitude + 360 * Math.round((center - point.longitude) / 360)
  const project = (point: Position) => view.project([longitude(point), point.latitude])
  // Discard distant points before sorting and projecting. Leave enough room
  // for offset badges and collisions across the edge of the screen.
  if (view.getZoom() < 4 || view.getPitch() || view.getBearing()) {
    return { width, height, longitude, project, nearby: () => true }
  }
  const nw = view.unproject([-128, -128])
  const se = view.unproject([width + 128, height + 128])
  const nearby = (point: Position) => {
    if (point.latitude < se.lat || point.latitude > nw.lat) return false
    const lng = longitude(point)
    return lng >= nw.lng && lng <= se.lng
  }
  return { width, height, longitude, project, nearby }
}

function flagIcon(id: string) {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  const use = document.createElementNS(svg.namespaceURI, 'use')
  svg.setAttribute('viewBox', '0 0 640 480')
  svg.setAttribute('aria-hidden', 'true')
  use.setAttribute('href', flagAsset(id))
  use.setAttribute('width', '100%')
  use.setAttribute('height', '100%')
  svg.append(use)
  return svg
}

// A city state may occupy less than a pixel at world scale. Keep one flag
// anchored to the territory during a diplomatic review, including after a pan.
let recognitionPin: Marker | undefined
watch([frontMap, () => props.recognition, () => props.atlasIndex, () => prefs.language], ([view, id], _, cleanup) => {
  const country = id ? props.atlasIndex.get(id)?.country : undefined
  if (!view || !id || !country?.flag) return
  const badge = document.createElement('button')
  badge.type = 'button'
  badge.className = 'recognition-pin'
  badge.title = displayCountry(country)
  badge.setAttribute('aria-label', badge.title)
  badge.append(flagIcon(country.flag))
  badge.addEventListener('click', event => { event.stopPropagation(); emit('recognitionHome') })
  recognitionPin = new Marker({ element: badge, anchor: 'bottom' })
    .setLngLat([country.longitude, country.latitude]).addTo(view)
  cleanup(() => {
    recognitionPin?.remove()
    recognitionPin = undefined
  })
})

function unitIcon(navy: boolean) {
  const icon = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  const path = document.createElementNS(icon.namespaceURI, 'path')
  icon.classList.add('unit-icon')
  icon.setAttribute('viewBox', '0 0 16 16')
  icon.setAttribute('aria-hidden', 'true')
  path.setAttribute('fill', 'currentColor')
  path.setAttribute('d', unitIconPath(navy))
  icon.append(path)
  return icon
}

function unitCount(personnel: number) {
  return compactMilitaryCount.format(personnel).replace(/K$/, 'k')
}

const armyScale = computed(() => props.scenario.map !== 'earth' || zoom.value >= 5 ? 'detail' :
  zoom.value < 3.5 ? 'country' : 'region')
const rankedArmies = computed(() => {
  if (!props.showMilitary) return []
  const rows = armyBadges(props.militaryMarkers, armyScale.value)
  if (armyScale.value === 'country' || !props.selected) return rows
  // Resolve competing occupants first. Give the selected country's regional
  // badges space before a neighbouring badge can take the same screen slot.
  const selected = ownerId(props.selected) ?? props.selected
  return [...rows.filter(row => row.countryId === selected), ...rows.filter(row => row.countryId !== selected)]
})

const groupDialog = ref<HTMLDialogElement>()
const activeGroup = shallowRef<{ national: boolean; rows: MilitaryMarker[] }>()
function inspectGroup(item: MilitaryMarker) {
  groupDialog.value?.close()
  if (activeGroup.value?.national) emit('military', item.countryId, item.country)
  else emit('army', item.countryId, item.territory.id, item.territory.name)
}
function armyName(row: MilitaryMarker) {
  return displayCountry({ id: row.countryId, name: row.country })
}
function drawMilitary() {
  if (!map || !ready) return
  const next = new Map<string, Marker>()
  const view = map
  // Keep the button (and keyboard focus) while its count or tooltip changes.
  // Position, icon and anchor changes still go through normal collision placement.
  function drawUnit(kind: 'country' | 'region' | 'fleet', item: MilitaryMarker, anchor: Position,
    offset: readonly [number, number], count?: string) {
    const national = kind === 'country'
    const navy = kind === 'fleet' || (!national && item.service === 'Navy')
    const key = JSON.stringify([kind, item.countryId, national ? null : item.territory.id, item.flag,
      navy, anchor.longitude, anchor.latitude])
    let marker = militaryMapMarkers.get(key)
    if (!marker) {
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'military-marker'
      if (national) {
        button.classList.add('national-summary')
        button.dataset.country = item.countryId
      }
      if (navy) button.classList.add('naval-summary')
      if (kind === 'region') {
        button.dataset.armyRegion = item.territory.id
        button.dataset.armyCountry = item.countryId
      } else if (kind === 'fleet') {
        button.dataset.navalCountry = item.countryId
        button.dataset.navalRegion = item.territory.id
      }
      button.append(unitIcon(navy))
      if (item.flag) button.append(flagIcon(item.flag))
      button.append(document.createTextNode(''))
      marker = new Marker({ element: button, offset: [...offset], anchor: national ? 'center' : 'bottom' })
        .setLngLat([anchor.longitude, anchor.latitude]).addTo(view)
    } else {
      // Moving aside for a newly placed name must not drop keyboard focus.
      const current = marker.getOffset()
      if (current.x !== offset[0] || current.y !== offset[1]) marker.setOffset([...offset])
    }
    next.set(key, marker)
    marker.getElement().style.setProperty('--army-ink', unitColor(item.countryId))
    const previous = unitLabels.get(marker)
    if (previous?.item === item && previous.language === prefs.language) return
    const button = marker.getElement()
    let label = displayCountry({ id: item.countryId, name: item.country })
    if (kind === 'fleet') {
      label += ' · ' + t('Navy')
      if (item.submarines) label += ' · ' + t('Submarines') + ' ' + militaryCount.format(item.submarines)
    }
    let title = label + (national ? '' : ' · ' + localPlace(item.territory.name)) +
      ' · ' + militaryCount.format(item.personnel) + ' ' + t('personnel')
    if (kind === 'fleet' && item.aircraftCarriers)
      title += ' · ' + t('Aircraft carriers') + ' ' + militaryCount.format(item.aircraftCarriers)
    if (button.title !== title) {
      button.title = title
      button.setAttribute('aria-label', kind === 'fleet' && props.scenario.map !== 'earth' ? label : title)
    }
    const text = count ?? unitCount(item.personnel)
    if (button.lastChild!.nodeValue !== text) button.lastChild!.nodeValue = text
    button.onclick = event => {
      event.stopPropagation()
      if (kind === 'fleet') emit('fleet', item)
      else if (national) emit('military', item.countryId, item.country)
      else emit('army', item.countryId, item.territory.id, item.territory.name)
    }
    unitLabels.set(marker, { item, language: prefs.language })
  }
  const { width, height, project, nearby } = viewport(view)
  const selectedCountry = ownerId(props.selected) ?? props.selected
  const overview = armyScale.value === 'country'
  const armies = rankedArmies.value
  const shown = new Set<MilitaryMarker>()
  // A style change can temporarily invalidate the country tiles. Keep the
  // current markers until the render handler can place the next set safely.
  if (overview && armies.length && (view.isMoving() || !view.isSourceLoaded('countries'))) {
    namesChanged = true
    return
  }
  const reserved = new ScreenIndex<{ x: number; y: number }>()
  if (props.showBattles) {
    for (const battle of props.battleMarkers) if (nearby(battle.territory)) {
      const p = project(battle.territory)
      reserved.add(p)
      if (gains.value.has(battle.territory.id)) reserved.add({ x: p.x, y: p.y + 20 })
    }
    for (const marker of impactMarkers.values()) {
      const p = view.project(marker.getLngLat())
      const d = marker.getOffset()
      reserved.add({ x: p.x + d.x, y: p.y + d.y })
    }
  }
  const stride = Math.max(24, activitySize(view.getZoom()) + 3)
  // Reserve the actual screen footprints. At world scale a queue of
  // transports can obscure an entire front. Routes stay visible, and the
  // tracked transport is always selectable, even over a battle.
  const compact = props.scenario.map === 'earth' && view.getZoom() < 5
  for (const { item, lon, latitude, column, atBattle } of journeyLayout.value) {
    const point = project({ longitude: lon, latitude })
    point.x += column * stride
    if (atBattle) point.y += stride
    const crowded = compact && reserved.some(point.x, point.y, stride, stride,
      p => Math.abs(point.x - p.x) < stride && Math.abs(point.y - p.y) < stride)
    journeyMarkers.get(item.id)?.marker.getElement().classList.toggle('crowded', crowded)
    if (!crowded || props.activeJourney === item.id) reserved.add(point)
  }
  // Use screen-space bounds without measuring button layout on every pan.
  type Box = { x: number; y: number; halfWidth: number; halfHeight: number }
  const occupied = new ScreenIndex<Box>()
  const reserveBox = (box: Box) => occupied.add(box, box.halfWidth, box.halfHeight)
  for (const { territory, available } of props.nuclearReserves) {
    const { x, y } = project(territory)
    reserveBox({ x, y, halfWidth: 12 + String(available).length * 3, halfHeight: 9 })
  }
  // Ease the transition from country totals to dense regional labels.
  const gap = props.scenario.map === 'earth' ? Math.min(30, Math.max(0, (5.5 - zoom.value) * 15)) : 0
  const overlaps = (x: number, y: number, halfWidth: number, halfHeight: number, spacing = 0) =>
    occupied.some(x, y, halfWidth + 2 + spacing, halfHeight + 2 + spacing, p => Math.abs(p.x - x) < halfWidth + p.halfWidth + 2 + spacing && Math.abs(p.y - y) < halfHeight + p.halfHeight + 2 + spacing) ||
    reserved.some(x, y, halfWidth + 16, halfHeight + Math.max(14, stride / 2), p => Math.abs(p.x - x) < halfWidth + 16 && Math.abs(p.y - y) < halfHeight + Math.max(14, stride / 2))
  const normalOffsets = [[0, -14], [0, 29], [0, -36], [0, 51], [28, 12], [-28, 12], [25, -16], [-25, -16], [25, 34], [-25, 34]] as const
  const offsets = props.scenario.map === 'earth' ? [[0, 9] as const, ...normalOffsets] : normalOffsets
  const focusedOffsets = [...offsets, [0, -55], [0, 72], [44, 9], [-44, 9],
    [36, -32], [-36, -32], [36, 50], [-36, 50]] as const
  for (const entry of overview ? [] : armies) {
    if (!nearby(entry.territory)) continue
    if(width<600 && zoom.value<5 && shown.size>=4)break
    const { x, y } = project(entry.territory)
    if (x < -32 || x > width + 32 || y < -25 || y > height + 40) continue
    const count = unitCount(entry.personnel)
    const halfWidth = 13 + (entry.flag ? 8 : 0) + count.length * 2.9
    const cy = y + offsets[0]![1] - 9
    const alternate = entry.countryId === selectedCountry || zoom.value >= 5 || coversName(x, cy, halfWidth, 9) ||
      reserved.some(x, cy, halfWidth + 16, 24, p => Math.abs(p.x - x) < halfWidth + 16 && Math.abs(p.y - cy) < 24)
    const candidates = entry.countryId === selectedCountry && props.scenario.map === 'earth' ? focusedOffsets :
      alternate ? offsets : offsets.slice(0, 1)
    const free = candidates.filter(([dx, dy]) =>
      !overlaps(x + dx, y + dy - 9, halfWidth, 9, entry.countryId === selectedCountry ? 0 : gap))
    const offset = free.find(([dx, dy]) => !coversName(x + dx, y + dy - 9, halfWidth, 9))
    if (!offset) continue
    reserveBox({ x: x + offset[0], y: y + offset[1] - 9, halfWidth, halfHeight: 9 })
    drawUnit('region', entry, entry.territory, offset, count)
    shown.add(entry)
  }
  if (overview && armies.length) {
    const limit = zoom.value < 2 ? (width<640?2:6) : zoom.value < 3 ? (width<640?5:18) : armies.length
    const priority = armies.find(entry => entry.countryId === selectedCountry)
    const candidates = armies.slice(0, limit)
    if (priority && !candidates.includes(priority)) candidates.push(priority)
    const existing = new Set<string>()
    for (const marker of militaryMapMarkers.values()) {
      const id = marker.getElement().dataset.country
      if (id) existing.add(id)
    }
    const positions = [0, -22, 22, -30, 30, -40, 40, -52, 52, -64, 64].map(y => [0, y] as const)
    const alternatives = [-24, 24, -45, 45].flatMap(x => [0, -24, 24, -40, 40].map(y => [x, y] as const))
    for (const item of candidates) {
      const anchor = props.atlasIndex.get(item.countryId)?.country ?? item.territory
      const { x, y } = project(anchor)
      if (x < 32 || x > width - 32) continue
      // Name placement can finish after the first frame. Keep an existing
      // button reachable while its label settles, including before focus.
      const fits = ([dx, dy]: readonly [number, number], relaxed = false) => {
        const cx = x + dx, cy = y + dy
        return cx >= 32 && cx <= width - 32 && cy >= 12 && cy <= height - 12 &&
          (relaxed || !coversName(cx, cy, 44, 11)) &&
          !occupied.some(cx, cy, 112, 64, point => Math.abs(point.x - cx) < 112 && Math.abs(point.y - cy) < 64) &&
          !reserved.some(cx, cy, 55, 32, point => Math.abs(point.x - cx) < 55 && Math.abs(point.y - cy) < 32) &&
          insideCountry(view, item.countryId, cx, cy)
      }
      const offset = positions.find(p => fits(p)) ?? alternatives.find(p => fits(p)) ??
        (existing.has(item.countryId) ? positions.find(p => fits(p, true)) : undefined)
      if (!offset) continue
      reserveBox({ x: x + offset[0], y: y + offset[1], halfWidth: 42, halfHeight: 11 })
      drawUnit('country', item, anchor, offset)
      shown.add(item)
    }
  }
  const fleets = props.showMilitary ? props.militaryMarkers.filter(item =>
    item.national && item.service === 'Navy' && (!overview || item.countryId === selectedCountry) && nearby(item.territory)) : []
  fleets.sort((a, b) => Number(b.countryId === selectedCountry) - Number(a.countryId === selectedCountry) ||
    (b.aircraftCarriers ?? 0) - (a.aircraftCarriers ?? 0) || b.personnel - a.personnel)
  const fleetOffsets = [[42, 18], [-42, 18], [0, 40], [45, -36], [-45, -36], [0, 62]] as const
  for (const fleet of fleets) {
    const { x, y } = project(fleet.territory)
    if (x < 0 || x > width || y < 0 || y > height) continue
    const count = unitCount(fleet.personnel)
    const halfWidth = 13 + (fleet.flag ? 8 : 0) + count.length * 2.9
    const exit = inlandExits[fleet.territory.id]
    let candidates: readonly (readonly [number, number])[] = fleetOffsets
    if (exit) {
      const target = project(exit)
      const dx = target.x - x, dy = target.y - y
      const length = Math.max(1, Math.hypot(dx, dy))
      candidates = [32, 16, 0, 48, 64].map(d => {
        const scale = Math.min(0.9, d / length)
        return [Math.round(dx * scale), 9 + Math.round(dy * scale)] as const
      })
    }
    const free = candidates.filter(([dx, dy]) =>
      !overlaps(x + dx, y + dy - 9, halfWidth, 9, fleet.countryId === selectedCountry ? 0 : gap))
    let offset = free.find(([dx, dy]) => !coversName(x + dx, y + dy - 9, halfWidth, 9))
    // A coastal cell can sit almost on the sector centre. Try a short shift
    // within visible water if the first choices would cover another badge.
    if (!offset && exit && !view.isMoving() && view.isSourceLoaded('countries')) {
      offset = normalOffsets.find(([dx, dy]) => {
        const cx = x + dx, cy = y + dy - 9
        if (cx < 0 || cy < 0 || cx > width || cy > height || overlaps(cx, cy, halfWidth, 9) ||
            coversName(cx, cy, halfWidth, 9)) return false
        const layers = view.queryRenderedFeatures([cx, cy], { layers: ['countries-fill', 'lakes', 'lake-sectors'] })
        return layers.some(f => f.layer.id === 'lake-sectors' || f.layer.id === 'lakes') ||
          !layers.some(f => f.layer.id === 'countries-fill')
      })
    }
    if (!offset && fleet.countryId === selectedCountry) offset = free[0]
    if (!offset) continue
    reserveBox({ x: x + offset[0], y: y + offset[1] - 9, halfWidth, halfHeight: 9 })
    drawUnit('fleet', fleet, fleet.territory, offset, count)
  }
  const sites = new Map<string, MilitaryMarker[]>()
  for (const entry of props.militaryMarkers) {
    if (!militarySiteVisible(entry) || (entry.sharedTerminalId && props.showTerminals)) continue
    // Port symbols have a fixed geographic anchor. Do not mix them into an
    // offset group at the regional capital with land bases and airfields.
    const key = entry.territory.id + (entry.service === 'Navy' ? '/port' : '')
    if (!sites.has(key)) sites.set(key, [])
    sites.get(key)!.push(entry)
  }
  const siteOffsets: [number, number][] = [[0, 17], [0, 2], [-15, 15], [15, 15], [0, 30]]
  // At close range a fleet label and a port can still share one region anchor.
  if (zoom.value >= 6) siteOffsets.push([0, 36], [0, -48])
  for (const rows of sites.values()) {
    const entry = rows[0]!
    const port = entry.service === 'Navy'
    const location = port ? portPoint(entry.territory, entry.territory.id) : entry.territory
    if (!location || !nearby(location)) continue
    const foreign = rows.find(row => row.administrator && row.countryId !== row.administrator)
    const point = project(location)
    if (point.x < -30 || point.y < -30 || point.x > width + 30 || point.y > height + 30) continue
    const kinds = [...new Set(rows.map(row => militarySiteKind(row.service)))]
    const place = () => {
      const halfHeight = Math.max(12, 12 * siteScale(zoom.value))
      const halfWidth = halfHeight + (kinds.length - 1) * (halfHeight - 2) + (rows.length > 1 ? 5 : 0) + (foreign ? 10 : 0)
      const offsets: [number, number][] = port ? [[0, 0]] : siteOffsets
      const offset = offsets.find(([dx, dy]) => !overlaps(point.x + dx, point.y + dy, halfWidth, halfHeight) &&
        !coversName(point.x + dx, point.y + dy, halfWidth, halfHeight))
      if (offset) reserveBox({ x: point.x + offset[0], y: point.y + offset[1], halfWidth, halfHeight })
      return offset
    }
    let offset = place()
    if (!offset && kinds.length > 1) {
      kinds.splice(1)
      offset = place()
    }
    if (!offset) continue
    const key = JSON.stringify(['military-site', location, entry.territory.name, prefs.language, kinds, offset,
      rows.map(row => [row.countryId, row.country, row.flag, row.administrator, row.siteName, row.service])])
    const existing = militaryMapMarkers.get(key)
    if (existing) {
      next.set(key, existing)
      continue
    }
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-site map-site'
    if (port) button.dataset.portRegion = entry.territory.id
    for (const kind of kinds) {
      button.append(siteSymbol(kind, 'military'))
    }
    if (rows.length > 1) button.append(String(rows.length))
    if (foreign?.flag) button.prepend(flagIcon(foreign.flag))
    else if (foreign) button.append(' ' + foreign.countryId)
    button.title = localPlace(entry.territory.name) + ' · ' + rows.map(row =>
      (row.siteName ?? t(row.service)) + (row.administrator && row.administrator !== row.countryId
        ? ' · ' + displayCountry({ id: row.countryId, name: row.country }) : '')).join(' / ')
    button.setAttribute('aria-label', button.title)
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('military', entry.territory.id, entry.territory.name)
    })
    next.set(key, new Marker({ element: button, offset: [...offset] })
      .setLngLat([location.longitude, location.latitude]).addTo(view))
  }
  // Colliding totals remain accessible without presenting neighbouring forces
  // as one army. The number in the round badge counts entries, never personnel.
  if (armyScale.value !== 'detail' && armies.length) {
    const anchor = (row: MilitaryMarker) => overview ? props.atlasIndex.get(row.countryId)?.country ?? row.territory : row.territory
    const hidden = armies.filter(row => !shown.has(row) && nearby(anchor(row)))
    const radius = Math.max(48, Math.round((width<640?178:145) - zoom.value * 19))
    for (const { x, y, members } of groupArmies(hidden, row => project(anchor(row)), radius)) {
      if (members.length < 2 || x < 0 || y < 0 || x > width || y > height) continue
      const spot = [[0, 0], [0, -29], [0, 29], [-33, 0], [33, 0], [32, -26], [-32, 26]] as const
      const offset = spot.find(([dx, dy]) => x + dx > 16 && x + dx < width - 16 && y + dy > 16 && y + dy < height - 16 &&
        !overlaps(x + dx, y + dy, 16, 16, 6) && !coversName(x + dx, y + dy, 16, 16))
      if (!offset) continue
      reserveBox({ x: x + offset[0], y: y + offset[1], halfWidth: 16, halfHeight: 16 })
      const point = anchor(members[0]!)
      const key = 'group/' + overview + '/' + point.longitude + '/' + point.latitude
      let marker = militaryMapMarkers.get(key)
      if (!marker) {
        const node = document.createElement('button')
        node.type = 'button'
        node.className = 'army-cluster'
        node.setAttribute('aria-haspopup', 'dialog')
        marker = new Marker({ element: node, offset: [...offset] }).setLngLat([point.longitude, point.latitude]).addTo(view)
      } else if (marker.getOffset().x !== offset[0] || marker.getOffset().y !== offset[1]) marker.setOffset([...offset])
      const button = marker.getElement()
      const title = t(overview ? 'Nearby armies' : 'Nearby garrisons') + ' · ' + members.length + ' · ' +
        members.slice(0, 4).map(row => overview ? armyName(row) : localPlace(row.territory.name)).join(', ') +
        (members.length > 4 ? '…' : '')
      if (button.title !== title) {
        button.textContent = String(members.length)
        button.dataset.kind = overview?'army':'garrison'
        button.title = title
        button.setAttribute('aria-label', title)
      }
      button.onclick = event => {
        event.stopPropagation()
        activeGroup.value = { national: overview, rows: members }
        groupDialog.value?.showModal()
      }
      next.set(key, marker)
    }
  }
  for (const [key, marker] of militaryMapMarkers) if (!next.has(key)) marker.remove()
  militaryMapMarkers = next
  strategicOverlay.value?.refreshLayout()
}

const militaryCount = numberFormat()
const compactMilitaryCount = numberFormat({ notation: 'compact', maximumFractionDigits: 1 })

const mappedTerminals = computed(() => {
  if (!props.showTerminals || !props.civilTransport) return []
  return props.civilTransport.terminals.flatMap(row => {
    const terminal = terminalPosition(row.terminal)
    return terminal ? [{ ...row, terminal }] : []
  })
})

const terminalOrder = computed(() => terminalRanks(mappedTerminals.value.map(row => row.terminal)))

const terminalRows = computed(() => {
  if (!props.showTerminals || !props.civilTransport) return []
  const shared = new Map<string, MilitaryMarker[]>()
  for (const site of props.militaryMarkers) {
    if (!site.sharedTerminalId || !militarySiteVisible(site)) continue
    const entries = shared.get(site.sharedTerminalId) ?? []
    entries.push(site)
    shared.set(site.sharedTerminalId, entries)
  }
  const selected = ownerId(props.selected)
  return mappedTerminals.value.map(({ terminal, activity, activeRestriction }) => {
    const joint = shared.get(terminal.id) ?? []
    const restricted = !!(activeRestriction || activity?.causeId)
    const priority = terminal.regionId === props.selected ? 3 :
      selected && ownerId(terminal.regionId) === selected ? 2 : restricted ? 1 : 0
    const key = JSON.stringify([prefs.language, terminal.id, terminal.name, terminal.latitude, terminal.longitude,
      terminal.mode, terminal.regionId, activeRestriction, restricted, joint.map(s => [s.country, s.territory.id, s.territory.name])])
    const rank = terminalOrder.value.get(terminal.id) ?? Infinity
    return { terminal, restricted, activeRestriction, joint, key, priority, rank }
  }).sort((a, b) => b.priority - a.priority || a.rank - b.rank ||
    b.terminal.monthlyCapacity.passengers - a.terminal.monthlyCapacity.passengers)
})

function drawTerminals() {
  if (!map || !ready) return
  const visible = new Set<string>()
  const batch = badgeBatch(map, 'terminal-badges')
  const options: Badge[] = []
  if (terminalRows.value.length) {
    const { width, height, longitude, nearby } = viewport(map)
    const overview = props.scenario.map === 'earth' && zoom.value < infrastructureZoom
    const limit = hubLimit(zoom.value)
    const spacing = 24 * siteScale(zoom.value) + 4
    const occupied = new Spacing(spacing, spacing)
    for (const { terminal, restricted, activeRestriction, joint, key, rank } of terminalRows.value) {
      if ((overview && rank >= limit) || !nearby(terminal)) continue
      const lon = longitude(terminal)
      const point = map.project([lon, terminal.latitude])
      // Include a margin so adjacent terminals enter the screen during a drag.
      if (point.x < -64 || point.x > width + 64 || point.y < -64 || point.y > height + 64) continue
      if (overview && !occupied.take(point.x, point.y)) continue
      const title = localPlace(terminal.name) + (activeRestriction === 'blockade' ? ' · ' + t('Naval blockade') :
        activeRestriction === 'conflict' ? ' · ' + t('Conflict disruption') : '')
      if (!joint.length) {
        const badge: Badge = { kind: 'terminal', id: terminal.id, regionId: terminal.regionId, name: terminal.name,
          site: terminal.mode, title, restricted }
        batch.add(badge, lon, terminal.latitude)
        options.push(badge)
        continue
      }
      visible.add(key)
      if (terminalMarkers.has(key)) continue
      const label = document.createElement('button')
      label.type = 'button'
      label.title = title
      label.addEventListener('click', event => {
        event.stopPropagation()
        emit('terminal', terminal.id, terminal.regionId)
      })
      label.setAttribute('aria-label', t('Civil use') + ' · ' + title)
      const details = document.createElement('details')
      details.className = 'terminal-marker shared-terminal'
      const summary = document.createElement('summary')
      summary.className = 'map-site'
      summary.append(siteSymbol(terminal.mode, 'shared', restricted))
      summary.title = title + ' · ' + t('Shared civil and military use')
      summary.setAttribute('aria-label', summary.title)
      label.textContent = t('Civil use')
      const menu = document.createElement('div')
      menu.append(label)
      details.append(summary, menu)
      details.addEventListener('click', event => event.stopPropagation())
      for (const site of joint) {
        const button = document.createElement('button')
        button.type = 'button'
        button.textContent = t('Military') + ' · ' + displayCountry({ id: site.countryId, name: site.country })
        button.addEventListener('click', () => emit('military', site.territory.id, site.territory.name))
        menu.append(button)
      }
      terminalMarkers.set(key, new Marker({ element: details }).setLngLat([lon, terminal.latitude]).addTo(map))
    }
  }
  if (options.length || terminalChoices.value.length) batch.publish()
  terminalChoices.value = options
  for (const [key, marker] of terminalMarkers) {
    if (visible.has(key)) continue
    marker.remove()
    terminalMarkers.delete(key)
  }
}

function drawFoodTraffic() {
  if (!map || !ready) return
  foodMarkers = []
  const transport = props.showTerminals && props.freight === undefined ? props.civilTransport : null
  if (transport) {
    const lookup = new Map(mappedTerminals.value.map(item => [item.terminal.id, item.terminal] as const))
    const paths = new Map<string, { from: Position; to: Position; volume: number }>()
    for (const movement of transport.movements) {
      if (movement.traffic !== 'food' || movement.delivered <= 0) continue
      const from = lookup.get(movement.fromTerminalId)
      const to = lookup.get(movement.toTerminalId)
      if (!from || !to) continue
      const key = JSON.stringify([from.id, to.id])
      const path = paths.get(key)
      if (path) path.volume += movement.delivered
      else paths.set(key, { from, to, volume: movement.delivered })
      const title = localPlace(from.name) + ' → ' + localPlace(to.name) + ' · ' + movement.delivered + ' ' + t('food units')
      const badge: Badge = { kind: 'terminal', id: to.id, regionId: to.regionId, name: to.name, symbol: '⛴', title }
      foodMarkers.push({ badge, from, to, moves: true })
    }
    // The global view omits individual cargo manifests. Use only booked
    // industrial shipments for the inspected ports, excluding held orders.
    const cargo = new Map<string, { from: Position; to: Position; slots: number }>()
    for (const shipment of transport.maritime?.shipments ?? []) {
      if (shipment.traffic !== 'industry' || !(shipment.slots > 0)) continue
      const from = lookup.get(shipment.from)
      const to = lookup.get(shipment.to)
      if (!from || !to) continue
      const id = JSON.stringify([from.id, to.id].sort())
      const existing = cargo.get(id)
      if (existing) existing.slots += shipment.slots
      else cargo.set(id, { from, to, slots: shipment.slots })
    }
    let peakSlots = 0
    for (const item of cargo.values()) peakSlots = Math.max(peakSlots, item.slots)
    for (const [id, item] of cargo)
      shipping.put(id, item.from, item.to, { intensity: intensity(item.slots, peakSlots) })
    let peak = 0
    for (const item of paths.values()) peak = Math.max(peak, item.volume)
    for (const [id, item] of paths)
      foodLines.put(id, item.from, item.to, { intensity: intensity(item.volume, peak) })
  }
  layout('cargo-routes', 'visibility', shipping.size ? 'visible' : 'none')
  shipping.publish(map.getSource<GeoJSONSource>('cargo-routes')!)
  layout('food-routes', 'visibility', foodLines.size ? 'visible' : 'none')
  foodLines.publish(map.getSource<GeoJSONSource>('food-routes')!)
  queueDraw(restartMotion)
}

function drawInfrastructure() {
  if (!map || !ready) return
  const sites = props.infrastructureSites
  if (lastSite) lastSite = sites.find(site => site.id === lastSite?.id)
  if (sites.length && !iconsReady) {
    addSiteIcons(map)
    iconsReady = true
  }
  if (sites.length || sitesLoaded) {
    map.getSource<GeoJSONSource>('infrastructure')?.setData(sitePoints(sites))
    sitesLoaded = !!sites.length
    layout('infrastructure', 'visibility', sitesLoaded ? 'visible' : 'none')
  }
  markFocusedSite()
}

function markFocusedSite() {
  if (!map || !ready) return
  // Keep the last keyboard target when the inspector returns to the territory.
  // A layer or date change revalidates it against the current site list above.
  if (props.focusedInfrastructure) lastSite = props.focusedInfrastructure
  const site = zoom.value >= infrastructureZoom && lastSite ? sitePosition(lastSite) : undefined
  const hideFocused: FilterSpecification = ['!=', ['get', 'id'], site?.id ?? '']
  filterLayer('infrastructure', zoom.value < infrastructureZoom
    ? ['all', hideFocused, ['<', ['get', 'rank'], hubLimit(zoom.value)]]
    : hideFocused)
  if (!changed('focused-site', [site, prefs.language])) return
  focusedSite?.remove()
  focusedSite = undefined
  if (!site) return
  const label = document.createElement('button')
  label.type = 'button'
  label.className = 'infrastructure-marker map-site'
  label.title = localPlace(site.name)
  label.setAttribute('aria-label', label.title)
  label.append(siteSymbol(site.kind, 'infrastructure'))
  label.addEventListener('click', event => {
    event.stopPropagation()
    emit('infrastructure', site.id)
  })
  focusedSite = new Marker({ element: label }).setLngLat([site.longitude, site.latitude]).addTo(map)
}

function reducedMotion() {
  return motionLimited.value
}

let mapVisible = true
let visibilityObserver: IntersectionObserver | undefined
function canAnimate() {
  return props.animateTraffic && !reducedMotion() && mapVisible && !document.hidden
}
function visibilityChanged() {
  if (!canAnimate()) {
    cancelAnimationFrame(tradeFrame)
    cancelAnimationFrame(journeyFrame)
  }
  queueDraw(drawJourneys)
  queueDraw(restartMotion)
}

// Include crossing routes, the closest copy across the antimeridian and
// enough margin for labels that straddle the screen edge.
function intersectsViewport(view: MapLibreMap) {
  if (view.getBearing() || view.getPitch()) return () => true
  const canvas = view.getCanvas()
  const ratio = view.getPixelRatio()
  const nw = view.unproject([-48, -48])
  const se = view.unproject([canvas.width / ratio + 48, canvas.height / ratio + 48])
  return (from: Position, to: Position) => {
    if (Math.max(from.latitude, to.latitude) < se.lat || Math.min(from.latitude, to.latitude) > nw.lat) return false
    const [end] = routePosition(from, to, 1)
    const offset = 360 * Math.round((nw.lng + se.lng - from.longitude - end) / 720)
    return Math.max(from.longitude, end) + offset >= nw.lng && Math.min(from.longitude, end) + offset <= se.lng
  }
}

let lastMotion = 0
let visibleRoutes: TrafficMarker[] = []
let hasTraffic = false

function restartMotion() {
  cancelAnimationFrame(tradeFrame)
  if (!map || !ready) return
  const routes = [...tradeMarkers, ...foodMarkers, ...passengerMarkers]
  routeChoices.value = routes.filter(item => !item.marker).map(item => item.badge)
  if (!routes.length && !hasTraffic) {
    visibleRoutes = []
    return
  }
  const onScreen = intersectsViewport(map)
  visibleRoutes = routes.filter(({ from, to }) => onScreen(from, to))
  animateTrade(performance.now(), true)
}

function animateTrade(time: number, reset = false) {
  if (!map || !ready) return
  if (!reset && (!canAnimate() || map.isMoving())) return // moveend resumes with a fresh viewport
  if (!reset && (time - lastMotion < 80 || (hasTraffic && !map.isSourceLoaded('traffic-badges')))) {
    tradeFrame = requestAnimationFrame(animateTrade)
    return
  }
  lastMotion = time
  const moving = canAnimate()
  const batch = badgeBatch(map, 'traffic-badges', trafficPoints)
  const { width, height, project } = viewport(map)
  const spacing = map.getZoom() < 4 ? 30 : 22
  const occupied = new Spacing(spacing, spacing)
  let canMove = false, any = false
  for (const { marker, badge, from, to, moves } of visibleRoutes) {
    const animated = moving && moves
    canMove ||= animated
    const pos = routePosition(from, to, animated ? (time % 8000) / 8000 : .55)
    if (marker) {
      if (animated || reset) marker.setLngLat(pos)
      continue
    }
    const { x, y } = project({ longitude: pos[0], latitude: pos[1] })
    if (x < -32 || x > width + 32 || y < -32 || y > height + 32 || !occupied.take(x, y)) continue
    batch.add(badge, pos[0], pos[1], from.longitude + '/' + from.latitude + '/' + to.longitude + '/' + to.latitude)
    any = true
  }
  if (any || hasTraffic) batch.publish()
  hasTraffic = any
  if (canMove) tradeFrame = requestAnimationFrame(animateTrade)
}

// Keep context at the current scale when selecting from a list or the map.
function frame(id: string, panelWidth: number, click?: { x: number }) {
  const entry = props.atlasIndex.get(id)
  if (!map || !entry || !panelWidth) return
  const area = viewport(map)
  const free = area.width - panelWidth
  if (free < 160) return
  // Preserve the actual point under the pointer, even for very large territories.
  if (click) {
    if (click.x > free - 12) map.panBy([click.x - free / 2, 0], { duration: reducedMotion() ? 0 : 280 })
    return
  }
  const point = entry.region ?? entry.country
  const { x, y } = area.project(point)
  const clearY = y > 135 && y < area.height - 96
  if (x > free*.23 && x < free*.73 && clearY) {
    // A previous selection may still be sliding behind the inspector.
    if (map.isMoving()) map.stop()
    return
  }
  // When the whole world fits, bring the selection into the middle half of
  // the available map. Recentering every time can cross the date line and
  // request a second copy of the same tiles when switching continents.
  if (512 * 2 ** map.getZoom() <= area.width) {
    const targetX = Math.max(free*.32,Math.min(x,free*.68))
    const targetY = clearY ? y : area.height / 2 + 22
    map.panBy([x - targetX, y - targetY], { duration: reducedMotion() ? 0 : 280 })
    return
  }
  map.easeTo({ center: [area.longitude(point), point.latitude], offset: [-panelWidth / 2, 22],
    duration: reducedMotion() ? 0 : 280 })
}

function focus(id: string, panelWidth = 0, sheetHeight = 0, inset?: { left: number; top: number }) {
  if (!map) return
  const left = inset?.left ?? 0
  const top = inset?.top ?? 0
  const offset: [number, number] = [(left - panelWidth) / 2, (top + (sheetHeight ? 54 - sheetHeight : 0)) / 2]
  const duration = reducedMotion() ? 0 : 450
  const entry = props.atlasIndex.get(id)
  if (!entry) return
  const { country, region } = entry
  if (region && country.id !== id) {
    map.easeTo({ center: [region.longitude, region.latitude], zoom: Math.max(map.getZoom(), 6), duration, offset })
  } else {
    const area = country.areaKm2 ?? 100_000
    const available = Math.min(map.getCanvas().clientWidth - panelWidth - left, (map.getCanvas().clientHeight - sheetHeight - top - 60) * 1.65)
    const zoom = Math.min(9, Math.max(1, 5.6 - Math.log2(Math.max(area, 1) / 80_000) / 2 + Math.min(0, Math.log2(Math.max(180, available) / 600))))
    map.easeTo({ center: [country.longitude, Math.max(-82, Math.min(82, country.latitude))], zoom, duration, offset })
  }
}

function home(duration = 400) {
  if (!map) return
  if(reducedMotion()) duration=0
  const bounds = fictionalBounds
    ? map.cameraForBounds(fictionalBounds, { padding: { top: 135, bottom: 95, left: 48, right: 48 } })
    : map.cameraForBounds([[worldFrame.west, worldFrame.south], [worldFrame.east, worldFrame.north]], { padding: worldFrame.padding })
  if (bounds?.center && bounds.zoom !== undefined) map.easeTo({ center: bounds.center, zoom: bounds.zoom, duration })
}

function focusInfrastructure() {
  markFocusedSite()
  const site = props.focusedInfrastructure
  if (!map || !ready || !site) return
  const point = sitePosition(site)
  map.easeTo({ center: [point.longitude, point.latitude], zoom: Math.max(map.getZoom(), 8), duration: reducedMotion() ? 0 : 450 })
}

function focusArmyMarker(regionId: string, countryId: string, fleet?: boolean) {
  const button = [...militaryMapMarkers.values()].find(marker => {
    const data = marker.getElement().dataset
    return fleet ? data.navalCountry === countryId && data.navalRegion === regionId :
      data.armyCountry === countryId && data.armyRegion === regionId
  })?.getElement()
  if (!button?.isConnected) return false
  button.focus({ preventScroll: true })
  return true
}

function focusJourney(item: Journey, width: number) {
  const point = item.path[item.legIndex]
  if (!map || !point) return
  const next = journeyLayout.value.find(row => row.item.id === item.id)?.next ?? item.path[item.legIndex + 1] ?? point
  map.easeTo({ center: routePosition(point, next, item.legProgress), offset: [-width / 2, 0],
    duration: reducedMotion() ? 0 : 350 })
}

let focusRequest = 0
async function focusFront(id: string) {
  const view = map
  if (!view) return
  const request = ++focusRequest
  closeUp.value = undefined
  for (const marker of activeLines.value) {
    const line = marker.battles.find(entry => entry.id === id)?.line
    if (!line?.lanes.length) continue
    const area = frontShapes.value.find(s => s.properties.id === marker.territory.id) ??
      await frontLand(marker.territory, useTiles, props.scenario.map === 'fiction').catch(() => undefined)
    if (map !== view || focusRequest !== request || !activeLines.value.includes(marker)) return
    const point = frontAxis(marker.territory, line)
    const depth = line.lanes.reduce((sum, d) => sum + d, 0) / line.lanes.length
    const center = point(depth, .5)
    const canvas = view.getCanvas()
    const available = Math.max(220, Math.min(canvas.clientWidth - 180, canvas.clientHeight - 190))
    const scale = 40075 * Math.cos(center[1] * Math.PI / 180) * available / (512 * Math.max(.25, line.widthKm))
    const level = Math.min(12.5, Math.max(unitZoom + .1, Math.log2(scale)))
    // The true contact points along a winding border can be much further
    // apart than the width measured across the model's axis.
    const terrain = area && frontSurface(area, point, line)
    const pins = terrain && line.lanes.flatMap((depth, i) => {
      const p = terrain.at({ depth, along: (i + .5) / line.lanes.length })
      return p ? [p] : []
    })
    let fit
    if (pins?.length) {
      const xs = pins.map(p => p[0]), ys = pins.map(p => p[1])
      const horizontal = Math.min(110, canvas.clientWidth * .17)
      const vertical = Math.min(155, canvas.clientHeight * .21)
      fit = view.cameraForBounds([[Math.min(...xs), Math.min(...ys)], [Math.max(...xs), Math.max(...ys)]], {
        padding: { left: horizontal, right: horizontal, top: vertical, bottom: vertical },
        bearing: view.getBearing(), maxZoom: level,
      })
    }
    view.easeTo({ center: fit?.center ?? center, zoom: Math.max(unitZoom + .1, fit?.zoom ?? level),
      duration: reducedMotion() ? 0 : 500 })
    return
  }
}

function place(x: number, y: number) {
  // The six laboratory regions span an entire continent.
  map?.easeTo({ center: [x, y], zoom: props.scenario.map === 'earth' ? 8 : 5, duration: reducedMotion() ? 0 : 450 })
}
function zoomToSites() {
  if (map) map.easeTo({ zoom: Math.max(4.5, map.getZoom()), duration: reducedMotion() ? 0 : 400 })
}
function focusStrategic(target: StrategicLocation) {
  closeUp.value = undefined
  pendingLocation.value = target
}
function focusCanvas() {
  map?.getCanvas().focus({ preventScroll:true })
}
defineExpose({ zoomToSites, place, focus, frame, home, focusArmyMarker, focusJourney, focusFront, focusStrategic, focusCanvas })

const useTiles = tiled && props.scenario.map === 'earth'
const vectorLayer = useTiles ? { 'source-layer': 'atlas' } : {}
function countryBorder(halo: boolean, revised = false): LineLayerSpecification {
  const base = {
    id: (revised ? 'revised' : 'countries') + (halo ? '-halo' : '-border'),
    type: 'line' as const, layout: { 'line-join': 'round' as const },
    ...(revised ? { source: 'revised-borders' } : { source: 'countries', ...vectorLayer }),
  }
  return halo ? { ...base, minzoom: 4, paint: {
    'line-color': '#fff9e9', 'line-opacity': ['interpolate', ['linear'], ['zoom'], 4, 0, 6, .82],
    'line-width': ['interpolate', ['linear'], ['zoom'], 4, 2.4, 7, 4.5, 11, 5.6],
  } } : { ...base, paint: {
    'line-color': '#253b42', 'line-width': ['interpolate', ['linear'], ['zoom'], 0, .8, 4, 1.3, 7, 1.9, 11, 2.5],
  } }
}

function styleBorders() {
  const visible = props.scenario.map !== 'earth' || props.basemap !== 'physical' || props.politicalBorders
  for (const prefix of map?.getSource('revised-borders') ? ['countries', 'revised'] : ['countries']) {
    paint(prefix + '-border', 'line-opacity', props.basemap === 'physical' ? .85 : .96)
    layout(prefix + '-border', 'visibility', visible ? 'visible' : 'none')
    layout(prefix + '-halo', 'visibility', visible ? 'visible' : 'none')
  }
  return visible
}

// Keep the tiled atlas as-is until sovereignty actually changes. An
// occupation can change the hatching but never the international border.
const bordersFailed = ref(false)
const borderRetry = ref(0)
watch([frontMap, () => props.openingCountries, () => JSON.stringify(props.cessions), borderRetry],
  async ([view, countries], _, cleanup) => {
    if (!view || !countries.length) return
    const changes = props.cessions
    let source = view.getSource<GeoJSONSource>('revised-borders')
    bordersFailed.value = false
    if (!changes.length && !source) return
    const controller = new AbortController()
    cleanup(() => controller.abort())
    const { signal } = controller
    function replace(ids: string[]) {
      const filter: FilterSpecification = ['!', ['in', ['get', 'id'], ['literal', ids]]]
      filterLayer('countries-halo', filter)
      filterLayer('countries-border', filter)
    }
    try {
      const { changedCountries, holdings, loadBorders } = await import('./state-borders')
      const ids = changedCountries(countries, changes)
      const data = ids.length ? await loadBorders(ids, changes, useTiles, mapPath, signal)
        : { type: 'FeatureCollection' as const, features: [] }
      if (signal.aborted) return
      if (!source) {
        view.addSource('revised-borders', { type: 'geojson', tolerance: 0, data: { type: 'FeatureCollection', features: [] } })
        source = view.getSource<GeoJSONSource>('revised-borders')!
        view.addLayer(countryBorder(true, true), 'opposition-outline')
        view.addLayer(countryBorder(false, true), 'front-movement')
        view.addLayer({id:'revised-rim',source:'revised-borders',type:'line',layout:{visibility:'none'},
          paint:{'line-width':5.5,'line-color':'#fffbea','line-opacity':.85}},'countries-selected')
        view.addLayer({ id: 'revised-selected', source: 'revised-borders', type: 'line', layout: { visibility: 'none' },
          paint: { 'line-width': 3, 'line-color': '#9b361c' } }, 'countries-selected')
        styleBorders()
      }
      await source.setData(data)
      if(!signal.aborted && ids.length && !reducedMotion() && !prefs.saver){
        view.setPaintProperty('revised-border','line-color-transition',{duration:620})
        paint('revised-border','line-color','#a83c16')
        const timer=setTimeout(()=>{if(!signal.aborted)paint('revised-border','line-color','#253b42')},1050)
        signal.addEventListener('abort',()=>clearTimeout(timer),{once:true})
      }
      if (signal.aborted) return
      revised = ids.length ? holdings(countries, changes, data, territoryPoint, [...props.constitution?.states??[],...props.constitution?.federations??[]]) : undefined
      replace(ids)
      queueDraw(styleMap)
    } catch {
      if (signal.aborted) return
      bordersFailed.value = true
      if (source) {
        revised = undefined
        replace([])
        source.setData({ type: 'FeatureCollection', features: [] })
        queueDraw(styleMap)
      }
    }
  })

function atlasLayers(layers: LayerSpecification[]) {
  if (!useTiles) return layers
  const result = detailLayers(layers, detailIds)
  for (const [id, detail] of detailIds) {
    if (!landLayers.includes(id)) continue
    landLayers.push(detail)
    hitLayers.push(detail)
    hitLayersWithoutLabels.push(detail)
  }
  return result
}
watch(deviceReducedMotion, visibilityChanged)

function resizeSymbols(level: number) {
  const style = container.value?.style
  style?.setProperty('--site-size', 24 * siteScale(level) + 'px')
  style?.setProperty('--activity-size', activitySize(level) + 'px')
}

onMounted(() => {
  document.addEventListener('visibilitychange', visibilityChanged)
  if (!container.value) return
  visibilityObserver = new IntersectionObserver(([entry]) => {
    if (!entry || entry.isIntersecting === mapVisible) return
    mapVisible = entry.isIntersecting
    visibilityChanged()
  })
  visibilityObserver.observe(container.value)
  const source = (name: string, tolerance = 0.5): GeoJSONSourceSpecification => ({
    type: 'geojson',
    data: mapAsset(name + '.geojson'),
    tolerance,
  })
  try {
    map = new MapLibreMap({
      container: container.value,
      center: [0, 17],
      zoom: 0,
      minZoom: -2,
      maxZoom: 13,
      fadeDuration: 0,
      renderWorldCopies: true,
      attributionControl: false,
      style: {
        version: 8,
        transition: { duration: 0, delay: 0 },
        sources: {
          countries: { ...(useTiles ? vector('countries') : { ...source('countries', 0), data: mapPath('countries.geojson') }), promoteId: 'id' },
          neutral: props.scenario.map === 'earth' ? source('neutral', 0) :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'sovereign-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'country-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'territory-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'region-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'ocean-names': {type:'geojson',data:{type:'FeatureCollection',features:waters.map(([x,y,en,cs,min])=>({
            type:'Feature',properties:{en,cs,min},geometry:{type:'Point',coordinates:[x,y]}
          }))}},
          'landscape-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'regional-lakes': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          places: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'sea-regions': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          regions: useTiles ? { ...vector('regions'), promoteId: 'id' }
            : { type: 'geojson', data: { type: 'FeatureCollection', features: [] }, tolerance: 0, promoteId: 'id' },
          rivers: useTiles ? vector('rivers') : props.scenario.map === 'earth' ? source('rivers') :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'port-rivers': props.scenario.map === 'earth' ? source('port-rivers', 0) :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          lakes: source('lakes'),
          'front-lines': { type: 'geojson', tolerance: 0, data: { type: 'FeatureCollection', features: [] } },
          'cargo-routes': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'food-routes': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'power-routes': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          passengers: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'traffic-badges': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'terminal-badges': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          infrastructure: { type: 'geojson', data: sitePoints([]) },
          civic: { type: 'geojson', data: civicPoints([]), cluster: props.scenario.map === 'earth',
            clusterRadius: 36, clusterMaxZoom: 3 },
          ...(props.scenario.hasPhysicalAtlas ? Object.fromEntries(Object.keys(physicalLayers).map(id => [id, {
            type: 'raster', tiles: [location.origin + mapAsset('physical/' + id + '/{z}/{x}/{y}.png')], tileSize: 256, maxzoom: 3,
          }])) : {}),
        },
        layers: atlasLayers([
          { id: 'ocean', type: 'background', paint: { 'background-color': '#15232e' } },
          ...(props.scenario.hasPhysicalAtlas ? Object.keys(physicalLayers).map(id => ({
            id, type: 'raster' as const, source: id, layout: { visibility: 'none' as const },
            paint: { 'raster-opacity': 0.88, 'raster-fade-duration': 0 },
          })) : []),
          { id: 'sea-regions-fill', type: 'fill', source: 'sea-regions', layout: { visibility: 'none' },
            paint: { 'fill-color': '#3f799a', 'fill-opacity': 0.12 } },
          { id: 'sea-regions-border', type: 'line', source: 'sea-regions', layout: { visibility: 'none' },
            paint: { 'line-color': '#73a9c5', 'line-opacity': 0.55, 'line-width': 1 } },
          { id:'shelf',type:'line',source:'countries', ...vectorLayer, paint:{
            'line-color':'#c6e1d9','line-width':['interpolate',['linear'],['zoom'],0,3,5,15,9,34],
            'line-blur':6,'line-opacity':.14 }},
          { id: 'neutral-land', type: 'fill', source: 'neutral',
            paint: { 'fill-color': ['match',['get','id'],'ATA','#d5e0dc',geographicLandColor], 'fill-outline-color': '#5d5547' } },
          { id: 'countries-fill', type: 'fill', source: 'countries', ...vectorLayer,
            paint: { 'fill-color': ['to-color', ['feature-state', 'shade'], ['feature-state','newInk'], politicalColor] } },
          { id: 'mandate-fill', type: 'fill', source: 'countries', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'fill-pattern': 'mandate-stripe', 'fill-antialias': false } },
          { id: 'regions-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'fill-color': ['to-color', ['feature-state', 'shade'], 'rgba(0,0,0,0)'], 'fill-opacity': 0 } },
          { id: 'administration-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'fill-color': '#f2d189', 'fill-opacity': 0.2 } },
          { id: 'cession-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'occupation-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'exclusion-boundary', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            filter: ['==', ['get', 'id'], ''], paint: { 'line-color': '#f5ae46', 'line-width': 2, 'line-dasharray': [3, 2] } },
          { id: 'recovery-area', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            filter: ['==', ['get', 'id'], ''], paint: { 'fill-pattern': 'recovery-weave', 'fill-antialias': false } },
          { id: 'front-control', type: 'fill', source: 'front-lines', minzoom: detailZoom, filter: ['has', 'control'],
            layout: { visibility: 'none' }, paint: { 'fill-antialias': false,
              'fill-pattern': ['image', ['get', 'pattern']] } },
          { id: 'lakes', type: 'fill', source: 'lakes', paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          { id: 'regional-lakes', type: 'fill', source: 'regional-lakes', layout: { visibility: 'none' },
            paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          { id: 'lake-sectors', type: 'fill', source: 'sea-regions', layout: { visibility: 'none' },
            filter: ['==', ['get', 'lake'], true],
            paint: { 'fill-color': '#245371', 'fill-opacity': 0.8, 'fill-outline-color': '#73a9c5' } },
          ...riverLayers.map(layer=>({...layer,...vectorLayer})),
          { id: 'port-rivers', type: 'line', source: 'port-rivers', minzoom: 5, paint: riverLayers[0]!.paint },
          { id: 'regions-border', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'line-color': '#dbe5e1', 'line-width': 0.85, 'line-dasharray': [3, 2], 'line-opacity': 0.63 } },
          countryBorder(true),
          { id: 'opposition-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#bf87ff', 'line-width': 3 } },
          { id: 'contested-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f5bd49', 'line-width': 3, 'line-dasharray': [2, 1] } },
          { id: 'administration-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f2d189', 'line-width': 2, 'line-dasharray': [2, 1] } },
          { id: 'cargo-routes', type: 'line', source: 'cargo-routes', layout: { visibility: 'none' },
            paint: { 'line-color': '#255479', 'line-width': ['interpolate', ['linear'], ['get','intensity'], 0, .8, 1, 5],
              'line-dasharray': [3, 1], 'line-opacity': ['interpolate', ['linear'], ['get','intensity'], 0, .36, 1, .9] } },
          { id: 'food-routes', type: 'line', source: 'food-routes', layout: { visibility: 'none' },
            paint: { 'line-color': '#166457', 'line-width': ['interpolate', ['linear'], ['get','intensity'], 0, .8, 1, 5],
              'line-opacity': ['interpolate', ['linear'], ['get','intensity'], 0, .32, 1, .9] } },
          { id: 'front-heat', type: 'fill', source: 'front-lines', filter: ['has', 'heat'], layout: { visibility: 'none' },
            paint: { 'fill-color': ['interpolate', ['linear'], ['get', 'heat'], 0, '#f2d875', 50, '#e58a31', 100, '#ae2343'],
              'fill-opacity': ['interpolate', ['linear'], ['get', 'heat'], 0, .08, 100, .77] } },
          { id: 'front-exposure', type: 'fill', source: 'front-lines', filter: ['has', 'exposure'], layout: { visibility: 'none' },
            paint: { 'fill-color': '#bc4521', 'fill-opacity': ['interpolate', ['linear'], ['get', 'exposure'], 0, .05, 100, .75] } },
          { id: 'front-supply', type: 'line', source: 'front-lines', filter: ['==', ['get', 'path'], 'supply'],
            layout: { visibility: 'none' }, paint: { 'line-color': ['match', ['get', 'side'], 'A', '#155786', '#9c401e'],
              'line-width': ['interpolate', ['linear'], ['coalesce', ['get', 'load'], 0], 0, 2, 100, 8], 'line-dasharray': [3, 1.5] } },
          { id: 'front-past', type: 'line', source: 'front-lines', filter: ['==', ['get', 'past'], true],
            layout: { visibility: 'none' }, paint: { 'line-color': '#32322d', 'line-width': 2.5, 'line-dasharray': [3, 1.8] } },
          { id: 'front-halo', type: 'line', source: 'front-lines',
            filter: ['all', ['==', ['geometry-type'], 'LineString'], ['!', ['has', 'path']], ['!=', ['get', 'past'], true]],
            layout: { 'line-cap': 'round', visibility: 'none' }, paint: { 'line-color': '#fff5db',
              'line-width': ['interpolate', ['linear'], ['zoom'], 4, 4.4, 7, 7, 11, 8.2] } },
          { id: 'front-lines', type: 'line', source: 'front-lines',
            filter: ['all', ['==', ['geometry-type'], 'LineString'], ['!', ['has', 'path']], ['!=', ['get', 'past'], true]],
            layout: { 'line-cap': 'round', visibility: 'none' },
            paint: { 'line-color': ['interpolate', ['linear'], ['coalesce', ['get', 'intensity'], 65],
              0, '#9c5034', 24, '#cc5918', 65, '#ca321d', 100, '#a21116'],
              'line-width': ['interpolate', ['linear'], ['zoom'], 4, 2.6, 7, 4.8, 11, 5.3] } },
          // Retain a thin sovereign line even when contact follows the border.
          countryBorder(false),
          { id: 'front-movement', type: 'line', source: 'front-lines', filter: ['==', ['get', 'path'], 'operations'],
            layout: { visibility: 'none' }, paint: { 'line-color': ['coalesce', ['get', 'color'],
              ['match', ['get', 'side'], 'A', '#154f7a', '#9a381c']], 'line-width': 2 } },
          { id: 'power-routes', type: 'line', source: 'power-routes', layout: { visibility: 'none' },
            paint: { 'line-color': ['step',['get','usage'],'#be9aff',-1,'#e9c078',0,'#52ceb6',0.7,'#ffc156',0.9,'#fe7777'],
              'line-width': ['interpolate', ['linear'], ['get', 'intensity'], 0, 1.3, 1, 6], 'line-dasharray': [2, 2] } },
          { id: 'passenger-links', type: 'line', source: 'passengers', layout: { visibility: 'none' }, paint: {
            'line-color': ['match', ['get', 'mode'], 'air', '#94d5ff', 'sea', '#70bcdb', 'rail', '#f4c578', '#b9a7f2'],
            'line-width': 3, 'line-opacity': 0.85,
          } },
          { id:'selection-shade', type:'fill',source:'countries', ...vectorLayer,paint:{
            'fill-color': ['case', ['boolean', ['feature-state', 'owner'], false], 'transparent', '#041921'], 'fill-opacity': 0,
          } },
          { id: 'revised-shade', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'fill-color': '#041921', 'fill-opacity': .10 } },
          { id:'countries-hover',type:'fill',source:'countries',...vectorLayer,paint:{'fill-color':'#fffbea','fill-opacity':['case',['boolean',['feature-state','peek'],false],.16,0]} },
          { id:'countries-rim',type:'line',source:'countries',...vectorLayer,paint:{'line-width':5.5,'line-color':['case',['boolean',['feature-state','outlined'],false],'#fffbea','transparent'],'line-opacity':0} },
          { id: 'countries-selected', type: 'line', source: 'countries', ...vectorLayer,
            paint: { 'line-color': ['case', ['boolean', ['feature-state', 'outlined'], false], '#9b361c', 'transparent'],
              'line-width': 3, 'line-opacity': 0 } },
          { id: 'regions-selected', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          { id: 'neutral-selected', type: 'line', source: 'neutral',
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          territoryLabels('region-labels', false),
          territoryLabels('territory-labels', false),
          { id: 'landscape-labels', type: 'symbol', source: 'landscape-labels', layout: {
            visibility: 'none', 'text-field': ['get', 'name'], 'text-font': ['Georgia', 'serif'],
            'text-size': ['interpolate', ['linear'], ['zoom'], 0, 10, 4, 13, 8, 17],
            'symbol-sort-key': ['get', 'rank'], 'text-padding': 3,
          }, paint: {
            'text-color': ['match', ['get', 'kind'], ['water', 'river', 'lake'], '#b6e4ff', 'desert', '#f4cf97', '#fff0d6'],
            'text-halo-color': '#23323e', 'text-halo-width': 1.15, 'text-halo-blur': 0.25,
            'text-opacity-transition': { duration: 0, delay: 0 },
          } },
          { id: 'places', type: 'symbol', source: 'places', layout: {
            visibility: 'none', 'icon-image': ['match', ['concat', ['get', 'id'], '|', ['get', 'name']], capitalPlaces, 'capital', 'settlement'], 'icon-padding': 1,
            'text-field': ['get', 'name'], 'text-font': ['Arial', 'sans-serif'],
            'text-variable-anchor': ['left', 'right', 'top', 'bottom'],
            'text-radial-offset': 0.55, 'text-optional': true,
            'text-size': ['interpolate', ['linear'], ['zoom'], 2, ['case',['<=',['get','rank'],3],12,10], 7, ['case',['<=',['get','rank'],3],15,13], 11, 16],
            'symbol-sort-key': ['get', 'rank'], 'text-padding': 3,
          }, paint: {
            'text-color': '#f5f5ee', 'text-halo-color': '#18242d', 'text-halo-width': 1.2,
            'text-opacity-transition': { duration: 0, delay: 0 },
            'icon-opacity-transition': { duration: 0, delay: 0 },
          } },
          territoryLabels('country-labels', true),
          { id:'ocean-names',type:'symbol',source:'ocean-names',filter:['<=',['get','min'],['zoom']],
            layout:{'text-field':['get',prefs.language==='cs'?'cs':'en'],'text-font':['Georgia','serif'],'text-letter-spacing':.14,
              'text-size':['interpolate',['linear'],['zoom'],1,11,5,15],'text-max-width':10,'text-padding':12},
            paint:{'text-color':'#e0f1ee','text-halo-color':'#345965','text-halo-width':.85,'text-opacity':.85} },
          territoryLabels('sovereign-labels', true),
          ...symbols, ...pointLayers,
        ]),
      },
    })
    home(0)
    const openingFocus = focusRequest
    // Keep the Mercator transform continuous across the date line. Crop the
    // extra copies at low zoom without forcing a different scale or centre.
    function cropWorld() {
      if (!map || props.scenario.map !== 'earth') return
      const width = map.getCanvas().width / map.getPixelRatio()
      const span = 512 * 2 ** map.getZoom()
      const style = map.getCanvasContainer().style
      const clip = span < width ? 'inset(0 max(0px, ' + (width - span) / 2 + 'px - var(--dock-half, 0px)))' : ''
      if (style.clipPath !== clip) style.clipPath = clip
    }
    cropWorld()
    map.on('resize', cropWorld)
    let previousZoom = map.getZoom()
    map.addControl(new ScaleControl({maxWidth:96,unit:'metric'}),'bottom-left')
    const scale=map.getContainer().querySelector('.maplibregl-ctrl-scale')
    const holder=document.getElementById('atlas-scale')
    if(scale && holder)holder.replaceChildren(scale)
    map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right')
    map.on('load', () => {
      ready = true
      frontMap.value = map
      // The pointer can be stationary when delayed vector tiles first arrive.
      if (hoverPoint && !hoverFrame) hoverFrame = requestAnimationFrame(updateHover)
      if (map) addControlPatterns(map)
      locateTerrain()
      zoom.value = map?.getZoom() ?? 2
      resizeSymbols(zoom.value)
      emit('zoom', zoom.value)
      styleTerritorialControl()
      drawJourneys()
      const countrySource = props.scenario.map === 'fiction' ? map?.getSource<GeoJSONSource>('countries') : undefined
      void countrySource?.getData().then(async data => {
        if (data.type !== 'FeatureCollection') return
        for (const item of data.features) {
          const { id, color } = item.properties ?? {}
          if (typeof id === 'string' && typeof color === 'string') {
            countryPalette.set(id, color)
            unitPalette.set(id, unitInk(id, color))
          }
        }
        publishedFullShapes = false
        frontDirty = true
        map?.triggerRepaint()
        styleTerritorialControl()
        drawJourneys()
        drawMilitary()
        fictionalBounds = await countrySource.getBounds()
        // A search or pan can finish before the fictional coastline loads.
        if (focusRequest === openingFocus) home(0)
      })
      if (props.scenario.map === 'earth') {
        map?.getSource<GeoJSONSource>('territory-labels')?.setData(mapAsset('territory-labels.geojson'))
      }
      styleMap()
      showSeaRegionLayer()
      drawPowerRoutes()
      drawSupply()
      drawPassengers()
      drawTerminals()
      drawFoodTraffic()
      drawCivic()
      drawBattles()
      drawImpacts()
      drawMilitary()
      drawNuclearReserves()
      drawInfrastructure()
      focusInfrastructure()
    })
    map.on('movestart', () => { focusRequest++ })
    map.on('rotateend', drawJourneys)
    map.on('pitchend', drawJourneys)
    map.on('moveend', () => {
      locateTerrain()
      if (hasFronts || activeLines.value.length || fronts.value.length) {
        frontDirty = true
        map?.triggerRepaint()
      }
      container.value?.classList.remove('moving')
      summaryPositions.clear()
      namesChanged = true
      countCivic()
      queueDraw(drawBattles)
      queueDraw(drawImpacts)
      // Earth markers wait for the new label positions instead of briefly
      // jumping back to their unadjusted positions at the end of each pan.
      if (props.scenario.map !== 'earth') queueDraw(drawMilitary)
      if (props.showTerminals) queueDraw(drawTerminals)
      if (tradeMarkers.length || passengerMarkers.length || foodMarkers.length) queueDraw(restartMotion)
    })
    map.on('zoom', () => {
      if (!map) return
      const currentZoom = map.getZoom()
      cropWorld()
      resizeSymbols(currentZoom)
      // Fading child tiles can still draw text at their minimum zoom after the camera leaves that tile level.
      if (Math.floor(currentZoom) < Math.floor(previousZoom)) showLabels(false)
      previousZoom = currentZoom
      if (currentZoom < infrastructureZoom && focusedSite) {
        zoom.value = currentZoom
        markFocusedSite()
      }
    })
    map.on('zoomend', () => {
      zoom.value = map?.getZoom() ?? 2
      emit('zoom', zoom.value)
      markFocusedSite()
      queueDraw(styleMap)
    })
    // Tile loading for unrelated layers can keep a live map from reaching idle.
    // Restore labels only after their own sources have finished the zoom change.
    let reconcileSymbols = false
    map.on('render', () => {
      const view = map
      if (view && ready && frontDirty) drawFronts(view)
      if (!view || !ready || (labelsVisible && !namesChanged) || view.isMoving()) return
      const layers = [...labelLayers, 'landscape-labels', 'places']
      if (layers.every(id => view.getLayoutProperty(id, 'visibility') === 'none' || view.isSourceLoaded(id))) {
        showLabels(true)
        if (namesChanged && props.scenario.map === 'earth') {
          if (zoom.value < 3.5 && props.showMilitary && !view.isSourceLoaded('countries')) return
          reconcileSymbols = true
          coversName = visibleNames(view, localPlace)
          pendingDraws.delete(drawMilitary)
          drawMilitary()
        }
        namesChanged = false
      }
    })
    // A symbol tile may finish placement one render after isSourceLoaded.
    // Reconcile once at idle as well, without re-reading geometry on each frame.
    map.on('idle', () => {
      if (!map || !ready || (!props.showMilitary && !strategicOverlay.value) || !reconcileSymbols || !labelsVisible) return
      reconcileSymbols = false
      coversName = visibleNames(map, localPlace)
      drawMilitary()
    })
    const node=map.getCanvas()
    let down=0,x=0,y=0
    const cancelHold=()=>{clearTimeout(down);down=0}
    node.addEventListener('pointerdown',e=>{
      cancelHold()
      if(!e.isPrimary||e.pointerType!=='touch'||props.recognition||!ready)return
      x=e.clientX;y=e.clientY
      down=window.setTimeout(()=>{
        if(!map||map.isMoving())return
        const rect=node.getBoundingClientRect()
        const id=map.queryRenderedFeatures([x-rect.left,y-rect.top],{layers:landLayers})[0]?.properties?.id
        if(id){lastTouch=performance.now();emit('context',String(id),x,y)}
      },570)
    })
    node.addEventListener('pointermove',e=>{if(down&&Math.hypot(e.clientX-x,e.clientY-y)>10)cancelHold()})
    for(const action of ['pointerup','pointercancel','pointerleave'])node.addEventListener(action,cancelHold)
    let lastTouch=-Infinity
    map.on('contextmenu', event=>{
      cancelHold()
      if(performance.now()-lastTouch<900){event.preventDefault();return}
      if(!map || props.recognition)return
      const hit=map.queryRenderedFeatures(event.point,{layers:landLayers})[0]
      if(hit?.properties?.id){
        event.preventDefault()
        emit('context',String(hit.properties.id),event.originalEvent.clientX,event.originalEvent.clientY)
      }
    })
    map.on('click', event => {
      if(performance.now()-lastTouch<900)return
      if (!ready || !map) return
      if (picking.value) {
        countryMap.value?.choose(countryAt(map, event.point))
        return
      }
      const layers = labelsVisible ? hitLayers : hitLayersWithoutLabels
      if (freightMap.value?.selectAt(event.point)) return
      const hit = map.queryRenderedFeatures(event.point, { layers: props.showSeaRegions ? [...layers, 'lake-sectors'] : layers })[0]
      const item = hit && pointHits.includes(hit.layer.id) ? hit : nearbySite(map, event.point) ?? hit
      if (item?.layer.id === 'lake-sectors') {
        const { id, name, areaKm2 } = item.properties
        emit('sea', String(id), String(name), Number(areaKm2))
        return
      }
      if (item && badgeLayers.some(layer => layer === item.layer.id)) {
        const { kind, id, name, regionId } = item.properties
        activateBadge({ kind, id, name, regionId })
        return
      }
      if ((item?.layer.id === 'civic' || item?.layer.id === 'civic-cluster') && props.showCivic) {
        if (item.properties.point_count && item.geometry.type === 'Point') {
          const [lng, lat] = item.geometry.coordinates
          map?.easeTo({ center: [lng!, lat!], zoom: 4.5, duration: reducedMotion() ? 0 : 450 })
        } else {
          const issue = props.civicMarkers.find(issue => issue.id === item.properties.id)
          if (issue) emit('civic', issue.id, issue.territory.id, issue.territory.name)
        }
        return
      }
      if (item?.layer.id === 'infrastructure') {
        if (props.infrastructureSites.some(site => site.id === item.properties.id)) emit('infrastructure', item.properties.id)
        return
      }
      if (item?.properties?.id) {
        const id = String(item.properties.id)
        const name = String(item.properties.name)
        if (item.layer.id === 'passenger-links') emit('passenger', id, name)
        else if ((item.layer.id === 'cession-fill' || item.layer.id === detailIds.get('cession-fill')) &&
          (props.level === 'country' || props.level === 'auto' && zoom.value < 4.5)) {
          const owner = props.atlasIndex.get(id)?.country
          if (owner) choose(owner.id, owner.name, event.point)
          else choose(id, name, event.point)
        }
        else if (item.layer.id === 'places') choose(id, String(item.properties.territory), event.point)
        else choose(id, name, event.point)
      } else if (props.showSeaRegions) {
        const sea = map?.queryRenderedFeatures(event.point, { layers: ['sea-regions-fill'] })[0]?.properties
        if (sea?.id) emit('sea', String(sea.id), String(sea.name), Number(sea.areaKm2))
      }
    })
    map.on('movestart', () => {
      container.value?.classList.add('moving')
      clearHover()
    })
    map.on('mouseout', clearHover)
    map.on('mousemove', event => {
      if (!map || map.isMoving()) return
      hoverPoint = event.point
      if (ready && !hoverFrame) hoverFrame = requestAnimationFrame(updateHover)
    })
    map.on('error', event => {
      if (!ready) error.value = event.error.message
    })
  } catch {
    error.value = 'WebGL is unavailable. Use the territory list to explore the simulation.'
  }
})

// One pass per browser frame. Style changes precede marker placement and
// all traffic sources share a single restart at the end of the pass.
const drawOrder = [styleMap, showSeaRegionLayer, drawPowerRoutes, drawSupply, drawPassengers, drawTerminals,
  drawFoodTraffic, drawInfrastructure, drawCivic, drawBattles, drawImpacts, drawMilitary, drawJourneys,
  drawNuclearReserves, restartMotion] as const
type Draw = typeof drawOrder[number]
const pendingDraws = new Set<Draw>()
let drawFrame = 0
function flushDraws() {
  try {
    for (const draw of drawOrder) if (pendingDraws.delete(draw)) draw()
  } finally {
    drawFrame = pendingDraws.size ? requestAnimationFrame(flushDraws) : 0
  }
}
function queueDraw(draw: Draw) {
  if (!ready || !map) return
  pendingDraws.add(draw)
  if (!drawFrame) drawFrame = requestAnimationFrame(flushDraws)
}
const deferred = (draw: Draw) => () => queueDraw(draw)

watch([rankedArmies, armyScale], ([armies, scale]) => {
  const group = activeGroup.value
  if (!group) return
  const rows = group.rows.flatMap(item => armies.find(row => row.countryId === item.countryId &&
    (group.national || row.territory.id === item.territory.id)) ?? [])
  if (!rows.length || group.national !== (scale === 'country')) groupDialog.value?.close()
  else activeGroup.value = { national: group.national, rows }
})
watch(() => freightMap.value?.coveredNames, deferred(styleMap))
watch(() => props.showSeaRegions, deferred(showSeaRegionLayer))
watch([
  () => prefs.language, () => prefs.contrast, () => prefs.theme, () => prefs.reduced, () => prefs.saver, () => props.theme, () => props.atlasCountries, () => props.selected, () => props.basemap, () => props.metric, () => props.level, () => props.opacity, () => props.rivers,
  () => props.graticule, () => props.physicalLayer, () => props.lakes, () => props.landscapeNames, () => props.showPlaces, () => props.politicalBorders,
  () => props.politicalNames,
  () => JSON.stringify([props.constitution?.states.map(s => [s.id, s.name]),
    props.constitution?.federations.map(f => [f.id, f.name, f.chair, f.members]),
    props.constitution?.order?.governments.map(g => [g.id, g.name, g.lost])]),
  () => props.administrationRegions.join(','),
  () => JSON.stringify([controlPatterns.value, props.cessions, props.contestedRegions, props.oppositionRegions]),
  countryShades, regionShades,
], deferred(styleMap))
watch(() => supply?.value, deferred(drawSupply))
watch([() => props.powerRoutes, () => prefs.language], deferred(drawPowerRoutes))
watch([() => props.showPassengers && props.passengerRoutes, () => prefs.language], deferred(drawPassengers))
watch([terminalRows, () => prefs.language], deferred(drawTerminals))
watch([() => props.showTerminals && props.civilTransport, () => props.freight !== undefined, () => prefs.language], deferred(drawFoodTraffic))
watch(() => props.infrastructureSites, deferred(drawInfrastructure))
watch([() => props.showCivic, () => props.showCivic && props.civicMarkers, () => prefs.language], deferred(drawCivic))
watch([() => prefs.language, visibleBattles, gains], deferred(drawBattles))
watch([() => props.impacts, () => props.showBattles, visibleBattles, () => prefs.language], deferred(drawImpacts))
watch([frontMap, () => props.showStrategic, () => props.strategic?.areas], ([view, enabled, areas]) => {
  if (!view) return
  const visible = enabled && areas?.length
  if (visible) {
    const ids = areas.map(area => area.regionId)
    filterLayer('recovery-area', ['in', ['get', 'id'], ['literal', ids]])
    const opacity = Object.fromEntries(areas.map(area => [area.regionId, Math.min(1, .32 + area.contamination)]))
    paint('recovery-area', 'fill-opacity', ['number', ['get', ['get', 'id'], ['literal', opacity]], 0])
  }
  const excluded = enabled ? areas?.filter(a => a.plant?.exclusion).map(a => a.regionId) : undefined
  if (excluded?.length) filterLayer('exclusion-boundary', ['in', ['get', 'id'], ['literal', excluded]])
  layout('exclusion-boundary', 'visibility', excluded?.length ? 'visible' : 'none')
  layout('recovery-area', 'visibility', visible ? 'visible' : 'none')
})
watch([activeLines, frontShapes, () => props.frontLayer, () => props.showFrontControl,
  () => JSON.stringify(fronts.value.map(z => [z.regionId, z.controller, z.sovereign]))], () => {
  publishedFullShapes = false
  frontDirty = true
  map?.triggerRepaint()
})
watch([() => props.atlasCountries, () => props.showStations, () => props.showMilitary, () => props.showMilitaryPorts, () => props.showMilitaryAirfields, () => props.showTerminals, () => props.selected,
  () => props.level, () => props.politicalNames, () => prefs.language, () => props.militaryMarkers, () => props.nuclearReserves,
  visibleBattles, gains, () => props.impacts, journeyLayout], deferred(drawMilitary))
watch([journeyLayout, () => props.activeJourney, () => prefs.language], deferred(drawJourneys))
watch(() => props.focusedInfrastructure, focusInfrastructure)
watch([() => props.nuclearReserves, () => prefs.language], deferred(drawNuclearReserves))
watch([() => props.animateTraffic, () => prefs.saver, () => prefs.reduced], deferred(restartMotion))
onBeforeUnmount(() => {
  ready = false
  visibilityObserver?.disconnect()
  cancelAnimationFrame(drawFrame)
  pendingDraws.clear()
  clearHover()
  for (const entry of journeyMarkers.values()) entry.marker.remove()
  cancelAnimationFrame(journeyFrame)
  civicMarker?.remove()
  for (const marker of impactMarkers.values()) marker.remove()
  for (const { marker } of battleMapMarkers.values()) marker.remove()
  for (const marker of militaryMapMarkers.values()) marker.remove()
  for (const marker of reserveMarkers.values()) marker.remove()
  for (const marker of terminalMarkers.values()) marker.remove()
  cancelAnimationFrame(tradeFrame)
  document.removeEventListener('visibilitychange', visibilityChanged)
  focusedSite?.remove()
  map?.remove()
  map = undefined
})
</script>

<template>
  <CountryMap ref="countryMap" :hovered="hoveredCountry" :error="error" @home="home()" @resize="resizeForPick">
    <div ref="container" class="map-canvas" :aria-busy="!frontMap && !error" :class="{ 'combat-motion': animateTraffic && !motionLimited }" :aria-label="t(basemap==='physical' ? 'Interactive physical map' : basemap==='combined' ? 'Interactive combined map' : 'Interactive political map')" />
  </CountryMap>
  <FreightMap
    v-if="frontMap && freight !== undefined" ref="freightMap" v-model="freightFilter"
    :map="frontMap" :report="freight" :loading="freightLoading" :atlas="atlasIndex" @select="choose" @close="emit('closeFreight')"
  />
  <Teleport v-if="mapFooter && mappedFronts.length" :to="mapFooter">
    <FrontMapKey
      :country-fill="countryFill"
      :fronts="mappedFronts" :borders="basemap !== 'physical' || politicalBorders"
      :deployment="visibleJourneys.some(j => j.purpose === 'Deployment')"
      :control="showFrontControl && (!!frontFrame || frontLayer !== 'civil')"
      :close-up="!!closeUp" @focus="focusGround"
    />
  </Teleport>
  <FrontUnits
    v-if="frontMap && showFrontUnits && zoom >= unitZoom && activeLines.length && frontSource"
    v-model:indicator="unitIndicator"
    :map="frontMap" :atlas="atlasIndex" :battles="nearbyFronts" :land="frontShapes" :terrain-failed="terrainFailed" :unit-color="unitColor"
    :source="frontSource" :day="frontFrame?.deployment.on ?? frontSource.today"
    :motion="!reducedMotion()" :replay="frontFrame?.deployment" @retry-land="terrainRetry++"
    @review="(id, opened, on) => emit('reviewFront', id, opened, on)"
    @battle="(id, region, name) => emit('battle', id, region, name)"
  />
  <StrategicOverlay
    v-if="frontMap && strategic && (showStrategic || (showAmmunition && hasAmmunitionReports(strategic)) ||
      (showLogistics && strategic.logistics && (strategic.logistics.depots.length || strategic.logistics.transfers.length)))"
    ref="strategicOverlay"
    :map="frontMap" :atlas="atlasIndex" :situation="strategic" :footer="mapFooter"
    :nuclear="showStrategic" :ammunition="showAmmunition" :covers-name="coversMapLabel"
    :logistics="showLogistics" :motion="animateTraffic"
    @close="emit('closeStrategic')" @military="(id, name) => emit('military', id, name)"
    @diplomacy="(id, name) => emit('diplomacy', id, name)"
  />
  <dialog ref="groupDialog" class="unit-group" aria-labelledby="nearby-heading" @close="activeGroup = undefined">
    <header>
      <h2 id="nearby-heading">{{ t(activeGroup?.national ? 'Nearby armies' : 'Nearby garrisons') }}</h2>
      <button autofocus @click="groupDialog?.close()">{{ t('Close') }}</button>
    </header>
    <button v-for="row in activeGroup?.rows" :key="row.countryId + '/' + row.territory.id" @click="inspectGroup(row)">
      <span>{{ armyName(row) }}<small v-if="!activeGroup?.national">{{ localPlace(row.territory.name) }}</small></span>
      <b>{{ militaryCount.format(row.personnel) }}</b>
    </button>
  </dialog>
  <details v-if="choices.length" ref="badgeMenu" class="map-keyboard" @toggle="browsing = !!badgeMenu?.open">
    <summary>{{ t('Map markers') }}</summary>
    <template v-if="browsing">
      <select v-model="badgeIndex" :aria-label="t('Map markers')">
        <option v-for="(item, i) of choices" :key="i" :value="i">{{ item.title }}</option>
      </select>
      <button type="button" :disabled="!choices[badgeIndex]" @click="openBadgeChoice">{{ t('Open') }}</button>
    </template>
  </details>
  <aside v-if="hover && profile" class="country-peek" :style="{translate:hover.x+'px '+hover.y+'px'}">
    <strong><svg viewBox="0 0 640 480"><use :href="flagAsset(profile.c.flag)" /></svg>{{ displayCountry(profile.c) }}</strong>
    <template v-if="!theme?.observer">
      <div>{{ t('Population') }}<b>{{ compact(profile.c.accounting?.population ?? profile.c.presentPopulation) }}</b></div>
      <div v-if="profile.r?.gdp!=null">GDP<b>{{ currency(profile.r.gdp*1e6,countries) }}</b></div>
      <div v-if="profile.r">{{ t('Real GDP growth') }}<b>{{ formatValue(profile.r,'growth') }}</b></div>
      <div v-if="profile.r">{{ t('Political stability') }}<b>{{ formatValue(profile.r,'stability') }}</b></div>
      <div>{{ t('Satisfaction') }}<b>{{ profile.c.satisfaction.toFixed(1) }}</b></div>
    </template>
    <small v-if="theme?.observer">{{ t(theme.label) }} · {{ theme.display.get(profile.c.id) ?? t(theme.actual ? 'No data' : 'No assessment') }}</small>
    <small v-else-if="metric!=='none'">{{ t(profile.label) }} · {{ profile.value }}</small>
    <small v-else>{{ t(profile.c.regime) }}</small>
  </aside>
  <p v-if="error" class="map-error" role="status">{{ error }}</p>
  <p v-else-if="bordersFailed" class="map-error" role="status">
    {{ t('Only the original borders are available.') }}
    <button type="button" @click="borderRetry++">{{ t('Reload borders') }}</button>
  </p>
</template>
