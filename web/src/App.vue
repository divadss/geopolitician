<script setup lang="ts">
import { loadInfrastructure } from './observer/geography-data'
import ClockProgress from './ClockProgress.vue'
import { readView, type Frame } from './live-view'
import { computed, defineAsyncComponent, provide, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr'
import AtlasDesk from './observer/AtlasDesk.vue'
import { prefs, star, displayCountry } from './observer/preferences'
import { t } from './observer/locale'
import { useAtlas, rankingKey, presets, themes, type Mode, type Lens } from './observer/atlas'
import { accessible } from './map-metrics'
import MapCanvas from './MapCanvas.vue'
import AccountPanel from './AccountPanel.vue'
import { panels } from './panels'
import { preload, cancelPreload } from './preload'
import JournalPanel from './JournalPanel.vue'
import JourneyList from './JourneyList.vue'
import type { Journey } from './api'
import TerritoryNavigation from './TerritoryNavigation.vue'
import { territoryTabLabels } from './territory-tabs'
import type { TerritoryTab } from './territory-tabs'
import { infrastructureLabels, request } from './api'
import type { AtlasCountry, AtlasDirectory, AtlasRegion, Command, HistoricalInfrastructure, InfrastructureKind, Scenario, TerritoryProfile, World, WorldEvent } from './api'
import { metrics, nationalMetric, palette } from './map-metrics'
import { flagAsset, mapAsset } from './map-assets'
import { formatMoney } from './money'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'

const DispatchPanel = defineAsyncComponent(() => import('./DispatchPanel.vue'))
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
const ArmyPanel = defineAsyncComponent(() => import('./ArmyPanel.vue'))
const TerritoryOverview = defineAsyncComponent(panels.overview)

const scenarios = ref<Scenario[]>([])
const scenario = ref<Scenario>()
const world = shallowRef<World>()
const atlas = shallowRef<AtlasDirectory>()
const date = ref('')
const savedDates = ref<string[]>([])
const selected = ref('')
const selectedName = ref('')
const basemap = ref<Basemap>('political')
const physicalLayer = ref<PhysicalLayer | ''>('')
const level = ref<MapLevel>('auto')
const metric = ref<Metric>('none')
const opacity = ref(0.58)
const trade = ref(localStorage.getItem('worldsim.showTrade') !== 'false')
const rivers = ref(true)
const lakes = ref(true)
const landscapeNames = ref(true)
const showPlaces = ref(false)
const politicalBorders = ref(true)
const politicalNames = ref(true)
const showFlags = ref(localStorage.getItem('worldsim.showFlags') === 'true')
const passengers = ref(localStorage.getItem('worldsim.showPassengers') === 'true')
const tab = ref<TerritoryTab>('overview')
const showBattles = ref((localStorage.getItem('worldsim.showBattles') ?? localStorage.getItem('worldsim.showConflicts')) !== 'false')
const showMilitary = ref(localStorage.getItem('worldsim.showMilitary') !== 'false')
const showStations = ref(localStorage.getItem('worldsim.showStations') === 'true')
watch(showStations, value=>localStorage.setItem('worldsim.showStations',String(value)))
const showMilitaryPorts = ref(localStorage.getItem('worldsim.showMilitaryPorts') !== 'false')
const showMilitaryAirfields = ref(localStorage.getItem('worldsim.showMilitaryAirfields') !== 'false')
const showSeaRegions = ref(false)
const selectedSea = ref<{ id: string; name: string; area: number }>()
const showAdministration = ref(true)
const selectedBattle = ref('')
const armyTarget = ref<{ countryId: string; regionId: string; name: string; journeyId?: string }>()
const armyJourneys = computed(() => world.value?.journeys.filter(item => item.countryId === armyTarget.value?.countryId &&
  item.path[item.legIndex]?.id === armyTarget.value.regionId) ?? [])
function followJourney(item: Journey) {
  const point = item.path[item.legIndex]
  if (!point) return
  showMilitary.value = true
  openArmy(item.countryId, point.id, point.name, item.id)
  centerJourney(item)
}
function centerJourney(item: Journey) {
  void nextTick(() => map.value?.focusJourney(item, modalInspector.value ? 0 : panelClose.value?.closest('aside')?.clientWidth ?? 0))
}
watch(world, (current, previous) => {
  const target = armyTarget.value
  if (!target?.journeyId || !current) return
  const journey = current.journeys.find(item => item.id === target.journeyId && item.countryId === target.countryId)
  const old = previous?.journeys.find(item => item.id === target.journeyId)
  if (journey && (old?.legIndex !== journey.legIndex || old?.legProgress !== journey.legProgress)) centerJourney(journey)
  const arrived = current.events.some(item => item.type === 'army_arrived' && item.causeId === target.journeyId)
  const point = journey?.path[journey.legIndex] ?? (arrived ? old?.destination : null)
  if (point) armyTarget.value = { countryId: target.countryId, regionId: point.id, name: point.name, journeyId: journey?.id }
  else target.journeyId = undefined
})
const armyCountries = computed(() => world.value?.militaryMarkers.filter(item =>
  item.service !== 'Summary' && !item.national && !item.approximateSite && item.personnel > 0 && item.territory.id === armyTarget.value?.regionId) ?? [])
let closingArmy = false
const battleReturn = ref<{ id: string; region: string; name: string }>()
const historicalProfile = shallowRef<TerritoryProfile>()
const historicalProfileError = ref('')
const map = ref<InstanceType<typeof MapCanvas>>()
const error = ref('')
const busy = ref(false)
const canControl = ref(false)
const balance = ref<number | null>(null)
const accountPanel = ref<InstanceType<typeof AccountPanel>>()
const loadInterventions = () => import('./InterventionPanel.vue')
const InterventionPanel = shallowRef<Awaited<ReturnType<typeof loadInterventions>>['default']>()
const interventions = ref<{ open(key?: string, counterpart?: string): void }>()
async function intervene(key?: string, counterpart?: string) {
  const target = selected.value
  try {
    InterventionPanel.value ??= (await loadInterventions()).default
    await nextTick()
    if (target === selected.value) interventions.value?.open(key, counterpart)
  } catch (reason) { report(reason) }
}
function interventionApplied() {
  void accountPanel.value?.refreshSession()
  void refresh(true)
}
const loadedAt = ref(0)
const cause = shallowRef<WorldEvent>()
const causeCard = ref<HTMLElement>()
const terminals = ref(localStorage.getItem('worldsim.showTerminals') === 'true')
const selectedTerminal = ref('')
const infrastructure = shallowRef<HistoricalInfrastructure>()
const showInfrastructure = ref(localStorage.getItem('worldsim.showInfrastructure') === 'true')
const showCivic = ref(false)
const focusedCivicIssue = ref('')
const loadingInfrastructure = ref(false)
const selectedInfrastructureId = ref('')
watch([trade, passengers, terminals, showMilitary, showBattles, showInfrastructure, showMilitaryPorts, showMilitaryAirfields, showFlags], values => {
  const keys = ['showTrade', 'showPassengers', 'showTerminals', 'showMilitary', 'showBattles', 'showInfrastructure', 'showMilitaryPorts', 'showMilitaryAirfields', 'showFlags']
  values.forEach((value, index) => localStorage.setItem('worldsim.' + keys[index], String(value)))
})
const infrastructureKinds = Object.keys(infrastructureLabels) as InfrastructureKind[]
const detailsOpen = ref(false)
const compactViewport = matchMedia('(max-width: 790px), (max-width: 1100px) and (max-height: 480px), (max-width: 980px) and (hover: none) and (pointer: coarse)')
const compactInspector = ref(compactViewport.matches)
const panelOpen = computed(() => !!armyTarget.value || detailsOpen.value)
const modalInspector = computed(() => compactInspector.value && panelOpen.value)
const countryPicker = ref<HTMLSelectElement>()
const panelClose = ref<HTMLButtonElement>()
const inspectorBody = ref<HTMLDivElement>()
const loadedTerritory = ref('')
const loadedIndicator = ref('')
let previousFocus: HTMLElement | undefined
const historyOpen = ref(false)
const controls = ref<HTMLElement>()
const dispatchButton = ref<HTMLButtonElement>()
const layers = ref<HTMLDetailsElement>()
const lowerControls = ref<HTMLElement>()
let controlsObserver: ResizeObserver | undefined

function closeDispatches() {
  historyOpen.value = false
  dispatchButton.value?.focus({ preventScroll: true })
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

const hub = new HubConnectionBuilder().withUrl('/live').withAutomaticReconnect().build()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 1 })
const dates = new Intl.DateTimeFormat('en-GB', { dateStyle: 'long', timeZone: 'UTC' })
const speeds = [[1, '1 day / min'], [6, '1 day / 10 s'], [60, '1 day / s'], [420, '7 days / s'],
  [1800, '30 days / s'], [5400, '90 days / s']] as const

const country = computed(() => world.value?.countries.find(item =>
  item.id === selected.value || item.regions.some(region => region.id === selected.value)))
const region = computed(() => country.value?.regions.find(item => item.id === selected.value && item.id !== country.value?.id))
const atlasCountries = computed(() => {
  const states = world.value?.constitution?.states ?? []
  const originals = states.length ? [...(atlas.value?.countries ?? [])] : atlas.value?.countries ?? []
  for (const state of states) {
    const owner = originals.find(c => c.id === state.parent)
    const capital = owner?.regions.find(r => r.id === state.regions[0])
    const live = world.value?.countries.find(c => c.id === state.id)
    if (!capital || !live) continue
    originals.push({ id: state.id, name: state.name, flag: state.flag, longitude: capital.longitude,
      latitude: capital.latitude, regions: [], areaKm2: live.areaKm2, population: live.presentPopulation,
      gdpPerCapita: live.gdpPerCapita })
  }
  const cessions = world.value?.administration?.filter(item => item.sovereign && item.sovereign !== item.recognizedTerritory) ?? []
  if (!cessions.length && !states.length) return originals
  const transfers = new Map(states.flatMap(s => s.regions.map(r => [r, s.id] as const)))
  for (const item of cessions) if (item.sovereign) transfers.set(item.regionId, item.sovereign)
  const acquired = originals.flatMap(owner => owner.regions.filter(region => transfers.has(region.id)))
  return originals.map(owner => ({
    ...owner,
    regions: [...owner.regions.filter(region => !transfers.has(region.id)),
      ...acquired.filter(region => transfers.get(region.id) === owner.id)],
  }))
})
const sovereignty = computed(() => {
  const transfers = new Map<string, string>()
  for (const state of world.value?.constitution?.states ?? [])
    for (const region of state.regions) transfers.set(region, state.id)
  for (const item of world.value?.administration ?? [])
    if (item.sovereign && item.sovereign !== item.recognizedTerritory) transfers.set(item.regionId, item.sovereign)
  for (const union of world.value?.constitution?.federations ?? [])
    for (const member of atlasCountries.value.filter(c => union.members.includes(c.id)))
      for (const region of member.regions) transfers.set(region.id, union.id)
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
const atlasEntry = computed(() => atlasIndex.value.get(selected.value))
const selectedFlag = computed(() => atlasEntry.value?.region?.flag || atlasEntry.value?.country.flag || country.value?.flag)
const otherTerritory = computed(() => atlas.value?.territories.find(item => item.id === selected.value))
const territory = computed(() => atlasEntry.value?.region ? region.value : region.value ?? country.value)
const journal = ref<InstanceType<typeof JournalPanel>>()
const desk = ref<InstanceType<typeof AtlasDesk>>()
const immersive = ref(false)
const maximized = ref(false)
const sheet = ref(2)
const lens = ref<Lens>('growth')
const { rows, rankings, theme, period: atlasPeriod, failed, retry, summary } = useAtlas(world, computed(()=>scenario.value?.id),date,computed(()=>country.value?.id),lens)
provide(rankingKey, rankings)
const legend = computed(()=>metric.value==='thematic' ? theme.value.legend : metrics[metric.value].legend)
const mapPalette = computed(()=>prefs.contrast ? accessible : palette)
function setLens(key:Lens) {
  lens.value=key
  level.value='country'
  chooseOverlays('none')
  basemap.value='political'
  metric.value='thematic'
}
function preset(mode:Mode) {
  chooseOverlays(mode==='trade' || mode==='energy' ? 'trade' : mode==='conflicts' ? 'military' : 'none')
  showAdministration.value=true
  showCivic.value=false
  showSeaRegions.value=false
  level.value='country'
  politicalNames.value=true
  chooseBasemap('political')
  metric.value=presets[mode] ?? 'none'
  const key = themes[mode]
  if (key) {
    setLens(key)
    if (mode==='energy') trade.value=true
  }
  if(mode==='borders') showBattles.value=true
}
function inspect(id:string,politics=false) {
  const item = atlasIndex.value.get(id)
  if (!item) return
  select(id,item.region?.name ?? item.country.name)
  if (politics) tab.value='politics'
  void nextTick(()=>map.value?.focus(id,compactInspector.value?0:inspectorBody.value?.clientWidth))
}
function toggleFocus(){
  if(!immersive.value) { closeDetails(); closeLayers(); historyOpen.value=false; armyTarget.value=undefined }
  immersive.value=!immersive.value
}
let swipe: Touch | undefined
function startSwipe(e:TouchEvent){ swipe=e.touches[0] }
function endSwipe(e:TouchEvent){
  const to = e.changedTouches[0]
  if (!swipe || !to || !compactInspector.value) return
  const dx = to.clientX-swipe.clientX, dy=to.clientY-swipe.clientY
  swipe=undefined
  if (Math.abs(dy)>50 && Math.abs(dx)<Math.abs(dy)) sheet.value=Math.min(2,Math.max(0,sheet.value-Math.sign(dy)))
  else if(Math.abs(dx)>65) {
    const next = territoryTabs.value[territoryTabs.value.indexOf(tab.value)-Math.sign(dx)]
    if (next) tab.value=next
  }
}
watch(selected,id=>{ sheet.value=2; if(id) immersive.value=false })
// Flags mirror Layers in LiveViews. Request details only for the open panel or visible overlays.
const viewLayers = computed(() =>
  (tab.value === 'food' ? 1 : 0) |
  (passengers.value || tab.value === 'tourism' ? 2 : 0) |
  (tab.value === 'services' ? 4 : 0) |
  (terminals.value || tab.value === 'terminals' || !!selectedInfrastructureId.value ? 8 : 0) |
  (showMilitary.value || showStations.value || showMilitaryPorts.value || showMilitaryAirfields.value ||
    tab.value === 'military' || selectedSea.value ? 16 : 0))
const mapZoom = ref(0)
const overview = computed(() => scenario.value?.map === 'earth' && mapZoom.value < 3.5 &&
  !armyTarget.value && !showSeaRegions.value && !selectedSea.value && !!(viewLayers.value & 16))
const regional = computed(() => level.value === 'region' || (level.value === 'auto' && mapZoom.value >= 4.5))
const regionMetric = computed(() => regional.value && metric.value !== 'none' && !nationalMetric(metric.value) ? metric.value : '')
const infrastructureSites = computed(() => showInfrastructure.value && scenario.value?.hasHistoricalInfrastructure
  ? infrastructure.value?.sites ?? [] : [])
const infrastructureGroups = computed(() => infrastructureKinds.map(kind => ({
  kind,
  sites: infrastructureSites.value.filter(site => site.kind === kind).sort((a, b) => a.name.localeCompare(b.name, 'en')),
})))
const selectedInfrastructure = computed(() =>
  infrastructureSites.value.find(site => site.id === selectedInfrastructureId.value))
// A historical site and a regional model terminal are distinct records.
const nearbyTerminal = computed(() => {
  const site = selectedInfrastructure.value
  if (site?.kind !== 'port') return
  const distance = (t: { longitude:number; latitude:number }) => Math.hypot(
    (t.longitude-site.longitude)*Math.cos(site.latitude*Math.PI/180),t.latitude-site.latitude)*111
  return world.value?.civilTransport?.terminals.map(row=>row.terminal)
    .filter(t=>t.mode==='port' && distance(t)<250).sort((a,b)=>distance(a)-distance(b))[0]
})
const foodMarketRegions = computed(() => (region.value ? [region.value] : country.value?.regions ?? [])
  .filter(item => item.inFoodMarket))
const territoryTabs = computed<TerritoryTab[]>(() => [
  'overview', 'economy', 'energy', 'tax',
  ...(scenario.value?.hasHistoricalProfile ? ['profile'] as const : []),
  ...(country.value?.institutions ? ['politics'] as const : []),
  ...(scenario.value?.hasSecurity ? ['diplomacy', 'military'] as const : []),
  ...(foodMarketRegions.value.length || region.value?.accounts?.food ? ['food'] as const : []),
  ...(scenario.value?.hasTourism ? ['tourism'] as const : []),
  ...(scenario.value?.hasPublicServices ? ['services'] as const : []),
  ...(country.value?.progress ? ['development'] as const : []),
  ...(country.value?.regions.some(r => r.transport) ? ['transport'] as const : []),
  ...(scenario.value?.hasCivilTransport ? ['terminals'] as const : []),
  ...(country.value?.safety ? ['safety'] as const : []),
])
const regionalControl = computed(() => {
  const id = region.value?.id
  if (!id) return undefined
  const label = (id: string) => atlasIndex.value.get(id)?.country.name ?? id
  const occupation = world.value?.occupations.find(item => item.regionId === id)
  if (occupation) return { type: 'Military occupation' as const, authority: label(occupation.controller) }
  const administration = world.value?.administration.find(item =>
    item.regionId === id && item.administrator !== (item.sovereign ?? item.recognizedTerritory))
  const cession = world.value?.administration.find(item => item.regionId === id && item.sovereign && item.sovereign !== item.recognizedTerritory)
  if (cession?.sovereign && !administration) return { type: 'Territorial transfer' as const,
    authority: label(cession.sovereign) + ' · since ' + displayDate(cession.effectiveOn) }
  if (administration) return { type: 'Civil administration' as const, authority: label(administration.administrator) }
  return undefined
})
const isLive = computed(() => !!world.value && !date.value)
const powerCarrier = ref(-1)
watch([selected, tab], () => { powerCarrier.value = -1 })
const powerRoutes = computed(() => {
  const target = country.value
  const p = target?.energy.physical
  if (!target || !p || tab.value !== 'energy') return world.value?.energyRoutes ?? []
  const endpoints = new Map(atlasCountries.value.map(c => [c.id, c]))
  if (powerCarrier.value === -2) return (p.lines ?? []).flatMap(line => {
    const from = endpoints.get(line.a), to = endpoints.get(line.b)
    if (!from || !to) return []
    return [{from,to,delivered:line.used,contracted:line.capacity,infrastructure:true,
      mode:line.carrier===4 ? 'grid' : line.carrier===1 ? 'gas pipeline' : 'oil pipeline'}]
  })
  const sales = target.energy.sales ?? []
  return [...p.purchases.map(flow => ({ buyer:target.id,flow })), ...sales].flatMap(({buyer, flow}) => {
    if (powerCarrier.value >= 0 && flow.carrier !== powerCarrier.value) return []
    const path = [flow.supplier,...(flow.via ?? (flow.transit ? [flow.transit] : [])),buyer]
    return path.slice(1).flatMap((id,i) => {
      const from = endpoints.get(path[i]!), to = endpoints.get(id)
      return from && to ? [{from,to,delivered:flow.volume,contracted:flow.capacity,mode:flow.mode}] : []
    })
  })
})
function showPowerRoutes(k:number) {
  powerCarrier.value = k
  trade.value = true
}
const territoryRoutes = computed(() => world.value?.energyRoutes.filter(route =>
  country.value?.regions.some(item => (!region.value || item.id === region.value.id) &&
    (item.id === route.from.id || item.id === route.to.id))) ?? [])

function percent(num: number) { return numbers.format(num * 100) + '%' }
function displayDate(value: string) { return (prefs.language==='cs' ? new Intl.DateTimeFormat('cs', { dateStyle:'long',timeZone:'UTC' }) : dates).format(new Date(value + 'T00:00:00Z')) }
function dispatchLocation(id: string) {
  const entry = atlasIndex.value.get(id)
  return entry?.region?.name ?? entry?.country.name ?? id
}
function path(id: string) { return '/' + encodeURIComponent(id) }
function report(reason: unknown) { error.value = reason instanceof Error ? reason.message : String(reason) }

let activeRequest: AbortController | undefined
let frame: Frame | undefined
// Revalidate even cached panels against the server. Keep only a few lightweight
// projections of this revision, so revisiting a country often needs just a 304.
const recent = new Map<string, Frame>()
let trailing: ReturnType<typeof setTimeout> | undefined
let lastProbe = 0
let subscribed = false

async function subscribe() {
  subscribed = false
  if (stopped || hub.state !== HubConnectionState.Connected) return
  const id = scenario.value?.id ?? null
  try {
    await hub.invoke('Watch', id)
    if (stopped || id !== scenario.value?.id) return
    subscribed = true
    // Close the gap between the initial request and joining the live group.
    lastProbe = -Infinity
    if (frame?.token) void probe()
  } catch {
    // The short polling interval remains active until the next successful join.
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
  if (!frame?.token || error.value) return refresh()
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
  if (!document.hidden && !date.value) void refresh(true)
}

async function refresh(force = false) {
  const id = scenario.value?.id
  const at = date.value
  const territoryId = selected.value
  const layers = viewLayers.value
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
    const parameters = new URLSearchParams()
    if (at) parameters.set('date', at)
    if (territoryId) parameters.set('territory', territoryId)
    parameters.set('layers',String(layers))
    if (indicator) parameters.set('metric',indicator)
    if (compact) parameters.set('overview','true')
    const url = path(id) + '?' + parameters
    const result = await readView(url, recent.get(url) ?? frame, controller.signal)
    const next = result.world
    if (stopped || controller.signal.aborted || id !== scenario.value?.id || at !== date.value ||
        territoryId !== selected.value || layers !== viewLayers.value || indicator !== regionMetric.value || compact !== overview.value) return
    if (result === frame) { error.value = ''; return }
    if (frame?.world.revision !== next.revision || frame.world.branchId !== next.branchId ||
        frame.world.date !== next.date || frame.world.historical !== next.historical) recent.clear()
    if (result.token && !(layers & 15) && !indicator && (compact || !layers)) {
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
    if (refreshHistory) {
      const timeline = await request<string[]>(path(id) + '/history')
      if (id !== scenario.value?.id || at !== date.value) return
      savedDates.value = timeline
    }
    error.value = ''
  } catch (reason) {
    if (!controller.signal.aborted && id === scenario.value?.id && at === date.value) report(reason)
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
  if(metric.value==='thematic') metric.value='none'
  const previousMap = scenario.value?.map
  infrastructure.value = undefined
  loadingInfrastructure.value = false
  scenario.value = scenarios.value.find(item => item.id === id)
  void subscribe()
  if (scenario.value && scenario.value.map !== previousMap) {
    mapZoom.value = 0
    atlas.value = undefined
    void loadAtlas(scenario.value.map)
  }
  recent.clear()
  frame = undefined
  world.value = undefined
  savedDates.value = []
  date.value = ''
  physicalLayer.value = ''
  if (scenario.value?.map === 'fiction') basemap.value = 'political'
  if (!metricAvailable(metric.value)) metric.value = 'none'
  select('', '')
  void refresh(true)
}

function chooseBasemap(mode: Basemap) {
  basemap.value = mode
  if (mode === 'political') {
    physicalLayer.value = ''
  }
}

function choosePhysicalLayer(layer: PhysicalLayer | '') {
  physicalLayer.value = layer
  if (layer) {
    basemap.value = 'physical'
  }
}

function metricAvailable(key: Metric) {
  if (key === 'migration') return !!scenario.value?.hasMigration
  if (key === 'crimeRate') return !!scenario.value?.hasPublicSafety
  if (key.startsWith('tourism')) return !!scenario.value?.hasTourism
  if (key === 'educationCoverage' || key === 'healthcareCoverage') return !!scenario.value?.hasPublicServices
  return true
}

function selectPassengerDestination(id: string, name: string) {
  select(id, name)
  tab.value = 'tourism'
}

function selectCivicIssue(id: string, regionId: string, name: string) {
  select(regionId, name)
  focusedCivicIssue.value = id
  tab.value = 'safety'
}

function selectTerminal(id: string, regionId: string) {
  const target = atlasIndex.value.get(regionId)?.region ?? world.value?.countries.flatMap(item => item.regions).find(item => item.id === regionId)
  if (!target) return
  select(target.id, target.name)
  selectedTerminal.value = id
  tab.value = 'terminals'
}

function toggleInfrastructure() {
  showInfrastructure.value = !showInfrastructure.value
  if (!showInfrastructure.value) {
    selectedInfrastructureId.value = ''
    return
  }
}

watch([showInfrastructure, () => scenario.value?.id], async ([show, id]) => {
  if (!show || !id || !scenario.value?.hasHistoricalInfrastructure || infrastructure.value || loadingInfrastructure.value) return
  loadingInfrastructure.value = true
  try {
    const data = await loadInfrastructure(id)
    if (scenario.value?.id === id) infrastructure.value = data
  } catch (reason) {
    if (scenario.value?.id === id) {
      showInfrastructure.value = false
      report(reason)
    }
  } finally {
    if (scenario.value?.id === id) loadingInfrastructure.value = false
  }
}, { immediate: true })

function chooseOverlays(preset: 'trade' | 'military' | 'all' | 'none') {
  trade.value = preset === 'trade' || preset === 'all'
  passengers.value = preset === 'all'
  terminals.value = trade.value
  showMilitary.value = preset === 'military' || preset === 'all'
  showBattles.value = showMilitary.value
  showStations.value = showMilitary.value
  showMilitaryPorts.value = showMilitary.value
  showMilitaryAirfields.value = showMilitary.value
  showInfrastructure.value = trade.value
  if (!showInfrastructure.value) selectedInfrastructureId.value = ''
}

function selectInfrastructure(id: string) {
  selectedInfrastructureId.value = id
  if (!selectedInfrastructure.value) return
  armyTarget.value = undefined
  cause.value = undefined
  detailsOpen.value = !!id
}

function select(id: string, name: string, focus = false) {
  selectedSea.value = undefined
  armyTarget.value = undefined
  battleReturn.value = undefined
  focusedCivicIssue.value = ''
  selected.value = id
  selectedTerminal.value = ''
  selectedInfrastructureId.value = ''
  selectedName.value = name
  cause.value = undefined
  tab.value = 'overview'
  detailsOpen.value = !!id
  if (focus) map.value?.focus(id)
}

function selectSeaRegion(id: string, name: string, area: number) {
  selectedSea.value = { id, name, area }
  const fleet = world.value?.militaryMarkers.find(item => item.service !== 'Summary' && !item.national && item.territory.id === id)
  if (fleet) openArmy(fleet.countryId, id, name)
}

function chooseAtlasCountry(id: string) {
  id = world.value?.constitution?.federations.find(f => f.id === id)?.chair ?? id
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

function openBattleParticipant(id: string, name: string) {
  const previous = { id: selectedBattle.value, region: selected.value, name: selectedName.value }
  select(id, name)
  battleReturn.value = previous
}

function returnToBattle() {
  const target = battleReturn.value
  if (target) openBattle(target.id, target.region, target.name)
}

function openDiplomacy(id: string, name: string) {
  select(id, name)
  tab.value = 'diplomacy'
}

function openMilitary(id: string, name: string) {
  select(id, name)
  tab.value = 'military'
}

function openArmy(countryId: string, regionId: string, name: string, journeyId?: string) {
  armyTarget.value = { countryId, regionId, name, journeyId }
  void nextTick(() => panelClose.value?.focus({ preventScroll: true }))
}

function closeArmy() {
  const regionId = armyTarget.value?.regionId
  closingArmy = true
  armyTarget.value = undefined
  void nextTick(() => {
    closingArmy = false
    if (modalInspector.value) panelClose.value?.focus({ preventScroll: true })
    else if (!regionId || !map.value?.focusArmyMarker(regionId)) countryPicker.value?.focus({ preventScroll: true })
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

function closeDetails() {
  const restoreFocus = !modalInspector.value
  select('', '')
  if (restoreFocus) countryPicker.value?.focus({ preventScroll: true })
}

function locateTerritory() {
  const width = modalInspector.value ? 0 : panelClose.value?.closest('aside')?.clientWidth ?? 0
  map.value?.focus(selected.value, width)
  if (layers.value) layers.value.open = false
  historyOpen.value = false
  if (modalInspector.value) closeDetails()
}

function resetAtlas() {
  select('', '')
  map.value?.home()
}

async function loadAtlas(map: Scenario['map']) {
  try {
    const response = await fetch(mapAsset(map === 'fiction' ? 'fiction/atlas.json' : 'atlas.json'))
    if (!response.ok) throw new Error('The atlas directory could not be loaded.')
    const directory = await response.json() as AtlasDirectory
    if (scenario.value?.map === map) atlas.value = directory
  } catch (reason) {
    report(reason)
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

function openNews(entry: WorldEvent) {
  const owner = world.value?.countries.find(item => item.id === entry.countryId)
  const affected = entry.regionId ? atlasIndex.value.get(entry.regionId)?.region
    ?? owner?.regions.find(item => item.id === entry.regionId) : undefined
  if (affected) select(affected.id, affected.name, true)
  else if (owner) select(owner.id, owner.name, true)
  cause.value = entry
}

function keyboard(event: KeyboardEvent) {
  if (event.target instanceof Element && event.target.closest('dialog')) return
  if (event.key==='Escape' && immersive.value) { toggleFocus(); return }
  if (!modalInspector.value && (event.ctrlKey || event.metaKey) && event.key.toLowerCase()==='k') {
    event.preventDefault()
    desk.value?.open('search')
    return
  }
  if (event.key === 'Escape' && !modalInspector.value) {
    if (layers.value?.open) return closeLayers()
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

function updateInspectorLayout(event: MediaQueryListEvent) {
  compactInspector.value = event.matches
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
watch([selected, tab, selectedInfrastructureId, () => armyTarget.value?.regionId], () => inspectorBody.value?.scrollTo(0, 0), { flush: 'post' })
watch(territoryTabs, available => {
  if (tab.value !== 'battle' && !available.includes(tab.value)) tab.value = 'overview'
})
watch(cause, entry => {
  if (!entry || !causeCard.value) return
  causeCard.value.scrollIntoView({ block: 'nearest' })
  causeCard.value.focus({ preventScroll: true })
}, { flush: 'post' })
watch(date, () => {
  cause.value = undefined
  void refresh(true)
})
watch([selected, viewLayers, regionMetric, overview], () => { void refresh(true) })
const needsHistoricalProfile = computed(() => tab.value === 'profile' || tab.value === 'economy' || tab.value === 'diplomacy' && !region.value)
watch([() => scenario.value?.id, selected, date, needsHistoricalProfile, () => world.value?.date], async ([id, territoryId, at, active], previous, onCleanup) => {
  const [previousId, previousTerritory, previousDate] = previous ?? []
  if (id !== previousId || territoryId !== previousTerritory || at !== previousDate) historicalProfile.value = undefined
  if (!id || !scenario.value?.hasHistoricalProfile || !territoryId || !active) return
  const controller = new AbortController()
  onCleanup(() => controller.abort())
  const parameters = new URLSearchParams({ territory: territoryId })
  if (at) parameters.set('date', at)
  historicalProfileError.value = ''
  try {
    historicalProfile.value = await request<TerritoryProfile>(path(id) + '/profile?' + parameters, { signal: controller.signal })
  } catch (reason) {
    if (!controller.signal.aborted) historicalProfileError.value = reason instanceof Error ? reason.message : String(reason)
  }
})
watch(metric, active => {
  if (active !== 'none' && basemap.value === 'political' && scenario.value?.map === 'earth') basemap.value = 'combined'
})

onMounted(async () => {
  // Leave room for both control bars when labels wrap or the archive opens.
  controlsObserver = new ResizeObserver(entries => {
    const shell = controls.value?.parentElement
    for (const { target } of entries) {
      const bounds = target.getBoundingClientRect()
      if (target === controls.value) shell?.style.setProperty('--toolbar-top', Math.ceil(bounds.bottom + 8) + 'px')
      if (target === lowerControls.value) shell?.style.setProperty('--lower-height', Math.ceil(bounds.height) + 'px')
    }
  })
  if (controls.value) controlsObserver.observe(controls.value)
  if (lowerControls.value) controlsObserver.observe(lowerControls.value)
  compactViewport.addEventListener('change', updateInspectorLayout)
  document.addEventListener('keydown', keyboard)
  document.addEventListener('visibilitychange',resume)
  fallback = setInterval(() => void probe(),2500)
  hub.on('updated', (id: string) => {
    if (id === scenario.value?.id) schedule()
  })
  hub.onreconnected(() => { void subscribe() })
  try {
    const available = await request<Scenario[]>('')
    if (stopped) return
    scenarios.value = available
    if (available[0]) switchScenario(available[0].id)
    await hub.start().catch(() => undefined)
    if (stopped) await hub.stop()
    else await subscribe()
  } catch (reason) {
    report(reason)
  }
})

onUnmounted(() => {
  stopped = true
  controlsObserver?.disconnect()
  clearInterval(fallback)
  document.removeEventListener('visibilitychange',resume)
  clearTimeout(trailing)
  activeRequest?.abort()
  compactViewport.removeEventListener('change', updateInspectorLayout)
  document.removeEventListener('keydown', keyboard)
  void hub.stop()
})
</script>

<template>
  <div class="shell" :style="!compactInspector && panelOpen ? { '--inspector-width': maximized ? 'calc(100vw - 24px)' : prefs.panel+'vw' } : {}" :class="{ immersive, 'inspector-open': panelOpen, 'inspector-modal': modalInspector, archived: !!date }">
    <div ref="controls" class="top-controls">
      <header class="masthead" :inert="modalInspector || undefined">
        <div class="identity">
          <span class="brand-mark" aria-hidden="true">◎</span>
          <h1>Geopolitician</h1>
        </div>
        <label v-if="scenarios.length > 1" class="scenario-picker">
          <span>Scenario</span>
          <select aria-label="Scenario" :value="scenario?.id" @change="switchScenario(($event.target as HTMLSelectElement).value)">
            <option v-for="item in scenarios" :key="item.id" :value="item.id">{{ item.name }}</option>
          </select>
        </label>
        <select
          v-if="atlas" ref="countryPicker" class="country-picker" aria-label="Explore country" :value="atlasEntry?.country.id ?? otherTerritory?.id ?? ''"
          @change="chooseAtlasCountry(($event.target as HTMLSelectElement).value)"
        >
          <option value="">Find a territory</option>
          <optgroup v-if="world?.constitution?.federations.length" label="Federations">
            <option v-for="f in world.constitution.federations" :key="f.id" :value="f.id">{{ f.name }} · Presidency</option>
          </optgroup>
          <option v-for="item in atlasCountries" :key="item.id" :value="item.id">{{ displayCountry(item) }}</option>
          <optgroup v-if="atlas.territories.length" label="Geographic areas">
            <option v-for="item in atlas.territories" :key="item.id" :value="item.id">{{ item.name }}</option>
          </optgroup>
        </select>
      </header>
      <section class="clock" aria-label="Simulation clock" :inert="modalInspector || undefined">
        <div class="clock-date">
          <span class="eyebrow">{{ date ? 'Archived snapshot' : world?.paused ? 'World paused' : 'Simulation date' }}</span>
          <strong data-testid="simulation-date">{{ world ? displayDate(world.date) : 'Loading world…' }}</strong>
        </div>
        <div v-if="canControl" class="clock-actions">
          <button class="primary" :title="world?.paused ? 'Play (Space)' : 'Pause (Space)'" :disabled="!isLive || busy" @click="command(world?.paused ? 'play' : 'pause')">
            <span aria-hidden="true" :class="world?.paused ? 'play-icon' : 'pause-icon'" /> {{ world?.paused ? 'Play' : 'Pause' }}
          </button>
          <button :disabled="!isLive || !world?.paused || busy" @click="command('step')">+1 day</button>
          <button :disabled="!isLive || !world?.paused || busy" @click="command('month')">Next month</button>
          <select
            aria-label="Simulation speed" :value="world?.speed" :disabled="!isLive || busy"
            @change="command('speed', Number(($event.target as HTMLSelectElement).value))"
          >
            <option v-for="[value, label] in speeds" :key="value" :value="value">{{ label }}</option>
          </select>
        </div>
        <ClockProgress v-if="world" :world="world" :loaded-at="loadedAt" />
        <AccountPanel ref="accountPanel" @balance="balance = $event" @administrator="canControl = $event" />
      </section>
    </div>

    <main>
      <p v-if="error" class="error" role="alert">{{ error }}</p>

      <div class="workspace">
        <section class="atlas" aria-label="World atlas" :inert="modalInspector || undefined">
          <AtlasDesk
            v-if="world && scenario" ref="desk" :key="scenario.id" :world="world" :scenario="scenario"
            :rows="rows" :summary="summary" :atlas="atlasCountries" :dates="savedDates" :snapshot="date" :admin="canControl" :failed="failed" :immersive="immersive" :blocked="modalInspector"
            @inspect="inspect" @story="openNews" @preset="preset" @metric="metric=$event" @pause="command('pause')" @archive="date=$event" @retry="retry++"
            @ranks="journal?.ranks($event)" @journal="journal?.show($event)" @trace="journal?.chainOf($event)" @expand="toggleFocus"
            @place="(x,y)=>{ closeDetails(); showPlaces=true; map?.place(x,y) }"
            @site="(site,sites)=>{ infrastructure={referenceYear:2000,sites};showInfrastructure=true;selectInfrastructure(site.id) }"
          />
          <MapCanvas
            v-if="scenario" :key="scenario.id"
            ref="map" :theme="metric==='thematic' ? theme : undefined" :rows="rows" :scenario="scenario"
            :countries="world?.countries ?? []" :region-values="loadedIndicator === regionMetric ? world?.regionValues : undefined" :atlas-countries="atlasCountries" :basemap="basemap" :physical-layer="physicalLayer" :metric="metric" :level="level"
            :selected="selected" :opacity="opacity" :routes="powerRoutes" :trade="trade" :passenger-routes="world?.passengerRoutes ?? []"
            :show-passengers="passengers" :civil-transport="world?.civilTransport ?? null" :show-terminals="terminals"
            :infrastructure-sites="infrastructureSites" :focused-infrastructure="selectedInfrastructure"
            :rivers="rivers" :lakes="lakes" :landscape-names="landscapeNames" :show-places="showPlaces"
            :political-borders="politicalBorders" :political-names="politicalNames" :show-flags="showFlags" :animate-traffic="!prefs.saver && !prefs.reduced && isLive && !!world && !world.paused"
            :civic-markers="world?.civicMarkers ?? []" :show-civic="showCivic"
            :battle-markers="world?.battleMarkers ?? []" :show-battles="showBattles"
            :journeys="world?.journeys ?? []" :active-journey="armyTarget?.journeyId" :military-markers="world?.militaryMarkers ?? []"
            :show-stations="showStations" :show-military="showMilitary" :show-military-ports="showMilitaryPorts"
            :show-military-airfields="showMilitaryAirfields" :show-sea-regions="showSeaRegions"
            :administration-regions="showAdministration ? world?.administration?.filter(item => item.administrator !== item.recognizedTerritory).map(item => item.regionId) ?? [] : []"
            :occupations="showAdministration ? world?.occupations ?? [] : []"
            :contested-regions="showAdministration ? world?.contestedControl?.map(item => item.regionId) ?? [] : []"
            :cessions="sovereignty" :constitution="world?.constitution"
            :nuclear-reserves="showMilitary ? world?.nuclearReserves ?? [] : []"
            @journey="followJourney"
            @zoom="mapZoom = $event" @select="select" @sea="selectSeaRegion" @battle="openBattle" @military="openMilitary" @army="openArmy"
            @passenger="selectPassengerDestination" @terminal="selectTerminal" @infrastructure="selectInfrastructure" @civic="selectCivicIssue"
          />
          <div class="map-toolbar">
            <div class="segmented" aria-label="Map basemap">
              <button
                v-for="mode in (['political', 'physical', 'combined'] as const)" :key="mode"
                :aria-pressed="basemap === mode" :disabled="scenario?.map === 'fiction' && mode !== 'political'"
                @click="chooseBasemap(mode)"
              >{{ mode.charAt(0).toUpperCase() + mode.slice(1) }}</button>
            </div>
            <select v-model="metric" aria-label="Map indicator">
              <option
                v-for="(entry, key) in metrics" v-show="key!=='thematic' || metric==='thematic'" :key="key"
                :value="key" :disabled="!metricAvailable(key) || key==='thematic' && metric!=='thematic'"
              >{{ key==='thematic' ? theme.label : t(entry.label) }}</option>
            </select>
            <select v-model="level" aria-label="Territory level">
              <option value="auto">Auto level</option><option value="country">Countries</option><option value="region">Regions</option>
            </select>
            <details ref="layers" class="map-layers">
              <summary>Map layers</summary>
              <div class="map-layer-options">
                <select
                  v-if="scenario?.hasPhysicalAtlas" class="infrastructure-picker"
                  aria-label="Physical layer" :value="physicalLayer"
                  @change="choosePhysicalLayer(($event.target as HTMLSelectElement).value as PhysicalLayer | '')"
                >
                  <option value="">Physical relief</option>
                  <option v-for="(layer, id) in physicalLayers" :key="id" :value="id">{{ layer.label }}</option>
                </select>
                <label v-if="scenario?.map === 'earth'"><input v-model="rivers" type="checkbox"> Rivers</label>
                <label v-if="scenario?.map === 'earth'"><input v-model="lakes" type="checkbox"> Lakes</label>
                <label v-if="scenario?.map === 'earth' && basemap !== 'political'"><input v-model="landscapeNames" type="checkbox"> Landscape names</label>
                <label v-if="scenario?.map === 'earth'"><input v-model="showPlaces" type="checkbox"> Settlements</label>
                <label v-if="scenario?.map === 'earth' && basemap === 'physical'"><input v-model="politicalBorders" type="checkbox"> Political borders</label>
                <label v-if="scenario?.map === 'earth'"><input v-model="politicalNames" type="checkbox"> Political names</label>
                <label v-if="scenario?.map === 'earth'"><input v-model="showFlags" type="checkbox"> Flags</label>
                <fieldset class="overlay-presets">
                  <legend>Movement and infrastructure</legend>
                  <button type="button" @click="chooseOverlays('trade')">Trade</button>
                  <button type="button" @click="chooseOverlays('military')">Armies</button>
                  <button type="button" @click="chooseOverlays('all')">All</button>
                  <button type="button" @click="chooseOverlays('none')">Hide overlays</button>
                </fieldset>
                <label><input v-model="trade" type="checkbox"> Energy links</label>
                <label v-if="scenario?.hasPublicSafety"><input v-model="showCivic" type="checkbox"> Civic life</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showBattles" type="checkbox"> Active battles</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showMilitary" type="checkbox"> Military</label>
                <p v-if="showMilitary && world?.journeys.length" class="map-layer-hint">
                  {{ world.journeys.length }} journeys · Solid lines show travel so far. Dashes show the current route.
                </p>
                <p v-if="showMilitary && scenario?.map === 'earth'" class="map-layer-hint">
                  Flag badges show national personnel totals. Zoom in or select a country for regional detail.
                </p>
                <label v-if="scenario?.hasSeaRegions"><input v-model="showSeaRegions" type="checkbox"> Sea regions</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showStations" type="checkbox"> Regional bases</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showMilitaryPorts" type="checkbox"> Military ports</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showMilitaryAirfields" type="checkbox"> Military airfields</label>
                <label v-if="world?.administration?.length || world?.occupations?.length || world?.contestedControl?.length"><input v-model="showAdministration" type="checkbox"> Territorial control and administration</label>
                <label v-if="scenario?.hasTourism"><input v-model="passengers" type="checkbox"> Passenger links</label>
                <label v-if="scenario?.hasCivilTransport"><input v-model="terminals" type="checkbox"> Civil terminals</label>
                <label v-if="scenario?.hasHistoricalInfrastructure">
                  <input type="checkbox" :checked="showInfrastructure" :disabled="loadingInfrastructure" @change="toggleInfrastructure">
                  Infrastructure
                </label>
                <select
                  v-if="infrastructureSites.length" class="infrastructure-picker"
                  aria-label="Find infrastructure" :value="selectedInfrastructureId"
                  @change="selectInfrastructure(($event.target as HTMLSelectElement).value)"
                >
                  <option value="">Find a site</option>
                  <optgroup v-for="group in infrastructureGroups" :key="group.kind" :label="infrastructureLabels[group.kind]">
                    <option v-for="site in group.sites" :key="site.id" :value="site.id">
                      {{ site.name }}
                    </option>
                  </optgroup>
                </select>
                <p v-if="showInfrastructure" class="map-layer-hint">Zoom in to see sites.</p>
              </div>
            </details>
          </div>
          <div class="map-tools">
            <button aria-label="Reset world view" title="Reset world view" @click="resetAtlas">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
                <circle cx="12" cy="12" r="9" /><ellipse cx="12" cy="12" rx="4" ry="9" /><path d="M3 12h18" />
              </svg>
            </button>
          </div>
          <div class="map-footer">
            <label v-if="basemap === 'combined'" class="opacity">Overlay opacity
              <input v-model.number="opacity" type="range" min="0.15" max="0.9" step="0.01">
            </label>
            <span v-if="showSeaRegions && selectedSea">{{ selectedSea.name }} · {{ numbers.format(Math.round(selectedSea.area)) }} km²</span>
            <div v-if="showAdministration && world?.occupations?.length" class="legend">Striped regions indicate military occupation</div>
            <div v-if="showAdministration && world?.contestedControl?.length" class="legend">Dashed amber borders indicate contested control</div>
            <div v-if="physicalLayer" class="legend" :aria-label="physicalLayers[physicalLayer].label">
              <div v-for="(color, label) in physicalLayers[physicalLayer].colors" :key="label"><i :style="{ background: color }" />{{ label }}</div>
            </div>
            <div v-if="basemap !== 'political' && (rivers || lakes)" class="legend" aria-label="Water">
              <div v-if="rivers"><i :style="{ background: waterColors.rivers }" />Rivers</div>
              <div v-if="lakes"><i :style="{ background: waterColors.lakes }" />Lakes</div>
            </div>
            <div v-if="metric !== 'none'" class="legend">
              <div v-for="(label, index) in legend" :key="label"><i :style="{ background: mapPalette[index] }" />{{ label }}</div>
              <div><i class="missing" />Data unavailable</div>
            </div>
          </div>
        </section>

        <aside
          v-if="armyTarget && scenario && world" key="army-panel" class="inspector" aria-labelledby="army-title"
          :role="modalInspector ? 'dialog' : undefined" :aria-modal="modalInspector || undefined"
          @keydown.esc.stop="closeArmy"
        >
          <button ref="panelClose" type="button" class="panel-close" aria-label="Close army panel" @click="closeArmy">×</button>
          <div class="inspector-content">
            <header class="inspector-header">
              <div class="inspector-heading">
                <div class="territory-title"><h2 id="army-title">Army · {{ armyTarget.name }}</h2></div>
                <div class="inspector-meta"><time :datetime="world.date">{{ displayDate(world.date) }}</time></div>
              </div>
            </header>
            <div ref="inspectorBody" class="inspector-body">
              <div v-if="canControl && isLive" class="army-clock">
                <button v-if="!world.paused" type="button" :disabled="busy" @click="command('pause')">Pause world</button>
                <button v-else type="button" :disabled="busy" @click="command('step')">Advance one day</button>
              </div>
              <label v-if="armyCountries.length > 1 || (armyCountries.length === 1 && armyCountries[0]?.countryId !== armyTarget.countryId)" class="army-country-picker">
                Army by country
                <select v-model="armyTarget.countryId">
                  <option v-for="entry in armyCountries" :key="entry.countryId" :value="entry.countryId">{{ entry.country }}</option>
                </select>
              </label>
              <JourneyList :items="armyJourneys" :active="armyTarget.journeyId" @follow="followJourney" />
              <ArmyPanel
                :key="armyTarget.countryId + '/' + armyTarget.regionId"
                :world-id="scenario.id" :country-id="armyTarget.countryId" :region-id="armyTarget.regionId"
                :archive-date="date" :revision="world.revision" :can-control="canControl" :paused="world.paused"
                @defense="openArmyDefense" @ordered="refresh(true)"
              />
            </div>
          </div>
        </aside>

        <aside
          v-else-if="detailsOpen" key="territory-panel" class="inspector" :data-sheet="sheet" aria-label="Territory details"
          :role="modalInspector ? 'dialog' : undefined" :aria-modal="modalInspector || undefined"
          @keydown.esc.stop="closeDetails"
        >
          <button ref="panelClose" class="panel-close" aria-label="Close details" @click="closeDetails">×</button>
          <section v-if="selectedInfrastructure" class="inspector-content" aria-label="Infrastructure">
            <header class="inspector-header">
              <div class="inspector-heading">
                <button class="text-button breadcrumb" @click="selectedInfrastructureId = ''">← Territory details</button>
                <div class="territory-title">
                  <div>
                    <h2>{{ selectedInfrastructure.name }}</h2>
                    <p class="inspector-meta">
                      <span>{{ infrastructureLabels[selectedInfrastructure.kind] }}</span>
                      <span>{{ selectedInfrastructure.location }}</span>
                    </p>
                  </div>
                </div>
              </div>
            </header>
            <div ref="inspectorBody" class="inspector-body">
              <button v-if="nearbyTerminal" class="overview-link" @click="selectTerminal(nearbyTerminal.id,nearbyTerminal.regionId)">
                Nearby simulated port · {{ nearbyTerminal.name }} →
              </button>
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
            <header class="inspector-header territory-header" @touchstart.passive="startSwipe" @touchend.passive="endSwipe">
              <button v-if="compactInspector" class="sheet-pull" aria-label="Change panel height" @click="sheet=(sheet+1)%3"><span /></button>
              <div class="inspector-heading">
                <button v-if="battleReturn" class="text-button breadcrumb" @click="returnToBattle">← Return to battle</button>
                <button v-if="atlasEntry?.region" class="text-button breadcrumb" @click="chooseAtlasCountry(atlasEntry.country.id)">
                  ← {{ displayCountry(atlasEntry.country) }}
                </button>
                <div class="territory-title">
                  <div
                    v-if="selectedFlag" class="flag" role="img"
                    :aria-label="(atlasEntry?.region?.flag ? atlasEntry.region.name : atlasEntry?.country.name ?? selectedName) + ' flag'"
                  >
                    <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(selectedFlag, atlasEntry?.region?.flagSprite)" width="100%" height="100%" /></svg>
                  </div>
                  <div>
                    <h2>{{ atlasEntry && !atlasEntry.region ? displayCountry(atlasEntry.country) : territory?.name ?? atlasEntry?.region?.name ?? otherTerritory?.name ?? selectedName }}</h2>
                    <p class="inspector-meta">
                      <button v-if="country && scenario?.id==='world-2000'" class="follow" aria-label="Follow country" :aria-pressed="prefs.stars.includes(country.id)" @click="star(country.id)">{{ prefs.stars.includes(country.id)?'★':'☆' }}</button>
                      <button v-if="country && scenario?.id === 'world-2000'" class="text-button intervention-open" style="color:var(--gold)" @pointerenter="preload(loadInterventions)" @pointerleave="cancelPreload" @click="intervene()">{{ balance == null || date ? 'Zásahy hráčů' : 'Změnit za kredity' }}</button>
                      <button v-if="!compactInspector" class="text-button zoom-panel" @click="maximized=!maximized">{{ t(maximized?'Restore size':'Expand') }}</button>
                      <input v-if="!compactInspector && !maximized" v-model.number="prefs.panel" type="range" min="34" max="60" aria-label="Panel width" class="panel-width">
                      <span v-if="otherTerritory">Geographic area</span>
                      <span v-else>{{ atlasEntry?.region || region ? 'First-level region' : atlasEntry?.country.administration ?? 'Country' }}</span>
                      <span v-if="world?.constitution?.states.some(s => s.id === selected)">Simulated national flag</span>
                      <time v-if="territory && world" :datetime="world.date">
                        {{ date ? 'Snapshot · ' : '' }}{{ displayDate(world.date) }}
                      </time>
                      <button v-if="atlasEntry" type="button" class="text-button locate-territory" @click="locateTerritory">Show on map</button>
                    </p>
                  </div>
                </div>
              </div>
              <label v-if="atlasEntry?.country.regions.length" class="territory-picker">
                <span>Explore region</span>
                <select
                  aria-label="Explore region" :value="atlasEntry.region?.id ?? ''"
                  @change="chooseAtlasRegion(($event.target as HTMLSelectElement).value)"
                >
                  <option value="">{{ displayCountry(atlasEntry.country) }} overview</option>
                  <option v-for="sub in atlasEntry.country.regions" :key="sub.id" :value="sub.id">{{ sub.name }}</option>
                </select>
              </label>
            </header>
            <component
              :is="InterventionPanel"
              v-if="InterventionPanel && country && scenario?.id === 'world-2000' && world" ref="interventions"
              :key="[country.id,region?.id,date].join('/')" :country="country.id" :name="country.name"
              :region="region" :world="scenario.id" :paused="world.paused" :date="date"
              :balance="balance" :admin="canControl" @applied="interventionApplied"
            />
            <TerritoryNavigation
              v-if="territory && country" :key="selected" :active="tab" :available="territoryTabs" @select="tab = $event"
            />
            <div ref="inspectorBody" class="inspector-body territory-body">
              <template v-if="territory && country">
                <h3 v-if="tab !== 'overview' && tab !== 'battle'" class="territory-topic-title">{{ territoryTabLabels[tab] }}</h3>
                <TerritoryOverview
                  v-if="tab === 'overview'" :key="selected" :country="country" :region="region"
                  :editable="balance != null && !date && scenario?.id === 'world-2000'" :migration-routes="loadedTerritory === selected && world ? world.migrationRoutes : []"
                  :population-balance="loadedTerritory === selected ? world?.populationBalance : null"
                  :displacement-routes="loadedTerritory === selected ? world?.displacementRoutes ?? [] : []"
                  :rows="rows"
                  :world="world" :constitution="world?.constitution" :control="regionalControl" @intervene="intervene($event)" @trend="journal?.trend($event)" @story="openNews" @select="tab = $event" @cause="openCause"
                />
                <template v-else-if="tab === 'profile'">
                  <TerritoryProfilePanel v-if="historicalProfile" :profile="historicalProfile" :regional="!!region" section="place" />
                  <p v-else role="status">{{ historicalProfileError || 'Loading territory profile…' }}</p>
                </template>
                <SecurityPanel
                  v-else-if="scenario?.hasSecurity && world && (tab === 'diplomacy' || tab === 'military' || tab === 'battle')"
                  :editable-opinion="balance != null && !date && scenario.id === 'world-2000'" :journeys="world.journeys"
                  :mode="tab" :location="dispatchLocation" :world-id="scenario.id"
                  :territory-id="selected" :archive-date="date" :current-date="world.date" :country-name="country.name" :revision="world.revision"
                  :paused="world.paused" :can-control="canControl" :battle-id="selectedBattle"
                  @opinion="intervene('opinion', $event)" @follow="followJourney"
                  @updated="refresh(true)" @diplomat="openDiplomacy" @battle="openBattle" @back="tab = 'diplomacy'" @economy="tab = 'economy'"
                  @country="openBattleParticipant" @military="openMilitary"
                  @army="openArmy"
                >
                  <template #treaties>
                    <TerritoryProfilePanel
                      v-if="tab === 'diplomacy' && !region && historicalProfile"
                      :profile="historicalProfile" :regional="false" section="diplomacy"
                    />
                  </template>
                </SecurityPanel>
                <PoliticsPanel
                  v-else-if="tab === 'politics' && country.institutions" :profile="country.institutions" :country="country"
                  :region="region" @cause="openCause"
                />
                <p v-else-if="tab === 'economy' && !country.usesMoney">This economy tracks food and energy in quantity units.</p>
                <EconomicPanel
                  v-else-if="tab === 'economy'" :currency="country.currency" :units-per-dollar="country.unitsPerDollar"
                  :reference-units-per-dollar="country.referenceUnitsPerDollar" :accounts="region?.accounts ?? null" :infrastructure="region?.infrastructure"
                  :damage-share="country.damageShare" :budget="country.budget" :regional="!!region"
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
                <template v-else-if="tab === 'energy'">
                  <PowerPanel
                    v-if="country.energy.origin" :energy="country.energy" :region="region?.id" :location="dispatchLocation"
                    :carrier="powerCarrier" @routes="showPowerRoutes" @map="setLens"
                  />
                  <h4 v-if="country.energy.origin">Energy contracts · model units</h4>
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
                    <div><dt>Energy stock</dt><dd>{{ numbers.format(region?.energyStock ?? country.energy.stock) }} units</dd></div>
                    <div v-if="region?.accounts?.domesticEnergyNet">
                      <dt>{{ region.accounts.domesticEnergyNet > 0 ? 'Received from other regions' : 'Sent to other regions' }}</dt>
                      <dd>{{ numbers.format(Math.abs(region.accounts.domesticEnergyNet)) }} units</dd>
                    </div>
                    <div><dt>Imports</dt><dd>{{ numbers.format(region?.energyImports ?? country.energy.imports) }} units</dd></div>
                    <div><dt>Exports</dt><dd>{{ numbers.format(region?.energyExports ?? country.energy.exports) }} units</dd></div>
                  </dl>
                  <dl v-if="territoryRoutes.length">
                    <div v-for="route in territoryRoutes" :key="route.from.id + '/' + route.to.id">
                      <dt>{{ route.from.name }} → {{ route.to.name }}</dt>
                      <dd>{{ route.delivered }} / {{ route.contracted }} units</dd>
                    </div>
                  </dl>
                </template>
                <FoodPanel
                  v-else-if="tab === 'food'" :region="region" :market="world?.foodMarket ?? null"
                  :market-regions="foodMarketRegions"
                  :partial-market="!region && foodMarketRegions.length < country.regions.length"
                  :currency="country.currency" :units-per-dollar="country.unitsPerDollar"
                  :stock="region?.foodStock ?? foodMarketRegions.reduce((sum, item) => sum + item.foodStock, 0)" @cause="openCause"
                />
                <TourismPanel
                  v-else-if="tab === 'tourism'" :region="region" :country="country"
                  :routes="world?.passengerRoutes ?? []" @cause="openCause"
                />
                <ServicesPanel
                  v-else-if="tab === 'services'" :region="region" :country="country"
                  :routes="world?.healthcareRoutes ?? []" @cause="openCause"
                />
                <DevelopmentPanel
                  v-else-if="tab === 'development' && country.progress" :report="country.progress"
                  :country="country" :region="region" :countries="world?.countries ?? []"
                />
                <TransportPanel v-else-if="tab === 'transport'" :region="region" :country="country" />
                <TerminalPanel
                  v-else-if="tab === 'terminals'" :region="region" :country="country"
                  :transport="world?.civilTransport ?? null" :selected-terminal="selectedTerminal"
                  @terminal="selectedTerminal = $event" @cause="openCause"
                />
                <PublicSafetyPanel
                  v-else-if="tab === 'safety' && country.safety" :report="country.safety"
                  :currency="country.currency" :units-per-dollar="country.unitsPerDollar" :regional="!!region" :focused-issue="focusedCivicIssue" @cause="openCause"
                />
                <template v-else-if="tab === 'tax'">
                  <p v-if="region && country.isState">Tax rates and collections for {{ country.name }}.</p>
                  <p v-if="!country.isState">State taxes do not apply.</p>
                  <dl v-else aria-label="Current taxes">
                    <div><dt>Current sales tax</dt><dd>{{ percent(country.salesTaxRate) }}</dd></div>
                    <div><dt>Current income tax</dt><dd>{{ percent(country.incomeTaxRate) }}</dd></div>
                    <div><dt>Income tax collected</dt><dd>{{ formatMoney(country.incomeTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                    <div><dt>Sales tax collected</dt><dd>{{ formatMoney(country.salesTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                    <div v-if="country.budget?.payrollContributions != null">
                      <dt>Payroll contributions</dt><dd>{{ formatMoney(country.budget.payrollContributions, country.currency, country.unitsPerDollar) }}</dd>
                    </div>
                    <div v-if="country.economyReport">
                      <dt>Business taxes and state dividends</dt>
                      <dd>{{ formatMoney(country.economyReport.treasury.receipts.total, country.currency, country.unitsPerDollar) }}</dd>
                    </div>
                    <div><dt>Budget balance</dt><dd>{{ formatMoney(country.budgetBalance, country.currency, country.unitsPerDollar) }}</dd></div>
                  </dl>
                </template>
              </template>
              <p v-else-if="!otherTerritory" class="comparison-note">Loading simulation data…</p>
              <article v-if="cause" ref="causeCard" class="cause" tabindex="-1">
                <span class="eyebrow">{{ displayDate(cause.date) }}</span>
                <h3>{{ cause.title }}</h3>
                <p>{{ cause.explanation }}</p>
                <button v-if="cause.causeId && journal" @click="journal.chainOf(cause.id)">Why did this happen?</button>
                <button v-if="cause.causeId" class="text-button" @click="openCause(cause.causeId)">Trace the cause →</button>
              </article>
            </div>
          </div>
        </aside>
      </div>

      <div ref="lowerControls" class="lower" :class="{ 'history-open': historyOpen }" :inert="modalInspector || undefined">
        <section class="timeline" aria-label="Archive">
          <button ref="dispatchButton" aria-controls="world-dispatches" :aria-expanded="historyOpen" @click="historyOpen = !historyOpen">Dispatches</button>
          <JournalPanel
            v-if="world && scenario?.id === 'world-2000'" ref="journal"
            :key="scenario.id + date" :world-id="scenario.id" :countries="world.countries" :records="world.records" :period="atlasPeriod"
            :selected="country?.id" :snapshot="date" @map="setLens" @open="openNews" @inspect="chooseAtlasCountry"
          />
          <label><span>Saved snapshot</span>
            <select v-model="date" aria-label="Saved snapshot">
              <option value="">Live view</option>
              <option v-for="item in savedDates" :key="item" :value="item">{{ displayDate(item) }}</option>
            </select>
          </label>
          <button v-if="date" @click="date = ''">Back to live</button>
        </section>
        <KeepAlive :key="scenario?.id">
          <DispatchPanel
            v-if="historyOpen" id="world-dispatches" :events="world?.events ?? []"
            :location-name="dispatchLocation" :format-date="displayDate" @open="openNews" @close="closeDispatches"
          />
        </KeepAlive>
      </div>
    </main>
  </div>
</template>
