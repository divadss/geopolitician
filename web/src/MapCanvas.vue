<script setup lang="ts">
import { numberFormat } from './format'
import { czechPlaces, localPlace } from './observer/place-names'
import { prefs, currency, compact, displayCountry } from './observer/preferences'
import type { MapRow, Theme } from './observer/atlas'
import { t } from './observer/locale'
import { formatValue } from './rankings'
import { accessible } from './map-metrics'
import { computed, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { badgeBatch, badgeLayers, Spacing, symbols, type Badge } from './map-badges'
import { Map as MapLibreMap, NavigationControl, Marker } from 'maplibre-gl'
import type { LayerSpecification, MapMouseEvent } from 'maplibre-gl'
import type { ExpressionSpecification, FilterSpecification, GeoJSONSource, GeoJSONSourceSpecification, LineLayerSpecification, LngLatBounds, SymbolLayerSpecification } from 'maplibre-gl'
import type { FeatureCollection, LineString, MultiLineString } from 'geojson'
import 'maplibre-gl/dist/maplibre-gl.css'
import type { AtlasCountry, BattleMarker, CivicMarker, CivilTransport, Country, EnergyRoute, HistoricalTransportSite, Journey, MilitaryMarker, PassengerRoute, Constitution, RegionalOccupation, RouteEndpoint, Scenario } from './api'
import { metrics, nationalMetric, palette } from './map-metrics'
import { tiled, vector, countryColors, detailLayers } from './vector-tiles'
import { detailZoom } from './atlas-tile'
import { flagAsset, mapAsset, unitIconPath } from './map-assets'
import { siteImage, siteScale, type SiteKind } from './infrastructure-icons'
import { addCivicIcons, addSiteIcons, civicBadge, civicPoints, infrastructureZoom, pointLayers, sitePoints } from './map-points'
import { inlandExits, portPoint, sitePosition, terminalPosition } from './port-points'
import { eventImage } from './event-icons'
import { activitySize, hubLimit, terminalRanks } from './map-scale'
import { visibleNames } from './map-labels'
import { itinerary, passengerLegs } from './passenger-legs'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'
import type { NuclearReserveMarker } from './api'
import { request } from './api'

const props = defineProps<{
  theme?: Theme
  rows: MapRow[]
  scenario: Scenario
  countries: Country[]
  atlasCountries: AtlasCountry[]
  selected: string
  basemap: Basemap
  physicalLayer: PhysicalLayer | ''
  metric: Metric
  level: MapLevel
  opacity: number
  powerRoutes: (EnergyRoute & { mode: string; infrastructure?: boolean })[]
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
  showBattles: boolean
  journeys: Journey[]
  activeJourney?: string
  regionValues?: Record<string, number | null>
  militaryMarkers: MilitaryMarker[]
  showMilitary: boolean
  showStations: boolean
  showMilitaryPorts: boolean
  showMilitaryAirfields: boolean
  showSeaRegions: boolean
  administrationRegions: string[]
  occupations: RegionalOccupation[]
  contestedRegions: string[]
  cessions: { regionId: string; sovereign: string }[]
  constitution?: Constitution | null
  nuclearReserves: NuclearReserveMarker[]
  infrastructureSites: HistoricalTransportSite[]
  focusedInfrastructure: HistoricalTransportSite | undefined
  animateTraffic: boolean
}>()
const emit = defineEmits<{
  zoom: [value: number]
  select: [id: string, name: string]
  passenger: [id: string, name: string]
  terminal: [id: string, regionId: string]
  infrastructure: [id: string]
  visibleCivic: [count:number]
  civic: [id: string, regionId: string, name: string]
  battle: [id: string, regionId: string, name: string]
  military: [id: string, name: string]
  fleet: [marker: MilitaryMarker]
  journey: [item: Journey]
  army: [countryId: string, regionId: string, regionName: string]
  sea: [regionId: string, name: string, area: number]
}>()
const container = ref<HTMLDivElement>()
const error = ref('')
const zoom = ref(2)
const hover = ref<{ id:string; x:number; y:number }>()
const hoverId = computed(() => hover.value?.id)
let hoverFrame = 0
let hoverPoint: MapMouseEvent['point'] | undefined
const owners = computed(()=>new Map(props.atlasCountries.flatMap(c=>[c,...c.regions].map(r=>[r.id,c.id] as const))))
const profile = computed(()=>{
  if (!hoverId.value) return
  const id = owners.value.get(hoverId.value) ?? hoverId.value
  const c = props.countries.find(n=>n.id===id)
  if(!c) return
  const r = props.rows.find(n=>n.id===id)
  const value = metrics[props.metric].value(c)
  return { c, r, value:props.theme?.display.get(id) ?? (value==null?'—':Number(value.toFixed(3))),
    label:props.theme?.label ?? metrics[props.metric].label }
})
let map: MapLibreMap | undefined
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
let battleMapMarkers: Marker[] = []
let militaryMapMarkers = new Map<string, Marker>()
let reserveMarkers: Marker[] = []
let focusedSite: Marker | undefined
let lastSite: HistoricalTransportSite | undefined
let iconsReady = false
let sitesLoaded = false
let tradeFrame = 0
// Use the same subdued palette for the base fill, transfers and occupation stripes.
const atlasColor: ExpressionSpecification = ['to-color', ['get', 'color'], '#41565c']
const tint = '#92abb5'
const colorWeight = 0.52
const politicalColor: ExpressionSpecification = props.scenario.map === 'earth'
  ? ['interpolate', ['linear'], colorWeight, 0, ['to-color', tint], 1, atlasColor] : atlasColor

function territoryColor(color: string) {
  if (props.scenario.map !== 'earth' || !/^#[0-9a-f]{6}$/i.test(color)) return color
  const rgb = [1, 3, 5].map(i => Math.round(parseInt(color.slice(i, i + 2), 16) * colorWeight +
    parseInt(tint.slice(i, i + 2), 16) * (1 - colorWeight)))
  return 'rgb(' + rgb.join(',') + ')'
}
let regionsRequested = false
let landscapeRequested = false
let regionalLakesRequested = false
let placesRequested = false
let seaRegionsRequested = false
let seaRegionsApplied = false
let seaRegionGeometry: FeatureCollection | undefined
const missingColor = '#39434b'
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

function territoryLabels(id: string, country: boolean): SymbolLayerSpecification {
  const largest = country ? 48 : 32
  const baseTracking = country ? 0.19 : 0.06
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
      'text-line-height': 1.12,
      'text-rotate': ['get', 'angle'],
      'text-rotation-alignment': 'map',
      'text-pitch-alignment': 'map',
      'text-padding': country ? 3 : 1,
      // The national placements already fit inside their respective outlines.
      'text-allow-overlap': country,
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
  const ramp = prefs.contrast ? accessible : palette
  return (value: number | null) => {
    if (value === null || !Number.isFinite(value)) return missingColor
    let bin = 0
    for (const bound of bounds) if (value >= bound - 1e-10) bin++
    return ramp[bin]!
  }
}

const countryShades = computed(() => {
  const result = new Map<string, string>()
  if (props.metric === 'none') return result
  const shade = colorScale()
  const metric = metrics[props.metric]
  for (const item of props.countries) {
    result.set(item.id, shade(props.theme ? props.theme.values.get(item.id) ?? null : metric.value(item)))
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

const countryPalette = new Map<string, string>([
  ['CAT', '#bf8747'], ['TIB', '#ce9874'], ['QUE', '#6791ba'], ['BAS', '#3e926d'],
  ['COR', '#95739e'], ['FLA', '#c4aa43'], ['ACE', '#b86d67'], ['KRD', '#75a582'],
  ['USE', '#426fa4'], ['CSK', '#9d78a3'],
])
const mapPath = (name: string) => mapAsset((props.scenario.map === 'fiction' ? 'fiction/' : '') + name)

function styleTerritorialControl() {
  if (!map || !ready) return
  const active = map
  for (const entity of [...props.constitution?.states ?? [], ...props.constitution?.federations ?? []]) {
    if (countryPalette.has(entity.id)) continue
    const hue = [...entity.id].reduce((value, ch) => (value * 37 + ch.charCodeAt(0)) % 360, 0)
    countryPalette.set(entity.id, 'hsl(' + hue + ', 39%, 56%)')
  }
  const occupationIds: string[] = []
  for (const item of props.occupations) {
    const pattern = 'occupation-' + item.sovereign + '-' + item.controller
    const sovereign = countryPalette.get(item.sovereign)
    const controller = countryPalette.get(item.controller)
    if (!sovereign || !controller) continue
    if (!active.hasImage(pattern)) {
      const size = 16
      const canvas = document.createElement('canvas')
      canvas.width = canvas.height = size
      const context = canvas.getContext('2d')
      if (!context) continue
      for (let y = 0; y < size; y++) {
        for (let x = 0; x < size; x++) {
          context.fillStyle = (x + y) % 8 < 4 ? sovereign : controller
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
    ? countryPalette.get(item.sovereign)! : countryShades.value.get(owners.value.get(item.regionId) ?? item.sovereign) ?? missingColor])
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
function paint(layer: string, name: string, value: Parameters<MapLibreMap['setPaintProperty']>[2]) {
  if (!changed(layer + ':' + name, value)) return
  map?.setPaintProperty(layer, name, value)
  const detail = detailIds.get(layer)
  if (detail) map?.setPaintProperty(detail, name, value)
}
function layout(layer: string, name: string, value: Parameters<MapLibreMap['setLayoutProperty']>[2]) {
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
    void source.setData(url, true).then(() => {
      if (!map || !ready || labelSources.get(layer) !== request) return
      request.ready = true
      namesChanged = true
      styleMap()
    })
  }
  return false
}
function styleMap() {
  if (!map || !ready) return
  paint('ocean', 'background-color', prefs.theme==='light' ? '#adcdd9' : '#15232e')
  const regionVisible = props.level === 'region' || (props.level === 'auto' && zoom.value >= 4.5)
  const owner = owners.value.get(props.selected)
  const regionSelected = !!owner && owner !== props.selected
  for (const [layer, show] of [
    ['administration-fill', props.administrationRegions.length], ['administration-outline', props.administrationRegions.length],
    ['occupation-fill', props.occupations.length], ['cession-fill', props.cessions.length],
    ['contested-outline', props.contestedRegions.length], ['regions-selected', regionSelected],
  ] as const) layout(layer, 'visibility', show ? 'visible' : 'none')
  if ((regionVisible || regionSelected || props.administrationRegions.length || props.occupations.length || props.cessions.length || props.contestedRegions.length) && !regionsRequested) {
    regionsRequested = true
    if (!useTiles) map.getSource<GeoJSONSource>('regions')?.setData(mapPath('regions.geojson'))
  }
  const countriesReady = loadLabels('country-labels')
  const regionsReady = regionVisible && props.politicalNames && loadLabels('region-labels')
  const earth = props.scenario.map === 'earth'
  const physical = earth && props.basemap !== 'political'
  const landscapeVisible = physical && props.landscapeNames
  const regionalLakesVisible = earth && props.lakes && zoom.value >= 4
  const placesVisible = earth && props.showPlaces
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
    map.getSource<GeoJSONSource>('places')?.setData(mapAsset('places.geojson'))
  }
  const colorVisible = props.basemap !== 'physical' || props.metric !== 'none'
  const alpha = props.basemap === 'political' ? 1 : props.basemap === 'combined' ? props.opacity : 0.72
  applyShades(map, 'countries', countryShades.value)
  applyShades(map, 'regions', regionShades.value)
  paint('neutral-land', 'fill-opacity', props.basemap === 'physical' ? 0 : alpha)
  paint('countries-fill', 'fill-opacity', colorVisible ? alpha : 0)
  // Keep the regions available for hit testing without drawing transparent polygons.
  paint('regions-fill', 'fill-opacity', regionShades.value.size ? alpha : 0)
  paint('countries-border', 'line-opacity', props.basemap === 'physical' ? 0.52 : 0.95)
  if (physical && !map.getSource('relief')) {
    map.addSource('relief', { type: 'image', url: mapAsset('relief.jpg'),
      coordinates: [[-179.99, 85.051], [179.99, 85.051], [179.99, -85.051], [-179.99, -85.051]] })
    map.addLayer({ id: 'relief', type: 'raster', source: 'relief' },
      props.scenario.hasPhysicalAtlas ? Object.keys(physicalLayers)[0] : 'sea-regions-fill')
  }
  if (map.getSource('relief')) paint('relief', 'raster-opacity', physical ? 0.84 : 0)
  if (props.scenario.hasPhysicalAtlas) {
    for (const layer of Object.keys(physicalLayers)) {
      layout(layer, 'visibility', props.physicalLayer === layer ? 'visible' : 'none')
      paint(layer, 'raster-opacity', props.metric === 'none' ? 0.88 : 0.36)
    }
  }
  layout('regions-fill', 'visibility', regionVisible ? 'visible' : 'none')
  const bordersVisible = !physical || props.basemap === 'combined' || props.politicalBorders
  layout('countries-border', 'visibility', bordersVisible ? 'visible' : 'none')
  layout('regions-border', 'visibility', regionVisible && bordersVisible ? 'visible' : 'none')
  const administrationFilter: FilterSpecification = ['in', ['get', 'id'], ['literal', props.administrationRegions]]
  filterLayer('administration-fill', administrationFilter)
  filterLayer('administration-outline', administrationFilter)
  filterLayer('contested-outline', ['in', ['get', 'id'], ['literal', props.contestedRegions]])
  styleTerritorialControl()
  filterLayer('selection-shade',['!=',['get','id'],owner ?? ''])
  paint('selection-shade','fill-opacity',owner && props.metric==='none' ? .18 : 0)
  for (const level of ['countries', 'regions', 'neutral']) {
    filterLayer(level + '-selected', ['==', ['get', 'id'], props.selected])
  }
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
  const members = props.constitution?.federations.flatMap(f => f.members) ?? []
  layout('sovereign-labels', 'visibility', !regionVisible && props.politicalNames ? 'visible' : 'none')
  if (props.politicalNames) {
    if (regionVisible) filterLayer('region-labels', ['>=', ['get', 'size'], 9.2 / pixelsPerWorldPixel])
    else {
      filterLayer('country-labels', ['all', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel],
        ['!', ['in', ['get', 'id'], ['literal', members]]]])
      filterLayer('sovereign-labels', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel])
    }
    filterLayer('territory-labels', ['>=', ['get', 'size'], 8.5 / pixelsPerWorldPixel])
  }
  const labels = [
    ...(props.constitution?.states ?? []).map(s => ({ id: s.id, name: s.name, size: 0.95 })),
    ...(props.constitution?.federations ?? []).map(f => ({ id: f.chair, name: f.name, size: f.id === 'USE' ? 2.4 : 1.15 })),
  ]
  const source = map.getSource<GeoJSONSource>('sovereign-labels')
  const key = JSON.stringify(labels)
  if (source && key !== sovereignKey) {
    sovereignKey = key
    source.setData({ type: 'FeatureCollection', features: labels.flatMap(l => {
      const seat = props.atlasCountries.find(c => c.id === l.id)
      return seat ? [{ type: 'Feature' as const, geometry: { type: 'Point' as const, coordinates: [seat.longitude, seat.latitude] },
        properties: { ...l, text: l.name } }] : []
    }) })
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

function choose(id: string, name: string) {
  emit('select', id, name)
}

function clearHover() {
  cancelAnimationFrame(hoverFrame)
  hoverFrame = 0
  hoverPoint = undefined
  hover.value = undefined
  if (map) {
    map.getCanvas().style.cursor = ''
    map.getCanvas().title = ''
  }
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
  const layers = labelsVisible ? hitLayers : hitLayersWithoutLabels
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
  for (const marker of reserveMarkers) marker.remove()
  reserveMarkers = props.nuclearReserves.map(({ territory, available }) => {
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker nuclear-reserve-marker'
    button.textContent = '◆ ' + available
    button.title = territory.name + ' · Nuclear reserve · ' + available + ' units'
    button.setAttribute('aria-label', button.title)
    button.addEventListener('click', event => {
      event.stopPropagation()
      choose(territory.id, territory.name)
    })
    return new Marker({ element: button }).setLngLat([territory.longitude, territory.latitude]).addTo(map!)
  })
}

const journeyMarkers = new Map<string, { marker: Marker; item: Journey }>()
let journeyFrame = 0

// Use the same positions for the route arrows and for placing unit labels.
const journeyLayout = computed(() => {
  const stacks = new Map<string, number>()
  const battles = new Set(props.showBattles ? props.battleMarkers.map(item => item.territory.id) : [])
  return (props.showMilitary ? props.journeys : []).flatMap(item => {
    const current = item.path[item.legIndex]
    if (!current) return []
    const next = item.path[item.legIndex + 1] ?? current
    const [lon, latitude] = routePosition(current, next, item.legProgress)
    const key = lon.toFixed(3) + ',' + latitude.toFixed(3)
    const stack = stacks.get(key) ?? 0
    stacks.set(key, stack + 1)
    const column = Math.ceil(stack / 2) * (stack % 2 === 0 ? 1 : -1)
    const atBattle = item.legProgress === 0 && battles.has(current.id)
    return [{ item, current, next, lon, latitude, column, atBattle }]
  })
})

function drawJourneys() {
  if (!map || !ready) return
  cancelAnimationFrame(journeyFrame)
  const items = journeyLayout.value
  const active = new Set(items.map(({ item }) => item.id))
  for (const [id, entry] of journeyMarkers) {
    if (!active.has(id)) {
      entry.marker.remove()
      journeyMarkers.delete(id)
    }
  }
  const lines: FeatureCollection<LineString | MultiLineString> = { type: 'FeatureCollection', features: [] }
  const transitions: ((fraction: number) => void)[] = []
  for (const { item, current, next, lon, latitude, column, atBattle } of items) {
    const selected = props.activeJourney === item.id
    const color = { Deployment: '#a53b1c', Return: '#126551', Transfer: '#32579c', Cruise: '#19728c' }[item.purpose]
    const here = { longitude: ((lon + 540) % 360) - 180, latitude }
    function segment(from: Position, to: Position, completed: boolean) {
      if (from.longitude === to.longitude && from.latitude === to.latitude) return
      lines.features.push({ type: 'Feature', properties: { color, completed, width: selected ? 5 : 2.5,
        opacity: !props.activeJourney || selected ? 1 : .45 }, geometry: routeLine(from, to) })
    }
    for (let i = 0; i + 1 < item.path.length; i++) {
      if (i === item.legIndex) {
        segment(current, here, true)
        segment(here, next, false)
      } else segment(item.path[i]!, item.path[i + 1]!, i < item.legIndex)
    }
    let entry = journeyMarkers.get(item.id)
    if (!entry) {
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'journey-marker'
      button.append(document.createElement('span'))
      button.addEventListener('click', event => {
        event.stopPropagation()
        const journey = journeyMarkers.get(item.id)?.item
        if (journey) emit('journey', journey)
      })
      const marker = new Marker({ element: button }).setLngLat([lon, latitude]).addTo(map)
      entry = { marker, item }
      journeyMarkers.set(item.id, entry)
    }
    const { marker, item: previous } = entry
    const button = marker.getElement()
    button.style.setProperty('--stack', String(column))
    button.title = [displayCountry({ id: item.countryId, name: item.country }), t(item.branch), t(item.purpose), current.name + ' → ' + item.destination.name,
      item.waiting ?? item.mode].filter(Boolean).join(' · ')
    button.setAttribute('aria-label', t('Inspect journey') + ' · ' + button.title)
    button.classList.toggle('selected', selected)
    button.style.setProperty('--journey-color', color)
    button.classList.toggle('waiting', !!item.waiting)
    button.classList.toggle('at-battle', atBattle)
    const arrow = button.firstElementChild as HTMLElement
    const end = routePosition(current, next, 1)
    arrow.style.transform = item.waiting ? '' : 'rotate(' + Math.atan2(current.latitude - end[1], end[0] - current.longitude) + 'rad)'
    if (props.animateTraffic && !reducedMotion() && !document.hidden && previous.reroutes === item.reroutes &&
      previous.legIndex === item.legIndex && previous.legProgress < item.legProgress) {
      const start = previous.legProgress
      transitions.push(t => marker.setLngLat(routePosition(current, next, start + t * (item.legProgress - start))))
    } else marker.setLngLat([lon, latitude])
    entry.item = item
  }
  const source = map.getSource<GeoJSONSource>('journeys')
  if (source) {
    const visibility = lines.features.length ? 'visible' : 'none'
    layout('journey-done', 'visibility', visibility)
    layout('journey-planned', 'visibility', visibility)
    source.setData(lines)
  } else if (lines.features.length) {
    map.addSource('journeys', { type: 'geojson', data: lines })
    for (const completed of [true, false]) {
      map.addLayer({ id: completed ? 'journey-done' : 'journey-planned', type: 'line', source: 'journeys',
        filter: ['==', ['get', 'completed'], completed], paint: {
          'line-color': ['get', 'color'], 'line-opacity': ['get', 'opacity'],
          'line-width': ['interpolate', ['linear'], ['zoom'], 1, ['*', .5, ['get', 'width']], 6.4, ['get', 'width']],
          ...(!completed ? { 'line-dasharray': [2, 2] } : {}),
        } })
    }
  }
  if (transitions.length) {
    const start = performance.now()
    const frame = (now: number) => {
      const fraction = Math.min(1, (now - start) / 400)
      for (const update of transitions) update(fraction)
      if (fraction < 1) journeyFrame = requestAnimationFrame(frame)
    }
    journeyFrame = requestAnimationFrame(frame)
  }
}

function routePosition(from: Position, to: Position, fraction: number): [number, number] {
  const difference = to.longitude - from.longitude
  const longitude = Math.abs(difference) > 180 ? difference - Math.sign(difference) * 360 : difference
  return [from.longitude + fraction * longitude, from.latitude + fraction * (to.latitude - from.latitude)]
}

function routeLine(from: Position, to: Position): LineString | MultiLineString {
  const start = routePosition(from, to, 0)
  const end = routePosition(from, to, 1)
  if (Math.abs(end[0]) <= 180) return { type: 'LineString', coordinates: [start, end] }

  const edge = Math.sign(end[0]) * 180
  const fraction = (edge - start[0]) / (end[0] - start[0])
  const latitude = routePosition(from, to, fraction)[1]
  const segments: [[number, number], [number, number]][] = [
    [start, [edge, latitude]],
    [[-edge, latitude], [to.longitude, to.latitude]],
  ]
  return { type: 'MultiLineString', coordinates: segments.filter(([a, b]) => a[0] !== b[0] || a[1] !== b[1]) }
}

function drawPowerRoutes() {
  if (!map || !ready) return
  tradeMarkers.forEach(item => item.marker?.remove())
  tradeMarkers = []
  const routes = props.powerRoutes.filter(route => route.delivered > 0 || route.infrastructure)
  const lines: FeatureCollection<LineString | MultiLineString> = {
    type: 'FeatureCollection',
    features: routes.map(route => ({
      type: 'Feature', properties: { delivered: route.delivered, contracted: route.contracted,
        usage: route.infrastructure ? route.delivered / Math.max(1e-10, route.contracted) : -1 },
      geometry: routeLine(route.from, route.to),
    })),
  }
  layout('power-routes', 'visibility', routes.length ? 'visible' : 'none')
  map.getSource<GeoJSONSource>('power-routes')?.setData(lines)
  for (const route of routes) {
    let title: string, symbol: string
    if (route.infrastructure) {
      const usage = route.contracted ? Math.round(100 * route.delivered / route.contracted) + '%' : t('Under construction')
      symbol = route.contracted ? usage : '…'
      title = route.from.name + ' ↔ ' + route.to.name + ' · ' + t(route.mode) + ' · ' + usage +
        ' · ' + route.delivered.toPrecision(3) + ' / ' + route.contracted.toPrecision(3) + ' TWh'
    } else {
      symbol = route.mode === 'grid' ? '⚡' : route.mode === 'rail' ? '🚆' : route.mode === 'pipeline' ? '⇢' : '⛴'
      title = route.from.name + ' → ' + route.to.name + ' · ' + route.delivered.toPrecision(3) + ' TWh · ' + t(route.mode)
    }
    const badge: Badge = { kind: 'trade', id: route.to.id, name: route.to.name, title, symbol }
    // Small sets from the energy panel stay directly tabbable.
    let marker: Marker | undefined
    if (routes.length <= 24) {
      const label = document.createElement('button')
      label.type = 'button'
      label.className = 'trade-marker'
      label.textContent = symbol
      label.title = title
      label.setAttribute('aria-label', title)
      label.addEventListener('click', event => { event.stopPropagation(); activateBadge(badge) })
      marker = new Marker({ element: label }).setLngLat(routePosition(route.from, route.to, .55)).addTo(map)
    }
    tradeMarkers.push({ marker, badge, from: route.from, to: route.to, moves: !route.infrastructure })
  }
  restartMotion()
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
  const lines: FeatureCollection<LineString | MultiLineString> = {
    type: 'FeatureCollection',
    features: routes.flatMap(route => passengerLegs(route).map(leg => ({
      type: 'Feature' as const,
      properties: { id: route.to.id, name: route.to.name, mode: leg.mode },
      geometry: routeLine(leg.from, leg.to),
    }))),
  }
  layout('passenger-links', 'visibility', routes.length ? 'visible' : 'none')
  map.getSource<GeoJSONSource>('passengers')?.setData(lines)
  const seats = (route: PassengerRoute) => route.flow.overnightTrips + route.flow.dayTrips
  for (const route of routes.filter(item => seats(item) > 0).sort((a, b) => seats(b) - seats(a))) {
    const symbol = route.flow.mode === 'air' ? '✈' : route.flow.mode === 'sea' ? '⛴' : '⇢'
    const title = itinerary(route) + ' · ' + seats(route) + ' / ' + route.flow.passengerCapacity + ' ' + t('Passenger seats')
    const badge: Badge = { kind: 'passenger', id: route.to.id, name: route.to.name, title, symbol }
    passengerMarkers.push({ badge, from: route.departure ?? route.from, to: route.gateway ?? route.to, moves: route.flow.mode !== 'road' })
  }
  restartMotion()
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

function drawBattles() {
  if (!map || !ready) return
  const separation = Math.max(24, activitySize(map.getZoom()) + 4)
  const groups: BattleMarker[][] = []
  const centers: { x: number; y: number }[] = []
  if (props.showBattles) {
    for (const battle of props.battleMarkers) {
      const { longitude, latitude } = battle.territory
      const point = map.project([longitude, latitude])
      const index = centers.findIndex(p => Math.abs(point.x - p.x) < separation && Math.abs(point.y - p.y) < separation)
      if (index >= 0) groups[index]!.push(battle)
      else {
        centers.push(point)
        groups.push([battle])
      }
    }
  }
  if (!changed('battle-groups', [groups, prefs.language])) return
  for (const marker of battleMapMarkers) marker.remove()
  battleMapMarkers = []
  for (const group of groups) {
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
    battleMapMarkers.push(new Marker({ element }).setLngLat([territory.longitude, territory.latitude]).addTo(map))
  }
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

function drawMilitary() {
  if (!map || !ready) return
  const next = new Map<string, Marker>()
  function reuse(key: string) {
    const marker = militaryMapMarkers.get(key)
    if (!marker) return false
    next.set(key, marker)
    return true
  }
  const view = map
  const { width, height, project, nearby } = viewport(view)
  const selectedCountry = owners.value.get(props.selected) ?? props.selected
  const armies = props.showMilitary ? props.militaryMarkers.filter(item => item.service !== 'Summary' &&
    !item.national && !item.approximateSite && item.personnel > 0 && nearby(item.territory)) : []
  armies.sort((a, b) => Number(b.territory.id === props.selected) - Number(a.territory.id === props.selected) ||
    Number(b.countryId === selectedCountry) - Number(a.countryId === selectedCountry) || b.personnel - a.personnel)
  // At world scale a single total replaces overlapping regional badges.
  // Keep the selected country's regional buttons available at any scale.
  const overview = props.scenario.map === 'earth' && zoom.value < 3.5
  const summaries = new Map<string, MilitaryMarker>()
  if (overview && props.showMilitary) {
    for (const item of props.militaryMarkers)
      if (item.service === 'Summary') summaries.set(item.countryId, { ...item })
  }
  const byRegion = new Map<string, MilitaryMarker[]>()
  for (const entry of armies) {
    if (overview && entry.countryId !== selectedCountry) {
      const current = summaries.get(entry.countryId)
      if (current) current.personnel += entry.personnel
      else summaries.set(entry.countryId, { ...entry })
      continue
    }
    // At sea the fleet marker already represents the whole regional roster.
    if (entry.service === 'Navy' && entry.territory.id.startsWith('sea-')) continue
    const group = byRegion.get(entry.territory.id) ?? []
    group.push(entry)
    byRegion.set(entry.territory.id, group)
  }
  const reserved = props.showBattles ? props.battleMarkers.filter(item => nearby(item.territory)).map(item => project(item.territory)) : []
  const stride = Math.max(24, activitySize(view.getZoom()) + 3)
  for (const { lon, latitude, column, atBattle } of journeyLayout.value) {
    const point = project({ longitude: lon, latitude })
    point.x += column * stride
    if (atBattle) point.y += stride
    reserved.push(point)
  }
  // Use screen-space bounds without measuring button layout on every pan.
  const occupied: { x: number; y: number; halfWidth: number; halfHeight: number }[] = []
  for (const { territory, available } of props.nuclearReserves) {
    const { x, y } = project(territory)
    occupied.push({ x, y, halfWidth: 12 + String(available).length * 3, halfHeight: 9 })
  }
  // Ease the transition from country totals to dense regional labels.
  const gap = props.scenario.map === 'earth' ? Math.min(30, Math.max(0, (5.5 - zoom.value) * 15)) : 0
  const overlaps = (x: number, y: number, halfWidth: number, halfHeight: number, spacing = 0) =>
    occupied.some(p => Math.abs(p.x - x) < halfWidth + p.halfWidth + 2 + spacing && Math.abs(p.y - y) < halfHeight + p.halfHeight + 2 + spacing) ||
    reserved.some(p => Math.abs(p.x - x) < halfWidth + 16 && Math.abs(p.y - y) < halfHeight + Math.max(14, stride / 2))
  const normalOffsets = [[0, -14], [0, 29], [0, -36], [0, 51], [28, 12], [-28, 12]] as const
  const offsets = props.scenario.map === 'earth' ? [[0, 9] as const, ...normalOffsets] : normalOffsets
  for (const entries of byRegion.values()) {
    const [entry] = entries
    if (!entry) continue
    const { id, name, longitude, latitude } = entry.territory
    const { x, y } = project(entry.territory)
    if (x < -32 || x > width + 32 || y < -25 || y > height + 40) continue
    const count = entries.length === 1 ? unitCount(entry.personnel) : '×' + entries.length
    const flags = entries.slice(0, 3).filter(army => army.flag)
    const halfWidth = 13 + flags.length * 8 + count.length * 2.9
    const cy = y + offsets[0]![1] - 9
    const alternate = entry.countryId === selectedCountry || zoom.value >= 5 || coversName(x, cy, halfWidth, 9) ||
      reserved.some(p => Math.abs(p.x - x) < halfWidth + 16 && Math.abs(p.y - cy) < 24)
    const free = (alternate ? offsets : offsets.slice(0, 1)).filter(([dx, dy]) =>
      !overlaps(x + dx, y + dy - 9, halfWidth, 9, entry.countryId === selectedCountry ? 0 : gap))
    const offset = free.find(([dx, dy]) => !coversName(x + dx, y + dy - 9, halfWidth, 9)) ??
      (entry.countryId === selectedCountry ? free[0] : undefined)
    if (!offset) continue
    occupied.push({ x: x + offset[0], y: y + offset[1] - 9, halfWidth, halfHeight: 9 })
    const key = JSON.stringify(['military-marker', entries, offset, prefs.language])
    if (reuse(key)) continue
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker'
    button.classList.toggle('naval-summary', entry.service === 'Navy')
    button.dataset.armyRegion = id
    button.title = displayCountry({ id: entry.countryId, name: entry.country }) + ' · ' + localPlace(name) +
      ' · ' + militaryCount.format(entry.personnel) + ' ' + t('personnel')
    if (entries.length > 1) button.title = localPlace(name) + ' · ' + entries.map(row =>
      displayCountry({ id: row.countryId, name: row.country })).join(', ')
    button.setAttribute('aria-label', button.title)
    button.append(unitIcon(entry.service === 'Navy'))
    for (const army of flags) button.append(flagIcon(army.flag))
    button.append(count)
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('army', entry.countryId, id, name)
    })
    next.set(key, new Marker({ element: button, offset: [...offset], anchor: 'bottom' })
      .setLngLat([longitude, latitude]).addTo(view))
  }
  if (summaries.size && !view.isMoving() && view.isSourceLoaded('countries')) {
    const countries = new Map(props.atlasCountries.map(country => [country.id, country]))
    const limit = zoom.value < 1 ? 8 : zoom.value < 2 ? 20 : zoom.value < 3 ? 48 : summaries.size
    const largest = [...summaries.values()].sort((a, b) => b.personnel - a.personnel).slice(0, limit)
    for (const item of largest) {
      const anchor = countries.get(item.countryId) ?? item.territory
      const { x, y } = project(anchor)
      if (x < 32 || x > width - 32) continue
      const dy = [0, -22, 22, -36, 36, -52, 52].find(offset => {
        const cy = y + offset
        return cy >= 12 && cy <= height - 12 && !coversName(x, cy, 44, 11) &&
          !occupied.some(point => Math.abs(point.x - x) < 112 && Math.abs(point.y - cy) < 64) &&
          !reserved.some(point => Math.abs(point.x - x) < 55 && Math.abs(point.y - cy) < 32) &&
          insideCountry(view, item.countryId, x, cy)
      })
      if (dy === undefined) continue
      const cy = y + dy
      occupied.push({ x, y: cy, halfWidth: 42, halfHeight: 11 })
      const key = JSON.stringify(['military-marker national-summary', item, anchor.longitude, anchor.latitude, dy, prefs.language])
      if (reuse(key)) continue
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'military-marker national-summary'
      button.title = displayCountry({ id: item.countryId, name: item.country }) + ' · ' +
        militaryCount.format(item.personnel) + ' ' + t('personnel')
      button.setAttribute('aria-label', button.title)
      button.append(unitIcon(false))
      if (item.flag) button.append(flagIcon(item.flag))
      button.append(unitCount(item.personnel))
      button.addEventListener('click', event => {
        event.stopPropagation()
        emit('military', item.countryId, item.country)
      })
      next.set(key, new Marker({ element: button, offset: [0, dy] })
        .setLngLat([anchor.longitude, anchor.latitude]).addTo(view))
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
    occupied.push({ x: x + offset[0], y: y + offset[1] - 9, halfWidth, halfHeight: 9 })
    const key = JSON.stringify(['military-marker naval-summary', fleet, offset, prefs.language, props.scenario.map])
    if (reuse(key)) continue
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker naval-summary'
    button.dataset.navalCountry = fleet.countryId
    button.dataset.navalRegion = fleet.territory.id
    const label = displayCountry({ id: fleet.countryId, name: fleet.country }) + ' · ' + t('Navy') +
      (fleet.submarines != null ? ' · ' + t('Submarines') + ' ' + militaryCount.format(fleet.submarines) : '')
    button.title = label + ' · ' + localPlace(fleet.territory.name) + ' · ' + militaryCount.format(fleet.personnel) + ' ' + t('personnel') +
      (fleet.aircraftCarriers != null ? ' · ' + t('Aircraft carriers') + ' ' + militaryCount.format(fleet.aircraftCarriers) : '')
    button.setAttribute('aria-label', props.scenario.map === 'earth' ? button.title : label)
    button.append(unitIcon(true))
    if (fleet.flag) button.append(flagIcon(fleet.flag))
    button.append(count)
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('fleet', fleet)
    })
    next.set(key, new Marker({ element: button, offset: [...offset], anchor: 'bottom' })
      .setLngLat([fleet.territory.longitude, fleet.territory.latitude]).addTo(view))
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
      if (offset) occupied.push({ x: point.x + offset[0], y: point.y + offset[1], halfWidth, halfHeight })
      return offset
    }
    let offset = place()
    if (!offset && kinds.length > 1) {
      kinds.splice(1)
      offset = place()
    }
    if (!offset) continue
    const key = JSON.stringify(['military-site', rows, prefs.language, kinds, offset])
    if (reuse(key)) continue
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
  for (const [key, marker] of militaryMapMarkers) if (!next.has(key)) marker.remove()
  militaryMapMarkers = next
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
  const selected = owners.value.get(props.selected)
  return mappedTerminals.value.map(({ terminal, activity, activeRestriction }) => {
    const joint = shared.get(terminal.id) ?? []
    const restricted = !!(activeRestriction || activity?.causeId)
    const priority = terminal.regionId === props.selected ? 3 :
      selected && owners.value.get(terminal.regionId) === selected ? 2 : restricted ? 1 : 0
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
  const transport = props.showTerminals ? props.civilTransport : null
  if (transport) {
    const lookup = new Map(mappedTerminals.value.map(item => [item.terminal.id, item.terminal] as const))
    for (const movement of transport.movements) {
      if (movement.traffic !== 'food' || movement.delivered <= 0) continue
      const from = lookup.get(movement.fromTerminalId)
      const to = lookup.get(movement.toTerminalId)
      if (!from || !to) continue
      const title = from.name + ' → ' + to.name + ' · ' + movement.delivered + ' ' + t('food units')
      const badge: Badge = { kind: 'terminal', id: to.id, regionId: to.regionId, name: to.name, symbol: '⛴', title }
      foodMarkers.push({ badge, from, to, moves: true })
    }
  }
  restartMotion()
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
  if (!changed('focused-site', site ?? null)) return
  focusedSite?.remove()
  focusedSite = undefined
  if (!site) return
  const label = document.createElement('button')
  label.type = 'button'
  label.className = 'infrastructure-marker map-site'
  label.title = site.name
  label.setAttribute('aria-label', site.name)
  label.append(siteSymbol(site.kind, 'infrastructure'))
  label.addEventListener('click', event => {
    event.stopPropagation()
    emit('infrastructure', site.id)
  })
  focusedSite = new Marker({ element: label }).setLngLat([site.longitude, site.latitude]).addTo(map)
}

function reducedMotion() {
  return prefs.reduced || prefs.saver || motionPreference?.matches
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
  const bounds = map.getBounds()
  const west = bounds.getWest(), east = bounds.getEast(), north = bounds.getNorth(), south = bounds.getSouth()
  // Keep a route crossing the viewport even when both endpoints are outside it.
  // Align the shorter arc to the current world copy at the antimeridian.
  visibleRoutes = routes.filter(({ from, to, marker }) => {
    if (marker) return true
    if (Math.max(from.latitude, to.latitude) < south || Math.min(from.latitude, to.latitude) > north) return false
    const [end] = routePosition(from, to, 1)
    const offset = 360 * Math.round((west + east - from.longitude - end) / 720)
    return Math.max(from.longitude, end) + offset >= west && Math.min(from.longitude, end) + offset <= east
  })
  animateTrade(performance.now(), true)
}

function animateTrade(time: number, reset = false) {
  if (!map || !ready) return
  if (!reset && map.isMoving()) return // moveend resumes with a fresh viewport
  if (!reset && (time - lastMotion < 80 || (hasTraffic && !map.isSourceLoaded('traffic-badges')))) {
    tradeFrame = requestAnimationFrame(animateTrade)
    return
  }
  lastMotion = time
  const moving = props.animateTraffic && !reducedMotion() && !document.hidden
  const batch = badgeBatch(map, 'traffic-badges')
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
    batch.add(badge, pos[0], pos[1])
    any = true
  }
  if (any || hasTraffic) batch.publish()
  hasTraffic = any
  if (canMove) tradeFrame = requestAnimationFrame(animateTrade)
}

function focus(id: string, panelWidth = 0) {
  if (!map) return
  const offset: [number, number] = [-panelWidth / 2, 0]
  const duration = reducedMotion() ? 0 : 450
  for (const country of props.atlasCountries) {
    if (country.id === id) {
      const area = country.areaKm2 ?? 100_000
      const zoom = Math.min(9, Math.max(2, 5.6 - Math.log2(Math.max(area, 1) / 80_000) / 2))
      map.easeTo({ center: [country.longitude, Math.max(-82, Math.min(82, country.latitude))], zoom, duration, offset })
      return
    }
    const region = country.regions.find(item => item.id === id)
    if (region) {
      map.easeTo({ center: [region.longitude, region.latitude], zoom: Math.max(map.getZoom(), 6), duration, offset })
      return
    }
  }
}

function home(duration = 400) {
  if (!map) return
  if(reducedMotion()) duration=0
  const bounds = fictionalBounds
    ? map.cameraForBounds(fictionalBounds, { padding: { top: 135, bottom: 95, left: 48, right: 48 } })
    : map.cameraForBounds([[-179.999, -77], [179.999, 83.7]], { padding: 18 })
  if (bounds?.center && bounds.zoom !== undefined) map.easeTo({ center: bounds.center, zoom: bounds.zoom, duration })
}

function focusInfrastructure() {
  markFocusedSite()
  const site = props.focusedInfrastructure
  if (!map || !ready || !site) return
  const point = sitePosition(site)
  map.easeTo({ center: [point.longitude, point.latitude], zoom: Math.max(map.getZoom(), 8), duration: reducedMotion() ? 0 : 450 })
}

function focusArmyMarker(regionId: string, fleetCountry?: string) {
  const button = [...militaryMapMarkers.values()].find(marker => {
    const data = marker.getElement().dataset
    return fleetCountry ? data.navalCountry === fleetCountry && data.navalRegion === regionId : data.armyRegion === regionId
  })?.getElement()
  if (!button?.isConnected) return false
  button.focus({ preventScroll: true })
  return true
}

function focusJourney(item: Journey, width: number) {
  const point = item.path[item.legIndex]
  if (!map || !point) return
  const next = item.path[item.legIndex + 1] ?? point
  map.easeTo({ center: routePosition(point, next, item.legProgress), offset: [-width / 2, 0],
    duration: motionPreference?.matches ? 0 : 350 })
}

function place(x:number,y:number) { map?.easeTo({ center:[x,y],zoom:8,duration:reducedMotion()?0:450 }) }
function zoomToSites() {
  if (map) map.easeTo({ zoom: Math.max(4.5, map.getZoom()), duration: reducedMotion() ? 0 : 400 })
}
defineExpose({ zoomToSites, place, focus, home, focusArmyMarker, focusJourney })

const useTiles = tiled && props.scenario.map === 'earth'
const vectorLayer = useTiles ? { 'source-layer': 'atlas' } : {}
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
let motionPreference: MediaQueryList | undefined

function resizeSymbols(level: number) {
  const style = container.value?.style
  style?.setProperty('--site-size', 24 * siteScale(level) + 'px')
  style?.setProperty('--activity-size', activitySize(level) + 'px')
}

onMounted(() => {
  motionPreference = matchMedia('(prefers-reduced-motion: reduce)')
  motionPreference.addEventListener('change', restartMotion)
  document.addEventListener('visibilitychange', restartMotion)
  if (!container.value) return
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
          { id: 'neutral-land', type: 'fill', source: 'neutral',
            paint: { 'fill-color': geographicLandColor, 'fill-outline-color': '#5d5547' } },
          { id: 'countries-fill', type: 'fill', source: 'countries', ...vectorLayer,
            paint: { 'fill-color': ['to-color', ['feature-state', 'shade'], politicalColor] } },
          { id: 'regions-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'fill-color': ['to-color', ['feature-state', 'shade'], 'rgba(0,0,0,0)'], 'fill-opacity': 0 } },
          { id: 'administration-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'fill-color': '#f2d189', 'fill-opacity': 0.2 } },
          { id: 'cession-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'occupation-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'lakes', type: 'fill', source: 'lakes', paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          { id: 'regional-lakes', type: 'fill', source: 'regional-lakes', layout: { visibility: 'none' },
            paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          { id: 'lake-sectors', type: 'fill', source: 'sea-regions', layout: { visibility: 'none' },
            filter: ['==', ['get', 'lake'], true],
            paint: { 'fill-color': '#245371', 'fill-opacity': 0.8, 'fill-outline-color': '#73a9c5' } },
          ...riverLayers.map(layer=>({...layer,...vectorLayer})),
          { id: 'port-rivers', type: 'line', source: 'port-rivers', minzoom: 5, paint: riverLayers[0]!.paint },
          { id: 'regions-border', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'line-color': '#dbe5e1', 'line-width': 0.65, 'line-opacity': 0.55 } },
          { id: 'countries-border', type: 'line', source: 'countries', ...vectorLayer,
            paint: { 'line-color': '#263841', 'line-width': ['interpolate', ['linear'], ['zoom'], 0, 0.65, 7, 1.5] } },
          { id: 'contested-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f5bd49', 'line-width': 3, 'line-dasharray': [2, 1] } },
          { id: 'administration-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f2d189', 'line-width': 2, 'line-dasharray': [2, 1] } },
          { id: 'power-routes', type: 'line', source: 'power-routes', layout: { visibility: 'none' },
            paint: { 'line-color': ['step',['get','usage'],'#e9c078',0,'#52ceb6',0.7,'#ffc156',0.9,'#fe7777'],
              'line-width': 2.5, 'line-dasharray': [2, 2] } },
          { id: 'passenger-links', type: 'line', source: 'passengers', layout: { visibility: 'none' }, paint: {
            'line-color': ['match', ['get', 'mode'], 'air', '#94d5ff', 'sea', '#70bcdb', 'rail', '#f4c578', '#b9a7f2'],
            'line-width': 3, 'line-opacity': 0.85,
          } },
          { id:'selection-shade', type:'fill',source:'countries', ...vectorLayer,paint:{'fill-color':'#041921','fill-opacity':0} },
          { id: 'countries-selected', type: 'line', source: 'countries', ...vectorLayer,
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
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
            visibility: 'none', 'icon-image': 'settlement', 'icon-padding': 1,
            'text-field': ['get', 'name'], 'text-font': ['Arial', 'sans-serif'],
            'text-variable-anchor': ['left', 'right', 'top', 'bottom'],
            'text-radial-offset': 0.55,
            'text-size': ['interpolate', ['linear'], ['zoom'], 2, 10, 7, 13, 11, 16],
            'symbol-sort-key': ['get', 'rank'], 'text-padding': 3,
          }, paint: {
            'text-color': '#f5f5ee', 'text-halo-color': '#18242d', 'text-halo-width': 1.2,
            'text-opacity-transition': { duration: 0, delay: 0 },
            'icon-opacity-transition': { duration: 0, delay: 0 },
          } },
          territoryLabels('country-labels', true),
          territoryLabels('sovereign-labels', true),
          ...symbols, ...pointLayers,
        ]),
      },
    })
    home(0)
    let previousZoom = map.getZoom()
    map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right')
    map.on('load', () => {
      ready = true
      drawJourneys()
      zoom.value = map?.getZoom() ?? 2
      resizeSymbols(zoom.value)
      emit('zoom', zoom.value)
      if (useTiles) {
        for (const [id,color] of Object.entries(countryColors)) countryPalette.set(id, territoryColor(color))
        styleTerritorialControl()
      }
      const countrySource = useTiles ? undefined : map?.getSource<GeoJSONSource>('countries')
      void countrySource?.getData().then(async data => {
        if (data.type !== 'FeatureCollection') return
        for (const item of data.features) {
          const { id, color } = item.properties ?? {}
          if (typeof id === 'string' && typeof color === 'string') countryPalette.set(id, territoryColor(color))
        }
        styleTerritorialControl()
        if (props.scenario.map === 'fiction') {
          fictionalBounds = await countrySource.getBounds()
          home(0)
        }
      })
      if (props.scenario.map === 'earth') {
        map?.getSource<GeoJSONSource>('territory-labels')?.setData(mapAsset('territory-labels.geojson'))
      }
      styleMap()
      showSeaRegionLayer()
      drawPowerRoutes()
      drawPassengers()
      drawTerminals()
      drawFoodTraffic()
      drawCivic()
      drawBattles()
      drawMilitary()
      drawNuclearReserves()
      drawInfrastructure()
      focusInfrastructure()
    })
    map.on('moveend', () => {
      container.value?.classList.remove('moving')
      summaryPositions.clear()
      namesChanged = true
      countCivic()
      drawBattles()
      // Earth markers wait for the new label positions instead of briefly
      // jumping back to their unadjusted positions at the end of each pan.
      if (props.scenario.map !== 'earth') drawMilitary()
      if (props.showTerminals) drawTerminals()
      if (tradeMarkers.length || passengerMarkers.length || foodMarkers.length) restartMotion()
    })
    map.on('zoom', () => {
      if (!map) return
      const currentZoom = map.getZoom()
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
      styleMap()
    })
    // Tile loading for unrelated layers can keep a live map from reaching idle.
    // Restore labels only after their own sources have finished the zoom change.
    map.on('render', () => {
      const view = map
      if (!view || !ready || (labelsVisible && !namesChanged) || view.isMoving()) return
      const layers = [...labelLayers, 'landscape-labels', 'places']
      if (layers.every(id => view.getLayoutProperty(id, 'visibility') === 'none' || view.isSourceLoaded(id))) {
        showLabels(true)
        if (namesChanged && props.scenario.map === 'earth') {
          if (zoom.value < 3.5 && props.showMilitary && !view.isSourceLoaded('countries')) return
          coversName = visibleNames(view, localPlace)
          drawMilitary()
        }
        namesChanged = false
      }
    })
    map.on('click', event => {
      if (!ready || !map) return
      const layers = labelsVisible ? hitLayers : hitLayersWithoutLabels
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
          const owner = props.atlasCountries.find(c => c.regions.some(r => r.id === id))
          if (owner) choose(owner.id, owner.name)
          else choose(id, name)
        }
        else if (item.layer.id === 'places') choose(id, String(item.properties.territory))
        else choose(id, name)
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
      if (!map || !ready || map.isMoving()) return
      hoverPoint = event.point
      if (!hoverFrame) hoverFrame = requestAnimationFrame(updateHover)
    })
    map.on('error', event => {
      if (!ready) error.value = event.error.message
    })
  } catch {
    error.value = 'WebGL is unavailable. Use the territory list to explore the simulation.'
  }
})

watch(() => props.showSeaRegions, showSeaRegionLayer)
watch([
  () => prefs.language, () => prefs.contrast, () => prefs.theme, () => prefs.reduced, () => prefs.saver, () => props.theme, () => props.atlasCountries, () => props.selected, () => props.basemap, () => props.metric, () => props.level, () => props.opacity, () => props.rivers,
  () => props.physicalLayer, () => props.lakes, () => props.landscapeNames, () => props.showPlaces, () => props.politicalBorders,
  () => props.politicalNames,
  () => props.administrationRegions.join(','),
  () => JSON.stringify([props.occupations, props.cessions, props.contestedRegions]),
  countryShades, regionShades,
], styleMap)
watch([() => props.powerRoutes, () => prefs.language], drawPowerRoutes)
watch([() => props.showPassengers && props.passengerRoutes, () => prefs.language], drawPassengers)
watch([terminalRows, () => prefs.language], drawTerminals)
watch([() => props.showTerminals && props.civilTransport, () => prefs.language], drawFoodTraffic)
watch(() => props.infrastructureSites, drawInfrastructure)
watch([() => props.showCivic, () => props.showCivic && props.civicMarkers, () => prefs.language], drawCivic)
watch([() => prefs.language, () => props.showBattles, () => props.showBattles && props.battleMarkers], () => {
  drawBattles()
  drawMilitary()
})
watch([() => props.atlasCountries, () => props.showStations, () => props.showMilitary, () => props.showMilitaryPorts, () => props.showMilitaryAirfields, () => props.showTerminals, () => props.selected,
  () => props.level, () => props.politicalNames, () => prefs.language, () => props.militaryMarkers, () => props.nuclearReserves, journeyLayout], drawMilitary)
watch([() => props.journeys, () => props.showMilitary, () => props.activeJourney, () => prefs.language,
  () => props.showBattles && props.battleMarkers.map(b => b.territory.id).join(',')], drawJourneys)
watch(() => props.focusedInfrastructure, focusInfrastructure)
watch(() => props.nuclearReserves.map(item => item.territory.id + '/' + item.available).join(','), drawNuclearReserves)
watch([() => props.animateTraffic, () => prefs.saver, () => prefs.reduced], restartMotion)
onBeforeUnmount(() => {
  clearHover()
  for (const entry of journeyMarkers.values()) entry.marker.remove()
  cancelAnimationFrame(journeyFrame)
  civicMarker?.remove()
  for (const marker of battleMapMarkers) marker.remove()
  for (const marker of militaryMapMarkers.values()) marker.remove()
  for (const marker of reserveMarkers) marker.remove()
  for (const marker of terminalMarkers.values()) marker.remove()
  cancelAnimationFrame(tradeFrame)
  motionPreference?.removeEventListener('change', restartMotion)
  document.removeEventListener('visibilitychange', restartMotion)
  focusedSite?.remove()
  map?.remove()
  map = undefined
})
</script>

<template>
  <div ref="container" class="map-canvas" :aria-label="t(basemap==='physical' ? 'Interactive physical map' : basemap==='combined' ? 'Interactive combined map' : 'Interactive political map')" />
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
    <div>{{ t('Population') }}<b>{{ compact(profile.c.accounting?.population ?? profile.c.presentPopulation) }}</b></div>
    <div v-if="profile.r?.gdp!=null">GDP<b>{{ currency(profile.r.gdp*1e6,countries) }}</b></div>
    <div v-if="profile.r">{{ t('Real GDP growth') }}<b>{{ formatValue(profile.r,'growth') }}</b></div>
    <div v-if="profile.r">{{ t('Political stability') }}<b>{{ formatValue(profile.r,'stability') }}</b></div>
    <div>{{ t('Satisfaction') }}<b>{{ profile.c.satisfaction.toFixed(1) }}</b></div>
    <small v-if="metric!=='none'">{{ t(profile.label) }} · {{ profile.value }}</small>
    <small v-else>{{ t(profile.c.regime) }}</small>
  </aside>
  <p v-if="error" class="map-error" role="status">{{ error }}</p>
</template>
