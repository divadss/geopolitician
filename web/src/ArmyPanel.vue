<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { copy } from './folio'
import { numberFormat } from './format'
import { computed, nextTick, ref, shallowRef, watch } from 'vue'
import { request } from './api'
import type { RegionalArmy } from './api'
import { flagAsset } from './map-assets'
import { t } from './observer/locale'
import { displayCountry } from './observer/preferences'
import { localPlace } from './observer/place-names'
import CarrierAircraft from './CarrierAircraft.vue'
import { equipmentNames, hasAirDefense, visibleEquipment } from './equipment'
import EquipmentTable from './EquipmentTable.vue'

const props = defineProps<{
  worldId: string; countryId: string; regionId: string; archiveDate: string; revision: number; canControl: boolean; paused: boolean
  fleetOnly?: boolean
}>()
const emit = defineEmits<{ defense: [id: string, name: string]; ordered: [] }>()
const army = shallowRef<RegionalArmy>()
const countryName = computed(() => army.value ? displayCountry({ id: army.value.countryId, name: army.value.country }) : '')
const error = ref('')
const splitPersonnel = ref<number>()
const mergePartner = ref('')
const selectedAction = ref<{ id: string; kind: 'army-split' | 'army-merge' }>()
type Formation = RegionalArmy['formations'][number]
const orderMessage = ref('')
const orderPending = ref(false)
const orderForms = ref<HTMLFormElement[]>([])
function cancelOrder() {
  selectedAction.value = undefined
  orderMessage.value = ''
}
watch([() => props.archiveDate, () => props.paused, () => props.canControl], cancelOrder)

function beginOrder(id: string, kind: 'army-split' | 'army-merge') {
  orderMessage.value = ''
  splitPersonnel.value = undefined
  mergePartner.value = ''
  selectedAction.value = { id, kind }
  void nextTick(() => orderForms.value[0]?.querySelector<HTMLElement>('input, select')?.focus())
}
const formations = computed(() => {
  const all = army.value?.formations ?? []
  return props.fleetOnly ? all.filter(item => item.branch === 'Navy' && item.personnel > 0) : all
})
const personnel = computed(() => {
  if (!army.value) return 0
  if (!props.fleetOnly) return army.value.personnel
  return army.value.units.reduce((total, unit) => total + (unit.branch === 'Navy' ? unit.personnel : 0), 0)
})
const traveling = computed(() => formations.value.reduce((sum, item) => sum + (item.movement ? item.personnel : 0), 0))
const categories = ['SurfaceShips', 'AircraftCarriers', 'Submarines'] as const
const inventory = computed(() => visibleEquipment(army.value?.equipment ?? []))
const vessels = computed(() => categories.map(category => {
  const entries = inventory.value.filter(item => item.category === category && (item.count != null || item.level != null))
  const count = entries.some(item => item.count != null)
    ? entries.reduce((sum, item) => sum + (item.count ?? 0), 0) : null
  return { category, count, entries }
}).filter(item => item.entries.length))
const equipment = computed(() => props.fleetOnly ? vessels.value.flatMap(item => item.entries) : inventory.value)
const airDefense = computed(() => {
  const defense = army.value?.airDefense
  return !props.fleetOnly && defense && hasAirDefense(defense) ? defense : null
})
const number = numberFormat()
const branches: Record<string, string> = {
  Land: 'Ground forces', Navy: 'Naval forces', Air: 'Air forces', Joint: 'Joint services',
  Strategic: 'Strategic personnel', Unallocated: 'Service unclassified',
}
const movements = { Transfer: 'Moving to', Deployment: 'Deploying to', Return: 'Returning to', Cruise: 'Sailing to' }
const unitTypes: Record<string, string> = {
  Land: 'Infantry, engineers and ground support',
  Navy: 'Crews and shore support',
  Air: 'Aircrew and ground support',
  Joint: 'Command, logistics and medical support',
}

function canEdit(item: Formation) {
  return !props.fleetOnly && props.canControl && !props.archiveDate && props.paused && army.value?.commandable &&
    army.value.revision === props.revision && army.value.countryId === props.countryId &&
    item.personnel > 0 && !item.movement && !item.mission && !item.equipmentCrew && !item.detachment
}

function partners(item: Formation) {
  if (item.hasDetachments) return []
  return army.value?.formations.filter(other => other.id !== item.id && !other.hasDetachments && canEdit(other) &&
    other.branch === item.branch && other.mobility === item.mobility && other.serviceType === item.serviceType &&
    other.homeRegionId === item.homeRegionId) ?? []
}

async function sendOrder(kind: 'army-split' | 'army-merge', item: Formation, fields: {
  personnel?: number; mergeWith?: string
}) {
  if (!army.value || !canEdit(item) || orderPending.value) return
  orderPending.value = true
  orderMessage.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        id: crypto.randomUUID(), kind, army: {
          countryId: props.countryId, formationId: item.id, expectedRevision: army.value.revision, ...fields,
        },
      }),
    })
    selectedAction.value = undefined
    orderMessage.value = 'Formation order recorded.'
    emit('ordered')
  } catch (reason) {
    orderMessage.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    orderPending.value = false
  }
}

watch(() => [props.worldId, props.countryId, props.regionId, props.archiveDate, props.revision, props.paused, props.canControl],
  async (keys, previous, onCleanup) => {
    const controller = new AbortController()
    onCleanup(() => controller.abort())
    if (!previous || keys.slice(0, 4).some((value, index) => value !== previous[index])) army.value = undefined
    error.value = ''
    const base = '/' + [props.worldId, 'armies', props.countryId, props.regionId].map(encodeURIComponent).join('/')
    const query = props.archiveDate ? '?' + new URLSearchParams({ date: props.archiveDate }) : ''
    try {
      const result = await request<RegionalArmy>(base + query, { signal: controller.signal })
      if (!controller.signal.aborted) army.value = result
    } catch (reason) {
      if (!controller.signal.aborted) error.value = reason instanceof Error ? reason.message : String(reason)
    }
  }, { immediate: true })

</script>

<template>
  <section class="security-panel force-panel" :class="{ naval: fleetOnly }" :aria-label="t(fleetOnly ? 'Naval fleet' : 'Regional army')">
    <p v-if="error" role="status">{{ error }}</p>
    <template v-else-if="army">
      <div class="force-summary">
        <h3>
          <svg v-if="army.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(army.flag)" width="100%" height="100%" /></svg>
          {{ countryName }}
        </h3>
        <dl v-if="personnel" class="force-total">
          <div>
            <dt>{{ t(fleetOnly ? 'Naval personnel' : 'Total personnel') }}</dt>
            <dd>{{ number.format(personnel) }}</dd>
          </div>
        </dl>
      </div>
      <p v-if="army.seaAreaKm2">Sea region · {{ number.format(Math.round(army.seaAreaKm2)) }} km²</p>
      <p v-if="!personnel" role="status">
        {{ t(fleetOnly ? 'No fleet from this country is present in this area.' : 'No active personnel from this country in the region.') }}
      </p>
      <dl v-if="fleetOnly && personnel && vessels.length" class="vessel-totals">
        <div v-for="item in vessels" :key="item.category">
          <dt>{{ t(equipmentNames[item.category]) }}</dt>
          <dd>{{ item.count == null ? '—' : number.format(item.count) }}</dd>
        </div>
      </dl>
      <p v-if="traveling" class="stationed">
        <strong>{{ number.format(personnel - traveling) }}</strong> {{ t('stationed in the region') }}
        · <strong>{{ number.format(traveling) }}</strong> {{ t('in transit') }}
      </p>
      <slot />
      <template v-if="!fleetOnly || personnel">
        <section v-if="formations.length" class="formations">
          <h3>{{ t(fleetOnly ? 'Naval formations' : 'Formations') }} <span>{{ number.format(formations.length) }}</span></h3>
          <details>
            <summary>{{ copy('Force structure','Struktura sil') }}</summary>
            <Signals
              v-for="branch in [...new Set(formations.map(f=>f.branch))]" :key="branch" kind="flow" :title="t(branches[branch]??branch)" :format="number.format"
              :rows="formations.filter(f=>f.branch===branch).map((f,i)=>({name:(i+1)+' · '+localPlace(f.home)+' · '+t(f.mobility??f.serviceType??branch),value:f.personnel,detail:t('Fatigue')+' '+Math.round(f.fatigue)+' / 100'}))"
            />
          </details>
          <table :aria-label="t(fleetOnly ? 'Naval formations' : 'Formation roster')">
            <thead>
              <tr>
                <th scope="col">{{ t(fleetOnly ? 'Home base' : 'Service') }}</th>
                <th scope="col">Status</th>
                <th scope="col">Personnel</th>
              </tr>
            </thead>
            <tbody v-for="item in formations" :key="item.id">
              <tr>
                <th scope="row">
                  <template v-if="fleetOnly">{{ localPlace(item.home) }}</template>
                  <template v-else>
                    {{ t(item.equipmentCrew ? 'Equipment crew' : (branches[item.branch] ?? item.branch)) }}
                    <small v-if="item.branch === 'Land' && !item.equipmentCrew">{{ t(item.mobility ?? 'Infantry') }}</small>
                  </template>
                  <small v-if="item.detachment">{{ t('detachment') }}</small>
                </th>
                <td>
                  <span v-if="item.movement" class="active-status">
                    {{ t(fleetOnly ? 'Sailing to' : movements[item.movement.purpose]) }} {{ localPlace(item.movement.destination) }}
                  </span>
                  <span v-else-if="item.mission" class="active-status">
                    {{ t(item.branch !== 'Land' ? 'Supporting' : item.mission.defending ? 'Defending' : 'Deployed in') }} {{ localPlace(item.mission.region) }}
                  </span>
                  <span v-else-if="!item.resting" class="stationary">Stationed</span>
                  <small v-if="item.resting">Resting</small>
                  <small v-if="item.fatigue > 0">Fatigue {{ Math.round(item.fatigue) }} / 100</small>
                </td>
                <td class="strength">
                  <strong>{{ number.format(item.personnel) }}</strong>
                  <span v-if="formations.length > 1 && personnel" aria-hidden="true"><i :style="{ width: item.personnel / personnel * 100 + '%' }" /></span>
                </td>
              </tr>
              <tr v-if="canEdit(item) && (item.personnel > 1 || partners(item).length)" class="orders">
                <td colspan="3">
                  <template v-if="selectedAction?.id !== item.id">
                    <button
                      v-if="item.personnel > 1" type="button" class="text-button" :disabled="orderPending"
                      @click="beginOrder(item.id, 'army-split')"
                    >Split</button>
                    <button
                      v-if="partners(item).length" type="button" class="text-button" :disabled="orderPending"
                      @click="beginOrder(item.id, 'army-merge')"
                    >Merge</button>
                  </template>
                  <form
                    v-else ref="orderForms" class="formation-orders" @keydown.esc.stop.prevent="!orderPending && cancelOrder()"
                    @submit.prevent="selectedAction.kind === 'army-split'
                      ? sendOrder('army-split', item, { personnel: splitPersonnel })
                      : sendOrder('army-merge', item, { mergeWith: mergePartner })"
                  >
                    <label v-if="selectedAction.kind === 'army-split'">Personnel to split off
                      <input v-model.number="splitPersonnel" type="number" min="1" :max="item.personnel - 1" required>
                    </label>
                    <label v-else>Formation to merge
                      <select v-model="mergePartner" required>
                        <option value="" disabled>Choose a formation</option>
                        <option v-for="other in partners(item)" :key="other.id" :value="other.id">
                          {{ branches[other.branch] }} · {{ number.format(other.personnel) }}
                        </option>
                      </select>
                    </label>
                    <div>
                      <button type="submit" :disabled="orderPending">{{ selectedAction.kind === 'army-split' ? 'Confirm split' : 'Confirm merge' }}</button>
                      <button type="button" class="text-button" :disabled="orderPending" @click="cancelOrder">Cancel</button>
                    </div>
                  </form>
                </td>
              </tr>
            </tbody>
          </table>
          <p v-if="orderMessage" role="status">{{ orderMessage }}</p>
        </section>
        <details v-if="!fleetOnly && army.units.length" class="service-details">
          <summary>Personnel by service</summary>
          <table aria-label="Types of units">
            <thead><tr><th scope="col">Service</th><th scope="col">Unit types</th><th scope="col">Personnel</th></tr></thead>
            <tbody>
              <tr v-for="unit in army.units" :key="unit.branch">
                <th scope="row">{{ branches[unit.branch] ?? unit.branch }}</th>
                <td>{{ unitTypes[unit.branch] ?? 'Support personnel' }}</td>
                <td>{{ number.format(unit.personnel) }}</td>
              </tr>
            </tbody>
          </table>
        </details>
        <CarrierAircraft v-if="fleetOnly" :groups="army.carrierAirGroups" />
        <section v-if="equipment.length || airDefense" :aria-label="t(fleetOnly ? 'Fleet equipment' : 'Regional equipment')">
          <h3>{{ t(fleetOnly ? 'Fleet equipment' : 'Regional equipment') }}</h3>
          <EquipmentTable :equipment="equipment" :air-defense="airDefense" :by-group="fleetOnly" />
        </section>
      </template>
      <button type="button" class="overview-link" @click="emit('defense', army.countryId, army.country)">
        National military overview
        <span aria-hidden="true">&rarr;</span>
      </button>
    </template>
    <p v-else role="status">{{ t(fleetOnly ? 'Loading fleet…' : 'Loading regional army…') }}</p>
  </section>
</template>

<style scoped>
.force-panel { padding-top: 16px; --accent: var(--gold); overflow-wrap: anywhere; container-type: inline-size; }
.force-panel.naval { --accent: #82d8ff; }
:global(:root[data-theme=light] .force-panel.naval) { --accent: #08648f; }
.force-summary, .force-panel h3 { display: flex; align-items: center; gap: 10px; }
.force-summary { justify-content: space-between; padding-bottom: 12px; border-bottom: 1px solid var(--line); }
.force-summary h3 { min-width: 0; }
.force-summary svg { width: 28px; height: 21px; flex: none; border-radius: 2px; }
.force-panel .force-total { margin: 0; text-align: right; }
.force-total > div, .vessel-totals > div { display: block; border: 0; padding: 0; }
.force-total dd { color: var(--accent); font-size: 1.85em; font-weight: 650; line-height: 1.18; white-space: nowrap; }
.vessel-totals { display: grid; grid-auto-flow: column; grid-auto-columns: minmax(0,1fr); gap: 10px; }
.vessel-totals > div { display: flex; align-items: start; flex-direction: column; gap: 2px; }
.vessel-totals > div + div { border-left: 1px solid var(--line); padding-left: 10px; }
.vessel-totals dd { font-weight: 600; font-size: 1.25em; }
.stationed { padding-top: 8px; color: var(--muted); }
.stationed strong { color: var(--text); }
.force-panel > section { margin-top: 16px; }
.force-panel h3 { font-size: 1.08em; }
.force-panel .force-summary h3 { font-size: 1.24em; }
.formations h3 span { color: var(--muted); font-weight: 500; font-size: .88em; }
.force-panel :deep(table) { margin-top: 7px; }
.force-panel :deep(th), .force-panel :deep(td) { padding: 7px 8px; vertical-align: middle; }
.force-panel :deep(th[scope=row]) { color: var(--text); font-weight: 550; }
.force-panel :deep(.equipment-inventory.grouped td) { padding-block: 4px; }
.formations th:nth-child(2), .formations td:nth-child(2), .service-details :is(th,td):nth-child(2) { text-align: left; }
.formations small { display: block; color: var(--muted); font-weight: 400; }
.stationary { color: var(--muted); }
.active-status { color: var(--mint); font-weight: 550; }
.strength { width: 22%; white-space: nowrap; }
.strength span { display: block; margin: 4px 0 0 auto; max-width: 6rem; height: 3px; border-radius: 3px; background: var(--line); overflow: hidden; }
.strength i { display: block; background: var(--accent); height: 100%; }
.formations .orders td { padding-block: 2px; }
.orders .text-button { min-height: 32px; padding-inline: 8px; }
.orders .text-button + .text-button { margin-left: .75rem; }
.force-panel .service-details { margin-top: 0; }
.service-details summary { padding: 8px 0; }
.force-panel .overview-link { display: flex; justify-content: space-between; align-items: center; width: 100%; font-size: .97em; margin-top: 12px; padding: 8px; }
.overview-link span { font-size: 1.25em; }
@container (max-width: 400px) {
  .force-panel :deep(th), .force-panel :deep(td) { padding-inline: 4px; }
  .force-panel :deep(.equipment-inventory thead th:last-child) { overflow-wrap: normal; font-size: .92em; }
}
</style>
