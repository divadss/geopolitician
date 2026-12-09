<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { Map as MapLibreMap, NavigationControl, Marker } from 'maplibre-gl'
import type { ExpressionSpecification, GeoJSONSource, GeoJSONSourceSpecification, LineLayerSpecification, SymbolLayerSpecification } from 'maplibre-gl'
import type { FeatureCollection, LineString, MultiLineString } from 'geojson'
import 'maplibre-gl/dist/maplibre-gl.css'
import type { AtlasCountry, CivicMarker, CivilTransport, Country, EnergyRoute, HistoricalTransportSite, PassengerRoute, Region, RouteEndpoint, Scenario } from './api'
import { metrics, nationalMetric, palette } from './map-metrics'
import { mapAsset } from './map-assets'
import { infrastructureIcon } from './infrastructure-icons'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'

const props = defineProps<{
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
  passengerRoutes: PassengerRoute[]
  showPassengers: boolean
  civilTransport: CivilTransport | null
  showTerminals: boolean
  civicMarkers: CivicMarker[]
  showCivic: boolean
  infrastructureSites: HistoricalTransportSite[]
  focusedInfrastructure: HistoricalTransportSite | undefined
  animateTraffic: boolean
}>()
const emit = defineEmits<{
  select: [id: string, name: string]
  passenger: [id: string, name: string]
  terminal: [id: string, regionId: string]
  infrastructure: [id: string]
  civic: [id: string, regionId: string, name: string]
}>()
const container = ref<HTMLDivElement>()
const error = ref('')
const zoom = ref(2)
let map: MapLibreMap | undefined
let ready = false
let labelsVisible = true
type Position = Pick<RouteEndpoint, 'longitude' | 'latitude'>
interface TrafficMarker { marker: Marker; from: Position; to: Position; moves: boolean }
let tradeMarkers: TrafficMarker[] = []
let passengerMarkers: TrafficMarker[] = []
let foodMarkers: TrafficMarker[] = []
let terminalMarkers: Marker[] = []
let civicMapMarkers: Marker[] = []
const infrastructureMarkers = new Map<string, Marker>()
const infrastructureZoom = 5
let tradeFrame = 0
const politicalColor: ExpressionSpecification = ['to-color', ['get', 'color'], '#41565c']
let regionsRequested = false
const missingColor = '#39434b'
const geographicLandColor = '#887d69'
const labelLayers = ['region-labels', 'country-labels', 'territory-labels']
const landLayers = ['regions-fill', 'countries-fill', 'neutral-land']
const hitLayers = ['passenger-links', ...labelLayers, ...landLayers]
const hitLayersWithoutLabels = ['passenger-links', ...landLayers]
const riverTiers = [[1, 25, 0], [26, 90, 2.8], [91, 190, 3.8], [191, 320, 4.8], [321, 500, 5.8]] as const
const riverLayers: LineLayerSpecification[] = riverTiers.map(([first, last, minzoom], index) => ({
  id: 'rivers-' + index, type: 'line', source: 'rivers', minzoom,
  filter: ['all', ['>=', ['get', 'rank'], first], ['<=', ['get', 'rank'], last]],
  layout: { 'line-cap': 'round', 'line-join': 'round' },
  paint: {
    'line-color': '#5b9ab2', 'line-opacity': 0.68,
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
  const values = new Map(items.map(item => [item.id, selectedMetric.value(item)]))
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
    if (value === null) continue
    const bin = selectedMetric.bounds.filter(bound => value >= bound - 1e-10).length
    choices.push(id, palette[bin]!)
  }
  const fallback = national ? missingColor : 'rgba(0,0,0,0)'
  const [firstId, firstColor, ...rest] = choices
  return firstId && firstColor ? ['match', ['get', 'id'], firstId, firstColor, ...rest, fallback] : ['literal', fallback]
}

function styleMap() {
  if (!map || !ready) return
  const regionVisible = props.level === 'region' || (props.level === 'auto' && zoom.value >= 4.5)
  if (regionVisible && !regionsRequested) {
    regionsRequested = true
    map.getSource<GeoJSONSource>('regions')?.setData(mapAsset('regions.geojson'))
    map.getSource<GeoJSONSource>('region-labels')?.setData(mapAsset('region-labels.geojson'))
  }
  const colorVisible = props.basemap !== 'physical' || props.metric !== 'none'
  const alpha = props.basemap === 'political' ? 1 : props.basemap === 'combined' ? props.opacity : 0.72
  const regions = nationalMetric(props.metric) ? [] : props.countries.flatMap(country => country.regions)
  map.setPaintProperty('countries-fill', 'fill-color', props.metric === 'none' ? politicalColor : colors(props.countries, true))
  map.setPaintProperty('regions-fill', 'fill-color', props.metric === 'none' ? 'rgba(0,0,0,0)' : colors(regions, false))
  map.setPaintProperty('neutral-land', 'fill-opacity', props.basemap === 'physical' ? 0 : alpha)
  map.setPaintProperty('countries-fill', 'fill-opacity', colorVisible ? alpha : 0)
  map.setPaintProperty('regions-fill', 'fill-opacity', colorVisible ? alpha : 0)
  map.setPaintProperty('countries-border', 'line-opacity', props.basemap === 'physical' ? 0.52 : 0.95)
  map.setPaintProperty('relief', 'raster-opacity', props.basemap === 'political' || props.scenario.map !== 'earth' ? 0 : 0.84)
  if (props.scenario.hasPhysicalAtlas) {
    for (const layer of Object.keys(physicalLayers)) {
      map.setLayoutProperty(layer, 'visibility', props.physicalLayer === layer ? 'visible' : 'none')
    }
  }
  map.setLayoutProperty('regions-fill', 'visibility', regionVisible ? 'visible' : 'none')
  map.setLayoutProperty('regions-border', 'visibility', regionVisible ? 'visible' : 'none')
  for (const level of ['countries', 'regions', 'neutral']) {
    map.setFilter(level + '-selected', ['==', ['get', 'id'], props.selected])
  }
  for (const layer of riverLayers) {
    map.setLayoutProperty(layer.id, 'visibility', props.rivers ? 'visible' : 'none')
  }
  map.setLayoutProperty('country-labels', 'visibility', regionVisible ? 'none' : 'visible')
  map.setLayoutProperty('region-labels', 'visibility', regionVisible ? 'visible' : 'none')
  const pixelsPerWorldPixel = 2 ** zoom.value
  map.setFilter('country-labels', ['>=', ['get', 'size'], 6.8 / pixelsPerWorldPixel])
  map.setFilter('region-labels', ['>=', ['get', 'size'], 9.2 / pixelsPerWorldPixel])
  map.setFilter('territory-labels', ['>=', ['get', 'size'], 8.5 / pixelsPerWorldPixel])
}

function showLabels(visible: boolean) {
  if (!map || !ready || labelsVisible === visible) return
  labelsVisible = visible
  for (const layer of labelLayers) map.setPaintProperty(layer, 'text-opacity', visible ? 1 : 0)
}

function choose(id: string, name: string) {
  emit('select', id, name)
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
  const routes = props.trade ? props.routes : []
  const lines: FeatureCollection<LineString | MultiLineString> = {
    type: 'FeatureCollection',
    features: routes.map(route => ({
      type: 'Feature', properties: { delivered: route.delivered, contracted: route.contracted },
      geometry: routeLine(route.from, route.to),
    })),
  }
  map.getSource<GeoJSONSource>('trade')?.setData(lines)
  for (const route of routes.filter(item => item.delivered > 0)) {
    const label = document.createElement('button')
    label.type = 'button'
    label.className = 'trade-marker'
    label.textContent = '⛴'
    label.title = route.from.name + ' → ' + route.to.name + ': ' + route.delivered + ' / ' + route.contracted + ' energy units'
    label.addEventListener('click', event => {
      event.stopPropagation()
      choose(route.to.id, route.to.name)
    })
    const marker = new Marker({ element: label }).setLngLat([route.from.longitude, route.from.latitude]).addTo(map)
    marker.getElement().setAttribute('aria-label', label.title)
    tradeMarkers.push({ marker, from: route.from, to: route.to, moves: true })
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
  for (const item of props.civicMarkers) {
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
    badge.addEventListener('click', event => {
      event.stopPropagation()
      emit('civic', item.id, territory.id, territory.name)
    })
    civicMapMarkers.push(new Marker({ element: badge }).setLngLat([territory.longitude, territory.latitude]).addTo(map))
  }
}

function drawTerminals() {
  if (!map || !ready) return
  terminalMarkers.forEach(marker => marker.remove())
  foodMarkers.forEach(item => item.marker.remove())
  terminalMarkers = []
  foodMarkers = []
  const transport = props.showTerminals ? props.civilTransport : null
  if (transport) {
    const lookup = new Map(transport.terminals.map(item => [item.terminal.id, item.terminal] as const))
    for (const { terminal, activity } of transport.terminals) {
      const label = document.createElement('button')
      label.type = 'button'
      label.className = 'terminal-marker' + (activity?.causeId ? ' restricted' : '')
      label.textContent = terminal.mode === 'airport' ? '✈' : '⚓'
      label.title = terminal.name
      label.addEventListener('click', event => {
        event.stopPropagation()
        emit('terminal', terminal.id, terminal.regionId)
      })
      const marker = new Marker({ element: label }).setLngLat([terminal.longitude, terminal.latitude]).addTo(map)
      marker.getElement().setAttribute('aria-label', terminal.name)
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
      label.title = from.name + ' to ' + to.name + ': ' + movement.delivered + ' staple-food units'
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

function restartMotion() {
  cancelAnimationFrame(tradeFrame)
  animateTrade(performance.now())
}

function animateTrade(time: number) {
  const moving = props.animateTraffic && !motionPreference?.matches
  let canMove = false
  for (const group of [tradeMarkers, passengerMarkers, foodMarkers]) {
    for (const { marker, from, to, moves } of group) {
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

function focus(id: string) {
  if (!map) return
  for (const country of props.atlasCountries) {
    if (country.id === id) {
      const area = country.areaKm2 ?? 100_000
      const zoom = Math.min(9, Math.max(2, 5.6 - Math.log2(Math.max(area, 1) / 80_000) / 2))
      map.easeTo({ center: [country.longitude, Math.max(-82, Math.min(82, country.latitude))], zoom, duration: 450 })
      return
    }
    const region = country.regions.find(item => item.id === id)
    if (region) {
      map.easeTo({ center: [region.longitude, region.latitude], zoom: Math.max(map.getZoom(), 6), duration: 450 })
      return
    }
  }
}

function home(duration = 400) {
  if (!map) return
  const bounds = map.cameraForBounds([[-179.999, -77], [179.999, 83.7]], { padding: 18 })
  if (bounds?.center && bounds.zoom !== undefined) map.easeTo({ center: bounds.center, zoom: bounds.zoom, duration })
}

function focusInfrastructure() {
  const site = props.focusedInfrastructure
  if (!map || !ready || !site) return
  map.easeTo({ center: [site.longitude, site.latitude], zoom: Math.max(map.getZoom(), 8), duration: 450 })
}

defineExpose({ focus, home })

let motionPreference: MediaQueryList | undefined

onMounted(() => {
  motionPreference = matchMedia('(prefers-reduced-motion: reduce)')
  motionPreference.addEventListener('change', restartMotion)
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
          countries: source('countries', 0),
          neutral: props.scenario.map === 'earth' ? source('neutral', 0) :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'country-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'territory-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          'region-labels': { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          regions: { type: 'geojson', data: { type: 'FeatureCollection', features: [] }, tolerance: 0 },
          rivers: props.scenario.map === 'earth' ? source('rivers') :
            { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          lakes: source('lakes'),
          trade: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          passengers: { type: 'geojson', data: { type: 'FeatureCollection', features: [] } },
          relief: { type: 'image', url: mapAsset('relief.jpg'),
            coordinates: [[-179.99, 85.051], [179.99, 85.051], [179.99, -85.051], [-179.99, -85.051]] },
          ...(props.scenario.hasPhysicalAtlas ? Object.fromEntries(Object.keys(physicalLayers).map(id => [id, {
            type: 'raster', tiles: [location.origin + mapAsset('physical/' + id + '/{z}/{x}/{y}.png')], tileSize: 256, maxzoom: 3,
          }])) : {}),
        },
        layers: [
          { id: 'ocean', type: 'background', paint: { 'background-color': '#15232e' } },
          { id: 'relief', type: 'raster', source: 'relief', paint: { 'raster-opacity': 0 } },
          ...(props.scenario.hasPhysicalAtlas ? Object.keys(physicalLayers).map(id => ({
            id, type: 'raster' as const, source: id, layout: { visibility: 'none' as const },
            paint: { 'raster-opacity': 0.88, 'raster-fade-duration': 0 },
          })) : []),
          { id: 'neutral-land', type: 'fill', source: 'neutral',
            paint: { 'fill-color': geographicLandColor, 'fill-outline-color': '#5d5547' } },
          { id: 'countries-fill', type: 'fill', source: 'countries', paint: { 'fill-color': politicalColor } },
          { id: 'regions-fill', type: 'fill', source: 'regions', layout: { visibility: 'none' }, paint: { 'fill-color': 'rgba(0,0,0,0)' } },
          { id: 'lakes', type: 'fill', source: 'lakes', paint: { 'fill-color': '#284755', 'fill-opacity': 0.76 } },
          ...riverLayers,
          { id: 'regions-border', type: 'line', source: 'regions', layout: { visibility: 'none' },
            paint: { 'line-color': '#dbe5e1', 'line-width': 0.65, 'line-opacity': 0.55 } },
          { id: 'countries-border', type: 'line', source: 'countries',
            paint: { 'line-color': '#263841', 'line-width': ['interpolate', ['linear'], ['zoom'], 0, 0.45, 7, 1.5] } },
          { id: 'trade-links', type: 'line', source: 'trade',
            paint: { 'line-color': '#e9c078', 'line-width': 2, 'line-dasharray': [2, 2] } },
          { id: 'passenger-links', type: 'line', source: 'passengers', paint: {
            'line-color': ['match', ['get', 'mode'], 'air', '#94d5ff', 'sea', '#70bcdb', '#b9a7f2'],
            'line-width': 3, 'line-opacity': 0.85,
          } },
          { id: 'countries-selected', type: 'line', source: 'countries',
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          { id: 'regions-selected', type: 'line', source: 'regions',
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          { id: 'neutral-selected', type: 'line', source: 'neutral',
            filter: ['==', ['get', 'id'], props.selected], paint: { 'line-color': '#f4c77c', 'line-width': 2 } },
          territoryLabels('country-labels', true),
          territoryLabels('region-labels', false),
          territoryLabels('territory-labels', false),
        ],
      },
    })
    home(0)
    let previousZoom = map.getZoom()
    map.addControl(new NavigationControl({ showCompass: false }), 'bottom-right')
    map.on('load', () => {
      ready = true
      zoom.value = map?.getZoom() ?? 2
      map?.getSource<GeoJSONSource>('country-labels')?.setData(mapAsset('country-labels.geojson'))
      if (props.scenario.map === 'earth') {
        map?.getSource<GeoJSONSource>('territory-labels')?.setData(mapAsset('territory-labels.geojson'))
      }
      styleMap()
      drawTrade()
      drawPassengers()
      drawTerminals()
      drawCivic()
      drawInfrastructure()
      focusInfrastructure()
    })
    map.on('moveend', drawInfrastructure)
    map.on('zoom', () => {
      if (!map) return
      const currentZoom = map.getZoom()
      // Fading child tiles can still draw text at their minimum zoom after the camera leaves that tile level.
      if (Math.floor(currentZoom) < Math.floor(previousZoom)) showLabels(false)
      previousZoom = currentZoom
      if (currentZoom < infrastructureZoom && infrastructureMarkers.size > 0) drawInfrastructure()
    })
    map.on('zoomend', () => {
      zoom.value = map?.getZoom() ?? 2
      styleMap()
    })
    map.on('idle', () => showLabels(true))
    map.on('click', event => {
      if (!ready) return
      const item = map?.queryRenderedFeatures(event.point, { layers: labelsVisible ? hitLayers : hitLayersWithoutLabels })[0]
      if (item?.properties?.id) {
        const id = String(item.properties.id)
        const name = String(item.properties.name)
        if (item.layer.id === 'passenger-links') emit('passenger', id, name)
        else choose(id, name)
      }
    })
    map.on('mousemove', event => {
      if (map && ready) map.getCanvas().style.cursor =
        map.queryRenderedFeatures(event.point, { layers: labelsVisible ? hitLayers : hitLayersWithoutLabels }).length ? 'pointer' : ''
    })
    map.on('error', event => {
      if (!ready) error.value = event.error.message
    })
  } catch {
    error.value = 'WebGL is unavailable. Use the territory list to explore the simulation.'
  }
})

watch([
  () => props.atlasCountries, () => props.selected, () => props.basemap, () => props.metric, () => props.level, () => props.opacity, () => props.rivers,
  () => props.physicalLayer,
  () => props.metric === 'none' ? props.countries.length : props.countries.flatMap(country => [country, ...country.regions])
    .map(item => metrics[props.metric].value(item)).join(','),
], styleMap)
watch([() => props.trade, () => props.routes.map(route => route.delivered).join(',')], drawTrade)
watch([() => props.showPassengers, () => props.passengerRoutes.map(route =>
  [route.from.id, route.to.id, route.flow.overnightTrips, route.flow.dayTrips, route.flow.passengerCapacity].join('/')).join(',')], drawPassengers)
watch([() => props.showTerminals, () => props.civilTransport?.terminals.map(item =>
  item.terminal.id + '/' + (item.activity?.causeId ?? '')).join(','), () => props.civilTransport?.movements
  .filter(item => item.traffic === 'food').map(item => item.delivered).join(',')], drawTerminals)
watch(() => props.infrastructureSites, drawInfrastructure)
watch([() => props.showCivic, () => props.civicMarkers.map(item => [item.id, item.kind, item.status].join('/')).join(',')], drawCivic)
watch(() => props.focusedInfrastructure, focusInfrastructure)
watch(() => props.animateTraffic, restartMotion)
onBeforeUnmount(() => {
  for (const marker of civicMapMarkers) marker.remove()
  cancelAnimationFrame(tradeFrame)
  motionPreference?.removeEventListener('change', restartMotion)
  infrastructureMarkers.clear()
  map?.remove()
})
</script>

<template>
  <div ref="container" class="map-canvas" aria-label="Interactive political map" />
  <p v-if="error" class="map-error" role="status">{{ error }}</p>
</template>
