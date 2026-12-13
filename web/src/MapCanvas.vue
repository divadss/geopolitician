<script setup lang="ts">
import { prefs, currency, compact, displayCountry } from './observer/preferences'
import type { Theme } from './observer/atlas'
import { t } from './observer/locale'
import { formatValue, type RankedCountry } from './rankings'
import { accessible } from './map-metrics'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Map as MapLibreMap, NavigationControl, Marker } from 'maplibre-gl'
import type { ExpressionSpecification, FilterSpecification, GeoJSONSource, GeoJSONSourceSpecification, LineLayerSpecification, LngLatBounds, SymbolLayerSpecification } from 'maplibre-gl'
import type { FeatureCollection, LineString, MultiLineString } from 'geojson'
import 'maplibre-gl/dist/maplibre-gl.css'
import type { AtlasCountry, BattleMarker, CivicMarker, CivilTransport, Country, EnergyRoute, HistoricalTransportSite, Journey, MilitaryMarker, PassengerRoute, Region, Constitution, RegionalOccupation, RouteEndpoint, Scenario } from './api'
import { metrics, nationalMetric, palette } from './map-metrics'
import { tiled, vector, countryColors } from './vector-tiles'
import { flagAsset, mapAsset } from './map-assets'
import { infrastructureIcon } from './infrastructure-icons'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'
import type { NuclearReserveMarker } from './api'
import { request } from './api'

const props = defineProps<{
  theme?: Theme
  rows: RankedCountry[]
  scenario: Scenario
  countries: Country[]
  atlasCountries: AtlasCountry[]
  selected: string
  basemap: Basemap
  physicalLayer: PhysicalLayer | ''
  metric: Metric
  level: MapLevel
  opacity: number
  routes: EnergyRoute[]
  trade: boolean
  rivers: boolean
  lakes: boolean
  landscapeNames: boolean
  showPlaces: boolean
  politicalBorders: boolean
  politicalNames: boolean
  showFlags: boolean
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
  civic: [id: string, regionId: string, name: string]
  battle: [id: string, regionId: string, name: string]
  military: [id: string, name: string]
  journey: [item: Journey]
  army: [countryId: string, regionId: string, regionName: string]
  sea: [regionId: string, name: string, area: number]
}>()
const container = ref<HTMLDivElement>()
const error = ref('')
const zoom = ref(2)
const hover = ref<{ id:string; x:number; y:number }>()
const owners = computed(()=>new Map(props.atlasCountries.flatMap(c=>[c,...c.regions].map(r=>[r.id,c.id] as const))))
const profile = computed(()=>{
  if(!hover.value) return
  const id = owners.value.get(hover.value.id) ?? hover.value.id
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
interface TrafficMarker { marker: Marker; from: Position; to: Position; moves: boolean }
let tradeMarkers: TrafficMarker[] = []
let passengerMarkers: TrafficMarker[] = []
let foodMarkers: TrafficMarker[] = []
let terminalMarkers: Marker[] = []
let civicMapMarkers: Marker[] = []
let battleMapMarkers: Marker[] = []
let militaryMapMarkers = new Map<string, Marker>()
let reserveMarkers: Marker[] = []
const flagMarkers = new Map<string, Marker>()
const infrastructureMarkers = new Map<string, Marker>()
const infrastructureZoom = 5
let tradeFrame = 0
// Use the same subdued palette for the base fill, transfers and occupation stripes.
const atlasColor: ExpressionSpecification = ['to-color', ['get', 'color'], '#41565c']
const tint = '#92abb5'
const colorWeight = 0.52
const politicalColor: ExpressionSpecification = props.scenario.map === 'earth'
  ? ['interpolate', ['linear'], colorWeight, 0, tint, 1, atlasColor] : atlasColor

function territoryColor(color: string) {
  if (props.scenario.map !== 'earth' || !/^#[0-9a-f]{6}$/i.test(color)) return color
  const rgb = [1, 3, 5].map(i => Math.round(parseInt(color.slice(i, i + 2), 16) * colorWeight +
    parseInt(tint.slice(i, i + 2), 16) * (1 - colorWeight)))
  return 'rgb(' + rgb.join(',') + ')'
}
let regionsRequested = false
let regionLabelsRequested = false
let landscapeRequested = false
let regionalLakesRequested = false
let placesRequested = false
let seaRegionsRequested = false
let seaRegionsApplied = false
let seaRegionGeometry: FeatureCollection | undefined
const missingColor = '#39434b'
const geographicLandColor = '#887d69'
const labelLayers = ['sovereign-labels', 'region-labels', 'country-labels', 'territory-labels']
const landLayers = ['occupation-fill', 'cession-fill', 'administration-fill', 'regions-fill', 'countries-fill', 'neutral-land']
const hitLayers = ['passenger-links', 'places', ...labelLayers, ...landLayers]
const hitLayersWithoutLabels = ['passenger-links', ...landLayers]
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
      'text-ignore-placement': country,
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

function colors(items: (Country | Region)[], national: boolean): ExpressionSpecification {
  const selectedMetric = metrics[props.metric]
  const values = !national && props.regionValues ? new Map(Object.entries(props.regionValues)) : new Map(items.map(item => [item.id, props.theme
    ? props.theme.values.get(national ? item.id : owners.value.get(item.id) ?? item.id) ?? null
    : selectedMetric.value(item)]))
  if (national) {
    for (const country of props.atlasCountries) {
      if (values.has(country.id)) continue
      if (props.metric === 'gdp') values.set(country.id, country.gdpPerCapita)
      if (props.metric === 'density' && country.population !== null && country.areaKm2 && country.areaKm2 > 0) {
        values.set(country.id, country.population / country.areaKm2)
      }
    }
  }
  const choices: string[] = []
  for (const [id, value] of values) {
    if (value === null || !Number.isFinite(value)) {
      choices.push(id, missingColor)
      continue
    }
    const bin = (props.theme?.bounds ?? selectedMetric.bounds).filter(bound => value >= bound - 1e-10).length
    choices.push(id, (prefs.contrast ? accessible : palette)[bin]!)
  }
  const fallback = national ? missingColor : 'rgba(0,0,0,0)'
  const [firstId, firstColor, ...rest] = choices
  return firstId && firstColor ? ['match', ['get', 'id'], firstId, firstColor, ...rest, fallback] : ['literal', fallback]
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
  const [region, color, ...shades] = cessions.flatMap(item => [item.regionId, countryPalette.get(item.sovereign)!])
  filterLayer('cession-fill', ['in', ['get', 'id'], ['literal', cessions.map(item => item.regionId)]])
  if (region && color) {
    const current = props.atlasCountries.flatMap(c => c.regions.map(r => [r.id, c.id] as const))
    const owners = new Map(current)
    const nations = new Map(props.countries.map(c => [c.id, c]))
    const affected = cessions.flatMap(t => {
      const c = nations.get(owners.get(t.regionId) ?? t.sovereign)
      return c ? [{ ...c, id: t.regionId }] : []
    })
    paint('cession-fill', 'fill-color', props.metric === 'none'
      ? ['match', ['get', 'id'], region, color, ...shades, color] : colors(affected, false))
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
  if (changed(layer + ':' + name, value)) map?.setPaintProperty(layer, name, value)
}
function layout(layer: string, name: string, value: Parameters<MapLibreMap['setLayoutProperty']>[2]) {
  if (changed(layer + ':' + name, value)) map?.setLayoutProperty(layer, name, value)
}
function filterLayer(layer: string, filter: FilterSpecification) {
  if (changed(layer + ':filter', filter)) map?.setFilter(layer, filter)
}
let sovereignKey = ''
function styleMap() {
  if (!map || !ready) return
  paint('ocean', 'background-color', prefs.theme==='light' ? '#adcdd9' : '#15232e')
  paint('countries-fill', 'fill-color-transition', { duration:reducedMotion() ? 0 : 450 })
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
  if (regionVisible && props.politicalNames && !regionLabelsRequested) {
    regionLabelsRequested = true
    map.getSource<GeoJSONSource>('region-labels')?.setData(mapPath('region-labels.geojson'))
  }
  const earth = props.scenario.map === 'earth'
  const physical = earth && props.basemap !== 'political'
  const landscapeVisible = physical && props.landscapeNames
  const regionalLakesVisible = earth && props.lakes && zoom.value >= 4
  const placesVisible = earth && props.showPlaces
  if (landscapeVisible && !landscapeRequested) {
    landscapeRequested = true
    map.getSource<GeoJSONSource>('landscape-labels')?.setData(mapAsset('landscape-labels.geojson'))
  }
  if (regionalLakesVisible && !regionalLakesRequested) {
    regionalLakesRequested = true
    map.getSource<GeoJSONSource>('regional-lakes')?.setData(mapAsset('regional-lakes.geojson'))
  }
  if (placesVisible && !placesRequested) {
    placesRequested = true
    map.getSource<GeoJSONSource>('places')?.setData(mapAsset('places.geojson'))
  }
  const colorVisible = props.basemap !== 'physical' || props.metric !== 'none'
  const alpha = props.basemap === 'political' ? 1 : props.basemap === 'combined' ? props.opacity : 0.72
  paint('countries-fill', 'fill-color', props.metric === 'none' ? politicalColor : colors(props.countries, true))
  if (regionVisible) {
    const transparent = props.metric === 'none' || nationalMetric(props.metric)
    paint('regions-fill', 'fill-color', transparent || !props.regionValues ? 'rgba(0,0,0,0)' : colors([], false))
  }
  paint('neutral-land', 'fill-opacity', props.basemap === 'physical' ? 0 : alpha)
  paint('countries-fill', 'fill-opacity', colorVisible ? alpha : 0)
  paint('regions-fill', 'fill-opacity', colorVisible ? alpha : 0)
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
  layout('lakes', 'visibility', earth && props.lakes ? 'visible' : 'none')
  layout('regional-lakes', 'visibility', regionalLakesVisible ? 'visible' : 'none')
  filterLayer('regional-lakes', ['<=', ['get', 'zoom'], zoom.value])
  layout('country-labels', 'visibility', !regionVisible && props.politicalNames ? 'visible' : 'none')
  layout('region-labels', 'visibility', regionVisible && props.politicalNames ? 'visible' : 'none')
  layout('territory-labels', 'visibility', props.politicalNames ? 'visible' : 'none')
  layout('landscape-labels', 'visibility', landscapeVisible ? 'visible' : 'none')
  const hiddenNames = [...(props.rivers ? [] : ['river']), ...(props.lakes ? [] : ['lake'])]
  filterLayer('landscape-labels', [
    'all', ['<=', ['get', 'zoom'], zoom.value], ['!', ['in', ['get', 'kind'], ['literal', hiddenNames]]],
  ])
  layout('places', 'visibility', placesVisible ? 'visible' : 'none')
  filterLayer('places', ['<=', ['get', 'zoom'], zoom.value])
  paintLabelOpacity()
  const pixelsPerWorldPixel = 2 ** zoom.value
  const members = props.constitution?.federations.flatMap(f => f.members) ?? []
  filterLayer('country-labels', ['all', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel],
    ['!', ['in', ['get', 'id'], ['literal', members]]]])
  layout('sovereign-labels', 'visibility', !regionVisible && props.politicalNames ? 'visible' : 'none')
  filterLayer('sovereign-labels', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel])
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
  filterLayer('region-labels', ['>=', ['get', 'size'], 9.2 / pixelsPerWorldPixel])
  filterLayer('territory-labels', ['>=', ['get', 'size'], 8.5 / pixelsPerWorldPixel])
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
}

function choose(id: string, name: string) {
  emit('select', id, name)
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
  layout('sea-regions-fill', 'visibility', props.showSeaRegions ? 'visible' : 'none')
  layout('sea-regions-border', 'visibility', props.showSeaRegions ? 'visible' : 'none')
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

function drawJourneys() {
  if (!map || !ready) return
  cancelAnimationFrame(journeyFrame)
  const items = props.showMilitary ? props.journeys : []
  const active = new Set(items.map(item => item.id))
  for (const [id, entry] of journeyMarkers) {
    if (!active.has(id)) {
      entry.marker.remove()
      journeyMarkers.delete(id)
    }
  }
  const lines: FeatureCollection<LineString | MultiLineString> = { type: 'FeatureCollection', features: [] }
  const transitions: ((fraction: number) => void)[] = []
  const stacks = new Map<string, number>()
  for (const item of items) {
    const current = item.path[item.legIndex]
    if (!current) continue
    const next = item.path[item.legIndex + 1] ?? current
    const selected = props.activeJourney === item.id
    const color = { Deployment: '#a53b1c', Return: '#126551', Transfer: '#32579c', Cruise: '#19728c' }[item.purpose]
    const [lon, latitude] = routePosition(current, next, item.legProgress)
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
      const marker = new Marker({ element: button, offset: [0, -23] }).setLngLat([lon, latitude]).addTo(map)
      entry = { marker, item }
      journeyMarkers.set(item.id, entry)
    }
    const { marker, item: previous } = entry
    const key = lon.toFixed(3) + ',' + latitude.toFixed(3)
    const stack = stacks.get(key) ?? 0
    stacks.set(key, stack + 1)
    marker.setOffset([30 * Math.ceil(stack / 2) * (stack % 2 === 0 ? 1 : -1), -23])
    const button = marker.getElement()
    button.title = [item.country, item.branch, t(item.purpose), current.name + ' → ' + item.destination.name,
      item.waiting ?? item.mode].filter(Boolean).join(' · ')
    button.setAttribute('aria-label', 'Inspect journey · ' + button.title)
    button.classList.toggle('selected', selected)
    button.style.backgroundColor = color
    const arrow = button.firstElementChild as HTMLElement
    arrow.textContent = item.waiting ? 'Ⅱ' : '➤'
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
  if (source) source.setData(lines)
  else if (items.length) {
    map.addSource('journeys', { type: 'geojson', data: lines })
    for (const completed of [true, false]) {
      map.addLayer({ id: completed ? 'journey-done' : 'journey-planned', type: 'line', source: 'journeys',
        filter: ['==', ['get', 'completed'], completed], paint: {
          'line-color': ['get', 'color'], 'line-width': ['get', 'width'], 'line-opacity': ['get', 'opacity'],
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

function drawTrade() {
  if (!map || !ready) return
  tradeMarkers.forEach(item => item.marker.remove())
  tradeMarkers = []
  const focus = props.atlasCountries.find(country => country.id === props.selected || country.regions.some(region => region.id === props.selected))
  const ids = new Set(focus ? [focus.id, ...focus.regions.map(region => region.id)] : props.selected ? [props.selected] : [])
  const preferred = (route: EnergyRoute) => ids.has(route.from.id) || ids.has(route.to.id)
  const routes = props.trade
    ? [...props.routes].sort((a, b) => Number(preferred(b)) - Number(preferred(a)) || b.contracted - a.contracted)
      .slice(0, zoom.value < 4 ? 12 : 60)
    : []
  const lines: FeatureCollection<LineString | MultiLineString> = {
    type: 'FeatureCollection',
    features: routes.map(route => ({
      type: 'Feature', properties: { delivered: route.delivered, contracted: route.contracted,
        usage: route.infrastructure ? route.delivered / Math.max(1e-10, route.contracted) : -1 },
      geometry: routeLine(route.from, route.to),
    })),
  }
  map.getSource<GeoJSONSource>('trade')?.setData(lines)
  for (const route of routes.filter(item => item.delivered > 0 || item.infrastructure)) {
    const label = document.createElement('button')
    label.type = 'button'
    label.className = 'trade-marker'
    label.textContent = route.mode === 'grid' ? '⚡' : route.mode === 'pipeline' ? '⇢' : '⛴'
    label.title = route.from.name + ' → ' + route.to.name + ': ' + (route.mode ? route.delivered.toPrecision(3) + ' TWh · ' + route.mode : route.delivered + ' / ' + route.contracted + ' energy units')
    if (route.infrastructure) {
      const usage = route.contracted ? Math.round(100 * route.delivered / route.contracted) + '%' : t('Under construction')
      label.textContent = route.contracted ? usage : '…'
      label.title = route.from.name + ' ↔ ' + route.to.name + ' · ' + t(route.mode!) + ' · ' + usage +
        ' · ' + route.delivered.toPrecision(3) + ' / ' + route.contracted.toPrecision(3) + ' TWh'
    }
    label.addEventListener('click', event => {
      event.stopPropagation()
      choose(route.to.id, route.to.name)
    })
    const marker = new Marker({ element: label }).setLngLat([route.from.longitude, route.from.latitude]).addTo(map)
    marker.getElement().setAttribute('aria-label', label.title)
    if (route.infrastructure) marker.setLngLat(routePosition(route.from,route.to,.5))
    tradeMarkers.push({ marker, from: route.from, to: route.to, moves: !route.infrastructure })
  }
  restartMotion()
}

function drawPassengers() {
  if (!map || !ready) return
  passengerMarkers.forEach(item => item.marker.remove())
  passengerMarkers = []
  const routes = props.showPassengers ? props.passengerRoutes : []
  const lines: FeatureCollection<LineString | MultiLineString> = {
    type: 'FeatureCollection',
    features: routes.map(route => ({
      type: 'Feature',
      properties: { id: route.to.id, name: route.to.name, mode: route.flow.mode },
      geometry: routeLine(route.from, route.to),
    })),
  }
  map.getSource<GeoJSONSource>('passengers')?.setData(lines)
  for (const route of routes.filter(item => item.flow.overnightTrips + item.flow.dayTrips > 0)) {
    const label = document.createElement('button')
    label.type = 'button'
    label.className = 'passenger-marker'
    label.textContent = route.flow.mode === 'air' ? '✈' : route.flow.mode === 'sea' ? '⚓' : '⇢'
    const description = route.from.name + ' to ' + route.to.name + ': ' +
      (route.flow.overnightTrips + route.flow.dayTrips) + ' of ' + route.flow.passengerCapacity + ' passenger seats'
    label.title = description
    label.addEventListener('click', event => {
      event.stopPropagation()
      emit('passenger', route.to.id, route.to.name)
    })
    const marker = new Marker({ element: label }).setLngLat(routePosition(route.from, route.to, 0.6)).addTo(map)
    marker.getElement().setAttribute('aria-label', description)
    passengerMarkers.push({ marker, from: route.from, to: route.to, moves: route.flow.mode !== 'road' })
  }
  restartMotion()
}

function drawCivic() {
  for (const marker of civicMapMarkers) marker.remove()
  civicMapMarkers = []
  if (!map || !ready || !props.showCivic) return
  const view = map
  const overview = props.scenario.map === 'earth' && view.getZoom() < 3.5
  const groups = new Map<string, CivicMarker[]>()
  const center = view.getCenter().lng
  for (const item of props.civicMarkers) {
    let key = item.id
    if (overview) {
      const { longitude, latitude } = item.territory
      const point = view.project([longitude + 360 * Math.round((center - longitude) / 360), latitude])
      key = Math.floor(point.x / 44) + '/' + Math.floor(point.y / 44)
    }
    const group = groups.get(key)
    if (group) group.push(item)
    else groups.set(key, [item])
  }
  for (const group of groups.values()) {
    const item = group[0]!
    const { territory } = item
    const badge = document.createElement('button')
    badge.type = 'button'
    badge.className = 'civic-marker'
    const [label, symbol, color] = item.kind === 'Petition' ? ['Petition', 'P', '#b6dadd'] :
      item.kind === 'Assembly' ? ['Peaceful assembly', 'A', '#a8d59e'] :
        item.kind === 'Strike' ? ['Strike', 'S', '#f4d18c'] :
          item.kind === 'Verified disorder' ? ['Verified disorder', 'D', '#f09c89'] : [item.kind, 'N', '#c4b8ef']
    badge.textContent = symbol
    badge.style.setProperty('--civic-color', color)
    badge.setAttribute('aria-label', label + ' in ' + territory.name + ' · ' + item.status)
    badge.title = label + ' · ' + item.status
    if (group.length > 1) {
      badge.textContent = String(group.length)
      badge.title = group.length + ' · ' + t('Zoom in to see civic events')
      badge.setAttribute('aria-label', badge.title)
    }
    badge.addEventListener('click', event => {
      event.stopPropagation()
      if (group.length > 1) {
        view.easeTo({ center: [territory.longitude, territory.latitude], zoom: 4.5, duration: reducedMotion() ? 0 : 450 })
        return
      }
      emit('civic', item.id, territory.id, territory.name)
    })
    civicMapMarkers.push(new Marker({ element: badge }).setLngLat([territory.longitude, territory.latitude]).addTo(map))
  }
}

function drawBattles() {
  for (const marker of battleMapMarkers) marker.remove()
  battleMapMarkers = []
  if (!map || !ready || !props.showBattles) return
  for (const { id, territory, status, count, battles } of props.battleMarkers) {
    const symbol = '⚔'
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'battle-marker'
    button.dataset.status = status
    button.textContent = symbol
    button.title = `${territory.name} · ${status}`
    button.setAttribute('aria-label', `Battle in ${territory.name} · ${status}`)
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('battle', id, territory.id, territory.name)
    })
    let element: HTMLElement = button
    if (count > 1) {
      const details = document.createElement('details')
      details.className = 'battle-group'
      const summary = document.createElement('summary')
      summary.className = 'battle-marker'
      summary.dataset.status = status
      summary.textContent = symbol + ' ' + count
      summary.setAttribute('aria-label', count + ' battles in ' + territory.name)
      details.append(summary)
      details.addEventListener('click', event => event.stopPropagation())
      for (const battle of battles) {
        const choice = document.createElement('button')
        choice.type = 'button'
        choice.textContent = battle.war + ' · ' + battle.status
        choice.addEventListener('click', () => emit('battle', battle.id, territory.id, territory.name))
        details.append(choice)
      }
      element = details
    }
    battleMapMarkers.push(new Marker({ element }).setLngLat([territory.longitude, territory.latitude]).addTo(map))
  }
}

function militarySiteVisible(entry: MilitaryMarker) {
  return entry.approximateSite && zoom.value >= 4 && (props.showStations ||
    (entry.service === 'Navy' ? props.showMilitaryPorts : entry.service === 'Air' && props.showMilitaryAirfields))
}

function drawFlags() {
  if (!map || !ready) return
  const active = new Set<string>()
  if (props.showFlags && props.scenario.map === 'earth' && container.value) {
    const { clientWidth: width, clientHeight: height } = container.value
    const center = map.getCenter().lng
    const candidates = props.atlasCountries.flatMap(country => [
      { territory: country, area: country.areaKm2 ?? 0 },
      ...(zoom.value >= 5 ? country.regions.map(territory => ({ territory, area: 0 })) : []),
    ]).sort((a, b) => Number(b.territory.id === props.selected) - Number(a.territory.id === props.selected) || b.area - a.area)
    const occupied: { x: number; y: number }[] = []
    for (const { territory } of candidates) {
      if (!territory.flag) continue
      const degrees = 360 * Math.round((center - territory.longitude) / 360)
      const { x, y } = map.project([territory.longitude + degrees, territory.latitude])
      if (x < 15 || x > width - 15 || y < 15 || y > height - 35) continue
      if (occupied.some(point => Math.abs(point.x - x) < 38 && Math.abs(point.y - y) < 30)) continue
      occupied.push({ x, y })
      const key = territory.id + '/' + territory.flag
      active.add(key)
      if (flagMarkers.has(key)) continue
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'territory-flag-marker'
      button.title = territory.name
      button.setAttribute('aria-label', territory.name + ' flag')
      button.append(flagIcon(territory.flag, territory.flagSprite))
      button.addEventListener('click', event => {
        event.stopPropagation()
        choose(territory.id, territory.name)
      })
      flagMarkers.set(key, new Marker({ element: button, anchor: 'top', offset: [0, 9] })
        .setLngLat([territory.longitude, territory.latitude]).addTo(map))
    }
  }
  for (const [key, marker] of flagMarkers) {
    if (active.has(key)) continue
    marker.remove()
    flagMarkers.delete(key)
  }
}

function flagIcon(id: string, sprite?: 'territorial') {
  const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg')
  const use = document.createElementNS(svg.namespaceURI, 'use')
  svg.setAttribute('viewBox', '0 0 640 480')
  svg.setAttribute('aria-hidden', 'true')
  use.setAttribute('href', flagAsset(id, sprite))
  use.setAttribute('width', '100%')
  use.setAttribute('height', '100%')
  svg.append(use)
  return svg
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
  const { clientWidth: width, clientHeight: height } = view.getContainer()
  const center = view.getCenter().lng
  const project = ({ longitude, latitude }: Position) =>
    view.project([longitude + 360 * Math.round((center - longitude) / 360), latitude])
  const selectedCountry = props.atlasCountries.find(country => country.id === props.selected ||
    country.regions.some(region => region.id === props.selected))?.id ?? props.selected
  const armies = props.showMilitary ? props.militaryMarkers.filter(item => item.service !== 'Summary' && !item.national && !item.approximateSite && item.personnel > 0) : []
  armies.sort((a, b) => Number(b.territory.id === props.selected) - Number(a.territory.id === props.selected) ||
    Number(b.countryId === selectedCountry) - Number(a.countryId === selectedCountry) || b.personnel - a.personnel)
  // At world scale a single total replaces overlapping regional badges.
  // Keep the selected country's regional buttons available at any scale.
  const overview = props.scenario.map === 'earth' && zoom.value < 3.5
  const summaries = new Map<string, MilitaryMarker>()
  if (overview && props.showMilitary) {
    for (const item of props.militaryMarkers)
      if (item.service === 'Summary') summaries.set(item.countryId, item)
  }
  const byRegion = new Map<string, MilitaryMarker[]>()
  for (const entry of armies) {
    if (overview && entry.countryId !== selectedCountry) {
      const current = summaries.get(entry.countryId)
      if (current) current.personnel += entry.personnel
      else summaries.set(entry.countryId, { ...entry })
      continue
    }
    const group = byRegion.get(entry.territory.id) ?? []
    group.push(entry)
    byRegion.set(entry.territory.id, group)
  }
  const reserved = props.showBattles ? props.battleMarkers.map(item => project(item.territory)) : []
  const occupied: { x: number; y: number }[] = []
  const offsets = [[0, -14], [0, -36], [28, 12], [-28, 12], [0, 29]] as const
  for (const entries of byRegion.values()) {
    const [entry] = entries
    if (!entry) continue
    const { id, name, longitude, latitude } = entry.territory
    const { x, y } = project(entry.territory)
    if (x < -32 || x > width + 32 || y < -25 || y > height + 40) continue
    const collision = (points: { x: number; y: number }[], dx: number, dy: number, spacing: number) =>
      points.some(point => Math.abs(point.x - (x + dx)) < 45 && Math.abs(point.y - (y + dy - 9)) < spacing)
    const alternate = entry.countryId === selectedCountry || zoom.value >= 5 || collision(reserved, 0, -14, 23)
    const offset = (alternate ? offsets : offsets.slice(0, 1)).find(([dx, dy]) =>
      !collision(reserved, dx, dy, 23) && !collision(occupied, dx, dy, 19))
    if (!offset) continue
    occupied.push({ x: x + offset[0], y: y + offset[1] - 9 })
    const key = JSON.stringify(['military-marker', entries, offset])
    if (reuse(key)) continue
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker'
    button.dataset.armyRegion = id
    button.title = `${entry.country} · ${name} · ${militaryCount.format(entry.personnel)} personnel`
    if (entries.length > 1) button.title = name + (entry.service === 'Navy' ? ' · Fleets of ' : ' · Armies of ') + entries.length + ' countries'
    button.setAttribute('aria-label', button.title)
    for (const army of entries.slice(0, 3)) if (army.flag) button.append(flagIcon(army.flag))
    if (entry.service === 'Navy') button.append('⚓ ')
    button.append(entries.length === 1 ? compactMilitaryCount.format(entry.personnel).replace(/K$/, 'k') : String(entries.length))
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('army', entry.countryId, id, name)
    })
    next.set(key, new Marker({ element: button, offset: [...offset], anchor: 'bottom' })
      .setLngLat([longitude, latitude]).addTo(view))
  }
  if (summaries.size) {
    const countries = new Map(props.atlasCountries.map(country => [country.id, country]))
    for (const item of [...summaries.values()].sort((a, b) => b.personnel - a.personnel)) {
      const anchor = countries.get(item.countryId) ?? item.territory
      const { x, y } = project(anchor)
      const cy = y - 25
      if (x < 32 || x > width - 32 || cy < 12 || cy > height - 12) continue
      if (occupied.some(point => Math.abs(point.x - x) < 112 && Math.abs(point.y - cy) < 64) ||
          reserved.some(point => Math.abs(point.x - x) < 55 && Math.abs(point.y - cy) < 32)) continue
      occupied.push({ x, y: cy })
      const key = JSON.stringify(['military-marker national-summary', item, anchor.longitude, anchor.latitude])
      if (reuse(key)) continue
      const button = document.createElement('button')
      button.type = 'button'
      button.className = 'military-marker national-summary'
      button.title = item.country + ' · ' + militaryCount.format(item.personnel) + ' personnel'
      button.setAttribute('aria-label', button.title)
      if (item.flag) button.append(flagIcon(item.flag))
      button.append(compactMilitaryCount.format(item.personnel).replace(/K$/, 'k'))
      button.addEventListener('click', event => {
        event.stopPropagation()
        emit('military', item.countryId, item.country)
      })
      next.set(key, new Marker({ element: button, offset: [0, -25] })
        .setLngLat([anchor.longitude, anchor.latitude]).addTo(view))
    }
  }
  const fleets = props.showMilitary ? props.militaryMarkers.filter(item =>
    item.national && item.service === 'Navy' && (!overview || item.countryId === selectedCountry)) : []
  fleets.sort((a, b) => Number(b.countryId === selectedCountry) - Number(a.countryId === selectedCountry) ||
    (b.aircraftCarriers ?? 0) - (a.aircraftCarriers ?? 0) || b.personnel - a.personnel)
  const fleetOffsets = [[42, 18], [-42, 18], [0, 40], [45, -36], [-45, -36], [0, 62]] as const
  for (const fleet of fleets) {
    const { x, y } = project(fleet.territory)
    if (x < 0 || x > width || y < 0 || y > height) continue
    const blocks = (point: { x: number; y: number }, dx: number, dy: number) =>
      Math.abs(point.x - x - dx) < 78 && Math.abs(point.y - y - dy + 9) < 20
    const offset = fleetOffsets.find(([dx, dy]) =>
      !occupied.some(point => blocks(point, dx, dy)) && !reserved.some(point => blocks(point, dx, dy)))
    if (!offset) continue
    occupied.push({ x: x + offset[0], y: y + offset[1] - 9 })
    const key = JSON.stringify(['military-marker naval-summary', fleet, offset, prefs.language, props.scenario.map])
    if (reuse(key)) continue
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-marker naval-summary'
    button.dataset.navalCountry = fleet.countryId
    const label = fleet.country + ' · ' + t('Navy') +
      (fleet.submarines != null ? ' · ' + t('Submarines') + ' ' + militaryCount.format(fleet.submarines) : '')
    button.title = label + ' · ' + fleet.territory.name +
      (fleet.offshoreEstimate ? ' · ' + t('Approximate coastal position') : '') +
      (fleet.aircraftCarriers != null ? ' · ' + t('Aircraft carriers') + ' ' + militaryCount.format(fleet.aircraftCarriers) : '')
    button.setAttribute('aria-label', props.scenario.map === 'earth' ? button.title : label)
    if (fleet.flag) button.append(flagIcon(fleet.flag))
    button.append('⚓')
    if (fleet.aircraftCarriers) {
      const carriers = document.createElement('span')
      carriers.className = 'carrier-badge'
      carriers.textContent = 'CV ×' + militaryCount.format(fleet.aircraftCarriers)
      button.append(carriers)
    }
    if (fleet.submarines != null && fleet.submarines > 0) {
      const submarines = document.createElement('span')
      submarines.className = 'submarine-badge'
      submarines.textContent = 'SUB'
      button.append(submarines)
    }
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('military', fleet.countryId, fleet.country)
    })
    next.set(key, new Marker({ element: button, offset: [...offset], anchor: 'bottom' })
      .setLngLat([fleet.territory.longitude, fleet.territory.latitude]).addTo(view))
  }
  const sites = new Map<string, MilitaryMarker[]>()
  for (const entry of props.militaryMarkers) {
    if (!militarySiteVisible(entry) || (entry.sharedTerminalId && props.showTerminals)) continue
    const key = entry.territory.id
    if (!sites.has(key)) sites.set(key, [])
    sites.get(key)!.push(entry)
  }
  for(const rows of sites.values()) {
    const entry=rows[0]!
    const symbols:Record<string,string>={Land:'◆',Air:'✈',Navy:'⚓',Joint:'✦'}
    const foreign = rows.find(row=>row.administrator && row.countryId!==row.administrator)
    const point = project(entry.territory)
    if(point.x < -30 || point.y < -30 || point.x>view.getContainer().clientWidth+30 || point.y>view.getContainer().clientHeight+30) continue
    const key = JSON.stringify(['military-site', rows])
    if (reuse(key)) continue
    const button = document.createElement('button')
    button.type = 'button'
    button.className = 'military-site'
    button.textContent = [...new Set(rows.map(r=>symbols[r.service]??'◆'))].join('')+(rows.length>1?' '+rows.length:'')+(foreign?' '+foreign.countryId:'')
    if (foreign?.flag) button.prepend(flagIcon(foreign.flag))
    button.title = entry.territory.name+' · '+rows.map(r=>r.siteName??r.service).join(' / ')
    button.setAttribute('aria-label', button.title)
    button.addEventListener('click', event => {
      event.stopPropagation()
      emit('military', entry.territory.id, entry.territory.name)
    })
    next.set(key, new Marker({ element: button, offset: [0, 5], anchor: 'top' })
      .setLngLat([entry.territory.longitude, entry.territory.latitude]).addTo(view))
  }
  for (const [key, marker] of militaryMapMarkers) if (!next.has(key)) marker.remove()
  militaryMapMarkers = next
}

const militaryCount = new Intl.NumberFormat('en')
const compactMilitaryCount = new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 1 })

function drawTerminals() {
  if (!map || !ready) return
  terminalMarkers.forEach(marker => marker.remove())
  foodMarkers.forEach(item => item.marker.remove())
  terminalMarkers = []
  foodMarkers = []
  const transport = props.showTerminals ? props.civilTransport : null
  if (transport) {
    const lookup = new Map(transport.terminals.map(item => [item.terminal.id, item.terminal] as const))
    for (const { terminal, activity, activeRestriction } of transport.terminals) {
      const label = document.createElement('button')
      label.type = 'button'
      label.className = 'terminal-marker' + (activeRestriction || activity?.causeId ? ' restricted' : '')
      label.textContent = terminal.mode === 'airport' ? '✈' : '⚓'
      label.title = terminal.name + (activeRestriction === 'blockade' ? ' · Naval blockade' :
        activeRestriction === 'conflict' ? ' · Conflict disruption' : '')
      label.addEventListener('click', event => {
        event.stopPropagation()
        emit('terminal', terminal.id, terminal.regionId)
      })
      label.setAttribute('aria-label', terminal.name)
      const joint = props.militaryMarkers.filter(item => item.sharedTerminalId === terminal.id && militarySiteVisible(item))
      let element: HTMLElement = label
      if (joint.length) {
        const details = document.createElement('details')
        details.className = 'terminal-marker shared-terminal'
        const summary = document.createElement('summary')
        summary.textContent = label.textContent + ' ◈'
        summary.setAttribute('aria-label', terminal.name + ' · shared civil and military use')
        label.textContent = 'Civil use'
        details.append(summary, label)
        details.addEventListener('click', event => event.stopPropagation())
        for (const site of joint) {
          const button = document.createElement('button')
          button.type = 'button'
          button.textContent = 'Military · ' + site.country
          button.addEventListener('click', () => emit('military', site.territory.id, site.territory.name))
          details.append(button)
        }
        element = details
      }
      const marker = new Marker({ element }).setLngLat([terminal.longitude, terminal.latitude]).addTo(map)
      terminalMarkers.push(marker)
    }
    for (const movement of transport.movements) {
      if (movement.traffic !== 'food' || movement.delivered <= 0) continue
      const from = lookup.get(movement.fromTerminalId)
      const to = lookup.get(movement.toTerminalId)
      if (!from || !to) continue
      const label = document.createElement('button')
      label.type = 'button'
      label.className = 'trade-marker'
      label.textContent = '⛴'
      label.title = from.name + ' to ' + to.name + ': ' + movement.delivered + ' food units'
      label.addEventListener('click', event => {
        event.stopPropagation()
        emit('terminal', to.id, to.regionId)
      })
      const marker = new Marker({ element: label }).setLngLat([from.longitude, from.latitude]).addTo(map)
      marker.getElement().setAttribute('aria-label', label.title)
      foodMarkers.push({ marker, from, to, moves: true })
    }
  }
  restartMotion()
}

function drawInfrastructure() {
  const view = map
  if (!view || !ready) return

  const visible = new Set<string>()
  if (view.getZoom() >= infrastructureZoom && props.infrastructureSites.length > 0) {
    const center = view.getCenter().lng
    const { clientWidth: width, clientHeight: height } = view.getContainer()
    const occupied = new Set<string>()
    const focused = props.focusedInfrastructure
    const sites = focused ? [focused, ...props.infrastructureSites] : props.infrastructureSites
    for (const site of sites) {
      if (visible.has(site.id)) continue
      const longitude = site.longitude + Math.round((center - site.longitude) / 360) * 360
      const position = view.project([longitude, site.latitude])
      if (position.x < 0 || position.x > width || position.y < 0 || position.y > height) continue
      const cell = Math.floor(position.x / 25) + '/' + Math.floor(position.y / 25)
      if (occupied.has(cell)) continue
      occupied.add(cell)
      visible.add(site.id)
      if (infrastructureMarkers.has(site.id)) continue

      const label = document.createElement('button')
      label.type = 'button'
      label.className = 'infrastructure-marker'
      label.title = site.name
      label.setAttribute('aria-label', site.name)
      label.append(infrastructureIcon(site.kind))
      label.addEventListener('click', event => {
        event.stopPropagation()
        emit('infrastructure', site.id)
      })
      const marker = new Marker({ element: label }).setLngLat([longitude, site.latitude]).addTo(view)
      infrastructureMarkers.set(site.id, marker)
    }
  }

  for (const [id, marker] of infrastructureMarkers) {
    if (visible.has(id)) continue
    marker.remove()
    infrastructureMarkers.delete(id)
  }
}

function reducedMotion() {
  return prefs.reduced || prefs.saver || motionPreference?.matches
}

let lastMotion = 0
function restartMotion() {
  cancelAnimationFrame(tradeFrame)
  animateTrade(performance.now(), true)
}

function animateTrade(time: number, reset = false) {
  if (!reset && time - lastMotion < 1000 / 30 - 1) {
    tradeFrame = requestAnimationFrame(animateTrade)
    return
  }
  lastMotion = time
  const moving = props.animateTraffic && !reducedMotion() && !document.hidden
  let canMove = false
  for (const group of [tradeMarkers, passengerMarkers, foodMarkers]) {
    for (const { marker, from, to, moves } of group) {
      if (!reset && !moves) continue
      const animated = moving && moves
      canMove ||= animated
      const fraction = animated ? (time % 8000) / 8000 : 0.55
      marker.setLngLat(routePosition(from, to, fraction))
    }
  }
  if (canMove) {
    tradeFrame = requestAnimationFrame(animateTrade)
  }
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
  const site = props.focusedInfrastructure
  if (!map || !ready || !site) return
  map.easeTo({ center: [site.longitude, site.latitude], zoom: Math.max(map.getZoom(), 8), duration: reducedMotion() ? 0 : 450 })
}

function focusArmyMarker(regionId: string) {
  const button = [...militaryMapMarkers.values()].find(marker => marker.getElement().dataset.armyRegion === regionId)?.getElement()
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
defineExpose({ place, focus, home, focusArmyMarker, focusJourney })

const useTiles = tiled && props.scenario.map === 'earth'
const vectorLayer = useTiles ? { 'source-layer': 'atlas' } : {}
let motionPreference: MediaQueryList | undefined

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
      renderWorldCopies: true,
      attributionControl: false,
      style: {
        version: 8,
        sources: {
          countries: useTiles ? vector('countries') : { ...source('countries', 0), data: mapPath('countries.geojson') },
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
          regions: useTiles ? vector('regions') : { type: 'geojson', data: { type: 'FeatureCollection', features: [] }, tolerance: 0 },
          rivers: useTiles ? vector('rivers') : props.scenario.map === 'earth' ? source('rivers') :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          lakes: source('lakes'),
          trade: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          passengers: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          ...(props.scenario.hasPhysicalAtlas ? Object.fromEntries(Object.keys(physicalLayers).map(id => [id, {
            type: 'raster', tiles: [location.origin + mapAsset('physical/' + id + '/{z}/{x}/{y}.png')], tileSize: 256, maxzoom: 3,
          }])) : {}),
        },
        layers: [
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
          { id: 'countries-fill', type: 'fill', source: 'countries', ...vectorLayer, paint: { 'fill-color': politicalColor } },
          { id: 'regions-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, paint: { 'fill-color': 'rgba(0,0,0,0)' } },
          { id: 'administration-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'fill-color': '#f2d189', 'fill-opacity': 0.2 } },
          { id: 'cession-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'occupation-fill', type: 'fill', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''] },
          { id: 'lakes', type: 'fill', source: 'lakes', paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          { id: 'regional-lakes', type: 'fill', source: 'regional-lakes', layout: { visibility: 'none' },
            paint: { 'fill-color': waterColors.lakes, 'fill-opacity': 0.76 } },
          ...riverLayers.map(layer=>({...layer,...vectorLayer})),
          { id: 'regions-border', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            paint: { 'line-color': '#dbe5e1', 'line-width': 0.65, 'line-opacity': 0.55 } },
          { id: 'countries-border', type: 'line', source: 'countries', ...vectorLayer,
            paint: { 'line-color': '#263841', 'line-width': ['interpolate', ['linear'], ['zoom'], 0, 0.65, 7, 1.5] } },
          { id: 'contested-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f5bd49', 'line-width': 3, 'line-dasharray': [2, 1] } },
          { id: 'administration-outline', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' }, filter: ['==', ['get', 'id'], ''],
            paint: { 'line-color': '#f2d189', 'line-width': 2, 'line-dasharray': [2, 1] } },
          { id: 'trade-links', type: 'line', source: 'trade',
            paint: { 'line-color': ['step',['get','usage'],'#e9c078',0,'#52ceb6',0.7,'#ffc156',0.9,'#fe7777'],
              'line-width': 2.5, 'line-dasharray': [2, 2] } },
          { id: 'passenger-links', type: 'line', source: 'passengers', paint: {
            'line-color': ['match', ['get', 'mode'], 'air', '#94d5ff', 'sea', '#70bcdb', '#b9a7f2'],
            'line-width': 3, 'line-opacity': 0.85,
          } },
          { id:'selection-shade', type:'fill',source:'countries', ...vectorLayer,paint:{'fill-color':'#041921','fill-opacity':0} },
          { id: 'countries-selected', type: 'line', source: 'countries', ...vectorLayer,
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          { id: 'regions-selected', type: 'line', source: 'regions', ...vectorLayer, layout: { visibility: 'none' },
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          { id: 'neutral-selected', type: 'line', source: 'neutral',
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          territoryLabels('sovereign-labels', true),
          territoryLabels('country-labels', true),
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
            visibility: 'none', 'text-field': ['concat', '• ', ['get', 'name']], 'text-font': ['Arial', 'sans-serif'],
            'text-size': ['interpolate', ['linear'], ['zoom'], 2, 10, 7, 13, 11, 16],
            'symbol-sort-key': ['get', 'rank'], 'text-padding': 3,
          }, paint: {
            'text-color': '#f5f5ee', 'text-halo-color': '#18242d', 'text-halo-width': 1.2,
            'text-opacity-transition': { duration: 0, delay: 0 },
          } },
        ],
      },
    })
    home(0)
    let previousZoom = map.getZoom()
    map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right')
    map.on('load', () => {
      ready = true
      drawJourneys()
      zoom.value = map?.getZoom() ?? 2
      emit('zoom', zoom.value)
      map?.getSource<GeoJSONSource>('country-labels')?.setData(mapPath('country-labels.geojson'))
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
      drawTrade()
      drawPassengers()
      drawTerminals()
      drawCivic()
      drawBattles()
      drawMilitary()
      drawNuclearReserves()
      drawFlags()
      drawInfrastructure()
      focusInfrastructure()
    })
    map.on('moveend', () => {
      if (props.showCivic) drawCivic()
      drawInfrastructure()
      drawFlags()
      drawMilitary()
    })
    map.on('zoom', () => {
      if (!map) return
      const currentZoom = map.getZoom()
      // Fading child tiles can still draw text at their minimum zoom after the camera leaves that tile level.
      if (Math.floor(currentZoom) < Math.floor(previousZoom)) showLabels(false)
      previousZoom = currentZoom
      if (currentZoom < infrastructureZoom && infrastructureMarkers.size > 0) drawInfrastructure()
    })
    map.on('zoomend', () => {
      const wasNear = zoom.value >= 4
      zoom.value = map?.getZoom() ?? 2
      emit('zoom', zoom.value)
      styleMap()
      drawFlags()
      if (props.trade && wasNear !== (zoom.value >= 4)) drawTrade()
      if (props.militaryMarkers.some(item => item.sharedTerminalId)) drawTerminals()
    })
    // Tile loading for unrelated layers can keep a live map from reaching idle.
    // Restore labels only after their own sources have finished the zoom change.
    map.on('render', () => {
      const view = map
      if (!view || !ready || labelsVisible || view.isMoving()) return
      const layers = [...labelLayers, 'landscape-labels', 'places']
      if (layers.every(id => view.getLayoutProperty(id, 'visibility') === 'none' || view.isSourceLoaded(id))) {
        showLabels(true)
      }
    })
    map.on('click', event => {
      if (!ready) return
      const item = map?.queryRenderedFeatures(event.point, { layers: labelsVisible ? hitLayers : hitLayersWithoutLabels })[0]
      if (item?.properties?.id) {
        const id = String(item.properties.id)
        const name = String(item.properties.name)
        if (item.layer.id === 'passenger-links') emit('passenger', id, name)
        else if (item.layer.id === 'cession-fill' && (props.level === 'country' || props.level === 'auto' && zoom.value < 4.5)) {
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
    map.on('movestart',()=>{hover.value=undefined})
    map.on('mouseout',()=>{hover.value=undefined})
    map.on('mousemove', event => {
      if (!map || !ready || map.isMoving()) return
      const hits = map.queryRenderedFeatures(event.point, { layers: props.showSeaRegions
          ? [...(labelsVisible ? hitLayers : hitLayersWithoutLabels), 'sea-regions-fill']
          : labelsVisible ? hitLayers : hitLayersWithoutLabels })
      map.getCanvas().style.cursor = hits.length ? 'pointer' : ''
      const id = hits.find(f=>landLayers.includes(f.layer.id))?.properties?.id
      const {x,y}=event.point
      hover.value= id && window.matchMedia('(hover:hover)').matches ? { id,
        x: x+268>window.innerWidth ? x-258 : x+18, y:Math.max(4,Math.min(window.innerHeight-247,y+16)) } : undefined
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
  () => prefs.contrast, () => prefs.theme, () => prefs.reduced, () => prefs.saver, () => props.theme, () => props.atlasCountries, () => props.selected, () => props.basemap, () => props.metric, () => props.level, () => props.opacity, () => props.rivers,
  () => props.physicalLayer, () => props.lakes, () => props.landscapeNames, () => props.showPlaces, () => props.politicalBorders,
  () => props.politicalNames,
  () => props.administrationRegions.join(','),
  () => JSON.stringify([props.occupations, props.cessions, props.contestedRegions]),
  () => props.regionValues,
  () => props.metric === 'none' ? props.countries.length : props.countries
    .map(item => metrics[props.metric].value(item)).join(','),
], styleMap)
watch([() => props.trade, () => props.selected, () => props.atlasCountries,
  () => props.trade && props.routes.map(route => [route.from.id, route.to.id, route.delivered, route.contracted, route.mode, route.infrastructure].join('/')).join(',')], drawTrade)
watch([() => props.showPassengers, () => props.showPassengers && props.passengerRoutes.map(route =>
  [route.from.id, route.to.id, route.flow.overnightTrips, route.flow.dayTrips, route.flow.passengerCapacity].join('/')).join(',')], drawPassengers)
watch([() => props.showTerminals, () => props.civilTransport?.terminals.map(item =>
  item.terminal.id + '/' + (item.activity?.causeId ?? '')).join(','), () => props.civilTransport?.movements
  .filter(item => item.traffic === 'food').map(item => item.delivered).join(',')], drawTerminals)
watch(() => props.infrastructureSites, drawInfrastructure)
watch([() => props.showFlags, () => props.atlasCountries, () => props.selected], drawFlags)
watch([() => props.showCivic, () => props.showCivic && props.civicMarkers, () => prefs.language], drawCivic)
watch([() => props.showBattles, () => props.showBattles && props.battleMarkers.flatMap(item => item.battles.map(battle => battle.id + '/' + battle.status)).join(',')], () => {
  drawBattles()
  drawMilitary()
})
watch([() => props.atlasCountries, () => props.showStations, () => props.showMilitary, () => props.showMilitaryPorts, () => props.showMilitaryAirfields, () => props.showTerminals, () => props.selected,
  () => prefs.language, () => props.militaryMarkers], () => {
  drawMilitary()
  if (props.militaryMarkers.some(item => item.sharedTerminalId)) drawTerminals()
})
watch([() => props.journeys, () => props.showMilitary, () => props.activeJourney], drawJourneys)
watch(() => props.focusedInfrastructure, focusInfrastructure)
watch(() => props.nuclearReserves.map(item => item.territory.id + '/' + item.available).join(','), drawNuclearReserves)
watch([() => props.animateTraffic, () => prefs.saver, () => prefs.reduced], restartMotion)
onBeforeUnmount(() => {
  for (const entry of journeyMarkers.values()) entry.marker.remove()
  cancelAnimationFrame(journeyFrame)
  for (const marker of civicMapMarkers) marker.remove()
  for (const marker of battleMapMarkers) marker.remove()
  for (const marker of militaryMapMarkers.values()) marker.remove()
  for (const marker of reserveMarkers) marker.remove()
  for (const marker of flagMarkers.values()) marker.remove()
  cancelAnimationFrame(tradeFrame)
  motionPreference?.removeEventListener('change', restartMotion)
  document.removeEventListener('visibilitychange', restartMotion)
  infrastructureMarkers.clear()
  map?.remove()
  map = undefined
})
</script>

<template>
  <div ref="container" class="map-canvas" aria-label="Interactive political map" />
  <aside v-if="hover && profile" class="country-peek" :style="{left:hover.x+'px', top:hover.y+'px'}">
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
