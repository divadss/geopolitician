<script setup lang="ts">
const partyInks=['#47877c','#da9251','#587ca5','#be6961','#8c78a8','#8ca360','#b09764','#55767f']
import CreditButton from './CreditButton.vue'
import { durationLabel, numberFormat, dateFormat } from './format'
import { prefs } from './observer/preferences'
import { t } from './observer/locale'
import TerritoryIcon from './TerritoryIcon.vue'
import type { Country } from './api'

type PresidentialBallot = NonNullable<NonNullable<Country['executive']>['ballot']>
const ballotNames = {
  Electors: 'Electoral college',
  Plurality: 'Plurality',
  Majority: 'Two-round system',
  Preference: 'Preferential ballot',
  Territorial: 'Plurality with regional requirements',
  Congress: 'Legislative vote if no majority',
  Confirmation: 'Nomination confirmed by referendum',
} satisfies Record<PresidentialBallot['method'], string>

function requirement(b: PresidentialBallot) {
  if (b.method === 'Territorial')
    return prefs.language === 'cs'
      ? `Alespoň ${b.threshold} % v ${b.districts} z ${b.of} územních celků`
      : `At least ${b.threshold}% in ${b.districts} of ${b.of} regions`
  if (b.threshold == null) return ''
  const share = (v: number, inclusive: boolean) => `${inclusive ? '≥' : '>'} ${v} %`
  const first = share(b.threshold, b.inclusive)
  if (b.alternative == null) return first
  const second = share(b.alternative, b.alternativeInclusive)
  return prefs.language === 'cs'
    ? `${first} nebo ${second} s náskokem přes ${b.margin} p. b.`
    : `${first} or ${second} with a lead over ${b.margin} pp`
}

function pollLabel(office: NonNullable<Country['executive']>) {
  if (office.ballot?.method === 'Confirmation') return 'Next confirmation vote'
  if (office.runoff && office.ballot?.method === 'Congress') return 'Presidential vote in parliament'
  return office.runoff ? 'Presidential runoff' : 'Next presidential election'
}

defineProps<{ country: Country }>()
const emit = defineEmits<{ politics: [] }>()
const integer = numberFormat({ maximumFractionDigits: 0 })
const percentage = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const firstRoundShare = numberFormat({ style: 'percent', maximumFractionDigits: 2 })
const dates = dateFormat({ dateStyle: 'long', timeZone: 'UTC' })

function displayDate(value: string) { return dates.format(new Date(value + 'T00:00:00Z')) }
</script>

<template>
  <section class="overview-section government-overview" aria-labelledby="territory-government-summary">
    <div class="overview-section-header">
      <h3 id="territory-government-summary"><TerritoryIcon name="politics" />Government</h3>
      <button v-if="country.institutions" type="button" class="overview-link" @click="emit('politics')">
        Open politics <span aria-hidden="true">→</span>
      </button>
    </div>
    <dl class="overview-facts">
      <div><dt>Political regime</dt><dd>{{ country.regime === 'Unspecified' ? '—' : t(country.regime) }}</dd></div>
      <div v-if="country.form && country.form !== country.regime"><dt>{{ t('State form') }}</dt><dd>{{ t(country.form) }}</dd></div>
      <div><dt>Government support</dt><dd>{{ percentage.format(country.governmentSupport / 100) }}<CreditButton metric="support" /></dd></div>
      <div v-if="country.leader">
        <dt><span>{{ country.leader.title }}</span> <small>· Affiliation</small></dt><dd>{{ country.leader.affiliation }}</dd>
      </div>
      <template v-if="country.parliamentary">
        <div
          v-for="office in [country.parliamentary.headOfGovernment, country.parliamentary.headOfState]"
          :key="office.title"
        >
          <dt><span>{{ office.title }}</span> <small>· Affiliation</small></dt>
          <dd>
            {{ office.affiliation }}
            <time class="office-date" :datetime="office.inOfficeSince">
              {{ office.termYears ? 'Term began' : 'Since' }} {{ displayDate(office.inOfficeSince) }}
            </time>
          </dd>
        </div>
        <div v-if="country.parliamentary.governingParties.length">
          <dt>Governing parties</dt><dd>{{ country.parliamentary.governingParties.map(t).join(', ') }}</dd>
        </div>
      </template>
    </dl>
    <details v-if="country.election || country.executive || country.assemblyOpening" class="overview-disclosure">
      <summary>Elections and mandates</summary>
      <dl class="overview-facts">
        <div v-if="country.assemblyOpening">
          <dt>{{ country.assemblyOpening.chamber }} convenes</dt>
          <dd>{{ displayDate(country.assemblyOpening.date) }}</dd>
        </div>
        <template v-if="country.election">
          <div>
            <dt>{{ country.election.chamber }}{{ prefs.language === 'cs' ? ' · ' : ' ' }}{{ country.election.renewsInParts ? 'election interval' : 'term' }}</dt>
            <dd>{{ country.election.termIsMaximum ? t('Up to') + ' ' : '' }}{{ durationLabel(country.election.termYears, 'year') }}</dd>
          </div>
          <div v-if="country.election.nextElection">
            <dt>{{ country.election.rerun ? 'Legislative election rerun' : country.election.earlyElection ? 'Early legislative election'
              : country.election.termIsMaximum && !country.election.recordedPollingDate ? 'Regular legislative election' : 'Next legislative election' }}</dt>
            <dd>{{ displayDate(country.election.nextElection) }}</dd>
          </div>
          <div v-if="country.election.winner">
            <dt>{{ country.assembly ? 'Largest group' : 'Elected party' }}</dt><dd>{{ country.election.winner.affiliation }}</dd>
          </div>
          <div v-if="country.assembly?.appointment">
            <dt>Government takes office</dt><dd>{{ displayDate(country.assembly.appointment) }}</dd>
          </div>
          <div v-if="!country.parliamentary && !country.leader && !country.executive && !country.assembly && country.election.formsGovernment && country.election.winner">
            <dt>Head of government · Affiliation</dt><dd>{{ country.election.winner.affiliation }}</dd>
          </div>
        </template>
        <template v-if="country.executive">
          <div><dt><span>{{ country.executive.office }}</span> <small>· Affiliation</small></dt><dd>{{ country.executive.affiliation }}</dd></div>
          <div><dt>Presidential term</dt><dd>{{ durationLabel(country.executive.termYears, 'year') }}</dd></div>
          <template v-if="country.executive.ballot">
            <div>
              <dt>{{ t('Presidential voting system') }}</dt>
              <dd>{{ t(ballotNames[country.executive.ballot.method]) }}</dd>
            </div>
            <div v-if="country.executive.ballot.threshold != null">
              <dt>{{ t('First-round requirement') }}</dt>
              <dd>{{ requirement(country.executive.ballot) }}</dd>
            </div>
            <div v-if="country.executive.ballot.interval > 1">
              <dt>{{ t('Terms required out of office') }}</dt>
              <dd>{{ country.executive.ballot.interval }}</dd>
            </div>
          </template>
          <div v-if="country.executive.nextTermYears != null">
            <dt>Next presidential term</dt><dd>{{ durationLabel(country.executive.nextTermYears, 'year') }}</dd>
          </div>
          <div v-if="country.executive.maximumTerms != null">
            <dt>{{ country.executive.lifetimeLimit ? 'Lifetime term limit' : 'Consecutive term limit' }}</dt>
            <dd>{{ country.executive.maximumTerms }}</dd>
          </div>
          <div v-if="country.executive.presidentElect">
            <dt>President-elect</dt>
            <dd>{{ country.executive.presidentElect.affiliation }}</dd>
          </div>
          <div><dt>Term started</dt><dd>{{ displayDate(country.executive.termStarted) }}</dd></div>
          <div v-if="country.executive.nextElection">
            <dt>{{ t(pollLabel(country.executive)) }}</dt>
            <dd>{{ displayDate(country.executive.nextElection) }}</dd>
          </div>
          <div v-if="country.executive.inauguration">
            <dt>Upcoming inauguration</dt><dd>{{ displayDate(country.executive.inauguration) }}</dd>
          </div>
        </template>
      </dl>
    </details>
    <details v-if="country.assembly" class="ballot assembly overview-disclosure">
      <summary>{{ prefs.language === 'cs' ? t(country.assembly.chamber) + ' · ' + t('Seats') : country.assembly.chamber + ' seats' }}</summary>
      <p class="assembly-summary">
        <template v-if="prefs.language === 'cs'">Počet mandátů {{ country.assembly.seats }} · K většině je potřeba {{ country.assembly.majority }}</template>
        <template v-else>{{ country.assembly.seats }} seats · {{ country.assembly.majority }} for a majority</template>
      </p>
      <p v-if="country.assembly.correctiveSeats" class="assembly-summary">
        {{ t('Extra seats for this term') }} {{ country.assembly.correctiveSeats }}
      </p>
      <dl v-if="country.assembly.supplementary">
        <div>
          <dt>{{ t('Next supplementary election') }}</dt>
          <dd>{{ displayDate(country.assembly.supplementary.due) }}</dd>
        </div>
        <div v-if="country.assembly.supplementary.districtSeats">
          <dt>{{ t('District seats to fill') }}</dt>
          <dd>{{ country.assembly.supplementary.districtSeats }}</dd>
        </div>
        <div v-if="country.assembly.supplementary.listSeats">
          <dt>{{ t('List seats to fill') }}</dt>
          <dd>{{ country.assembly.supplementary.listSeats }}</dd>
        </div>
      </dl>
      <dl v-if="country.assembly.lastSupplementary">
        <div>
          <dt>{{ t('Last supplementary election') }}</dt>
          <dd>{{ displayDate(country.assembly.lastSupplementary.on) }}</dd>
        </div>
        <div v-for="(gain, i) of country.assembly.lastSupplementary.gains" :key="i">
          <dt>{{ t(gain.party) }}</dt>
          <dd>+{{ gain.seats }}</dd>
        </div>
        <div v-if="country.assembly.lastSupplementary.unfilled">
          <dt>{{ t('Still vacant after the vote') }}</dt>
          <dd>{{ country.assembly.lastSupplementary.unfilled }}</dd>
        </div>
      </dl>
      <dl v-if="country.assembly.nonresident">
        <div>
          <dt>{{ t('Votes from abroad') }}</dt>
          <dd>{{ integer.format(country.assembly.nonresident.votes) }}</dd>
        </div>
        <div>
          <dt>{{ t('Registered abroad') }}</dt>
          <dd>{{ integer.format(country.assembly.nonresident.registered) }}</dd>
        </div>
        <div>
          <dt>{{ country.assembly.nonresident.byTurnout ? t('External seats by turnout') : t('External seats') }}</dt>
          <dd>{{ country.assembly.nonresident.seats }}</dd>
        </div>
        <div v-if="country.assembly.nonresident.reserved">
          <dt>{{ t('Reserved minority seats') }}</dt>
          <dd>{{ country.assembly.nonresident.reserved }}</dd>
        </div>
      </dl>
      <p v-if="country.assembly.constituent" class="assembly-summary">{{ t('Constituent assembly without a governing mandate') }}</p>
      <p v-else-if="country.assembly.provisional" class="assembly-summary">Provisional election result under review</p>
      <p v-else-if="country.assembly.outgoingSince" class="assembly-summary">
        {{ t('Outgoing cabinet since') }} {{ displayDate(country.assembly.outgoingSince) }}
      </p>
      <p v-else-if="country.assembly.caretaker" class="assembly-summary">Independent caretaker government</p>
      <p v-if="country.assembly.confidenceLostOn && !country.assembly.provisional && !country.assembly.constituent" class="assembly-summary">Government lost confidence on {{ displayDate(country.assembly.confidenceLostOn) }}</p>
      <p v-if="country.assembly.governmentSeats != null" class="assembly-summary">
        Government seats {{ country.assembly.governmentSeats }}
      </p>
      <p v-if="country.assembly.proposedParties?.length" class="assembly-summary">
        Incoming government · {{ country.assembly.proposedParties.map(t).join(', ') }}
      </p>
      <template v-if="country.assembly.confidence">
        <p v-if="country.assembly.confidence.abstainOnly" class="assembly-summary">
          {{ country.assembly.confidence.active ? 'Seats pledged to abstain on confidence' : 'Proposed abstentions on confidence' }}
          {{ country.assembly.confidence.toleratingSeats }}
        </p>
        <p v-else class="assembly-summary">
          {{ country.assembly.confidence.active ? 'Government and support seats' : 'Proposed government and support seats' }}
          {{ country.assembly.confidence.seatsWithSupport }}
        </p>
        <p v-if="!country.assembly.confidence.active" class="assembly-summary">
          {{ country.assembly.confidence.abstainOnly ? 'Tolerance agreement ·' : 'Confidence and supply ·' }}
          {{ country.assembly.confidence.parties.map(t).join(', ') }}
          <template v-if="country.assembly.confidence.effectiveOn">
            · {{ displayDate(country.assembly.confidence.effectiveOn) }}
          </template>
        </p>
      </template>
      <svg v-if="country.assembly.seats" viewBox="0 0 210 110" style="display:block;width:min(60%,240px);margin:12px auto" role="img" :aria-label="t('Seat allocation')">
        <path d="M20 102 A85 85 0 0 1 190 102" fill="none" stroke="var(--line)" stroke-width="31" />
        <path
          v-for="(g,i) in country.assembly.groups" :key="g.id" d="M20 102 A85 85 0 0 1 190 102" fill="none" :stroke="partyInks[i%partyInks.length]" stroke-width="30" pathLength="100"
          :stroke-dasharray="100*g.seats/country.assembly.seats+' 101'" :stroke-dashoffset="-100*country.assembly.groups.slice(0,i).reduce((s,v)=>s+v.seats,0)/country.assembly.seats"
        >
          <title>{{ g.name }} · {{ g.seats }}</title>
        </path>
        <path d="M105 0v38" stroke="var(--text)" stroke-width="1.5" />
        <text x="105" y="92" text-anchor="middle" fill="currentColor" font-size="24">{{ country.assembly.seats }}</text>
      </svg>
      <table aria-label="Seat allocation">
        <thead><tr><th scope="col">Group</th><th scope="col">Seats</th></tr></thead>
        <tbody>
          <tr v-for="(group,i) in country.assembly.groups" :key="group.id">
            <th scope="row">
              <span aria-hidden="true" :style="{color:partyInks[i%partyInks.length]}">●</span> {{ t(group.name) }}
              <small v-if="group.governing">Government</small>
              <small v-else-if="group.supportsGovernment">Confidence support</small>
              <small v-else-if="group.toleratesGovernment">Tolerance agreement</small>
            </th>
            <td>{{ group.seats }}</td>
          </tr>
        </tbody>
      </table>
    </details>
    <details v-if="country.election?.candidates?.length" class="ballot overview-disclosure">
      <summary>Legislative ballot</summary>
      <p class="assembly-summary">{{ t('Currently eligible groups') }}</p>
      <ul>
        <li v-for="candidate in country.election.candidates" :key="candidate.affiliation">{{ t(candidate.affiliation) }}</li>
      </ul>
    </details>
    <details v-if="country.executive?.candidates?.length" class="ballot overview-disclosure">
      <summary>Presidential ballot</summary>
      <p v-if="!country.executive.ballot?.registrationClosed" class="assembly-summary">{{ t('Currently eligible groups') }}</p>
      <p v-else-if="!country.executive.ballot?.firstRound" class="assembly-summary">{{ t('Registered nominations') }}</p>
      <p v-if="country.executive.ballot?.firstRound" class="assembly-summary">
        {{ t('First-round result') }} · {{ displayDate(country.executive.ballot.firstRound) }}
      </p>
      <ul>
        <li v-for="(candidate, index) in country.executive.candidates" :key="index">
          <span>{{ t(candidate.affiliation) }}</span>
          <strong v-if="country.executive.ballot?.firstShare != null && country.executive.ballot.secondShare != null">
            · {{ firstRoundShare.format((index ? country.executive.ballot.secondShare : country.executive.ballot.firstShare) / 100) }}
          </strong>
        </li>
      </ul>
    </details>
  </section>
</template>
