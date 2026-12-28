<script setup lang="ts">
import { credibilityScore } from './strategic'
import { t } from './observer/locale'
import { localCountry } from './observer/place-names'
import { agreementStatus } from './observer/reports'
import TerritoryIcon from './TerritoryIcon.vue'
import { numberFormat } from './format'
import { computed } from 'vue'
import type { TerritoryProfile } from './api'
import MembershipTable, { type MembershipRow } from './MembershipTable.vue'
import { compact, displayCountry } from './observer/preferences'
import { regionCodes } from './observer/region-codes'

const props = defineProps<{ profile: TerritoryProfile; regional: boolean; focusEurope?: boolean; section: 'place' | 'currency' | 'diplomacy' }>()
const cash = computed(() => {
  const local = props.profile.currency
  return local?.cash.map(code => code === local.id ? local.displayUnit?.code ?? code : code).join(', ')
})
const eu = computed(() => props.profile.europe)
const stages = {
  Partner: 'EEA partner', Candidate: 'Candidate country', Invited: 'Invited to negotiate',
  Negotiating: 'Accession negotiations', Suspended: 'Negotiations suspended', Ratification: 'Treaty ratification',
  Member: 'Member state', ExitVote: 'Withdrawal vote', Withdrawing: 'Withdrawal negotiations', Former: 'Former member',
}
const organizations = computed(() => {
  const rows: MembershipRow[] = []
  const europe = eu.value
  if (europe) {
    // The opening snapshot date is not an accession date.
    const organization = props.profile.organizations?.find(row => row.id === 'EU')
    rows.push({
      id: 'EU', name: 'European Union', status: europe.dissolved ? 'Dissolved' : stages[europe.stage],
      since: europe.dissolved ?? (europe.since > '2000-01-01' ? europe.since : organization?.memberSince ?? null),
      organization, europe,
    })
  }
  for (const org of props.profile.organizations ?? []) {
    if (org.active === false || (europe && org.id === 'EU')) continue
    rows.push({
      id: org.id, name: org.name, status: org.participationStatus ?? 'Member',
      since: org.participationStatus ? org.participationStatusSince : org.memberSince,
      organization: org, detail: org.governance, memberSince: org.memberSince, memberCount: org.memberCount,
    })
  }
  return rows
})
const votes = computed(() => [eu.value?.decision, eu.value?.tradeVote].filter(row => row != null))
const countryNames = new Intl.DisplayNames(['en'], { type: 'region' })
function countries(ids: string[]) {
  return ids.map(id => displayCountry({ id, name: regionCodes[id] && countryNames.of(regionCodes[id]) || id })).join(', ')
}
function treatyStatus(id: string, status: string) {
  const date = props.profile.nuclearPolicy?.simulatedChanges?.[id]
  return date ? agreementStatus(status) + ' · ' + t('Simulated decision on') + ' ' + t(date) : agreementStatus(status)
}
const labels = { place: 'Territory profile', currency: 'Currency and monetary policy', diplomacy: 'International status' }
const numbers = numberFormat({ maximumFractionDigits: 1 })
const exchange = numberFormat({ maximumSignificantDigits: 5 })
const percentages = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const religions = computed(() => Object.entries(props.profile.religion ?? {})
  .filter(([, share]) => share >= 0.001).sort((a, b) => b[1] - a[1]))
const landCover = computed(() => Object.entries(props.profile.terrain?.landCover ?? {}).sort((a, b) => b[1] - a[1]))
const climate = computed(() => Object.entries(props.profile.terrain?.climate ?? {}).sort((a, b) => b[1] - a[1]))
</script>

<template>
  <section :aria-label="t(labels[section])">
    <template v-if="section === 'place'">
      <dl v-if="profile.identity.administration || profile.identity.status !== 'Sovereign government'">
        <div><dt>Territorial status</dt><dd>{{ profile.identity.status }}</dd></div>
        <div v-if="profile.identity.administration"><dt>Administration</dt><dd>{{ profile.identity.administration }}</dd></div>
      </dl>

      <section v-if="profile.openingAdministration" aria-label="Opening civil administration">
        <h3>Civil administration on {{ profile.openingAdministration.opening }}</h3>
        <template v-for="item in profile.openingAdministration.cases" :key="item.id">
          <h4>{{ item.title }}</h4>
          <p>{{ item.geographicScope }}</p>
          <dl>
            <div v-for="evidence in item.evidence" :key="evidence.title">
              <dt>{{ evidence.title }}</dt>
              <dd><time v-if="evidence.on" :datetime="evidence.on">{{ evidence.on }} · </time>{{ evidence.detail }}</dd>
            </div>
          </dl>
          <p v-if="item.civilAreas?.lastTransfer">
            Land shares after the transfer on
            <time :datetime="item.civilAreas.lastTransfer">{{ item.civilAreas.lastTransfer }}</time>
            · Area A {{ item.civilAreas.areaA }}% · Area B {{ item.civilAreas.areaB }}%
          </p>
        </template>
      </section>

      <template v-if="profile.terrain">
        <h3><TerritoryIcon name="terrain" />Terrain and access</h3>
        <dl>
          <div><dt>Mean elevation</dt><dd>{{ numbers.format(profile.terrain.meanElevation) }} m</dd></div>
          <div><dt>Land above 1,000 m</dt><dd>{{ percentages.format(profile.terrain.highlandShare) }}</dd></div>
          <div><dt>Rugged terrain</dt><dd>{{ percentages.format(profile.terrain.ruggedShare) }}</dd></div>
          <div><dt>Transport access</dt><dd>{{ percentages.format(profile.terrain.transportAccess) }}</dd></div>
          <div><dt>Surface freight capacity</dt><dd>{{ percentages.format(profile.terrain.surfaceCapacity) }}</dd></div>
        </dl>
        <details v-if="climate.length">
          <summary>Climate zones</summary>
          <dl>
            <div v-for="[name, share] in climate" :key="name"><dt>{{ name }}</dt><dd>{{ percentages.format(share) }}</dd></div>
          </dl>
        </details>
        <details v-if="landCover.length">
          <summary>Land cover</summary>
          <dl>
            <div v-for="[name, share] in landCover" :key="name"><dt>{{ name }}</dt><dd>{{ percentages.format(share) }}</dd></div>
          </dl>
        </details>
      </template>

      <template v-if="!regional && religions.length">
        <h3>Religion</h3>
        <dl>
          <div v-for="[name, share] in religions" :key="name"><dt>{{ name }}</dt><dd>{{ percentages.format(share) }}</dd></div>
        </dl>
      </template>
    </template>

    <template v-else-if="section === 'currency' && profile.currency">
      <h3><TerritoryIcon name="perCapita" />Currency and monetary policy</h3>
      <dl>
        <div><dt>Currency</dt><dd>{{ profile.currency.activeName }}</dd></div>
        <div>
          <dt>Monetary authority</dt>
          <dd>{{ profile.currency.authority }}</dd>
        </div>
        <div v-if="profile.currency.historicalAuthority">
          <dt>Opening monetary authority</dt><dd>{{ profile.currency.historicalAuthority }}</dd>
        </div>
        <div><dt>Arrangement</dt><dd>{{ profile.currency.deviation ? profile.currency.regime : profile.currency.historicalRegime ?? profile.currency.regime }}</dd></div>
        <div v-if="profile.currency.deviation && profile.currency.historicalRegime"><dt>Opening historical arrangement</dt><dd>{{ profile.currency.historicalRegime }}</dd></div>
        <div><dt>Policy rate</dt><dd>{{ percentages.format(profile.currency.policyRate) }}</dd></div>
        <template v-if="profile.currency.displayUnit">
          <div><dt>Units per USD</dt><dd>{{ exchange.format(profile.currency.unitsPerDollar / profile.currency.displayUnit.divisor) }} {{ profile.currency.displayUnit.code }}</dd></div>
          <div><dt>Currency conversion in this report</dt><dd>1 {{ profile.currency.displayUnit.code }} = {{ profile.currency.displayUnit.divisor }} {{ profile.currency.id }}</dd></div>
        </template>
        <div v-else><dt>Units per USD</dt><dd>{{ exchange.format(profile.currency.unitsPerDollar) }}</dd></div>
        <div v-if="profile.currency.peg"><dt>Exchange-rate peg</dt><dd>{{ exchange.format(profile.currency.peg.ratio / (profile.currency.displayUnit?.divisor ?? 1)) }} per {{ profile.currency.peg.anchor }}</dd></div>
        <div v-if="profile.currency.deviation && !profile.currency.officialCurrency && !profile.currency.cash.includes(profile.currency.historicalCode)">
          <dt>Opening monetary unit</dt><dd>{{ profile.currency.historicalName }}</dd>
        </div>
        <div v-if="profile.currency.officialCurrency"><dt>Official currency</dt><dd>{{ profile.currency.officialCurrency }}</dd></div>
        <div v-if="profile.currency.paymentsAuthority"><dt>Payments authority</dt><dd>{{ profile.currency.paymentsAuthority }}</dd></div>
        <div><dt>Cash currencies</dt><dd>{{ cash }}</dd></div>
        <div v-if="profile.currency.openingCashIssuer">
          <dt>Opening banknote issuer</dt><dd>{{ profile.currency.openingCashIssuer }}</dd>
        </div>
      </dl>
      <details v-if="profile.currency.members.length > 1">
        <summary>Currency area · {{ profile.currency.members.length }} governments</summary>
        <p>{{ profile.currency.members.map(localCountry).join(', ') }}</p>
      </details>
    </template>

    <template v-else-if="section === 'diplomacy' && !regional">
      <h3 v-if="organizations.length"><TerritoryIcon name="diplomacy" />International organizations</h3>
      <MembershipTable
        v-if="organizations.length" :rows="organizations" aria-label="International organizations"
        :focus-id="focusEurope ? 'EU' : undefined"
      >
        <template v-if="eu" #EU>
          <p v-if="eu.dissolved">Dissolved on {{ eu.dissolved }}</p>
          <template v-else>
            <dl>
              <div v-if="eu.support != null"><dt>Support for integration</dt><dd>{{ numbers.format(eu.support) }}%</dd></div>
              <div v-if="eu.stage !== 'Partner' && eu.stage !== 'Former'">
                <dt>Alignment with EU rules</dt><dd>{{ eu.alignment }} / 100</dd>
              </div>
              <div v-if="eu.customs"><dt>Trade arrangement</dt><dd>{{ eu.customs }}</dd></div>
              <div><dt>Single market</dt><dd>{{ eu.singleMarket ? 'Yes' : 'No' }}</dd></div>
              <div><dt>Schengen · open borders</dt><dd>{{ eu.schengen ? 'Yes' : 'No' }}</dd></div>
              <div><dt>Euro area</dt><dd>{{ eu.euro ? 'Yes' : 'No' }} {{ eu.euroSince ?? '' }}</dd></div>
              <div v-if="eu.member"><dt>Council votes</dt><dd>{{ eu.councilVotes }} / {{ eu.councilTotal }}</dd></div>
              <div v-if="eu.member"><dt>European Parliament seats</dt><dd>{{ eu.parliamentSeats }} / {{ eu.parliamentTotal }}</dd></div>
            </dl>
            <p v-for="vote in votes" :key="vote.on + vote.outcome">
              {{ vote.on }} · {{ vote.outcome }}
              <span v-if="vote.parliamentTotal"><br>Parliament in favour {{ vote.parliamentYes }} / {{ vote.parliamentTotal }}</span>
              <span v-if="vote.councilTotal"><br>Council in favour {{ vote.councilYes }} / {{ vote.councilTotal }}</span>
              <span v-if="vote.ratificationTotal"><br>National ratifications · {{ vote.ratified }} / {{ vote.ratificationTotal }}</span>
              <span v-if="vote.objections.length"><br>Objections · {{ countries(vote.objections) }}</span>
            </p>
            <details>
              <summary>Current members · {{ eu.members.length }}</summary>
              <p>{{ countries(eu.members) }}</p>
            </details>
            <p>Bloc cohesion · {{ numbers.format(eu.cohesion) }} / 100</p>
            <p v-if="eu.population != null && eu.monthlyOutputUsd != null">
              EU population · {{ compact(eu.population) }}<br>
              Monthly EU output · {{ compact(eu.monthlyOutputUsd * 1e6) }} USD
            </p>
            <p v-if="eu.parliamentElected">European Parliament elected · {{ eu.parliamentElected }}</p>
          </template>
        </template>
      </MembershipTable>
      <h3 v-if="profile.nuclearPolicy">Nuclear policy and treaties</h3>
      <dl v-if="profile.nuclearPolicy">
        <div><dt>{{ t('Public status at opening') }}</dt><dd>{{ t(profile.nuclearPolicy.publicStatus) }}</dd></div>
        <div v-if="profile.nuclearPolicy.openingPledge">
          <dt>{{ t('No-first-use pledge at opening') }}</dt>
          <dd>
            <a :href="profile.nuclearPolicy.openingPledge.url" :title="t(profile.nuclearPolicy.openingPledge.name)" target="_blank" rel="noopener noreferrer">
              {{ t('Source') }} · {{ t(profile.nuclearPolicy.openingPledge.on) }}
            </a>
          </dd>
        </div>
        <template v-if="profile.nuclearPolicy.doctrine">
          <div><dt>{{ t('Current doctrine') }}</dt><dd>{{ t(profile.nuclearPolicy.doctrine.posture) }} · {{ t(profile.nuclearPolicy.doctrine.since) }}</dd></div>
          <div v-if="profile.nuclearPolicy.doctrine.pledgeOn"><dt>{{ t('Pledge credibility') }}</dt><dd>{{ credibilityScore(profile.nuclearPolicy.doctrine.credibility) }}</dd></div>
          <div v-if="profile.nuclearPolicy.doctrine.statement && !profile.nuclearPolicy.doctrine.reviewStarted">
            <dt>{{ t(profile.nuclearPolicy.doctrine.statement.decision) }}</dt><dd>{{ t(profile.nuclearPolicy.doctrine.statement.on) }}</dd>
          </div>
          <div v-if="profile.nuclearPolicy.doctrine.reviewStarted"><dt>{{ t('Pledge under review') }}</dt><dd>{{ t(profile.nuclearPolicy.doctrine.reviewStarted) }}</dd></div>
          <div v-if="profile.nuclearPolicy.doctrine.breachOn"><dt>{{ t('Last breach') }}</dt><dd>{{ t(profile.nuclearPolicy.doctrine.breachOn) }}</dd></div>
        </template>
        <div><dt>Non-Proliferation Treaty</dt><dd>{{ treatyStatus('npt', profile.nuclearPolicy.nptStatus) }}</dd></div>
        <div v-if="profile.nuclearPolicy.ctbtStatus"><dt>Comprehensive Nuclear-Test-Ban Treaty</dt><dd>{{ treatyStatus('ctbt', profile.nuclearPolicy.ctbtStatus) }}</dd></div>
        <div v-for="treaty in profile.nuclearPolicy.regionalTreaties" :key="treaty.id"><dt>{{ treaty.name }}</dt><dd>{{ treatyStatus(treaty.id, treaty.status) }}</dd></div>
      </dl>
      <h3 v-if="profile.assurances?.length">Security commitments</h3>
      <dl v-if="profile.assurances?.length">
        <div v-for="assurance in profile.assurances" :key="assurance.name">
          <dt>{{ assurance.name }}</dt><dd>{{ assurance.kind }} · {{ assurance.provider && assurance.recipient ? 'Mutual' : assurance.provider ? 'Provider' : 'Recipient' }}</dd>
        </div>
      </dl>
    </template>
  </section>
</template>
