<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { PassengerRoute, RouteEndpoint } from './api'
import CreditButton from './CreditButton.vue'
import { copy } from './folio'
import { numberFormat } from './format'
import { countryOfPlace, localRegion } from './observer/place-names'
import { countrySearchKey, fold } from './observer/preferences'
import { t } from './observer/locale'
import { itinerary, legLabel, passengerLegs } from './passenger-legs'

const props = defineProps<{ routes:PassengerRoute[]; scope:ReadonlySet<string> }>()
const search = ref('')
const mode = ref<PassengerRoute['flow']['mode'] | ''>('')
const direction = ref<'from'|'to'|'domestic'|'abroad'|'via'|''>('')
const order = ref<'trips'|'capacity'|'use'|'revenue'>('trips')
const page = ref(1)
const pageSize = 12
const list = ref<HTMLElement>()
const input = ref<HTMLInputElement>()
const number = numberFormat({ maximumFractionDigits:2 })
const percent = numberFormat({ style:'percent', maximumFractionDigits:1 })
const trips = (route:PassengerRoute) => route.flow.overnightTrips + route.flow.dayTrips
const use = (route:PassengerRoute) => route.flow.passengerCapacity > 0 ? trips(route) / route.flow.passengerCapacity : -1
const modes = computed(() => [...new Set(props.routes.map(r => r.flow.mode))].sort())
const active = computed(() => !!search.value || !!mode.value || !!direction.value || order.value !== 'trips')
const words = computed(() => fold(search.value).split(/\s+/).filter(Boolean))

// The atlas contains both regions and their parent countries. Include stop
// names and operators in the index, but only build it once a reader types.
const names = computed(() => {
  const regions = new Map<string,string>()
  const countries = new Map<string,string>()
  function lookup(place?:RouteEndpoint|null) {
    if (!place) return ''
    const key = place.id + '/' + place.name
    const saved = regions.get(key)
    if (saved) return saved
    const country = countryOfPlace(place.id)
    if (country && !countries.has(country.id)) countries.set(country.id, countrySearchKey(country))
    const text = fold([place.id, place.name, localRegion(place), country && countries.get(country.id)].join(' '))
    regions.set(key,text)
    return text
  }
  return props.routes.map(r => [r.from,r.departure,r.gateway,r.to,r.operator].map(lookup).join(' '))
})
function matches(route:PassengerRoute, i:number) {
  if (mode.value && mode.value !== route.flow.mode) return false
  switch (direction.value) {
    case 'from': if (!props.scope.has(route.from.id)) return false; break
    case 'to': if (!props.scope.has(route.to.id)) return false; break
    case 'domestic': if (route.flow.crossBorder) return false; break
    case 'abroad': if (!route.flow.crossBorder) return false; break
    case 'via': if (![route.gateway,route.departure].some(e => e && props.scope.has(e.id))) return false; break
  }
  return words.value.every(part => names.value[i]!.includes(part))
}
const ordered = computed(() => {
  const score = {
    trips, use,
    capacity:(r:PassengerRoute) => r.flow.passengerCapacity,
    revenue:(r:PassengerRoute) => r.flow.fareRevenueUsd,
  }[order.value]
  return props.routes.filter(matches).sort((a,b) => score(b) - score(a))
})
const pages = computed(() => Math.ceil(ordered.value.length / pageSize))
const start = computed(() => (page.value - 1) * pageSize)
const rows = computed(() => ordered.value.slice(start.value, start.value + pageSize))
const total = computed(() => ordered.value.reduce((sum,r) => sum + trips(r), 0))
watch([search,mode,direction,order], () => { page.value = 1 })
watch(pages, n => { page.value = Math.max(1, Math.min(n, page.value)) })
function jump(event:Event) {
  const field = event.target as HTMLInputElement
  if (Number.isInteger(field.valueAsNumber)) page.value = Math.max(1, Math.min(field.valueAsNumber, pages.value))
  field.value = String(page.value)
}
function reset() {
  search.value = ''
  mode.value = ''
  direction.value = ''
  order.value = 'trips'
  page.value = 1
  input.value?.focus({ preventScroll:true })
}
function turn(delta:number) {
  page.value += delta
  list.value?.scrollIntoView({ block:'start' })
  list.value?.focus({ preventScroll:true })
}
</script>

<template>
  <section class="passenger-routes" aria-labelledby="passenger-heading">
    <h3 id="passenger-heading">Passenger routes</h3>
    <div v-if="routes.length>6 || active" class="route-filters">
      <input
        ref="input" v-model="search" type="search" autocomplete="off"
        :placeholder="copy('Country, region or stop','Země, region nebo zastávka')"
        :aria-label="copy('Search passenger routes','Hledat osobní spojení')"
      >
      <select v-model="mode" :aria-label="copy('Main transport','Hlavní způsob dopravy')">
        <option value="">{{ copy('All modes','Všechna spojení') }}</option>
        <option v-if="mode && !modes.includes(mode)" :value="mode">{{ legLabel({mode}) }} · 0</option>
        <option v-for="m of modes" :key="m" :value="m">{{ legLabel({ mode:m }) }}</option>
      </select>
      <select v-model="direction" :aria-label="copy('Route filter','Výběr trasy')">
        <option value="">{{ copy('All routes','Všechny trasy') }}</option>
        <option value="from">{{ copy('Departures','Odjezdy') }}</option>
        <option value="to">{{ copy('Arrivals','Příjezdy') }}</option>
        <option value="via">{{ copy('Transfers here','Přestup zde') }}</option>
        <option value="domestic">{{ copy('Domestic','Vnitrostátní') }}</option>
        <option value="abroad">{{ copy('International','Mezinárodní') }}</option>
      </select>
      <select v-model="order" :aria-label="copy('Sort routes by','Řazení tras')">
        <option value="trips">{{ copy('Most trips','Nejvíc cest') }}</option>
        <option value="capacity">{{ copy('Most seats','Nejvíc míst') }}</option>
        <option value="use">{{ copy('Highest occupancy','Obsazenost') }}</option>
        <option value="revenue">{{ copy('Highest fare revenue','Tržby z jízdného') }}</option>
      </select>
    </div>
    <div ref="list" class="route-toolbar" tabindex="-1">
      <div role="status">
        <b>{{ copy('Routes','Trasy') }} · {{ number.format(ordered.length) }}<template v-if="ordered.length !== routes.length"> / {{ number.format(routes.length) }}</template></b>
        <small v-if="ordered.length">{{ copy('Trips','Cesty') }} · {{ number.format(total) }}</small>
        <span v-if="pages>1" class="sr-only">{{ copy('Page','Strana') }} {{ page }} / {{ pages }}</span>
      </div>
      <button v-if="active" type="button" class="text-button" @click="reset">{{ copy('Reset filters','Výchozí filtry') }}</button>
      <div v-if="pages>1" class="route-pages">
        <button type="button" :disabled="page===1" :aria-label="copy('Previous routes','Předchozí trasy')" @click="page--">‹</button>
        <input
          type="number" inputmode="numeric" min="1" :max="pages" :value="page"
          :aria-label="copy('Page of routes','Strana s trasami')" @focus="($event.target as HTMLInputElement).select()"
          @change="jump" @keydown.enter.prevent="($event.target as HTMLInputElement).blur()"
        >
        <span>/ {{ pages }}</span>
        <button type="button" :disabled="page===pages" :aria-label="copy('Next routes','Další trasy')" @click="page++">›</button>
      </div>
    </div>
    <p v-if="!rows.length">{{ copy('No routes found. Try a different place or reset the filters.', 'Žádná trasa neodpovídá. Zkuste jiné místo nebo obnovte výchozí filtry.') }}</p>
    <table v-else aria-label="Passenger routes">
      <thead><tr><th scope="col">Route</th><th scope="col">Trips / seats</th></tr></thead>
      <tbody>
        <tr v-for="route in rows" :key="route.routeId ?? route.from.id + '/' + route.to.id" :data-route="route.routeId">
          <th scope="row">
            <b>{{ itinerary(route) }}</b>
            <span>{{ passengerLegs(route).map(legLabel).join(' → ') }} <template v-if="route.flow.purpose">· {{ t(route.flow.purpose) }}</template> · {{ t(route.flow.crossBorder ? 'cross-border' : 'domestic') }}</span>
            <span v-if="route.operator">Operator in {{ localRegion(route.operator) }} · {{ number.format(route.flow.fareRevenueUsd * 1_000_000) }} USD in fares</span>
          </th>
          <td>
            {{ number.format(trips(route)) }} / {{ number.format(route.flow.passengerCapacity) }}
            <div v-if="route.flow.passengerCapacity" class="seat-use">
              <i aria-hidden="true" :style="{ '--used':Math.min(100,100*use(route))+'%' }" />
              <span class="sr-only">{{ copy('Occupancy','Obsazenost') }}</span>
              {{ percent.format(use(route)) }}
            </div>
            <CreditButton v-if="route.routeId && scope.has(route.from.id)" metric="seats" :target="route.routeId" :subject="itinerary(route)" />
          </td>
        </tr>
      </tbody>
    </table>
    <div v-if="pages>1" class="route-footer">
      <button type="button" :disabled="page===1" @click="turn(-1)">Previous</button>
      <span>{{ page }} / {{ pages }}</span>
      <button type="button" :disabled="page===pages" @click="turn(1)">Next</button>
    </div>
  </section>
</template>

<style scoped>
.passenger-routes { font-variant-numeric:tabular-nums; container-type:inline-size }
.route-filters { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:5px; margin:8px 0 }
.route-filters input { grid-column:1/-1 }
.route-filters :is(input,select),.route-pages input {
  width:100%; min-width:0; border:1px solid var(--line); padding:6px; background:var(--raised);
  color:var(--text); font:inherit; font-size:14px; min-height:36px; text-overflow:ellipsis
}
.route-toolbar,.route-pages,.route-footer { display:flex; align-items:center; gap:5px }
.route-toolbar { flex-wrap:wrap; margin-block:8px; scroll-margin-block-start:5px }
.route-toolbar:focus { outline-offset:2px }
.route-toolbar [role=status] { font-size:14px; line-height:1.35; margin-inline-end:auto }
.route-toolbar small { display:block; font-size:13px; color:var(--muted) }
.route-pages { margin-left:auto; font-size:13px; color:var(--muted) }
.route-pages button { font-size:20px; padding:2px 6px; min-height:36px; min-width:36px }
.route-pages input { width:46px; appearance:textfield; padding-inline:1px; text-align:center }
.route-pages input::-webkit-inner-spin-button { appearance:none }
.route-toolbar .text-button { color:var(--blue-ink); padding:5px; min-height:34px }
.passenger-routes table { table-layout:fixed; width:100% }
.passenger-routes th:first-child { width:67%; text-align:left }
.passenger-routes :is(th,td) { white-space:normal; overflow-wrap:anywhere; vertical-align:top; line-height:1.4; padding-block:8px }
.passenger-routes tbody th b { color:var(--text); font-size:var(--copy); font-weight:550 }
.passenger-routes tbody th span { display:block; color:var(--muted); font-weight:400; margin-block-start:3px }
.seat-use { display:flex; align-items:center; justify-content:flex-end; gap:6px; margin-block:4px; color:var(--muted) }
.seat-use i { background:linear-gradient(to right,var(--mint) var(--used),var(--ruling) var(--used)); height:5px; width:60px; flex-shrink:1 }
.route-footer { justify-content:space-between; margin-block:10px; font-size:14px }
.route-footer button { min-height:40px }
.sr-only { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); white-space:nowrap }
@container (max-width:460px) {
  .route-filters { grid-template-columns:repeat(2,minmax(0,1fr)) }
  .route-filters select:last-child { grid-column:1/-1 }
  .route-pages { gap:3px }
  .passenger-routes th:first-child { width:61% }
  .passenger-routes .route-toolbar [role=status] { flex:1 1 124px }
}
@container (max-width:340px) {
  .route-toolbar .route-pages { flex:1 1 100%; justify-content:center }
  .route-filters select { font-size:13px }
  .seat-use i { width:40px }
}
@media (pointer:coarse) {
  .route-filters :is(input,select),.route-pages :is(button,input),.route-toolbar .text-button { min-height:42px }
  .route-pages button { min-width:42px }
  .route-filters input,.route-pages input { font-size:16px }
}
</style>
