<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { PassengerRoute, RouteEndpoint } from './api'
import RouteFilters from './RouteFilters.vue'
import RoutePages from './RoutePages.vue'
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
const total = computed(() => ordered.value.reduce((sum,r) => sum + trips(r), 0))
watch([search,mode,direction,order], () => { page.value = 1 })
function reset() {
  search.value = ''
  mode.value = ''
  direction.value = ''
  order.value = 'trips'
  page.value = 1
  input.value?.focus({ preventScroll:true })
}
</script>

<template>
  <section class="passenger-routes route-reader" aria-labelledby="passenger-heading">
    <h3 id="passenger-heading">Passenger routes</h3>
    <RouteFilters v-if="routes.length>6 || active" :applied="[mode,direction,order!=='trips'].filter(Boolean).length">
      <template #search>
        <input
          ref="input" v-model="search" type="search" autocomplete="off"
          :placeholder="copy('Country, region or stop','Země, region nebo zastávka')"
          :aria-label="copy('Search passenger routes','Hledat osobní spojení')"
        >
      </template>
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
    </RouteFilters>
    <RoutePages
      v-slot="{start,end}" v-model="page" :count="ordered.length" :total="routes.length" :active="active"
      :summary="copy('Trips','Cesty') + ' · ' + number.format(total)" @reset="reset"
    >
      <p v-if="!ordered.length">{{ copy('No routes found. Try a different place or reset the filters.', 'Žádná trasa neodpovídá. Zkuste jiné místo nebo obnovte výchozí filtry.') }}</p>
      <table v-else aria-label="Passenger routes">
        <thead><tr><th scope="col">Route</th><th scope="col">Trips / seats</th></tr></thead>
        <tbody>
          <tr v-for="route in ordered.slice(start,end)" :key="route.routeId ?? route.from.id + '/' + route.to.id" :data-route="route.routeId">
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
    </RoutePages>
  </section>
</template>

<style scoped>
.passenger-routes table { table-layout:fixed; width:100% }
.passenger-routes th:first-child { width:67%; text-align:left }
.passenger-routes :is(th,td) { white-space:normal; overflow-wrap:anywhere; vertical-align:top; line-height:1.4; padding-block:8px }
.passenger-routes tbody th b { color:var(--text); font-size:var(--copy); font-weight:550 }
.passenger-routes tbody th span { display:block; color:var(--muted); font-weight:400; margin-block-start:3px }
.seat-use { display:flex; align-items:center; justify-content:flex-end; gap:6px; margin-block:4px; color:var(--muted) }
.seat-use i { background:linear-gradient(to right,var(--mint) var(--used),var(--ruling) var(--used)); height:5px; width:60px; flex-shrink:1 }
@container (max-width:460px) {
  .passenger-routes th:first-child { width:61% }
}
@container (max-width:340px) {
  .seat-use i { width:40px }
}
</style>
