<script setup lang="ts">
import CreditButton from './CreditButton.vue'
import { percentLabel, numberFormat } from './format'
import { copy } from './folio'
import { t } from './observer/locale'
import { distanceKm } from './observer/geography-data'
import { fold } from './observer/preferences'
import { terminalPosition } from './port-points'
import RoutePages from './RoutePages.vue'
import TerminalRoutes from './TerminalRoutes.vue'
import type { TerminalOrigin } from './terminal-movements'
import { computed, ref, watch } from 'vue'
import { localPlace, localTerritory } from './observer/place-names'
import PortDetail from './PortDetail.vue'
import type { CivilTransport, Country, Region, TerminalTraffic, TerminalVolumes } from './api'

const props = defineProps<{
  country: Country
  region: Region | undefined
  transport: CivilTransport | null
  selectedTerminal: string
  resume?: TerminalOrigin
}>()
const emit = defineEmits<{ cause: [id: string]; terminal: [id: string]; nearby: [id:string, region:string]; visit:[id:string,region:string,origin:TerminalOrigin] }>()
const numbers = numberFormat({ maximumFractionDigits: 2 })
const scope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(region => region.id)))
const terminals = computed(() => props.transport?.terminals.filter(item => scope.value.has(item.terminal.regionId)) ?? [])
const locations = computed(() => new Map(props.transport?.terminals.map(item => [item.terminal.id, item.terminal])))
const groups = computed(() => (['airport','port'] as const).map(mode => {
  const items = terminals.value.filter(t => t.terminal.mode === mode).map(({ terminal:item }) =>
    ({ item, name:localPlace(item.name), region:localTerritory(item.regionId) }))
  const counts = new Map<string,number>()
  for (const {name} of items) counts.set(name, (counts.get(name) ?? 0) + 1)
  return {
    title:mode === 'airport' ? copy('Airports','Letiště') : copy('Ports','Přístavy'),
    items:items.map(({item,name,region}) => ({
      item, region, title:counts.get(name)! > 1 ? name + ' · ' + region : name,
    })).sort((a,b) => a.title.localeCompare(b.title)),
  }
}).filter(group => group.items.length))
const nearby = computed(() => {
  const centre = props.region
  if (!centre) return []
  const regions = new Set(props.country.regions.map(r => r.id))
  return (props.transport?.terminals ?? []).flatMap(({terminal:item}) => {
    if (!regions.has(item.regionId)) return []
    const km = distanceKm(centre, terminalPosition(item) ?? item)
    const region = localTerritory(item.regionId)
    return [{item, km, region, text:fold([item.name,localPlace(item.name),item.regionId,region].join(' '))}]
  }).sort((a,b) => a.km-b.km)
})
const search = ref('')
const input = ref<HTMLInputElement>()
const page = ref(1)
const alternatives = computed(() => {
  const words = fold(search.value).split(/\s+/)
  return nearby.value.filter(r => words.every(word => r.text.includes(word)))
})
watch(search, () => { page.value = 1 })
watch(() => props.region?.id, () => { search.value = ''; page.value = 1 })
const terminal = computed(() => terminals.value.find(item => item.terminal.id === props.selectedTerminal) ?? terminals.value[0])
const names = computed(() => new Map(props.transport?.terminals.map(item => [item.terminal.id, item.terminal.name])))
const activeId = computed(() => terminal.value?.terminal.id)
const categories: { key: TerminalTraffic; label: string }[] = [
  { key: 'passengers', label: 'Passengers' },
  { key: 'energy', label: 'Energy units' },
  { key: 'food', label: 'Food units' },
]
const capacity = computed(() => {
  const view = terminal.value
  return view ? categories.filter(row => view.terminal.monthlyCapacity[row.key] > 0) : []
})
const routes = computed(() => props.transport?.movements.filter(row =>
  row.fromTerminalId === activeId.value || row.toTerminalId === activeId.value) ?? [])
function amount(volumes: TerminalVolumes | undefined, key: TerminalTraffic) {
  return volumes ? numbers.format(volumes[key]) : '—'
}
function utilization(key: TerminalTraffic) {
  const activity = terminal.value?.activity
  const available = activity?.available[key] ?? 0
  return activity && available > 0 ? percentLabel(activity.handled[key] / available) : '—'
}
</script>

<template>
  <section aria-label="Civil terminals" class="terminal-panel">
    <template v-if="terminal">
      <div class="terminal-heading">
        <h3>{{ localPlace(terminal.terminal.name) }}</h3>
        <select v-if="terminals.length>1" :aria-label="t('Civil terminal')" :value="activeId" @change="emit('terminal', ($event.target as HTMLSelectElement).value)">
          <optgroup v-for="group in groups" :key="group.title" :label="group.title">
            <option
              v-for="{item,title,region:place} in group.items" :key="item.id" :value="item.id"
              :data-search="[item.name,item.regionId,place].join(' ')"
            >{{ title }}</option>
          </optgroup>
        </select>
      </div>
      <p class="comparison-note">
        <span>{{ terminal.terminal.mode === 'port' ? 'Civil port' : 'Civil airport' }}</span> · {{ localTerritory(terminal.terminal.regionId) }}
      </p>
      <p v-if="terminal.activeRestriction === 'blockade'" class="disruption">Naval blockade in effect</p>
      <p v-else-if="terminal.activeRestriction === 'conflict'" class="disruption">Conflict disruption in effect</p>
      <PortDetail v-if="terminal.terminal.mode==='port' && transport?.maritime" :id="terminal.terminal.id" :month="transport.maritime" :names="names" />
      <table class="terminal-capacity" aria-label="Terminal capacity">
        <thead><tr><th scope="col">Traffic</th><th scope="col">Monthly capacity</th><th scope="col">Available</th><th scope="col">Handled</th><th scope="col">Use</th></tr></thead>
        <tbody>
          <tr v-for="row in capacity" :key="row.key">
            <th scope="row">{{ row.label }}</th>
            <td>
              <span class="compact-label" aria-hidden="true">Monthly capacity</span>
              <span>{{ amount(terminal.terminal.monthlyCapacity, row.key) }}<CreditButton v-if="row.key === 'food' && terminal.terminal.mode === 'port' && terminal.terminal.monthlyCapacity.food" :target="terminal.terminal.id" :subject="terminal.terminal.name" metric="portFood" /></span>
            </td>
            <td><span class="compact-label" aria-hidden="true">Available</span><span>{{ amount(terminal.activity?.available, row.key) }}</span></td>
            <td><span class="compact-label" aria-hidden="true">Handled</span><span>{{ amount(terminal.activity?.handled, row.key) }}</span></td>
            <td><span class="compact-label" aria-hidden="true">Use</span><span>{{ utilization(row.key) }}</span></td>
          </tr>
        </tbody>
      </table>
      <p v-if="!terminal.activity" class="comparison-note">Available capacity and throughput appear after a month closes.</p>
      <button v-if="terminal.activity?.causeId" class="cause-link" @click="emit('cause', terminal.activity.causeId)">
        Why did terminal capacity change? →
      </button>

      <TerminalRoutes
        v-if="routes.length" :key="terminal.terminal.id"
        :routes="routes" :by-id="locations" :categories="categories" :current="terminal.terminal.id"
        :resume="resume" @cause="emit('cause',$event)" @visit="(id,place,origin) => emit('visit',id,place,origin)"
      />
    </template>
    <p v-else-if="!transport" role="status">Loading terminals…</p>
    <template v-else>
      <p class="comparison-note">No civil port or airport in this territory.</p>
      <div v-if="nearby.length" class="route-reader alternatives">
        <h3>{{ copy('Terminals in this country','Terminály v zemi') }}</h3>
        <p class="comparison-note">{{ copy('Straight-line distance from the region centre.','Vzdušnou čarou od středu regionu.') }}</p>
        <div v-if="nearby.length>6" class="route-filters">
          <input
            ref="input" v-model="search" type="search" autocomplete="off"
            :placeholder="copy('Terminal or region','Terminál nebo region')"
            :aria-label="copy('Find a terminal','Vyhledat terminál')"
          >
        </div>
        <RoutePages
          v-slot="{start,end}" v-model="page" kind="terminals"
          :count="alternatives.length" :total="nearby.length" :active="!!search"
          @reset="search=''; input?.focus()"
        >
          <p v-if="!alternatives.length">{{ copy('No terminals found.','Žádný terminál nenalezen.') }}</p>
          <button
            v-for="{item,km,region:name} in alternatives.slice(start,end)" :key="item.id" class="nearby-link"
            @click="emit('nearby',item.id,item.regionId)"
          >
            <span>{{ localPlace(item.name) }}<small>{{ name }} · {{ item.mode === 'airport' ? copy('Airport','Letiště') : copy('Port','Přístav') }}</small></span>
            <b>{{ numbers.format(Math.round(km)) }} km →</b>
          </button>
        </RoutePages>
      </div>
    </template>
  </section>
</template>

<style scoped>
.terminal-panel { container-type:inline-size }
.terminal-panel .compact-label { display:none }
/* Native select on top of a wrapping title: long names stay readable even on phones. */
.terminal-heading:has(select) {
  position:relative; display:flex; gap:8px; align-items:center; min-height:44px;
  padding:8px 10px; border:1px solid var(--line); background:var(--raised)
}
.terminal-heading:has(select)::after {
  content:''; flex:none; width:8px; height:8px; margin:-4px 4px 0 auto;
  border:solid currentColor; border-width:0 2px 2px 0; transform:rotate(45deg)
}
.terminal-heading:has(select):hover { background:var(--hover) }
.terminal-heading:focus-within { outline:2px solid var(--gold); outline-offset:1px }
.terminal-heading h3 { margin:0; overflow-wrap:anywhere }
.terminal-heading select { position:absolute; inset:0; width:100%; height:100%; opacity:0; cursor:pointer }

.terminal-capacity { width:100%; font-variant-numeric:tabular-nums }
.terminal-capacity td > span:last-child { white-space:nowrap; overflow-wrap:normal }
@container (max-width:480px) {
  .terminal-panel .terminal-capacity,.terminal-capacity tbody,.terminal-capacity tbody tr { display:block }
  .terminal-capacity thead { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); white-space:nowrap }
  .terminal-capacity tbody th { display:block; font-size:var(--copy); font-weight:600; padding-block:8px; text-align:left }
  .terminal-capacity td { display:flex; flex-wrap:wrap; justify-content:space-between; gap:4px; align-items:center; font-size:14px; padding-block:6px }
  .terminal-panel .compact-label { display:inline; color:var(--muted) }
  .terminal-capacity td > span:last-child { margin-inline-start:auto }
}
.terminal-panel .disruption { padding:8px; border-left:3px solid var(--bad); background:var(--raised); font-weight:600 }
.terminal-panel .nearby-link {
  display:flex; text-align:left; align-items:center; justify-content:space-between; gap:8px; padding:10px 5px;
  width:100%; min-height:44px; border:none; border-bottom:1px solid var(--line); background:none; color:var(--blue-ink);
  white-space:normal; line-height:1.35; overflow-wrap:anywhere; font-size:var(--copy)
}
.nearby-link small { display:block; font-size:13px; color:var(--muted) }
.nearby-link b { flex:none; font-size:13px; color:var(--text); white-space:nowrap; font-variant-numeric:tabular-nums }
.terminal-panel .nearby-link:hover { background:var(--hover) }
</style>
