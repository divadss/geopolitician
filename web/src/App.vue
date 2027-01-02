<script setup lang="ts">
import { alignColumns, observeClose } from './reading'
import { copy, localList } from './folio'
import {atlasContext} from './atlas-context'
import CountryField from './CountryField.vue'
import { reportText } from './observer/reports'
import { hasAmmunitionReports, type StrategicLocation } from './strategic-map'
import { percentLabel, numberFormat, dateFormat, periodLabel } from './format'
import { loadInfrastructure, nearbyPorts } from './observer/geography-data'
import {isolatedWar} from './conflict-watch'
import ClockProgress from './ClockProgress.vue'
import ArchiveTrack from './ArchiveTrack.vue'
import { readOverview, readView, type Frame, type OverviewUpdate } from './live-view'
import { computed, defineAsyncComponent, provide, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr'
import { MessagePackHubProtocol } from '@microsoft/signalr-protocol-msgpack'
import AtlasLoadNotice from './observer/AtlasLoadNotice.vue'
import AtlasDesk from './observer/AtlasDesk.vue'
import type { AtlasTarget } from './observer/AtlasShortcuts.vue'
import AtlasGlyph from './observer/AtlasGlyph.vue'
import SelectSearch from './SelectSearch.vue'
import { prefs, star, displayCountry, slowConnection, motionLimited } from './observer/preferences'
import { t } from './observer/locale'
import { denominations } from './faith'
import { useAtlas, rankingKey, presets, themes, modes, type Mode, type Lens } from './observer/atlas'
import { useRecognition, type RecognitionMap } from './states/recognition'
import { usePerspective } from './observer/perspective'
import { localPlace, localRegion, localLocation, indexCountryNames } from './observer/place-names'
import { mapSettings } from './map-settings'
import MapLayerBrowser from './MapLayerBrowser.vue'
import MapLayerSwitch from './MapLayerSwitch.vue'
import { atlasTransfers, mandateTitles, mandateView, territoryAuthority } from './map-sovereignty'
import { unitZoom } from './map-overlays'
import { civicBadge } from './map-points'
import { siteImage } from './infrastructure-icons'
import { eventImage } from './event-icons'
import { indicatorColors, metricAvailable } from './map-metrics'
import MapCanvas from './MapCanvas.vue'
import { countryPickKey } from './country-select'
import { supplyLayer } from './campaignReview'
import AccountPanel from './AccountPanel.vue'
import CreditButton from './CreditButton.vue'
import { creditEditor, panelActions, type Shortcut } from './interventions'
import { panels } from './panels'
import { preload, cancelPreload } from './preload'
import JournalPanel from './JournalLauncher.vue'
import type { DeploymentSource, FrontFrame, FrontReview, Journey, MilitaryMarker } from './api'
import type { SecurityFilters } from './SecurityPanel.vue'
import TerritoryNavigation from './TerritoryNavigation.vue'
import TerritoryContents from './TerritoryContents.vue'
import { budgetTotals } from './budget'
import TerritoryIcon from './TerritoryIcon.vue'
import TerritoryLink from './TerritoryLink.vue'
import { readAtlasLink, type AtlasLink } from './atlas-link'
import { adjacentTab, territoryTabLabels } from './territory-tabs'
import type { TerritoryTab } from './territory-tabs'
import type { TerminalOrigin } from './terminal-movements'
import { deploymentSource, infrastructureLabels, request } from './api'
import type { AtlasCountry, AtlasDirectory, AtlasRegion, Command, HistoricalInfrastructure, InfrastructureKind, Scenario, TerritoryProfile, World, WorldEvent } from './api'
import { metrics, nationalMetric, regionOnly } from './map-metrics'
import { flagAsset, mapAsset, territoryMarker, territoryPoint, unitIconPath } from './map-assets'
import { formatMoney, currencyUnits } from './money'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import { coverTheme, type FreightFilter } from './freight-summary'
import type { PhysicalLayer } from './physical-layers'

const StatePanel = defineAsyncComponent(() => import('./states/StatePanel.vue'))
const AirportDetail = defineAsyncComponent(() => import('./AirportDetail.vue'))
const JourneyList = defineAsyncComponent(() => import('./JourneyList.vue'))
const DispatchPanel = defineAsyncComponent(() => import('./DispatchPanel.vue'))
const TaxPanel = defineAsyncComponent(() => import('./TaxPanel.vue'))
const EconomicPanel = defineAsyncComponent(panels.economy)
const PowerPanel = defineAsyncComponent(panels.energy)
const MarketPanel = defineAsyncComponent(() => import('./MarketPanel.vue'))
const FoodPanel = defineAsyncComponent(panels.food)
const TourismPanel = defineAsyncComponent(panels.tourism)
const ServicesPanel = defineAsyncComponent(panels.services)
const TerminalPanel = defineAsyncComponent(panels.terminals)
const TransportPanel = defineAsyncComponent(panels.transport)
const DevelopmentPanel = defineAsyncComponent(panels.development)
const PublicSafetyPanel = defineAsyncComponent(panels.safety)
const PoliticsPanel = defineAsyncComponent(panels.politics)
const TerritoryProfilePanel = defineAsyncComponent(panels.profile)
const SecurityPanel = defineAsyncComponent(panels.diplomacy)
const FrontHistory = defineAsyncComponent(() => import('./FrontHistory.vue'))
const PerspectivePanel = defineAsyncComponent(() => import('./PerspectivePanel.vue'))
const ArmyPanel = defineAsyncComponent(() => import('./ArmyPanel.vue'))
const TerritoryOverview = defineAsyncComponent(panels.overview)

const scenarios = ref<Scenario[]>([])
const scenario = ref<Scenario>()
const RuralPanel=defineAsyncComponent(()=>import('./RuralPanel.vue'))
const world = shallowRef<World>()
const frontSource = computed<DeploymentSource | undefined>(previous => {
  const id = scenario.value?.id, view = world.value
  if (!id || !view) return
  // Layer and selection changes can refresh the very same world revision.
  if (previous?.world === id && previous.branch === view.branchId && previous.today === view.date &&
    previous.revision === view.revision) return previous
  return deploymentSource(id, view.branchId, view.date, view.revision)
})
// Live patches retain unchanged arrays. Keep those references through the
// coordinate conversion so unrelated world updates don't trigger map watchers.
function mapLayer<T, U>(read: (world: World) => T[], project: (rows: T[]) => U[]) {
  const rows = computed(() => world.value && read(world.value))
  const empty: U[] = []
  return computed(() => rows.value?.length ? project(rows.value) : empty)
}
watch(()=>isolatedWar.value?.id,w=>{
  if(w){
    preset('conflicts')
    showBattles.value=true
    showMilitary.value=true
  }
})
const militaryOnMap = mapLayer(w => isolatedWar.value ? [] : w.militaryMarkers, rows => rows.map(territoryMarker))
const battlesOnMap = mapLayer(w => w.battleMarkers, rows => {
  const focus=isolatedWar.value
  if(!focus)return rows.map(territoryMarker)
  return rows.flatMap(r=>{
    const battles=r.battles.filter(b=>focus.fronts.has(b.id))
    return battles.length?[territoryMarker({...r,count:battles.length,battles})]:[]
  })
})
const civicOnMap = mapLayer(w => w.civicMarkers, rows => rows.map(territoryMarker))
const reservesOnMap = mapLayer(w => w.nuclearReserves, rows => rows.filter(item => item.available > 0).map(territoryMarker))
// A movement update keeps the path reference unless it was rerouted.
// The detail panel reads the full record, the map only needs its visual fields.
const mapPaths = new WeakMap<Journey['path'], Journey['path']>()
const journeysOnMap = mapLayer(w => isolatedWar.value?w.journeys.filter(j=>j.battleId&&isolatedWar.value?.fronts.has(j.battleId)):w.journeys, rows => rows.map(item => {
  let path = mapPaths.get(item.path)
  if (!path) {
    path = item.path.map(territoryPoint)
    mapPaths.set(item.path, path)
  }
  return { ...item, path, destination: territoryPoint(item.destination) }
}))
const atlas = shallowRef<AtlasDirectory>()
const date = ref('')
watch([date,()=>world.value?.branchId],()=>isolatedWar.value=undefined)
const visible = ref(!document.hidden)
const viewFailed = ref(false)
const isLive = computed(() => !!world.value && !viewFailed.value && !world.value.historical && !date.value)
const savedDates = ref<string[]>([])
const selected = ref('')
const selectedName = ref('')
const basemap = ref<Basemap>('political')
const physicalLayer = ref<PhysicalLayer | ''>('')
const level = ref<MapLevel>('auto')
const metric = ref<Metric>('none')
const opacity = ref(0.58)
const rivers = ref(true)
const lakes = ref(true)
const landscapeNames = ref(true)
const showPlaces = ref(false)
const graticule = ref(false)
const toolbarPrefs=ref(false)
const mapOptions = ref(false)
const optionsButton = ref<HTMLButtonElement>()
const compactMap = ref(false)
const fullFigures = ref(false)
const politicalBorders = ref(true)
const politicalNames = ref(true)
const passengers = ref(false)
const tab = ref<TerritoryTab>('overview')
const showBattles = ref(true)
const showFrontUnits = ref(true)
const showFrontControl = ref(true)
const showStrategic = ref(false)
const showContamination = ref(false)
const strategicMap = computed(() => {
  const data = world.value?.strategic
  if (!data || !showContamination.value || showStrategic.value) return data
  return { ...data, countries: [], stores: [], reports: [], areas: data.areas.filter(a => a.contamination > 0) }
})
const showAmmunition = ref(false)
const showLogistics = ref(false)
const impactRows = computed(() => world.value?.impacts)
const reports = computed(() => showStrategic.value ? world.value?.strategic?.reports : undefined)
const impactStars = computed(() => {
  const rows = impactRows.value
  const displayed = reports.value
  if (!rows?.length || !displayed?.length) return rows
  return rows.filter(hit => hit.kind !== 'nuclear' || !displayed.some(report => report.regionId === hit.territoryId))
})
const frontReview = shallowRef<FrontReview>()
const frontFrame = shallowRef<FrontFrame>()
const frontDate = ref<string>()
const mappedFronts = computed(() => battlesOnMap.value.flatMap(marker => marker.battles
  .filter(entry => entry.line?.hasPositions && entry.line.on === world.value?.date)
  .map(entry => ({ id: entry.id, region: marker.territory.name, war: entry.war }))))
const frontLayer = ref<import('./map-overlays').FrontLayer>('current')
const showMilitary = ref(true)
const showStations = ref(false)
const showMilitaryPorts = ref(true)
const showMilitaryAirfields = ref(true)
const showSeaRegions = ref(false)
const selectedSea = ref<{ id: string; name: string; area: number }>()
const showAdministration = ref(true)
const hasControlZones = computed(() => world.value?.constitution?.order?.zones.some(zone => zone.share > 0))
// Keep panel-only renders from changing array props on the map.
const emptyLayer: never[] = []
const administrationVisible = computed(() => showAdministration.value && !frontReview.value)
const administration = computed(() => administrationVisible.value ? world.value?.administration : undefined)
const contested = computed(() => administrationVisible.value ? world.value?.contestedControl : undefined)
const administrationRegions = computed(() => administration.value?.filter(
  item => item.administrator !== item.recognizedTerritory).map(item => item.regionId) ?? emptyLayer)
const contestedRegions = computed(() => contested.value?.map(item => item.regionId) ?? emptyLayer)

const selectedBattle = ref('')
type ArmyTarget = { countryId: string; regionId: string; name: string; journeyId?: string; fleet?: boolean }
const armyTarget = ref<ArmyTarget>()
const armyJourneys = computed(() => world.value?.journeys.filter(item => item.countryId === armyTarget.value?.countryId &&
  (!armyTarget.value.fleet || item.branch === 'Navy') &&
  item.path[item.legIndex]?.id === armyTarget.value.regionId) ?? [])
function followJourney(item: Journey) {
  const point = item.path[item.legIndex]
  if (!point) return
  unitLayer.value = true
  openArmy(item.countryId, point.id, point.name, { journeyId: item.id, fleet: armyTarget.value?.fleet && item.branch === 'Navy' })
  centerJourney(item)
}
function centerJourney(item: Journey) {
  const route = journeysOnMap.value.find(j => j.id === item.id) ?? item
  void nextTick(() => map.value?.focusJourney(route, modalInspector.value ? 0 : panelClose.value?.closest('.inspector')?.clientWidth ?? 0))
}
watch(world, (current, previous) => {
  currencyUnits.value = current?.currencyUnits ?? {}
  const target = armyTarget.value
  if (!target?.journeyId || !current) return
  const journey = current.journeys.find(item => item.id === target.journeyId && item.countryId === target.countryId)
  const old = previous?.journeys.find(item => item.id === target.journeyId)
  if (journey && (old?.legIndex !== journey.legIndex || old?.legProgress !== journey.legProgress)) centerJourney(journey)
  const arrived = current.events.some(item => item.type === 'army_arrived' && item.causeId === target.journeyId)
  const point = journey?.path[journey.legIndex] ?? (arrived ? old?.destination : null)
  if (point) armyTarget.value = { ...target, regionId: point.id, name: point.name, journeyId: journey?.id }
  else target.journeyId = undefined
})
const armyCountries = computed(() => world.value?.militaryMarkers.filter(item =>
  item.service !== 'Summary' && !item.national && !item.approximateSite && item.personnel > 0 && item.territory.id === armyTarget.value?.regionId) ?? [])
let closingArmy = false
type BattleOrigin = { id: string; name: string; tab: 'military' | 'diplomacy'; filters: SecurityFilters }
const battleOrigin = ref<BattleOrigin>()
const restoredFilters = ref<SecurityFilters>()
const battleReturn = ref<{ id: string; region: string; name: string; origin?: BattleOrigin }>()
watch(tab, (value, previous) => {
  if (value !== 'battle') battleOrigin.value = undefined
  if (previous !== 'battle') restoredFilters.value = undefined
})
const historicalProfile = shallowRef<TerritoryProfile>()
const historicalProfileError = ref('')
const map = ref<InstanceType<typeof MapCanvas>>()
const countryPick = shallowRef<HTMLSelectElement>()
provide(countryPickKey, countryPick)
watch(() => world.value?.branchId, () => { countryPick.value = undefined })
const error = ref('')
const busy = ref(false)
const canControl = ref(false)
const balance = ref<number | null>(null)
const accountPanel = ref<InstanceType<typeof AccountPanel>>()
const loadInterventions = () => import('./InterventionPanel.vue')
const InterventionPanel = shallowRef<Awaited<ReturnType<typeof loadInterventions>>['default']>()
const interventions = ref<{ open(shortcut?: Shortcut): void }>()
async function intervene(shortcut?: Shortcut) {
  const target = selected.value
  const viewDate = date.value
  try {
    InterventionPanel.value ??= (await loadInterventions()).default
    await nextTick()
    if (target === selected.value && viewDate === date.value) interventions.value?.open(shortcut)
  } catch (reason) { report(reason) }
}
function interventionApplied() {
  void accountPanel.value?.refreshSession()
  void refresh(true)
}
const loadedAt = ref(0)
const cause = shallowRef<WorldEvent>()
const causeCard = ref<HTMLElement>()
const terminals = ref(false)
const showFreight = ref(false)
const freightFilter = ref<FreightFilter>('all')
const selectedTerminal = ref('')
const infrastructure = shallowRef<HistoricalInfrastructure>()
const showInfrastructure = ref(false)
const showCivic = ref(false)
const focusedCivicIssue = ref('')
const focusEurope = ref(false)
const loadingInfrastructure = ref(false)
const infrastructureFailed = ref(false)
const infrastructureRetry = ref(0)
const selectedInfrastructureId = ref('')
const siteReturn = ref<{ site: string; label: string; territory: string; name: string; tab: TerritoryTab; terminal: string }>()
const switches = {
  rivers, lakes, graticule, landscapeNames, showPlaces, politicalBorders, politicalNames,
  showPassengers: passengers, showTerminals: terminals, showMilitary, showBattles, showFrontUnits, showFrontControl, showStrategic, showContamination, showAmmunition, showInfrastructure,
  showStations, showMilitaryPorts, showMilitaryAirfields, showCivic, showSeaRegions, showAdministration, showLogistics, showFreight,
}
const resetMapSettings=mapSettings(scenario,switches)
const visibleCivic = ref(0)
function resetMap() {
  lockScale(false)
  resetMapSettings()
  resetFreightLayers()
  affiliation.value = ''
  frontLayer.value = 'current'
  mapChoice.value = 'atlas'
  physicalLayer.value = ''
  basemap.value = 'political'
  level.value = 'auto'
  metric.value = 'none'
  powerCarrier.value = null
  opacity.value = .58
}
const layersOpen = ref(false)
function toggleLayers() {
  layersOpen.value = !!layers.value?.open
  if (layersOpen.value) {
    historyOpen.value = false
    mapOptions.value = false
  }
}
function openLayers() {
  if (!layers.value) return
  layers.value.open = true
  toggleLayers()
  void nextTick(() => layers.value?.querySelector<HTMLInputElement>('.layer-search input')?.focus())
}
const infrastructureKinds = Object.keys(infrastructureLabels) as InfrastructureKind[]
const detailsOpen = ref(false)
const compactViewport = matchMedia('(max-width: 790px), (max-width: 1100px) and (max-height: 480px), (max-width: 980px) and (hover: none) and (pointer: coarse)')
const compactInspector = ref(compactViewport.matches)
const narrowHeader = matchMedia('(max-width: 380px)')
const compactClock = ref(narrowHeader.matches)
function updateClockLayout() { compactClock.value = narrowHeader.matches }
const minimized = computed(() => compactInspector.value && sheet.value === 0 && !!selected.value && !armyTarget.value && !selectedInfrastructureId.value)
const panelOpen = computed(() => !!armyTarget.value || detailsOpen.value && !minimized.value)
const modalInspector = computed(() => compactInspector.value && panelOpen.value)
const countryPicker = ref<HTMLSelectElement>()
const panelClose = ref<HTMLButtonElement>()
const inspectorBody = ref<HTMLDivElement>()
const loadedTerritory = ref('')
// While units are moving, let selection styling and the incoming markers
// share a map pass. The picker, header and network request stay immediate.
const mapSelection = ref('')
const loadedIndicator = ref('')
let previousFocus: HTMLElement | undefined
const historyOpen = ref(false)
const watchedOnly = ref(false)
const followedIds = computed(() => [...new Set([...prefs.stars, ...mapRows.value.flatMap(r =>
  r.members && (prefs.stars.includes(r.id) || r.members.some(id => prefs.stars.includes(id))) ? r.members : [])])])
function openEvents(watched:boolean) {
  closeLayers()
  watchedOnly.value = watched
  historyOpen.value = true
}
const controls = ref<HTMLElement>()
const dispatchButton = ref<HTMLButtonElement>()
const layers = ref<HTMLDetailsElement>()
const lowerControls = ref<HTMLElement>()
const timelineBar = ref<HTMLElement>()
let controlsObserver: ResizeObserver | undefined

function closeDispatches() {
  historyOpen.value = false
  dispatchButton.value?.focus({ preventScroll: true })
}

function toggleDispatches() {
  if (layers.value) layers.value.open = false
  historyOpen.value = !historyOpen.value
}

function closeLayers() {
  if (!layers.value?.open) return
  layers.value.open = false
  layers.value.querySelector('summary')?.focus({ preventScroll: true })
}

let refreshPending = false
let refreshQueued = false
let fallback: ReturnType<typeof setInterval> | undefined
let stopped = false

const hub = new HubConnectionBuilder().withUrl('/live?fields=2').withHubProtocol(new MessagePackHubProtocol()).withAutomaticReconnect().build()
const numbers = numberFormat({ maximumFractionDigits: 1 })
const portUnits = numberFormat({ maximumFractionDigits: 3 })
const dates = dateFormat({ dateStyle: 'long', timeZone: 'UTC' })
const shortDates = dateFormat({ day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
const speeds = [[-4, '¼ year / day'], [1, '1 day / min'], [6, '1 day / 10 s'], [60, '1 day / s'], [420, '7 days / s'],
  [1800, '30 days / s'], [5400, '90 days / s']] as const

const country = computed(() => world.value?.countries.find(item =>
  item.id === selected.value || item.regions.some(region => region.id === selected.value)))
const region = computed(() => country.value?.regions.find(item => item.id === selected.value && item.id !== country.value?.id))
const stateWindow = shallowRef<{ polity?: string; initial: string; country: string }>()
const {
  view: recognitionMap, theme: recognitionTheme, name: recognitionName, changes: recognitionChanges,
  ended: recognitionEnded, failed: recognitionFailed, retry: retryRecognition,
} = useRecognition(world, () => visible.value && isLive.value ? scenario.value?.id : undefined)
const playerCountries = computed(() => new Set(world.value?.constitution?.states.filter(c =>
  c.flag.startsWith('civic-1-')).map(c => c.id)))
const selectedAuthority = computed(() => world.value && country.value
  ? territoryAuthority(world.value, playerCountries.value, country.value, region.value?.id) : undefined)
const playerRegion = computed(() => !!selectedAuthority.value?.protectedArea)
function openFromNotification() {
  try { sessionStorage.setItem('open-cabinet-notice','1') } catch { /* Storage is optional. */ }
  openState()
}
function cabinetMessage(event: MessageEvent) {
  if (event.data?.type === 'cabinet-open' && !stateWindow.value) openFromNotification()
}
const fromNotice = new URL(location.href).searchParams.get('cabinet') === '1'
watch([world, balance], ([current, signedIn]) => {
  if (!fromNotice || !current || signedIn == null || !new URL(location.href).searchParams.has('cabinet')) return
  const url = new URL(location.href)
  url.searchParams.delete('cabinet')
  history.replaceState(history.state, '', url.href)
  openFromNotification()
})
const officeRef=ref<{resume:()=>boolean}>()
const outstanding=ref(0)
const signed= computed(()=>balance.value!=null)
watch([signed,()=>world.value?.branchId,()=>world.value?.date,visible,()=>!!date.value],async([auth,branch,,seen,archive],old,cleanup)=>{
  if(!auth||archive||branch!==old[1]){
    outstanding.value=0
    if(!auth||archive||old[1]!==undefined)stateWindow.value=undefined
  }
  if(!auth||!branch||!seen||archive||scenario.value?.id!=='world-2000'||stateWindow.value)return
  const ctl=new AbortController()
  cleanup(()=>ctl.abort())
  try{
    const mine=await request<import('./states/model').Mine>('/world-2000/states/mine',{signal:ctl.signal,cache:'no-store'})
    if(mine.branchId!==branch||ctl.signal.aborted)return
    const n=mine.cabinet?(await import('./states/desk')).agenda(mine.cabinet).count:0
    if(!ctl.signal.aborted&&!stateWindow.value)outstanding.value=n
  }catch{ /* The office itself remains available for a retry. */ }
})
function openState(polity?: string) {
  if(!polity&&officeRef.value?.resume())return
  stateWindow.value = { polity, initial: region.value?.id ?? '', country: selectedAuthority.value?.sovereign ?? '' }
}
function goToState(id: string) {
  const entry = atlasIndex.value.get(id)
  if (entry) {
    tab.value = 'overview'
    select(id, entry.region ? localRegion(entry.region) : displayCountry(entry.country), true)
  }
}
const recognitionList = ref<HTMLDetailsElement>()
const recognitionFocus = ref('')
const highlightedReview = computed(() => recognitionChanges.value.find(p => p.country === recognitionFocus.value))
watch([() => recognitionMap.value?.stateId, selected], () => { recognitionFocus.value = '' })
function recognitionHome() {
  recognitionFocus.value = ''
  if (recognitionMap.value) map.value?.focus(recognitionMap.value.stateId)
}
function locateRecognition(id: string) {
  recognitionFocus.value = id
  const list = recognitionList.value
  if (compactInspector.value && list) {
    list.open = false
    list.querySelector('summary')?.focus({ preventScroll: true })
  }
  map.value?.focus(id)
}
function showRecognition(view: RecognitionMap) {
  closeDetails()
  closeLayers()
  recognitionMap.value = view
}
watch([() => scenario.value?.id, () => world.value?.branchId, date], ([scenarioId, branch, at], [prior, previousBranch, before]) => {
  // The account can open before the first atlas frame. Only a change of
  // context invalidates the selection made while that frame is loading.
  if (scenarioId === prior && at === before && !previousBranch && branch) return
  stateWindow.value = undefined
  recognitionMap.value = undefined
})
watch(balance, n => { if (n == null && !stateWindow.value?.polity) stateWindow.value = undefined })
const interventionContext = computed(() => {
  const account = selectedAuthority.value?.treasury
  if (!account || !country.value || scenario.value?.id !== 'world-2000' || !world.value) return undefined
  const owner = country.value.id === account ? country.value : world.value.countries.find(c => c.id === account)
  if (!owner) return undefined
  return {
    country: owner.id, name: displayCountry(owner), region: region.value, world: scenario.value.id,
    date: date.value, balance: balance.value, admin: canControl.value, paused: world.value.paused, protected: playerRegion.value,
  }
})
const inlineContext = computed(() => balance.value != null && !date.value && !playerRegion.value ? interventionContext.value : undefined)
provide(creditEditor, {
  available: computed(() => !!inlineContext.value),
  canSetPolicyRate: computed(() => !!country.value?.canSetPolicyRate),
  open: intervene,
})
// Keep the directory and its region index stable across revisions. Only the
// fields used to build the directory participate, including live breakaway states.
type AtlasProjection = { directory?: AtlasDirectory; key: string; countries: AtlasCountry[] }
const atlasProjection = computed<AtlasProjection>(previous => {
  const directory = atlas.value
  const states = world.value?.constitution?.states ?? []
  const governments = world.value?.constitution?.order?.governments ?? []
  const cessions = world.value?.administration?.filter(item => item.sovereign && item.sovereign !== item.recognizedTerritory) ?? []
  const additions = states.map(state => ({ state, live: world.value?.countries.find(c => c.id === state.id) }))
  const key = JSON.stringify([
    governments.map(g => [g.id, g.name, g.flag, g.status]),
    additions.map(({ state: s, live }) => [s.id, s.name, s.flag, s.regions,
      live && [live.areaKm2, live.presentPopulation, live.gdpPerCapita]]),
    cessions.map(c => [c.regionId, c.sovereign]),
  ])
  if (previous && previous.directory === directory && previous.key === key) return previous
  const identities = new Map(governments.map(g => [g.id, g]))
  const opening = directory?.countries ?? []
  const originals = identities.size || states.length ? opening.map(country => {
    const identity = identities.get(country.id)
    return identity ? { ...country, name: identity.name, flag: identity.flag } : country
  }) : opening
  if (!cessions.length && !states.length) return { directory, key, countries: originals }
  const ownership = atlasTransfers(opening, states, cessions)
  for (const { state, live } of additions) {
    const capital = ownership.anchor(state)
    if (!capital || !live) continue
    const identity = identities.get(state.id) ?? state
    originals.push({ id: state.id, name: identity.name, flag: identity.flag, longitude: capital.longitude,
      latitude: capital.latitude, regions: [], areaKm2: live.areaKm2, population: live.presentPopulation,
      gdpPerCapita: live.gdpPerCapita })
  }
  const countries = originals.filter(owner => identities.get(owner.id)?.status !== 'Dissolved').map(owner => ({
    ...owner, regions: ownership.regions(owner),
  }))
  return { directory, key, countries }
})
const atlasCountries = computed(() => atlasProjection.value.countries)
const mapConstitution = computed(() => {
  const constitution = world.value?.constitution
  const day = frontDate.value
  if (!constitution || !day) return constitution
  const known = (entry: { since: string }) => entry.since <= day
  const order = constitution.order
  return {
    ...constitution,
    states: constitution.states.filter(known),
    federations: constitution.federations.filter(known),
    order: order && { ...order, governments: order.governments.filter(known), zones: order.zones.filter(known) },
  }
})
const sovereignty = computed(() => {
  const day = frontDate.value
  const transfers = new Map<string, string>()
  for (const state of mapConstitution.value?.states ?? [])
    for (const region of state.regions) transfers.set(region, state.id)
  if (day) for (const period of world.value?.formerSovereignty ?? [])
    if (period.since <= day && day < period.untilExclusive) transfers.set(period.regionId, period.sovereign)
  for (const item of world.value?.administration ?? [])
    if (item.sovereign && item.sovereign !== item.recognizedTerritory && (!day || item.effectiveOn <= day))
      transfers.set(item.regionId, item.sovereign)
  for (const union of mapConstitution.value?.federations ?? []) {
    const members = new Set(union.members)
    for (const country of atlas.value?.countries ?? []) for (const region of country.regions)
      if (members.has(transfers.get(region.id) ?? country.id)) transfers.set(region.id, union.id)
  }
  return Array.from(transfers, ([regionId, sovereign]) => ({ regionId, sovereign }))
})
const atlasIndex = computed(() => {
  const entries = new Map<string, { country: AtlasCountry; region?: AtlasRegion }>()
  for (const country of atlasCountries.value) {
    entries.set(country.id, { country })
    for (const region of country.regions) entries.set(region.id, { country, region })
  }
  return entries
})
provide(atlasContext,{points:atlasIndex,world})
watch(atlasIndex, index => indexCountryNames(atlasCountries.value, index))
const atlasEntry = computed(() => atlasIndex.value.get(selected.value))
const administrationTitles = computed(() => new Map(world.value?.countries.flatMap(c =>
  c.mandate ? [[c.id, mandateTitles[c.mandate.kind]] as const] : [])))
const localMandate = computed(() => country.value?.mandate && world.value
  ? mandateView(world.value, country.value, region.value?.id) : undefined)
function authorityName(code: string) {
  const entry = atlasIndex.value.get(code)
  return entry ? displayCountry(entry.country) : t(code)
}
const flagLabel = computed(() => {
  if (localMandate.value) return t(localMandate.value.title)
  const entry = atlasEntry.value
  const name = entry?.region?.flag ? localRegion(entry.region) : entry ? displayCountry(entry.country) : selectedName.value
  return prefs.language === 'cs' ? t('Flag') + ' · ' + name : name + ' flag'
})
const selectedFlag = computed(() => localMandate.value ? country.value?.flag :
  atlasEntry.value?.region?.flag || atlasEntry.value?.country.flag || country.value?.flag)
const otherTerritory = computed(() => atlas.value?.territories.find(item => item.id === selected.value))
const territory = computed(() => atlasEntry.value?.region ? region.value : region.value ?? country.value)
const journal = ref<InstanceType<typeof JournalPanel>>()
const desk = ref<InstanceType<typeof AtlasDesk>>()
const immersive = ref(false)
const maximized = ref(false)
const sizeControls = ref(false)
const sheet = ref(2)
const lens = ref<Lens>('growth')
const { observer, subject, field, perspectiveMode, pending: briefing, failed: briefingFailed, retry: briefingRetry,
  report: perspective, comparison, chart } = usePerspective(world, computed(() => scenario.value?.id), date)
const perspectivePanel = ref<InstanceType<typeof PerspectivePanel>>()
function locateSubject(id: string) {
  void nextTick(() => {
    if (id && observer.value && subject.value === id) map.value?.focus(id, 0, 0, perspectivePanel.value?.inset())
  })
}
const focusLayer = computed(() => !!observer.value || !!recognitionTheme.value)
const freightActive = computed(() => showFreight.value && !!scenario.value?.hasCivilTransport && !focusLayer.value && !frontReview.value)
// Put the user's normal map back exactly as it was after inspecting
// freight. The checkboxes and the requested marker data use the same flags.
const freightMarkers: (typeof showMilitary)[] = []
function markerLayer(regular: typeof showMilitary) {
  const local = ref(false)
  freightMarkers.push(local)
  return computed({
    get: () => freightActive.value ? local.value : regular.value,
    set: (enabled: boolean) => {
      if (freightActive.value) local.value = enabled
      else regular.value = enabled
    },
  })
}
const battleLayer = markerLayer(showBattles)
const unitLayer = markerLayer(showMilitary)
const baseLayer = markerLayer(showStations)
const navalLayer = markerLayer(showMilitaryPorts)
const airfieldLayer = markerLayer(showMilitaryAirfields)
function resetFreightLayers() {
  freightFilter.value = 'all'
  for (const marker of freightMarkers) marker.value = false
}
watch(() => scenario.value?.id, resetFreightLayers)
const stationKinds = [baseLayer, navalLayer, airfieldLayer]
const stationCount = computed(() => stationKinds.filter(kind=>kind.value).length)
function toggleStations(checked:boolean) {
  for (const flag of stationKinds) flag.value = checked
}
watch([selected, loadedTerritory, unitLayer], ([id, loaded, military], _, cleanup) => {
  if (!id || id === loaded || !military || !journeysOnMap.value.length) {
    mapSelection.value = id
    return
  }
  const fallback = window.setTimeout(() => { mapSelection.value = id }, 100)
  cleanup(() => clearTimeout(fallback))
})
const freight = computed(() => freightActive.value
  ? loadedTerritory.value === selected.value ? world.value?.freight ?? null : null
  : undefined)
const freightColors = computed(() => coverTheme(freight.value, freightFilter.value))
function toggleFreight(enabled: boolean) {
  showFreight.value = enabled
  if (enabled) {
    powerCarrier.value = null
    if (basemap.value === 'physical') chooseBasemap('combined')
    if (compactInspector.value && selected.value) sheet.value = 0
    closeLayers()
    mapOptions.value = false
  }
}
const observers = computed(() => {
  const states = new Set(world.value?.countries.filter(c => c.isState).map(c => c.id))
  return atlasCountries.value.filter(c => states.has(c.id))
})
let perspectiveOrigin: { id: string; name: string; branch: string } | undefined
function openPerspective(id: string, partner = '') {
  if (!id) return
  perspectiveOrigin = tab.value === 'diplomacy' && detailsOpen.value && selected.value && world.value
    ? { id: selected.value, name: selectedName.value, branch: world.value.branchId } : undefined
  cancelPreview()
  historyOpen.value = mapOptions.value = immersive.value = false
  closeLayers()
  select('', '')
  perspectiveMode.value = 'estimate'
  subject.value = partner
  observer.value = id
}
function closePerspective(restore = true) {
  const origin = perspectiveOrigin
  perspectiveOrigin = undefined
  observer.value = subject.value = ''
  perspectiveMode.value = 'estimate'
  if (restore && origin && origin.branch === world.value?.branchId && atlasIndex.value.has(origin.id)) {
    openDiplomacy(origin.id, origin.name)
    void nextTick(() => panelClose.value?.focus({ preventScroll: true }))
    return
  }
  void nextTick(() => countryPicker.value?.focus({ preventScroll: true }))
}
function inspectOnMap(id: string, name: string, click?: { x: number }) {
  if (!observer.value) return select(id, name, false, click)
  subject.value = atlasIndex.value.get(id)?.country.id ?? ''
}
const { communityChoices, affiliation, worldCounts, rows, detailRows, comparisons, mapRows, published, rankings, theme, locked, lockScale, period: atlasPeriod, failed, retry, summary } =
  useAtlas(world, computed(() => scenario.value?.id), date, computed(() => country.value?.id), lens,
    computed(() => metric.value === 'thematic'), t, displayCountry, computed(() => prefs.contrast), localRegion)
provide(rankingKey, rankings)
provide(supplyLayer, shallowRef(null))
const indicatorLabel = computed(() => metric.value === 'thematic' ? theme.value.label : t(metrics[metric.value].label))
const legend = computed(()=>metric.value==='thematic' ? theme.value.legend : metrics[metric.value].legend)
const relative = computed(() => metric.value === 'thematic' && !['relations', 'borders', 'blocs','faith','language','nationality'].includes(lens.value))
const coverage = computed(() => {
  const key = metric.value
  if (key === 'none') return 0
  if (key === 'thematic') return theme.value.values.size
  if (regionMetric.value) return loadedIndicator.value === regionMetric.value ? Object.values(world.value?.regionValues ?? {}).filter(Number.isFinite).length : 0
  return world.value?.countries.filter(c=>Number.isFinite(metrics[key].value(c))).length ?? 0
})
const mapPalette = computed(() => metric.value === 'thematic' && theme.value.colors
  ? theme.value.colors : indicatorColors(metric.value, prefs.contrast))
function setLens(key:Lens) {
  showFreight.value = false
  powerCarrier.value = null
  lens.value=key
  level.value=['borders','faith','language','nationality'].includes(key) ? 'auto' : 'country'
  if (basemap.value === 'physical') chooseBasemap('combined')
  metric.value='thematic'
}
function chooseIndicator(key:Metric) {
  if (!metricAvailable(key, scenario.value)) return
  showFreight.value = false
  if (key !== 'none' && basemap.value === 'physical') chooseBasemap('combined')
  if (regionOnly(key)) level.value = 'region'
  metric.value = key
}
function locateRecovery(key: 'learningGap' | 'returnRisk' | 'hazardRisk' | 'hazardImpact') {
  chooseOverlays('none')
  chooseIndicator(key)
  locateTerritory()
}
function modeAvailable(mode:Mode) {
  if (mode === 'atlas') return scenario.value?.map === 'earth'
  if (themes[mode] && scenario.value?.id !== 'world-2000') return false
  if (mode === 'trade') return scenario.value?.hasCivilTransport || scenario.value?.hasHistoricalInfrastructure
  if (mode === 'conflicts') return scenario.value?.hasSecurity
  return metricAvailable(presets[mode] ?? 'none', scenario.value)
}
const defaults=['atlas','economy','people','relations','conflicts'] as const
const order=localList<typeof defaults[number]>('mode-order')
const fastModes=computed(()=>[...new Set([...order.value.filter(k=>defaults.includes(k)),...defaults])])
function promote(mode:typeof defaults[number]){order.value=[mode,...fastModes.value.filter(m=>m!==mode)]}
const mapChoice=ref<Mode>('atlas')
const activeMap=computed(()=>metric.value==='thematic'?lens.value==='relations'?'relations':lens.value==='perCapita'?'economy':undefined:
  metric.value==='density'?'people':metric.value==='gdp'?'economy':metric.value!=='none'||basemap.value!=='political'?undefined:showMilitary.value&&mapChoice.value==='conflicts'?'conflicts':'atlas')
const severe=computed(()=>worldCounts.value?.severe)
const savedPlaces=computed(()=>prefs.stars.map(id=>atlasIndex.value.get(id)?.country).filter(c=>!!c))
const inks:Partial<Record<Mode,string[]>>={atlas:['#8bc796','#edc47a','#d88270'],economy:['#baded5','#359f96','#195965'],people:['#ebdb97','#dd9259','#c34b35'],relations:['#c2514e','#d6d4bd','#528ecd'],conflicts:['#b79e75','#b53e28','#5485ac']}
function sample(mode:Mode){
  const [a,b,c]=inks[mode]!
  return {'--a':a,'--b':b,'--c':c}
}
const context=ref<{id:string;x:number;y:number}>()
const menu=ref<HTMLElement>()
function contextAt(id:string,x:number,y:number){
  if(observer.value||!atlasIndex.value.has(id))return
  context.value={id,x:Math.max(3,Math.min(innerWidth-235,x)),y:Math.max(4,Math.min(innerHeight-295,y))}
  void nextTick(()=>menu.value?.querySelector('button')?.focus())
}
function contextOpen(id:string,section:TerritoryTab){
  context.value=undefined
  inspect(id)
  if(availableTabs.value.includes(section))tab.value=section
}
const mapName=ref('')
function captureMap(){
  return {scenario:scenario.value?.id,base:basemap.value,metric:metric.value,lens:lens.value,level:level.value,
    mode:mapChoice.value, affiliation:affiliation.value,
    freight:showFreight.value ? { cargo:freightFilter.value, markers:freightMarkers.map(marker=>marker.value) } : undefined,
    physical:physicalLayer.value,opacity:opacity.value,front:frontLayer.value,
    flags:Object.fromEntries(Object.entries(switches).map(([k,v])=>[k,v.value]))}
}
type MapView=ReturnType<typeof captureMap>
type SavedView = {name:string;view:MapView}
const views=localList<SavedView>('views')
const layerViews = computed(() => views.value.filter(item => item?.view?.scenario === scenario.value?.id && item?.view?.flags))
const replacesView = computed(() => layerViews.value.some(item => item.name === mapName.value.trim()))
const viewEdit = shallowRef<{ previous:SavedView[]; name:string; removed:boolean }>()
watch(() => scenario.value?.id, () => {
  mapName.value = ''
  viewEdit.value = undefined
})
const prior=shallowRef<MapView>()
watch(captureMap,(next,last)=>{
  prior.value=next.scenario===last.scenario?last:undefined
})
function recall(view:MapView){
  if(view.scenario!==scenario.value?.id)return
  chooseOverlays('none')
  chooseBasemap(view.base)
  lens.value=view.lens
  // Older saved views only include the base layers.
  affiliation.value=view.affiliation ?? ''
  mapChoice.value=view.mode ?? 'atlas'
  metric.value=view.metric
  level.value=view.level
  physicalLayer.value=view.physical
  opacity.value=view.opacity
  frontLayer.value=view.front
  for (const [key,flag] of Object.entries(switches)) {
    if (typeof view.flags[key] === 'boolean') flag.value = view.flags[key]
  }
  if (showFreight.value) {
    freightFilter.value = view.freight?.cargo ?? 'all'
    freightMarkers.forEach((marker,i) => { marker.value = !!view.freight?.markers?.[i] })
  }
  closeLayers()
}
function saveView(){
  const name=mapName.value.trim()
  if(!name)return
  viewEdit.value={ previous:views.value, name, removed:false }
  views.value=[{name,view:captureMap()},...views.value.filter(v=>v.name!==name||v.view.scenario!==scenario.value?.id)].slice(0,40)
  mapName.value=''
}
function removeView(item: SavedView) {
  viewEdit.value = { previous:views.value, name:item.name, removed:true }
  views.value = views.value.filter(view => view !== item)
}
function undoViewEdit() {
  if (!viewEdit.value) return
  views.value = viewEdit.value.previous
  viewEdit.value = undefined
}
const hidePins=ref(false)
function releasePins(e:Event){if(!(e instanceof KeyboardEvent)||e.code==='KeyH')hidePins.value=false}
function cleanView(){
  preset('atlas')
  graticule.value=false
  showPlaces.value=false
  closeLayers()
  toggleFocus()
}
function preset(mode:Mode) {
  if (!mode || !modeAvailable(mode)) return
  mapChoice.value=mode
  chooseOverlays(mode==='trade' ? 'trade' : mode==='conflicts' ? 'military' : 'none')
  showAdministration.value=true
  showCivic.value=false
  showSeaRegions.value=false
  level.value='country'
  politicalNames.value=true
  chooseBasemap('political')
  metric.value=presets[mode] ?? 'none'
  const key = mode === 'economy' && scenario.value?.id === 'world-2000' ? 'perCapita' : themes[mode]
  if (key) setLens(key)
  if (mode === 'atlas') {
    level.value = 'auto'
    showAdministration.value = false
    showPlaces.value = true
    rivers.value = true
    lakes.value = true
    graticule.value = true
  }
  if(mode==='borders') showBattles.value=true
}
function locateCity(x: number, y: number) {
  if (observer.value) closePerspective(false)
  recognitionMap.value = undefined
  closeDetails()
  showPlaces.value = true
  map.value?.place(x, y)
}
function inspect(id:string,politics=false) {
  const item = atlasIndex.value.get(id)
  if (!item) return
  select(id,item.region?.name ?? item.country.name)
  if (politics) tab.value='politics'
  void nextTick(() => map.value?.focus(id, compactInspector.value ? 0 : inspectorBody.value?.clientWidth,
    compactInspector.value && sheet.value === 1 ? panelClose.value?.closest('.inspector')?.clientHeight : 0))
}
function toggleFocus(){
  if (!immersive.value) closeLayers()
  immersive.value=!immersive.value
}
let swipe: Touch | undefined
function startSwipe(e:TouchEvent){ swipe=e.touches[0] }
function endSwipe(e:TouchEvent){
  const to = e.changedTouches[0]
  if (!swipe || !to || !compactInspector.value) return
  const dx = to.clientX-swipe.clientX, dy=to.clientY-swipe.clientY
  swipe=undefined
  if (Math.abs(dy)>innerHeight*.21 && Math.abs(dx)<Math.abs(dy)) sheet.value=dy<0?2:0
  else if (Math.abs(dy)>Math.min(50,innerHeight*.055) && Math.abs(dx)<Math.abs(dy)) sheet.value=Math.min(2,Math.max(0,sheet.value-Math.sign(dy)))
  else if(Math.abs(dx)>65) {
    const next = adjacentTab(tab.value, territoryTabs.value, -Math.sign(dx))
    if (next) tab.value=next
  }
}
watch(selected, id => {
  if (sheet.value === 0 && !freightActive.value) sheet.value = 2
  if (!id) return
  immersive.value = false
  // Fetch the overview module alongside the selected view. Mount its contents
  // once the detail arrives, without first rendering the national summary.
  if (tab.value === 'overview' && !otherTerritory.value) void panels.overview().catch(() => { /* Retry on mount. */ })
})
const terminalDetail = computed(() => selectedInfrastructureId.value
  ? selectedInfrastructure.value?.kind === 'airport' || selectedInfrastructure.value?.kind === 'port'
  : tab.value === 'terminals')
// Flags mirror Layers in LiveViews. Request details only for the open panel or visible overlays.
const viewLayers = computed(() => observer.value ? 0 :
  (tab.value === 'food' ? 1 : 0) |
  (passengers.value || tab.value === 'tourism' ? 2 : 0) |
  (tab.value === 'services' ? 4 : 0) |
  (terminals.value || terminalDetail.value ? 8 : 0) |
  (unitLayer.value || stationCount.value || tab.value === 'military' || selectedSea.value ? 16 : 0) |
  (freightActive.value ? 32 : 0))
const terminalScope = computed(() => terminals.value || !(viewLayers.value & 8)
  ? '' : selectedInfrastructureId.value ? 'site:' + selectedInfrastructureId.value : 'local')
const mapZoom = ref(0)
const overview = computed(() => scenario.value?.map === 'earth' && mapZoom.value < 3.5 &&
  !armyTarget.value && !showSeaRegions.value && !selectedSea.value && !!(viewLayers.value & 16))
const regional = computed(() => level.value === 'region' || (level.value === 'auto' && mapZoom.value >= 4.5))
const regionMetric = computed(() => !observer.value && regional.value && metric.value !== 'none' && !nationalMetric(metric.value) ? metric.value : '')
const infrastructureSites = computed(() => showInfrastructure.value && scenario.value?.hasHistoricalInfrastructure
  ? infrastructure.value?.sites ?? [] : [])
const infrastructureGroups = computed(() => infrastructureKinds.map(kind => ({
  kind,
  sites: infrastructureSites.value.filter(site => site.kind === kind).sort((a, b) => a.name.localeCompare(b.name, 'en')),
})))
const selectedInfrastructure = computed(() =>
  infrastructureSites.value.find(site => site.id === selectedInfrastructureId.value))
const selectedPort = computed(() => selectedInfrastructure.value?.kind === 'port'
  ? world.value?.civilTransport?.terminals.find(t => t.terminal.id === selectedInfrastructureId.value) : undefined)
const nearbyTerminals = computed(() => {
  const site = selectedInfrastructure.value
  if (site?.kind !== 'port' || !world.value?.civilTransport) return []
  return nearbyPorts(site, world.value.civilTransport.terminals, atlasCountries.value, atlasIndex.value)
})
const foodMarketRegions = computed(() => (region.value ? [region.value] : country.value?.regions ?? [])
  .filter(item => item.inFoodMarket))
const availableTabs = computed<TerritoryTab[]>(() => [
  'overview', 'economy', 'energy', 'tax',
  ...(scenario.value?.hasHistoricalProfile ? ['profile'] as const : []),
  ...(country.value?.institutions ? ['politics'] as const : []),
  ...(scenario.value?.hasSecurity ? ['diplomacy', 'military'] as const : []),
  ...(foodMarketRegions.value.length || region.value?.accounts?.food ? ['food'] as const : []),
  ...(scenario.value?.hasTourism ? ['tourism'] as const : []),
  ...(scenario.value?.hasPublicServices ? ['services'] as const : []),
  ...(country.value?.progress || scenario.value?.id === 'world-2000' ? ['development'] as const : []),
  ...(scenario.value?.hasCivilTransport || country.value?.regions.some(r => r.transport) ? ['transport'] as const : []),
  ...(scenario.value?.hasCivilTransport ? ['terminals'] as const : []),
  ...(country.value?.safety ? ['safety'] as const : []),
])
const territoryTabs = computed<TerritoryTab[]>(previous => {
  const tabs = availableTabs.value
  return previous && previous.length === tabs.length && tabs.every((t, i) => previous[i] === t) ? previous : tabs
})
watch([metric, lens, basemap, level, observer, frontReview], () => { recognitionMap.value = undefined })
const historyOnly = computed(() => playerRegion.value || balance.value == null || !!date.value || world.value?.paused)
const interventionLabel = computed(() => t(historyOnly.value ? 'Intervention history' : 'Change for credits'))
const regionalControl = computed(() => {
  if (!selectedAuthority.value) return undefined
  const { occupation, administration, sovereign } = selectedAuthority.value
  if (occupation) return { type: 'Military occupation' as const, authority: dispatchLocation(occupation.controller) }
  if (!administration) return undefined
  if (administration.administrator !== sovereign) return { type: 'Civil administration' as const,
    authority: dispatchLocation(administration.administrator) }
  if (administration.sovereign && sovereign !== administration.recognizedTerritory) return { type: 'Territorial transfer' as const,
    authority: dispatchLocation(sovereign) + ' · ' + t('since') + ' ' + displayDate(administration.effectiveOn) }
  return undefined
})
const cargoVisible = computed(() => terminals.value && world.value?.civilTransport?.maritime?.shipments
  .some(m => m.traffic === 'industry' && m.slots > 0))
const foodVisible = computed(() => terminals.value && world.value?.civilTransport?.movements
  .some(m => m.traffic === 'food' && m.delivered > 0))
const powerCarrier = ref<number | null>(null)
watch(powerCarrier, carrier => { if (carrier !== null) showFreight.value = false })
watch([selected, tab, date, selectedInfrastructureId, armyTarget], () => { powerCarrier.value = null })
const powerRoutes = computed(() => {
  const carrier = powerCarrier.value
  if (carrier === null || tab.value !== 'energy') return emptyLayer
  const target = country.value
  const p = target?.energy.physical
  if (!target || !p) return emptyLayer
  const endpoints = new Map(atlasCountries.value.map(c => [c.id, c]))
  if (carrier === -2) return (p.lines ?? []).flatMap(line => {
    const from = endpoints.get(line.a), to = endpoints.get(line.b)
    if (!from || !to) return emptyLayer
    return [{from,to,delivered:line.used,contracted:line.capacity,infrastructure:true,pendingCapacity:line.pendingCapacity,
      mode:line.carrier===4 ? 'grid' : line.carrier===1 ? 'gas pipeline' : 'oil pipeline'}]
  })
  const sales = target.energy.sales ?? []
  return [...p.purchases.map(flow => ({ buyer:target.id,flow })), ...sales].flatMap(({buyer, flow}) => {
    if (carrier >= 0 && flow.carrier !== carrier) return []
    const path = [flow.supplier,...(flow.via ?? (flow.transit ? [flow.transit] : [])),buyer]
    return path.slice(1).flatMap((id,i) => {
      const from = endpoints.get(path[i]!), to = endpoints.get(id)
      return from && to ? [{from,to,delivered:flow.volume,contracted:flow.capacity,mode:flow.mode}] : []
    })
  })
})
// Regional contracts have no physical route and belong only in the balance panel.
const territoryRoutes = computed(() => world.value?.energyRoutes.filter(route =>
  country.value?.regions.some(item => (!region.value || item.id === region.value.id) &&
    (item.id === route.from.id || item.id === route.to.id))) ?? [])

const percent = percentLabel
function displayDate(value: string, format = dates) { return format.format(new Date(value + 'T00:00:00Z')) }
function dispatchLocation(id: string) {
  const entry = atlasIndex.value.get(id)
  return entry?.region ? localRegion(entry.region) : (entry ? displayCountry(entry.country) : id)
}
function path(id: string) { return '/' + encodeURIComponent(id) }
function report(reason: unknown) {
  error.value = reason instanceof TypeError
    ? copy('Connection lost. Check the current state before trying again.','Připojení se přerušilo. Před dalším pokusem zkontrolujte aktuální stav.')
    : reason instanceof Error ? reason.message : String(reason)
}

// Retry only reads. A timed-out command may already have taken effect.
const scenarioFailed = ref(false)
const directoryFailed = ref(false)
const historyFailed = ref(false)
const retrying = ref(false)
const loadIssue = computed(() => scenarioFailed.value ? 'scenarios' : viewFailed.value ? 'world' :
  directoryFailed.value ? 'directory' : historyFailed.value ? 'history' : '')
const pendingLink = shallowRef<AtlasLink>()
const missingLink = ref(false)
const requestedDateLoaded = computed(() => world.value && (date.value
  ? world.value.historical && world.value.date === date.value
  : !world.value.historical))
function openAtlasLink() {
  if (!location.hash.startsWith('#atlas?') || !scenarios.value.length || stateWindow.value ||
      document.querySelector('dialog:modal') || new URL(location.href).searchParams.has('cabinet')) return false
  const link = readAtlasLink(location.hash)
  // Consume the navigation once so a later reload cannot restore a stale selection.
  history.replaceState(history.state,'',location.pathname + location.search)
  if (!link || !scenarios.value.some(s => s.id === link.world)) {
    missingLink.value = true
    return false
  }
  missingLink.value = false
  if (scenario.value?.id !== link.world) switchScenario(link.world)
  else if (selected.value) select('', '')
  date.value = link.date
  pendingLink.value = link
  return true
}
// Wait for both the requested snapshot and its territory index. A manual
// selection, date or scenario change while loading takes precedence.
watch(() => pendingLink.value && [world.value, atlas.value, scenario.value?.id, date.value, selected.value], () => {
  const link = pendingLink.value
  if (!link) return
  if (link.world !== scenario.value?.id || link.date !== date.value || selected.value) {
    pendingLink.value = undefined
    return
  }
  if (!requestedDateLoaded.value || !atlas.value) return
  pendingLink.value = undefined
  const entry = atlasIndex.value.get(link.place)
  if (!entry) {
    missingLink.value = true
    return
  }
  select(link.place, entry.region?.name ?? entry.country.name)
  tab.value = link.section
})

async function openWorlds() {
  try {
    const available = await request<Scenario[]>('')
    if (stopped) return
    const first = available[0]
    if (!first) { scenarioFailed.value = true; return }
    scenarioFailed.value = false
    scenarios.value = available
    if (!openAtlasLink()) switchScenario(first.id)
    void connectLive()
  } catch {
    scenarioFailed.value = true
  }
}

let historyRequest = 0
async function loadDates(id:string) {
  const requestId = ++historyRequest
  try {
    const timeline = await request<string[]>(path(id) + '/history')
    if (stopped || scenario.value?.id !== id || requestId !== historyRequest) return
    savedDates.value = timeline
    historyFailed.value = false
  } catch {
    if (!stopped && scenario.value?.id === id && requestId === historyRequest) historyFailed.value = true
  }
}

async function retryLoading() {
  if (stopped || retrying.value || !loadIssue.value) return
  retrying.value = true
  try {
    const current = scenario.value
    if (!current) await openWorlds()
    else if (viewFailed.value) await refresh(true)
    else if (directoryFailed.value) await loadAtlas(current.map)
    else if (historyFailed.value) await loadDates(current.id)
  } finally {
    retrying.value = false
  }
}
function online() {
  if (!document.hidden) void retryLoading()
}

let activeRequest: AbortController | undefined
let frame: Frame | undefined
// Revalidate even cached panels against the server. Keep only a few lightweight
// projections of this revision, so revisiting a country often needs just a 304.
const recent = new Map<string, Frame>()
let trailing: ReturnType<typeof setTimeout> | undefined
let lastProbe = 0
let subscribed = false
const sharedOverview = computed(() => typeof DecompressionStream !== 'undefined' && visible.value && !prefs.saver &&
  !date.value && !selected.value && !regionMetric.value && viewLayers.value === 16 && overview.value)
let subscription = 0
let joining = false
let retryAt = 0
let retryDelay = 2500

function retryLater() {
  retryAt = performance.now() + retryDelay
  retryDelay = Math.min(30000, retryDelay * 2)
}

async function connectLive() {
  try {
    await hub.start()
    if (stopped) await hub.stop()
    else await subscribe()
  } catch {
    retryLater()
  }
}

// SignalR retries a dropped connection, but not a failed initial start or
// an exhausted retry sequence. Keep polling while the live feed recovers.
function checkLive() {
  if (stopped || !scenario.value || document.hidden || date.value) return
  if (performance.now() >= retryAt) {
    if (hub.state === HubConnectionState.Disconnected) void connectLive()
    else if (hub.state === HubConnectionState.Connected && !subscribed && !joining) void subscribe()
  }
  void probe()
}

async function subscribe() {
  const attempt = ++subscription
  subscribed = false
  joining = false
  if (stopped || hub.state !== HubConnectionState.Connected) return
  joining = true
  const id = scenario.value?.id ?? null
  try {
    await hub.invoke(sharedOverview.value ? 'WatchOverview' : 'Watch', id)
    if (stopped || attempt !== subscription || id !== scenario.value?.id) return
    subscribed = true
    retryDelay = 2500
    retryAt = 0
    // Close the gap between the initial request and joining the live group.
    lastProbe = -Infinity
    if (frame?.token) void probe()
  } catch {
    if (attempt === subscription) retryLater()
  } finally {
    if (attempt === subscription) joining = false
  }
}

function schedule() {
  if (stopped || date.value || document.hidden || trailing) return
  const delay = Math.max(0, (prefs.saver ? 1800 : 650) - (performance.now()-loadedAt.value))
  trailing = setTimeout(()=>{ trailing=undefined; if (!date.value) void refresh() },delay)
}

async function probe() {
  const id = scenario.value?.id
  if (document.hidden || stopped || !id || date.value || refreshPending) return
  if (!frame?.token || viewFailed.value) return refresh()
  if (subscribed && hub.state === HubConnectionState.Connected && performance.now()-lastProbe<30000) return
  lastProbe = performance.now()
  try {
    const clock = await request<Pick<World,'branchId'|'revision'|'paused'|'speed'>>(path(id)+'/clock')
    const w=world.value
    if (id===scenario.value?.id && !date.value && (!w || w.branchId!==clock.branchId || w.revision!==clock.revision ||
      w.paused!==clock.paused || w.speed!==clock.speed)) schedule()
  } catch { schedule() }
}
function resume() {
  if (document.hidden) cancelPreview()
  visible.value = !document.hidden
  if (!document.hidden && loadIssue.value) void retryLoading()
  else if (!document.hidden && !date.value) void refresh(true)
}

const detailPanel = computed(() => tab.value === 'economy' || tab.value === 'tax' ? tab.value :
  tab.value === 'politics' || tab.value === 'development' || tab.value==='food' ? 'politics' : 'basic')

function viewUrl(id: string, territoryId: string) {
  const at = date.value, layers = viewLayers.value, transportScope = terminalScope.value
  const indicator = regionMetric.value, compact = overview.value
  const parameters = new URLSearchParams()
  if (at) parameters.set('date', at)
  if (territoryId) {
    parameters.set('territory', territoryId)
    parameters.set('panel', detailPanel.value)
  }
  parameters.set('layers',String(layers))
  if (territoryId && (layers & 1)) parameters.set('localFood', 'true')
  if (transportScope) {
    parameters.set('localTransport', 'true')
    if (transportScope.startsWith('site:')) parameters.set('site', transportScope.slice(5))
  }
  if (indicator) parameters.set('metric',indicator)
  if (compact) parameters.set('overview','true')
  return path(id) + '?' + parameters
}

// Only one speculative country view may exist. It never replaces a recent
// user selection, starts a subscription or changes the displayed territory.
let previewTimer: number | undefined
let warming: { url: string; controller: AbortController; result: Promise<Frame | undefined> } | undefined
function cancelPreview() {
  clearTimeout(previewTimer)
  warming?.controller.abort()
  warming = undefined
}
function previewCountry(countryId?: string) {
  cancelPreview()
  if (observer.value) return
  const id = scenario.value?.id
  if (!id || !countryId || selected.value === countryId || prefs.saver || slowConnection() || document.hidden) return
  const url = viewUrl(id, countryId)
  previewTimer = window.setTimeout(() => {
    if (stopped || document.hidden || prefs.saver || slowConnection() || refreshPending || !frame?.token ||
        id !== scenario.value?.id || url !== viewUrl(id, countryId) || !overview.value || viewLayers.value !== 16 ||
        regionMetric.value || tab.value !== 'overview' || selected.value === countryId) return
    void panels.overview().catch(() => { /* Retry when selected. */ })
    if (recent.has(url)) return
    const controller = new AbortController()
    const timeout = window.setTimeout(() => controller.abort(), 2500)
    const result = readView(url, frame, controller.signal).catch(() => undefined).finally(() => clearTimeout(timeout))
    warming = { url, controller, result }
    previewTimer = window.setTimeout(cancelPreview, 5000)
  }, 350)
}
watch(() => prefs.saver, enabled => { if (enabled) cancelPreview() })

async function refresh(force = false, update?: OverviewUpdate) {
  const id = scenario.value?.id
  const at = date.value
  const territoryId = selected.value
  const layers = viewLayers.value
  const transportScope = terminalScope.value
  const indicator = regionMetric.value
  const compact = overview.value
  if (!id || stopped || (document.hidden && !force)) return
  if (refreshPending) {
    refreshQueued = true
    if (force) activeRequest?.abort()
    return
  }
  refreshPending = true
  const controller = activeRequest = new AbortController()
  try {
    const url = viewUrl(id, territoryId)
    const preview = warming?.url === url ? warming : undefined
    if (preview) {
      warming = undefined
      controller.signal.addEventListener('abort', () => preview.controller.abort(), { once: true })
    }
    cancelPreview()
    const pushed = update && frame?.url === url && sharedOverview.value
      ? await readOverview(frame, update).catch(() => undefined) : undefined
    // A speculative response is never published directly. Validate its token
    // even if the user clicked while it was still downloading.
    const base = preview ? await preview.result : recent.get(url)
    if (controller.signal.aborted) return
    const result = pushed ?? await readView(url, viewFailed.value ? undefined : base ?? frame, controller.signal)
    const next = result.world
    if (stopped || controller.signal.aborted || id !== scenario.value?.id || at !== date.value ||
        url !== viewUrl(id, territoryId) || territoryId !== selected.value || transportScope !== terminalScope.value || layers !== viewLayers.value || indicator !== regionMetric.value || compact !== overview.value) return
    viewFailed.value = false
    if (result === frame) return
    if (frame?.world.revision !== next.revision || frame.world.branchId !== next.branchId ||
        frame.world.date !== next.date || frame.world.historical !== next.historical) recent.clear()
    if (result.token && !(layers & 47) && !indicator && (compact || !layers)) {
      recent.delete(url)
      recent.set(url, result)
      if (recent.size > 5) recent.delete(recent.keys().next().value!)
    }
    frame = result
    const refreshHistory = !world.value || world.value.date.slice(0,4)!==next.date.slice(0,4) || world.value.branchId!==next.branchId
    loadedAt.value = performance.now()
    world.value = next
    loadedTerritory.value = territoryId
    loadedIndicator.value = indicator
    if (refreshHistory) await loadDates(id)
  } catch {
    if (!controller.signal.aborted && !stopped && id === scenario.value?.id && at === date.value &&
        territoryId === selected.value) viewFailed.value = true
  } finally {
    activeRequest = undefined
    refreshPending = false
    if (refreshQueued) {
      refreshQueued = false
      void refresh(true)
    }
  }
}

function switchScenario(id: string) {
  if (scenario.value) cancelPendingSearch()
  if (observer.value) closePerspective(false)
  if(metric.value==='thematic') metric.value='none'
  const previousMap = scenario.value?.map
  viewFailed.value = historyFailed.value = false
  error.value = ''
  historyRequest++
  infrastructure.value = undefined
  loadingInfrastructure.value = infrastructureFailed.value = false
  scenario.value = scenarios.value.find(item => item.id === id)
  if (scenario.value && (scenario.value.map !== previousMap || directoryFailed.value)) {
    directoryFailed.value = false
    mapZoom.value = 0
    atlas.value = undefined
    void loadAtlas(scenario.value.map)
  }
  historyOpen.value = watchedOnly.value = false
  recent.clear()
  frame = undefined
  world.value = undefined
  savedDates.value = []
  date.value = ''
  physicalLayer.value = ''
  if (scenario.value?.map === 'fiction') basemap.value = 'political'
  if (!metricAvailable(metric.value, scenario.value)) metric.value = 'none'
  loadedTerritory.value = ''
  select('', '')
}

function chooseBasemap(mode: Basemap) {
  if (mode !== 'political' && freightColors.value) freightFilter.value = 'all'
  basemap.value = mode
  if (mode === 'political') {
    physicalLayer.value = ''
  }
}

function choosePhysicalLayer(layer: PhysicalLayer | '') {
  if (layer && freightColors.value) freightFilter.value = 'all'
  physicalLayer.value = layer
  if (layer && basemap.value === 'political') {
    basemap.value = 'physical'
  }
}


function selectPassengerDestination(id: string, name: string) {
  select(id, name)
  tab.value = 'tourism'
}

function showCivicHistory() {
  closeLayers()
  sheet.value = 2
  focusedCivicIssue.value = 'history'
  tab.value = 'safety'
}
function selectCivicIssue(id: string, regionId: string, name: string) {
  select(regionId, name)
  focusedCivicIssue.value = id
  tab.value = 'safety'
}

function chooseCivic(event: Event) {
  const input = event.target as HTMLSelectElement
  const issue = world.value?.civicMarkers.find(item => item.id === input.value)
  input.value = ''
  if (issue) selectCivicIssue(issue.id, issue.territory.id, issue.territory.name)
}

function selectTerminal(id: string, regionId: string, fromSite = false) {
  const target = atlasIndex.value.get(regionId)?.region ?? world.value?.countries.flatMap(item => item.regions).find(item => item.id === regionId)
  if (!target) return
  const site = fromSite && selectedInfrastructure.value
  const previous = site ? { site: site.id, label: site.name, territory: selected.value,
    name: selectedName.value, tab: tab.value, terminal: selectedTerminal.value } : undefined
  select(target.id, target.name)
  siteReturn.value = previous
  selectedTerminal.value = id
  tab.value = 'terminals'
}

const terminalReturn = shallowRef<{ place:string; origin:TerminalOrigin; site:typeof siteReturn.value }>()
const resumeConnection = shallowRef<TerminalOrigin>()
function forgetConnection() {
  terminalReturn.value = undefined
  resumeConnection.value = undefined
}
watch([tab, date, () => scenario.value?.id, () => world.value?.branchId], forgetConnection)
function followConnection(id:string, region:string, origin:TerminalOrigin) {
  const previous = { place:selected.value, origin, site:siteReturn.value }
  selectTerminal(id,region)
  if (selectedTerminal.value === id) terminalReturn.value = previous
}
function previousDetail() {
  const previous = terminalReturn.value
  if (previous && atlasIndex.value.has(previous.place)) {
    inspect(previous.place)
    selectedTerminal.value = previous.origin.terminal
    resumeConnection.value = previous.origin
    siteReturn.value = previous.site
  } else if (priorPlace.value) inspect(priorPlace.value.id)
}
function returnToSite() {
  const previous = siteReturn.value
  if (!previous) return
  select(previous.territory, previous.name)
  tab.value = previous.tab
  selectedTerminal.value = previous.terminal
  selectInfrastructure(previous.site)
}

function toggleInfrastructure() {
  showInfrastructure.value = !showInfrastructure.value
  if (!showInfrastructure.value) {
    selectedInfrastructureId.value = ''
    return
  }
}

watch([showInfrastructure, () => scenario.value?.id, infrastructureRetry], async ([show, id]) => {
  if (!show || !id || !scenario.value?.hasHistoricalInfrastructure || infrastructure.value || loadingInfrastructure.value) return
  loadingInfrastructure.value = true
  infrastructureFailed.value = false
  try {
    const data = await loadInfrastructure(id)
    if (scenario.value?.id === id) infrastructure.value = data
  } catch {
    // A cancelled load during reload must not overwrite the saved layer selection.
    if (scenario.value?.id === id && !infrastructure.value) infrastructureFailed.value = true
  } finally {
    if (scenario.value?.id === id) loadingInfrastructure.value = false
  }
}, { immediate: true })

function chooseOverlays(preset: 'trade' | 'military' | 'all' | 'none') {
  powerCarrier.value = null
  showCivic.value = preset === 'all'
  showSeaRegions.value = preset === 'all'
  showAdministration.value = preset === 'all'
  const civil = preset === 'trade' || preset === 'all'
  passengers.value = preset === 'all'
  terminals.value = civil
  showFreight.value = false
  showMilitary.value = preset === 'military' || preset === 'all'
  showBattles.value = showMilitary.value
  showStrategic.value = preset === 'all'
  showContamination.value = false
  showAmmunition.value = showMilitary.value
  showLogistics.value = showMilitary.value
  showStations.value = showMilitary.value
  showMilitaryPorts.value = showMilitary.value
  showMilitaryAirfields.value = showMilitary.value
  showInfrastructure.value = civil
  if (!showInfrastructure.value) selectedInfrastructureId.value = ''
}

function selectInfrastructure(id: string) {
  selectedInfrastructureId.value = id
  if (!selectedInfrastructure.value) return
  armyTarget.value = undefined
  cause.value = undefined
  detailsOpen.value = !!id
}

function select(id: string, name: string, focus = false, click?: { x: number }) {
  if (id) missingLink.value = false
  selectedSea.value = undefined
  armyTarget.value = undefined
  battleReturn.value = undefined
  battleOrigin.value = undefined
  restoredFilters.value = undefined
  focusedCivicIssue.value = ''
  focusEurope.value = false
  const mapFirst = compactInspector.value && freightActive.value && !!id && !armyTarget.value
  sheet.value = mapFirst ? 0 : compactInspector.value && id && !detailsOpen.value ? 1 : 2
  selected.value = id
  siteReturn.value = undefined
  forgetConnection()
  selectedTerminal.value = ''
  selectedInfrastructureId.value = ''
  selectedName.value = name
  cause.value = undefined
  if (!id || tab.value === 'battle') tab.value = 'overview'
  detailsOpen.value = !!id
  if (mapFirst) focusFreightCountry(id)
  else if (focus === true) map.value?.focus(id)
  else if (id && scenario.value?.map === 'earth') {
    void nextTick(() => {
      if (selected.value !== id || !panelOpen.value || maximized.value) return
      if (modalInspector.value && sheet.value === 1) {
        const panel = panelClose.value?.closest('.inspector')
        map.value?.focus(id, 0, panel?.clientHeight ?? 0)
      } else if (!compactInspector.value) map.value?.frame(id, inspectorBody.value?.clientWidth ?? 0, click)
    })
  }
}

function selectSeaRegion(id: string, name: string, area: number) {
  selectedSea.value = { id, name, area }
  const fleet = world.value?.militaryMarkers.find(item => item.national && item.service === 'Navy' && item.territory.id === id)
  if (fleet) openFleet(fleet)
}

const dateMarks=localList<{branch:string;on:string}>('dates')
const stars=computed(()=>new Set(dateMarks.value.filter(d=>d.branch===world.value?.branchId&&savedDates.value.includes(d.on)).map(d=>d.on)))
function markDate(){
  const branch=world.value?.branchId,on=date.value
  if(!branch||!on)return
  dateMarks.value=stars.value.has(on)?dateMarks.value.filter(d=>d.on!==on||d.branch!==branch):[{branch,on},...dateMarks.value].slice(0,100)
}
const recentPlaces=ref<string[]>([])
const lastTab=ref<TerritoryTab>('overview')
function reopen(){
  inspect(lastDetail.value)
  if(lastTab.value!=='battle')tab.value=lastTab.value
}
const lastDetail=ref('')
const finderRecent = computed(() => [lastDetail.value, ...recentPlaces.value].filter(Boolean))
watch(selected,id=>{if(id)lastDetail.value=id})
const scrollPositions=new Map<string,number>()
observeClose(world,selected)
watch([selected,tab,loadedTerritory,()=>world.value?.settledMonth],()=>{
  if(inspectorBody.value) alignColumns(inspectorBody.value)
},{flush:'post'})
const folded=new Map<string,boolean>()
const thin=ref(false)
function keyOf(d:HTMLDetailsElement){
  const title=d.dataset.sectionKey ?? d.querySelector(':scope > summary')?.textContent?.trim().slice(0,100)
  // A disclosure belongs to the selected territory just like its scroll position.
  return selected.value && title && !d.closest('dialog,form,.folio-nav')
    ? selected.value+'/'+tab.value+'/'+title : undefined
}
function rememberSection(e:Event){
  const d=e.target
  if(!(d instanceof HTMLDetailsElement)||!inspectorBody.value?.contains(d))return
  const key=keyOf(d)
  if(key){
    folded.set(key,d.open)
    if(folded.size>180)folded.delete(folded.keys().next().value!)
  }
  if(d.open)void nextTick(()=>{if(inspectorBody.value)alignColumns(inspectorBody.value)})
}
watch([tab,loadedTerritory],()=>{
  thin.value=false
  for(const d of inspectorBody.value?.querySelectorAll('details')??[]){
    const key=keyOf(d)
    if(key && folded.has(key))d.open=folded.get(key)!
  }
},{flush:'post'})
const priorPlace = computed(() => {
  const id = recentPlaces.value[0]
  if (!id || id === selected.value) return undefined
  const place = atlasIndex.value.get(id)
  return place ? { id, name: place.region ? localRegion(place.region) : displayCountry(place.country) } : undefined
})
watch(scenario,()=>{lastDetail.value='';folded.clear();recentPlaces.value=[];scrollPositions.clear()})
watch(selected,(id,old)=>{
  if(id && old && old!==id && atlasIndex.value.has(old)){
    recentPlaces.value=[old,...recentPlaces.value.filter(v=>v!==id&&v!==old)].slice(0,10)
    if(inspectorBody.value)scrollPositions.set(old+'/'+tab.value,inspectorBody.value.scrollTop)
  }
})
watch(loadedTerritory,id=>{
  if(id!==selected.value)return
  const top=scrollPositions.get(id+'/'+tab.value)
  if(top)void nextTick(()=>inspectorBody.value?.scrollTo(0,top))
},{flush:'post'})
function chooseAtlasCountry(id: string) {
  // Moving into the inspector should not leave map presets covering its tabs.
  if (layers.value) layers.value.open = false
  mapOptions.value = false
  id = world.value?.constitution?.federations.find(f => f.id === id)?.chair ?? id
  if (observer.value) {
    subject.value = id
    locateSubject(id)
    return
  }
  const item = atlasIndex.value.get(id)?.country ?? atlas.value?.territories.find(entry => entry.id === id)
  if (item) select(item.id, item.name)
  else select('', '')
}

function openBattle(id: string, regionId?: string, name?: string) {
  if (regionId) {
    const regionName = name ?? atlasIndex.value.get(regionId)?.region?.name
      ?? world.value?.countries.flatMap(country => country.regions).find(item => item.id === regionId)?.name
    select(regionId, regionName ?? regionId)
  }
  selectedBattle.value = id
  tab.value = 'battle'
}

function chooseFront(event: Event) {
  const picker = event.target as HTMLSelectElement
  locateFront(picker.value)
  picker.value = ''
}

function locateStrategic(target: StrategicLocation) {
  exitFrontReview()
  if (target.kind === 'loss' || target.kind === 'depot') showAmmunition.value = true
  else if (target.kind === 'warehouse') showLogistics.value = true
  else showStrategic.value = true
  closeLayers()
  mapOptions.value = false
  if (detailsOpen.value) closeDetails()
  void nextTick(() => map.value?.focusStrategic(target))
}

function locateFront(id: string) {
  if (!mappedFronts.value.some(front => front.id === id)) return
  exitFrontReview()
  battleLayer.value = true
  showFrontUnits.value = true
  closeLayers()
  mapOptions.value = false
  if (detailsOpen.value) closeDetails()
  void nextTick(() => map.value?.focusFront(id))
}

let focusReview = false
function reviewFront(id: string, openedOn: string, start: string, regionId?: string, closedOn?: string | null) {
  const marker = battlesOnMap.value.find(row => row.battles.some(b => b.id === id))
  const region = marker?.territory ?? (regionId ? atlasIndex.value.get(regionId)?.region : undefined)
  let through = world.value?.date
  if (closedOn && through && closedOn <= through)
    through = new Date(Date.parse(closedOn) - 86400000).toISOString().slice(0, 10)
  if (!region || !through || start < openedOn || start > through) return
  showBattles.value = true
  showFrontUnits.value = true
  closeLayers()
  mapOptions.value = false
  focusReview = detailsOpen.value || mapZoom.value < unitZoom
  if (detailsOpen.value) closeDetails()
  frontFrame.value = undefined
  frontDate.value = start
  frontReview.value = { id, region: territoryPoint(region), openedOn, start, through }
}
function setFrontDay(frame: FrontFrame | undefined, day: string) {
  if (!frontReview.value) return
  frontFrame.value = frame
  frontDate.value = day
  if (!frame || !focusReview) return
  focusReview = false
  void nextTick(() => map.value?.focusFront(frame.marker.id))
}
function exitFrontReview() {
  frontReview.value = undefined
  frontFrame.value = undefined
  frontDate.value = undefined
}
watch([() => world.value?.branchId, date], exitFrontReview)
watch([showBattles, showFrontUnits], ([battles, units]) => { if (!battles || !units) exitFrontReview() })
watch(mapZoom, (zoom, old) => { if (old >= unitZoom && zoom < unitZoom) exitFrontReview() })

function inspectBattle(id: string, regionId?: string, filters?: SecurityFilters) {
  if (!regionId || !filters || (tab.value !== 'military' && tab.value !== 'diplomacy')) {
    const origin = tab.value === 'battle' ? battleOrigin.value : undefined
    openBattle(id, regionId)
    if (origin) battleOrigin.value = origin
    return
  }
  const origin: BattleOrigin = { id: selected.value, name: selectedName.value, tab: tab.value, filters }
  openBattle(id, regionId)
  battleOrigin.value = origin
}

function leaveBattle() {
  const origin = battleOrigin.value
  if (!origin) return closeDetails()
  select(origin.id, origin.name)
  tab.value = origin.tab
  restoredFilters.value = origin.filters
}

function openBattleParticipant(id: string, name: string) {
  const previous = { id: selectedBattle.value, region: selected.value, name: selectedName.value, origin: battleOrigin.value }
  select(id, name)
  battleReturn.value = previous
}

function returnToBattle() {
  const target = battleReturn.value
  if (!target) return
  openBattle(target.id, target.region, target.name)
  battleOrigin.value = target.origin
}

function openDiplomacy(id: string, name: string) {
  select(id, name)
  tab.value = 'diplomacy'
}

function openMilitary(id: string, name: string) {
  select(id, name)
  tab.value = 'military'
}

function openFleet(marker: MilitaryMarker) {
  openArmy(marker.countryId, marker.territory.id, marker.territory.name, { fleet: true })
}

function openArmy(countryId: string, regionId: string, name: string, options: Pick<ArmyTarget, 'journeyId' | 'fleet'> = {}) {
  armyTarget.value = { countryId, regionId, name, ...options }
  void nextTick(() => panelClose.value?.focus({ preventScroll: true }))
}

function closeArmy() {
  const target = armyTarget.value
  closingArmy = true
  armyTarget.value = undefined
  void nextTick(() => {
    closingArmy = false
    if (modalInspector.value) panelClose.value?.focus({ preventScroll: true })
    else if (!target || !map.value?.focusArmyMarker(target.regionId, target.countryId, target.fleet))
      countryPicker.value?.focus({ preventScroll: true })
  })
}

function openArmyDefense(id: string, name: string) {
  openMilitary(id, name)
  void nextTick(() => panelClose.value?.focus({ preventScroll: true }))
}

function chooseAtlasRegion(id: string) {
  const item = atlasIndex.value.get(id)
  if (item?.region) select(item.region.id, item.region.name)
  else if (atlasEntry.value) chooseAtlasCountry(atlasEntry.value.country.id)
}

const budgetRequested = ref(false)
watch([selected, tab], ([id, current], [previous]) => { if (id !== previous || current !== 'economy') budgetRequested.value = false })
function showBudget() {
  budgetRequested.value = true
  tab.value = 'economy'
  void nextTick(() => inspectorBody.value?.querySelector('.budget-accounts')?.scrollIntoView({ block: 'start' }))
}

function closeDetails() {
  lastTab.value=tab.value
  const restoreFocus = !modalInspector.value
  select('', '')
  if (restoreFocus) countryPicker.value?.focus({ preventScroll: true })
}

function locateTerritory() {
  const width = modalInspector.value ? 0 : panelClose.value?.closest('.inspector')?.clientWidth ?? 0
  if (freightActive.value) focusFreightCountry(selected.value)
  else map.value?.focus(selected.value, width)
  if (layers.value) layers.value.open = false
  historyOpen.value = false
  if (modalInspector.value) sheet.value = 0
}

function resetAtlas() {
  map.value?.home()
}

let directoryRequest = 0
async function loadAtlas(map: Scenario['map']) {
  const requestId = ++directoryRequest
  try {
    const response = await fetch(mapAsset(map === 'fiction' ? 'fiction/atlas.json' : 'atlas.json'))
    if (!response.ok) throw new Error('The atlas directory could not be loaded.')
    const directory = await response.json() as AtlasDirectory
    if (map === 'earth') directory.countries = directory.countries.map(country => ({
      ...territoryPoint(country), regions: country.regions.map(territoryPoint),
    }))
    if (stopped || requestId !== directoryRequest || scenario.value?.map !== map) return
    atlas.value = directory
    directoryFailed.value = false
  } catch {
    if (!stopped && requestId === directoryRequest && scenario.value?.map === map) directoryFailed.value = true
  }
}

async function command(kind: Command, speed?: number) {
  const id = scenario.value?.id
  if (!canControl.value || !id || !isLive.value || busy.value) return
  busy.value = true
  const payload = JSON.stringify({ id: crypto.randomUUID(), kind, speed })
  try {
    await request(path(id) + '/commands', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: payload,
    })
    await refresh(true)
  } catch (reason) {
    report(reason)
  } finally {
    busy.value = false
  }
}

async function openCause(id: string) {
  const current = scenario.value?.id
  const territoryId = selected.value
  const at = date.value
  if (!current) return
  try {
    const parameters = new URLSearchParams({ eventId: id })
    if (at) parameters.set('date', at)
    const entry = await request<WorldEvent>(path(current) + '/event?' + parameters)
    if (scenario.value?.id === current && territoryId === selected.value && at === date.value &&
        world.value && entry.date <= world.value.date) cause.value = entry
  } catch (reason) {
    if (scenario.value?.id === current && territoryId === selected.value && at === date.value) report(reason)
  }
}

watch(tab, current => { if (current !== 'diplomacy') focusEurope.value = false })
function showEuropeanDecision() {
  if (!country.value) return
  if (region.value) select(country.value.id, country.value.name)
  tab.value = 'diplomacy'
  focusEurope.value = true
}
function openNews(entry: WorldEvent) {
  const owner = world.value?.countries.find(item => item.id === entry.countryId)
  const affected = entry.regionId ? atlasIndex.value.get(entry.regionId)?.region
    ?? owner?.regions.find(item => item.id === entry.regionId) : undefined
  if (affected) select(affected.id, affected.name, true)
  else if (owner) select(owner.id, owner.name, true)
  cause.value = entry
}

// The country directory can arrive before the first world frame mounts the
// atlas tools. Honor an early shortcut unless the user has since moved on.
let pendingSearch = false
function cancelPendingSearch() {
  pendingSearch = false
  document.removeEventListener('pointerdown', cancelPendingSearch, true)
}
watch(desk, tools => {
  if (!tools || !pendingSearch) return
  cancelPendingSearch()
  if (!modalInspector.value && !observer.value && !document.querySelector('dialog:modal')) tools.open('search')
}, { flush: 'post' })
function jumpToArea(target:AtlasTarget) {
  if (target !== 'map') immersive.value = false
  void nextTick(() => {
    if (modalInspector.value) return
    const field = target === 'country' ? countryPicker.value :
      target === 'panel' ? panelClose.value : target === 'timeline' ? dispatchButton.value : undefined
    if (field && field.getClientRects().length) field.focus({ preventScroll:true })
    else map.value?.focusCanvas()
  })
}
function keyboard(event: KeyboardEvent) {
  if (event.isComposing || event.defaultPrevented) return
  if (pendingSearch && !event.repeat) cancelPendingSearch()
  // A refresh of a quote can remove the focused input while the modal stays open.
  if (document.querySelector('dialog:modal') || (event.target instanceof Element && event.target.closest('dialog'))) return
  if (event.key==='Escape' && context.value){context.value=undefined;return}
  if (prefs.singleKeys && !modalInspector.value && !event.ctrlKey && !event.altKey && !event.metaKey &&
      !(event.target instanceof HTMLElement && (event.target.isContentEditable || event.target.closest('input,textarea,select,[role=textbox]')))) {
    if (event.key === '?' && !event.repeat && !observer.value && desk.value) {
      event.preventDefault()
      desk.value.open('shortcuts')
      return
    }
    if (event.code === 'KeyH') hidePins.value = true
    if (event.code === 'KeyV' && !event.repeat && prior.value && !observer.value) recall(prior.value)
  }
  if (event.key === 'Escape' && frontReview.value) { exitFrontReview(); return }
  if (event.key === 'Escape' && observer.value) { closePerspective(); return }
  if (event.key==='Escape' && immersive.value) { toggleFocus(); return }
  if (!modalInspector.value && (event.ctrlKey || event.metaKey) && event.key.toLowerCase()==='k') {
    event.preventDefault()
    if (observer.value) countryPicker.value?.focus()
    else if (desk.value) desk.value.open('search')
    else {
      pendingSearch = true
      document.addEventListener('pointerdown', cancelPendingSearch, true)
    }
    return
  }
  if (event.key === 'Escape' && !modalInspector.value) {
    if (layers.value?.open) return closeLayers()
    if (mapOptions.value && optionsButton.value?.offsetWidth) {
      mapOptions.value = false
      optionsButton.value.focus()
      return
    }
    if (historyOpen.value) return closeDispatches()
    if (detailsOpen.value && !armyTarget.value) {
      closeDetails()
      return
    }
  }
  if (event.key === 'Escape' && armyTarget.value) {
    closeArmy()
    return
  }
  if (!canControl.value || modalInspector.value || event.code !== 'Space' || event.repeat || !isLive.value || !world.value) return
  if (event.target instanceof HTMLElement &&
    (event.target.closest('input, textarea, select, button, a, summary') || event.target.isContentEditable)) return
  event.preventDefault()
  void command(world.value.paused ? 'play' : 'pause')
}

function focusFreightCountry(id: string) {
  void nextTick(() => {
    if (!freightActive.value || !id || selected.value !== id) return
    const panel = document.querySelector('.freight')
    if (compactInspector.value) {
      // Allow for the inventory drawer even during the first data fetch.
      const fraction = panel?.querySelector('.drawer,.detail') ? .54 : panel?.classList.contains('collapsed') ? .21 : .41
      map.value?.focus(id, 0, window.innerHeight * fraction)
      return
    }
    // Returning from a narrow layout docks the inspector on the right.
    // Use the area beside the cargo panel or, on a small laptop, above it.
    if (!panelOpen.value || maximized.value || panel?.querySelector('.detail')) return
    const width = panelClose.value?.closest('.inspector')?.clientWidth ?? 0
    const card = panel?.getBoundingClientRect()
    const left = card ? card.right + 12 : 64
    const beside = window.innerWidth - left - width >= 300
    const bottom = !beside && card ? window.innerHeight - card.top + 16 : 0
    map.value?.focus(id, width, bottom, { left: beside ? left : 64, top: 96 })
  })
}

function updateInspectorLayout(event: MediaQueryListEvent) {
  compactInspector.value = event.matches
  if (!freightActive.value || !selected.value) return
  if (event.matches) sheet.value = 0
  const id = selected.value
  requestAnimationFrame(() => focusFreightCountry(id))
}

watch(modalInspector, async open => {
  if (open) {
    const active = document.activeElement
    previousFocus = active instanceof HTMLElement && active !== document.body && !active.closest('.inspector') ? active : undefined
    await nextTick()
    panelClose.value?.focus()
  } else if (!panelOpen.value && !closingArmy) {
    await nextTick()
    const target = previousFocus?.isConnected ? previousFocus : countryPicker.value
    target?.focus({ preventScroll: true })
  }
})
// Each new territory gets a fresh scroll container. Avoid forcing layout
// immediately after changing selection just to reset an already empty body.
watch([tab, selectedInfrastructureId, () => armyTarget.value?.regionId, () => armyTarget.value?.countryId,
  () => armyTarget.value?.fleet], () => inspectorBody.value?.scrollTo(0, 0), { flush: 'post' })
watch([territoryTabs, loadedTerritory], ([available, loaded]) => {
  if (loaded === selected.value && tab.value !== 'battle' && !available.includes(tab.value)) tab.value = 'overview'
})
watch(cause, entry => {
  if (!entry || !causeCard.value) return
  causeCard.value.scrollIntoView({ block: 'nearest' })
  causeCard.value.focus({ preventScroll: true })
}, { flush: 'post' })
watch(date, () => { cause.value = undefined })
// A scenario switch also resets selection, archive and zoom. Let Vue batch all
// of these changes into one request, including the initial overview.
watch([scenario, date, selected, viewLayers, terminalScope, regionMetric, overview, detailPanel], () => { void refresh(true) })
watch([scenario, sharedOverview], () => { void subscribe() })
const membershipRequested=ref(false)
watch(selected,()=>membershipRequested.value=false)
const needsHistoricalProfile = computed(() => membershipRequested.value || tab.value === 'profile' || tab.value === 'economy' || tab.value === 'diplomacy' && !region.value)
const profiles = new Map<string, { tag: string; profile: TerritoryProfile }>()
watch([
  () => scenario.value?.id, selected, date, needsHistoricalProfile, () => world.value?.revision, () => world.value?.branchId,
], async ([id, territoryId, at, active, , branch], previous, onCleanup) => {
  const [previousId, previousTerritory, previousDate, , , previousBranch] = previous ?? []
  if (id !== previousId || territoryId !== previousTerritory || at !== previousDate || branch !== previousBranch)
    historicalProfile.value = undefined
  if (!id || !scenario.value?.hasHistoricalProfile || !territoryId || !active) return
  const controller = new AbortController()
  onCleanup(() => controller.abort())
  const parameters = new URLSearchParams({ territory: territoryId })
  if (at) parameters.set('date', at)
  historicalProfileError.value = ''
  try {
    const url = '/api/v1/worlds' + path(id) + '/profile?' + parameters
    const key = JSON.stringify([branch, url])
    const cached = profiles.get(key)
    const response = await fetch(url, { signal: controller.signal, cache: 'no-store',
      headers: cached ? { 'If-None-Match': cached.tag } : {} })
    if (!response.ok && !(response.status === 304 && cached)) throw new Error('Profile HTTP ' + response.status)
    const profile: TerritoryProfile = response.status === 304 ? cached!.profile : await response.json()
    if (controller.signal.aborted) return
    const tag = response.headers.get('ETag') ?? (response.status === 304 ? cached?.tag : undefined)
    profiles.delete(key)
    if (tag) profiles.set(key, { tag, profile })
    if (profiles.size > 12) profiles.delete(profiles.keys().next().value!)
    historicalProfile.value = profile
  } catch (reason) {
    if (!controller.signal.aborted) historicalProfileError.value = reason instanceof Error ? reason.message : String(reason)
  }
})

onMounted(async () => {
  navigator.serviceWorker?.addEventListener('message', cabinetMessage)
  // Leave room for both control bars when labels wrap or the archive opens.
  controlsObserver = new ResizeObserver(entries => {
    const shell = controls.value?.parentElement
    if (!shell) return
    // The toolbar can contract because of the inspector as well as the viewport.
    const options = entries.find(entry => entry.target === optionsButton.value)
    if (options) {
      compactMap.value = options.contentRect.width > 0
      if (!compactMap.value) mapOptions.value = false
    }
    const top = entries.find(entry => entry.target === controls.value)?.target.getBoundingClientRect().bottom
    const blockSize = (target?: HTMLElement) => {
      const entry = entries.find(item => item.target === target)
      return entry?.borderBoxSize[0]?.blockSize ?? entry?.contentRect.height
    }
    // The map clears open dispatches. The adjacent inspector only clears the timeline.
    for (const [key, size] of [
      ['--toolbar-top', top], ['--lower-height', blockSize(lowerControls.value)],
      ['--timeline-height', blockSize(timelineBar.value)]
    ] as const) {
      if (size == null) continue
      const value = Math.ceil(size + 8) + 'px'
      if (shell.style.getPropertyValue(key) !== value) shell.style.setProperty(key, value)
    }
  })
  if (controls.value) controlsObserver.observe(controls.value)
  if (lowerControls.value) controlsObserver.observe(lowerControls.value)
  if (timelineBar.value) controlsObserver.observe(timelineBar.value)
  if (optionsButton.value) controlsObserver.observe(optionsButton.value)
  compactViewport.addEventListener('change', updateInspectorLayout)
  narrowHeader.addEventListener('change', updateClockLayout)
  document.addEventListener('keydown', keyboard)
  window.addEventListener('keyup',releasePins)
  window.addEventListener('blur',releasePins)
  document.addEventListener('visibilitychange',resume)
  fallback = setInterval(checkLive, 2500)
  hub.on('updated', (id: string, token?: string) => {
    if (id === scenario.value?.id && (!token || token !== frame?.token)) schedule()
  })
  hub.on('overview', (id: string, previous: string, token: string, progress: number, speed: number, bytes: Uint8Array) => {
    if (id !== scenario.value?.id || !sharedOverview.value || frame?.token === token) return
    if (frame?.token !== previous || refreshPending) { schedule(); return }
    clearTimeout(trailing)
    trailing = undefined
    void refresh(false, { previous, token, progress, speed, bytes })
  })
  hub.onreconnected(() => { void subscribe() })
  window.addEventListener('online', online)
  window.addEventListener('hashchange',openAtlasLink)
  await openWorlds()
})

onUnmounted(() => {
  navigator.serviceWorker?.removeEventListener('message', cabinetMessage)
  stopped = true
  cancelPreview()
  controlsObserver?.disconnect()
  clearInterval(fallback)
  document.removeEventListener('visibilitychange',resume)
  clearTimeout(trailing)
  activeRequest?.abort()
  compactViewport.removeEventListener('change', updateInspectorLayout)
  narrowHeader.removeEventListener('change', updateClockLayout)
  cancelPendingSearch()
  document.removeEventListener('keydown', keyboard)
  window.removeEventListener('hashchange',openAtlasLink)
  window.removeEventListener('online', online)
  window.removeEventListener('keyup',releasePins)
  window.removeEventListener('blur',releasePins)
  void hub.stop()
})
</script>

<template>
  <div class="shell" :style="!compactInspector && panelOpen ? { '--inspector-width': maximized ? 'calc(100vw - 24px)' : prefs.panel+'vw' } : {}" :class="{ 'no-scale':!prefs.scaleBar,'no-pins':hidePins, immersive, 'inspector-open': panelOpen, 'inspector-modal': modalInspector, archived: !!date }">
    <button
      v-if="world && !observer && !modalInspector" type="button" class="atlas-skip" aria-haspopup="dialog"
      @click="desk?.open('shortcuts')"
    >{{ copy('Jump to a section or keyboard shortcuts','Přejít na část stránky nebo klávesové zkratky') }}</button>
    <div ref="controls" class="top-controls">
      <header class="masthead" :inert="modalInspector || undefined">
        <div class="identity">
          <img class="brand-mark" src="/meridian.svg" alt="">
          <h1>Geopolitician</h1>
        </div>
        <label v-if="scenarios.length > 1" class="scenario-picker">
          <span>Scenario</span>
          <select aria-label="Scenario" :title="t('Scenario')+' · '+t(scenario?.name ?? '')" :value="scenario?.id" @change="switchScenario(($event.target as HTMLSelectElement).value)">
            <option v-for="item in scenarios" :key="item.id" :value="item.id">{{ item.name }}</option>
          </select>
        </label>
        <CountryField v-if="atlas">
          <select
            ref="countryPicker" class="country-picker" aria-label="Explore country" :value="observer ? subject : atlasEntry?.country.id ?? otherTerritory?.id ?? ''"
            @change="chooseAtlasCountry(($event.target as HTMLSelectElement).value)"
          >
            <option value="">{{ t(compactInspector ? 'Country' : 'Find a territory') }}</option>
            <optgroup v-if="world?.constitution?.federations.length" :label="t('Federations')">
              <option v-for="f in world.constitution.federations" :key="f.id" :value="f.id">{{ displayCountry(f) }} · Presidency</option>
            </optgroup>
            <option
              v-for="item in atlasCountries" :key="item.id" v-memo="[item, prefs.language, administrationTitles.get(item.id)]" :value="item.id"
            >{{ displayCountry(item) }}{{ administrationTitles.has(item.id) ? ' · ' + t(administrationTitles.get(item.id)!) : '' }}</option>
            <optgroup v-if="atlas.territories.length" :label="t('Geographic areas')">
              <option v-for="item in atlas.territories" :key="item.id" :value="item.id">{{ item.name }}</option>
            </optgroup>
          </select>
        </CountryField>
        <div id="atlas-search" />
      </header>
      <section class="clock" aria-label="Simulation clock" :inert="modalInspector || undefined">
        <div class="clock-date">
          <span class="eyebrow">{{ date ? 'Archived snapshot' : world?.paused ? 'World paused' : 'Simulation date' }}</span>
          <strong data-testid="simulation-date" :title="world && compactClock ? displayDate(world.date) : undefined">{{ world ? displayDate(world.date, compactClock ? shortDates : dates) : loadIssue ? copy('Unavailable','Nedostupné') : 'Loading world…' }}</strong>
          <button v-if="desk?.pauseLevel" class="pause-level" @click="desk?.open('settings')">Pause on new reports · {{ desk.pauseLevel }} +</button>
        </div>
        <div v-if="canControl && isLive" class="clock-actions">
          <button class="primary" :title="t(world?.paused ? 'Play (Space)' : 'Pause (Space)')" :disabled="busy" @click="command(world?.paused ? 'play' : 'pause')">
            <span aria-hidden="true" :class="world?.paused ? 'play-icon' : 'pause-icon'" /> {{ world?.paused ? 'Play' : 'Pause' }}
          </button>
          <button :disabled="!world?.paused || busy" @click="command('step')">+1 day</button>
          <button :disabled="!world?.paused || busy" @click="command('month')">Next month</button>
          <select
            aria-label="Simulation speed" :value="world?.speed" :disabled="busy"
            @change="command('speed', Number(($event.target as HTMLSelectElement).value))"
          >
            <option v-for="[value, label] in speeds" :key="value" :value="value">{{ value===-4?copy(label,'¼ roku / den'):label }}</option>
          </select>
        </div>
        <ClockProgress v-if="world" :world="world" :loaded-at="loadedAt" :published="published" />
        <AccountPanel
          ref="accountPanel" :scenarios="scenarios" :world="scenario?.id" :revision="world?.revision"
          :country="country?.id ?? world?.countries[0]?.id" :archive="!!date" @balance="balance = $event" @administrator="canControl = $event" @government="openState()"
        />
      </section>
    </div>

    <main>
      <AtlasLoadNotice
        v-if="!world || loadIssue || error || missingLink" :issue="loadIssue" :missing-link="missingLink" :action="error" :retrying="retrying"
        :confirmed="world ? displayDate(world.date) : ''" :archive="!!date"
        @retry="retryLoading" @live="date=''" @dismiss="missingLink=false; error=''"
      />

      <!-- Keep the viewport measurable while the directory loads. MapLibre
           frames the world as soon as the scenario mounts. -->
      <div class="workspace" :style="scenario ? undefined : { visibility:'hidden' }" :inert="!scenario || undefined">
        <section class="atlas" aria-label="World atlas" :inert="modalInspector || undefined">
          <AtlasDesk
            v-if="world && scenario" ref="desk" :key="scenario.id" :world="world" :scenario="scenario" :quiet="!!observer"
            :rows="rows" :subscribed="followedIds" :recent="finderRecent" :summary="summary" :atlas="atlasCountries" :dates="savedDates" :snapshot="date" :admin="canControl" :signed="signed" :failed="failed" :immersive="immersive" :blocked="modalInspector" :panel="panelOpen" @jump="jumpToArea"
            @play="signed ? openState() : accountPanel?.open()" @inspect="inspect" @story="openNews" @events="openEvents" @layers="openLayers" @metric="chooseIndicator" @pause="command('pause')" @archive="date=$event" @retry="retry++"
            @ranks="journal?.ranks($event)" @journal="journal?.show($event)" @trace="journal?.chainOf($event)" @expand="toggleFocus"
            @place="locateCity"
            @site="(site,sites)=>{ infrastructure={referenceYear:2000,sites};showInfrastructure=true;selectInfrastructure(site.id) }"
          />
          <PerspectivePanel
            v-if="observer" ref="perspectivePanel" v-model:observer="observer" v-model:subject="subject" v-model:field="field" v-model:mode="perspectiveMode"
            :countries="observers" :report="perspective" :comparison="comparison" :chart="chart"
            :pending="briefing" :failed="briefingFailed" @retry="briefingRetry++" @close="closePerspective"
            @locate="locateSubject"
          />
          <MapCanvas
            v-if="scenario" :key="scenario.id"
            ref="map" v-model:freight-filter="freightFilter" :freight="freight"
            :freight-loading="freight === null && (!!world?.settledMonth || loadedTerritory !== selected)"
            :recognition="recognitionMap?.stateId" :theme="observer ? chart : recognitionTheme ?? freightColors ?? (metric==='thematic' ? theme : undefined)" :rows="observer ? emptyLayer : mapRows" :scenario="scenario"
            :countries="world?.countries ?? emptyLayer" :region-values="!focusLayer && loadedIndicator === regionMetric ? world?.regionValues : undefined"
            :atlas-countries="atlasCountries" :atlas-index="atlasIndex" :basemap="focusLayer || freightColors ? 'political' : basemap" :physical-layer="focusLayer || freightColors ? '' : physicalLayer"
            :metric="focusLayer || freightColors ? 'thematic' : metric" :level="freightColors?.regional ? 'auto' : focusLayer || freightColors ? 'country' : level"
            :selected="observer ? subject || observer : highlightedReview?.country || mapSelection" :opacity="opacity"
            :power-routes="focusLayer ? emptyLayer : powerRoutes" :passenger-routes="focusLayer ? emptyLayer : world?.passengerRoutes ?? emptyLayer"
            :show-passengers="!focusLayer && passengers" :civil-transport="focusLayer ? null : world?.civilTransport ?? null" :show-terminals="!focusLayer && terminals"
            :infrastructure-sites="focusLayer ? emptyLayer : infrastructureSites" :focused-infrastructure="focusLayer ? undefined : selectedInfrastructure"
            :rivers="rivers" :graticule="graticule" :lakes="lakes" :landscape-names="landscapeNames" :show-places="!focusLayer && showPlaces"
            :political-borders="!!countryPick || focusLayer || politicalBorders" :political-names="!!countryPick || focusLayer || politicalNames"
            :animate-traffic="!focusLayer && !motionLimited && isLive && !!world && !world.paused"
            :civic-markers="focusLayer ? emptyLayer : civicOnMap" :show-civic="!focusLayer && showCivic"
            :front-layer="frontLayer" :battle-markers="focusLayer || !battleLayer ? emptyLayer : battlesOnMap" :show-battles="!focusLayer && battleLayer && !frontReview" :impacts="isolatedWar || focusLayer || !battleLayer ? emptyLayer : impactStars ?? emptyLayer"
            :show-front-units="!focusLayer && showFrontUnits" :show-front-control="!focusLayer && showFrontControl" :front-source="focusLayer ? undefined : frontSource"
            :front-frame="frontFrame" :strategic="focusLayer || frontReview ? null : strategicMap"
            :show-strategic="!isolatedWar && !focusLayer && (showStrategic || showContamination) && !frontReview" :show-ammunition="!focusLayer && showAmmunition && !frontReview"
            :show-logistics="!isolatedWar && !focusLayer && showLogistics && !frontReview"
            :journeys="focusLayer || !unitLayer ? emptyLayer : journeysOnMap" :active-journey="armyTarget?.journeyId" :military-markers="focusLayer || (!unitLayer && !stationCount) ? emptyLayer : militaryOnMap"
            :show-stations="!focusLayer && baseLayer && !frontReview" :show-military="!focusLayer && unitLayer && !frontReview"
            :show-military-ports="!focusLayer && navalLayer && !frontReview" :show-military-airfields="!focusLayer && airfieldLayer && !frontReview" :show-sea-regions="!focusLayer && showSeaRegions"
            :show-administration="!focusLayer && administrationVisible" :administration-regions="focusLayer ? emptyLayer : administrationRegions"
            :occupations="!focusLayer && administrationVisible ? world?.occupations ?? emptyLayer : emptyLayer"
            :contested-regions="focusLayer ? emptyLayer : contestedRegions"
            :opposition-regions="!focusLayer && administrationVisible ? world?.oppositionRegions ?? emptyLayer : emptyLayer"
            :opening-countries="atlas?.countries ?? emptyLayer" :cessions="sovereignty" :constitution="mapConstitution"
            :nuclear-reserves="!isolatedWar && !focusLayer && unitLayer && !frontReview ? reservesOnMap : emptyLayer"
            @close-freight="toggleFreight(false)" @recognition-home="recognitionHome" @diplomacy="openDiplomacy" @close-strategic="showStrategic = false; showContamination = false; showAmmunition = false; showLogistics = false"
            @review-front="reviewFront" @preview="previewCountry" @journey="followJourney" @fleet="openFleet"
            @visible-civic="visibleCivic = $event" @zoom="mapZoom = $event" @context="contextAt" @select="inspectOnMap" @sea="selectSeaRegion" @battle="openBattle" @military="openMilitary" @army="openArmy"
            @passenger="selectPassengerDestination" @terminal="selectTerminal" @infrastructure="selectInfrastructure" @civic="selectCivicIssue"
          />
          <FrontHistory
            v-if="frontReview && frontSource" :key="frontReview.id" :review="frontReview" :source="frontSource"
            @frame="setFrontDay" @close="exitFrontReview"
          />
          <div
            v-if="context && atlasIndex.get(context.id)" ref="menu" class="atlas-context" :style="{left:context.x+'px',top:context.y+'px'}"
            @focusout="!menu?.contains($event.relatedTarget as Node) && (context=undefined)"
          >
            <strong>{{ displayCountry(atlasIndex.get(context.id)!.country) }}</strong>
            <button @click="contextOpen(context.id,'overview')">{{ context.id===atlasIndex.get(context.id)!.country.id?t('Overview'):localRegion(atlasIndex.get(context.id)!.region!) }}</button>
            <button v-for="section in (['economy','diplomacy','military'] as const)" :key="section" @click="contextOpen(atlasIndex.get(context.id)!.country.id,section)">{{ t(territoryTabLabels[section]) }}</button>
            <button @click="star(atlasIndex.get(context.id)!.country.id);context=undefined">{{ prefs.stars.includes(atlasIndex.get(context.id)!.country.id)?'★':'☆' }} {{ t('Watchlist') }}</button>
          </div>
          <div v-if="recognitionMap" class="map-toolbar recognition-tools">
            <span v-if="recognitionEnded" role="status">{{ recognitionName }} · {{ 'Dissolved on' }} {{ displayDate(recognitionEnded) }}</span>
            <button v-else-if="atlasIndex.has(recognitionMap.stateId)" type="button" class="recognition-locate" @click="recognitionHome">
              <TerritoryIcon name="locate" />{{ recognitionName }}
            </button>
            <button type="button" @click="openState(recognitionMap.stateId)">State profile</button>
            <button v-if="recognitionEnded" type="button" aria-label="Close recognition map" @click="recognitionMap = undefined">×</button>
          </div>
          <div v-show="!frontReview && !focusLayer" class="map-toolbar" :class="{ 'options-open': mapOptions }">
            <button ref="optionsButton" type="button" class="map-options" :aria-expanded="mapOptions" @click="mapOptions = !mapOptions; closeLayers()">
              <small v-if="!mapOptions && compactMap && metric!=='none'" class="active-layer">{{ indicatorLabel }}</small>
              {{ mapOptions ? 'Close' : 'Map settings' }}
            </button>
            <div class="segmented" aria-label="Map basemap">
              <button
                v-for="mode in (['political', 'physical', 'combined'] as const)" :key="mode"
                :aria-pressed="(freightColors ? 'political' : basemap) === mode" :disabled="scenario?.map === 'fiction' && mode !== 'political'"
                @click="chooseBasemap(mode)"
              >{{ mode.charAt(0).toUpperCase() + mode.slice(1) }}</button>
            </div>
            <select
              :value="freightColors ? 'freight' : metric" aria-label="Map indicator" :title="freightColors?.label ?? indicatorLabel"
              @change="chooseIndicator(($event.target as HTMLSelectElement).value as Metric)"
            >
              <option v-if="freightColors" value="freight" disabled>{{ freightColors.label }}</option>
              <option
                v-for="(entry, key) in metrics" v-show="key!=='thematic' || metric==='thematic'" :key="key"
                :value="key" :disabled="!metricAvailable(key, scenario) || key==='thematic' && metric!=='thematic'"
              >{{ key==='thematic' ? theme.label : t(entry.label) }}</option>
            </select>
            <select v-if="freightColors" disabled :aria-label="t('Territory level')">
              <option>{{ t(freightColors.regional && mapZoom >= 4.5 ? 'Regions' : 'Countries') }}</option>
            </select>
            <select v-else v-model="level" :disabled="regionOnly(metric)" aria-label="Territory level">
              <option value="auto">Auto level</option><option value="country">Countries</option><option value="region">Regions</option>
            </select>
            <details ref="layers" class="map-layers" @toggle="toggleLayers">
              <summary role="button"><AtlasGlyph name="modes" /> <span>Map layers</span></summary>
              <MapLayerBrowser v-if="layersOpen" @close="closeLayers">
                <template #views>
                  <p v-if="metric!=='none' && regional && nationalMetric(metric)" class="map-layer-hint">The map shows country totals.</p>
                  <label v-if="relative"><input type="checkbox" :checked="!!locked" :disabled="!coverage" @change="lockScale(($event.target as HTMLInputElement).checked)"> Keep scale when changing dates</label>
                  <div class="saved-maps">
                    <button v-for="mode in fastModes.filter(modeAvailable)" :key="mode" :aria-pressed="activeMap===mode" @click="preset(mode);closeLayers()"><i class="map-preview" :style="sample(mode)" />{{ modes[mode] }}</button>
                    <button v-if="scenario?.map==='earth'" @click="cleanView">{{ copy('Clean atlas','Čistý atlas') }}</button>
                    <button v-if="prior" @click="recall(prior)">⇄ {{ copy('Previous view','Předchozí pohled') }}<template v-if="prefs.singleKeys"> · V</template></button>
                    <small v-if="prefs.singleKeys" class="layer-shortcut">{{ copy('Hold H to hide markers','Podržením H skryjete značky') }}</small>
                  </div>
                  <label class="layer-picker layer-preset">Map preset
                    <select :value="''" @change="preset(($event.target as HTMLSelectElement).value as Mode); ($event.target as HTMLSelectElement).value = ''">
                      <option value="" disabled>Choose preset</option>
                      <option v-for="(label, mode) in modes" :key="mode" :value="mode" :disabled="!modeAvailable(mode)">{{ label }}</option>
                    </select>
                  </label>
                  <label v-if="metric==='thematic' && (lens==='language' || lens==='nationality')" class="layer-picker">
                    {{ t(lens==='language'?'Mother tongue':'Nationality') }}
                    <select v-model="affiliation">
                      <option value="">{{ t(lens==='language'?'Leading mother tongue':'Largest nationality') }}</option>
                      <option v-for="item in communityChoices" :key="item.id" :value="item.id">{{ item.label }}</option>
                    </select>
                  </label>
                  <label v-if="metric==='thematic' && lens==='faith'" class="layer-picker">
                    {{ t('Religious affiliation') }}
                    <select v-model="affiliation">
                      <option value="">{{ t('Largest affiliation') }}</option>
                      <option v-for="name in [...denominations,'Unaffiliated','Unspecified']" :key="name" :value="name">{{ t(name) }}</option>
                    </select>
                  </label>
                  <select
                    v-if="scenario?.hasPhysicalAtlas" class="infrastructure-picker"
                    aria-label="Physical layer" :value="physicalLayer"
                    @change="choosePhysicalLayer(($event.target as HTMLSelectElement).value as PhysicalLayer | '')"
                  >
                    <option value="">Physical relief</option>
                    <option v-for="(layer, id) in physicalLayers" :key="id" :value="id">{{ layer.label }}</option>
                  </select>
                </template>
                <template #geography>
                  <MapLayerSwitch v-if="scenario?.map === 'earth'" v-model="graticule" label="Latitude and longitude" aliases="grid coordinates síť souřadnice zeměpisná" />
                  <MapLayerSwitch v-if="scenario?.map === 'earth'" v-model="rivers" label="Rivers" aliases="water waterways voda toky řeka plavba" />
                  <MapLayerSwitch v-if="scenario?.map === 'earth'" v-model="lakes" label="Lakes" aliases="water voda jezero" />
                  <MapLayerSwitch v-if="scenario?.map === 'earth'" v-model="landscapeNames" label="Landscape names" aliases="terrain relief krajina hory" />
                  <MapLayerSwitch v-model="showPlaces" label="Settlements" aliases="towns villages cities města obce vesnice osady hlavní město" />
                  <MapLayerSwitch v-if="scenario?.map === 'earth' && basemap === 'physical'" v-model="politicalBorders" label="Political borders" aliases="countries hranice státy" />
                  <MapLayerSwitch v-if="scenario?.map === 'earth'" v-model="politicalNames" label="Political names" aliases="names labels countries státy popisky země jména" />
                </template>
                <template #overlays>
                  <fieldset class="overlay-presets">
                    <legend>Movement and infrastructure</legend>
                    <button type="button" @click="chooseOverlays('trade')">Transport hubs</button>
                    <button type="button" @click="chooseOverlays('military')">Armies</button>
                    <button type="button" @click="chooseOverlays('all')">All</button>
                    <button type="button" @click="chooseOverlays('none')">Hide overlays</button>
                  </fieldset>
                </template>
                <template #perspective>
                  <label v-if="scenario?.hasSecurity && observers.length" class="layer-picker">
                    {{ t('Country perspective') }}
                    <CountryField>
                      <select :aria-label="t('Country perspective')" value="" @change="openPerspective(($event.target as HTMLSelectElement).value); ($event.target as HTMLSelectElement).value = ''">
                        <option value="">{{ t('Objective view') }}</option>
                        <option v-for="c in observers" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
                      </select>
                    </CountryField>
                  </label>
                </template>
                <template #security>
                  <MapLayerSwitch v-if="scenario?.hasPublicSafety" v-model="showCivic" label="Active civic events" aliases="strike protest disorder petition stávka demonstrace petice protest">
                    <template #symbol>
                      <span class="event-key">
                        <img :src="eventImage('petition')" alt="" :title="t('Petition')">
                        <img :src="eventImage('assembly')" alt="" :title="t('Peaceful assembly')">
                        <img :src="eventImage('strike')" alt="" :title="t('Strike')">
                        <img :src="eventImage('disorder')" alt="" :title="t('Verified disorder')">
                      </span>
                    </template>
                    <div v-if="showCivic && scenario?.hasPublicSafety" class="map-layer-hint" role="status">
                      <span v-if="!world">Loading data…</span>
                      <span v-else-if="!world.civicMarkers.length">No active civic events on this date.</span>
                      <template v-else>
                        <span>Affected regions</span> · {{ world.civicMarkers.length }} · <span>In view</span> {{ visibleCivic }}
                        <button v-if="!visibleCivic" class="text-button" @click="resetAtlas">Show world</button>
                      </template>
                      <button v-if="country?.safety" class="text-button" @click="showCivicHistory">Civic history →</button>
                    </div>
                    <select
                      v-if="showCivic && world && world.civicMarkers.length > 1"
                      class="infrastructure-picker" :aria-label="t('Find civic event')" @change="chooseCivic"
                    >
                      <option value="">{{ t('Find civic event') }}</option>
                      <option v-for="event in world.civicMarkers" :key="event.id" :value="event.id">{{ civicBadge(event).name }}</option>
                    </select>
                  </MapLayerSwitch>
                  <template v-if="scenario?.hasSecurity">
                    <MapLayerSwitch v-model="showContamination" label="Radioactive contamination" aliases="radioaktivita havárie kontaminace radiation fallout">
                      <p v-if="showContamination" class="map-layer-hint">
                        {{ t(world?.strategic?.areas.some(a => a.contamination > 0) ? 'Darker hatching indicates greater contamination. An outline marks regions with restricted resettlement.' : 'No contaminated regions.') }}
                      </p>
                    </MapLayerSwitch>
                    <MapLayerSwitch v-model="showStrategic" label="Nuclear situation" aliases="bombs weapons atomic nukes atomové zbraně jaderný">
                      <p v-if="showStrategic && !world?.strategic" class="map-layer-hint">{{ t('No reports for this date.') }}</p>
                      <p v-else-if="showStrategic" class="map-layer-hint">
                        {{ t('Country badges show readiness. Hatching marks regions in recovery. Select a symbol for the latest reports.') }}
                        <span v-if="world?.strategic?.stores?.length">{{ t('Zoom in to see warheads by region.') }}</span>
                      </p>
                    </MapLayerSwitch>
                    <MapLayerSwitch v-model="showAmmunition" :label="t('Ammunition losses and transfers')+' · '+t('7 days')" aliases="munice zásoby dodávky">
                      <p v-if="showAmmunition && !hasAmmunitionReports(world?.strategic)" class="map-layer-hint">{{ t('No ammunition reports in the last seven days.') }}</p>
                    </MapLayerSwitch>
                    <MapLayerSwitch v-model="showLogistics" label="Military logistics" aliases="supply lines depots zásobování sklady">
                      <p v-if="showLogistics" class="map-layer-hint">
                        {{ t(world?.strategic?.logistics ? 'Zoom in for field depots and shipments in transit.' : 'No depot data for this date.') }}
                      </p>
                    </MapLayerSwitch>
                  </template>
                  <MapLayerSwitch v-if="scenario?.hasSecurity" v-model="battleLayer" label="Active battles" aliases="war front battles conflict fronta válka boje konflikt">
                    <template #symbol>
                      <span class="event-key"><img :src="eventImage('battle')" alt=""></span>
                    </template>
                  </MapLayerSwitch>
                  <template v-if="battleLayer && battlesOnMap.some(b => b.battles.some(entry => entry.line))">
                    <select v-model="frontLayer" class="infrastructure-picker" :aria-label="t('Front line')">
                      <option value="current">{{ t('Current front lines') }}</option>
                      <option value="week">{{ t('Lines seven days ago') }}</option>
                      <option value="month">{{ t('Lines thirty days ago') }}</option>
                      <option value="quarter">{{ t('Lines ninety days ago') }}</option>
                      <option value="intensity">{{ t('Combat intensity') }}</option>
                      <option value="operations">{{ t('Weekly advance') }}</option>
                      <option value="supply">{{ t('Main supply routes') }}</option>
                      <option value="civil">{{ t('Civilian exposure') }}</option>
                    </select>
                    <p v-if="frontLayer !== 'current'" class="map-layer-hint">
                      {{ t(frontLayer === 'civil' ? 'Darker areas indicate higher civilian exposure.' :
                        frontLayer === 'supply' ? 'Thicker routes are congested. Dark regions face shortages or congestion.' :
                        frontLayer === 'intensity' ? 'Darker regions have more intense fighting.' :
                        frontLayer === 'operations' ? 'Arrows show sector movements of at least two percentage points.' :
                        'Dashed lines show the earlier positions where a report is available. Solid lines show the selected day.') }}
                    </p>
                    <MapLayerSwitch v-if="frontLayer !== 'civil'" v-model="showFrontControl" label="Occupied territory along the front">
                      <p v-if="showFrontControl" class="map-layer-hint">
                        {{ t('Zoom in to see ground held by the opposing force in its colour. Dots mark ground held by neither side.') }}
                      </p>
                    </MapLayerSwitch>
                  </template>
                  <template v-if="battleLayer && battlesOnMap.length">
                    <MapLayerSwitch v-model="showFrontUnits" label="Units at high zoom" aliases="battles armies bitvy fronta armády">
                      <template v-if="showFrontUnits && mappedFronts.length">
                        <p v-if="mapZoom < unitZoom" class="map-layer-hint">{{ t('Zoom in on a front to see its units and sectors.') }}</p>
                        <select class="infrastructure-picker" :aria-label="t('Zoom to front')" value="" @change="chooseFront">
                          <option disabled value="">{{ t('Zoom to front') }}</option>
                          <option v-for="front in mappedFronts" :key="front.id" :value="front.id">{{ localPlace(front.region) }} · {{ front.war }}</option>
                        </select>
                      </template>
                      <p v-else-if="showFrontUnits" class="map-layer-hint">{{ t('Unit positions appear once a front reports its deployment for the day.') }}</p>
                    </MapLayerSwitch>
                  </template>
                  <MapLayerSwitch v-if="scenario?.hasSecurity" v-model="unitLayer" label="Military" aliases="army navy fleets soldiers armády vojsko flotily lodě vojáci námořnictvo">
                    <p v-if="unitLayer && world?.journeys.length" class="map-layer-hint">
                      {{ world.journeys.length }} journeys · Solid lines show travel so far. Dashes show the current route.
                    </p>
                    <p v-if="unitLayer && scenario?.map === 'earth'" class="map-layer-hint">
                      Crossed rectangles mark armies and ships mark fleets. Numbers show personnel. Zoom in or select a country for details.
                    </p>
                  </MapLayerSwitch>
                  <MapLayerSwitch v-if="scenario?.hasSeaRegions" v-model="showSeaRegions" label="Sea regions" aliases="seas oceans moře oceány" />
                  <template v-if="scenario?.hasSecurity">
                    <MapLayerSwitch group :model-value="stationCount===3" :indeterminate="stationCount>0 && stationCount<3" label="Regional bases" @update:model-value="toggleStations" />
                    <MapLayerSwitch v-model="baseLayer" label="Land bases" aliases="army barracks základny armáda kasárna">
                      <template #symbol>
                        <span class="site-key"><img :src="siteImage('base', 'military')" alt=""></span>
                      </template>
                    </MapLayerSwitch>
                  </template>
                  <MapLayerSwitch v-if="scenario?.hasSecurity" v-model="navalLayer" label="Military ports" aliases="bases navy naval ports flotily námořnictvo lodě základny">
                    <template #symbol>
                      <span class="site-key"><img :src="siteImage('port', 'military')" alt=""></span>
                    </template>
                  </MapLayerSwitch>
                  <MapLayerSwitch v-if="scenario?.hasSecurity" v-model="airfieldLayer" label="Military airfields" aliases="bases aircraft letiště základny letectvo letadla">
                    <template #symbol>
                      <span class="site-key"><img :src="siteImage('airport', 'military')" alt=""></span>
                    </template>
                  </MapLayerSwitch>
                  <p v-if="scenario?.hasSecurity && stationCount && mapZoom < 4" class="map-layer-hint">Bases appear at zoom 4.
                    <button class="text-button" @click="map?.zoomToSites(); closeLayers()">Zoom in</button>
                  </p>
                  <MapLayerSwitch v-if="world?.administration?.length || world?.occupations?.length || world?.contestedControl?.length || world?.oppositionRegions?.length || hasControlZones" v-model="showAdministration" label="Territorial control and administration" />
                </template>
                <template #civil>
                  <MapLayerSwitch v-if="scenario?.hasTourism" v-model="passengers" label="Passenger links" aliases="travel tourism transport cestující turismus doprava" />
                  <MapLayerSwitch v-if="scenario?.hasCivilTransport" :model-value="showFreight" label="Supply chains" aliases="trade cargo freight transports dodávky obchod zásobování zboží nákladní doprava" @update:model-value="toggleFreight" />
                  <MapLayerSwitch v-if="scenario?.hasCivilTransport" v-model="terminals" label="Civil terminals" aliases="airports ports harbours doprava letiště přístavy">
                    <template #symbol>
                      <span class="site-key"><img :src="siteImage('port', 'civil')" alt=""><img :src="siteImage('airport', 'civil')" alt=""></span>
                    </template>
                  </MapLayerSwitch>
                  <MapLayerSwitch v-if="scenario?.hasHistoricalInfrastructure" :model-value="showInfrastructure" :disabled="loadingInfrastructure" label="Infrastructure" aliases="airports ports railway canals přístavy letiště železnice nádraží kanály doprava" @update:model-value="toggleInfrastructure">
                    <template #symbol>
                      <span class="site-key">
                        <img v-for="kind in infrastructureKinds" :key="kind" :src="siteImage(kind, 'infrastructure')" alt="">
                      </span>
                    </template>
                    <select
                      v-if="infrastructureSites.length" class="infrastructure-picker"
                      aria-label="Find infrastructure" :value="selectedInfrastructureId"
                      @change="selectInfrastructure(($event.target as HTMLSelectElement).value)"
                    >
                      <option value="">Find a site</option>
                      <optgroup v-for="group in infrastructureGroups" :key="group.kind" :label="t(infrastructureLabels[group.kind])">
                        <option v-for="site in group.sites" :key="site.id" :value="site.id">
                          {{ localPlace(site.name) }}
                        </option>
                      </optgroup>
                    </select>
                    <template v-if="showInfrastructure && scenario?.hasHistoricalInfrastructure">
                      <p v-if="loadingInfrastructure" class="map-layer-hint">Loading data…</p>
                      <p v-else-if="infrastructureFailed && !infrastructure" class="map-layer-hint" role="alert">
                        Could not load infrastructure. <button @click="infrastructureRetry++">Retry</button>
                      </p>
                      <p v-else-if="!infrastructureSites.length" class="map-layer-hint">No sites on this date.</p>
                      <p v-else-if="mapZoom < 5" class="map-layer-hint">The largest hubs appear first. Zoom in to see more sites.</p>
                    </template>
                  </MapLayerSwitch>
                </template>
                <template #saved>
                  <h2 class="layer-title saved-views-title" tabindex="-1">{{ copy('Saved views','Uložené pohledy') }}</h2>
                  <form class="saved-maps saved-views" @submit.prevent="saveView">
                    <input v-model="mapName" maxlength="32" :aria-label="copy('View name','Název pohledu')" :placeholder="copy('View name','Název pohledu')">
                    <button :disabled="!mapName.trim()">{{ replacesView ? copy('Replace view','Přepsat pohled') : copy('Save layers','Uložit vrstvy') }}</button>
                    <div v-if="viewEdit" class="view-feedback" role="status">
                      <span>{{ viewEdit.removed ? copy('Removed','Odebráno') : copy('Saved','Uloženo') }} · {{ viewEdit.name }}</span>
                      <button type="button" class="text-button" @click="undoViewEdit">{{ copy('Undo','Vrátit') }}</button>
                    </div>
                    <span v-for="item in layerViews" :key="item.name">
                      <button type="button" @click="recall(item.view)">{{ item.name }}</button>
                      <button type="button" :aria-label="copy('Remove','Odebrat')+' '+item.name" @click="removeView(item)">×</button>
                    </span>
                  </form>
                  <button type="button" class="text-button layer-toolbar-toggle" :aria-expanded="toolbarPrefs" @click="toolbarPrefs=!toolbarPrefs">{{ copy('Toolbar and order','Lišty a pořadí') }} {{ toolbarPrefs?'−':'+' }}</button>
                  <div v-if="toolbarPrefs" class="tool-prefs">
                    <label><input v-model="prefs.quick" type="checkbox">{{ copy('Map shortcuts','Zkratky mapy') }}</label>
                    <label><input v-model="prefs.retract" type="checkbox">{{ copy('Retract shortcuts','Zasouvat zkratky') }}</label>
                    <label><input v-model="prefs.readout" type="checkbox">{{ copy('World indicators','Světové ukazatele') }}</label>
                    <label><input v-model="prefs.scaleBar" type="checkbox">{{ copy('Scale','Měřítko') }}</label>
                    <label><input v-model="prefs.ticker" type="checkbox">{{ copy('Headlines','Titulky') }}</label>
                    <p>{{ copy('Move to first position','Přesunout na první místo') }}</p>
                    <button v-for="mode of fastModes.filter(modeAvailable)" :key="mode" @click="promote(mode)">↑ {{ t(modes[mode]) }}</button>
                  </div>
                </template>
                <template #footer>
                  <div class="layer-footer">
                    <p class="map-layer-hint">Layer switches are saved on this device for this scenario.</p>
                    <button type="button" @click="resetMap">Restore map defaults</button>
                  </div>
                </template>
              </MapLayerBrowser>
            </details>
            <nav v-if="prefs.quick" class="quick-maps" :class="{retract:prefs.retract}" :aria-label="t('Map preset')">
              <button v-for="mode in fastModes.filter(modeAvailable)" :key="mode" :aria-pressed="activeMap===mode" @click="preset(mode)"><AtlasGlyph :name="mode" />{{ modes[mode] }}</button>
              <button v-if="prior" :aria-label="copy('Previous view','Předchozí pohled')" :title="copy('Previous view','Předchozí pohled')+(prefs.singleKeys ? ' · V' : '')" @click="recall(prior)">⇄</button>
            </nav>
          </div>
          <div class="map-tools">
            <button v-if="!selected && lastDetail && atlasIndex.has(lastDetail)" type="button" :aria-label="copy('Last detail','Poslední detail')" @click="reopen"><AtlasGlyph name="last" /></button>
            <button aria-label="Reset world view" title="Reset world view" @click="resetAtlas">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
                <circle cx="12" cy="12" r="9" /><ellipse cx="12" cy="12" rx="4" ry="9" /><path d="M3 12h18" />
              </svg>
            </button>
          </div>
          <div v-show="!observer && !freightActive" class="map-footer">
            <div id="atlas-scale" />
            <button v-if="isolatedWar" class="focus-war" @click="isolatedWar=undefined">{{ isolatedWar.title }} · {{ copy('All conflicts','Všechny konflikty') }} ×</button>
            <label v-if="!recognitionTheme && basemap === 'combined'" class="opacity">Overlay opacity
              <input v-model.number="opacity" type="range" min="0.15" max="0.9" step="0.01">
            </label>
            <template v-if="!recognitionTheme">
              <span v-if="showSeaRegions && selectedSea">{{ localPlace(selectedSea.name) }} · {{ numbers.format(Math.round(selectedSea.area)) }} km²</span>
              <div v-if="cargoVisible" class="legend">Blue dashes · industrial cargo at selected ports</div>
              <div v-if="powerRoutes.length || foodVisible || cargoVisible" class="legend">Line width shows delivered volume within each layer</div>
              <div v-if="showBattles && !frontReview && impactStars?.length" class="legend">✶ Strikes reported in the last three days</div>
              <div v-if="administrationVisible && mapZoom >= 3 && (world?.occupations?.length || world?.constitution?.order?.zones.some(z => z.status === 'Front'))" class="legend">Red lines mark contact along regional boundaries</div>
              <div v-if="administrationVisible && (world?.occupations?.length || hasControlZones)" class="legend occupation-key">Striped regions indicate military occupation or partial control</div>
              <div v-if="administrationVisible && world?.contestedControl?.length" class="legend">Dashed amber borders indicate contested control</div>
              <div v-if="administrationVisible && world?.oppositionRegions?.length" class="legend">Purple borders indicate majority control by the domestic opposition</div>
            </template>
            <div v-if="physicalLayer && !recognitionTheme" class="legend" :aria-label="t(physicalLayers[physicalLayer].label)">
              <div v-for="(color, label) in physicalLayers[physicalLayer].colors" :key="label"><i :style="{ background: color }" />{{ label }}</div>
            </div>
            <div v-if="!recognitionTheme && basemap !== 'political' && (rivers || lakes)" class="legend" aria-label="Water">
              <div v-if="rivers"><i :style="{ background: waterColors.rivers }" />Rivers</div>
              <div v-if="lakes"><i :style="{ background: waterColors.lakes }" />Lakes</div>
            </div>
            <details v-if="recognitionMap?.opening && recognitionTheme && recognitionChanges.length" ref="recognitionList" class="recognition-changes">
              <summary>
                {{ 'Changes since' }} {{ displayDate(recognitionMap.opening.on) }} · {{ recognitionChanges.length }}
                <span v-if="highlightedReview">{{ dispatchLocation(highlightedReview.country) }} · {{ highlightedReview.recognition ? 'Recognised' : 'No recognition' }}</span>
              </summary>
              <div>
                <button
                  v-for="p in recognitionChanges" :key="p.country" type="button"
                  :aria-current="highlightedReview === p ? 'location' : undefined" @click="locateRecognition(p.country)"
                >
                  <TerritoryIcon name="locate" />
                  <b>{{ dispatchLocation(p.country) }}</b>
                  <span>{{ recognitionTheme.display.get(p.country) }}</span>
                </button>
              </div>
            </details>
            <div v-if="recognitionMap && recognitionTheme" class="legend recognition-legend" aria-live="polite">
              <strong>{{ recognitionTheme.label }} · {{ displayDate(recognitionMap.reviewed) }}</strong>
              <div v-for="(label, i) in recognitionTheme.legend" :key="i"><i :style="{ background: recognitionTheme.colors?.[i] }" />{{ label }}</div>
              <button v-if="recognitionFailed" type="button" title="Could not verify the current state. Refresh before trying again." @click="retryRecognition">Retry</button>
              <button type="button" aria-label="Close recognition map" @click="recognitionMap = undefined">×</button>
            </div>
            <div v-else-if="metric !== 'none'" class="legend">
              <strong v-if="compactMap && !mapOptions" class="legend-indicator">{{ indicatorLabel }}</strong>
              <div class="scope-label">
                <span>{{ relative ? (locked ? 'Locked scale' : 'Relative rank') : 'Fixed scale' }}</span>
                · {{ regionMetric ? 'Regions' : 'Countries' }} ({{ coverage }})<template v-if="date && world"> · {{ displayDate(world.date) }}</template>
              </div>
              <div v-for="(label, index) in legend" :key="label"><i :style="{ background: mapPalette[index] }" />{{ t(label) }}</div>
              <div><i class="missing" />Data unavailable</div>
            </div>
          </div>
        </section>

        <div
          v-if="armyTarget && scenario && world" key="army-panel" class="inspector" aria-labelledby="army-title"
          :role="modalInspector ? 'dialog' : 'complementary'" :aria-modal="modalInspector || undefined"
          @keydown.esc.stop="closeArmy"
        >
          <button ref="panelClose" type="button" class="panel-close" :aria-label="t(armyTarget.fleet ? 'Close fleet panel' : 'Close army panel')" @click="closeArmy">×</button>
          <div class="inspector-content">
            <header class="inspector-header">
              <div class="inspector-heading">
                <div class="territory-title">
                  <svg class="force-icon" :class="{ naval: armyTarget.fleet }" viewBox="0 0 16 16" aria-hidden="true">
                    <path :d="unitIconPath(!!armyTarget.fleet)" fill="currentColor" />
                  </svg>
                  <h2 id="army-title">{{ t(armyTarget.fleet ? 'Fleet ·' : 'Army ·') }} {{ localPlace(armyTarget.name) }}</h2>
                </div>
                <div v-if="date" class="inspector-meta"><time :datetime="world.date">{{ displayDate(world.date) }}</time></div>
              </div>
            </header>
            <div ref="inspectorBody" class="inspector-body">
              <label v-if="!armyTarget.fleet && (armyCountries.length > 1 || (armyCountries.length === 1 && armyCountries[0]?.countryId !== armyTarget.countryId))" class="army-country-picker">
                Army by country
                <CountryField>
                  <select v-model="armyTarget.countryId" @change="armyTarget.journeyId = undefined">
                    <option v-if="!armyCountries.some(entry => entry.countryId === armyTarget?.countryId)" disabled :value="armyTarget.countryId">Choose a country</option>
                    <option v-for="entry in armyCountries" :key="entry.countryId" :value="entry.countryId">{{ displayCountry({ id: entry.countryId, name: entry.country }) }}</option>
                  </select>
                </CountryField>
              </label>
              <ArmyPanel
                :key="armyTarget.countryId + '/' + armyTarget.regionId" :fleet-only="armyTarget.fleet"
                :world-id="scenario.id" :country-id="armyTarget.countryId" :region-id="armyTarget.regionId"
                :archive-date="date" :revision="world.revision" :can-control="canControl" :paused="world.paused"
                @defense="openArmyDefense" @ordered="refresh(true)"
              >
                <JourneyList compact :items="armyJourneys" :active="armyTarget.journeyId" @follow="followJourney" @unfollow="armyTarget.journeyId = undefined" />
              </ArmyPanel>
            </div>
          </div>
        </div>

        <div
          v-else-if="detailsOpen" v-show="!minimized" key="territory-panel" class="inspector" :data-sheet="sheet" aria-label="Territory details"
          :role="modalInspector ? 'dialog' : 'complementary'" :aria-modal="modalInspector || undefined"
          @keydown.esc.stop="closeDetails"
        >
          <button ref="panelClose" class="panel-close" aria-label="Close details" @click="closeDetails">×</button>
          <section v-if="selectedInfrastructure" class="inspector-content" aria-label="Infrastructure">
            <header class="inspector-header">
              <div class="inspector-heading">
                <button class="text-button breadcrumb" @click="selectedInfrastructureId = ''">← Territory details</button>
                <div class="territory-title">
                  <div>
                    <h2>{{ localPlace(selectedInfrastructure.name) }}</h2>
                    <p class="inspector-meta">
                      <span>{{ selectedPort?.terminal.smallLanding ? 'Small landing' : infrastructureLabels[selectedInfrastructure.kind] }}</span>
                      <span>{{ localLocation(selectedInfrastructure.location,atlasCountries) }}</span>
                    </p>
                  </div>
                </div>
              </div>
            </header>
            <div ref="inspectorBody" class="inspector-body">
              <AirportDetail
                v-if="selectedInfrastructure.kind === 'airport' && world" :key="selectedInfrastructure.id"
                :site="selectedInfrastructure" :regions="atlasIndex" :transport="world.civilTransport" :date="world.date"
                @open="selectTerminal($event.id, $event.regionId, true)"
              />
              <template v-if="selectedPort">
                <h3>Monthly capacity</h3>
                <dl>
                  <div v-if="selectedPort.terminal.monthlyCapacity.passengers">
                    <dt>Passengers</dt><dd>{{ portUnits.format(selectedPort.terminal.monthlyCapacity.passengers) }}</dd>
                  </div>
                  <div v-if="selectedPort.terminal.monthlyCapacity.food">
                    <dt>Food units</dt><dd>{{ portUnits.format(selectedPort.terminal.monthlyCapacity.food) }}</dd>
                  </div>
                  <div v-if="selectedPort.terminal.monthlyCapacity.energy">
                    <dt>Energy units</dt><dd>{{ portUnits.format(selectedPort.terminal.monthlyCapacity.energy) }}</dd>
                  </div>
                </dl>
                <button class="overview-link" @click="selectTerminal(selectedPort.terminal.id, selectedPort.terminal.regionId, true)">Open terminal <span>→</span></button>
              </template>
              <p v-for="{ terminal, country: owner, km, domestic } in nearbyTerminals.filter(item => item.terminal.id !== selectedInfrastructureId)" :key="terminal.id">
                <button class="overview-link" @click="selectTerminal(terminal.id,terminal.regionId,true)">
                  {{ domestic === undefined ? 'Nearby simulated port' : domestic ? 'Domestic simulated port' : 'Foreign simulated port' }}
                  · {{ displayCountry(owner) }} · {{ localPlace(terminal.name) }} · {{ Math.round(km) }} km →
                </button>
              </p>
              <dl v-if="selectedInfrastructure.containerVesselCalls !== null || selectedInfrastructure.containerThroughput || selectedInfrastructure.cargoThroughput">
                <div v-if="selectedInfrastructure.containerVesselCalls !== null">
                  <dt>Container vessel calls</dt>
                  <dd>{{ numbers.format(selectedInfrastructure.containerVesselCalls) }}</dd>
                </div>
                <div v-if="selectedInfrastructure.containerThroughput">
                  <dt>Container throughput</dt>
                  <dd>{{ numbers.format(selectedInfrastructure.containerThroughput.containerTeu) }} TEU</dd>
                </div>
                <div v-if="selectedInfrastructure.cargoThroughput">
                  <dt>Cargo handled</dt><dd>{{ numbers.format(selectedInfrastructure.cargoThroughput.cargoTonnes) }} t</dd>
                </div>
              </dl>
              <h3 v-if="selectedInfrastructure.traffic">Annual traffic · {{ selectedInfrastructure.traffic.year }}</h3>
              <dl v-if="selectedInfrastructure.traffic">
                <div v-if="selectedInfrastructure.traffic.passengers !== null">
                  <dt>Passengers</dt><dd>{{ numbers.format(selectedInfrastructure.traffic.passengers) }}</dd>
                </div>
                <div v-if="selectedInfrastructure.traffic.internationalPassengers !== null">
                  <dt>International passengers</dt><dd>{{ numbers.format(selectedInfrastructure.traffic.internationalPassengers) }}</dd>
                </div>
                <div v-if="selectedInfrastructure.traffic.movements !== null">
                  <dt>Aircraft movements</dt><dd>{{ numbers.format(selectedInfrastructure.traffic.movements) }}</dd>
                </div>
                <div v-if="selectedInfrastructure.traffic.passengerBoardings !== null">
                  <dt>Passenger boardings</dt><dd>{{ numbers.format(selectedInfrastructure.traffic.passengerBoardings) }}</dd>
                </div>
                <div v-if="selectedInfrastructure.traffic.commercialMovements !== null">
                  <dt>Commercial aircraft movements</dt><dd>{{ numbers.format(selectedInfrastructure.traffic.commercialMovements) }}</dd>
                </div>
              </dl>
            </div>
          </section>
          <div v-else class="inspector-content territory-inspector">
            <header class="inspector-header territory-header" :class="{thin}" @touchstart.passive="startSwipe" @touchend.passive="endSwipe">
              <button v-if="compactInspector" class="sheet-pull" aria-label="Change panel height" @click="sheet=(sheet+1)%3"><span /></button>
              <div v-if="!compactInspector && sizeControls" class="panel-sizing">
                <button class="text-button" @click="maximized=!maximized">{{ t(maximized?'Restore size':'Expand') }}</button>
                <template v-if="!maximized">
                  <input v-model.number="prefs.panel" type="range" min="34" max="60" aria-label="Panel width" :aria-valuetext="prefs.panel + '%'" class="panel-width">
                  <span>{{ prefs.panel }}%</span>
                </template>
              </div>
              <div class="inspector-heading">
                <button v-if="battleReturn" class="text-button breadcrumb" @click="returnToBattle">← Return to battle</button>
                <button v-if="siteReturn && showInfrastructure" class="text-button breadcrumb" @click="returnToSite">← {{ localPlace(siteReturn.label) }}</button>
                <div class="territory-title">
                  <div
                    v-if="selectedFlag" class="flag" role="img"
                    :aria-label="flagLabel"
                  >
                    <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(selectedFlag, localMandate ? undefined : atlasEntry?.region?.flagSprite)" width="100%" height="100%" /></svg>
                  </div>
                  <div class="territory-identity">
                    <div class="territory-name">
                      <h2>{{ atlasEntry && !atlasEntry.region ? displayCountry(atlasEntry.country) : atlasEntry?.region ? localRegion(atlasEntry.region) : localPlace(territory?.name ?? otherTerritory?.name ?? selectedName) }}</h2>
                      <button
                        v-if="country && scenario?.id === 'world-2000'" class="territory-action follow" :aria-label="t('Follow country')+' · '+displayCountry(country)"
                        :title="t('Follow country')+' · '+displayCountry(country)" :aria-pressed="prefs.stars.includes(country.id)" @click="star(country.id)"
                      ><TerritoryIcon name="star" /></button>
                    </div>
                    <p class="inspector-meta">
                      <button v-if="atlasEntry?.region" class="text-button breadcrumb" @click="chooseAtlasCountry(atlasEntry.country.id)">
                        ← {{ displayCountry(atlasEntry.country) }}
                      </button>
                      <span v-if="otherTerritory">Geographic area</span>
                      <span v-else-if="localMandate">{{ t(localMandate.title) }}</span>
                      <span v-else>{{ atlasEntry?.region || region ? t('Region') : country?.regime ? t(country.regime) : t(atlasEntry?.country.administration ?? 'Country') }}</span>
                      <span v-if="world?.constitution?.states.some(s => s.id === selected)">Simulated national flag</span>
                      <time v-if="date && territory && world" :datetime="world.date">Snapshot · {{ displayDate(world.date) }}</time>
                    </p>
                  </div>
                </div>
              </div>
              <div class="territory-tools">
                <label v-if="atlasEntry?.country.regions.length" class="territory-picker">
                  <TerritoryIcon name="profile" />
                  <select
                    aria-label="Explore region" :value="atlasEntry.region?.id ?? ''"
                    @change="chooseAtlasRegion(($event.target as HTMLSelectElement).value)"
                  >
                    <option value="">{{ t('Whole country') }}</option>
                    <option v-for="sub in atlasEntry.country.regions" :key="sub.id" v-memo="[sub, prefs.language]" :value="sub.id">{{ localRegion(sub) }}</option>
                  </select>
                </label>
                <button v-if="atlasEntry" class="territory-action locate-territory" aria-label="Show on map" title="Show on map" @click="locateTerritory">
                  <TerritoryIcon name="locate" /><span>Show on map</span>
                </button>
                <button
                  v-if="country && scenario?.id === 'world-2000'" class="territory-action intervention-open" :title="interventionLabel" :aria-label="interventionLabel"
                  @pointerenter="preload(loadInterventions)" @pointerleave="cancelPreload" @click="intervene()"
                ><TerritoryIcon :name="historyOnly ? 'history' : 'perCapita'" /></button>
                <TerritoryLink
                  v-if="scenario && atlasEntry && territory && country && loadedTerritory === selected && tab!=='battle' && !viewFailed && requestedDateLoaded"
                  :world="scenario.id" :place="selected" :section="tab" :date="date" :name="dispatchLocation(selected)" :when="date ? displayDate(date) : ''"
                />
                <button v-if="!compactInspector" class="territory-action zoom-panel" title="Panel size" aria-label="Panel size" :aria-expanded="sizeControls" @click="sizeControls=!sizeControls">
                  <TerritoryIcon name="size" />
                </button>
              </div>
            </header>
            <component
              :is="InterventionPanel"
              v-if="InterventionPanel && interventionContext" ref="interventions"
              :key="[selected, date, interventionContext.country, playerRegion].join('/')" v-bind="interventionContext" @applied="interventionApplied"
            />
            <TerritoryNavigation
              v-if="territory && country && loadedTerritory === selected" :key="selected" :active="tab" :origin="battleOrigin?.tab" :available="territoryTabs" @select="tab = $event"
            />
            <div :key="selected" ref="inspectorBody" class="inspector-body territory-body" @toggle.capture="rememberSection" @scroll.passive="thin=!!compactInspector && ($event.target as HTMLElement).scrollTop>90">
              <template v-if="territory && country && loadedTerritory === selected">
                <dl v-if="localMandate && tab === 'overview'" class="territorial-mandate">
                  <dt>{{ t('Sovereignty') }}</dt>
                  <dd>{{ localMandate.sovereign ? authorityName(localMandate.sovereign) : t('Status unresolved') }}</dd>
                  <dt>{{ t('Civil administration') }}</dt>
                  <dd>{{ localMandate.civil.map(authorityName).join(' · ') }}</dd>
                  <dt>{{ t('Military control') }}</dt>
                  <dd>{{ localMandate.military.map(authorityName).join(' · ') }}</dd>
                </dl>
                <TerritoryContents
                  v-if="tab!=='battle'" :key="tab" :active="tab" :available="territoryTabs" :previous="terminalReturn ? localPlace(terminalReturn.origin.name) : priorPlace?.name"
                  @select="tab=$event" @back="previousDetail"
                />
                <div
                  v-if="tab === 'overview' && scenario?.id === 'world-2000' &&
                    (selectedAuthority?.profile || selectedAuthority?.predecessor || (!date && region && balance != null && playerRegion))"
                  class="state-launch"
                >
                  <button v-if="selectedAuthority?.profile" type="button" @click="openState(selectedAuthority.profile)">State profile</button>
                  <button v-if="selectedAuthority?.predecessor" type="button" @click="openState(selectedAuthority.predecessor)">
                    {{ 'Predecessor' }} · {{ displayCountry(country) }}
                  </button>
                  <span v-if="playerRegion">Protected from credit interventions</span>
                </div>
                <details v-if="inlineContext && panelActions[tab]" :key="tab" class="country-credits">
                  <summary>{{ t('Change for credits') }}</summary>
                  <div>
                    <CreditButton v-for="id in panelActions[tab]" :key="id" :metric="id" expanded />
                  </div>
                </details>
                <TerritoryOverview
                  v-if="tab === 'overview'" :key="selected" :country="country" :region="region"
                  :earth="scenario?.map === 'earth'" :undivided="atlasEntry?.country.regions.length === 0"
                  :intervention="inlineContext" :migration-routes="world?.migrationRoutes ?? []"
                  :population-balance="world?.populationBalance"
                  :displacement-routes="world?.displacementRoutes ?? []"
                  :rows="detailRows"
                  :comparisons="comparisons" :profile="historicalProfile" :membership-error="!!historicalProfileError" :world="world"
                  :constitution="world?.constitution" :control="regionalControl" @memberships="membershipRequested=true"
                  @place="locateCity" @map="preset" @applied="interventionApplied" @budget="showBudget" @trend="journal?.trend($event)" @story="openNews" @select="tab = $event" @cause="openCause"
                />
                <template v-else-if="tab === 'profile'">
                  <TerritoryProfilePanel v-if="historicalProfile" :profile="historicalProfile" :regional="!!region" section="place" />
                  <p v-else role="status">{{ historicalProfileError || 'Loading territory profile…' }}</p>
                </template>
                <SecurityPanel
                  v-else-if="scenario?.hasSecurity && world && (tab === 'diplomacy' || tab === 'military' || tab === 'battle')"
                  :dates="savedDates"
                  :intervention="inlineContext" :journeys="world.journeys"
                  :mode="tab" :location="dispatchLocation" :world-id="scenario.id"
                  :territory-id="selected" :archive-date="date" :current-date="world.date" :country-name="displayCountry(country)" :revision="world.revision"
                  :paused="world.paused" :can-control="canControl" :battle-id="selectedBattle"
                  :return-mode="battleOrigin?.tab" :restore="restoredFilters"
                  :can-locate-front="mappedFronts.some(f => f.id === selectedBattle)"
                  :strategic="world.strategic" @locate-strategic="locateStrategic"
                  @applied="interventionApplied" @follow="followJourney" @locate-front="locateFront" @review-front="reviewFront"
                  @updated="refresh(true)" @map="preset" @diplomat="openDiplomacy" @battle="inspectBattle" @back="leaveBattle" @economy="tab = 'economy'"
                  @perspective="openPerspective" @trace="journal?.chainOf($event)"
                  @country="openBattleParticipant" @military="openMilitary"
                  @army="openArmy"
                >
                  <template #treaties>
                    <TerritoryProfilePanel
                      v-if="tab === 'diplomacy' && !region && historicalProfile" :key="selected"
                      :profile="historicalProfile" :regional="false" section="diplomacy" :focus-europe="focusEurope"
                    />
                  </template>
                </SecurityPanel>
                <PoliticsPanel
                  v-else-if="tab === 'politics' && world && country.institutions"
                  :key="selected" :profile="country.institutions" :country="country"
                  :world="world" :world-id="scenario?.id" :archive="date"
                  :region="region" @cause="openCause"
                />
                <p v-else-if="tab === 'economy' && !country.usesMoney">This economy tracks food and energy in quantity units.</p>
                <section v-else-if="tab === 'economy'" class="economic-edition">
                  <label class="figure-switch"><input v-model="fullFigures" type="checkbox"> Detailed amounts and USD equivalents</label>
                  <EconomicPanel
                    :partner-label="dispatchLocation" :currency="country.currency" :units-per-dollar="country.unitsPerDollar"
                    :full-figures="fullFigures" :open-budget="budgetRequested" :europe="historicalProfile?.europe" :month="country.economyReport?.month"
                    :reference-units-per-dollar="country.referenceUnitsPerDollar" :accounts="region?.accounts ?? null" :infrastructure="region?.infrastructure"
                    :damage-share="country.damageShare" :budget="country.budget" :ledger="country.publicAccounts" :country-id="country.id" :regional="!!region"
                    :national-output="country.nominalOutput" :technology="(region ?? country).technologyProgress ?? null" :banking="country.banking"
                    :authority-facility="country.authorityFacility" :banking-evidence="country.bankingEvidence"
                    :public-projects="country.publicProjects" :public-maintenance="country.publicMaintenance"
                  >
                    <template #currency>
                      <TerritoryProfilePanel v-if="historicalProfile?.currency" :profile="historicalProfile" :regional="!!region" section="currency" />
                    </template>
                    <template #markets>
                      <MarketPanel
                        v-if="country.economyReport" :key="region?.id ?? country.id" :report="country.economyReport"
                        :world-id="scenario?.id" :country="country.id" :archive="date"
                        :currency="country.currency" :housing="region?.housing" :regional="!!region" :exchange="country.commodities"
                        :units-per-dollar="country.unitsPerDollar" :reference-units-per-dollar="country.referenceUnitsPerDollar"
                        :is-state="country.isState" :countries="world?.countries ?? []"
                      />
                    </template>
                    <template #jurisdiction>
                      <details v-if="country.accounting && !region" class="overview-disclosure">
                        <summary>Fiscal jurisdiction</summary>
                        <dl>
                          <div><dt>Population under this fiscal authority</dt><dd>{{ numbers.format(country.accounting.population) }}</dd></div>
                          <div><dt>Output under this fiscal authority</dt><dd>{{ formatMoney(country.accounting.nominalOutput, country.currency, country.unitsPerDollar) }}</dd></div>
                          <div><dt>Food stocks under this fiscal authority</dt><dd>{{ numbers.format(country.accounting.foodStock) }} food units</dd></div>
                        </dl>
                      </details>
                    </template>
                  </EconomicPanel>
                </section>
                <template v-else-if="tab === 'energy'">
                  <PowerPanel
                    v-if="country.energy.origin" v-model:carrier="powerCarrier" :energy="country.energy"
                    :region="region?.id" :country-name="displayCountry(country)" :location="dispatchLocation" @map="setLens"
                  />
                  <h4 v-if="country.energy.origin"><span v-if="region">{{ localRegion(region) }} · </span>Energy contracts · model units</h4>
                  <dl aria-label="Energy balance">
                    <template v-if="region?.accounts?.energyHouseholdDemand != null">
                      <div><dt>Household energy demand</dt><dd>{{ numbers.format(region.accounts.energyHouseholdDemand) }} units</dd></div>
                      <div><dt>Household energy supplied</dt><dd>{{ numbers.format(region.accounts.energyHouseholdUse) }} units</dd></div>
                    </template>
                    <template v-else-if="!region && country.energy.household">
                      <div><dt>Household energy demand</dt><dd>{{ numbers.format(country.energy.household.demand) }} units</dd></div>
                      <div><dt>Household energy supplied</dt><dd>{{ numbers.format(country.energy.household.use) }} units</dd></div>
                    </template>
                    <div><dt>Industrial energy coverage</dt><dd>{{ percent(region?.energyCoverage ?? country.energy.coverage) }}</dd></div>
                    <div><dt>Energy stock</dt><dd>{{ numbers.format(region?.energyStock ?? country.energy.stock) }} units<CreditButton metric="energyStock" /></dd></div>
                    <div v-if="region?.accounts?.domesticEnergyNet">
                      <dt>{{ region.accounts.domesticEnergyNet > 0 ? 'Received from other regions' : 'Sent to other regions' }}</dt>
                      <dd>{{ numbers.format(Math.abs(region.accounts.domesticEnergyNet)) }} units</dd>
                    </div>
                    <div><dt>Imports</dt><dd>{{ numbers.format(region?.energyImports ?? country.energy.imports) }} units</dd></div>
                    <div><dt>Exports</dt><dd>{{ numbers.format(region?.energyExports ?? country.energy.exports) }} units</dd></div>
                  </dl>
                  <p v-if="territoryRoutes.length" class="comparison-note">Delivered / contracted · model units</p>
                  <dl v-if="territoryRoutes.length">
                    <div v-for="route in territoryRoutes" :key="route.from.id + '/' + route.to.id">
                      <dt>{{ localPlace(route.from.name) }} → {{ localPlace(route.to.name) }}</dt>
                      <dd>{{ numbers.format(route.delivered) }} / {{ numbers.format(route.contracted) }} units</dd>
                    </div>
                  </dl>
                </template>
                <template v-else-if="tab==='food'">
                  <RuralPanel v-if="country.progress" :country="country.id" :region="region?.id" :snapshot="date" :scenario="scenario?.id" :period="country.progress.published" :atlas="atlasCountries" />
                  <FoodPanel
                    :region="region" :market="world?.foodMarket ?? null"
                    :market-regions="foodMarketRegions" :domestic="country.regions" :period="region?.accounts?.month ?? country.economyReport?.month"
                    :partial-market="!region && foodMarketRegions.length < country.regions.length"
                    :currency="country.currency" :units-per-dollar="country.unitsPerDollar"
                    :stock="region?.foodStock ?? foodMarketRegions.reduce((sum, item) => sum + item.foodStock, 0)" @cause="openCause"
                  />
                </template>
                <TourismPanel
                  v-else-if="tab === 'tourism'" :region="region" :country="country"
                  :has-terminals="!!scenario?.hasCivilTransport" :routes="world?.passengerRoutes ?? []"
                  @terminals="tab='terminals'" @cause="openCause"
                />
                <ServicesPanel
                  v-else-if="tab === 'services'" :region="region" :country="country"
                  :routes="world?.healthcareRoutes ?? []" @cause="openCause"
                />
                <DevelopmentPanel
                  v-else-if="tab === 'development' && country.progress"
                  :dates="savedDates" :report="country.progress" :atlas="atlasCountries" :snapshot="date" :scenario="scenario?.id"
                  :country="country" :region="region" :countries="world?.countries ?? []" @select="tab = $event" @locate="locateRecovery"
                />
                <p v-else-if="tab === 'development'" class="comparison-note">The first report is published after the monthly close.</p>
                <TransportPanel
                  v-else-if="tab === 'transport'" :key="selected" :region="region" :country="country"
                  :freight="scenario?.hasCivilTransport ? freightActive : undefined" @freight="toggleFreight(!showFreight)"
                />
                <TerminalPanel
                  v-else-if="tab === 'terminals'" :region="region" :country="country"
                  :transport="world?.civilTransport ?? null" :selected-terminal="selectedTerminal"
                  :resume="resumeConnection" @visit="followConnection"
                  @nearby="selectTerminal" @terminal="resumeConnection = undefined; selectedTerminal = $event" @cause="openCause"
                />
                <PublicSafetyPanel
                  v-else-if="tab === 'safety' && country.safety" :report="country.safety"
                  :currency="country.currency" :units-per-dollar="country.unitsPerDollar" :region="region" :location="dispatchLocation"
                  :focused-issue="focusedCivicIssue" @cause="openCause"
                />
                <template v-else-if="tab === 'tax'">
                  <p v-if="region && country.isState">Tax rates and collections for {{ displayCountry(country) }}.</p>
                  <p v-if="!country.isState">State taxes do not apply.</p>
                  <template v-else>
                    <p v-if="country.economyReport" class="scope-note">{{ periodLabel(country.economyReport.month) }} · Settled</p>
                    <p v-else-if="!country.budget" class="comparison-note">Collections and balance appear after the first monthly close.</p>
                    <dl aria-label="Current taxes">
                      <div><dt>Current sales tax</dt><dd>{{ percent(country.salesTaxRate) }}</dd></div>
                      <div><dt>Income tax at average pay</dt><dd>{{ percent(country.incomeTaxRate) }}<CreditButton metric="incomeTax" /></dd></div>
                      <template v-if="country.budget || country.economyReport">
                        <div><dt>Income tax collected</dt><dd>{{ formatMoney(country.incomeTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                        <div><dt>Sales tax collected</dt><dd>{{ formatMoney(country.salesTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                        <div v-if="country.budget?.payrollContributions != null">
                          <dt>Payroll contributions</dt><dd>{{ formatMoney(country.budget.payrollContributions, country.currency, country.unitsPerDollar) }}</dd>
                        </div>
                        <div v-if="country.economyReport">
                          <dt>Business taxes and state dividends</dt>
                          <dd>{{ formatMoney(country.economyReport.treasury.receipts.total, country.currency, country.unitsPerDollar) }}</dd>
                        </div>
                        <div><dt>Budget balance</dt><dd>{{ formatMoney(country.budget ? budgetTotals(country.budget).balance : country.budgetBalance, country.currency, country.unitsPerDollar) }}</dd></div>
                      </template>
                    </dl>
                    <button v-if="(country.budget || country.hasAppropriation) && !region" class="overview-link" @click="showBudget">Annual budget and monthly accounts →</button>
                    <TaxPanel
                      v-if="country.publicAccounts && !region" :ledger="country.publicAccounts"
                      :currency="country.currency" :rate="country.incomeTaxRate"
                    />
                  </template>
                </template>
              </template>
              <p v-else-if="!otherTerritory" class="comparison-note progress-line" role="status">Loading simulation data…</p>
              <article v-if="cause" ref="causeCard" class="cause" tabindex="-1">
                <span class="eyebrow">{{ displayDate(cause.date) }}</span>
                <h3>{{ cause.title }}</h3>
                <p>{{ reportText(cause.explanation) }}</p>
                <button v-if="cause.type === 'european_decision' && country?.id === cause.countryId" @click="showEuropeanDecision">View EU status →</button>
                <button v-if="cause.causeId && journal" @click="journal.chainOf(cause.id)">Why did this happen?</button>
                <button v-if="cause.causeId" class="text-button" @click="openCause(cause.causeId)">Trace the cause →</button>
              </article>
            </div>
          </div>
        </div>
      </div>

      <button v-if="minimized && detailsOpen" class="sheet-summon" @click="sheet=2">
        ↑ {{ atlasEntry?.region ? localRegion(atlasEntry.region) : country ? displayCountry(country) : selectedName }} · {{ territoryTabLabels[tab] }}
      </button>
      <div v-show="scenario" ref="lowerControls" class="lower" :class="{ 'history-open': historyOpen }" :inert="modalInspector || undefined">
        <section ref="timelineBar" class="timeline" aria-label="Archive">
          <button
            v-if="scenario?.id === 'world-2000' && !date && balance != null"
            class="primary my-state" type="button" aria-haspopup="dialog" @click="openState()"
          >
            <AtlasGlyph name="office" /> {{ t('My state') }} <b v-if="outstanding" class="inbox-count">{{ outstanding }}</b>
          </button>
          <button v-if="!observer" ref="dispatchButton" aria-controls="world-dispatches" :aria-expanded="historyOpen" @click="toggleDispatches"><AtlasGlyph name="news" />{{ t('Events') }}</button>
          <JournalPanel
            v-if="world && scenario?.id === 'world-2000' && !observer" ref="journal"
            :key="scenario.id + date" :world-id="scenario.id" :countries="world.countries" :records="world.records" :period="atlasPeriod" :dates="savedDates" :selected="country?.id"
            :snapshot="date" @snapshot="date=$event" @map="setLens" @open="openNews" @inspect="inspect"
          />
          <div v-if="prefs.readout && !observer" class="world-status">
            <button v-if="worldCounts?.wars!=null" @click="preset('conflicts')">{{ copy('Wars','Války') }} {{ worldCounts.wars }}</button>
            <button v-if="severe!=null" @click="preset('crises')">{{ copy('Crisis ≥ 70','Krize ≥ 70') }} · {{ severe }}</button>
            <select v-if="savedPlaces.length" :aria-label="t('Watchlist')" value="" @change="inspect(($event.target as HTMLSelectElement).value);($event.target as HTMLSelectElement).value=''">
              <option value="">★ {{ savedPlaces.length }}</option>
              <option v-for="c in savedPlaces" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
            </select>
          </div>
          <details v-if="recentPlaces.length" class="recent-places">
            <summary>↶ {{ copy('Recent','Nedávné') }}</summary>
            <div><button v-for="id of recentPlaces" :key="id" @click="($event.currentTarget as HTMLElement).closest('details')!.open=false;inspect(id)">{{ localPlace(atlasIndex.get(id)?.region?.name??atlasIndex.get(id)?.country.name??id) }}</button></div>
          </details>
          <div id="atlas-headlines" />
          <ArchiveTrack v-if="savedDates.length" v-model="date" :loaded="world?.date" :dates="savedDates" :format-date="displayDate" />
          <button v-if="date" :aria-label="copy('Bookmark date','Uložit datum')" :aria-pressed="stars.has(date)" @click="markDate">{{ stars.has(date)?'★':'☆' }}</button>
          <label><span>Saved snapshot</span>
            <select v-model="date" aria-label="Saved snapshot">
              <option value="">Live view</option>
              <optgroup v-if="stars.size" :label="copy('Bookmarked dates','Uložená data')">
                <option v-for="on in stars" :key="on" :value="on">★ {{ displayDate(on) }}</option>
              </optgroup>
              <option v-for="item in savedDates" :key="item" :value="item">{{ displayDate(item) }}</option>
            </select>
          </label>
          <button v-if="date" class="back-live" title="Back to live" @click="date = ''">
            <span>Back to live</span><span>Live view</span>
          </button>
        </section>
        <KeepAlive :key="scenario?.id">
          <DispatchPanel
            v-if="historyOpen" id="world-dispatches" :watched="followedIds" :watched-only="watchedOnly" :journal="scenario?.id==='world-2000'"
            :events="world?.events ?? []" :location-name="dispatchLocation" :format-date="displayDate" @filter="watchedOnly=$event"
            @edition="journal?.show('news')" @trace="journal?.chainOf($event)" @open="openNews" @close="closeDispatches"
          />
        </KeepAlive>
      </div>
    </main>
    <SelectSearch :countries="atlasCountries" />
    <StatePanel
      v-if="stateWindow && scenario && world" ref="officeRef" :key="stateWindow?.polity??'own'"
      v-bind="stateWindow" :world="scenario.id" :branch="world.branchId" :archive="date" :today="world.date" :paused="world.paused"
      :signed-in="balance != null" :administrator="canControl" :revision="world.revision" @pending="outstanding=$event"
      @close="stateWindow = undefined" @locate="goToState" @map="showRecognition" @updated="interventionApplied"
      @login="stateWindow = undefined; accountPanel?.open()" @credit="balance = $event"
    />
  </div>
</template>

<style scoped>
.state-launch { display:flex; flex-wrap:wrap; align-items:center; gap:6px; margin:4px 0 10px; font-size:13px }
.state-launch button { color:var(--gold); padding:6px 10px }
.state-launch span { color:var(--muted); font-size:12px }
.shell .map-toolbar.recognition-tools { display: flex; flex-wrap: wrap; align-items: center; gap: 4px }
.recognition-tools [role="status"] { background: var(--panel); color: var(--text); padding: 6px; overflow-wrap: anywhere }
.recognition-locate { display: inline-flex; gap: 6px; align-items: center; max-width: 100%; overflow-wrap: anywhere }
.recognition-locate svg { width: 16px; height: 16px; flex: none }
.map-footer .recognition-legend { pointer-events: auto; align-items: center; gap: 8px; overflow-wrap: anywhere }
.recognition-legend button { padding: 2px 8px; line-height: 1.2 }
.recognition-legend button:last-child { font-size: 18px }
.recognition-changes {
  width: fit-content; max-width: 100%; pointer-events: auto; background: var(--panel); color: var(--text);
  border: 1px solid var(--line); overflow-wrap: anywhere;
}
.recognition-changes summary { padding: 8px; cursor: pointer; font-weight: 600 }
.recognition-changes summary span { display: block; margin-top: 3px; font-weight: 400 }
.recognition-changes[open] summary span { display: none }
.recognition-changes button[aria-current] { box-shadow: inset 3px 0 var(--gold) }
.recognition-changes > div { max-height: min(230px, 30dvh); overflow: auto; overscroll-behavior: contain }
.recognition-changes button {
  display: grid; width: 100%; grid-template-columns: auto minmax(0, 1fr); gap: 2px 7px; padding: 6px 9px;
  text-align: left; border: 0; border-top: 1px solid var(--line);
}
.recognition-changes button span { grid-column: 2; font-size: .92em }
.recognition-changes svg { width: 15px; height: 15px; grid-row: span 2; align-self: center }
.country-credits { margin-block: 4px 10px; font-size: 13px }
.country-credits summary { color: var(--gold); cursor: pointer; padding: 6px 0 }
.country-credits > div { display: grid; grid-template-columns: repeat(auto-fit,minmax(min(150px,100%),1fr)); gap: 5px }
</style>
