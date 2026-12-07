<script setup lang="ts">
import { computed } from 'vue'
import type { FoodComparisonMonth, FoodMarket, Region } from './api'

const props = defineProps<{
  region: Region | undefined
  market: FoodMarket | null
  comparison: FoodComparisonMonth[]
  currency: string
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const dates = new Intl.DateTimeFormat('en-GB', { month: 'short', year: 'numeric', timeZone: 'UTC' })
const food = computed(() => props.region?.accounts?.food)
const routes = computed(() => props.market?.routes.filter(route =>
  route.from.id === props.region?.id || route.to.id === props.region?.id) ?? [])
const rows = computed(() => props.comparison.flatMap(month => {
  const match = month.regions.find(row => row.id === props.region?.id)
  return match ? [{ date: month.date, ...match }] : []
}))

function percent(value: number) {
  return numbers.format(value * 100) + '%'
}
function signed(value: number) {
  const rounded = Math.abs(value) < 0.005 ? 0 : value
  return (rounded > 0 ? '+' : '') + numbers.format(rounded)
}
</script>

<template>
  <section aria-label="Staple food market">
    <h3>Staple food market</h3>
    <template v-if="food">
      <dl>
        <div><dt>Harvest</dt><dd>{{ numbers.format(food.harvest) }} units</dd></div>
        <div><dt>Domestic demand served</dt><dd>{{ percent(food.consumed / food.demand) }}</dd></div>
        <div><dt>Imports</dt><dd>{{ numbers.format(food.imports) }} units</dd></div>
        <div><dt>Exports</dt><dd>{{ numbers.format(food.exports) }} units</dd></div>
        <div><dt>Closing stock</dt><dd>{{ numbers.format(food.closingStock) }} units</dd></div>
        <div><dt>Staple price per unit</dt><dd>{{ numbers.format(food.unitPrice) }}m {{ currency }}</dd></div>
      </dl>
      <button v-if="food.causeId" class="cause-link" @click="emit('cause', food.causeId)">Why did staple supply change? →</button>
    </template>
    <p v-else class="comparison-note">Select a participating region and advance to a completed month to see the food accounts.</p>
    <template v-if="routes.length">
      <h3>Trade routes</h3>
      <dl>
        <div v-for="route in routes" :key="route.from.id + '/' + route.to.id">
          <dt>{{ route.from.name }} → {{ route.to.name }}</dt>
          <dd>{{ numbers.format(route.delivered) }} / {{ numbers.format(route.capacity) }} units</dd>
        </div>
      </dl>
    </template>
    <template v-if="rows.length">
      <h3>Harvest shortfall comparison</h3>
      <p class="comparison-note">Coverage compares the shortfall with a normal harvest. Changes are relative to the normal harvest.</p>
      <table aria-label="Harvest shortfall comparison">
        <thead>
          <tr><th scope="col">Settlement</th><th scope="col">Coverage</th><th scope="col">Stock Δ</th><th scope="col">Price Δ</th><th scope="col">Purchasing power Δ</th></tr>
        </thead>
        <tbody>
          <tr v-for="row in rows" :key="row.date">
            <th scope="row">{{ dates.format(new Date(row.date + 'T00:00:00Z')) }}</th>
            <td>{{ percent(row.observed.consumed / row.observed.demand) }} / {{ percent(row.baseline.consumed / row.baseline.demand) }}</td>
            <td>{{ signed(row.observed.closingStock - row.baseline.closingStock) }}</td>
            <td>{{ signed((row.observed.unitPrice / row.baseline.unitPrice - 1) * 100) }}%</td>
            <td>{{ signed(row.purchasingPowerDifference) }} pts</td>
          </tr>
        </tbody>
      </table>
    </template>
  </section>
</template>
