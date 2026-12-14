<script setup lang="ts">
import { numberFormat, dateFormat } from './format'
import { t } from './observer/locale'
import CountryPulse from './observer/CountryPulse.vue'
import type { Indicator, RankedCountry } from './rankings'
import type { WorldEvent } from './api'
import { currency, prefs } from './observer/preferences'
import { computed, ref, watch } from 'vue'
import { InlineIntervention, type InlineStatistic, type InterventionContext } from './interventions'
import type { Country, PopulationBalance, Region, World } from './api'
import TerritoryGovernmentSummary from './TerritoryGovernmentSummary.vue'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{
  intervention?: InterventionContext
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
const emit = defineEmits<{ applied: []; budget: []; select: [tab: TerritoryTab]; cause: [id: string]; trend:[key:Indicator]; story:[entry:WorldEvent] }>()

const number = numberFormat({ maximumFractionDigits: 1 })
const population = numberFormat()
const percentage = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const rates = numberFormat({ maximumFractionDigits: 3 })
const month = dateFormat({ month: 'long', year: 'numeric', timeZone: 'UTC' })
const territory = computed(() => props.region ?? props.country)
const currentPopulation = computed(() => (!props.region && props.country.accounting?.population != null)
  ? props.country.accounting.population : territory.value.presentPopulation ?? territory.value.population)
const initiatives = computed(() => props.constitution?.processes.filter(p =>
  (p.members.includes(props.country.id) || p.id === props.country.id) &&
  (!props.region || !p.regions.length || p.regions.includes(props.region.id))) ?? [])
const federation = computed(() => props.constitution?.federations.find(f => f.members.includes(props.country.id)))
const migration = computed(() => territory.value.migration)
const accounts = computed(() => props.region ? null : props.country.accounting)
const editing = ref<InlineStatistic>()
watch([() => !!props.intervention, () => prefs.currency], () => { editing.value = undefined })
type Card = { name: string; value: string; unit?: string; stat?: InlineStatistic }
const indicators = computed(() => {
  const people = currentPopulation.value
  const a = accounts.value
  const employment = a ? a.employed / Math.max(1, a.workforce) : territory.value.employment
  const satisfaction = a ? a.satisfactionTotal / Math.max(1, people) : territory.value.satisfaction
  const cards: Card[] = [
    { name: 'Population', value: population.format(people), stat: { metric: 'population', value: people } },
  ]
  if (props.country.usesMoney) {
    const ranked = !props.region ? props.rows.find(r => r.id === props.country.id)?.perCapita : null
    const usd = ranked ?? (a?.nominalOutput ?? territory.value.nominalOutput) * 12e6 / props.country.unitsPerDollar / Math.max(1, people)
    const rate = prefs.currency === 'USD' ? 1 : props.world?.countries.find(c => c.currency === prefs.currency)?.unitsPerDollar
    cards.push({
      name: 'Nominal GDP per capita',
      value: (prefs.currency !== 'USD' || prefs.language === 'cs') && props.world ? currency(usd, props.world.countries) : '$' + number.format(usd),
      stat: { metric: 'perCapita', value: usd * (rate ?? 1), unit: rate ? prefs.currency : 'USD' },
    })
  } else if (props.region?.stapleCoverage != null) {
    cards.push({ name: 'Food needs covered', value: percentage.format(props.region.stapleCoverage) })
  }
  cards.push(
    { name: 'Employment', value: percentage.format(employment), stat: { metric: 'employment', value: employment * 100, unit: '%' } },
    { name: 'Satisfaction', value: number.format(satisfaction), unit: '/ 100', stat: { metric: 'satisfaction', value: satisfaction, unit: '/ 100' } },
  )
  return cards
})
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
      <small v-if="intervention?.paused" class="scope-note">Changes are available when the world is running.</small>
      <dl class="overview-indicators">
        <div v-for="item in indicators" :key="item.name" :class="{ editing: editing && editing.metric === item.stat?.metric }">
          <dt>
            <button
              v-if="item.name === 'Nominal GDP per capita' && !region && rows.some(r => r.id === country.id && r.perCapita != null)"
              class="text-button indicator-link" :title="t('Current prices · monthly output × 12 per resident')" @click="emit('trend','perCapita')"
            >{{ item.name }}</button>
            <span v-else :title="item.stat?.metric === 'perCapita' ? t('Current prices · monthly output × 12 per resident') : undefined">{{ item.name }}</span>
            <button
              v-if="intervention && item.stat && editing?.metric !== item.stat.metric" type="button" class="text-button edit-stat" style="color:var(--gold)"
              :aria-label="t('Change for credits') + ' · ' + t(item.name)" :disabled="intervention.paused" @click="editing = item.stat"
            >±</button>
          </dt>
          <dd v-if="intervention && editing && editing.metric === item.stat?.metric">
            <InlineIntervention v-bind="intervention" :inline="editing" @close="editing = undefined" @applied="emit('applied')" />
          </dd>
          <dd v-else>{{ item.value }}<small v-if="item.unit">{{ item.unit }}</small>
            <small v-if="item.name === 'Nominal GDP per capita' && region?.openingEvidence && !region.openingEvidence.outputSource">Regional estimate</small>
          </dd>
        </div>
      </dl>
      <button v-if="region?.causeId" type="button" class="overview-link overview-explanation" @click="emit('cause', region.causeId)">
        Why did these indicators change? <span aria-hidden="true">&rarr;</span>
      </button>
    </section>

    <CountryPulse v-if="!region && world && rows.length" :country="country" :world="world" :rows="rows" @budget="emit('budget')" @trend="emit('trend',$event)" @story="emit('story',$event)" />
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

    <details v-if="!region && country.rural" class="overview-disclosure living-conditions">
      <summary>Basic services and food</summary>
      <dl class="overview-facts">
        <div v-if="country.rural.electricity != null"><dt>Access to electricity</dt><dd>{{ percentage.format(country.rural.electricity) }}</dd></div>
        <div v-if="country.rural.drinkingWater != null"><dt>Basic drinking water</dt><dd>{{ percentage.format(country.rural.drinkingWater) }}</dd></div>
        <div v-if="country.rural.underFiveRisk != null"><dt>Under-five mortality per 1,000 live births</dt><dd>{{ number.format(country.rural.underFiveRisk * 1000) }}</dd></div>
        <div><dt>Food needs met by own production</dt><dd>{{ percentage.format(country.rural.ownConsumption) }}</dd></div>
      </dl>
      <h4>Food needs met by income group</h4>
      <dl class="overview-facts">
        <div><dt>Lowest 20%</dt><dd>{{ percentage.format(country.rural.lowerCoverage) }}</dd></div>
        <div><dt>Middle 60%</dt><dd>{{ percentage.format(country.rural.middleCoverage) }}</dd></div>
        <div><dt>Highest 20%</dt><dd>{{ percentage.format(country.rural.upperCoverage) }}</dd></div>
        <template v-if="country.rural.gateway">
          <div><dt>Foreign transit port</dt><dd>{{ country.rural.gateway }}</dd></div>
          <div><dt>Transit capacity available</dt><dd>{{ percentage.format(country.rural.transitAvailability) }}</dd></div>
        </template>
      </dl>
    </details>
    <section
      v-if="(!region && country.separatePopulation) || currentPopulation !== territory.population || migration || migrationRoutes.length || populationBalance?.calibratedRegions || displacementRoutes.length"
      class="overview-section" aria-labelledby="territory-population-change"
    >
      <div class="overview-section-header">
        <h3 id="territory-population-change">Population change</h3>
      </div>
      <dl v-if="!region && country.separatePopulation" class="overview-facts">
        <div><dt>Comparable population</dt><dd>{{ population.format(currentPopulation - country.separatePopulation) }}</dd></div>
        <div><dt>Separately counted territories</dt><dd>{{ population.format(country.separatePopulation) }}</dd></div>
      </dl>
      <dl v-if="currentPopulation !== territory.population" class="overview-facts">
        <div v-if="populationBalance?.playerPopulation"><dt>Change in population from player interventions</dt><dd>{{ population.format(populationBalance.playerPopulation) }}</dd></div>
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
          <div v-if="!region && country.rural?.underFiveRisk != null"><dt>Of which under age five</dt><dd>{{ population.format(country.rural.underFiveDeaths) }}</dd></div>
          <div><dt>Natural change</dt><dd>{{ population.format(populationBalance.births - populationBalance.baselineDeaths) }}</dd></div>
        </dl>
        <p v-else>Monthly totals appear after the first accounting month.</p>
        <details v-if="populationBalance.baselines.length" class="overview-disclosure">
          <summary>Opening birth and death rates</summary>
          <dl>
            <div v-for="row in populationBalance.baselines" :key="row.evidence.areaId">
              <dt>{{ row.evidence.area }} · {{ row.evidence.year }}</dt>
              <dd>{{ rates.format(row.birthsPerThousand) }} births and {{ rates.format(row.deathsPerThousand) }} deaths per 1,000 per year</dd>
              <dd>Applied to {{ population.format(row.regions) }} {{ row.regions === 1 ? 'region' : 'regions' }}</dd>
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
        <div v-if="region.specialization"><dt>Economic specialization</dt><dd>{{ region.specialization }}</dd></div>
        <div><dt>Local priority</dt><dd>{{ region.community.priority }}</dd></div>
        <div><dt>Delegated services</dt><dd>{{ number.format(region.community.localBudget) }} M {{ country.currency }}</dd></div>
        <div><dt>Delivery capacity</dt><dd>{{ percentage.format(region.community.delivery) }}</dd></div>
        <template v-if="region.community.resilience">
          <div><dt>Local tension</dt><dd>{{ percentage.format(region.community.resilience.tension) }}</dd></div>
          <div v-if="region.community.resilience.months"><dt>Months of unrest</dt><dd>{{ region.community.resilience.months }}</dd></div>
          <div v-if="region.community.resilience.congestion"><dt>Tourism congestion</dt><dd>{{ percentage.format(region.community.resilience.congestion) }}</dd></div>
          <div v-if="region.community.resilience.visitorWater"><dt>Visitor water demand index</dt><dd>{{ percentage.format(region.community.resilience.visitorWater) }}</dd></div>
          <div><dt>Groundwater reserve</dt><dd>{{ percentage.format(region.community.resilience.groundwater) }}</dd></div>
          <div><dt>Water reuse</dt><dd>{{ percentage.format(region.community.resilience.recycling) }}</dd></div>
          <div><dt>Irrigation savings</dt><dd>{{ percentage.format(region.community.resilience.irrigation) }}</dd></div>
          <div v-if="region.community.resilience.desalination"><dt>Desalination capacity</dt><dd>{{ percentage.format(region.community.resilience.desalination) }}</dd></div>
          <div v-if="region.community.resilience.construction"><dt>Desalination project</dt><dd>{{ percentage.format(region.community.resilience.construction) }}</dd></div>
          <div v-if="region.community.resilience.waterInvestment"><dt>Water investment</dt><dd>{{ number.format(region.community.resilience.waterInvestment) }} M {{ country.currency }}</dd></div>
        </template>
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
            <small v-if="region?.openingEvidence">Model estimate</small>
          </dd>
        </div>
        <div v-if="region?.openingEvidence">
          <dt>Education coverage</dt>
          <dd>{{ percentage.format(region.educationCoverage) }}
            <small>Model estimate</small>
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
