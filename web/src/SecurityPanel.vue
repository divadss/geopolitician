<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import TreatyMap from './visual/TreatyMap.vue'
import InsetAtlas from './InsetAtlas.vue'
import {copy} from './folio'
import { reportText } from './observer/reports'
import { localCountry, localPlace } from './observer/place-names'
import { fold, prefs } from './observer/preferences'
import CreditButton from './CreditButton.vue'
import { t } from './observer/locale'
import { durationLabel, numberFormat } from './format'
import { computed, onUnmounted, ref, shallowRef, watch } from 'vue'
import { request, type StrategicSituation } from './api'
import type { StrategicLocation } from './strategic-map'
import { InlineIntervention, type InlineStatistic, type InterventionContext } from './interventions'
import StationsPanel, { type StationFilters } from './StationsPanel.vue'
import IntelligencePanel from './IntelligencePanel.vue'
import ForeignOfficePanel from './ForeignOfficePanel.vue'
import PactReview from './PactReview.vue'
import RegionalAgreements from './RegionalAgreements.vue'
import JourneyList from './JourneyList.vue'
import ExpeditionList from './ExpeditionList.vue'
import IncidentHistory from './IncidentHistory.vue'
import CarrierAircraft from './CarrierAircraft.vue'
import type { Journey, BattleTimelineEntry, BattleDetail, FieldInventory, SecurityProfile, TerritorialTerm } from './api'
import { formatMoney } from './money'
import { flagAsset } from './map-assets'
import { equipmentNames, equipmentTypeNames, hasAirDefense, visibleEquipment } from './equipment'
import FieldReport from './FieldReport.vue'
import BattleFronts from './BattleFronts.vue'
import BattleHistoryChart from './BattleHistoryChart.vue'
import EquipmentTable from './EquipmentTable.vue'
import EquipmentIcon from './EquipmentIcon.vue'
import MembershipTable from './MembershipTable.vue'
import WarCoalitions from './WarCoalitions.vue'
import TradePanel from './TradePanel.vue'
import IndustryLedger from './IndustryLedger.vue'
import DefenseIndustry from './DefenseIndustry.vue'
import FleetAccounts from './FleetAccounts.vue'
import CeasefirePanel from './CeasefirePanel.vue'
import LinkedConflicts from './LinkedConflicts.vue'
import DefenseOverview from './DefenseOverview.vue'
import NuclearAffairsPanel from './NuclearAffairsPanel.vue'
import NuclearDoctrinePanel from './NuclearDoctrinePanel.vue'
import WarheadStocks from './WarheadStocks.vue'
import MissileStocks from './MissileStocks.vue'
import AmmunitionPanel from './AmmunitionPanel.vue'
import CivilConflictPanel from './CivilConflictPanel.vue'

const relationshipColumns = [
  { key: 'country', label: 'Partner' },
  { key: 'towardPartner', label: 'Toward partner' },
  { key: 'fromPartner', label: 'From partner' },
] as const
type RelationshipColumn = typeof relationshipColumns[number]['key']
const defaultRelationshipSort = { key: 'country' as RelationshipColumn, ascending: true }
export type SecurityFilters = {
  battleId: string
  stations?: StationFilters
  search: string
  relationshipSort: typeof defaultRelationshipSort
  limit: number
  bilateralOpen: boolean
}
const props = defineProps<{
  dates?: string[]
  location:(id:string)=>string
  journeys: Journey[]
  intervention?: InterventionContext
  worldId: string; territoryId: string; archiveDate: string; currentDate: string; countryName: string
  mode: 'diplomacy' | 'military' | 'battle'; battleId: string; revision: number; paused: boolean; canControl: boolean
  returnMode?: 'diplomacy' | 'military'
  restore?: SecurityFilters
  canLocateFront?: boolean
  strategic?: StrategicSituation | null
}>()
const emit = defineEmits<{ applied: []; follow: [item: Journey]; battle: [id: string, regionId?: string, filters?: SecurityFilters]; back: []; economy: []; country: [id: string, name: string];
  diplomat: [id: string, name: string]; military: [id: string, name: string]; locateFront: [id: string];
  locateStrategic: [target: StrategicLocation]
  perspective: [observer: string, partner?: string]
  map: [mode: 'blocs']
  trace: [id: string]
  reviewFront: [id: string, openedOn: string, date: string, regionId: string, closedOn?: string | null];
  army: [countryId: string, regionId: string, regionName: string]; updated: [] }>()
const profile = shallowRef<SecurityProfile>()
const canNegotiate = computed(() => props.canControl && !props.archiveDate && profile.value?.directOrders?.peace === true)
const canTrade = computed(() => props.canControl && !props.archiveDate && profile.value?.directOrders?.trade === true)
const canLocateLoss = computed(() => props.strategic?.losses.some(loss => loss.countryId === profile.value?.countryId))
const fieldInventory = computed(() => {
  const defense = profile.value?.defense
  const totals = new Map<string, FieldInventory>()
  const orders = defense?.equipmentPurchases?.flatMap(order => order.fieldLoss ? [order.fieldLoss] : []) ?? []
  for (const row of [...(defense?.fieldInventory ?? []), ...orders]) {
    const total = totals.get(row.category)
    if (!total) totals.set(row.category, { ...row })
    else {
      for (const key of ['destroyed', 'abandoned', 'inRepair', 'repaired', 'replaced'] as const) total[key] += row[key]
      total.salvaged = (total.salvaged ?? 0) + (row.salvaged ?? 0)
    }
  }
  return [...totals.values()].filter(r => r.destroyed || r.abandoned || r.inRepair || r.repaired || r.salvaged)
})
const international = computed(() => profile.value?.geopolitics?.international)
const national = computed(() => profile.value?.countryId === props.territoryId)
const coalitionWars = computed(() => (profile.value?.episodes ?? []).filter(e => !e.end &&
  (e.partners?.length || e.assistance?.length || e.refusals?.length) &&
  (e.sideA === props.territoryId || e.sideB === props.territoryId ||
    e.partners?.some(p => p.countryId === props.territoryId && !p.leftOn) ||
    e.assistance?.some(p => p.countryId === props.territoryId) || e.refusals?.some(p => p.countryId === props.territoryId))))
const memberships = computed(() => (profile.value?.memberships ?? []).map(({ organization, record }) => ({
  id: record.id, bodyId: record.bodyId, name: organization, status: record.status, since: record.effectiveOn,
  memberSince: record.admittedOn, detail: record.reason,
})))
const localArmies = computed(() => [...new Map((profile.value?.presence ?? []).filter(item => item.personnel > 0)
  .map(item => [item.countryId, item])).values()])
const relations = computed(() => (profile.value?.relations ?? []).filter(item => item.battles.length ||
  national.value && (!item.modeled || item.warSince || item.peaceOn || item.lastConsultation || item.politics?.lastBlock)).sort((a, b) =>
  Number(!!b.warSince && !b.peaceOn) - Number(!!a.warSince && !a.peaceOn) || a.partner.localeCompare(b.partner)))
function relationStatus(item: SecurityProfile['relations'][number], fallback: string) {
  if (item.peaceOn) return item.firstContact || item.underwayAtOpening ? 'Peace agreement' : 'Closed without fighting'
  if (item.firstContact || item.underwayAtOpening) return 'War'
  return item.warSince ? 'Awaiting first contact' : fallback
}
function openingActions(actions: string) {
  return actions.split(', ').map(t).join(' · ')
}
const hasLocalRecords = computed(() => {
  const p = profile.value
  return p && (p.civilConflicts?.length || relations.value.length || p.occupations.length || p.territorialOffers.length || p.administration.length ||
    p.coalitionInvolvement.length || p.transportRestrictions.length || p.reconstructionGrants.length)
})
const panel = ref<HTMLElement>()
const bilateral = ref<HTMLDetailsElement>()
const relationshipFilter = ref('')
const relationshipSort = ref(defaultRelationshipSort)
function nextAscending(key: RelationshipColumn) {
  return relationshipSort.value.key === key ? !relationshipSort.value.ascending : key === 'country'
}
function sortRelationships(key: RelationshipColumn) {
  editing.value = undefined
  relationshipSort.value = { key, ascending: nextAscending(key) }
}
const editing = ref<InlineStatistic>()
watch([() => props.intervention?.country, () => props.territoryId, () => props.mode, relationshipFilter], () => { editing.value = undefined })
const relationshipPageSize = 12
const relationshipLimit = ref(relationshipPageSize)
const relationships = computed(() => {
  const search = fold(relationshipFilter.value)
  const { key, ascending } = relationshipSort.value
  return (profile.value?.relationships ?? []).filter(item => !search ||
    fold(localCountry(item.country)).includes(search) || fold(item.country).includes(search) || item.countryId.toLowerCase().includes(search))
    .sort((a, b) => {
      if (key !== 'country' && a[key] !== b[key]) return ascending ? a[key] - b[key] : b[key] - a[key]
      const byName = localCountry(a.country).localeCompare(localCountry(b.country), prefs.language)
      return key === 'country' && !ascending ? -byName : byName
    })
})
const score = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 0 })
watch(relationshipFilter, () => { relationshipLimit.value = relationshipPageSize }, { flush: 'sync' })
function inspectBattle(id: string, regionId: string, stations?: StationFilters) {
  emit('battle', id, regionId, {
    battleId: id, stations, search: relationshipFilter.value, limit: relationshipLimit.value, bilateralOpen: !!bilateral.value?.open,
    relationshipSort: relationshipSort.value,
  })
}
watch(profile, (current, previous) => {
  if (!current || previous || !props.restore) return
  const button = panel.value?.querySelector<HTMLButtonElement>(`[data-battle="${CSS.escape(props.restore.battleId)}"]`)
  button?.focus({ preventScroll: true })
  button?.scrollIntoView({ block: 'nearest' })
}, { flush: 'post' })
const equipment = computed(() => visibleEquipment(profile.value?.equipment ?? []))
const airDefenses = computed(() => profile.value?.airDefenses.filter(hasAirDefense) ?? [])
const reserves = computed(() => profile.value?.nuclearReserves.filter(item => item.available > 0) ?? [])
const strategicPriority = computed(() => {
  const view = profile.value?.nuclearAffairs
  return !!(view?.doctrine || view?.emergencies.length || view?.reports?.length || view?.councils?.length)
})
const navy = computed(() => profile.value?.defense?.composition?.services.find(service => service.plan.branch === 'Navy'))
const fleet = computed(() => {
  const historical = profile.value?.navalInventory.at(-1)
  if (!historical || !profile.value?.fleetReadiness) return historical
  // The national register includes ships under repair. Operational classes below exclude them.
  const inventory = profile.value.equipment
  const total = (category: 'SurfaceShips' | 'AircraftCarriers' | 'Submarines') => {
    const rows = inventory.filter(row => row.category === category && row.count != null)
    return rows.length ? rows.reduce((sum, row) => sum + (row.count ?? 0), 0) : null
  }
  const ships = total('SurfaceShips')
  const aircraftCarriers = total('AircraftCarriers') ?? historical.aircraftCarriers
  return {
    ...historical, aircraftCarriers, submarines: total('Submarines') ?? historical.submarines,
    surfaceFleet: ships == null ? historical.surfaceFleet : ships + (aircraftCarriers ?? 0),
  }
})
const surfaceFleet = computed(() => fleet.value ? fleet.value.surfaceFleet : navy.value?.plan.surfaceFleet ?? null)
const submarines = computed(() => fleet.value ? fleet.value.submarines : navy.value?.plan.submarines ?? null)
const readyFleet = computed(() => profile.value?.fleetReadiness)
const carrierIcon = computed(() => {
  switch (readyFleet.value?.carrierType) {
    case 'Light': return 'LightCarrier'
    case 'Medium': return 'MediumCarrier'
    case 'Heavy': return 'HeavyCarrier'
    default: return 'AircraftCarriers'
  }
})
const shipClasses = computed(() => ([
  ['Corvettes', 'corvettes'], ['Frigates', 'frigates'], ['Destroyers', 'destroyers'], ['Cruisers', 'cruisers'],
  ['Patrol craft', 'patrol'], ['Landing ships', 'landing'], ['Auxiliary ships', 'auxiliary'],
  ['Replenishment ships', 'replenishment'], ['Mine countermeasures', 'sweepers'],
  ['Coastal submarines', 'coastalSubs'], ['Diesel-electric submarines', 'diesel'],
  ['Nuclear attack submarines', 'nuclearAttack'], ['Ballistic missile submarines', 'strategic'],
] as const).filter(([, key]) => readyFleet.value?.[key]))
const fleetColumns = computed(() => ([
  { key: 'surfaceFleet', label: 'Surface fleet' },
  { key: 'aircraftCarriers', label: 'Aircraft carriers' },
  { key: 'submarines', label: 'Submarines' },
] as const).filter(column => profile.value?.navalInventory.some(row => row[column.key] !== 0)))
const noNavy = computed(() => {
  const plan = navy.value?.plan
  const inventory = fleet.value
  return plan?.personnel === 0 && surfaceFleet.value === 0 && submarines.value === 0 && !inventory?.aircraftCarriers &&
    !profile.value?.defense?.navy?.fleets.length && (profile.value?.navalInventory.length ?? 0) <= 1
})
const battle = shallowRef<BattleDetail>()
const history = shallowRef<BattleTimelineEntry[]>([])
const replayDate = ref('')
const replay = shallowRef<BattleDetail>()
// A battle which has since ended no longer has a marker on the live map.
// Its historical report still identifies the region and its daily roster.
const recordedFront = computed(() => {
  const view = replay.value
  const line = view?.battle.latest?.line
  if (!view || !line || line.on !== replayDate.value || !['Active', 'Stalemate'].includes(view.battle.status)) return
  if (![line.left, line.right].some(s => s.report?.unassigned || s.report?.units.some(u => u.position))) return
  return view.theatre?.find(b => b.id === view.battle.id)?.regionId
})
function locate(view: BattleDetail) {
  if (!replayDate.value) emit('locateFront', view.battle.id)
  else if (recordedFront.value)
    emit('reviewFront', view.battle.id, view.battle.openedOn, replayDate.value, recordedFront.value, battle.value?.battle.closedOn)
}
const comparison = computed(() => (replay.value ?? battle.value)?.battle.latest?.calculation?.equipment
  ?.filter(group => group.unitsA !== 0 || group.unitsB !== 0) ?? [])
let replayRequest: AbortController | undefined
const playing = ref(false)
let playbackTimer: ReturnType<typeof setTimeout> | undefined
function stopPlayback() {
  playing.value = false
  clearTimeout(playbackTimer)
  playbackTimer = undefined
}
onUnmounted(() => {
  stopPlayback()
  replayRequest?.abort()
})
const hasOlder = ref(false)
const loadingOlder = ref(false)
const error = ref('')
const peaceError = ref('')
const sendingPeace = ref(false)
const territorialTerms = ref<Record<string, TerritorialTerm | ''>>({})
const termLabel: Record<TerritorialTerm, string> = {
  ReturnControl: 'Return control to the sovereign state',
  Cede: 'Cede to the occupying state',
  CivilAdministration: 'Transfer civil administration only',
}
const numbers = numberFormat({ maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const militaryAuthorities = {
  Civilian: 'Civilian authority', Caretaker: 'Caretaker authority', MilitaryAdministration: 'Temporary military administration',
  Transition: 'Transition to civilian authority', NoAuthority: 'No state authority',
}
const pageSize = 31
const archiveSize = 90
const voteRules: Record<string, string> = {
  Majority: 'Majority of votes cast', TwoThirds: 'Two-thirds of votes cast',
  CouncilProcedural: 'Nine votes in favour', CouncilSubstantive: 'Nine votes in favour and no permanent-member veto',
  Consensus: 'Consensus',
}
const voteChoices: Record<string, string> = { For: 'In favour', Against: 'Against', Abstain: 'Abstained', Absent: 'Absent' }

function path(section: string, parameters: Record<string, string> = {}) {
  const query = new URLSearchParams(parameters)
  if (props.archiveDate) query.set('date', props.archiveDate)
  return '/' + encodeURIComponent(props.worldId) + section + (query.size ? '?' + query.toString() : '')
}

watch(() => [props.worldId, props.territoryId, props.archiveDate, props.currentDate, props.mode, props.battleId, props.revision, props.canControl],
  async (keys, previous, onCleanup) => {
    const controller = new AbortController()
    onCleanup(() => controller.abort())
    if (!previous || keys.some((value, index) => index !== 3 && index !== 6 && value !== previous[index])) {
      profile.value = undefined
      relationshipFilter.value = props.restore?.search ?? ''
      relationshipSort.value = props.restore?.relationshipSort ?? defaultRelationshipSort
      relationshipLimit.value = props.restore?.limit ?? relationshipPageSize
      peaceError.value = ''
      territorialTerms.value = {}
      battle.value = undefined
      history.value = []
      replayDate.value = ''
      replay.value = undefined
      stopPlayback()
      replayRequest?.abort()
      hasOlder.value = false
    }
    error.value = ''
    const options = { signal: controller.signal }
    try {
      if (props.mode !== 'battle') {
        const result = await request<SecurityProfile>(path('/security', { territory: props.territoryId, view: props.mode }), options)
        if (!controller.signal.aborted) profile.value = result
        return
      }
      const base = '/battles/' + encodeURIComponent(props.battleId)
      const [details, days] = await Promise.all([
        request<BattleDetail>(path(base), options),
        request<BattleTimelineEntry[]>(path(base + '/history', { limit: String(pageSize), timeline: 'true' }), options),
      ])
      battle.value = details
      const oldest = days.at(-1)?.date
      const earlier = history.value.filter(day => oldest && day.date < oldest)
      history.value = [...days, ...earlier]
      if (!earlier.length) hasOlder.value = days.length === pageSize
    } catch (reason) {
      if (!controller.signal.aborted) error.value = reason instanceof Error ? reason.message : String(reason)
    }
  }, { immediate: true })

function openOffer(regionId: string, battleId: string) {
  return profile.value?.territorialOffers.find(item => item.offer.regionId === regionId && item.offer.battleId === battleId &&
    (item.offer.canRespond || item.offer.accepted) && !item.offer.settledOn)
}

async function submitPeace(kind: 'peace-propose' | 'peace-accept' | 'peace-decline', regionId: string, offerId?: string) {
  const snapshot = profile.value
  if (!canNegotiate.value || !snapshot || snapshot.revision !== props.revision || !props.paused || sendingPeace.value) return
  const term = territorialTerms.value[regionId]
  if (kind === 'peace-propose' && !term) return
  sendingPeace.value = true
  peaceError.value = ''
  try {
    await request(path('/commands'), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind, peace: {
        countryId: snapshot.countryId, regionId, expectedRevision: snapshot.revision,
        ...(kind === 'peace-propose' ? { term } : { offerId }),
      } }),
    })
    delete territorialTerms.value[regionId]
    emit('updated')
  } catch (reason) {
    peaceError.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    sendingPeace.value = false
  }
}

async function olderDays() {
  const last = history.value.at(-1)
  if (!last || loadingOlder.value) return
  const id = props.battleId
  const date = props.archiveDate
  const through = new Date(last.date + 'T00:00:00Z')
  through.setUTCDate(through.getUTCDate() - 1)
  loadingOlder.value = true
  try {
    const days = await request<BattleTimelineEntry[]>(path('/battles/' + encodeURIComponent(id) + '/history', {
      through: through.toISOString().slice(0, 10), limit: String(archiveSize), timeline: 'true',
    }))
    if (props.battleId !== id || props.archiveDate !== date) return
    history.value = [...history.value, ...days]
    hasOlder.value = days.length === archiveSize
  } catch (reason) {
    error.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    loadingOlder.value = false
  }
}

function amount(value: number | null, quote: SecurityProfile) {
  return formatMoney(value ?? 0, quote.currencyId, quote.unitsPerDollar)
}

function count(value: number | null, evidence?: string | null) {
  if (value != null) return numbers.format(value)
  return evidence === 'NotSeparate' ? 'Included in service total' : 'Unknown'
}

function pickDay(event: Event) {
  const input = event.target as HTMLInputElement
  if (input.validity.valid) void showDay(input.value === battle.value?.date ? '' : input.value)
}

function showDay(date: string) {
  stopPlayback()
  return loadDay(date)
}

// Play only reports already available when the observer started playback.
// Never advance the simulation clock or issue parallel requests for frames.
function playReports() {
  if (playing.value) {
    stopPlayback()
    return
  }
  const dates = history.value.map(row => row.date).reverse()
  if (dates.length < 2) return
  let i = dates.indexOf(replayDate.value)
  if (i < 0 || i === dates.length - 1) i = 0
  else i++
  playing.value = true
  async function next() {
    const date = dates[i++]!
    await loadDay(date, true)
    if (!playing.value || replayDate.value !== date) return
    if (i === dates.length || error.value) stopPlayback()
    else playbackTimer = setTimeout(next, 1200)
  }
  void next()
}

async function loadDay(date: string, continuous = false) {
  replayRequest?.abort()
  replayDate.value = date
  if (!continuous) replay.value = undefined
  if (!date) return
  const controller = new AbortController()
  replayRequest = controller
  const endpoint = '/' + encodeURIComponent(props.worldId) + '/battles/' + encodeURIComponent(props.battleId)
  try {
    const result = await request<BattleDetail>(endpoint + '?' + new URLSearchParams({ date }), { signal: controller.signal })
    if (!controller.signal.aborted) replay.value = result
  } catch (reason) {
    if (!controller.signal.aborted) error.value = reason instanceof Error ? reason.message : String(reason)
  }
}
</script>

<template>
  <section ref="panel" :aria-label="t(mode === 'military' ? 'Military' : mode === 'battle' ? 'Battle detail' : 'Diplomacy')" class="security-panel">
    <button v-if="mode === 'battle'" type="button" class="text-button" @click="emit('back')">
      {{ returnMode === 'military' ? '← Military' : returnMode === 'diplomacy' ? '← Diplomacy' : '← Map' }}
    </button>
    <p v-if="error" role="status">{{ error }}</p>
    <template v-else-if="mode === 'battle'">
      <template v-if="battle">
        <p v-if="replayDate && !replay" role="status">Loading {{ replayDate }}…</p>
        <button v-if="replayDate" type="button" class="text-button" @click="showDay('')">Return to {{ battle.date }}</button>
        <h3>{{ localPlace(battle.region) }} · {{ (replay ?? battle).battle.status }}</h3>
        <p>{{ battle.war }}</p>
        <p v-if="battle.openingAgreement">
          {{ battle.openingAgreement.name }} · {{ battle.openingAgreement.signedOn }}
        </p>
        <button v-if="battle.previousBattleId" type="button" class="text-button" @click="emit('battle', battle.previousBattleId)">Previous battle in this region</button>
        <template v-for="view in (replayDate && !replay ? [] : [replay ?? battle])" :key="view.battle.id">
          <p v-if="replay" role="status">{{ replay.date }} · {{ replay.battle.status }}</p>
          <div
            class="battle-balance" role="meter" aria-label="Battle balance"
            :aria-valuenow="view.battle.score" aria-valuemin="-100" aria-valuemax="100"
            :aria-valuetext="view.battle.score === 0 ? 'Even' : (view.battle.score > 0 ? view.sideA : view.sideB) + ' leads by ' + numbers.format(Math.abs(view.battle.score))"
          >
            <span :style="{ marginLeft: Math.min(50, 50 + view.battle.score / 2) + '%', width: Math.abs(view.battle.score) / 2 + '%' }" />
          </div>
          <dl>
            <div
              v-for="party in [
                { id: view.sideACountryId, name: view.sideA, flag: view.sideAFlag, side: '+', objective: view.objectiveA },
                { id: view.sideBCountryId, name: view.sideB, flag: view.sideBFlag, side: '−', objective: view.objectiveB },
              ]"
              :key="party.side"
            >
              <dt>
                <button v-if="party.id" type="button" class="text-button battle-participant" @click="emit('country', party.id, party.name)">
                  <svg v-if="party.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(party.flag)" width="100%" height="100%" /></svg>
                  {{ localCountry(party.name) }}
                </button>
                <template v-else>{{ localCountry(party.name) }}</template>
                ({{ party.side }})
              </dt>
              <dd>{{ party.objective }}</dd>
            </div>
            <div><dt>Administration</dt><dd>{{ view.administrator }}</dd></div>
            <div><dt>Calendar / active days</dt><dd>{{ view.battle.calendarDays }} / {{ view.battle.activeDays }}</dd></div>
            <div><dt>Balance</dt><dd>{{ numbers.format(view.battle.score) }}</dd></div>
            <div v-if="view.battle.latest"><dt>Daily change</dt><dd>{{ numbers.format(view.battle.latest.change) }} · {{ view.battle.latest.decision }}</dd></div>
            <div v-if="view.battle.latest?.intensity"><dt>Intensity</dt><dd>{{ view.battle.latest.intensity }}</dd></div>
            <div v-if="view.battle.ceasefireUntil"><dt>Ceasefire review date</dt><dd>{{ view.battle.ceasefireUntil }}</dd></div>
            <div v-if="view.battle.outcome"><dt>Outcome</dt><dd>{{ view.battle.outcome }}</dd></div>
          </dl>
          <details v-if="view.coalition.length" class="security-relation">
            <summary>Coalition participants</summary>
            <table aria-label="Coalition participants">
              <thead><tr><th>Country</th><th>Side</th><th>Dates</th><th>Mandate</th></tr></thead>
              <tbody>
                <tr v-for="member in view.coalition" :key="member.countryId + '/' + member.joinedOn">
                  <td>
                    <button type="button" class="text-button battle-participant" @click="emit('country', member.countryId, member.country)">
                      <svg v-if="member.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(member.flag)" width="100%" height="100%" /></svg>
                      {{ localCountry(member.country) }}
                    </button>
                  </td>
                  <td>{{ member.side === 'A' ? view.sideA : view.sideB }}</td>
                  <td>{{ member.joinedOn }}<template v-if="member.leftOn"> – {{ member.leftOn }}</template></td>
                  <td>{{ member.reason }}</td>
                </tr>
              </tbody>
            </table>
          </details>
          <BattleFronts
            v-if="view.theatre && view.theatre.length > 1" :view="view" :replaying="!!replayDate"
            @inspect="(id, region) => emit('battle', id, region)"
          />
          <FieldReport
            v-if="view.battle.latest?.line" :line="view.battle.latest.line"
            :a="localCountry(view.sideA)" :b="localCountry(view.sideB)" :history="history"
            :can-locate="replayDate ? !!recordedFront : canLocateFront && view.battle.latest.line.on === currentDate"
            @locate="locate(view)"
          />
          <details v-if="view.battle.latest?.calculation" class="security-relation">
            <summary>Daily calculation</summary>
            <dl>
              <div><dt>Previous balance</dt><dd>{{ numbers.format(view.battle.latest.calculation.previousScore) }}</dd></div>
              <div><dt>Participation</dt><dd>{{ numbers.format(view.battle.latest.calculation.participation) }}</dd></div>
              <div><dt>Readiness</dt><dd>{{ numbers.format(view.battle.latest.calculation.readiness) }}</dd></div>
              <div><dt>Morale</dt><dd>{{ numbers.format(view.battle.latest.calculation.morale) }}</dd></div>
              <div><dt>Exhaustion</dt><dd>{{ numbers.format(view.battle.latest.calculation.exhaustion) }}</dd></div>
              <div v-if="comparison.length">
                <dt>Equipment adjustment</dt><dd>{{ numbers.format(view.battle.latest.calculation.equipmentAdjustment) }}</dd>
              </div>
              <div v-if="view.battle.latest.calculation.fieldAdjustment"><dt>Field conditions</dt>
                <dd>{{ numbers.format(view.battle.latest.calculation.fieldAdjustment) }}</dd></div>
              <div><dt>Daily variation</dt><dd>{{ numbers.format(view.battle.latest.calculation.noise) }}</dd></div>
              <div><dt>Base change</dt><dd>{{ numbers.format(view.battle.latest.calculation.baseChange) }}</dd></div>
              <div><dt>Regional accessibility</dt><dd>{{ percent.format(view.battle.latest.calculation.availability) }}</dd></div>
              <div v-if="view.battle.latest.calculation.standingAvailability != null"><dt>Normal accessibility</dt>
                <dd>{{ percent.format(view.battle.latest.calculation.standingAvailability) }}</dd></div>
              <div v-for="restriction in view.battle.latest.calculation.accessRestrictions ?? []" :key="restriction.id">
                <dt>{{ restriction.reason }}</dt><dd>{{ percent.format(restriction.factor) }} · {{ restriction.from }} – {{ restriction.until }}</dd>
              </div>
            </dl>
            <table v-if="comparison.length" aria-label="Equipment comparison">
              <thead><tr><th scope="col">Equipment</th><th scope="col">Side A</th><th scope="col">Side B</th><th scope="col">Balance</th></tr></thead>
              <tbody>
                <tr
                  v-for="group in comparison"
                  :key="group.category + '/' + group.opposingCategory + '/' + group.type"
                >
                  <th scope="row">
                    <EquipmentIcon :kind="group.type ?? group.category" compact />{{ group.type ? equipmentTypeNames[group.type] : equipmentNames[group.category] }}
                    <template v-if="group.opposingCategory"> / {{ equipmentNames[group.opposingCategory] }}</template>
                  </th>
                  <td>
                    {{ group.unitsA === 0 ? '' : numbers.format(group.sideA) }}
                    <small v-if="group.unitsA">({{ numbers.format(group.unitsA) }} units)</small>
                  </td>
                  <td>
                    {{ group.unitsB === 0 ? '' : numbers.format(group.sideB) }}
                    <small v-if="group.unitsB">({{ numbers.format(group.unitsB) }} units)</small>
                  </td>
                  <td>{{ numbers.format(group.adjustment) }}</td>
                </tr>
              </tbody>
            </table>
            <table v-if="view.battle.latest.participation?.length" aria-label="Allocated participation">
              <thead><tr><th>Participant</th><th>Side</th><th>Committed share</th><th>Readiness</th><th>Morale</th><th>Deployed personnel</th></tr></thead>
              <tbody>
                <tr v-for="item in view.battle.latest.participation" :key="item.countryId">
                  <td>{{ item.actorName ?? item.countryId }}</td><td>{{ item.side }}</td><td>{{ percent.format(item.allocatedShare) }}</td>
                  <td>{{ numbers.format(item.readiness) }}</td><td>{{ numbers.format(item.morale) }}</td><td>{{ item.deployedPersonnel != null ? numbers.format(item.deployedPersonnel) : '—' }}</td>
                </tr>
              </tbody>
            </table>
          </details>
          <details class="security-relation">
            <summary>Civilian impacts</summary>
            <template v-if="view.civilianEffects">
              <p>Regional totals shared by overlapping battles.</p>
              <dl>
                <div v-if="view.civilianEffects.settledMonth"><dt>Last settled month</dt><dd>{{ view.civilianEffects.settledMonth.slice(0, 7) }}</dd></div>
                <div v-if="view.civilianEffects.productionCapacityLoss != null"><dt>Production capacity lost</dt><dd>{{ percent.format(view.civilianEffects.productionCapacityLoss) }}</dd></div>
                <div v-if="view.civilianEffects.treatmentCapacityLoss != null"><dt>Treatment capacity lost</dt><dd>{{ percent.format(view.civilianEffects.treatmentCapacityLoss) }}</dd></div>
                <div><dt>Deaths / injuries</dt><dd>{{ count(view.civilianEffects.deaths) }} / {{ count(view.civilianEffects.injuries) }}</dd></div>
                <div><dt>Awaiting care</dt><dd>{{ count(view.civilianEffects.awaitingCare) }}</dd></div>
                <div><dt>Residents still displaced</dt><dd>{{ count(view.civilianEffects.displaced) }}</dd></div>
                <div v-if="view.civilianEffects.linkedBattles > 0"><dt>Linked battles</dt><dd>{{ view.civilianEffects.linkedBattles }}</dd></div>
              </dl>
            </template>
            <p v-else>No regional impact report is available for this date.</p>
            <button type="button" class="text-button" @click="emit('economy')">Regional economy and reconstruction</button>
          </details>
        </template>
        <button v-if="history.length > 1" type="button" class="text-button" @click="playReports">
          {{ t(playing ? 'Stop replay' : 'Play loaded reports') }}
        </button>
        <div v-if="history.length" class="field-replay">
          <label for="front-date">{{ t('Fronts on date') }}</label>
          <input
            id="front-date" type="date" :min="battle.battle.openedOn" :max="battle.date"
            :value="replayDate || battle.date"
            @change="pickDay"
          >
        </div>
        <div v-if="history.length > 1 && (!replayDate || history.some(day => day.date === replayDate))" class="field-replay">
          <label for="field-day">{{ t('Review the battle') }} · {{ replayDate || history[0]!.date }}</label>
          <input
            id="field-day" type="range" min="0" :max="history.length - 1"
            :value="history.length - 1 - Math.max(0, history.findIndex(d => d.date === replayDate))"
            :aria-valuetext="replayDate || history[0]!.date"
            @change="showDay(history[history.length - 1 - Number(($event.target as HTMLInputElement).value)]!.date)"
          >
        </div>
        <BattleHistoryChart v-if="history.length" :days="history" :selected="replayDate" @day="showDay" />
        <table v-if="history.length" aria-label="Battle history">
          <thead><tr><th>Date</th><th>Status</th><th>Balance</th><th>Decision</th></tr></thead>
          <tbody><tr v-for="day in history" :key="day.date"><td><button type="button" class="text-button" :aria-pressed="replayDate === day.date" @click="showDay(day.date)">{{ day.date }}</button></td><td>{{ day.status }}</td><td>{{ numbers.format(day.score) }}</td><td>{{ day.decision }}</td></tr></tbody>
        </table>
        <button v-if="hasOlder" type="button" :disabled="loadingOlder" @click="olderDays">Older days</button>
      </template>
      <p v-else role="status">Loading battle…</p>
    </template>
    <p v-else-if="!profile" role="status">Loading security data…</p>
    <template v-else-if="mode === 'military'">
      <button v-if="national && profile.intelligence" class="overview-link" @click="emit('diplomat',profile.countryId,countryName)">
        Intelligence service · {{ profile.intelligence.reports.length }} →
      </button>
      <template v-if="national && profile.nuclearAffairs?.doctrine">
        <h3>{{ t('Nuclear doctrine') }}</h3>
        <NuclearDoctrinePanel
          :doctrine="profile.nuclearAffairs.doctrine" :country-id="profile.countryId" :strategic="strategic"
          @locate="emit('locateStrategic', $event)"
        />
        <button type="button" class="overview-link" @click="emit('diplomat',profile.countryId,countryName)">
          {{ t('Nuclear diplomacy') }} →
        </button>
      </template>
      <details v-if="national && profile.ammunition?.estimated">
        <summary>{{ t('Ammunition stocks') }}</summary>
        <AmmunitionPanel
          :balance="profile.ammunition" :country-id="profile.countryId" :reports="strategic?.depotReports"
          :depots="strategic?.logistics?.depots"
          @locate="emit('locateStrategic', $event)"
        />
      </details>
      <AmmunitionPanel
        v-else-if="national && profile.ammunition" :balance="profile.ammunition" :can-locate="canLocateLoss"
        :depots="strategic?.logistics?.depots"
        :country-id="profile.countryId" :reports="strategic?.depotReports" @locate="emit('locateStrategic', $event)"
      />
      <MissileStocks
        v-if="national && profile.conventionalMissiles" :key="profile.countryId"
        :ledger="profile.conventionalMissiles" :location="location"
      />
      <StationsPanel
        v-if="profile.stations || profile.episodes?.length || profile.burden || profile.sheltered || profile.fledAbroad"
        :profile="profile" :location="location" :territory-id="territoryId" :restore="restore?.stations" @inspect="inspectBattle"
      />
      <template v-if="!national">
        <WarheadStocks
          v-if="profile.nuclearAffairs?.doctrine?.inventory" :doctrine="profile.nuclearAffairs.doctrine"
          :country-id="profile.countryId" :region-id="territoryId" :strategic="strategic"
          @locate="emit('locateStrategic', $event)"
        />
        <h3>Forces in this region</h3>
        <button
          v-for="entry in localArmies" :key="entry.countryId" type="button"
          @click="emit('army', entry.countryId, entry.regionId, entry.region)"
        >
          {{ localCountry(entry.owner) }} · Regional army
        </button>
        <p v-if="!localArmies.length">No active forces stationed here.</p>
        <button type="button" class="overview-link" @click="emit('military', profile.countryId, countryName)">
          {{ countryName }} military overview <span aria-hidden="true">&rarr;</span>
        </button>
      </template>
      <section v-if="airDefenses.length" aria-label="Air defense">
        <h3>Air defense</h3>
        <dl>
          <div v-for="item in airDefenses" :key="item.region">
            <dt>{{ localPlace(item.region) }}</dt>
            <dd v-if="item.systems > 0">
              <EquipmentIcon kind="AirDefense" compact />{{ numbers.format(item.systems) }} air defense systems · {{ item.level }} / 100
            </dd>
            <dd v-if="item.missileDefenseSystems > 0">
              <EquipmentIcon kind="MissileDefense" compact />{{ numbers.format(item.missileDefenseSystems) }} missile defense systems · {{ item.missileDefenseLevel }} / 100
            </dd>
          </div>
        </dl>
      </section>
      <template v-if="reserves.length">
        <h3>{{ t('Nuclear warheads') }}</h3>
        <dl>
          <div v-for="item in reserves" :key="item.regionId">
            <dt>{{ localPlace(item.region) }}</dt><dd>{{ t('Available') }} {{ numbers.format(item.available) }}</dd>
          </div>
        </dl>
      </template>
      <template v-if="national">
        <JourneyList :items="journeys.filter(item => item.countryId === profile?.countryId)" @follow="emit('follow', $event)" />
        <ExpeditionList v-if="profile.overseas?.length" :key="profile.countryId" :items="profile.overseas" :location="location" />
        <section v-if="profile.defense?.travel" aria-label="Travel costs">
          <h3>Travel costs</h3>
          <dl>
            <div><dt>This month</dt><dd>{{ amount(profile.defense.travel.accrued.total, profile) }}</dd></div>
            <div><dt>Included in last month's operations</dt><dd>{{ amount(profile.defense.travel.lastMonth.total, profile) }}</dd></div>
          </dl>
          <details>
            <summary>This month by expense</summary>
            <dl>
              <div v-for="key in (['transport', 'repatriation', 'allowances', 'lodging', 'civil', 'transit'] as const)" :key="key">
                <dt>{{ key.charAt(0).toUpperCase() + key.slice(1) }}</dt><dd>{{ amount(profile.defense.travel.accrued[key], profile) }}</dd>
              </div>
            </dl>
          </details>
        </section>
        <dl v-if="profile.nuclearAffairs?.position.policySpending">
          <div>
            <dt>Nuclear policy · included in operations</dt>
            <dd>{{ amount(profile.nuclearAffairs.position.policySpending, profile) }}</dd>
          </div>
        </dl>
        <DefenseOverview v-if="profile.defense" :key="profile.countryId" :profile="profile" />
        <IndustryLedger
          v-if="profile.defense?.armaments || profile.nuclearAffairs?.position.programme" :plan="profile.defense?.armaments"
          :programme="profile.nuclearAffairs?.position.programme" :location="location"
          :money="(x:number) => amount(x, profile!)"
        />
        <DefenseIndustry
          v-if="profile.defense?.industry" :key="profile.countryId" :book="profile.defense.industry"
          :country="profile.countryId" :location="location" :currency="profile.currencyId" :rate="profile.unitsPerDollar"
        />
        <h3>Defense and personnel</h3>
        <dl v-if="profile.defense">
          <div><dt>Active personnel</dt><dd>{{ count(profile.defense.activePersonnel) }}</dd></div>
          <div><dt>Reserves</dt><dd>{{ count(profile.defense.reserves) }}</dd></div>
          <div><dt>Readiness</dt><dd>{{ numbers.format(profile.defense.readiness) }} / 100</dd></div>
          <template v-if="profile.defense.stores">
            <div><dt>Stores at full intensity (months)</dt><dd>{{ numbers.format(profile.defense.stores.closing) }}</dd></div>
            <div><dt>Operational demand met</dt><dd>{{ percent.format(profile.defense.stores.availability) }}</dd></div>
            <div><dt>Wartime conversion index</dt><dd>{{ percent.format(profile.defense.stores.conversion) }}</dd></div>
            <div v-if="profile.defense.stores.administrationSpending"><dt>Occupation spending</dt><dd>{{ amount(profile.defense.stores.administrationSpending, profile) }}</dd></div>
          </template>
          <div v-if="profile.defense.serviceSystem"><dt>Service system</dt><dd>{{ profile.defense.serviceSystem }}</dd></div>
          <div v-if="profile.defense.commitmentMonths"><dt>Minimum commitment</dt><dd>{{ durationLabel(profile.defense.commitmentMonths, 'month') }}</dd></div>
          <div v-if="profile.defense.serviceSystem"><dt>Mobilized reserves</dt><dd>{{ numbers.format(profile.defense.mobilizedPersonnel) }}</dd></div>
          <div v-if="profile.defense.serviceSystem && profile.defense.settledMonth"><dt>Call-ups / releases</dt><dd>{{ numbers.format(profile.defense.lastCallups) }} / {{ numbers.format(profile.defense.lastReleases) }}</dd></div>
          <div v-if="profile.civilianControl != null"><dt>Civilian control</dt><dd>{{ numbers.format(profile.civilianControl) }} / 100</dd></div>
          <div><dt>Approved monthly budget</dt><dd>{{ amount(profile.defense.approvedMonthlyBudget, profile) }}</dd></div>
          <div v-if="profile.defense.settledMonth"><dt>Last monthly spending</dt><dd>{{ amount(profile.defense.lastMonthlySpending, profile) }}</dd></div>
          <div v-if="profile.defense.spendingYearAgo != null"><dt>Same month a year ago</dt><dd>{{ amount(profile.defense.spendingYearAgo, profile) }}</dd></div>
          <div v-if="profile.defense.pendingBudget"><dt>New budget approved</dt><dd>{{ profile.defense.pendingBudget.approvedOn }} · Effective {{ profile.defense.pendingBudget.effectiveMonth }}<br>{{ profile.defense.pendingBudget.reason }}</dd></div>
          <div v-if="profile.defense.budgetAuthority"><dt>Current authorization effective</dt><dd>{{ profile.defense.budgetAuthority.effectiveMonth }}<br>{{ profile.defense.budgetAuthority.reason }}</dd></div>
          <div v-if="profile.defense.lastPayroll != null"><dt>Of which payroll</dt><dd>{{ amount(profile.defense.lastPayroll, profile) }}</dd></div>
          <div v-if="profile.spendingShare != null"><dt>Share of monthly GDP</dt><dd>{{ percent.format(profile.spendingShare) }}</dd></div>
        </dl>
        <section v-if="profile.defense?.governance" aria-label="Military authority">
          <h3>Military authority</h3>
          <dl>
            <div><dt>Authority</dt><dd>{{ militaryAuthorities[profile.defense.governance.authority] }} · {{ profile.defense.governance.since }}</dd></div>
            <div><dt>Mandate approval</dt><dd>{{ profile.defense.governance.approver }}<template v-if="profile.defense.governance.officeholder"> · {{ profile.defense.governance.officeholder }}</template></dd></div>
            <div><dt>New mandates</dt><dd>{{ profile.defense.governance.canAuthorize ? 'Permitted' : 'Blocked' }} · {{ profile.defense.governance.reason }}</dd></div>
            <div><dt>Existing mandates</dt><dd>{{ profile.defense.governance.canContinue ? 'May continue' : 'Suspended' }}</dd></div>
            <div><dt>Commander</dt><dd>{{ profile.defense.governance.commander }} · {{ profile.defense.governance.commanderSince }}</dd></div>
            <div v-if="profile.defense.governance.pendingAppointment"><dt>Approved successor</dt>
              <dd>{{ profile.defense.governance.pendingAppointment.commander }} · {{ profile.defense.governance.pendingAppointment.effectiveOn }}</dd>
            </div>
          </dl>
        </section>
        <section v-if="profile.defense?.capacity" aria-label="Defense capacity">
          <h3>Defense capacity</h3>
          <dl>
            <div><dt>Training coverage</dt><dd>{{ percent.format(profile.defense.capacity.trainingCoverage) }} · {{ amount(profile.defense.capacity.trainingSpending, profile) }}</dd></div>
            <div><dt>Maintenance coverage</dt><dd>{{ percent.format(profile.defense.capacity.maintenanceCoverage) }} · {{ amount(profile.defense.capacity.maintenanceSpending, profile) }}</dd></div>
            <div><dt>Equipment capacity relative to opening</dt><dd>{{ percent.format(profile.defense.capacity.equipmentIndex) }}</dd></div>
            <div><dt>Investment put into service</dt><dd>{{ amount(profile.defense.capacity.investmentCommissioned, profile) }}</dd></div>
            <div v-for="investment in profile.defense.capacity.pendingInvestments" :key="investment.availableMonth">
              <dt>Investment available {{ investment.availableMonth.slice(0, 7) }}</dt><dd>{{ amount(investment.millions, profile) }}</dd>
            </div>
          </dl>
        </section>
        <section v-if="fieldInventory.length">
          <h3>Equipment losses and repairs</h3>
          <Signals
            :title="copy('Equipment in service workshops','Technika v opravnách')" :format="numbers.format"
            :rows="fieldInventory.map(row=>({name:equipmentNames[row.category],value:row.inRepair,detail:t('Repaired')+' · '+numbers.format(row.repaired)}))"
          />
          <details v-for="row in fieldInventory" :key="row.category" class="security-relation">
            <summary>
              <EquipmentIcon :kind="row.category" compact />{{ equipmentNames[row.category] }} · {{ numbers.format(row.destroyed + row.abandoned - row.replaced) }} {{ t('awaiting replacement') }}
            </summary>
            <dl>
              <div><dt>Destroyed</dt><dd>{{ numbers.format(row.destroyed) }}</dd></div>
              <div><dt>Abandoned</dt><dd>{{ numbers.format(row.abandoned) }}</dd></div>
              <div v-if="row.salvaged"><dt>{{ t('Captured for spare parts') }}</dt><dd>{{ numbers.format(row.salvaged) }}</dd></div>
              <div><dt>In repair</dt><dd>{{ numbers.format(row.inRepair) }}</dd></div>
              <div><dt>Repaired</dt><dd>{{ numbers.format(row.repaired) }}</dd></div>
              <div><dt>Replacements</dt><dd>{{ numbers.format(row.replaced) }}</dd></div>
            </dl>
          </details>
        </section>
        <section v-if="profile.defense?.deploymentSupply" aria-label="Deployment logistics">
          <h3>Deployment logistics</h3>
          <dl>
            <div><dt>Supply costs this month</dt><dd>{{ amount(profile.defense.deploymentSupply.accruedCost, profile) }}</dd></div>
            <div><dt>Included in last month's operations</dt><dd>{{ amount(profile.defense.deploymentSupply.lastMonthSpending, profile) }}</dd></div>
            <div v-for="item in profile.deploymentRegions" :key="item.region">
              <dt>{{ localPlace(item.region) }}</dt>
              <dd>{{ count(item.personnel) }} deployed · {{ percent.format(item.coverage) }} supplied
                <template v-if="item.withdrawUntil"> · Deployments suspended until {{ item.withdrawUntil }}</template>
              </dd>
            </div>
          </dl>
        </section>
        <section v-if="equipment.length" aria-label="Equipment">
          <h3>National equipment inventory</h3>
          <EquipmentTable :equipment="equipment" />
        </section>
        <p v-if="noNavy" class="scope-note">No active navy</p>
        <section v-else-if="navy || fleet" aria-label="Naval fleet">
          <h3>Navy</h3>
          <FleetAccounts
            v-if="navy && profile.defense?.navy" :service="navy" :ledger="profile.defense.navy" :positions="profile.navalPositions"
            :currency="profile.currencyId" :rate="profile.unitsPerDollar"
          />
          <dl>
            <div><dt>Naval personnel</dt><dd>{{ count(navy?.plan.personnel ?? null, navy?.plan.personnelEvidence) }}</dd></div>
            <div v-if="surfaceFleet !== 0"><dt>Surface fleet</dt><dd>{{ count(surfaceFleet) }}</dd></div>
            <div v-if="fleet?.aircraftCarriers !== 0"><dt>Of which aircraft carriers</dt><dd>{{ count(fleet?.aircraftCarriers ?? null) }}</dd></div>
            <div v-if="submarines !== 0"><dt>Submarines</dt><dd>{{ count(submarines, fleet?.evidence ?? navy?.plan.submarineEvidence) }}</dd></div>
            <div v-if="navy?.plan.submarinePersonnel != null"><dt>Of which submarine personnel</dt><dd>{{ count(navy.plan.submarinePersonnel) }}</dd></div>
            <div v-if="navy?.plan.includedSubmarineShare != null && navy.spent != null">
              <dt>Of which submarine spending</dt><dd>{{ amount(navy.spent * navy.plan.includedSubmarineShare, profile) }}</dd>
            </div>
          </dl>
          <details v-if="readyFleet && (shipClasses.length || readyFleet.carriers)">
            <summary>Operational ships by class</summary>
            <dl>
              <div v-for="[label, key] in shipClasses" :key="key">
                <dt><EquipmentIcon :kind="key" compact />{{ label }}</dt><dd>{{ count(readyFleet[key]) }}</dd>
              </div>
              <div v-if="readyFleet.carriers">
                <dt><EquipmentIcon :kind="carrierIcon" compact />{{ readyFleet.carrierType }} aircraft carriers</dt><dd>{{ count(readyFleet.carriers) }}</dd>
              </div>
              <div v-if="readyFleet.deckCapacity"><dt>Fighter capacity at sea</dt><dd>{{ count(readyFleet.deckCapacity) }}</dd></div>
              <div v-if="readyFleet.mines"><dt>Mine hazard</dt><dd>{{ percent.format(readyFleet.mines) }}</dd></div>
              <div v-if="readyFleet.interdiction"><dt>Port capacity lost to raids</dt><dd>{{ percent.format(readyFleet.interdiction) }}</dd></div>
            </dl>
          </details>
          <CarrierAircraft :groups="profile.carrierAirGroups" />
          <table v-if="profile.navalInventory.length > 1 && fleetColumns.length" aria-label="Fleet history">
            <thead><tr><th scope="col">Date</th><th v-for="column in fleetColumns" :key="column.key" scope="col">{{ column.label }}</th></tr></thead>
            <tbody>
              <tr v-for="inventory in profile.navalInventory" :key="inventory.effectiveOn">
                <th scope="row">{{ inventory.effectiveOn }}</th>
                <td v-for="column in fleetColumns" :key="column.key">{{ inventory[column.key] === 0 ? '' : count(inventory[column.key]) }}</td>
              </tr>
            </tbody>
          </table>
        </section>
        <template v-if="profile.defense?.composition">
          <h3>Service branches</h3>
          <details v-for="service in profile.defense.composition.services.filter(s=>!noNavy || s.plan.branch!=='Navy')" :key="service.plan.branch" class="security-relation">
            <summary>{{ service.plan.branch }} · {{ count(service.plan.personnel, service.plan.personnelEvidence) }}</summary>
            <dl>
              <div><dt>Reserves</dt><dd>{{ count(service.plan.reserves) }}</dd></div>
              <div v-if="service.plan.branch === 'Land'"><dt>Of which infantry</dt><dd>{{ count(service.plan.infantry) }}</dd></div>
              <div v-if="service.plan.branch === 'Air' && (profile.aircraftCount ?? service.plan.aircraft) !== 0"><dt>Aircraft</dt><dd>{{ count(profile.aircraftCount ?? service.plan.aircraft) }}</dd></div>
              <div v-if="service.plan.branch === 'Strategic' && service.plan.strategicStatus">
                <dt>Public status</dt><dd>{{ service.plan.strategicStatus }}</dd>
              </div>
              <div><dt>Approved</dt><dd>{{ amount(service.approved, profile) }} · {{ percent.format(service.plan.budgetShare) }}</dd></div>
              <template v-if="profile.defense.settledMonth">
                <div><dt>Spent</dt><dd>{{ amount(service.spent, profile) }}</dd></div>
                <div v-if="service.spentYearAgo != null"><dt>Spent a year ago</dt><dd>{{ amount(service.spentYearAgo, profile) }}</dd></div>
                <div><dt>Payroll</dt><dd>{{ amount(service.payroll, profile) }}</dd></div>
                <div><dt>Operations</dt><dd>{{ amount(service.operations, profile) }}</dd></div>
                <div><dt>Investment</dt><dd>{{ amount(service.investment, profile) }}</dd></div>
                <div v-if="service.plan.includedStrategicShare != null"><dt>Included strategic spending</dt><dd>{{ amount(service.spent == null ? null : service.spent * service.plan.includedStrategicShare, profile) }}</dd></div>
              </template>
            </dl>
          </details>
          <p v-if="profile.defense.regionalStaff?.length">
            <span>Regional staff outside formations</span> · {{ count(profile.defense.regionalStaff.reduce((n, r) => n + r.personnel, 0)) }}
          </p>
          <p>Without regional assignment · {{ count(profile.defense.composition.unassignedPersonnel) }}</p>
          <p v-if="profile.defense.composition.lastPresenceChange">Presence last changed on {{ profile.defense.composition.lastPresenceChange }}</p>
          <p v-if="profile.defense.composition.lastStaffingChange">Service assignments changed in {{ profile.defense.composition.lastStaffingChange.slice(0, 7) }}</p>
        </template>
        <template v-if="profile.serviceLosses.length">
          <h3>Military casualties</h3>
          <dl>
            <div v-for="item in profile.serviceLosses" :key="item.branch">
              <dt>{{ item.branch }}</dt>
              <dd>
                {{ numbers.format(item.personnelUnavailable) }} removed from active duty · {{ item.lastRecordedOn }}
                <template v-if="item.injuries != null">
                  <br>Deaths {{ count(item.deaths) }} · Injured {{ count(item.injuries) }} · In recovery {{ count(item.recovering) }}
                  <template v-if="item.deserted"><br>{{ t('Desertions') }} {{ count(item.deserted) }}</template>
                  <template v-if="item.missing || item.captive || item.released || item.located">
                    <br><span>Missing / captive</span> {{ count(item.missing) }} / {{ count(item.captive) }}
                    <br><span>Located / released</span> {{ count(item.located) }} / {{ count(item.released) }}
                  </template>
                  <br>Returned to service {{ count(item.returnedToService) }} · Returned to civilian life {{ count(item.returnedToCivilianLife) }}
                </template>
              </dd>
            </div>
            <div v-if="profile.defense?.lastVeteranBenefits"><dt>Veteran benefits last month</dt><dd>{{ amount(profile.defense.lastVeteranBenefits, profile) }}</dd></div>
          </dl>
        </template>
      </template>
      <template v-if="profile.basingPermits.length">
        <h3>Stationing agreements</h3>
        <dl>
          <div v-for="item in profile.basingPermits" :key="[item.country, item.region, item.from].join('/')">
            <dt>{{ localCountry(item.country) }} · {{ localPlace(item.region) }}</dt>
            <dd>{{ item.basis }} · {{ item.active ? 'In effect until' : 'Expired on' }} {{ item.until }}</dd>
          </div>
        </dl>
      </template>
      <template v-if="profile.presence.length">
        <h3>Regional presence</h3>
        <ul>
          <li v-for="item in profile.presence" :key="[item.owner, item.regionId, item.branch].join('/')">
            {{ localCountry(item.owner) }} · {{ localPlace(item.region) }} · {{ item.branch }} · {{ numbers.format(item.personnel) }}
            <span v-if="item.approximateSite"> · {{ item.siteName ?? (item.branch === 'Navy' ? 'Military port' : 'Military airfield') }}</span>
            <span v-if="item.sharedTerminalId"> · Shared civil use</span>
          </li>
        </ul>
      </template>
      <template v-if="profile.civilBulletins?.length">
        <h3>Civil damage reports</h3>
        <ul>
          <li v-for="item in profile.civilBulletins" :key="item.eventId">
            <time :datetime="item.on">{{ item.on }}</time> ·
            <span>{{ item.source === 'air' ? 'Civil damage after an air raid' : 'Civil damage after naval bombardment' }}</span>
            · <span>{{ item.region ?? 'National total' }}</span>
          </li>
        </ul>
      </template>
      <IncidentHistory
        v-if="profile.strategicHistory.length"
        :url="path('/security', { territory: territoryId, view: 'incidents' })"
        :items="profile.strategicHistory"
        :more="profile.hasOlderIncidents"
        :date="currentDate"
      />
      <template v-if="profile.civilianImpacts.length">
        <h3>Civilian disruption</h3>
        <dl>
          <div v-for="impact in profile.civilianImpacts" :key="impact.regionId">
            <dt>{{ impact.regionId }}</dt>
            <dd>{{ numbers.format(impact.weightedDays) }} intensity-weighted days this month
              <br><small v-if="impact.lastSettledMonth">{{ percent.format(impact.lastExposure) }} of maximum disruption in {{ impact.lastSettledMonth.slice(0, 7) }}</small></dd>
          </div>
        </dl>
      </template>
      <section v-if="profile.contestedControl?.length" aria-label="Contested regional control">
        <h3>Contested regional control</h3>
        <div v-for="item in profile.contestedControl" :key="item.regionId">
          {{ localPlace(item.region) }} · {{ item.claimants.map(localCountry).join(', ') }} · since {{ item.since }}
        </div>
      </section>
      <template v-if="profile.civilianCasualties.length">
        <h3>Civilian casualties</h3>
        <dl>
          <div v-for="item in profile.civilianCasualties" :key="item.regionId">
            <dt>{{ item.regionId }}</dt>
            <dd>{{ numbers.format(item.deaths) }} deaths · {{ numbers.format(item.injuries) }} injuries
              <br><small>{{ numbers.format(item.awaitingCare) }} awaiting treatment · {{ numbers.format(item.lastMonthTreated) }} treated last month</small></dd>
          </div>
        </dl>
      </template>
    </template>
    <template v-else>
      <NuclearAffairsPanel
        v-if="profile.nuclearAffairs && national && strategicPriority" :affairs="profile.nuclearAffairs"
        :strategic="strategic" :currency="profile.currencyId" :rate="profile.unitsPerDollar"
        @locate="emit('locateStrategic', $event)"
      />
      <button v-if="national && profile.intelligence?.quality" class="overview-link" type="button" @click="emit('perspective', profile.countryId)">
        {{ t('Country perspective') }} · {{ t('Intelligence map') }} →
      </button>
      <TreatyMap v-if="national" :key="profile.countryId" :profile="profile" :dates="dates??[]" :world-id="worldId" :on="archiveDate||currentDate" :name="location" />
      <ForeignOfficePanel
        v-if="national && profile.office" :key="profile.countryId" :office="profile.office"
        @trace="emit('trace', $event)" @inspect="emit('perspective', profile!.countryId, $event)"
      />
      <IntelligencePanel v-if="national && profile.intelligence" :service="profile.intelligence" :country="profile.countryId" />
      <slot name="treaties" />
      <details v-if="national && profile.geopolitics" class="security-relation">
        <summary>{{ t('Influence and regional tensions') }} · {{ profile.geopolitics.reviewedOn }}</summary>
        <dl>
          <div v-if="profile.geopolitics.majorPower"><dt>International standing</dt><dd>Major power</dd></div>
          <div><dt>Openness to integration</dt><dd>{{ numbers.format(profile.geopolitics.orientation) }} / 100</dd></div>
          <div><dt>Revisionism</dt><dd>{{ numbers.format(profile.geopolitics.revisionism) }} / 100</dd></div>
          <div v-if="profile.geopolitics.partner"><dt>Most influential partner</dt>
            <dd>{{ localCountry(profile.geopolitics.partner) }} · {{ numbers.format(profile.geopolitics.influence) }} / 100</dd>
          </div>
          <div v-if="profile.geopolitics.partners.length"><dt>Sphere of influence</dt>
            <dd>{{ profile.geopolitics.partners.map(localCountry).join(', ') }}</dd>
          </div>
        </dl>
        <section v-for="crisis in profile.geopolitics.protection" :key="crisis.region">
          <h4>{{ t(crisis.stage) }} · {{ localPlace(crisis.region) }}</h4>
          <p>{{ crisis.since }} <span v-if="crisis.intervention">· {{ t('Humanitarian intervention') }} · {{ localCountry(crisis.intervention) }}</span></p>
          <p v-if="crisis.reliefUsd > 0">{{ t('Emergency care funding') }} · {{ numbers.format(crisis.reliefUsd) }} mil. USD</p>
        </section>
        <dl v-if="international">
          <div v-if="international.frozen">
            <dt>{{ t('Frozen reserves') }}</dt>
            <dd>{{ numbers.format(international.frozen) }} mil. USD
              <small> · {{ t('Available reserves') }} {{ numbers.format(international.liquid ?? 0) }} mil. USD</small>
            </dd>
          </div>
          <div v-if="international.payments && international.payments >= .01">
            <dt>{{ t('Payment restrictions') }}</dt><dd>{{ percent.format(international.payments) }}</dd>
          </div>
          <div v-if="international.restrictions">
            <dt>{{ t('Health restrictions') }}</dt><dd>{{ percent.format(international.restrictions) }}</dd>
          </div>
          <div v-if="international.chipShare">
            <dt>{{ t('Share of world chip capacity') }}</dt><dd>{{ percent.format(international.chipShare) }}</dd>
          </div>
          <div v-if="international.components && international.components >= .01">
            <dt>{{ t('Chip supply shortfall') }}</dt><dd>{{ percent.format(international.components) }}</dd>
          </div>
          <div v-if="international.union">
            <dt>{{ t('Local currency settlement') }} · {{ percent.format(international.union.settlementShare) }}</dt>
            <dd>{{ international.union.members.map(localCountry).join(', ') }}</dd>
          </div>
          <div v-for="c in international.channels" :key="c.partner">
            <dt>{{ localCountry(c.partner) }}</dt><dd>{{ t(c.status) }}</dd>
          </div>
          <div v-for="f in international.factions" :key="f.region">
            <dt>{{ localPlace(f.region) }} · {{ t(f.proclaimed ? 'Self-proclaimed state' : 'Faction control') }}</dt>
            <dd>{{ percent.format(f.control) }}<small v-if="f.recognition"> · {{ t('Recognised by') }} {{ localCountry(f.recognition) }}</small></dd>
          </div>
          <div v-for="m in international.missions" :key="m.kind + m.host + m.contributor">
            <dt>{{ t(m.kind) }} · {{ localCountry(m.contributor) }} → {{ localCountry(m.host) }}</dt>
            <dd>{{ numbers.format(m.personnel) }} {{ t('personnel') }} · {{ numbers.format(m.costUsd) }} mil. USD</dd>
          </div>
          <div v-for="r in international.rivers" :key="r.partner">
            <dt>{{ t('River flow shortfall') }} · {{ localCountry(r.partner) }}</dt>
            <dd>{{ percent.format(r.shortfall) }}<small v-if="r.treaty"> · {{ t('Water agreement') }}</small></dd>
          </div>
        </dl>
        <template v-if="profile.geopolitics.areas?.length">
          <h4>Regional flashpoints</h4>
          <dl>
            <div v-for="area in profile.geopolitics.areas" :key="area.name + area.partner">
              <dt>{{ t(area.name) }} · {{ localCountry(area.partner) }}</dt>
              <dd>{{ t('Tension') }} {{ numbers.format(area.tension) }} / 100
                <small v-if="area.kind === 'EEZ'"> · {{ t('Maritime influence') }} {{ numbers.format(area.control) }} %</small>
                <small v-else-if="area.share < 1 && area.kind !== 'Water'"> · {{ t('Control of disputed area') }} {{ numbers.format(area.control) }} %</small>
              </dd>
            </div>
          </dl>
        </template>
        <template v-if="profile.geopolitics.groups?.length">
          <h4>Armed organizations</h4>
          <dl>
            <div v-for="group in profile.geopolitics.groups" :key="group.name + group.region">
              <dt>{{ t(group.name) }} · {{ localPlace(group.region) }}</dt>
              <dd>{{ t('Strength') }} {{ numbers.format(group.strength) }} / 100 · {{ t('Local support') }} {{ numbers.format(group.support) }} / 100</dd>
            </div>
          </dl>
        </template>
        <template v-if="profile.geopolitics.incidents?.length">
          <h4>Recent incidents</h4>
          <ol class="conflict-timeline">
            <li v-for="event in profile.geopolitics.incidents" :key="event.on + event.cause + event.region + event.partner">
              {{ event.on }} · {{ t(event.cause) }} · {{ localCountry(event.partner) }} · {{ localPlace(event.region) }}
              <span v-if="event.organization"> · {{ t(event.organization) }}</span>
            </li>
          </ol>
        </template>
        <p v-for="issue in profile.geopolitics.issues" :key="issue.actor + '/' + issue.target">
          <strong>{{ localCountry(issue.actor) }} → {{ localCountry(issue.target) }}</strong>
          <template v-if="issue.region"> · {{ localPlace(issue.region) }}</template>
          <br>
          {{ [
            issue.claim && t('Territorial claim'),
            issue.baseValue && t('Foreign base'),
            issue.accessLoss && t('Loss of foreign basing rights'),
            issue.alliancePressure && t('Expansion of a rival alliance'),
            issue.realignment && t('Regional political realignment'),
            issue.minorityGrievance >= 10 && t('Minority grievances'),
            issue.exposed && t('Foreign interference exposed'),
            issue.sponsoring && t('Support for a regional movement'),
          ].filter(Boolean).join(' · ') }}
        </p>
      </details>
      <RegionalAgreements
        v-if="national && worldId === 'world-2000' && (profile.agreements?.length || profile.defensePacts?.length)"
        :key="'agreements-' + profile.countryId" :items="profile.agreements ?? []"
        :country="profile.countryId" :location="location" @map="emit('map', 'blocs')"
      />
      <template v-if="national && profile.defensePacts?.length">
        <h3>Defense pacts</h3>
        <details
          v-for="pact in profile.defensePacts" :key="pact.id" class="security-relation"
          :open="pact.member && pact.sessions.length > 0 || pact.review?.applications[0]?.stage === 'Invited' ||
            pact.review?.suspensions.some(s => s.country === profile?.countryId)"
        >
          <summary>
            <span>{{ t(pact.name) }}</span> · <span v-if="pact.dissolvedOn">Dissolved</span>
            <span v-else-if="pact.review?.suspensions.some(s => s.country === profile?.countryId)">Cooperation suspended</span>
            <span v-else-if="pact.review?.notices.some(s => s.country === profile?.countryId)">Withdrawal announced</span>
            <span
              v-else-if="!pact.member && pact.review?.applications[0]?.applicant === profile.countryId &&
                !pact.changes.some(c => c.countryId === profile?.countryId)"
            >{{ pact.review.applications[0].stage === 'Invited'
              ? t('Awaiting ratification') : t('Not admitted') }}</span>
            <span v-else-if="!pact.member">Former member</span>
            <span v-else>{{ pact.members.length }} · <span>Credibility</span> {{ numbers.format(pact.credibility) }} / 100</span>
          </summary>
          <p><span>Founded</span> {{ pact.since }} <span v-if="pact.dissolvedOn">– {{ pact.dissolvedOn }}</span></p>
          <p v-if="pact.members.length">{{ pact.members.map(localCountry).join(' · ') }}</p>
          <PactReview v-if="pact.review" :review="pact.review" :location="location" />
          <section v-for="session in pact.sessions" :key="session.id" class="notice">
            <strong>{{ session.activated ? 'Collective defense invoked' : 'Emergency treaty consultations' }}</strong>
            <p>{{ session.on }} · <span>War initiated by</span> · {{ localCountry(session.initiator) }}</p>
            <p><span>Defending country</span> · {{ localCountry(session.defender) }}</p>
            <dl>
              <div v-for="vote in session.decisions" :key="vote.countryId">
                <dt>{{ vote.countryId }}</dt><dd>{{ vote.decision }}</dd>
              </div>
            </dl>
          </section>
          <details v-if="pact.changes.length">
            <summary>Membership history</summary>
            <p v-for="change in pact.changes" :key="change.on + change.countryId">
              {{ change.on }} · {{ change.countryId }} · <span>{{ change.joined ? 'Joined defense pact' : 'Left defense pact' }}</span>
            </p>
          </details>
        </details>
      </template>
      <LinkedConflicts
        v-if="national && profile.network" :key="'network-' + profile.countryId"
        :network="profile.network" :country-id="profile.countryId" :world-id="worldId" :location="location"
        :revision="profile.revision" :editable="canNegotiate && paused && profile.revision === revision"
        @updated="emit('updated')" @inspect="inspectBattle"
      />
      <section v-if="national && coalitionWars.length" aria-label="War coalitions">
        <h3>War coalitions</h3>
        <WarCoalitions v-for="episode in coalitionWars" :key="episode.id" :episode="episode" :location="location" />
      </section>
      <CivilConflictPanel v-for="civil in profile.civilConflicts" :key="civil.warId" :civil="civil" />
      <h3 v-if="relations.length">Disputes and conflicts</h3>
      <p v-if="national && profile.crisisInvestmentRisk > 0">Crisis risk reduced planned industrial investment orders by {{ percent.format(profile.crisisInvestmentRisk) }} in the last settlement.</p>
      <p v-if="!national && !hasLocalRecords" class="comparison-note">No diplomatic records for this region.</p>
      <p v-if="national && !profile.network && !profile.agreements?.length && !hasLocalRecords && !profile.defensePacts?.length && !profile.relationships?.length && !profile.proposals.length && !profile.foodAid.length && !profile.guarantees.length && !profile.sanctions.length && !profile.mediationChannels.length && !profile.memberships.length && !profile.trade?.cases.length && !profile.trade?.forums.length">No active diplomatic records.</p>
      <details v-for="relation in relations" :key="relation.id" class="security-relation" :open="!!relation.warSince || relation.battles.length > 0">
        <summary>{{ localCountry(relation.partner) }} · {{ relationStatus(relation, 'Relations') }}</summary>
        <p>{{ relation.name }}</p>
        <p v-if="relation.signatories && relation.signatories.length > 1">
          <span>Joint declaration of war</span> · {{ relation.signatories.map(location).join(', ') }}
        </p>
        <p v-else-if="relation.initiator"><span>War initiated by</span> · {{ localCountry(relation.initiator) }}</p>
        <p v-for="council in relation.councils" :key="council.treaty">
          {{ council.on }} · <span>{{ council.treaty }}</span> · <span>{{ council.activated ? 'Collective defense invoked' : 'Emergency treaty consultations' }}</span>
        </p>
        <p v-if="relation.politics && relation.politics.cause !== relation.name">{{ relation.politics.cause }}</p>
        <dl>
          <div><dt>Current objective</dt><dd>{{ relation.objective }}</dd></div>
          <div><dt>Counterpart</dt><dd>{{ relation.counterpartObjective }}</dd></div>
          <div v-if="relation.politics?.regionalStrain"><dt>Regional strain</dt><dd>{{ numbers.format(relation.politics.regionalStrain) }} / 100</dd></div>
          <div v-if="relation.politics?.pressure && (!relation.warSince || relation.peaceOn)"><dt>Political pressure</dt><dd>{{ relation.politics.pressure }} / 100</dd></div>
        </dl>
        <p v-if="relation.politics?.acute && !relation.warSince"><b>Urgent crisis review</b></p>
        <p v-if="relation.politics?.lastBlock && (!relation.warSince || relation.peaceOn)">
          <b>Escalation deferred</b> · {{ relation.politics.lastBlock.on }} · {{ t(relation.politics.lastBlock.reason) }}
        </p>
        <p v-if="relation.politics?.demand">
          <b>{{ t(relation.politics.demand.request) }}</b>
          {{ localCountry(relation.politics.demand.issuer) }} → {{ localCountry(relation.politics.demand.target) }}
          · {{ t(relation.politics.demand.status) }} · {{ t('Deadline') }} {{ relation.politics.demand.deadline }}
        </p>
        <p v-if="relation.politics?.backing">
          <b>{{ t('Military assistance') }}</b>
          {{ localCountry(relation.politics.backing.sponsor) }} → {{ localCountry(relation.politics.backing.recipient) }}
          · {{ relation.politics.backing.months }} {{ t('months') }}
        </p>
        <details v-if="relation.politics?.timeline.length">
          <summary>Conflict timeline · {{ relation.politics.timeline.length }}</summary>
          <ol class="conflict-timeline">
            <li v-for="(entry, index) in relation.politics.timeline" :key="index">
              <time>{{ entry.on }}</time> {{ reportText(entry.decision) }}
            </li>
          </ol>
        </details>
        <details v-if="relation.politics?.responses.length">
          <summary>International responses · {{ relation.politics.responses.length }}</summary>
          <p v-for="response in relation.politics.responses" :key="response.countryId">
            {{ response.countryId }} · <span>{{ response.decision }}</span><br><small>{{ response.basis }} · {{ response.on }}</small>
          </p>
        </details>
        <dl>
          <div><dt>Toward partner</dt><dd>{{ numbers.format(relation.towardPartner) }}</dd></div>
          <div><dt>From partner</dt><dd>{{ numbers.format(relation.fromPartner) }}</dd></div>
          <div><dt>Government decision</dt><dd>{{ reportText(relation.decision) }}</dd></div>
          <template v-if="relation.campaign?.operation">
            <div><dt>Campaign type</dt><dd>{{ t(relation.campaign.operation) }}</dd></div>
            <div v-if="relation.campaign.destination"><dt>Destination</dt><dd>{{ localPlace(relation.campaign.destination) }}</dd></div>
            <div v-if="relation.campaign.stagingCountry"><dt>Transit country</dt><dd>{{ localCountry(relation.campaign.stagingCountry) }}</dd></div>
            <div v-if="relation.campaign.landingDays"><dt>Expeditionary combat days</dt><dd>{{ relation.campaign.landingDays }}</dd></div>
            <div v-if="relation.campaign.airDays"><dt>Air engagement days</dt><dd>{{ relation.campaign.airDays }}</dd></div>
            <div v-if="relation.campaign.maritimeDays"><dt>Naval engagement days</dt><dd>{{ relation.campaign.maritimeDays }}</dd></div>
          </template>
          <template v-if="relation.noFront">
            <div><dt>Conflict phase</dt><dd>{{ relation.phase ?? (relation.peaceOn ? 'Diplomatic resolution' : 'Diplomatic standoff') }}</dd></div>
            <template v-if="relation.campaign">
              <div><dt>Initiating side</dt><dd>{{ relation.campaign.initiators.map(localCountry).join(' + ') }}</dd></div>
              <div v-if="relation.campaign.allies.length">
                <dt>Defense coalition</dt><dd>{{ relation.campaign.allies.map(localCountry).join(' · ') }}</dd>
              </div>
              <div><dt>Overseas engagement days</dt><dd>{{ relation.campaign.contactDays }}</dd></div>
              <div v-if="!relation.campaign.operation"><dt>Of which supported by sea transport</dt><dd>{{ relation.campaign.maritimeDays }}</dd></div>
            </template>
            <div><dt>Days without fighting</dt><dd>{{ relation.quietDays }}</dd></div>
            <div><dt>Negotiating rounds</dt><dd>{{ relation.rounds }}</dd></div>
            <div v-if="relation.seaContactDays"><dt>Days in a shared sea sector</dt><dd>{{ relation.seaContactDays }}</dd></div>
          </template>
          <div v-if="relation.lastConsultation"><dt>Latest consultation</dt><dd>{{ relation.lastConsultation }}</dd></div>
          <div><dt>Status</dt><dd>{{ relationStatus(relation, 'Dispute') }}</dd></div>
          <div v-if="relation.surrender">
            <dt>{{ t(relation.surrender.signedOn ? relation.surrender.kind : 'Surrender talks') }}</dt>
            <dd>{{ relation.surrender.country }} · {{ relation.surrender.signedOn ?? relation.surrender.since }}
              <br>{{ t('Territory lost') }} {{ percent.format(relation.surrender.territoryLost) }}
              · {{ t('Population under occupation') }} {{ percent.format(relation.surrender.populationLost) }}</dd>
          </div>
          <div v-if="relation.warSince">
            <dt>{{ relation.underwayAtOpening ? 'War began' : 'Military action authorized' }}</dt>
            <dd>{{ relation.warStartKnown ? relation.warSince : 'Underway at scenario opening · exact start unrecorded' }}</dd>
          </div>
          <div v-if="relation.firstContact && !relation.underwayAtOpening">
            <dt>First armed contact</dt>
            <dd>{{ relation.firstContact }}<template v-if="relation.openingActions && relation.openingActions !== 'None'">
              · {{ openingActions(relation.openingActions) }}</template></dd>
          </div>
        </dl>
        <details v-if="relation.escalation.length">
          <summary>Escalation risk · {{ relation.escalation[0]?.towardPartner.level }} / {{ relation.escalation[0]?.fromPartner.level }}</summary>
          <table aria-label="Escalation assessments">
            <thead><tr><th>Date</th><th>Toward partner</th><th>From partner</th></tr></thead>
            <tbody>
              <tr v-for="review in relation.escalation" :key="review.on">
                <td>{{ review.on }}</td>
                <td v-for="(assessment, index) in [review.towardPartner, review.fromPartner]" :key="index">
                  {{ assessment.level }} · {{ numbers.format(assessment.risk) }} / 100
                  <small v-if="assessment.change">({{ assessment.change > 0 ? '+' : '' }}{{ numbers.format(assessment.change) }})</small>
                  <br>{{ assessment.reason }}
                </td>
              </tr>
            </tbody>
          </table>
        </details>
        <div v-for="item in relation.battles" :key="item.id">
          <button type="button" :data-battle="item.id" @click="inspectBattle(item.id, item.regionId)">{{ localPlace(item.region) }} · {{ item.status }} · {{ item.openedOn }}</button>
          <p>{{ item.activeDays }} active days<span v-if="item.pauseReason"> · {{ item.pauseReason }}</span></p>
        </div>
      </details>
      <CeasefirePanel
        v-if="profile.ceasefires.length" :key="'ceasefire-' + profile.countryId"
        :cases="profile.ceasefires" :country-id="profile.countryId" :world-id="worldId"
        :revision="profile.revision" :editable="canNegotiate && paused && profile.revision === revision"
        @updated="emit('updated')" @country="(id, name) => emit('diplomat', id, name)"
      />
      <component
        :is="national ? 'section' : 'details'" v-if="profile.relationships?.length" ref="bilateral"
        aria-label="Bilateral relations" class="bilateral-relations" :class="{ 'security-relation': !national }"
        :open="!national && restore?.bilateralOpen"
      >
        <h3 v-if="national">{{ countryName }} · Bilateral relations</h3>
        <summary v-else>{{ countryName }} · Bilateral relations</summary>
        <details class="folio">
          <summary>{{ copy('Relations and defence pacts on the map','Vztahy a obranné smlouvy na mapě') }}</summary>
          <InsetAtlas wide :ids="relationships.map(i=>i.countryId)" :label="t('Bilateral relations')" :colors="Object.fromEntries(relationships.map(i=>[i.countryId,i.towardPartner>25?'#14584d':i.towardPartner< -25?'#a3341c':'#d7c697']))" />
          <small>{{ copy('From our perspective · green above 25, red below −25, sand in between','Z našeho pohledu · zelená nad 25, červená pod −25, písková mezi nimi') }}</small>
          <details v-for="pact in profile.defensePacts?.filter(p=>p.member&&!p.dissolvedOn)" :key="pact.id">
            <summary>{{ t(pact.name) }} · {{ pact.members.length }}</summary>
            <InsetAtlas wide :label="t(pact.name)" :ids="pact.members" :routes="pact.members.filter(id=>id!==profile!.countryId).map(id=>[profile!.countryId,id])" />
          </details>
        </details>
        <label class="relationship-search">
          Find a country
          <input v-model="relationshipFilter" type="search" placeholder="Name or code">
        </label>
        <p v-if="!relationships.length" role="status">No countries match this search.</p>
        <template v-else>
          <table aria-label="Bilateral relations">
            <thead>
              <tr>
                <th
                  v-for="{ key, label } in relationshipColumns" :key="key" scope="col"
                  :aria-sort="relationshipSort.key === key ? relationshipSort.ascending ? 'ascending' : 'descending' : undefined"
                >
                  <button
                    type="button" class="text-button" :title="t(nextAscending(key) ? 'Sort ascending' : 'Sort descending')"
                    @click="sortRelationships(key)"
                  >
                    {{ label }}
                    <span aria-hidden="true">{{ relationshipSort.key === key ? relationshipSort.ascending ? '↑' : '↓' : '↕' }}</span>
                  </button>
                </th>
                <th v-if="intervention" scope="col">Trust</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="item in relationships.slice(0, relationshipLimit)" :key="item.countryId">
                <th scope="row">{{ localCountry(item.country) }}</th>
                <td v-if="intervention && editing?.partner === item.countryId" colspan="3">
                  <InlineIntervention v-bind="intervention" :inline="editing" @close="editing = undefined" @applied="emit('applied')" />
                </td>
                <template v-else>
                  <td><meter min="-100" max="100" :value="item.towardPartner" style="width:36px;margin-right:6px" :aria-label="t('Toward partner')" />{{ score.format(item.towardPartner) }}
                    <button
                      v-if="intervention" type="button" class="text-button edit-stat"
                      :aria-label="t('Change opinion of') + ' ' + localCountry(item.country)"
                      @click="editing = { metric: 'opinion', partner: item.countryId, value: item.towardPartner }"
                    >±</button>
                  </td>
                  <td>{{ score.format(item.fromPartner) }}</td>
                  <td v-if="intervention"><CreditButton :partner="item.countryId" :subject="localCountry(item.country)" metric="trust" /></td>
                </template>
              </tr>
            </tbody>
          </table>
          <button v-if="relationships.length > relationshipLimit" type="button" @click="relationshipLimit += relationshipPageSize">
            Show more countries · {{ numbers.format(relationships.length - relationshipLimit) }} remaining
          </button>
        </template>
      </component>
      <template v-if="profile.occupations.length">
        <h3>Military occupation</h3>
        <dl>
          <div v-for="item in profile.occupations" :key="item.regionId">
            <dt>{{ localPlace(item.region) }}</dt>
            <dd>{{ item.controller }} controls the region since {{ item.since }}. Sovereignty belongs to {{ item.sovereign }}.
              <span v-if="item.resistance != null"> <span>Resistance</span> {{ percent.format(item.resistance) }}</span>
              <strong v-if="item.disrupted">Production disrupted</strong>
              <span v-if="item.cessionOn"> Transfer by agreement on {{ item.cessionOn }}.</span>
              <span v-else-if="item.withdrawalOn"> <span>Agreed withdrawal deadline</span> {{ item.withdrawalOn }}</span>
            </dd>
            <dd v-if="canNegotiate && item.negotiable && !openOffer(item.regionId, item.battleId)">
              <fieldset class="formation-orders" :disabled="!paused || sendingPeace || profile.revision !== revision">
                <legend>Territorial proposal</legend>
                <label>
                  Terms for {{ localPlace(item.region) }}
                  <select v-model="territorialTerms[item.regionId]">
                    <option :value="undefined">Choose terms</option>
                    <option v-for="(label, value) in termLabel" :key="value" :value="value">{{ label }}</option>
                  </select>
                </label>
                <button type="button" :disabled="!territorialTerms[item.regionId]" @click="submitPeace('peace-propose', item.regionId)">
                  Propose terms
                </button>
              </fieldset>
              <p v-if="!paused">Pause the world to propose terms.</p>
            </dd>
          </div>
        </dl>
      </template>
      <template v-if="national && profile.mediationChannels.length">
        <h3>Mediation channels</h3>
        <dl>
          <div v-for="item in profile.mediationChannels" :key="item.channel.id">
            <dt>{{ item.channel.title }}</dt>
            <dd>{{ item.channel.mediator }} · {{ item.dispute }} · {{ item.active ? 'Available' : 'Inactive' }}</dd>
            <dd>Available from {{ item.channel.from }}<template v-if="item.channel.until"> until {{ item.channel.until }}</template>.</dd>
            <dd v-if="item.active">Support for talks · {{ numbers.format(item.channel.politicalSupport) }}</dd>
          </div>
        </dl>
      </template>
      <template v-if="profile.territorialOffers.length">
        <h3>Territorial negotiations</h3>
        <section v-for="item in profile.territorialOffers" :key="item.offer.id" class="security-relation">
          <h4>{{ localPlace(item.region) }}</h4>
          <p>{{ termLabel[item.offer.term] }} · {{ item.status }}</p>
          <p>{{ localCountry(item.proposer) }} proposed the clause to {{ localCountry(item.recipient) }} on {{ item.offer.proposedOn }}.</p>
          <p v-if="item.offer.respondedOn">Response on {{ item.offer.respondedOn }}.</p>
          <p v-if="item.offer.settledOn">Peace agreement on {{ item.offer.settledOn }}.</p>
          <template
            v-if="canNegotiate && item.offer.canRespond && profile.occupations.some(occupation =>
              occupation.battleId === item.offer.battleId && occupation.negotiable)"
          >
            <fieldset
              v-if="profile.countryId === item.offer.recipient" class="formation-orders"
              :disabled="!paused || sendingPeace || profile.revision !== revision"
            >
              <legend>Respond to the proposal</legend>
              <button type="button" @click="submitPeace('peace-accept', item.offer.regionId, item.offer.id)">Accept terms</button>
              <button type="button" @click="submitPeace('peace-decline', item.offer.regionId, item.offer.id)">Decline terms</button>
            </fieldset>
            <button v-else type="button" @click="emit('diplomat', item.offer.recipient, item.recipient)">
              Open {{ localCountry(item.recipient) }} diplomacy
            </button>
          </template>
        </section>
      </template>
      <p v-if="peaceError" role="alert">{{ peaceError }}</p>
      <template v-if="profile.administration.length">
        <h3>Regional administration</h3>
        <details v-for="item in profile.administration" :key="item.regionId" class="security-relation">
          <summary>{{ localPlace(item.region) }} · {{ item.administrator }}</summary>
          <p>{{ item.basis }}</p>
          <dl>
            <div><dt>Sovereignty under the agreement</dt><dd>{{ item.sovereign }}</dd></div>
            <div><dt>Current administrator</dt><dd>{{ item.administrator }}</dd></div>
            <div><dt>Accounting authority</dt><dd>{{ item.accountingAuthority }}</dd></div>
            <div><dt>Effective from</dt><dd>{{ item.effectiveOn }}</dd></div>
          </dl>
        </details>
      </template>
      <NuclearAffairsPanel
        v-if="profile.nuclearAffairs && national && !strategicPriority" :affairs="profile.nuclearAffairs"
        :currency="profile.currencyId" :rate="profile.unitsPerDollar"
      />
      <template v-if="national && memberships.length">
        <h3>Organization membership</h3>
        <MembershipTable :rows="memberships" aria-label="Organization membership" />
      </template>
      <template v-if="profile.coalitionInvolvement.length">
        <h3>Coalition commitments</h3>
        <section v-for="item in profile.coalitionInvolvement" :key="item.battleId + '/' + item.joinedOn" class="security-relation">
          <h4>{{ item.war }}</h4>
          <p>{{ item.ally }} · {{ item.joinedOn }}<template v-if="item.leftOn"> – {{ item.leftOn }}</template></p>
          <p>{{ item.reason }}</p>
          <button type="button" :data-battle="item.battleId" @click="inspectBattle(item.battleId, item.regionId)">{{ localPlace(item.region) }} · {{ item.status }}</button>
        </section>
      </template>
      <template v-if="national && profile.guarantees.length">
        <h3>Explicit deterrence guarantees</h3>
        <dl>
          <div v-for="item in profile.guarantees" :key="[item.title, item.provider, item.recipient, item.since].join('/')">
            <dt>{{ item.title }} · {{ item.active ? 'In effect' : 'Expired' }}</dt>
            <dd>{{ localCountry(item.provider) }} → {{ localCountry(item.recipient) }} · {{ percent.format(item.credibility) }} credibility
              <br>{{ item.since }}<span v-if="item.until"> – {{ item.until }}</span></dd>
          </div>
        </dl>
      </template>
      <template v-if="national && profile.proposals.length">
        <h3>International proposals</h3>
        <details v-for="proposal in profile.proposals" :key="proposal.id" class="security-relation">
          <summary>{{ proposal.title }} · {{ proposal.status }}</summary>
          <p>{{ proposal.body }} · Version {{ proposal.version }}</p>
          <dl>
            <div><dt>Sponsor</dt><dd>{{ proposal.sponsor }}</dd></div>
            <div><dt>Proposed / vote</dt><dd>{{ proposal.proposedOn }} / {{ proposal.voteOn }}</dd></div>
            <div><dt>Voting rule</dt><dd>{{ voteRules[proposal.rule] }}</dd></div>
            <div><dt>Legal effect</dt><dd>{{ proposal.legalEffect }}</dd></div>
            <div v-if="proposal.vetoes.length"><dt>Vetoes</dt><dd>{{ proposal.vetoes.map(localCountry).join(', ') }}</dd></div>
            <div v-if="proposal.mediationOffered"><dt>Follow-up</dt><dd>Mediation offered to the parties</dd></div>
          </dl>
          <table v-if="proposal.votes.length" :aria-label="t('Roll call for') + ' ' + t(proposal.title)">
            <thead><tr><th>Member</th><th>Vote</th><th>Reason</th></tr></thead>
            <tbody><tr v-for="vote in proposal.votes" :key="vote.countryId">
              <td>{{ localCountry(vote.country) }}<small v-if="vote.permanent"> · permanent</small></td>
              <td>{{ voteChoices[vote.choice] }}</td><td>{{ vote.reason }}</td>
            </tr></tbody>
          </table>
        </details>
      </template>
      <TradePanel
        v-if="national && profile.trade && (profile.trade.forums.length || profile.trade.cases.length || profile.trade.archive.length)"
        :key="profile.countryId" :docket="profile.trade" :country-id="profile.countryId" :world-id="worldId"
        :revision="profile.revision" :editable="canTrade && paused && profile.revision === revision"
        @updated="emit('updated')" @country="(id, name) => emit('diplomat', id, name)"
      />
      <section v-if="profile.transportRestrictions.length" aria-label="Conflict transport restrictions">
        <h3>Conflict transport restrictions</h3>
        <dl>
          <div v-for="restriction in profile.transportRestrictions" :key="restriction.id">
            <dt>{{ restriction.terminal }} · {{ restriction.issuer ? 'Naval blockade' : 'Conflict disruption' }}</dt>
            <dd>
              <template v-if="restriction.issuer">{{ restriction.issuer }} · </template>
              {{ restriction.active ? 'In effect since' : 'Inactive since' }} {{ restriction.changedOn }}
              <template v-if="restriction.active">
                · {{ percent.format(restriction.lostShare) }} of capacity unavailable
                <template v-if="restriction.until"> · Scheduled end {{ restriction.until }}</template>
              </template>
            </dd>
          </div>
        </dl>
      </section>
      <template v-if="national && profile.foodAid.length">
        <h3>Humanitarian food aid</h3>
        <details v-for="program in profile.foodAid" :key="program.id" class="security-relation">
          <summary>{{ localCountry(program.donor) }} → {{ localCountry(program.recipient) }} · {{ program.status }}</summary>
          <p>{{ program.purpose }}</p>
          <dl>
            <div><dt>Origin → destination</dt><dd>{{ program.origin }} → {{ program.destination }}</dd></div>
            <div><dt>Pledged on {{ program.pledgedOn }}</dt><dd>{{ numbers.format(program.pledgedUnits) }} food units</dd></div>
            <div><dt>Delivered</dt><dd>{{ numbers.format(program.delivered) }} food units</dd></div>
            <div><dt>Monthly delivery capacity</dt><dd>{{ numbers.format(program.monthlyCapacity) }} food units</dd></div>
            <div><dt>Recipient's trust in donor</dt><dd>+{{ numbers.format(program.recipientTrust) }}</dd></div>
          </dl>
          <ul v-if="program.deliveries.length">
            <li v-for="delivery in program.deliveries" :key="delivery.month">
              {{ delivery.reportedOn }} · {{ numbers.format(delivery.units) }} food units received
            </li>
          </ul>
        </details>
      </template>
      <template v-if="national && profile.sanctions.length">
        <Signals
          :title="copy('Sanctions · restricted share','Sankce · omezený podíl')" :limit="1" :format="percent.format"
          :rows="profile.sanctions.map(s=>({name:localCountry(s.issuer)+' → '+localCountry(s.target),value:s.restrictedShare,detail:s.record.lastSettledMonth?s.record.lastSettledMonth.slice(0,7)+' · '+numbers.format(s.record.lastContractUnitsRestricted)+' '+t('units'):undefined}))"
        />
        <h3>Economic sanctions</h3>
        <details v-for="item in profile.sanctions" :key="item.record.id" class="security-relation">
          <summary>{{ localCountry(item.issuer) }} → {{ localCountry(item.target) }} · {{ item.record.endedOn ? 'Ended' : item.record.implementedOn ? 'In effect' : 'Approved' }}</summary>
          <p>{{ item.purpose }}</p>
          <dl>
            <div><dt>{{ item.instrument === 'Staples' ? 'Commercial food restrictions' : 'Energy export restrictions' }}</dt><dd>{{ percent.format(item.restrictedShare) }}</dd></div>
            <div><dt>Approved</dt><dd>{{ item.record.approvedOn }}</dd></div>
            <div v-if="item.record.implementedOn"><dt>Implemented</dt><dd>{{ item.record.implementedOn }}</dd></div>
            <div><dt>{{ item.record.reviewedOn ? 'Reviewed' : 'Review scheduled' }}</dt><dd>{{ item.record.reviewedOn ?? item.reviewOn }}</dd></div>
            <div><dt>{{ item.record.endedOn ? 'Ended' : 'Scheduled end' }}</dt><dd>{{ item.record.endedOn ?? item.scheduledEnd }}</dd></div>
            <div><dt>Exemptions</dt><dd>{{ item.exemptions }}</dd></div>
            <div v-if="item.record.lastSettledMonth"><dt>Contract volume restricted</dt>
              <dd>{{ numbers.format(item.record.lastContractUnitsRestricted) }} units · {{ item.record.lastSettledMonth.slice(0, 7) }}</dd>
            </div>
          </dl>
        </details>
      </template>
      <template v-if="profile.reconstructionGrants.length">
        <h3>Reconstruction financing</h3>
        <dl>
          <div v-for="grant in profile.reconstructionGrants" :key="grant.id">
            <dt>{{ localPlace(grant.region) }}</dt>
            <dd>{{ numbers.format(grant.pledgedMillionsUsd) }} million USD pledged · {{ numbers.format(grant.record?.spentMillionsUsd ?? 0) }}
              million USD paid</dd>
          </div>
        </dl>
      </template>
      <button v-if="!national" type="button" class="overview-link" @click="emit('diplomat', profile.countryId, countryName)">
        {{ countryName }} · <span>Diplomacy</span> →
      </button>
      <details v-if="profile.periodEvidence.length" class="security-relation">
        <summary>Historical events</summary>
        <ul>
          <li v-for="item in profile.periodEvidence" :key="[item.kind, item.on].join('/')">
            {{ item.on }} · {{ item.kind }} · {{ item.title }}
          </li>
        </ul>
      </details>
    </template>
  </section>
</template>

<style scoped>
.field-replay { display: grid; gap: .35rem; margin-top: 1rem; }
.field-replay input { width: 100%; margin: 0; cursor: ew-resize; }
</style>
