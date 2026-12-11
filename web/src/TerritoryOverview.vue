<script setup lang="ts">
import { computed } from 'vue'
import type { Country, PopulationBalance, Region, World } from './api'
import TerritoryGovernmentSummary from './TerritoryGovernmentSummary.vue'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{
  country: Country
  region?: Region
  migrationRoutes: World['migrationRoutes']
  populationBalance?: PopulationBalance | null
  displacementRoutes: NonNullable<World['displacementRoutes']>
  control?: { type: 'Military occupation' | 'Civil administration'; authority: string }
}>()
const emit = defineEmits<{ select: [tab: TerritoryTab]; cause: [id: string] }>()

const number = new Intl.NumberFormat('en', { maximumFractionDigits: 1 })
const population = new Intl.NumberFormat('en')
const percentage = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 1 })
const rates = new Intl.NumberFormat('en', { maximumFractionDigits: 3 })
const month = new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const territory = computed(() => props.region ?? props.country)
const currentPopulation = computed(() => territory.value.presentPopulation ?? territory.value.population)
const migration = computed(() => territory.value.migration)
const indicators = computed(() => [
  { name: 'Population', value: population.format(currentPopulation.value) },
  ...(props.country.usesMoney
    ? [{ name: 'GDP per capita', value: '$' + number.format(territory.value.gdpPerCapita) }]
    : props.region?.stapleCoverage != null
      ? [{ name: 'Food needs covered', value: percentage.format(props.region.stapleCoverage) }]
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
      v-if="currentPopulation !== territory.population || migration || migrationRoutes.length || populationBalance?.calibratedRegions || displacementRoutes.length"
      class="overview-section" aria-labelledby="territory-population-change"
    >
      <div class="overview-section-header">
        <h3 id="territory-population-change">Population change</h3>
      </div>
      <dl v-if="currentPopulation !== territory.population" class="overview-facts">
        <div><dt>Opening population</dt><dd>{{ population.format(territory.population) }}</dd></div>
      </dl>
      <section v-if="populationBalance?.calibratedRegions" class="overview-subsection" aria-label="Population balance">
        <div class="overview-section-header">
          <h4>Births and deaths</h4>
          <time v-if="populationBalance.month" :datetime="populationBalance.month">
            {{ month.format(new Date(populationBalance.month + 'T00:00:00Z')) }}
          </time>
        </div>
        <dl v-if="populationBalance.births != null && populationBalance.baselineDeaths != null" class="overview-facts">
          <div><dt>Births</dt><dd>{{ population.format(populationBalance.births) }}</dd></div>
          <div><dt>Deaths from ordinary causes</dt><dd>{{ population.format(populationBalance.baselineDeaths) }}</dd></div>
          <div><dt>Natural change</dt><dd>{{ population.format(populationBalance.births - populationBalance.baselineDeaths) }}</dd></div>
        </dl>
        <p v-else>Monthly totals appear after the first accounting month.</p>
        <details v-if="populationBalance.baselines.length" class="overview-disclosure">
          <summary>Opening rates and sources</summary>
          <dl>
            <div v-for="row in populationBalance.baselines" :key="row.evidence.areaId">
              <dt>{{ row.evidence.area }} · {{ row.evidence.year }}</dt>
              <dd>{{ rates.format(row.birthsPerThousand) }} births and {{ rates.format(row.deathsPerThousand) }} deaths per 1,000 per year</dd>
              <dd>Applied to {{ population.format(row.regions) }} {{ row.regions === 1 ? 'region' : 'regions' }}</dd>
              <dd><a :href="row.evidence.source" :title="row.evidence.publication ?? undefined" target="_blank" rel="noopener noreferrer">
                {{ row.evidence.publisher ?? 'Source' }}
              </a></dd>
            </div>
          </dl>
        </details>
      </section>
      <section v-if="migration || migrationRoutes.length" class="overview-subsection" aria-label="Migration">
        <div class="overview-section-header">
          <h4>Migration</h4>
          <time v-if="migration" :datetime="migration.month">{{ month.format(new Date(migration.month + 'T00:00:00Z')) }}</time>
        </div>
        <dl v-if="migration" class="overview-facts">
          <div><dt>Arrivals</dt><dd>{{ population.format(migration.arrivals) }}</dd></div>
          <div><dt>Departures</dt><dd>{{ population.format(migration.departures) }}</dd></div>
          <div><dt>Net migration</dt><dd>{{ population.format(migration.arrivals - migration.departures) }}</dd></div>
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
      <section v-if="displacementRoutes.length || populationBalance?.militaryDeaths" class="overview-subsection" aria-label="Population affected by conflict">
        <h4>Population affected by conflict</h4>
        <dl class="overview-facts">
          <div v-if="populationBalance?.militaryDeaths">
            <dt>Military deaths to date</dt><dd>{{ population.format(populationBalance.militaryDeaths) }}</dd>
          </div>
          <div v-for="route in displacementRoutes" :key="route.id">
            <dt>{{ route.from }} &rarr; {{ route.to }}</dt>
            <dd>{{ population.format(route.away) }} away from home<br>
              <small>Last month · {{ population.format(route.displaced) }} displaced · {{ population.format(route.returned) }} returned</small>
            </dd>
          </div>
        </dl>
      </section>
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
