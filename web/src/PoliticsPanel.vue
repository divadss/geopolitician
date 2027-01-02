<script setup lang="ts">
import { t } from './observer/locale'
import { localRegion } from './observer/place-names'
import { displayCountry } from './observer/preferences'
import { numberFormat, dateFormat } from './format'
import { computed, defineAsyncComponent, ref } from 'vue'
import ConstitutionPanel from './ConstitutionPanel.vue'
import PoliticalLife from './PoliticalLife.vue'
import SeatMap from './visual/SeatMap.vue'
import { tx } from './states/catalog'
import type { Country, InstitutionProfile, Region, World } from './api'
import { politicalAxes } from './political-axes'

const props = defineProps<{
  profile: InstitutionProfile; country: Country; region?: Region; world: World; worldId?: string; archive: string
}>()
const InstitutionComparison = defineAsyncComponent(() => import('./InstitutionComparison.vue'))
const showComparison = ref(false)
defineEmits<{ cause: [id: string] }>()
const numbers = numberFormat({ maximumFractionDigits: 1 })
const percentages = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const twoVotes = computed(() => props.region?.ballot?.groups.some(g => g.listVotes != null))
const districtRegion = computed(() => {
  const id = props.region?.ballot?.districtRegion
  return id ? props.country.regions.find(region => region.id === id) : undefined
})
const reforms = computed(() => {
  const local = props.region && props.profile.regionalContracts?.[props.region.id]
  return [
    ...(local ? [{ title: 'Regional service charter', reform: local }] : []),
    ...(props.profile.serviceReform ? [{ title: 'Transfer of state powers', reform: props.profile.serviceReform }] : []),
  ]
})
const preferences = computed(() => props.region?.preferences ?? props.profile.preferences)
const authority = { state: 'State institutions', community: 'Self-governing communities', contract: 'Contractual providers' }
const dates = dateFormat({ dateStyle: 'long', timeZone: 'UTC' })
const date = (value:string) => dates.format(new Date(value + 'T00:00:00Z'))
const score = (value: unknown) => typeof value === 'number' ? numbers.format(value) : '—'
const axesScore = (axes: InstitutionProfile['laws']['axes'], key: string) =>
  score(key === 'economicFreedom' ? axes.economic.index : axes[key])
const economic = [
  ['businessEntry', 'Business entry'], ['contracts', 'Contracts and prices'], ['trade', 'Foreign trade'],
  ['propertyRights', 'Property and use rights'], ['choice', 'Choice of work or provider'],
] as const
const social = [
  ['familyChoices', 'Family arrangements'], ['genderRoles', 'Gender roles'],
  ['personalChoices', 'Personal choices'], ['socialChange', 'Acceptance of social change'],
] as const
const controls = computed(() => props.profile.access)
const restrictions = [
  ['isolation', 'Economic isolation'], ['planning', 'Central planning'], ['financialAccess', 'Access to foreign capital'],
  ['exit', 'Exit restrictions'], ['entry', 'Entry restrictions'], ['residence', 'Internal movement restrictions'],
  ['censorship', 'Information controls'], ['fear', 'Fear of reprisals'], ['grievance', 'Latent discontent'],
  ['statisticalConfidence', 'Confidence in official figures'], ['rationing', 'Food rationing'],
  ['informalShare', 'Informal market activity'], ['malnutrition', 'Persistent food deprivation'],
  ['powerShortage', 'Unserved electricity demand'],
] as const
const owners = [['private', 'Private'], ['public', 'Public'], ['cooperative', 'Cooperative'], ['common', 'Common']] as const
const preferenceGroups = computed(() => {
  const { economicFreedom, socialProgress, disagreement } = preferences.value
  const scoreAt = (value: number, offset: number) => score(Math.min(100, Math.max(0, value + offset)))
  return [[-disagreement, '25%'], [0, '50%'], [disagreement, '25%']].map(([shift, share]) => ({
    share, economy: scoreAt(economicFreedom, Number(shift)), society: scoreAt(socialProgress, Number(shift)),
  }))
})
</script>

<template>
  <section class="politics-profile" aria-label="Political profile">
    <h3 v-if="region">{{ localRegion(region) }} · Regional politics</h3>
    <details v-if="region?.ballot" class="assembly" open>
      <summary>Regional ballots</summary>
      <p class="comparison-note">{{ t(region.ballot.allocation) }}</p>
      <dl>
        <div><dt>Eligible voters</dt><dd>{{ numbers.format(region.ballot.eligible) }}</dd></div>
        <div v-if="districtRegion"><dt>{{ t('District seats counted with') }}</dt><dd>{{ localRegion(districtRegion) }}</dd></div>
        <div v-if="region.ballot.districtSizes?.length">
          <dt>{{ t('Seats in each district') }}</dt><dd>{{ region.ballot.districtSizes.join(' · ') }}</dd>
        </div>
        <div><dt>Ballots cast</dt><dd>{{ numbers.format(region.ballot.turnout) }}</dd></div>
      </dl>
      <table aria-label="Regional vote totals" class="regional-results">
        <thead>
          <tr>
            <th scope="col">{{ twoVotes ? t('Ballot') : t('Affiliation') }}</th>
            <th scope="col">Votes</th>
            <th scope="col">Seats</th>
          </tr>
        </thead>
        <template v-if="twoVotes">
          <tbody v-for="(group, index) in region.ballot.groups" :key="index">
            <tr><th scope="rowgroup" colspan="3">{{ group.affiliation }}</th></tr>
            <tr>
              <th scope="row">{{ t('Candidate votes') }}</th>
              <td>{{ numbers.format(group.votes) }}</td>
              <td>{{ group.seats ?? '—' }}</td>
            </tr>
            <tr>
              <th scope="row">{{ t('List votes') }}</th>
              <td>{{ group.listVotes == null ? '—' : numbers.format(group.listVotes) }}</td>
              <td>{{ group.listSeats ?? '—' }}</td>
            </tr>
          </tbody>
        </template>
        <tbody v-else>
          <tr v-for="(group, index) in region.ballot.groups" :key="index">
            <th scope="row">{{ group.affiliation }}</th>
            <td>{{ numbers.format(group.votes) }}</td>
            <td>{{ group.seats ?? '—' }}</td>
          </tr>
        </tbody>
      </table>
    </details>
    <details class="assembly" :open="!!region?.preferences">
      <summary>Public preferences <span v-if="region">· {{ region.preferences ? localRegion(region) : displayCountry(country) }}</span></summary>
      <dl>
        <div><dt>Economic freedom</dt><dd>{{ score(preferences.economicFreedom) }}</dd></div>
        <div v-for="[key, label] in social" :key="key"><dt>{{ label }}</dt><dd>{{ score(preferences[key]) }}</dd></div>
        <div><dt>Social progressivism</dt><dd>{{ score(preferences.socialProgress) }}</dd></div>
        <div><dt>Political disagreement</dt><dd>{{ score(preferences.disagreement) }}</dd></div>
      </dl>
      <table aria-label="Distribution of preferences">
        <thead><tr><th scope="col">Residents</th><th scope="col">Economic freedom</th><th scope="col">Social progress</th></tr></thead>
        <tbody>
          <tr v-for="(group, index) in preferenceGroups" :key="index">
            <th scope="row">{{ group.share }}</th><td>{{ group.economy }}</td><td>{{ group.society }}</td>
          </tr>
        </tbody>
      </table>
    </details>
    <h3 v-if="region">{{ displayCountry(country) }} · National institutions</h3>
    <ConstitutionPanel v-if="profile.constitution" :report="profile.constitution" :countries="world.countries" />
    <section v-if="country.succession" class="succession-contest">
      <h4>{{ t(country.succession.forced ? 'Leadership challenge' : 'Succession contest') }}</h4>
      <dl>
        <div><dt>{{ t('Since') }}</dt><dd>{{ date(country.succession.opened) }}</dd></div>
        <div><dt>{{ t('Incumbent bloc') }}</dt><dd>{{ t(country.succession.establishment) }}</dd></div>
        <div><dt>{{ t('Challenging bloc') }}</dt><dd>{{ t(country.succession.challenger) }}</dd></div>
        <div>
          <dt>{{ t('Challenger support') }}</dt>
          <dd>{{ percentages.format(country.succession.challengerSupport / 100) }}</dd>
        </div>
        <div v-if="country.succession.winner">
          <dt>{{ t('Winning group') }}</dt><dd>{{ t(country.succession.winner) }}</dd>
        </div>
      </dl>
      <p v-if="country.succession.forced && country.succession.winner === country.succession.establishment">
        {{ t('Leadership challenge defeated') }}
      </p>
    </section>
    <details v-if="!country.politics && country.assembly?.seats" class="assembly">
      <summary>{{ tx('Parliamentary seats','Rozložení mandátů') }}</summary>
      <SeatMap
        :key="country.id" :title="t(country.assembly.chamber)" :groups="country.assembly.groups"
        :majority="country.assembly.majority" :previous="country.assembly.previous" :total="country.assembly.seats"
        :closed="country.assembly.governmentSeats == null || country.assembly.groups.filter(g=>g.seats>0).length<2"
      />
    </details>
    <details v-if="worldId" class="assembly" @toggle="showComparison = ($event.target as HTMLDetailsElement).open">
      <summary>{{ t('Compare institutions') }}</summary>
      <InstitutionComparison
        v-if="showComparison" :world-id="worldId" :branch="world.branchId" :countries="world.countries"
        :country="country" :date="world.date" :archive="archive"
      />
    </details>
    <PoliticalLife
      v-if="country.politics" :key="country.id" :life="country.politics"
      :assembly="country.assembly" :region-id="region?.id"
    />
    <dl>
      <div v-if="!profile.constitution"><dt>Constitutional form</dt><dd>{{ t(profile.form) }}</dd></div>
      <div><dt>Authority in practice</dt><dd>{{ authority[profile.practice.authority] }}</dd></div>
      <div v-if="profile.arrangement"><dt>Economic arrangement</dt><dd>{{ profile.arrangement }}</dd></div>
      <div><dt>Rules since</dt><dd>{{ date(profile.since) }}</dd></div>
    </dl>
    <section v-for="{ title, reform } in reforms" :key="title" :aria-label="t(title)">
      <h4>{{ t(title) }}</h4>
      <dl>
        <div><dt>{{ t('Stage') }}</dt><dd>{{ t(reform.stage) }}</dd></div>
        <div><dt>{{ t('Contracted share of services') }}</dt><dd>{{ percentages.format(reform.progress) }}</dd></div>
        <div v-if="reform.progress < 1"><dt>{{ t('Resistance to reform') }}</dt><dd>{{ score(reform.opposition) }} / 100</dd></div>
        <div v-if="reform.poll"><dt>{{ t('Referendum') }}</dt><dd>{{ date(reform.poll) }}</dd></div>
        <div v-if="reform.yes != null"><dt>{{ t('Votes in favour') }}</dt><dd>{{ percentages.format(reform.yes / 100) }}</dd></div>
      </dl>
    </section>
    <details v-if="controls" class="access-profile">
      <summary>Isolation and living conditions</summary>
      <small>Higher restrictions mean less freedom of movement.</small>
      <dl>
        <div v-for="[key, label] in restrictions" :key="key">
          <dt>{{ label }}</dt><dd>{{ percentages.format(controls[key]) }}</dd>
        </div>
        <div><dt>Political departures this month</dt><dd>{{ numbers.format(controls.politicalExits) }}</dd></div>
        <div v-if="country.usesMoney"><dt>Official rate</dt><dd>{{ numbers.format(country.unitsPerDollar) }} {{ country.currency }} / USD</dd></div>
        <div v-if="country.usesMoney"><dt>Parallel market rate</dt><dd>{{ numbers.format(country.unitsPerDollar * controls.exchangePremium) }} {{ country.currency }} / USD</dd></div>
        <div v-if="profile.tradePartner"><dt>Share of industrial imports</dt>
          <dd>{{ profile.tradePartner }} · {{ percentages.format(controls.patronDependence) }}</dd>
        </div>
        <div v-if="profile.economicZone && controls.zoneShare > 0"><dt>Special economic zone</dt><dd>{{ profile.economicZone }}</dd></div>
      </dl>
    </details>
    <dl v-if="profile.effectiveOn">
      <div><dt>Reform effective date</dt><dd>{{ date(profile.effectiveOn) }}</dd></div>
      <div><dt>Implementation</dt><dd>{{ percentages.format(profile.transitionProgress ?? 0) }}</dd></div>
    </dl>
    <button v-if="profile.causeId" class="cause-link" @click="$emit('cause', profile.causeId)">View the institutional change</button>
    <details class="assembly" open>
      <summary>Laws and practice</summary>
      <dl>
        <div><dt>Legal authority</dt><dd>{{ authority[profile.laws.authority] }}</dd></div>
        <div v-if="!profile.constitution"><dt>Succession</dt><dd>{{ t(profile.succession) }}</dd></div>
        <div><dt>Legislature</dt><dd>{{ country.assembly?.chamber ?? profile.legislature }}</dd></div>
        <div><dt>Executive</dt><dd>{{ t(profile.executive) }}</dd></div>
        <div><dt>Administrative capacity</dt><dd>{{ percentages.format(profile.capacity) }}</dd></div>
      </dl>
      <table aria-label="Political axes">
        <thead><tr><th scope="col">Axis</th><th scope="col">Law</th><th scope="col">Practice</th></tr></thead>
        <tbody>
          <tr v-for="[key, label, low, high] in politicalAxes" :key="key">
            <th scope="row" :aria-label="t(label)"><details><summary>{{ label }}</summary><small>0 · {{ low }}<br>100 · {{ high }}</small></details></th>
            <td>{{ axesScore(profile.laws.axes, key) }}</td><td>{{ axesScore(profile.practice.axes, key) }}</td>
          </tr>
        </tbody>
      </table>
      <details class="ballot">
        <summary>Economic freedom components</summary>
        <dl><div v-for="[key, label] in economic" :key="key"><dt>{{ label }}</dt><dd>{{ score(profile.practice.axes.economic[key]) }}</dd></div></dl>
      </details>
    </details>
    <details class="assembly">
      <summary>Ownership and service financing</summary>
      <table aria-label="Sector ownership shares">
        <thead><tr><th scope="col">Control</th><th scope="col">Industry</th><th scope="col">Services</th></tr></thead>
        <tbody>
          <tr v-for="[key, label] in owners" :key="key">
            <th scope="row">{{ label }}</th>
            <td>{{ percentages.format(profile.practice.ownership.industry[key]) }}</td>
            <td>{{ percentages.format(profile.practice.ownership.services[key]) }}</td>
          </tr>
        </tbody>
      </table>
      <dl>
        <div><dt>Tax funding</dt><dd>{{ percentages.format(profile.practice.financing.tax) }}</dd></div>
        <div><dt>Service fees</dt><dd>{{ percentages.format(profile.practice.financing.fees) }}</dd></div>
        <div><dt>Voluntary funding</dt><dd>{{ percentages.format(profile.practice.financing.voluntary) }}</dd></div>
        <div><dt>Community resources</dt><dd>{{ percentages.format(profile.practice.financing.common) }}</dd></div>
        <div><dt>Provider choice</dt><dd>{{ score(profile.practice.providerChoice) }} / 100</dd></div>
      </dl>
    </details>
    <details class="assembly">
      <summary>Government programme</summary>
      <table v-if="profile.programs.length" aria-label="Governing party priorities">
        <thead><tr><th scope="col">Affiliation</th><th scope="col">Economic freedom</th><th scope="col">Social progress</th></tr></thead>
        <tbody>
          <tr v-for="program in profile.programs" :key="program.affiliation">
            <th scope="row">{{ program.affiliation }}</th><td>{{ score(program.economicFreedom) }}</td><td>{{ score(program.socialProgress) }}</td>
          </tr>
        </tbody>
      </table>
      <p v-else>No party programme is recorded for the current administration.</p>
      <dl v-if="profile.coalitionProgramme">
        <div><dt>Coalition economic freedom target</dt><dd>{{ score(profile.coalitionProgramme.economicFreedom) }}</dd></div>
        <div><dt>Coalition social progress target</dt><dd>{{ score(profile.coalitionProgramme.socialProgress) }}</dd></div>
      </dl>
    </details>

  </section>
</template>
