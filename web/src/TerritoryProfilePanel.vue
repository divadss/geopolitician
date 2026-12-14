<script setup lang="ts">
import { numberFormat } from './format'
import { computed, ref, watch } from 'vue'
import type { TerritoryProfile } from './api'
import { flagAsset } from './map-assets'
import { compact, displayCountry } from './observer/preferences'
import { regionCodes } from './observer/region-codes'

const props = defineProps<{ profile: TerritoryProfile; regional: boolean; focusEurope?: boolean; section: 'place' | 'currency' | 'diplomacy' }>()
const eu = computed(() => props.profile.europe)
const europeanStatus = ref<HTMLDetailsElement>()
watch([europeanStatus, () => props.focusEurope], ([details, requested]) => {
  if (!details || !requested) return
  details.open = true
  details.querySelector('summary')?.focus({preventScroll:true})
  details.scrollIntoView({block:'start'})
}, {flush:'post'})
const organizations = computed(() => props.profile.organizations?.filter(row => !eu.value || row.id !== 'EU'))
const stages = {
  Partner: 'EEA partner', Candidate: 'Candidate country', Invited: 'Invited to negotiate',
  Negotiating: 'Accession negotiations', Suspended: 'Negotiations suspended', Ratification: 'Treaty ratification',
  Member: 'Member state', ExitVote: 'Withdrawal vote', Withdrawing: 'Withdrawal negotiations', Former: 'Former member',
}
const votes = computed(() => [eu.value?.decision, eu.value?.tradeVote].filter(row => row != null))
const countryNames = new Intl.DisplayNames(['en'], { type: 'region' })
function countries(ids: string[]) {
  return ids.map(id => displayCountry({ id, name: regionCodes[id] && countryNames.of(regionCodes[id]) || id })).join(', ')
}
function treatyStatus(id: string, status: string) {
  const date = props.profile.nuclearPolicy?.simulatedChanges?.[id]
  return date ? status + ' · Simulated decision on ' + date : status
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
  <section :aria-label="labels[section]">
    <template v-if="section === 'place'">
      <dl v-if="profile.identity.administration || profile.identity.status !== 'Sovereign government'">
        <div><dt>Territorial status</dt><dd>{{ profile.identity.status }}</dd></div>
        <div v-if="profile.identity.administration"><dt>Administration</dt><dd>{{ profile.identity.administration }}</dd></div>
        <div v-if="profile.identity.flagStatus && profile.identity.flagStatus !== 'Unverified or unavailable'">
          <dt>Flag</dt><dd>{{ profile.identity.flagStatus }}</dd>
        </div>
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
            Estimated land shares after the transfer on
            <time :datetime="item.civilAreas.lastTransfer">{{ item.civilAreas.lastTransfer }}</time>
            · Area A {{ item.civilAreas.areaA }}% · Area B {{ item.civilAreas.areaB }}%
          </p>
        </template>
      </section>

      <template v-if="profile.terrain">
        <h3>Terrain and access</h3>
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
      <h3>Currency and monetary policy</h3>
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
        <div><dt>Units per USD</dt><dd>{{ exchange.format(profile.currency.unitsPerDollar) }}</dd></div>
        <div v-if="profile.currency.peg"><dt>Exchange-rate peg</dt><dd>{{ exchange.format(profile.currency.peg.ratio) }} per {{ profile.currency.peg.anchor }}</dd></div>
        <div v-if="profile.currency.deviation && !profile.currency.officialCurrency && !profile.currency.cash.includes(profile.currency.historicalCode)">
          <dt>Opening monetary unit</dt><dd>{{ profile.currency.historicalName }}</dd>
        </div>
        <div v-if="profile.currency.officialCurrency"><dt>Official currency</dt><dd>{{ profile.currency.officialCurrency }}</dd></div>
        <div v-if="profile.currency.paymentsAuthority"><dt>Payments authority</dt><dd>{{ profile.currency.paymentsAuthority }}</dd></div>
        <div><dt>Cash currencies</dt><dd>{{ profile.currency.cash.join(', ') }}</dd></div>
        <div v-if="profile.currency.openingCashIssuer">
          <dt>Opening banknote issuer</dt><dd>{{ profile.currency.openingCashIssuer }}</dd>
        </div>
      </dl>
      <details v-if="profile.currency.members.length > 1">
        <summary>Currency area · {{ profile.currency.members.length }} governments</summary>
        <p>{{ profile.currency.members.join(', ') }}</p>
      </details>
    </template>

    <template v-else-if="section === 'diplomacy' && !regional">
      <h3 v-if="eu || organizations?.length">International organizations</h3>
      <ul v-if="eu || organizations?.length" class="profile-list">
        <li v-if="eu">
          <div class="flag" aria-hidden="true">
            <svg viewBox="0 0 640 480"><use :href="flagAsset('eu')" width="100%" height="100%" /></svg>
          </div>
          <details ref="europeanStatus">
            <summary>European Union · {{ eu.dissolved ? 'Dissolved' : stages[eu.stage] }}</summary>
            <p v-if="eu.dissolved">Dissolved on {{ eu.dissolved }}</p>
            <template v-else>
              <p v-if="eu.since > '2000-01-01'">Status since {{ eu.since }}</p>
              <dl>
                <div v-if="eu.support != null"><dt>Support for integration</dt><dd>{{ numbers.format(eu.support) }}%</dd></div>
                <div v-if="!eu.member && eu.stage !== 'Partner' && eu.stage !== 'Former'">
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
          </details>
        </li>
        <li v-for="organization in organizations" :key="organization.id">
          <div v-if="organization.flag" class="flag" aria-hidden="true">
            <svg viewBox="0 0 640 480"><use :href="flagAsset(organization.flag)" width="100%" height="100%" /></svg>
          </div>
          <details>
            <summary>{{ organization.name }}</summary>
            <p v-if="organization.governance">{{ organization.governance }}</p>
            <p v-if="organization.memberSince">Member since {{ organization.memberSince }}</p>
            <p v-if="organization.participationStatus">
              {{ organization.participationStatus }} since {{ organization.participationStatusSince }}
            </p>
          </details>
        </li>
      </ul>
      <h3 v-if="profile.nuclearPolicy">Nuclear policy and treaties</h3>
      <dl v-if="profile.nuclearPolicy">
        <div><dt>Public status</dt><dd>{{ profile.nuclearPolicy.publicStatus }}</dd></div>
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
