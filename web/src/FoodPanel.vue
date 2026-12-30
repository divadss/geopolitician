<script setup lang="ts">
import BalanceBars from './BalanceBars.vue'
import CreditButton from './CreditButton.vue'
import { percentLabel, language, numberFormat, periodLabel } from './format'
import { computed } from 'vue'
import { t } from './observer/locale'
import { localPlace, localRegion } from './observer/place-names'
import type { FoodAccounts, FoodMarket, Region } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  region: Region | undefined
  market: FoodMarket | null
  marketRegions: Region[]
  domestic: Region[]
  partialMarket: boolean
  currency: string
  unitsPerDollar: number
  period?: string
  stock: number
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = numberFormat({ maximumFractionDigits: 2 })
const food = computed(() => props.region?.accounts?.food)
const regionIds = computed(() => new Set(props.marketRegions.map(item => item.id)))
const boundary = computed(() => props.region ? regionIds.value : new Set(props.domestic.map(item => item.id)))
const hasMarket = computed(() => regionIds.value.size > 0)
function balance(item: FoodAccounts) {
  const loss = item.storageLoss ?? 0
  const gap = Math.max(0, item.demand - item.consumed)
  const pricedOut = Math.min(gap, Math.max(0, item.closingStock + loss))
  const opening = item.closingStock + loss + item.consumed + item.exports + item.aidSent
    - item.harvest - item.imports - item.aidReceived
  return { gap, pricedOut, missing: gap - pricedOut, loss, opening: Math.max(0, opening) }
}
const stages = ['Minimal food insecurity', 'Food stress', 'Food crisis', 'Food emergency', 'Famine']
const stageLabel = (stage: number) => t(stages[stage - 1] ?? stages[0]!)
const nutrition = computed(() => food.value?.nutrition)
const crises = computed(() => props.marketRegions.flatMap(r => {
  const account = r.localFood ?? r.accounts?.food
  const stage = account?.restrictedReport ?? account?.nutrition?.reportedStage ?? 1
  return stage >= 2 ? [{ id: r.id, name: localRegion(r), stage }] : []
}).sort((a, b) => b.stage - a.stage))
const local = computed(() => food.value && balance(food.value))
const shortages = computed(() => props.marketRegions.flatMap(r => {
  const account = r.localFood ?? r.accounts?.food
  if (!account || account.demand <= 0) return []
  const b = balance(account)
  return b.gap > 1e-6 ? [{ id: r.id, name: localRegion(r), ...b, share: b.gap / account.demand,
    closing: account.closingStock }] : []
}).sort((a, b) => b.share - a.share))
const routes = computed(() => props.market?.routes.filter(route =>
  boundary.value.has(route.from.id) || boundary.value.has(route.to.id)) ?? [])
// Sum regional gaps after accounting for local affordability. A surplus in
// one region does not make a shortfall elsewhere disappear.
const national = computed(() => {
  if (props.region || !props.market || !hasMarket.value) return null
  const totals = { demand:0, consumed:0, harvest:0, missing:0, pricedOut:0, imports:0, exports:0, inTransit:0 }
  for (const region of props.marketRegions) {
    const row = region.localFood ?? region.accounts?.food
    if (!row) return null
    const { missing, pricedOut } = balance(row)
    totals.missing += missing
    totals.pricedOut += pricedOut
    totals.demand += row.demand
    totals.consumed += row.consumed
    totals.harvest += row.harvest
    totals.inTransit += row.inTransit ?? 0
  }
  for (const route of routes.value) {
    const from = boundary.value.has(route.from.id)
    const to = boundary.value.has(route.to.id)
    if (from && !to) totals.exports += route.delivered
    if (to && !from) totals.imports += route.delivered
  }
  return totals
})
const routeGroups = computed(() => {
  const internal = (r:FoodMarket['routes'][number]) => boundary.value.has(r.from.id) && boundary.value.has(r.to.id)
  return [
    { label: props.region ? 'Trade routes' : 'External trade routes', rows: routes.value.filter(r=>!internal(r)) },
    { label: 'Domestic transfers', rows: routes.value.filter(internal) },
  ].filter(g=>g.rows.length)
})
const percent = percentLabel
function units(value: number) {
  const count = Math.round(value * 100) / 100
  const label = language.value === 'cs' && (!Number.isInteger(count) || count >= 2 && count <= 4)
    ? 'jednotky jídla' : t(count === 1 ? 'food unit' : 'food units')
  return numbers.format(count) + ' ' + label
}
</script>

<template>
  <section :aria-label="t(hasMarket ? 'Food market' : 'Food accounts')">
    <h3>{{ t(hasMarket ? 'Food market' : 'Food accounts') }}</h3>
    <p v-if="period" class="scope-note">{{ periodLabel(period) }} · Settled</p>
    <template v-if="food && local">
      <dl>
        <div><dt>Food stock</dt><dd>{{ units(stock) }}<CreditButton metric="food" /></dd></div>
        <div><dt>Opening food stock</dt><dd>{{ units(local.opening) }}</dd></div>
        <div><dt>Food production</dt><dd>{{ units(food.harvest) }}<CreditButton metric="crops" /></dd></div>
        <div v-if="food.demand > 0"><dt>Domestic demand served</dt><dd>{{ percent(food.consumed / food.demand) }}</dd></div>
        <template v-if="hasMarket">
          <div><dt>Imports</dt><dd>{{ units(food.imports) }}</dd></div>
          <div v-if="food.inTransit"><dt>{{ t('Inbound cargo at sea') }}</dt><dd>{{ units(food.inTransit) }}</dd></div>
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
      <h4>{{ t('Food security') }} · {{ stageLabel(food.restrictedReport ?? nutrition?.reportedStage ?? 1) }}</h4>
      <p v-if="food.restrictedReport" class="scope-note">{{ t('Incomplete reporting') }}</p>
      <dl>
        <div v-if="food.householdStock"><dt>{{ t('Household reserves within stock') }}</dt><dd>{{ units(food.householdStock) }}</dd></div>
        <template v-if="food.access">
          <div><dt>{{ t('Food coverage · lowest 20%') }}</dt><dd>{{ percent(food.access.lower) }}</dd></div>
          <div><dt>{{ t('Food coverage · middle 60%') }}</dt><dd>{{ percent(food.access.middle) }}</dd></div>
          <div><dt>{{ t('Food coverage · highest 20%') }}</dt><dd>{{ percent(food.access.upper) }}</dd></div>
        </template>
        <template v-if="nutrition">
          <div v-if="nutrition.months"><dt>{{ t('Consecutive months of shortage') }}</dt><dd>{{ nutrition.months }}</dd></div>
          <div v-if="nutrition.informalPremium > 0.005"><dt>{{ t('Informal market premium') }}</dt><dd>{{ percent(nutrition.informalPremium) }}</dd></div>
          <div v-if="nutrition.priorityMeals > 0"><dt>{{ t('Priority rations') }}</dt><dd>{{ units(nutrition.priorityMeals) }}</dd></div>
          <template v-if="nutrition.totalDirectDeaths + nutrition.totalDiseaseDeaths > 0">
            <div><dt>{{ t('Starvation deaths this month') }}</dt><dd>{{ numbers.format(nutrition.directDeaths) }}</dd></div>
            <div><dt>{{ t('Malnutrition-related disease deaths this month') }}</dt><dd>{{ numbers.format(nutrition.diseaseDeaths) }}</dd></div>
            <div><dt>{{ t('Cumulative deaths from hunger and disease') }}</dt><dd>{{ numbers.format(nutrition.totalDirectDeaths + nutrition.totalDiseaseDeaths) }}</dd></div>
          </template>
        </template>
      </dl>
      <p v-if="nutrition?.aidBlocked">{{ t('Humanitarian access restricted') }}</p>
      <p v-else-if="nutrition?.aidRequested">{{ t('Emergency food aid requested') }}</p>
      <button v-if="food.causeId" class="cause-link" @click="emit('cause', food.causeId)">Why did food supply change? →</button>
    </template>
    <template v-else>
      <dl><div><dt>{{ partialMarket ? 'Stock in market regions' : 'Food stock' }}</dt><dd>{{ units(stock) }}<CreditButton v-if="!partialMarket" metric="food" /></dd></div></dl>
      <p v-if="partialMarket" class="scope-note">Totals for participating regions</p>
      <BalanceBars v-if="national && market" :rows="[['Food production',national.harvest],['Food consumed',national.consumed],['Imports dispatched',national.imports],['Exports',national.exports],['Food stock',stock]]" />
      <dl v-if="national && market">
        <div><dt>Food production</dt><dd>{{ units(national.harvest) }}</dd></div>
        <div v-if="national.demand"><dt>Domestic demand served</dt><dd>{{ percent(national.consumed / national.demand) }}</dd></div>
        <div><dt>Food consumed</dt><dd>{{ units(national.consumed) }}</dd></div>
        <div><dt>Unavailable locally</dt><dd>{{ units(national.missing) }}</dd></div>
        <div><dt>Unaffordable food</dt><dd>{{ units(national.pricedOut) }}</dd></div>
        <div><dt>{{ t('Imports dispatched') }}</dt><dd>{{ units(national.imports) }}</dd></div>
        <div v-if="national.inTransit"><dt>{{ t('Inbound cargo at sea') }}</dt><dd>{{ units(national.inTransit) }}</dd></div>
        <div><dt>Exports</dt><dd>{{ units(national.exports) }}</dd></div>
        <div><dt>Market price per food unit</dt><dd>{{ formatMoney(market.unitPriceUsd, 'USD', 1) }}</dd></div>
      </dl>
      <p v-else-if="!region && !period" class="comparison-note">Detailed food accounts become available after the first month.</p>
      <template v-if="!region && crises.length">
        <h4>{{ t('Food security') }}</h4>
        <dl><div v-for="row in crises" :key="row.id"><dt>{{ row.name }}</dt><dd>{{ stageLabel(row.stage) }}</dd></div></dl>
      </template>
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
    <details v-for="group in routeGroups" :key="group.label" :open="!!region">
      <summary>{{ group.label }} · {{ group.rows.length }}</summary>
      <p class="scope-note">{{ t('Dispatched / capacity') }}</p>
      <dl>
        <div v-for="route in group.rows" :key="route.from.id + '/' + route.to.id">
          <dt>
            {{ localRegion(route.from) }} → {{ localRegion(route.to) }}
            <template v-if="route.shipping">
              <br><span class="comparison-note">
                <template v-if="route.shipping.accessKm">{{ numbers.format(route.shipping.accessKm) }} km → </template>
                {{ localPlace(route.shipping.fromPort) }} ⚓ {{ localPlace(route.shipping.toPort) }}
                <template v-if="route.shipping.transferKm"> → {{ numbers.format(route.shipping.transferKm) }} km</template>
              </span>
            </template>
          </dt>
          <dd>{{ numbers.format(route.delivered) }} / {{ units(route.capacity) }}</dd>
        </div>
      </dl>
    </details>
  </section>
</template>
