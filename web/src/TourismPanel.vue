<script setup lang="ts">
import CreditButton from './CreditButton.vue'
import { numberFormat, periodLabel } from './format'
import { computed } from 'vue'
import type { Country, PassengerRoute, Region } from './api'
import { formatMoney } from './money'
import { itinerary, legLabel, passengerLegs } from './passenger-legs'

const props = defineProps<{
  country: Country
  region: Region | undefined
  routes: PassengerRoute[]
  hasTerminals: boolean
}>()
const emit = defineEmits<{ cause: [id: string]; terminals: [] }>()
const numbers = numberFormat({ maximumFractionDigits: 2 })
const scope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(region => region.id)))
const routes = computed(() => props.routes.filter(route =>
  scope.value.has(route.from.id) || scope.value.has(route.to.id) || !!route.operator && scope.value.has(route.operator.id) ||
  !!route.gateway && scope.value.has(route.gateway.id) || !!route.departure && scope.value.has(route.departure.id)))
const accounts = computed(() => props.region?.accounts?.tourism)
const indicators = computed(() => (props.region ?? props.country).tourism)
const percent = numberFormat({ style:'percent', maximumFractionDigits:2 }).format
function amount(value: number) {
  return formatMoney(value * 1_000_000, props.country.currency, props.country.unitsPerDollar, 'units')
}
</script>

<template>
  <section aria-label="Tourism and passenger transport">
    <h3>Tourism and passenger transport</h3>
    <p v-if="indicators && country.economyReport" class="scope-note">{{ periodLabel(country.economyReport.month) }} · Settled</p>
    <p v-if="indicators && !indicators.foreignReceiptsUsd" class="comparison-note">No international receipts. Domestic trips are counted separately.</p>
    <button v-if="hasTerminals" class="overview-link" @click="emit('terminals')">Passenger terminals →</button>
    <dl v-if="indicators">
      <div><dt>Overnight stays</dt><dd>{{ numbers.format(indicators.bedNights) }}</dd></div>
      <div v-if="indicators.availableBedNights"><dt>Bed occupancy</dt><dd>{{ percent(indicators.bedNights / indicators.availableBedNights) }}<CreditButton metric="beds" /></dd></div>
      <div><dt>International receipts</dt><dd>${{ numbers.format(indicators.foreignReceiptsUsd * 1_000_000) }}</dd></div>
      <div v-if="indicators.grossValueAdded > 0">
        <dt>Share of value added from visitors</dt><dd>{{ percent(indicators.visitorValueAdded / indicators.grossValueAdded) }}</dd>
      </div>
    </dl>
    <dl v-if="accounts">
      <div><dt>Overnight arrivals</dt><dd>{{ numbers.format(accounts.overnightTrips) }}</dd></div>
      <div><dt>Day visitors</dt><dd>{{ numbers.format(accounts.dayTrips) }}</dd></div>
      <div><dt>Visitor spending before tax</dt><dd>{{ amount(accounts.visitorValueAdded) }}</dd></div>
      <div><dt>Sales tax from visits</dt><dd>{{ amount(accounts.visitorTaxes) }}</dd></div>
      <div><dt>Residents’ spending abroad</dt><dd>{{ amount(accounts.foreignSpending) }}</dd></div>
      <div v-if="accounts.passengerFaresPaid > 0"><dt>Fares paid by residents</dt><dd>{{ amount(accounts.passengerFaresPaid) }}</dd></div>
      <div v-if="accounts.passengerFareRevenue > 0"><dt>Passenger operator revenue</dt><dd>{{ amount(accounts.passengerFareRevenue) }}</dd></div>
      <div v-if="accounts.passengerFareExports > 0"><dt>Passenger service exports</dt><dd>{{ amount(accounts.passengerFareExports) }}</dd></div>
      <div v-if="accounts.passengerFareImports > 0"><dt>Passenger service imports</dt><dd>{{ amount(accounts.passengerFareImports) }}</dd></div>
    </dl>
    <button v-if="accounts?.causeId" class="cause-link" @click="emit('cause', accounts.causeId)">Why did passenger traffic change? →</button>
    <p v-if="!indicators" class="comparison-note">Tourism accounts appear after a month closes for participating territories.</p>
    <template v-if="routes.length">
      <h3>Passenger routes</h3>
      <table aria-label="Passenger routes">
        <thead><tr><th scope="col">Route</th><th scope="col">Trips / seats</th></tr></thead>
        <tbody>
          <tr v-for="route in routes" :key="route.routeId ?? route.from.id + '/' + route.to.id">
            <th scope="row">
              {{ itinerary(route) }}
              <span class="comparison-note"><br>{{ passengerLegs(route).map(legLabel).join(' → ') }} <template v-if="route.flow.purpose">· {{ route.flow.purpose }}</template> · {{ route.flow.crossBorder ? 'cross-border' : 'domestic' }}</span>
              <span v-if="route.operator" class="comparison-note"><br>Operator in {{ route.operator.name }} ·
                {{ numbers.format(route.flow.fareRevenueUsd * 1_000_000) }} USD in fares</span>
            </th>
            <td>{{ numbers.format(route.flow.overnightTrips + route.flow.dayTrips) }} / {{ numbers.format(route.flow.passengerCapacity) }}
              <CreditButton v-if="route.routeId && scope.has(route.from.id)" metric="seats" :target="route.routeId" :subject="itinerary(route)" />
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </section>
</template>
