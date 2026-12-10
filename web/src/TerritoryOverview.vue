<script setup lang="ts">
import { computed } from 'vue'
import type { Country, Region, World } from './api'
import TerritoryGovernmentSummary from './TerritoryGovernmentSummary.vue'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{
  country: Country
  region?: Region
  migrationRoutes: World['migrationRoutes']
  control?: { type: 'Military occupation' | 'Civil administration'; authority: string }
}>()
const emit = defineEmits<{ select: [tab: TerritoryTab]; cause: [id: string] }>()

const number = new Intl.NumberFormat('en', { maximumFractionDigits: 1 })
const population = new Intl.NumberFormat('en')
const percentage = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 1 })
const month = new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const territory = computed(() => props.region ?? props.country)
const currentPopulation = computed(() => territory.value.presentPopulation ?? territory.value.population)
const migration = computed(() => territory.value.migration)
const indicators = computed(() => [
  { name: 'Population', value: population.format(currentPopulation.value) },
  ...(props.country.usesMoney
    ? [{ name: 'GDP per capita', value: '$' + number.format(territory.value.gdpPerCapita) }]
    : props.region?.stapleCoverage != null
      ? [{ name: 'Staple needs covered', value: percentage.format(props.region.stapleCoverage) }]
      : []),
  { name: 'Employment', value: percentage.format(territory.value.employment) },
  { name: 'Satisfaction', value: number.format(territory.value.satisfaction), unit: '/ 100' },
])
</script>

<template>
  <div class="territory-overview">
    <section v-if="control" class="overview-control" aria-label="Territorial control">
      <div>
        <h3>{{ control.type }}</h3>
        <p>{{ control.authority }}</p>
      </div>
      <button type="button" class="overview-link" @click="emit('select', 'diplomacy')">
        Open diplomacy <span aria-hidden="true">&rarr;</span>
      </button>
    </section>

    <section aria-labelledby="territory-indicators">
      <h3 id="territory-indicators" class="overview-heading">Key indicators</h3>
      <dl class="overview-indicators">
        <div v-for="item in indicators" :key="item.name">
          <dt>{{ item.name }}</dt>
          <dd>{{ item.value }}<small v-if="item.unit">{{ item.unit }}</small></dd>
        </div>
      </dl>
      <button v-if="region?.causeId" type="button" class="overview-link overview-explanation" @click="emit('cause', region.causeId)">
        Why did these indicators change? <span aria-hidden="true">&rarr;</span>
      </button>
    </section>

    <TerritoryGovernmentSummary v-if="!region" :country="country" @politics="emit('select', 'politics')" />

    <section
      v-if="currentPopulation !== territory.population || migration || migrationRoutes.length"
      class="overview-section" aria-labelledby="territory-population-change"
    >
      <div class="overview-section-header">
        <h3 id="territory-population-change">Population change</h3>
        <time v-if="migration" :datetime="migration.month">{{ month.format(new Date(migration.month + 'T00:00:00Z')) }}</time>
      </div>
      <dl class="overview-facts">
        <div v-if="currentPopulation !== territory.population"><dt>Opening population</dt><dd>{{ population.format(territory.population) }}</dd></div>
        <template v-if="migration">
          <div><dt>Arrivals</dt><dd>{{ population.format(migration.arrivals) }}</dd></div>
          <div><dt>Departures</dt><dd>{{ population.format(migration.departures) }}</dd></div>
          <div><dt>Net migration</dt><dd>{{ population.format(migration.arrivals - migration.departures) }}</dd></div>
        </template>
      </dl>
      <details v-if="migrationRoutes.length" class="overview-disclosure ballot">
        <summary>Migration routes</summary>
        <ul>
          <li v-for="route in migrationRoutes" :key="route.id">
            <span>{{ route.from }} &rarr; {{ route.to }} &middot; {{ population.format(route.moved) }} of {{ population.format(route.requested) }} requested</span>
            <button v-if="route.causeId" type="button" class="text-button" @click="emit('cause', route.causeId)">View dispatch</button>
          </li>
        </ul>
      </details>
    </section>

    <section class="overview-section" aria-labelledby="territory-economy-summary">
      <div class="overview-section-header">
        <h3 id="territory-economy-summary">Economy and resources</h3>
        <button type="button" class="overview-link" @click="emit('select', 'economy')">
          Open economy <span aria-hidden="true">&rarr;</span>
        </button>
      </div>
      <dl class="overview-facts">
        <div v-if="country.usesMoney"><dt>Purchasing power</dt><dd>{{ number.format(territory.purchasingPower) }}</dd></div>
        <div><dt>Industrial energy coverage</dt><dd>{{ percentage.format(region?.energyCoverage ?? country.energy.coverage) }}</dd></div>
        <div v-if="country.usesMoney && country.isState">
          <dt>Policy rate <small>{{ country.currency }}</small></dt><dd>{{ percentage.format(country.policyRate) }}</dd>
        </div>
      </dl>
    </section>
  </div>
</template>
