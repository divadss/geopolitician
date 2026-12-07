<script setup lang="ts">
import { computed } from 'vue'
import type { Country, PassengerRoute, Region, TourismComparisonMonth } from './api'

const props = defineProps<{
  country: Country
  region: Region | undefined
  routes: PassengerRoute[]
  comparison: TourismComparisonMonth[]
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const dates = new Intl.DateTimeFormat('en-GB', { month: 'short', year: 'numeric', timeZone: 'UTC' })
const scope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(region => region.id)))
const routes = computed(() => props.routes.filter(route => scope.value.has(route.from.id) || scope.value.has(route.to.id)))
const accounts = computed(() => props.region?.accounts?.tourism)
const indicators = computed(() => (props.region ?? props.country).tourism)
const rows = computed(() => props.comparison.flatMap(month => {
  const relevant = month.routes.filter(row => (scope.value.has(row.fromRegionId) || scope.value.has(row.toRegionId)) &&
    row.passengerCapacity !== row.baselineCapacity)
  return relevant.map(row => ({ ...row, date: month.date }))
}))
function percent(ratio: number) { return numbers.format(ratio * 100) + '%' }
function amount(value: number) { return numbers.format(value * 1_000_000) + ' ' + props.country.currency }
</script>

<template>
  <section aria-label="Tourism and passenger transport">
    <h3>Tourism and passenger transport</h3>
    <dl v-if="indicators">
      <div><dt>Overnight stays</dt><dd>{{ numbers.format(indicators.bedNights) }}</dd></div>
      <div v-if="indicators.availableBedNights"><dt>Bed occupancy</dt><dd>{{ percent(indicators.bedNights / indicators.availableBedNights) }}</dd></div>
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
    </dl>
    <button v-if="accounts?.causeId" class="cause-link" @click="emit('cause', accounts.causeId)">Why did passenger traffic change? →</button>
    <p v-if="!indicators" class="comparison-note">Tourism accounts appear after a month closes for participating territories.</p>
    <template v-if="routes.length">
      <h3>Passenger routes</h3>
      <table aria-label="Passenger routes">
        <thead><tr><th scope="col">Route</th><th scope="col">Trips / seats</th></tr></thead>
        <tbody>
          <tr v-for="route in routes" :key="route.from.id + '/' + route.to.id">
            <th scope="row">
              {{ route.from.name }} → {{ route.to.name }}
              <span class="comparison-note">· {{ route.flow.mode }} · {{ route.flow.crossBorder ? 'cross-border' : 'domestic' }}</span>
            </th>
            <td>{{ numbers.format(route.flow.overnightTrips + route.flow.dayTrips) }} / {{ numbers.format(route.flow.passengerCapacity) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
    <template v-if="rows.length">
      <h3>Passenger restriction comparison</h3>
      <table aria-label="Passenger restriction comparison">
        <thead><tr><th scope="col">Settlement</th><th scope="col">Restricted trips</th><th scope="col">Normal trips</th><th scope="col">Seats</th></tr></thead>
        <tbody>
          <tr v-for="row in rows" :key="row.date + '/' + row.fromRegionId + '/' + row.toRegionId">
            <th scope="row">{{ dates.format(new Date(row.date + 'T00:00:00Z')) }}</th>
            <td>{{ numbers.format(row.observed) }}</td>
            <td>{{ numbers.format(row.baseline) }}</td>
            <td>{{ numbers.format(row.passengerCapacity) }} / {{ numbers.format(row.baselineCapacity) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
  </section>
</template>
