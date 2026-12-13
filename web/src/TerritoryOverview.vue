<script setup lang="ts">
import OpeningEvidence from './observer/OpeningEvidence.vue'
import CountryPulse from './observer/CountryPulse.vue'
import type { Indicator, RankedCountry } from './rankings'
import type { WorldEvent } from './api'
import { currency, prefs } from './observer/preferences'
import { computed, ref } from 'vue'
import type { Country, PopulationBalance, Region, World } from './api'
import TerritoryGovernmentSummary from './TerritoryGovernmentSummary.vue'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{
  editable?: boolean
  country: Country
  rows: RankedCountry[]
  world?: World
  region?: Region
  migrationRoutes: World['migrationRoutes']
  populationBalance?: PopulationBalance | null
  displacementRoutes: NonNullable<World['displacementRoutes']>
  constitution?: World['constitution']
  control?: { type: 'Military occupation' | 'Civil administration' | 'Territorial transfer'; authority: string }
}>()
const emit = defineEmits<{ intervene: [metric: string]; select: [tab: TerritoryTab]; cause: [id: string]; trend:[key:Indicator]; story:[entry:WorldEvent] }>()

const evidence = ref<InstanceType<typeof OpeningEvidence>>()
function showEvidence() {
  const panel = evidence.value?.$el as HTMLDetailsElement | undefined
  if (!panel) return
  panel.open = true
  panel.querySelector('summary')?.focus()
  panel.scrollIntoView({ block: 'nearest' })
}
const number = new Intl.NumberFormat('en', { maximumFractionDigits: 1 })
const population = new Intl.NumberFormat('en')
const percentage = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 1 })
const rates = new Intl.NumberFormat('en', { maximumFractionDigits: 3 })
const month = new Intl.DateTimeFormat('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const territory = computed(() => props.region ?? props.country)
const currentPopulation = computed(() => (!props.region && props.country.accounting?.population != null)
  ? props.country.accounting.population : territory.value.presentPopulation ?? territory.value.population)
const initiatives = computed(() => props.constitution?.processes.filter(p =>
  (p.members.includes(props.country.id) || p.id === props.country.id) &&
  (!props.region || !p.regions.length || p.regions.includes(props.region.id))) ?? [])
const federation = computed(() => props.constitution?.federations.find(f => f.members.includes(props.country.id)))
const migration = computed(() => territory.value.migration)
const accounts = computed(() => props.region ? null : props.country.accounting)
const editableStats: Record<string,string> = {
  'Population': 'population', 'GDP per capita': 'perCapita', 'Employment': 'employment', 'Satisfaction': 'satisfaction',
}
const indicators = computed(() => [
  { name: 'Population', value: population.format(currentPopulation.value) },
  ...(props.country.usesMoney
    ? [{ name: 'GDP per capita', value: prefs.currency !== 'USD' && props.world ? currency(accounts.value ? accounts.value.realOutputUsd * 12e6 / Math.max(1,currentPopulation.value) : territory.value.gdpPerCapita,props.world.countries) : '$' + number.format(accounts.value ? accounts.value.realOutputUsd * 12e6 / Math.max(1, currentPopulation.value) : territory.value.gdpPerCapita) }]
    : props.region?.stapleCoverage != null
      ? [{ name: 'Food needs covered', value: percentage.format(props.region.stapleCoverage) }]
      : []),
  { name: 'Employment', value: percentage.format(accounts.value ? accounts.value.employed / Math.max(1, accounts.value.workforce) : territory.value.employment) },
  { name: 'Satisfaction', value: number.format(accounts.value ? accounts.value.satisfactionTotal / Math.max(1, currentPopulation.value) : territory.value.satisfaction), unit: '/ 100' },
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
          <dt>
            <span>{{ item.name }}</span>
            <button
              v-if="editable && editableStats[item.name]" type="button" class="text-button" style="color:var(--gold)"
              :aria-label="'Změnit za kredity · ' + item.name" @click="emit('intervene', editableStats[item.name]!)"
            >±</button>
          </dt>
          <dd>{{ item.value }}<small v-if="item.unit">{{ item.unit }}</small>
            <button
              v-if="item.name === 'GDP per capita' && region?.openingEvidence" type="button" class="overview-link" @click="showEvidence"
            >{{ region.openingEvidence.outputSource ? 'Regional calibration' : 'Regional estimate' }}</button>
          </dd>
        </div>
      </dl>
      <OpeningEvidence v-if="region?.openingEvidence" :key="region.id" ref="evidence" :region="region" :evidence="region.openingEvidence" />
      <button v-if="region?.causeId" type="button" class="overview-link overview-explanation" @click="emit('cause', region.causeId)">
        Why did these indicators change? <span aria-hidden="true">&rarr;</span>
      </button>
    </section>

    <CountryPulse v-if="!region && world && rows.length" :country="country" :world="world" :rows="rows" @trend="emit('trend',$event)" @story="emit('story',$event)" />
    <section v-if="initiatives.length" class="overview-section" aria-label="Statehood and borders">
      <h3 class="overview-heading">Statehood and borders</h3>
      <div v-if="federation" class="overview-subsection">
        <h4>{{ federation.name }}</h4>
        <p>Member state since {{ federation.since }} · Federal presidency {{ federation.chair }}</p>
        <p>Members · {{ federation.members.join(' · ') }}</p>
        <p>Cohesion {{ number.format(federation.cohesion) }}/100 · Common income tax target {{ percentage.format(federation.incomeTaxTarget) }}</p>
      </div>
      <details v-for="p in initiatives" :key="p.id" class="overview-disclosure">
        <summary>{{ p.name }} · {{ p.stage }}</summary>
        <p>{{ p.kind }} · {{ p.updated }}</p>
        <p>{{ p.reason }}</p>
        <dl class="overview-facts">
          <div v-for="m in p.mandates" :key="m.member">
            <dt>{{ m.member === 'NIR' ? 'Northern Ireland' : m.member === 'IRL' ? 'Ireland' : m.member }} · {{ m.consent ? 'Consent' : 'No consent' }}</dt>
            <dd>{{ number.format(m.support) }}% support · {{ number.format(m.turnout) }}% turnout</dd>
          </div>
        </dl>
        <p v-if="p.kind === 'Status referendum'">Support measures independence. The other options are US statehood and the current territorial status.</p>
        <p v-if="p.kind === 'Reunification'">Only Northern Ireland would change jurisdiction. Both parts of the island vote separately.</p>
        <p v-if="p.kind === 'Recognition'">The model checks diplomatic support for an agreed change of status after ratification.</p>
        <p>Model estimates. Ratification requires 55% support and 50% turnout in each vote.</p>
        <button v-if="p.eventId" class="overview-link" @click="emit('cause', p.eventId)">View decision →</button>
      </details>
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
        <div v-if="populationBalance?.playerPopulation"><dt>Změna počtu obyvatel zásahy hráčů</dt><dd>{{ population.format(populationBalance.playerPopulation) }}</dd></div>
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
          <div v-if="migration.admissionLimit != null"><dt>Monthly admission limit</dt><dd>{{ population.format(migration.admissionLimit) }}</dd></div>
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

    <details v-if="region?.community" class="overview-disclosure">
      <summary>Local government and environment</summary>
      <dl class="overview-facts">
        <div><dt>Local priority</dt><dd>{{ region.community.priority }}</dd></div>
        <div><dt>Delegated services</dt><dd>{{ number.format(region.community.localBudget) }} M {{ country.currency }}</dd></div>
        <div><dt>Delivery capacity</dt><dd>{{ percentage.format(region.community.delivery) }}</dd></div>
        <div><dt>Specialization</dt><dd>{{ region.community.specialization }}</dd></div>
        <div><dt>Industry cluster strength</dt><dd>{{ percentage.format(region.community.cluster) }}</dd></div>
        <div><dt>Urban residents</dt><dd>{{ percentage.format(region.community.urban) }}</dd></div>
        <div><dt>Warming since opening</dt><dd>{{ rates.format(region.community.warming) }} °C</dd></div>
        <div><dt>Rainfall vs baseline</dt><dd>{{ percentage.format(region.community.rainfall) }}</dd></div>
        <div><dt>Water reserves</dt><dd>{{ percentage.format(region.community.water) }}</dd></div>
        <div><dt>Water stress</dt><dd>{{ percentage.format(region.community.stress) }}</dd></div>
        <div><dt>Resources remaining</dt><dd>{{ percentage.format(region.community.resources) }}</dd></div>
        <div><dt>Pollution</dt><dd>{{ percentage.format(region.community.pollution) }}</dd></div>
      </dl>
      <small>Model estimates. The local budget is included in public services.</small>
    </details>

    <section class="overview-section" aria-labelledby="territory-economy-summary">
      <div class="overview-section-header">
        <h3 id="territory-economy-summary">Economy and resources</h3>
        <button type="button" class="overview-link" @click="emit('select', 'economy')">
          Open economy <span aria-hidden="true">&rarr;</span>
        </button>
      </div>
      <dl class="overview-facts">
        <div v-if="country.usesMoney">
          <dt>Purchasing power</dt>
          <dd>{{ number.format(territory.purchasingPower) }}
            <button v-if="region?.openingEvidence" class="text-button" @click="showEvidence">Model estimate</button>
          </dd>
        </div>
        <div v-if="region?.openingEvidence">
          <dt>Education coverage</dt>
          <dd>{{ percentage.format(region.educationCoverage) }}
            <button class="text-button" @click="showEvidence">Model estimate</button>
          </dd>
        </div>
        <div><dt>Industrial energy coverage</dt><dd>{{ percentage.format(region?.energyCoverage ?? country.energy.coverage) }}</dd></div>
        <div v-if="country.usesMoney && country.isState">
          <dt>Policy rate <small>{{ country.currency }}</small></dt><dd>{{ percentage.format(country.policyRate) }}</dd>
        </div>
      </dl>
    </section>
  </div>
</template>
