<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { HubConnectionBuilder } from '@microsoft/signalr'
import MapCanvas from './MapCanvas.vue'
import EconomicPanel from './EconomicPanel.vue'
import FoodPanel from './FoodPanel.vue'
import TourismPanel from './TourismPanel.vue'
import ServicesPanel from './ServicesPanel.vue'
import TerminalPanel from './TerminalPanel.vue'
import PublicSafetyPanel from './PublicSafetyPanel.vue'
import PoliticsPanel from './PoliticsPanel.vue'
import TerritoryProfilePanel from './TerritoryProfilePanel.vue'
import SecurityPanel from './SecurityPanel.vue'
import ArmyPanel from './ArmyPanel.vue'
import { infrastructureLabels, request } from './api'
import type { AtlasCountry, AtlasDirectory, AtlasRegion, Command, HistoricalInfrastructure, InfrastructureKind, Scenario, TerritoryProfile, World, WorldEvent } from './api'
import { metrics, nationalMetric, palette } from './map-metrics'
import { flagAsset, mapAsset } from './map-assets'
import { formatMoney } from './money'
import type { Basemap, MapLevel, Metric } from './map-metrics'
import { physicalLayers, waterColors } from './physical-layers'
import type { PhysicalLayer } from './physical-layers'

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
const tab = ref<'overview' | 'politics' | 'economy' | 'tax' | 'energy' | 'food' | 'tourism' | 'services' | 'terminals' | 'safety' | 'profile' | 'diplomacy' | 'military' | 'battle'>('overview')
const showBattles = ref((localStorage.getItem('worldsim.showBattles') ?? localStorage.getItem('worldsim.showConflicts')) !== 'false')
const showMilitary = ref(localStorage.getItem('worldsim.showMilitary') !== 'false')
const showMilitaryPorts = ref(localStorage.getItem('worldsim.showMilitaryPorts') !== 'false')
const showMilitaryAirfields = ref(localStorage.getItem('worldsim.showMilitaryAirfields') !== 'false')
const showAdministration = ref(true)
const selectedBattle = ref('')
const armyTarget = ref<{ countryId: string; regionId: string; name: string }>()
const armyCountries = computed(() => world.value?.militaryMarkers.filter(item =>
  !item.national && !item.approximateSite && item.personnel > 0 && item.territory.id === armyTarget.value?.regionId) ?? [])
let closingArmy = false
const battleReturn = ref<{ id: string; region: string; name: string }>()
const historicalProfile = shallowRef<TerritoryProfile>()
const historicalProfileError = ref('')
const map = ref<InstanceType<typeof MapCanvas>>()
const error = ref('')
const busy = ref(false)
const loadedAt = ref(0)
const now = ref(0)
const cause = shallowRef<WorldEvent>()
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
const compactViewport = matchMedia('(max-width: 790px), (max-width: 980px) and (hover: none) and (pointer: coarse)')
const compactInspector = ref(compactViewport.matches)
const panelOpen = computed(() => !!armyTarget.value || detailsOpen.value)
const modalInspector = computed(() => compactInspector.value && panelOpen.value)
const countryPicker = ref<HTMLSelectElement>()
const panelClose = ref<HTMLButtonElement>()
const inspectorBody = ref<HTMLDivElement>()
let previousFocus: HTMLElement | undefined
const historyOpen = ref(false)
let refreshPending = false
let refreshQueued = false
let timer: ReturnType<typeof setInterval> | undefined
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
  const originals = atlas.value?.countries ?? []
  const cessions = world.value?.administration?.filter(item => item.sovereign && item.sovereign !== item.recognizedTerritory) ?? []
  if (!cessions.length) return originals
  const transfers = new Map(cessions.map(item => [item.regionId, item.sovereign]))
  const acquired = originals.flatMap(owner => owner.regions.filter(region => transfers.has(region.id)))
  return originals.map(owner => ({
    ...owner,
    regions: [...owner.regions.filter(region => !transfers.has(region.id)),
      ...acquired.filter(region => transfers.get(region.id) === owner.id)],
  }))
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
const regionalMetrics = computed(() => metric.value !== 'none' && !nationalMetric(metric.value))
const infrastructureSites = computed(() => showInfrastructure.value && scenario.value?.hasHistoricalInfrastructure
  ? infrastructure.value?.sites ?? [] : [])
const infrastructureGroups = computed(() => infrastructureKinds.map(kind => ({
  kind,
  sites: infrastructureSites.value.filter(site => site.kind === kind).sort((a, b) => a.name.localeCompare(b.name, 'en')),
})))
const selectedInfrastructure = computed(() =>
  infrastructureSites.value.find(site => site.id === selectedInfrastructureId.value))
const stats = computed(() => {
  const item = territory.value
  if (!item) return []
  return [
    { name: 'Employment', value: percent(item.employment) },
    ...(country.value?.usesMoney === false ? [] : [{ name: 'Purchasing power', value: numbers.format(item.purchasingPower) }]),
    { name: 'Satisfaction', value: numbers.format(item.satisfaction) + ' / 100' },
  ]
})
const progress = computed(() => {
  const state = world.value
  if (!state) return 0
  if (state.paused || state.historical) return state.dayProgress
  return Math.min(1, state.dayProgress + Math.max(0, now.value - loadedAt.value) * state.speed / 60000)
})
const isLive = computed(() => !!world.value && !date.value)
const rows = computed(() => world.value?.events.slice(0, 12) ?? [])
const territoryRoutes = computed(() => world.value?.energyRoutes.filter(route =>
  country.value?.regions.some(item => (!region.value || item.id === region.value.id) &&
    (item.id === route.from.id || item.id === route.to.id))) ?? [])

function percent(num: number) { return numbers.format(num * 100) + '%' }
function displayDate(value: string) { return dates.format(new Date(value + 'T00:00:00Z')) }
function path(id: string) { return '/' + encodeURIComponent(id) }
function report(reason: unknown) { error.value = reason instanceof Error ? reason.message : String(reason) }

async function refresh(force = false) {
  const id = scenario.value?.id
  const at = date.value
  const territoryId = selected.value
  const includeRegionalMetrics = regionalMetrics.value
  if (!id || stopped) return
  if (refreshPending) {
    refreshQueued ||= force
    return
  }
  refreshPending = true
  try {
    const parameters = new URLSearchParams()
    if (at) parameters.set('date', at)
    if (territoryId) parameters.set('territory', territoryId)
    if (includeRegionalMetrics) parameters.set('regionalMetrics', 'true')
    const next = await request<World>(path(id) + '?' + parameters.toString())
    if (stopped || id !== scenario.value?.id || at !== date.value ||
        territoryId !== selected.value || includeRegionalMetrics !== regionalMetrics.value) return
    const refreshHistory = !world.value || world.value.date.slice(0, 4) !== next.date.slice(0, 4) || force
    loadedAt.value = performance.now()
    world.value = next
    if (refreshHistory) {
      const timeline = await request<string[]>(path(id) + '/history')
      if (id !== scenario.value?.id || at !== date.value) return
      savedDates.value = timeline
    }
    error.value = ''
  } catch (reason) {
    if (id === scenario.value?.id && at === date.value) report(reason)
  } finally {
    refreshPending = false
    if (refreshQueued) {
      refreshQueued = false
      void refresh(true)
    }
  }
}

function switchScenario(id: string) {
  const previousMap = scenario.value?.map
  scenario.value = scenarios.value.find(item => item.id === id)
  if (scenario.value && scenario.value.map !== previousMap) {
    atlas.value = undefined
    void loadAtlas(scenario.value.map)
  }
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
  const target = world.value?.countries.flatMap(item => item.regions).find(item => item.id === regionId)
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
    infrastructure.value = await request<HistoricalInfrastructure>(path(id) + '/infrastructure')
  } catch (reason) {
    if (scenario.value?.id === id) {
      showInfrastructure.value = false
      report(reason)
    }
  } finally {
    loadingInfrastructure.value = false
  }
}, { immediate: true })

function chooseOverlays(preset: 'trade' | 'military' | 'all' | 'none') {
  trade.value = preset === 'trade' || preset === 'all'
  passengers.value = preset === 'all'
  terminals.value = trade.value
  showMilitary.value = preset === 'military' || preset === 'all'
  showBattles.value = showMilitary.value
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

function chooseAtlasCountry(id: string) {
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

function openArmy(countryId: string, regionId: string, name: string) {
  armyTarget.value = { countryId, regionId, name }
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
  if (!id || !isLive.value || busy.value) return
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
  if (!current) return
  try {
    const entry = await request<WorldEvent>(path(current) + '/event?eventId=' + encodeURIComponent(id))
    if (scenario.value?.id === current && world.value && entry.date <= world.value.date) cause.value = entry
  } catch (reason) {
    report(reason)
  }
}

function openNews(entry: WorldEvent) {
  const owner = world.value?.countries.find(item => item.id === entry.countryId)
  const affected = owner?.regions.find(item => item.id === entry.regionId)
  if (affected) select(affected.id, affected.name, true)
  else if (owner) select(owner.id, owner.name, true)
  cause.value = entry
}

function keyboard(event: KeyboardEvent) {
  if (event.key === 'Escape' && armyTarget.value) {
    closeArmy()
    return
  }
  if (modalInspector.value || event.code !== 'Space' || event.repeat || !isLive.value || !world.value) return
  if (event.target instanceof HTMLElement &&
    (event.target.closest('input, textarea, select, button, a') || event.target.isContentEditable)) return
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
watch(date, () => {
  cause.value = undefined
  void refresh(true)
})
watch([selected, regionalMetrics], () => { void refresh(true) })
watch([() => scenario.value?.id, selected, date, tab, () => world.value?.date.slice(0, 7)], async ([id, territoryId, at, active], previous, onCleanup) => {
  const [previousId, previousTerritory, previousDate] = previous ?? []
  if (id !== previousId || territoryId !== previousTerritory || at !== previousDate) historicalProfile.value = undefined
  if (!id || !scenario.value?.hasHistoricalProfile || !territoryId || active !== 'profile') return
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
  compactViewport.addEventListener('change', updateInspectorLayout)
  document.addEventListener('keydown', keyboard)
  timer = setInterval(() => { now.value = performance.now() }, 100)
  fallback = setInterval(() => { if (!date.value) void refresh() }, 2500)
  hub.on('updated', (id: string) => {
    if (id === scenario.value?.id && !date.value && performance.now() - loadedAt.value >= 650) void refresh()
  })
  hub.onreconnected(() => { if (!date.value) void refresh(true) })
  try {
    const available = await request<Scenario[]>('')
    if (stopped) return
    scenarios.value = available
    if (available[0]) switchScenario(available[0].id)
    await hub.start().catch(() => undefined)
    if (stopped) await hub.stop()
  } catch (reason) {
    report(reason)
  }
})

onUnmounted(() => {
  stopped = true
  clearInterval(timer)
  clearInterval(fallback)
  compactViewport.removeEventListener('change', updateInspectorLayout)
  document.removeEventListener('keydown', keyboard)
  void hub.stop()
})
</script>

<template>
  <div class="shell" :class="{ 'inspector-open': panelOpen, 'inspector-modal': modalInspector }">
    <header class="masthead" :inert="modalInspector || undefined">
      <div class="identity">
        <span class="brand-mark" aria-hidden="true">◎</span>
        <h1>World 2000</h1>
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
        <option v-for="item in atlasCountries" :key="item.id" :value="item.id">{{ item.name }}</option>
        <optgroup v-if="atlas.territories.length" label="Geographic areas">
          <option v-for="item in atlas.territories" :key="item.id" :value="item.id">{{ item.name }}</option>
        </optgroup>
      </select>
    </header>

    <main>
      <section class="clock" aria-label="Simulation clock" :inert="modalInspector || undefined">
        <div class="clock-date">
          <span class="eyebrow">{{ date ? 'Archived snapshot' : world?.paused ? 'World paused' : 'Simulation date' }}</span>
          <strong data-testid="simulation-date">{{ world ? displayDate(world.date) : 'Loading world…' }}</strong>
        </div>
        <div class="clock-actions">
          <button class="primary" :disabled="!isLive || busy" @click="command(world?.paused ? 'play' : 'pause')">
            <span aria-hidden="true">{{ world?.paused ? '▶' : 'Ⅱ' }}</span> {{ world?.paused ? 'Play' : 'Pause' }}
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
        <div v-if="world" class="clock-secondary">
          <span v-if="!world.paused && !date && world.speed <= 60">
            {{ Math.max(1, Math.ceil((1 - progress) * 60 / world.speed)) }} s to next day
          </span>
          <span v-else-if="!world.paused && !date">{{ numbers.format(world.achievedSpeed / 60) }} days / s achieved</span>
          <span v-else>Revision {{ world.revision }}</span>
          <progress aria-label="Progress to next simulated day" :value="progress" max="1" />
        </div>
      </section>

      <p v-if="error" class="error" role="alert">{{ error }}</p>

      <div class="workspace">
        <section class="atlas" aria-label="World atlas" :inert="modalInspector || undefined">
          <MapCanvas
            v-if="scenario" :key="scenario.id" ref="map" :scenario="scenario"
            :countries="world?.countries ?? []" :atlas-countries="atlasCountries" :basemap="basemap" :physical-layer="physicalLayer" :metric="metric" :level="level"
            :selected="selected" :opacity="opacity" :routes="world?.energyRoutes ?? []" :trade="trade" :passenger-routes="world?.passengerRoutes ?? []"
            :show-passengers="passengers" :civil-transport="world?.civilTransport ?? null" :show-terminals="terminals"
            :infrastructure-sites="infrastructureSites" :focused-infrastructure="selectedInfrastructure"
            :rivers="rivers" :lakes="lakes" :landscape-names="landscapeNames" :show-places="showPlaces"
            :political-borders="politicalBorders" :political-names="politicalNames" :show-flags="showFlags" :animate-traffic="isLive && !!world && !world.paused"
            :civic-markers="world?.civicMarkers ?? []" :show-civic="showCivic"
            :battle-markers="world?.battleMarkers ?? []" :show-battles="showBattles"
            :military-markers="world?.militaryMarkers ?? []" :show-military="showMilitary"
            :show-military-ports="showMilitaryPorts" :show-military-airfields="showMilitaryAirfields"
            :administration-regions="showAdministration ? world?.administration?.filter(item => item.administrator !== item.recognizedTerritory).map(item => item.regionId) ?? [] : []"
            :occupations="showAdministration ? world?.occupations ?? [] : []"
            :cessions="world?.administration?.filter(item => item.sovereign && item.sovereign !== item.recognizedTerritory) ?? []"
            :nuclear-reserves="showMilitary ? world?.nuclearReserves ?? [] : []"
            @select="select" @battle="openBattle" @military="openMilitary" @army="openArmy"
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
                v-for="(entry, key) in metrics" :key="key" :value="key"
                :disabled="!metricAvailable(key)"
              >{{ entry.label }}</option>
            </select>
            <select v-model="level" aria-label="Territory level">
              <option value="auto">Auto level</option><option value="country">Countries</option><option value="region">Regions</option>
            </select>
            <details class="map-layers">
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
                <label v-if="scenario?.hasSecurity"><input v-model="showMilitaryPorts" type="checkbox"> Military ports</label>
                <label v-if="scenario?.hasSecurity"><input v-model="showMilitaryAirfields" type="checkbox"> Military airfields</label>
                <label v-if="world?.administration?.length || world?.occupations?.length"><input v-model="showAdministration" type="checkbox"> Territorial control and administration</label>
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
            <button aria-label="Reset world view" @click="resetAtlas">⌂</button>
            <label v-if="basemap === 'combined'" class="opacity">Borders overlay
              <input v-model.number="opacity" type="range" min="0.15" max="0.9" step="0.01">
            </label>
          </div>
          <div class="map-footer">
            <div v-if="showAdministration && world?.occupations?.length" class="legend">Striped regions indicate military occupation</div>
            <div v-if="physicalLayer" class="legend" :aria-label="physicalLayers[physicalLayer].label">
              <div v-for="(color, label) in physicalLayers[physicalLayer].colors" :key="label"><i :style="{ background: color }" />{{ label }}</div>
            </div>
            <div v-if="basemap !== 'political' && (rivers || lakes)" class="legend" aria-label="Water">
              <div v-if="rivers"><i :style="{ background: waterColors.rivers }" />Rivers</div>
              <div v-if="lakes"><i :style="{ background: waterColors.lakes }" />Lakes</div>
            </div>
            <div v-if="metric !== 'none'" class="legend">
              <div v-for="(label, index) in metrics[metric].legend" :key="label"><i :style="{ background: palette[index] }" />{{ label }}</div>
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
              <div v-if="isLive && scenario.map === 'fiction'" class="army-clock">
                <button v-if="!world.paused" type="button" :disabled="busy" @click="command('pause')">Pause world</button>
                <button v-else type="button" :disabled="busy" @click="command('step')">Advance one day</button>
              </div>
              <label v-if="armyCountries.length > 1 || (armyCountries.length === 1 && armyCountries[0]?.countryId !== armyTarget.countryId)" class="army-country-picker">
                Army by country
                <select v-model="armyTarget.countryId">
                  <option v-for="entry in armyCountries" :key="entry.countryId" :value="entry.countryId">{{ entry.country }}</option>
                </select>
              </label>
              <ArmyPanel
                :key="armyTarget.countryId + '/' + armyTarget.regionId"
                :world-id="scenario.id" :country-id="armyTarget.countryId" :region-id="armyTarget.regionId"
                :archive-date="date" :revision="world.revision" :paused="world.paused"
                @defense="openArmyDefense" @updated="refresh(true)"
              />
            </div>
          </div>
        </aside>

        <aside
          v-else-if="detailsOpen" key="territory-panel" class="inspector" aria-label="Territory details"
          :role="modalInspector ? 'dialog' : undefined" :aria-modal="modalInspector || undefined"
          @keydown.esc.stop="detailsOpen = false"
        >
          <button ref="panelClose" class="panel-close" aria-label="Close details" @click="detailsOpen = false">×</button>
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
          <div v-else class="inspector-content">
            <header class="inspector-header">
              <div class="inspector-heading">
                <button v-if="battleReturn" class="text-button breadcrumb" @click="returnToBattle">← Return to battle</button>
                <button v-if="atlasEntry?.region" class="text-button breadcrumb" @click="chooseAtlasCountry(atlasEntry.country.id)">
                  ← {{ atlasEntry.country.name }}
                </button>
                <div class="territory-title">
                  <div
                    v-if="selectedFlag" class="flag" role="img"
                    :aria-label="(atlasEntry?.region?.flag ? atlasEntry.region.name : atlasEntry?.country.name ?? selectedName) + ' flag'"
                  >
                    <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(selectedFlag, atlasEntry?.region?.flagSprite)" width="100%" height="100%" /></svg>
                  </div>
                  <div>
                    <h2>{{ territory?.name ?? atlasEntry?.region?.name ?? atlasEntry?.country.name ?? otherTerritory?.name ?? selectedName }}</h2>
                    <p class="inspector-meta">
                      <span v-if="otherTerritory">Geographic area</span>
                      <span v-else>{{ atlasEntry?.region || region ? 'First-level region' : atlasEntry?.country.administration ?? 'Country profile' }}</span>
                      <time v-if="territory && world" :datetime="world.date">{{ displayDate(world.date) }}</time>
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
                  <option value="">{{ atlasEntry.country.name }} overview</option>
                  <option v-for="sub in atlasEntry.country.regions" :key="sub.id" :value="sub.id">{{ sub.name }}</option>
                </select>
              </label>
            </header>
            <div ref="inspectorBody" class="inspector-body">
              <template v-if="territory && country">
                <div class="tabs" role="group" aria-label="Territory view">
                  <button :aria-pressed="tab === 'overview'" @click="tab = 'overview'">Overview</button>
                  <button v-if="scenario?.hasHistoricalProfile" :aria-pressed="tab === 'profile'" @click="tab = 'profile'">Profile</button>
                  <button v-if="country.institutions" :aria-pressed="tab === 'politics'" @click="tab = 'politics'">Politics</button>
                  <button v-if="scenario?.hasSecurity" :aria-pressed="tab === 'diplomacy' || tab === 'battle'" @click="tab = 'diplomacy'">Diplomacy</button>
                  <button v-if="scenario?.hasSecurity" :aria-pressed="tab === 'military'" @click="tab = 'military'">Military</button>
                  <button :aria-pressed="tab === 'economy'" @click="tab = 'economy'">Economy</button>
                  <button :aria-pressed="tab === 'energy'" @click="tab = 'energy'">Energy</button>
                  <button v-if="scenario?.hasFoodMarket" :aria-pressed="tab === 'food'" @click="tab = 'food'">Food</button>
                  <button v-if="scenario?.hasTourism" :aria-pressed="tab === 'tourism'" @click="tab = 'tourism'">Tourism</button>
                  <button v-if="scenario?.hasPublicServices" :aria-pressed="tab === 'services'" @click="tab = 'services'">Services</button>
                  <button v-if="scenario?.hasCivilTransport" :aria-pressed="tab === 'terminals'" @click="tab = 'terminals'">Terminals</button>
                  <button v-if="country.safety" :aria-pressed="tab === 'safety'" @click="tab = 'safety'">Public safety</button>
                  <button :aria-pressed="tab === 'tax'" @click="tab = 'tax'">Tax</button>
                </div>
                <template v-if="tab === 'overview'">
                  <div class="metrics">
                    <div v-for="item in stats" :key="item.name" class="metric-row">
                      <span>{{ item.name }}</span><strong>{{ item.value }}</strong>
                    </div>
                  </div>
                  <button v-if="region?.causeId" class="cause-link" @click="openCause(region.causeId)">Why did these indicators change? →</button>
                  <dl>
                    <div><dt>Population</dt><dd>{{ numbers.format(territory.presentPopulation) }}</dd></div>
                    <div v-if="territory.presentPopulation !== territory.population"><dt>Opening population</dt><dd>{{ numbers.format(territory.population) }}</dd></div>
                    <template v-if="territory.migration">
                      <div><dt>Migration month</dt><dd>{{ territory.migration.month.slice(0, 7) }}</dd></div>
                      <div><dt>Arrivals</dt><dd>{{ numbers.format(territory.migration.arrivals) }}</dd></div>
                      <div><dt>Departures</dt><dd>{{ numbers.format(territory.migration.departures) }}</dd></div>
                      <div><dt>Net migration</dt><dd>{{ numbers.format(territory.migration.arrivals - territory.migration.departures) }}</dd></div>
                    </template>
                    <div v-if="country.usesMoney"><dt>GDP per capita</dt><dd>${{ numbers.format(territory.gdpPerCapita) }}</dd></div>
                    <div v-else-if="region?.stapleCoverage != null"><dt>Staple needs covered</dt><dd>{{ percent(region.stapleCoverage) }}</dd></div>
                    <div v-if="region"><dt>Industrial energy coverage</dt><dd>{{ percent(region.energyCoverage) }}</dd></div>
                    <div v-if="!region"><dt>Government support</dt><dd>{{ numbers.format(country.governmentSupport) }}%</dd></div>
                    <div v-if="!region"><dt>Political regime</dt><dd>{{ country.regime === 'Unspecified' ? '—' : country.regime }}</dd></div>
                    <div v-if="!region && country.leader">
                      <dt>{{ country.leader.title }}</dt><dd>{{ country.leader.affiliation }}</dd>
                    </div>
                    <template v-if="!region && country.parliamentary">
                      <div
                        v-for="office in [country.parliamentary.headOfGovernment, country.parliamentary.headOfState]"
                        :key="office.title"
                      >
                        <dt>{{ office.title }}</dt>
                        <dd>
                          {{ office.affiliation }}
                          <time class="office-date" :datetime="office.inOfficeSince">
                            {{ office.termYears ? 'Term began' : 'Since' }} {{ displayDate(office.inOfficeSince) }}
                          </time>
                        </dd>
                      </div>
                      <div v-if="country.parliamentary.governingParties.length">
                        <dt>Governing parties</dt><dd>{{ country.parliamentary.governingParties.join(', ') }}</dd>
                      </div>
                    </template>
                    <div v-if="!region && country.assemblyOpening">
                      <dt>{{ country.assemblyOpening.chamber }} convenes</dt>
                      <dd>{{ displayDate(country.assemblyOpening.date) }}</dd>
                    </div>
                    <template v-if="!region && country.election">
                      <div>
                        <dt>{{ country.election.chamber }} {{ country.election.renewsInParts ? 'election interval' : 'term' }}</dt>
                        <dd>{{ country.election.termIsMaximum ? 'Up to ' : '' }}{{ country.election.termYears }} years</dd>
                      </div>
                      <div v-if="country.election.nextElection">
                        <dt>{{ country.election.rerun ? 'Legislative election rerun' : (country.election.earlyElection ? 'Early' : country.election.recordedPollingDate ? 'Next' : 'Projected') + ' legislative election' }}</dt>
                        <dd>{{ displayDate(country.election.nextElection) }}</dd>
                      </div>
                      <div v-if="country.election.winner">
                        <dt>{{ country.assembly ? 'Largest group' : 'Elected party' }}</dt><dd>{{ country.election.winner.affiliation }}</dd>
                      </div>
                      <div v-if="country.assembly?.appointment">
                        <dt>Government takes office</dt><dd>{{ displayDate(country.assembly.appointment) }}</dd>
                      </div>
                      <div v-if="!country.parliamentary && !country.leader && !country.executive && !country.assembly && country.election.formsGovernment && country.election.winner">
                        <dt>Head of government</dt><dd>{{ country.election.winner.affiliation }}</dd>
                      </div>
                    </template>
                    <template v-if="!region && country.executive">
                      <div><dt>{{ country.executive.office }}</dt><dd>{{ country.executive.affiliation }}</dd></div>
                      <div><dt>Presidential term</dt><dd>{{ country.executive.termYears }} years</dd></div>
                      <div v-if="country.executive.nextTermYears != null">
                        <dt>Next presidential term</dt><dd>{{ country.executive.nextTermYears }} years</dd>
                      </div>
                      <div v-if="country.executive.maximumTerms != null">
                        <dt>{{ country.executive.lifetimeLimit ? 'Lifetime term limit' : 'Consecutive term limit' }}</dt>
                        <dd>{{ country.executive.maximumTerms }}</dd>
                      </div>
                      <div v-if="country.executive.presidentElect">
                        <dt>President-elect</dt>
                        <dd>{{ country.executive.presidentElect.affiliation }}</dd>
                      </div>
                      <div><dt>Term started</dt><dd>{{ displayDate(country.executive.termStarted) }}</dd></div>
                      <div v-if="country.executive.nextElection">
                        <dt>{{ country.executive.runoff ? 'Presidential runoff' : (country.executive.recordedPollingDate ? 'Next' : 'Projected') + ' presidential election' }}</dt>
                        <dd>{{ displayDate(country.executive.nextElection) }}</dd>
                      </div>
                      <div v-if="country.executive.inauguration">
                        <dt>Upcoming inauguration</dt><dd>{{ displayDate(country.executive.inauguration) }}</dd>
                      </div>
                    </template>
                    <div v-if="country.usesMoney && country.isState"><dt>Policy rate <small>{{ country.currency }}</small></dt><dd>{{ percent(country.policyRate) }}</dd></div>
                  </dl>
                  <details v-if="world?.migrationRoutes.length" class="security-relation">
                    <summary>Migration routes</summary>
                    <ul>
                      <li v-for="route in world.migrationRoutes" :key="route.id">
                        {{ route.from }} → {{ route.to }} · {{ numbers.format(route.moved) }} of {{ numbers.format(route.requested) }} requested
                        <button v-if="route.causeId" type="button" class="text-button" @click="openCause(route.causeId)">View dispatch</button>
                      </li>
                    </ul>
                  </details>
                  <template v-if="!region">
                    <details v-if="country.assembly" class="ballot assembly">
                      <summary>{{ country.assembly.chamber }} seats</summary>
                      <p class="assembly-summary">
                        {{ country.assembly.seats }} seats · {{ country.assembly.majority }} for a majority
                      </p>
                      <p v-if="country.assembly.provisional" class="assembly-summary">Provisional election result under review</p>
                      <p v-else-if="country.assembly.caretaker" class="assembly-summary">Independent caretaker government</p>
                      <p v-else-if="country.assembly.confidenceLostOn" class="assembly-summary">Government lost confidence on {{ displayDate(country.assembly.confidenceLostOn) }}</p>
                      <p v-if="country.assembly.governmentSeats != null" class="assembly-summary">
                        Government seats {{ country.assembly.governmentSeats }}
                      </p>
                      <p v-if="country.assembly.proposedParties?.length" class="assembly-summary">
                        Incoming government · {{ country.assembly.proposedParties.join(', ') }}
                      </p>
                      <template v-if="country.assembly.confidence">
                        <p class="assembly-summary">
                          {{ country.assembly.confidence.active ? 'Government and support seats' : 'Proposed government and support seats' }}
                          {{ country.assembly.confidence.seatsWithSupport }}
                        </p>
                        <p v-if="!country.assembly.confidence.active" class="assembly-summary">
                          Confidence and supply · {{ country.assembly.confidence.parties.join(', ') }}
                          <template v-if="country.assembly.confidence.effectiveOn">
                            · {{ displayDate(country.assembly.confidence.effectiveOn) }}
                          </template>
                        </p>
                      </template>
                      <table aria-label="Seat allocation">
                        <thead><tr><th scope="col">Group</th><th scope="col">Seats</th></tr></thead>
                        <tbody>
                          <tr v-for="group in country.assembly.groups" :key="group.id">
                            <th scope="row">
                              {{ group.name }}
                              <small v-if="group.governing">Government</small>
                              <small v-else-if="group.supportsGovernment">Confidence support</small>
                            </th>
                            <td>{{ group.seats }}</td>
                          </tr>
                        </tbody>
                      </table>
                    </details>
                    <details v-if="country.election?.candidates?.length" class="ballot">
                      <summary>Legislative ballot</summary>
                      <ul>
                        <li v-for="candidate in country.election.candidates" :key="candidate.affiliation">{{ candidate.affiliation }}</li>
                      </ul>
                    </details>
                    <details v-if="country.executive?.candidates?.length" class="ballot">
                      <summary>Presidential ballot</summary>
                      <ul>
                        <li v-for="candidate in country.executive.candidates" :key="candidate.affiliation">{{ candidate.affiliation }}</li>
                      </ul>
                    </details>
                  </template>
                </template>
                <template v-else-if="tab === 'profile'">
                  <TerritoryProfilePanel v-if="historicalProfile" :profile="historicalProfile" :regional="!!region" />
                  <p v-else role="status">{{ historicalProfileError || 'Loading territory profile…' }}</p>
                </template>
                <SecurityPanel
                  v-else-if="scenario?.hasSecurity && world && (tab === 'diplomacy' || tab === 'military' || tab === 'battle')"
                  :mode="tab" :world-id="scenario.id" :territory-id="selected" :archive-date="date" :current-date="world.date"
                  :revision="world.revision" :paused="world.paused" :battle-id="selectedBattle"
                  @updated="refresh(true)" @diplomat="openDiplomacy" @battle="openBattle" @back="tab = 'diplomacy'" @economy="tab = 'economy'"
                  @country="openBattleParticipant"
                />
                <PoliticsPanel
                  v-else-if="tab === 'politics' && country.institutions" :profile="country.institutions" :country="country"
                  :region="region" @cause="openCause"
                />
                <p v-else-if="tab === 'economy' && !country.usesMoney">This economy tracks staples and energy in physical units.</p>
                <EconomicPanel
                  v-else-if="tab === 'economy'" :currency="country.currency" :units-per-dollar="country.unitsPerDollar"
                  :reference-units-per-dollar="country.referenceUnitsPerDollar" :accounts="region?.accounts ?? null" :budget="country.budget" :regional="!!region"
                  :national-output="country.nominalOutput" :technology="(region ?? country).technologyProgress ?? null" :banking="country.banking"
                  :authority-facility="country.authorityFacility" :banking-evidence="country.bankingEvidence"
                />
                <template v-else-if="tab === 'energy'">
                  <dl aria-label="Energy balance">
                    <div><dt>Industrial energy coverage</dt><dd>{{ percent(region?.energyCoverage ?? country.energy.coverage) }}</dd></div>
                    <div><dt>Energy stock</dt><dd>{{ numbers.format(region?.energyStock ?? country.energy.stock) }} units</dd></div>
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
                  :currency="country.currency" :units-per-dollar="country.unitsPerDollar" :stock="territory.foodStock" @cause="openCause"
                />
                <TourismPanel
                  v-else-if="tab === 'tourism'" :region="region" :country="country"
                  :routes="world?.passengerRoutes ?? []" @cause="openCause"
                />
                <ServicesPanel
                  v-else-if="tab === 'services'" :region="region" :country="country"
                  :routes="world?.healthcareRoutes ?? []" @cause="openCause"
                />
                <TerminalPanel
                  v-else-if="tab === 'terminals'" :region="region" :country="country"
                  :transport="world?.civilTransport ?? null" :selected-terminal="selectedTerminal"
                  @terminal="selectedTerminal = $event" @cause="openCause"
                />
                <PublicSafetyPanel
                  v-else-if="tab === 'safety' && country.safety" :report="country.safety"
                  :currency="country.currency" :units-per-dollar="country.unitsPerDollar" :regional="!!region" :focused-issue="focusedCivicIssue" @cause="openCause"
                />
                <template v-else>
                  <h3>National taxes</h3>
                  <p v-if="!country.isState">State taxes do not apply.</p>
                  <dl v-else aria-label="Current taxes">
                    <div><dt>Current sales tax</dt><dd>{{ percent(country.salesTaxRate) }}</dd></div>
                    <div><dt>Current income tax</dt><dd>{{ percent(country.incomeTaxRate) }}</dd></div>
                    <div><dt>Income tax collected</dt><dd>{{ formatMoney(country.incomeTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                    <div><dt>Sales tax collected</dt><dd>{{ formatMoney(country.salesTaxCollected, country.currency, country.unitsPerDollar) }}</dd></div>
                    <div><dt>Budget balance</dt><dd>{{ formatMoney(country.budgetBalance, country.currency, country.unitsPerDollar) }}</dd></div>
                    <template v-if="country.accounting && !region">
                      <div><dt>Population under this fiscal authority</dt><dd>{{ numbers.format(country.accounting.population) }}</dd></div>
                      <div><dt>Output under this fiscal authority</dt><dd>{{ formatMoney(country.accounting.nominalOutput, country.currency, country.unitsPerDollar) }}</dd></div>
                      <div><dt>Food stocks under this fiscal authority</dt><dd>{{ numbers.format(country.accounting.foodStock) }} units</dd></div>
                    </template>
                  </dl>
                </template>
              </template>
              <p v-else-if="!otherTerritory" class="comparison-note">Loading simulation data…</p>
              <article v-if="cause" class="cause">
                <span class="eyebrow">{{ displayDate(cause.date) }}</span>
                <h3>{{ cause.title }}</h3>
                <p>{{ cause.explanation }}</p>
                <button v-if="cause.causeId" class="text-button" @click="openCause(cause.causeId)">Trace the cause →</button>
              </article>
            </div>
          </div>
        </aside>
      </div>

      <div class="lower" :class="{ 'history-open': historyOpen }" :inert="modalInspector || undefined">
        <section class="timeline" aria-label="Archive">
          <button :aria-expanded="historyOpen" @click="historyOpen = !historyOpen">Dispatches</button>
          <label><span>Saved snapshot</span>
            <select v-model="date" aria-label="Saved snapshot">
              <option value="">Live view</option>
              <option v-for="item in savedDates" :key="item" :value="item">{{ displayDate(item) }}</option>
            </select>
          </label>
          <button v-if="date" @click="date = ''">Back to live</button>
        </section>
        <section v-if="historyOpen" class="dispatches" aria-label="World dispatches">
          <div class="dispatch-heading"><span class="eyebrow">World dispatches</span><span>{{ rows.length }}</span></div>
          <div v-if="rows.length" class="dispatch-list">
            <button v-for="entry in rows" :key="entry.id" @click="openNews(entry)">
              <time :datetime="entry.date">{{ displayDate(entry.date) }}</time><strong>{{ entry.title }}</strong>
            </button>
          </div>
          <p v-else>Advance to February 2000 to follow the scenario’s energy disruption.</p>
        </section>
      </div>
    </main>
  </div>
</template>
