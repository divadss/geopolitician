<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { localList } from './folio'
import { indicators as metrics, formatValue } from './rankings'
import Spark from './visual/MiniTrend.vue'
import { samples } from './visual/history'
import { copy } from './folio'
import { currencyUnits } from './money'
import CreditButton from './CreditButton.vue'
import { numberFormat, dateFormat, periodLabel } from './format'
import { t } from './observer/locale'
import TerritoryIcon from './TerritoryIcon.vue'
import type { Pulse } from './observer/atlas'
import RegionalRoutes from './RegionalRoutes.vue'
import CountryPulse from './observer/CountryPulse.vue'
import type { Indicator, RankedCountry } from './rankings'
import type { StatusBallot, WorldEvent } from './api'
import { localPlace, localRegion } from './observer/place-names'
import { loadPlaces, type Place } from './observer/geography-data'
import { currency, prefs, displayCountry } from './observer/preferences'
import { computed, ref, shallowRef, watch } from 'vue'
import { InlineIntervention, type InlineStatistic, type InterventionContext } from './interventions'
import type { Country, PopulationBalance, Region, World } from './api'
import TerritoryGovernmentSummary from './TerritoryGovernmentSummary.vue'
import type { TerritoryTab } from './territory-tabs'

const props = defineProps<{
  earth: boolean
  undivided: boolean
  intervention?: InterventionContext
  country: Country
  rows: RankedCountry[]
  membershipError?:boolean
  profile?:import('./api').TerritoryProfile
  comparisons?: Pulse['comparisons']
  world?: World
  region?: Region
  migrationRoutes: World['migrationRoutes']
  populationBalance?: PopulationBalance | null
  displacementRoutes: NonNullable<World['displacementRoutes']>
  constitution?: World['constitution']
  control?: { type: 'Military occupation' | 'Civil administration' | 'Territorial transfer'; authority: string }
}>()
const unit = computed(() => currencyUnits.value[props.country.currency])
const currencyCode = computed(() => unit.value?.code ?? props.country.currency)
const localAmount = (value: number) => number.format(value / (unit.value?.divisor ?? 1))
const routeScope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(r => r.id)))
const emit = defineEmits<{ memberships:[]; map: [mode: 'borders']; place: [x: number, y: number]; applied: []; budget: []; select: [tab: TerritoryTab]; cause: [id: string]; trend:[key:Indicator]; story:[entry:WorldEvent] }>()

const territory = computed(() => props.region ?? props.country)
const recreation = computed(() => territory.value.recreation)
const settlements = shallowRef<Place[]>()
const placesFailed = ref(false)
async function showSettlements(event: Event) {
  if (!(event.currentTarget as HTMLDetailsElement).open || settlements.value) return
  placesFailed.value = false
  try {
    const id = territory.value.id
    settlements.value = (await loadPlaces(props.earth)).filter(place => place.properties.id === id)
  } catch {
    placesFailed.value = true
  }
}

const number = numberFormat({ maximumFractionDigits: 1 })
const council = computed(() => props.region ? undefined : props.country.progress?.council)
const population = numberFormat()
const percentage = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const rates = numberFormat({ maximumFractionDigits: 3 })
const perThousand = numberFormat({ minimumFractionDigits: 1, maximumFractionDigits: 1 })
const calendarDate = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' })
const displayDate = (date: string) => calendarDate.format(new Date(date))
const openingRates = computed(() => {
  const regions = new Map(props.country.regions.map(region => [region.id, region]))
  const order = new Intl.Collator(prefs.language)
  return (props.populationBalance?.baselines ?? []).map(row => {
    const { areaId, area, regional } = row.evidence
    // A national rate can apply to multiple regions. Keep its actual geographic scope.
    const region = regions.get(areaId)
    const name = region ? localRegion(region) : areaId === props.country.id ? displayCountry(props.country)
      : regional ? localPlace(area) : displayCountry({ id: areaId, name: area })
    return { ...row, name }
  }).sort((a, b) => order.compare(a.name, b.name))
})
const currentPopulation = computed(() => (!props.region && props.country.accounting?.population != null)
  ? props.country.accounting.population : territory.value.presentPopulation ?? territory.value.population)
const initiatives = computed(() => props.constitution?.processes.filter(p =>
  (p.members.includes(props.country.id) || p.id === props.country.id) &&
  (!props.region || !p.regions.length || p.regions.includes(props.region.id))) ?? [])
const order = computed(() => props.constitution?.order)
const ballots = computed(() => order.value?.ballots?.filter(b => props.region ? b.region === props.region.id :
  b.parent === props.country.id || b.recipient === props.country.id || b.movement === props.country.id) ?? [])
const voteFormat = numberFormat({ style: 'percent', maximumFractionDigits: 2 })
function votesShare(count: number, vote: NonNullable<StatusBallot['vote']>) {
  return vote.yes + vote.no ? voteFormat.format(count / (vote.yes + vote.no)) : '—'
}
const status = computed(() => order.value?.governments.find(g => g.id === props.country.id))
const dissolved = computed(() => status.value?.status === 'Dissolved')
const terms = computed(() => props.constitution?.states.find(s => s.id === props.country.id)?.terms)
const movements = computed(() => order.value?.movements.filter(m =>
  m.parent === props.country.id && (!props.region || props.region.id === m.region)) ?? [])
const zones = computed(() => order.value?.zones.filter(z => props.region
  ? z.region === props.region.id : z.sovereign === props.country.id || z.controller === props.country.id) ?? [])
const territorialName = (id: string) => {
  const local = order.value?.movements.find(m => m.id === id)
  return local ? displayCountry(local) : memberName(id)
}
const federation = computed(() => props.constitution?.federations.find(f => f.members.includes(props.country.id)))
function memberName(id: string) {
  const member = props.world?.countries.find(c => c.id === id)
  const proposal = props.constitution?.processes.find(p => p.id === id)
  return member ? displayCountry(member) : proposal ? displayCountry(proposal) : t(id === 'NIR' ? 'Northern Ireland' : id === 'IRL' ? 'Ireland' : id)
}
const migration = computed(() => territory.value.migration)
const accounts = computed(() => props.region ? null : props.country.accounting)
const editing = ref<InlineStatistic>()
watch([() => props.intervention?.country, () => prefs.currency], () => { editing.value = undefined })
type OverviewIndicator = { id: InlineStatistic['metric'] | 'food'; name: string; value: string; unit?: string; stat?: InlineStatistic }
const indicators = computed(() => {
  const people = currentPopulation.value
  const a = accounts.value
  const employment = a ? a.employed / Math.max(1, a.workforce) : territory.value.employment
  const satisfaction = a ? a.satisfactionTotal / Math.max(1, people) : territory.value.satisfaction
  const cards: OverviewIndicator[] = [
    { id: 'population', name: 'Population', value: population.format(people), stat: { metric: 'population', value: people } },
  ]
  if (props.country.usesMoney) {
    const ranked = !props.region ? props.rows.find(r => r.id === props.country.id)?.perCapita : null
    const usd = ranked ?? (a?.nominalOutput ?? territory.value.nominalOutput) * 12e6 / props.country.unitsPerDollar / Math.max(1, people)
    const rate = prefs.currency === 'USD' ? 1 : props.world?.countries.find(c => c.currency === prefs.currency)?.unitsPerDollar
    cards.push({
      id: 'perCapita', name: 'Nominal GDP per capita',
      value: (prefs.currency !== 'USD' || prefs.language === 'cs') && props.world ? currency(usd, props.world.countries) : '$' + number.format(usd),
      stat: { metric: 'perCapita', value: usd * (rate ?? 1), unit: rate ? prefs.currency : 'USD' },
    })
  } else if (props.region?.stapleCoverage != null) {
    cards.push({ id: 'food', name: 'Food needs covered', value: percentage.format(props.region.stapleCoverage) })
  }
  cards.push(
    { id: 'employment', name: 'Employment', value: percentage.format(employment), stat: { metric: 'employment', value: employment * 100, unit: '%' } },
    { id: 'satisfaction', name: 'Satisfaction', value: number.format(satisfaction), unit: '/ 100', stat: { metric: 'satisfaction', value: satisfaction, unit: '/ 100' } },
  )
  return cards
})
const favorites=localList<Indicator>('atlas-indicators')
const ranked=computed(()=>props.rows.find(r=>r.id===props.country.id))
const available=computed(()=> (Object.keys(metrics) as Indicator[]).filter(k=>ranked.value?.[k]!=null))
const saved=computed(()=>available.value.filter(k=>favorites.value.includes(k)))
const ownershipRows=(item:NonNullable<Country['ownership']>['shares']['industry'])=>[
 {name:copy('Private','Soukromé'),value:item.private},{name:copy('Public','Státní'),value:item.public},
 {name:copy('Cooperatives','Družstva'),value:item.cooperative},{name:copy('Common','Společné'),value:item.common},
]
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
      <div class="overview-section-header">
        <h3 id="territory-indicators" class="overview-heading">Key indicators</h3>
        <button class="overview-link" type="button" @click="prefs.briefOverview = !prefs.briefOverview">
          {{ prefs.briefOverview ? 'Detailed overview' : 'Basic overview' }}
        </button>
      </div>
      <dl class="overview-indicators">
        <div v-for="item in indicators" :key="item.id" :data-indicator="item.id" :class="{ editing: editing && editing.metric === item.stat?.metric }">
          <dt>
            <button
              v-if="item.name === 'Nominal GDP per capita' && !region && rows.some(r => r.id === country.id && r.perCapita != null)"
              class="text-button indicator-link" :title="t('Current prices · monthly output × 12 per resident')" @click="emit('trend','perCapita')"
            >{{ item.name }}</button>
            <span v-else :title="item.stat?.metric === 'perCapita' ? t('Current prices · monthly output × 12 per resident') : undefined">{{ item.name }}</span>
            <button
              v-if="intervention && item.stat && editing?.metric !== item.stat.metric" type="button" class="text-button edit-stat"
              :title="t('Change for credits')" :aria-label="t('Change for credits') + ' · ' + t(item.name)" @click="editing = item.stat"
            >±</button>
          </dt>
          <dd v-if="intervention && editing && editing.metric === item.stat?.metric">
            <InlineIntervention v-bind="intervention" :inline="editing" @close="editing = undefined" @applied="emit('applied')" />
          </dd>
          <dd v-else><Spark v-if="ranked&&!region" :values="samples(ranked,item.id)" /><span :key="item.value" class="updated-number">{{ item.value }}</span><small v-if="item.unit">{{ item.unit }}</small></dd>
        </div>
      </dl>
      <button v-if="region?.causeId" type="button" class="overview-link overview-explanation" @click="emit('cause', region.causeId)">
        Why did these indicators change? <span aria-hidden="true">&rarr;</span>
      </button>
    </section>

    <section v-if="!region&&ranked" class="overview-section reading-list">
      <details>
        <summary>{{ copy('My indicators','Moje ukazatele') }} · {{ saved.length }}</summary>
        <div class="choose-metrics">
          <label v-for="k in available" :key="k"><input v-model="favorites" type="checkbox" :value="k"> {{ t(metrics[k][0]) }}</label>
        </div>
      </details>
      <dl class="overview-facts">
        <div v-for="k of saved" :key="k"><dt>{{ t(metrics[k][0]) }}</dt>
          <dd><Spark :values="samples(ranked,k)" /><span :key="ranked[k]??k" class="updated-number">{{ formatValue(ranked,k) }}</span></dd></div>
      </dl>
    </section>
    <details v-if="!region && country.ownership" class="overview-disclosure">
      <summary>{{ copy('Ownership and production', 'Vlastnictví a výroba') }}</summary>

      <Signals
        v-for="area of (['industry','services'] as const)" :key="area" kind="ring" :title="area==='industry'?copy('Industrial ownership','Vlastnictví průmyslu'):copy('Ownership of services','Vlastnictví služeb')"
        :format="percentage.format" :rows="ownershipRows(country.ownership.shares[area])"
      />
      <dl class="overview-facts">
        <div><dt>{{ copy('Private industry', 'Soukromý průmysl') }}</dt><dd>{{ percentage.format(country.ownership.shares.industry.private) }}</dd></div>
        <div><dt>{{ copy('State industry', 'Státní průmysl') }}</dt><dd>{{ percentage.format(country.ownership.shares.industry.public) }}</dd></div>
        <div><dt>{{ copy('Industrial cooperatives', 'Průmyslová družstva') }}</dt><dd>{{ percentage.format(country.ownership.shares.industry.cooperative) }}</dd></div>
        <div><dt>{{ copy('State share in services', 'Podíl státu ve službách') }}</dt><dd>{{ percentage.format(country.ownership.shares.services.public) }}</dd></div>
        <div v-if="country.ownership.planning != null"><dt>{{ copy('Planning', 'Míra plánování') }}</dt><dd>{{ percentage.format(country.ownership.planning) }}</dd></div>
        <div v-if="country.ownership.labourShare != null"><dt>{{ copy('Labour share', 'Podíl práce na příjmech') }}</dt><dd>{{ percentage.format(country.ownership.labourShare) }}</dd></div>
        <div v-if="country.ownership.hiddenUnemployment != null"><dt>{{ copy('Hidden unemployment', 'Skrytá nezaměstnanost') }}</dt><dd>{{ percentage.format(country.ownership.hiddenUnemployment) }}</dd></div>
      </dl>
    </details>

    <details v-if="recreation" class="overview-disclosure">
      <summary>{{ copy('Culture and sport', 'Kultura a sport') }}</summary>
      <dl class="overview-facts">
        <div><dt>{{ copy('Cultural appeal', 'Kulturní atraktivita') }}</dt><dd>{{ number.format(recreation.culture) }} / 100</dd></div>
        <div><dt>{{ copy('Sports facilities', 'Sportovní zázemí') }}</dt><dd>{{ number.format(recreation.facilities) }} / 100</dd></div>
        <div><dt>{{ copy('Regular physical activity', 'Pravidelně sportuje') }}</dt><dd>{{ percentage.format(recreation.participation / 100) }}</dd></div>
        <template v-if="!region && country.recreation">
          <div><dt>{{ copy('Sporting strength', 'Sportovní výkonnost') }}</dt><dd>{{ number.format(country.recreation.sportStrength) }} / 100</dd></div>
          <div><dt>{{ copy('Soft power', 'Měkká síla') }}</dt><dd>{{ number.format(country.recreation.softPower) }} / 100</dd></div>
        </template>
        <div><dt>{{ copy('Culture grants', 'Dotace na kulturu') }}</dt><dd>{{ localAmount(recreation.culturePaid) }} mil. {{ currencyCode }}</dd></div>
        <div><dt>{{ copy('Sport grants', 'Dotace na sport') }}</dt><dd>{{ localAmount(recreation.sportPaid) }} mil. {{ currencyCode }}</dd></div>
      </dl>
    </details>
    <details v-if="region || undivided" class="overview-disclosure region-settlements" @toggle="showSettlements">
      <summary>{{ t('Settlements') }}</summary>
      <p v-if="placesFailed" role="alert">{{ t('Some geographic records are unavailable.') }}</p>
      <p v-else-if="!settlements" role="status">{{ t('Loading places…') }}</p>
      <button
        v-for="city in settlements" :key="city.properties.name" type="button" class="overview-link"
        :title="t('Show on map')" @click="emit('place', ...city.geometry.coordinates)"
      ><TerritoryIcon name="locate" /> {{ localPlace(city.properties.name) }}</button>
    </details>
    <CountryPulse v-if="!prefs.briefOverview && !region && world && rows.length" :country="country" :world="world" :rows="rows" :membership-error="membershipError" :profile="profile" :comparisons="comparisons" @memberships="emit('memberships')" @budget="emit('budget')" @trend="emit('trend',$event)" @story="emit('story',$event)" />
    <section v-if="ballots.length || initiatives.length || status || zones.length || movements.length || federation" class="overview-section" aria-label="Statehood and borders">
      <div class="overview-section-header">
        <h3 class="overview-heading"><TerritoryIcon name="profile" />Statehood and borders</h3>
        <button type="button" class="overview-link" @click="emit('map', 'borders')">{{ t('Map of territorial changes') }}</button>
      </div>
      <details
        v-for="b in ballots" :key="b.region + b.opened" class="overview-disclosure territorial-ballot"
        :open="!!region || ballots.length === 1"
      >
        <summary>{{ localRegion({ id: b.region, name: b.name }) }} · {{ t(b.interrupted ? 'Process suspended' : b.stage) }}</summary>
        <h4>{{ t(b.recipient ? 'Accession' : 'Independence') }} · {{ memberName(b.parent) }}<template v-if="b.recipient"> → {{ memberName(b.recipient) }}</template></h4>
        <p v-if="b.reason"><strong>{{ t(b.reason) }}</strong></p>
        <dl class="overview-facts">
          <div><dt>{{ t(b.peaceSettlement ? 'Peace referendum' : 'Petition') }}</dt><dd>{{ displayDate(b.opened) }}</dd></div>
          <div><dt>{{ t(b.stage) }}</dt><dd>{{ displayDate(b.changed) }}</dd></div>
        </dl>
        <template v-if="b.vote">
          <div class="vote-shares">
            <span>{{ t('Yes') }} <strong>{{ votesShare(b.vote.yes, b.vote) }}</strong></span>
            <span>{{ t('No') }} <strong>{{ votesShare(b.vote.no, b.vote) }}</strong></span>
          </div>
          <div v-if="b.vote.yes + b.vote.no" class="vote-split" aria-hidden="true">
            <span :style="{ width: 100 * b.vote.yes / (b.vote.yes + b.vote.no) + '%' }" />
          </div>
          <dl class="overview-facts">
            <div><dt>{{ t('Vote held') }}</dt><dd>{{ displayDate(b.vote.on) }}</dd></div>
            <div><dt>{{ t('Yes') }} / {{ t('No') }}</dt><dd>{{ population.format(b.vote.yes) }} / {{ population.format(b.vote.no) }}</dd></div>
            <div><dt>{{ t('Invalid ballots') }}</dt><dd>{{ population.format(b.vote.invalid) }}</dd></div>
            <div><dt>{{ t('Turnout') }}</dt><dd>{{ percentage.format(b.vote.cast / Math.max(1, b.vote.electorate)) }} · {{ population.format(b.vote.cast) }} / {{ population.format(b.vote.electorate) }}</dd></div>
            <div v-if="b.vote.displaced"><dt>{{ t('Displaced voters') }}</dt><dd>{{ population.format(b.vote.displaced) }}</dd></div>
            <div v-if="b.vote.inaccessible"><dt>{{ t('Without access to a ballot') }}</dt><dd>{{ population.format(b.vote.inaccessible) }}</dd></div>
          </dl>
          <p>{{ t('A majority of valid votes and 40% turnout are required.') }}</p>
        </template>
        <dl v-if="b.decisions.length" class="overview-facts">
          <div v-for="d in b.decisions" :key="d.country">
            <dt>{{ memberName(d.country) }}</dt>
            <dd>{{ t(d.approved ? 'Approved' : 'Declined') }}<template v-if="d.seats"> · {{ d.votes }} / {{ d.seats }} {{ t('seats') }}</template></dd>
          </div>
        </dl>
        <p v-if="b.observers.length">{{ t('Independent observers') }} · {{ b.observers.map(memberName).join(' · ') }}</p>
      </details>
      <div v-if="status" class="overview-subsection">
        <h4 v-if="dissolved">{{ displayCountry(status) }} · {{ t('Dissolved on') }} {{ displayDate(status.since) }}</h4>
        <h4 v-else>{{ t(status.status) }} · {{ displayDate(status.since) }}</h4>
        <dl v-if="!dissolved" class="overview-facts">
          <div v-if="status.claimant"><dt>{{ t('Claimed by') }}</dt><dd>{{ memberName(status.claimant) }}</dd></div>
          <div v-if="status.guarantor"><dt>{{ t('Guarantor') }}</dt><dd>{{ memberName(status.guarantor) }}</dd></div>
          <div v-if="status.host"><dt>{{ t('Host government') }}</dt><dd>{{ memberName(status.host) }}</dd></div>
          <div v-if="terms"><dt>{{ t('Local resource entitlement') }}</dt><dd>{{ percentage.format(terms.resourceShare) }}</dd></div>
          <div v-if="terms?.transitPartner"><dt>{{ t('Port transit agreement') }}</dt><dd>{{ memberName(terms.transitPartner) }}</dd></div>
          <div v-if="status.unitedNations"><dt>{{ t('International membership') }}</dt><dd>{{ t('United Nations') }}</dd></div>
        </dl>
        <details v-if="status.recognition.length" class="overview-disclosure">
          <summary>{{ t(dissolved || status.status === 'In exile' ? 'Last recorded recognition' : 'Recognition by governments') }} · {{ status.recognition.length }}</summary>
          <p>{{ status.recognition.map(memberName).sort().join(' · ') }}</p>
        </details>
      </div>
      <details v-for="zone in zones" :key="zone.region" class="overview-disclosure">
        <summary>{{ localPlace(country.regions.find(r => r.id === zone.region)?.name ?? zone.region) }} · {{ t(zone.status) }}</summary>
        <dl class="overview-facts">
          <div><dt>{{ t('Sovereignty') }}</dt><dd>{{ memberName(zone.sovereign) }}</dd></div>
          <div><dt>{{ t('Effective control') }}</dt><dd>{{ territorialName(zone.controller) }} · {{ percentage.format(zone.share) }}</dd></div>
          <div v-if="zone.civilAuthority"><dt>{{ t('Civil administration') }}</dt><dd>{{ t(memberName(zone.civilAuthority)) }}</dd></div>
          <div><dt>{{ t('Territorial claims') }}</dt><dd>{{ zone.claims.map(territorialName).join(' · ') }}</dd></div>
        </dl>
      </details>
      <details v-for="m in movements" :key="m.region + '-movement'" class="overview-disclosure">
        <summary>{{ displayCountry(m) }} · {{ t(m.phase) }}</summary>
        <dl class="overview-facts">
          <div><dt>{{ t('Local support') }}</dt><dd>{{ percentage.format(m.support / 100) }}</dd></div>
          <div><dt>{{ t('Regional autonomy') }}</dt><dd>{{ percentage.format(m.autonomy) }}</dd></div>
          <div><dt>{{ t('Local community share') }}</dt><dd>{{ percentage.format(m.localCommunity) }}</dd></div>
          <div><dt>{{ t('Local language speakers') }}</dt><dd>{{ percentage.format(m.localLanguage) }}</dd></div>
          <div><dt>{{ t('Transfer dependence') }}</dt><dd>{{ percentage.format(m.dependency) }}</dd></div>
          <div v-if="m.sponsor"><dt>{{ t('External support') }}</dt><dd>{{ memberName(m.sponsor) }}</dd></div>
          <div v-if="m.defectors"><dt>{{ t('Defectors') }}</dt><dd>{{ population.format(m.defectors) }}</dd></div>
          <div v-if="m.disarmed"><dt>{{ t('Disarmed') }}</dt><dd>{{ population.format(m.disarmed) }}</dd></div>
        </dl>
      </details>
      <div v-if="federation" class="overview-subsection">
        <h4>{{ displayCountry(federation) }}</h4>
        <p>Member state since {{ displayDate(federation.since) }} · Federal presidency {{ memberName(federation.chair) }}</p>
        <p>Members · {{ federation.members.map(memberName).join(' · ') }}</p>
        <p>Cohesion {{ number.format(federation.cohesion) }}/100 · Common income tax target {{ percentage.format(federation.incomeTaxTarget) }}</p>
      </div>
      <details v-for="p in initiatives" :key="p.id" class="overview-disclosure">
        <summary>{{ displayCountry(p) }} · {{ t(p.stage) }}</summary>
        <p>{{ t(p.kind) }} · {{ displayDate(p.updated) }}</p>
        <p>{{ t(p.reason) }}</p>
        <dl class="overview-facts">
          <div v-if="p.observerMission"><dt>{{ t('International observers') }}</dt><dd>{{ t(p.observerMission) }}</dd></div>
          <div v-for="m in p.mandates" :key="m.member">
            <dt>{{ memberName(m.member) }} · {{ m.consent ? 'Consent' : 'No consent' }}</dt>
            <dd>Support {{ percentage.format(m.support / 100) }} · {{ t('Turnout') }} {{ percentage.format(m.turnout / 100) }}</dd>
          </div>
        </dl>
        <p v-if="p.kind === 'Status referendum'">Support measures independence. The other options are US statehood and the current territorial status.</p>
        <p v-if="p.kind === 'Reunification'">Only Northern Ireland would change jurisdiction. Both parts of the island vote separately.</p>
        <p v-if="p.kind === 'Recognition'">Recognition depends on diplomatic support after ratification.</p>
        <p v-if="!['Mandate handover', 'Unilateral declaration', 'Peace referendum', 'Consultative referendum'].includes(p.kind)">Ratification requires 55% support and 50% turnout in each vote.</p>
        <button v-if="p.eventId" class="overview-link" @click="emit('cause', p.eventId)">View decision →</button>
      </details>
    </section>
    <TerritoryGovernmentSummary v-if="!region" :country="country" @politics="emit('select', 'politics')" />

    <section v-if="!prefs.briefOverview" class="overview-section" aria-labelledby="territory-economy-summary">
      <div class="overview-section-header">
        <h3 id="territory-economy-summary"><TerritoryIcon name="economy" />Economy and resources</h3>
        <button type="button" class="overview-link" @click="emit('select', 'economy')">
          Open economy <span aria-hidden="true">&rarr;</span>
        </button>
      </div>
      <dl class="overview-facts">
        <div v-if="country.usesMoney">
          <dt>Purchasing power index</dt><dd>{{ number.format(territory.purchasingPower) }}</dd>
        </div>
        <template v-if="region?.localCurrency">
          <div><dt>Local currency per USD</dt><dd>{{ rates.format(region.localCurrency.unitsPerDollar) }} {{ region.localCurrency.code }}</dd></div>
          <div><dt>Monthly output</dt><dd>{{ number.format(region.localCurrency.output) }} {{ t('million') }} {{ region.localCurrency.code }}</dd></div>
          <div v-if="region.accounts"><dt>Household income</dt><dd>{{ number.format(region.localCurrency.householdIncome) }} {{ t('million') }} {{ region.localCurrency.code }}</dd></div>
        </template>
        <div v-if="region?.openingEvidence">
          <dt>Education coverage</dt><dd>{{ percentage.format(region.educationCoverage) }}</dd>
        </div>
        <div><dt>Industrial energy coverage</dt><dd>{{ percentage.format(region?.energyCoverage ?? country.energy.coverage) }}</dd></div>
        <div v-if="country.usesMoney && country.isState">
          <dt>Policy rate <small>{{ currencyCode }}</small></dt><dd>{{ percentage.format(country.policyRate) }}<CreditButton metric="interest" /></dd>
        </div>
      </dl>
    </section>

    <details v-if="!prefs.briefOverview && council" class="overview-disclosure">
      <summary><TerritoryIcon name="development" />Five-year plan · {{ council.startYear }}–{{ council.startYear + 4 }}</summary>
      <dl class="overview-facts">
        <div><dt>Annual growth target</dt><dd>{{ percentage.format(council.targetGrowth) }}</dd></div>
        <div><dt>Growth and employment performance</dt><dd>{{ percentage.format(council.performance) }}</dd></div>
        <div v-if="council.childLimit"><dt>General child limit per family</dt><dd>{{ council.childLimit }}</dd></div>
        <div><dt>Party influence · reformers</dt><dd>{{ percentage.format(council.reformers) }}</dd></div>
        <div><dt>Party influence · industrial planners</dt><dd>{{ percentage.format(council.planners) }}</dd></div>
        <div><dt>Party influence · social policy</dt><dd>{{ percentage.format(council.social) }}</dd></div>
      </dl>
    </details>

    <details v-if="!prefs.briefOverview && !region && country.rural" class="overview-disclosure living-conditions">
      <summary><TerritoryIcon name="food" />Basic services and food</summary>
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
      v-if="!prefs.briefOverview && ((!region && country.separatePopulation) || currentPopulation !== territory.population || migration || migrationRoutes.length ||
        openingRates.length || populationBalance?.month || populationBalance?.playerPopulation || populationBalance?.militaryDeaths || displacementRoutes.length)"
      class="overview-section" aria-labelledby="territory-population-change"
    >
      <div class="overview-section-header">
        <h3 id="territory-population-change"><TerritoryIcon name="population" />Population change</h3>
      </div>
      <dl v-if="!region && country.separatePopulation" class="overview-facts">
        <div><dt>Comparable population</dt><dd>{{ population.format(currentPopulation - country.separatePopulation) }}</dd></div>
        <div><dt>Separately counted territories</dt><dd>{{ population.format(country.separatePopulation) }}</dd></div>
      </dl>
      <dl v-if="currentPopulation !== territory.population || populationBalance?.playerPopulation" class="overview-facts">
        <div v-if="populationBalance?.playerPopulation"><dt>Change in population from player interventions</dt><dd>{{ population.format(populationBalance.playerPopulation) }}</dd></div>
        <div><dt>Opening population</dt><dd>{{ population.format(territory.population) }}</dd></div>
        <div><dt>Change since the start</dt><dd>{{ population.format(currentPopulation - territory.population) }}</dd></div>
      </dl>
      <section v-if="populationBalance && (populationBalance.month || openingRates.length)" class="overview-subsection" aria-label="Population balance">
        <template v-if="populationBalance.month && populationBalance.births != null && populationBalance.baselineDeaths != null">
          <Signals
            :title="copy('Population flows','Pohyby obyvatelstva')" :format="population.format"
            :rows="[{name:'Births',value:populationBalance.births},{name:'Deaths',value:-populationBalance.baselineDeaths},
                    ...migration&&migration.month===populationBalance.month?[{name:'Arrivals',value:migration.arrivals},{name:'Departures',value:-migration.departures}]:[]]"
          />
          <div class="overview-section-header">
            <h4>Births and deaths</h4>
            <time :datetime="populationBalance.month">{{ periodLabel(populationBalance.month) }}</time>
          </div>
          <dl class="overview-facts">
            <div><dt>Births</dt><dd>{{ population.format(populationBalance.births) }}</dd></div>
            <div><dt>Deaths from ordinary causes</dt><dd>{{ population.format(populationBalance.baselineDeaths) }}</dd></div>
            <div v-if="!region && country.rural?.underFiveRisk != null"><dt>Of which under age five</dt><dd>{{ population.format(country.rural.underFiveDeaths) }}</dd></div>
            <div><dt>Natural change</dt><dd>{{ population.format(populationBalance.births - populationBalance.baselineDeaths) }}</dd></div>
          </dl>
        </template>
        <details v-if="openingRates.length" class="overview-disclosure vital-rates">
          <summary>Opening birth and death rates</summary>
          <table>
            <caption>Annual rates per 1,000 residents</caption>
            <thead>
              <tr><th scope="col">Area</th><th scope="col">Birth rate</th><th scope="col">Death rate</th></tr>
            </thead>
            <tbody>
              <tr v-for="row in openingRates" :key="row.evidence.areaId">
                <th scope="row">{{ row.name }}</th>
                <td>{{ perThousand.format(row.birthsPerThousand) }} ‰</td>
                <td>{{ perThousand.format(row.deathsPerThousand) }} ‰</td>
              </tr>
            </tbody>
          </table>
        </details>
      </section>
      <section v-if="migration || migrationRoutes.length" class="overview-subsection" aria-label="Migration">
        <div class="overview-section-header">
          <h4>Migration</h4>
          <time v-if="migration" :datetime="migration.month">{{ periodLabel(migration.month) }}</time>
        </div>
        <dl v-if="migration" class="overview-facts">
          <div><dt>Arrivals</dt><dd>{{ population.format(migration.arrivals) }}</dd></div>
          <div v-if="migration.admissionLimit != null"><dt>Monthly admission limit</dt><dd>{{ population.format(migration.admissionLimit) }}</dd></div>
          <div><dt>Departures</dt><dd>{{ population.format(migration.departures) }}</dd></div>
          <div><dt>Net migration</dt><dd>{{ population.format(migration.arrivals - migration.departures) }}</dd></div>
        </dl>
        <RegionalRoutes
          v-if="migrationRoutes.length" kind="migration" :label="t('Migration routes')"
          :routes="migrationRoutes" :scope="routeScope" @cause="emit('cause', $event)"
        />
      </section>
      <section v-if="displacementRoutes.length || populationBalance?.militaryDeaths" class="overview-subsection" aria-label="Population affected by conflict">
        <h4>Population affected by conflict</h4>
        <dl v-if="populationBalance?.militaryDeaths" class="overview-facts">
          <div><dt>Military deaths to date</dt><dd>{{ population.format(populationBalance.militaryDeaths) }}</dd></div>
        </dl>
        <RegionalRoutes
          v-if="displacementRoutes.length" kind="displacement" :label="copy('Displacement and returns','Vysídlení a návraty')"
          :routes="displacementRoutes" :scope="routeScope" expanded
        />
      </section>
    </section>

    <details v-if="!prefs.briefOverview && region?.community" class="overview-disclosure">
      <summary><TerritoryIcon name="development" />Local government and environment</summary>
      <dl class="overview-facts">
        <div v-if="region.specialization"><dt>Economic specialization</dt><dd>{{ region.specialization }}</dd></div>
        <template v-if="region.district?.market">
          <div v-if="region.district.market.nonlocal != null"><dt>Residents registered elsewhere</dt><dd>{{ population.format(region.district.market.nonlocal) }}</dd></div>
          <div><dt>Monthly direct investment</dt><dd>{{ rates.format(region.district.market.investmentUsd) }} {{ t('million') }} USD</dd></div>
          <div><dt>Foreign capital stock</dt><dd>{{ rates.format(region.district.market.capitalUsd) }} {{ t('million') }} USD</dd></div>
        </template>
        <template v-if="region.community.autonomy">
          <div><dt>Regional governing party</dt><dd>{{ region.community.autonomy.government }}</dd></div>
          <div><dt>Regional election</dt><dd>{{ calendarDate.format(new Date(region.community.autonomy.elected)) }}</dd></div>
          <div><dt>Support for greater autonomy</dt><dd>{{ percentage.format(region.community.autonomy.support) }}</dd></div>
          <div><dt>Regional income tax</dt><dd>{{ percentage.format(region.community.autonomy.taxRate) }}</dd></div>
          <div><dt>Monthly block grant</dt><dd>{{ localAmount(region.community.autonomy.blockGrant) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div><dt>Cost of living index</dt><dd>{{ number.format(region.community.autonomy.costIndex * 100) }}</dd></div>
          <div><dt>Food reserves in months</dt><dd>{{ number.format(region.community.autonomy.foodMonths) }}</dd></div>
          <div><dt>European Union</dt><dd>{{ region.community.autonomy.euMember ? t('Member') : t('Outside the EU') }}</dd></div>
        </template>
        <div><dt>Local priority</dt><dd>{{ region.community.priority }}</dd></div>
        <div><dt>Local spending on public services</dt><dd>{{ region.localCurrency ? number.format(region.localCurrency.spending) : localAmount(region.community.localBudget) }} {{ t('million') }} {{ region.localCurrency?.code ?? currencyCode }}</dd></div>
        <div v-if="region.community.localReceipts"><dt>Retained tax revenue</dt><dd>{{ localAmount(region.community.localReceipts) }} {{ t('million') }} {{ currencyCode }}</dd></div>
        <div v-if="region.community.employmentShift"><dt>Structural employment effect</dt><dd>{{ rates.format(100 * region.community.employmentShift) }} {{ t('pp') }}</dd></div>
        <div v-if="!region.community.autonomy && region.community.federalTransfer"><dt>Net regional transfer</dt><dd>{{ localAmount(region.community.federalTransfer) }} {{ t('million') }} {{ currencyCode }}</dd></div>
        <template v-if="region.community.stateBudget">
          <div><dt>Shared tax receipts</dt><dd>{{ localAmount(region.community.stateBudget.sharedRevenue) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div><dt>{{ country.id === 'CHE' ? t('Cantonal debt') : t('Debt to the federation') }}</dt><dd>{{ localAmount(region.community.stateBudget.debt) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div><dt>{{ country.id === 'CHE' ? t('Cantonal borrowing') : t('New federal loans') }}</dt><dd>{{ localAmount(region.community.stateBudget.borrowing) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div><dt>Regional interest payments</dt><dd>{{ localAmount(region.community.stateBudget.interest) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div><dt>Regional principal repaid</dt><dd>{{ localAmount(region.community.stateBudget.repayment) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div v-if="country.id !== 'CHE'"><dt>Informal employment</dt><dd>{{ percentage.format(region.community.stateBudget.informalWork) }}</dd></div>
          <div v-if="country.id !== 'CHE'"><dt>Targeted family benefits</dt><dd>{{ localAmount(region.community.stateBudget.familyAid) }} {{ t('million') }} {{ currencyCode }}</dd></div>
          <div v-if="country.id !== 'CHE'"><dt>Family benefit coverage</dt><dd>{{ percentage.format(region.community.stateBudget.coverage) }}</dd></div>
        </template>
        <div v-if="region.community.informalHousing"><dt>Residents in informal housing</dt><dd>{{ percentage.format(region.community.informalHousing) }}</dd></div>
        <div><dt>Delivery capacity</dt><dd>{{ percentage.format(region.community.delivery) }}</dd></div>
        <template v-if="region.community.resilience">
          <div><dt>Local tension</dt><dd>{{ percentage.format(region.community.resilience.tension) }}</dd></div>
          <div v-if="region.community.resilience.months"><dt>Months of unrest</dt><dd>{{ region.community.resilience.months }}</dd></div>
          <div v-if="region.community.resilience.congestion"><dt>Pressure on local infrastructure</dt><dd>{{ percentage.format(region.community.resilience.congestion) }}</dd></div>
          <div v-if="region.community.resilience.visitorWater"><dt>Visitor water demand index</dt><dd>{{ percentage.format(region.community.resilience.visitorWater) }}</dd></div>
          <div><dt>Groundwater reserve</dt><dd>{{ percentage.format(region.community.resilience.groundwater) }}</dd></div>
          <div><dt>Water reuse</dt><dd>{{ percentage.format(region.community.resilience.recycling) }}</dd></div>
          <div><dt>Irrigation savings</dt><dd>{{ percentage.format(region.community.resilience.irrigation) }}</dd></div>
          <div v-if="region.community.resilience.irrigationShortage"><dt>Unmet irrigation demand</dt><dd>{{ percentage.format(region.community.resilience.irrigationShortage) }}</dd></div>
          <div v-if="region.community.resilience.desalination"><dt>Desalination capacity</dt><dd>{{ percentage.format(region.community.resilience.desalination) }}</dd></div>
          <div v-if="region.community.resilience.construction"><dt>Desalination project</dt><dd>{{ percentage.format(region.community.resilience.construction) }}</dd></div>
          <div v-if="region.community.resilience.waterInvestment"><dt>Water investment</dt><dd>{{ localAmount(region.community.resilience.waterInvestment) }} {{ t('million') }} {{ currencyCode }}</dd></div>
        </template>
        <div v-if="region.specialization !== region.community.specialization"><dt>Leading sector</dt><dd>{{ region.community.specialization }}</dd></div>
        <div><dt>Industry cluster strength</dt><dd>{{ percentage.format(region.community.cluster) }}</dd></div>
        <div><dt>Urban residents</dt><dd>{{ percentage.format(region.community.urban) }}</dd></div>
        <div><dt>Warming since opening</dt><dd>{{ rates.format(region.community.warming) }} °C</dd></div>
        <div><dt>Rainfall vs baseline</dt><dd>{{ percentage.format(region.community.rainfall) }}</dd></div>
        <div><dt>Water reserves</dt><dd>{{ percentage.format(region.community.water) }}</dd></div>
        <div><dt>Water stress</dt><dd>{{ percentage.format(region.community.stress) }}</dd></div>
        <div><dt>Resources remaining</dt><dd>{{ percentage.format(region.community.resources) }}</dd></div>
        <div><dt>Pollution</dt><dd>{{ percentage.format(region.community.pollution) }}</dd></div>
      </dl>
    </details>

  </div>
</template>

<style scoped>
.territorial-ballot :is(h4, p) { margin: 5px 0 8px; line-height: 1.4; }
.territorial-ballot p { color: var(--muted); font-size: .92em; }
.territorial-ballot p strong { color: var(--gold); }
.vote-shares { display: flex; justify-content: space-between; gap: 8px; margin-top: 8px; font-variant-numeric: tabular-nums; }
.vote-split { margin-block: 4px 8px; height: 7px; background: var(--gold); }
.vote-split span { display: block; height: 100%; background: var(--mint); }
</style>

<style scoped>
.choose-metrics{max-height:250px;overflow:auto;display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,165px),1fr))}
.choose-metrics label{padding:7px;cursor:pointer;overflow-wrap:anywhere}
.reading-list dd{overflow-wrap:anywhere}
</style>
