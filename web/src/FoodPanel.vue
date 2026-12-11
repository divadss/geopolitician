<script setup lang="ts">
import { computed } from 'vue'
import type { FoodMarket, Region } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  region: Region | undefined
  market: FoodMarket | null
  marketRegionIds: string[]
  partialMarket: boolean
  currency: string
  unitsPerDollar: number
  stock: number
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const food = computed(() => props.region?.accounts?.food)
const hasMarket = computed(() => props.marketRegionIds.length > 0)
const routes = computed(() => props.market?.routes.filter(route =>
  props.marketRegionIds.includes(route.from.id) || props.marketRegionIds.includes(route.to.id)) ?? [])
function percent(value: number) {
  return numbers.format(value * 100) + '%'
}
function units(value: number) { return numbers.format(value) + ' food units' }
</script>

<template>
  <section :aria-label="hasMarket ? 'Food market' : 'Food accounts'">
    <h3>{{ hasMarket ? 'Food market' : 'Food accounts' }}</h3>
    <template v-if="food">
      <dl>
        <div><dt>Food production</dt><dd>{{ units(food.harvest) }}</dd></div>
        <div><dt>Domestic demand served</dt><dd>{{ percent(food.consumed / food.demand) }}</dd></div>
        <template v-if="hasMarket">
          <div><dt>Imports</dt><dd>{{ units(food.imports) }}</dd></div>
          <div><dt>Exports</dt><dd>{{ units(food.exports) }}</dd></div>
        </template>
        <div v-if="food.aidReceived > 0"><dt>Aid received</dt><dd>{{ units(food.aidReceived) }}</dd></div>
        <div v-if="food.aidSent > 0"><dt>Aid sent</dt><dd>{{ units(food.aidSent) }}</dd></div>
        <div><dt>Closing stock</dt><dd>{{ units(food.closingStock) }}</dd></div>
        <div><dt>Price per food unit</dt><dd>{{ formatMoney(food.unitPrice, currency, unitsPerDollar) }}</dd></div>
      </dl>
      <button v-if="food.causeId" class="cause-link" @click="emit('cause', food.causeId)">Why did food supply change? →</button>
    </template>
    <template v-else>
      <dl><div><dt>{{ partialMarket ? 'Stock in market regions' : 'Food stock' }}</dt><dd>{{ units(stock) }}</dd></div></dl>
      <p v-if="region" class="comparison-note">Detailed food accounts become available after the first month.</p>
    </template>
    <template v-if="routes.length">
      <h3>Trade routes</h3>
      <dl>
        <div v-for="route in routes" :key="route.from.id + '/' + route.to.id">
          <dt>{{ route.from.name }} → {{ route.to.name }}</dt>
          <dd>{{ numbers.format(route.delivered) }} / {{ units(route.capacity) }}</dd>
        </div>
      </dl>
    </template>
  </section>
</template>
