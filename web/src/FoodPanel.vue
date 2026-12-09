<script setup lang="ts">
import { computed } from 'vue'
import type { FoodMarket, Region } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  region: Region | undefined
  market: FoodMarket | null
  currency: string
  unitsPerDollar: number
  stock: number
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const food = computed(() => props.region?.accounts?.food)
const routes = computed(() => props.market?.routes.filter(route =>
  route.from.id === props.region?.id || route.to.id === props.region?.id) ?? [])
function percent(value: number) {
  return numbers.format(value * 100) + '%'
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
        <div v-if="food.aidReceived > 0"><dt>Aid received</dt><dd>{{ numbers.format(food.aidReceived) }} units</dd></div>
        <div v-if="food.aidSent > 0"><dt>Aid sent</dt><dd>{{ numbers.format(food.aidSent) }} units</dd></div>
        <div><dt>Closing stock</dt><dd>{{ numbers.format(food.closingStock) }} units</dd></div>
        <div><dt>Staple price per unit</dt><dd>{{ formatMoney(food.unitPrice, currency, unitsPerDollar) }}</dd></div>
      </dl>
      <button v-if="food.causeId" class="cause-link" @click="emit('cause', food.causeId)">Why did staple supply change? →</button>
    </template>
    <template v-else>
      <dl><div><dt>Food stock</dt><dd>{{ numbers.format(stock) }} units</dd></div></dl>
      <p v-if="region" class="comparison-note">Detailed food accounts become available after the first month.</p>
    </template>
    <template v-if="routes.length">
      <h3>Trade routes</h3>
      <dl>
        <div v-for="route in routes" :key="route.from.id + '/' + route.to.id">
          <dt>{{ route.from.name }} → {{ route.to.name }}</dt>
          <dd>{{ numbers.format(route.delivered) }} / {{ numbers.format(route.capacity) }} units</dd>
        </div>
      </dl>
    </template>
  </section>
</template>
