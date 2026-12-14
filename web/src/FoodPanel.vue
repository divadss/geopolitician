<script setup lang="ts">
import { computed } from 'vue'
import type { FoodAccounts, FoodMarket, Region } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  region: Region | undefined
  market: FoodMarket | null
  marketRegions: Region[]
  partialMarket: boolean
  currency: string
  unitsPerDollar: number
  stock: number
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const food = computed(() => props.region?.accounts?.food)
const regionIds = computed(() => new Set(props.marketRegions.map(item => item.id)))
const hasMarket = computed(() => regionIds.value.size > 0)
function balance(item: FoodAccounts) {
  const loss = item.storageLoss ?? 0
  const gap = Math.max(0, item.demand - item.consumed)
  const pricedOut = Math.min(gap, Math.max(0, item.closingStock + loss))
  const opening = item.closingStock + loss + item.consumed + item.exports + item.aidSent
    - item.harvest - item.imports - item.aidReceived
  return { gap, pricedOut, missing: gap - pricedOut, loss, opening: Math.max(0, opening) }
}
const local = computed(() => food.value && balance(food.value))
const shortages = computed(() => props.marketRegions.flatMap(r => {
  const account = r.localFood ?? r.accounts?.food
  if (!account || account.demand <= 0) return []
  const b = balance(account)
  return b.gap > 1e-6 ? [{ id: r.id, name: r.name, ...b, share: b.gap / account.demand,
    closing: account.closingStock }] : []
}).sort((a, b) => b.share - a.share))
const routes = computed(() => props.market?.routes.filter(route =>
  regionIds.value.has(route.from.id) || regionIds.value.has(route.to.id)) ?? [])
function percent(value: number) {
  return numbers.format(value * 100) + '%'
}
function units(value: number) { return numbers.format(value) + (value === 1 ? ' food unit' : ' food units') }
</script>

<template>
  <section :aria-label="hasMarket ? 'Food market' : 'Food accounts'">
    <h3>{{ hasMarket ? 'Food market' : 'Food accounts' }}</h3>
    <template v-if="food && local">
      <dl>
        <div><dt>Opening food stock</dt><dd>{{ units(local.opening) }}</dd></div>
        <div><dt>Food production</dt><dd>{{ units(food.harvest) }}</dd></div>
        <div v-if="food.demand > 0"><dt>Domestic demand served</dt><dd>{{ percent(food.consumed / food.demand) }}</dd></div>
        <template v-if="hasMarket">
          <div><dt>Imports</dt><dd>{{ units(food.imports) }}</dd></div>
          <div><dt>Exports</dt><dd>{{ units(food.exports) }}</dd></div>
        </template>
        <div v-if="food.aidReceived > 0"><dt>Aid received</dt><dd>{{ units(food.aidReceived) }}</dd></div>
        <div v-if="food.aidSent > 0"><dt>Aid sent</dt><dd>{{ units(food.aidSent) }}</dd></div>
        <div><dt>Unavailable locally</dt><dd>{{ units(local.missing) }}</dd></div>
        <div><dt>Unaffordable food</dt><dd>{{ units(local.pricedOut) }}</dd></div>
        <div v-if="local.loss > 0"><dt>Storage losses</dt><dd>{{ units(local.loss) }} · {{ formatMoney(local.loss * food.unitPrice, currency, unitsPerDollar) }}</dd></div>
        <div><dt>Closing stock</dt><dd>{{ units(food.closingStock) }}</dd></div>
        <div v-if="food.islandReserveMonths"><dt>Seasonal reserve target (months)</dt><dd>{{ numbers.format(food.islandReserveMonths) }}</dd></div>
        <div v-if="region?.community?.dryMonths"><dt>Dry months</dt><dd>{{ region.community.dryMonths }}</dd></div>
        <div v-if="region?.community?.droughtStress"><dt>Accumulated drought stress</dt><dd>{{ percent(region.community.droughtStress) }}</dd></div>
        <div><dt>Price per food unit</dt><dd>{{ formatMoney(food.unitPrice, currency, unitsPerDollar) }}</dd></div>
      </dl>
      <button v-if="food.causeId" class="cause-link" @click="emit('cause', food.causeId)">Why did food supply change? →</button>
    </template>
    <template v-else>
      <dl><div><dt>{{ partialMarket ? 'Stock in market regions' : 'Food stock' }}</dt><dd>{{ units(stock) }}</dd></div></dl>
      <details v-if="!region && shortages.length" open>
        <summary>Regional food shortages</summary>
        <div v-for="row in shortages" :key="row.id">
          <h4>{{ row.name }} · {{ percent(row.share) }}</h4>
          <dl>
            <div><dt>Unavailable locally</dt><dd>{{ units(row.missing) }}</dd></div>
            <div><dt>Unaffordable food</dt><dd>{{ units(row.pricedOut) }}</dd></div>
            <div><dt>Closing stock</dt><dd>{{ units(row.closing) }}</dd></div>
          </dl>
        </div>
      </details>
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
