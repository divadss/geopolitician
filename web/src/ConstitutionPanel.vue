<script setup lang="ts">
import { computed, ref } from 'vue'
import type { Country } from './api'
import { durationLabel, numberFormat, percentLabel } from './format'
import { displayCountry } from './observer/preferences'
import { t } from './observer/locale'
import { points, relationship, structure, translated, type ConstitutionalReport } from './institutions'
import * as law from './constitutional-labels'
import PowerDiagram from './PowerDiagram.vue'
import MinistryArticles from './MinistryArticles.vue'

const props = defineProps<{ report: ConstitutionalReport; countries: Country[] }>()
const s = computed(() => props.report.summary)
const joint = computed(() => props.report.mandate?.joint)
const count = numberFormat({ maximumFractionDigits: 0 }).format
const p = computed(() => props.report.procedure)
const e = computed(() => props.report.emergency)
const l = computed(() => props.report.legislature)
const ballot = computed(() => props.report.investiture)
const early = computed(() => props.report.earlyVote)
const limits = computed(() => p.value.limits)
const formation = computed(() => p.value.formation)
const hearing = computed(() => props.report.formation)
const r = computed(() => props.report.ratification)
const crown = computed(() => props.report.crown)
const committee = computed(() => props.report.committee)
const college = computed(() => props.report.college)
const showPower = ref(false)
const blocs = computed(() => {
  const b = s.value.chamber
  if (!b?.total) return []
  return [
    { label: 'Cabinet parties', count: b.cabinet, color: 'var(--ok)' },
    { label: 'External support', count: b.allies, color: 'var(--outside-support)' },
    { label: 'Opposition', count: b.opposition, color: 'var(--gold)' },
    { label: 'No alignment', count: b.unassigned, color: 'var(--muted)' },
    { label: 'Vacant seats', count: b.vacant, color: 'var(--line)' },
  ].filter(bloc => bloc.count > 0).map(bloc => ({ ...bloc, width: 100 * bloc.count / b.total + '%' }))
})
const display = (id: string) => {
  const country = props.countries.find(c => c.id === id)
  return country ? displayCountry(country) : t('Former state')
}
const yes = (value: boolean) => t(value ? 'Yes' : 'No')
const months = (n: number) => durationLabel(n, 'month')
const issues = computed(() => !!(l.value?.dispute || l.value?.case && !l.value.case.decided ||
  s.value.emergency || s.value.suspended || crown.value && crown.value.regency !== 'None' || committee.value?.vacancy))
</script>

<template>
  <section class="constitution" :aria-label="t('Institutions and mandates')">
    <h3>{{ t(s.form) }}</h3>
    <p class="status">
      {{ s.suspended ? t('Constitution and elections suspended') : translated(s.system) }}
      <span v-if="s.structure"> · {{ translated(s.structure, structure) }}</span>
    </p>
    <p v-if="s.emergency && e" class="warning">{{ t('State of emergency') }} · {{ translated(e.cause, law.emergency) }}</p>
    <p v-if="hearing" class="warning">
      {{ t('Government formation in progress') }} · {{ t('Next review') }} {{ t(hearing.due) }}
    </p>
    <p v-if="report.nomination" class="warning">
      {{ t(report.nomination.substitute ? 'Successor approved' : 'Cabinet nomination') }} · {{ t(report.nomination.party) }}<br>
      {{ t('Next review') }} {{ t(report.nomination.due) }}
    </p>
    <p v-if="report.constituent" class="warning">{{ t('Constituent assembly') }}</p>
    <div v-if="blocs.length && s.chamber" class="balance">
      <div class="seats" aria-hidden="true">
        <i v-for="bloc in blocs" :key="bloc.label" :style="{ width: bloc.width, background: bloc.color }" />
      </div>
      <ul :aria-label="t('Parliamentary blocs')">
        <li v-for="bloc in blocs" :key="bloc.label">
          <i :style="{ background: bloc.color }" />{{ t(bloc.label) }} <b>{{ bloc.count }}</b>
        </li>
      </ul>
    </div>
    <details class="assembly" @toggle="showPower = ($event.target as HTMLDetailsElement).open">
      <summary>{{ t('Distribution of power') }}</summary>
      <PowerDiagram v-if="showPower" :summary="s" />
      <dl v-if="s.relationship || s.capacity != null || report.districts">
        <div v-if="s.relationship">
          <dt>{{ t('Executive and legislature') }}</dt>
          <dd>{{ translated(s.relationship, relationship) }}<small v-if="report.relationshipMonths"> · {{ months(report.relationshipMonths) }}</small></dd>
        </div>
        <div v-if="report.head"><dt>{{ t('Head of state') }}</dt><dd>{{ t(report.head) }}</dd></div>
        <div v-if="report.cabinet"><dt>{{ t('Cabinet leadership') }}</dt><dd>{{ t(report.cabinet) }}</dd></div>
        <div v-if="report.securityShare != null && !s.suspended">
          <dt>{{ t('Head of state’s share of security decisions') }}</dt><dd>{{ percentLabel(report.securityShare) }}</dd>
        </div>
        <div v-if="report.friction != null"><dt>{{ t('Institutional friction') }}</dt><dd>{{ points(report.friction * 100) }} / 100</dd></div>
        <div v-if="s.capacity != null"><dt>{{ t('Decision capacity') }}</dt><dd>{{ points(s.capacity) }} / 100</dd></div>
        <div v-if="s.distortion != null"><dt>{{ t('Information distortion') }}</dt><dd>{{ points(s.distortion) }} / 100</dd></div>
        <div v-if="report.districts"><dt>{{ t('Separate local administrations') }}</dt><dd>{{ report.districts }}</dd></div>
      </dl>
      <p v-if="report.oligarchic" class="warning">{{ t('Concentrated wealth dominates political decisions.') }}</p>
    </details>

    <details class="assembly">
      <summary>{{ t('Succession and constitutional rules') }}</summary>
      <p v-if="s.suspended" class="warning">{{ t('These rules are suspended.') }}</p>
      <dl>
        <div><dt>{{ t('Succession') }}</dt><dd>{{ translated(s.succession) }}</dd></div>
        <div v-if="report.premier">
          <dt>{{ t('Selection of the prime minister') }}</dt><dd>{{ t('Direct election') }}</dd>
        </div>
        <div v-if="report.premier">
          <dt>{{ t('Cabinet presentation period') }}</dt><dd>{{ durationLabel(report.premier.formationDays, 'day') }}</dd>
        </div>
        <div v-if="report.premier?.due">
          <dt>{{ t(report.premier.stage === 'Runoff' ? 'Prime ministerial runoff'
            : report.premier.stage === 'Formation' ? 'Government formation deadline' : 'Direct election of the prime minister') }}</dt>
          <dd>{{ t(report.premier.due) }}</dd>
        </div>
        <div v-if="report.premier?.first">
          <dt>{{ t(report.premier.second ? 'Runoff parties' : 'Premier-elect’s party') }}</dt>
          <dd>{{ report.premier.first }}<template v-if="report.premier.second"> · {{ report.premier.second }}</template></dd>
        </div>
        <div v-if="report.mandate">
          <dt>{{ t('Term of the head of state') }}</dt>
          <dd>{{ report.mandate.years == null ? t('Until the next agreed election') : durationLabel(report.mandate.years, 'year') }}</dd>
        </div>
        <div v-if="report.mandate?.limit"><dt>{{ t('Term limit') }}</dt><dd>{{ report.mandate.limit }}</dd></div>
        <div v-if="report.mandate?.next && !s.suspended">
          <dt>{{ t('Next selection of the head of state') }}</dt><dd>{{ t(report.mandate.next) }}</dd>
        </div>
        <div v-if="joint?.terms && report.mandate?.limit">
          <dt>{{ t('Terms served') }}</dt><dd>{{ joint.terms }}</dd>
        </div>
        <div v-if="joint?.confidenceDissolves">
          <dt>{{ t('Loss of confidence') }}</dt><dd>{{ t('New legislative and presidential elections') }}</dd>
        </div>
        <div v-if="joint?.nominees.length">
          <dt>{{ t('Candidates nominated by parliament') }} · {{ joint.nominees.length }}</dt>
          <dd>{{ joint.nominees.map(p => t(p)).join(' · ') }}</dd>
        </div>
        <div v-if="joint?.result?.total">
          <dt>{{ t('Winning presidential vote') }} · {{ t(joint.result.date) }}</dt>
          <dd>{{ count(joint.result.votes) }} / {{ count(joint.result.total) }} · {{ percentLabel(joint.result.votes / joint.result.total) }}</dd>
        </div>
        <div v-if="report.mandate?.round">
          <dt>{{ t('Last round of indirect voting') }}</dt><dd>{{ report.mandate.round }} · {{ t('Votes') }} {{ report.mandate.votes }}</dd>
        </div>
        <div v-if="report.mandate?.acting"><dt>{{ t('Head of state') }}</dt><dd>{{ t('Acting') }}</dd></div>
        <template v-if="crown">
          <div><dt>{{ t('Crown') }}</dt><dd>{{ translated(crown.rule, law.succession) }}</dd></div>
          <div v-if="crown.acceded"><dt>{{ t('Accession to the throne') }}</dt><dd>{{ t(crown.acceded) }}</dd></div>
          <div v-if="crown.rule !== 'Elective' && crown.rule !== 'ExOfficio'">
            <dt>{{ t('Recognized heir') }}</dt><dd>{{ yes(crown.hasHeir) }}</dd>
          </div>
          <div v-if="crown.termYears"><dt>{{ t('Royal term') }}</dt><dd>{{ durationLabel(crown.termYears, 'year') }}</dd></div>
          <div v-if="crown.rotating"><dt>{{ t('Rotation among ruling houses') }}</dt><dd>{{ yes(true) }}</dd></div>
          <div v-if="crown.shared"><dt>{{ t('Shared crown') }}</dt><dd>{{ yes(true) }}</dd></div>
          <div v-if="crown.regency !== 'None'"><dt>{{ t('Regency') }}</dt><dd>{{ translated(crown.regency, law.regency) }}</dd></div>
          <div v-if="crown.rivalClaim"><dt>{{ t('Competing claim to the throne') }}</dt><dd>{{ yes(true) }}</dd></div>
          <div v-if="crown.support != null"><dt>{{ t('Council support') }}</dt><dd>{{ crown.support }}</dd></div>
        </template>
        <template v-if="committee">
          <div><dt>{{ t('Party leadership') }}</dt><dd>{{ translated(committee.basis, law.leadership) }}</dd></div>
          <div><dt>{{ t('Party and state offices') }}</dt><dd>{{ t(committee.jointOffice ? 'Held jointly' : 'Held separately') }}</dd></div>
          <div><dt>{{ t('Reformers in the committee') }}</dt><dd>{{ committee.reformSeats }} / {{ committee.seats }}</dd></div>
          <div><dt>{{ t('Generational changes') }}</dt><dd>{{ committee.generations }}</dd></div>
          <div v-if="committee.vacancy"><dt>{{ t('Vacancy') }}</dt><dd>{{ months(committee.vacancy) }}</dd></div>
          <div v-if="committee.purges"><dt>{{ t('Purges') }}</dt><dd>{{ committee.purges }}</dd></div>
          <div v-if="committee.decision">
            <dt>{{ t('Last committee vote') }} · {{ t(committee.decision.date) }}</dt>
            <dd>{{ translated(committee.decision.motion, law.motion) }} · {{ committee.decision.votes }} / {{ committee.decision.seats }}</dd>
          </div>
        </template>
        <template v-if="college">
          <div><dt>{{ t('Collective presidency') }} · {{ college.members }}</dt><dd>{{ college.affiliations.map(t).join(' · ') }}</dd></div>
          <div><dt>{{ t('Consensus') }}</dt><dd>{{ points(college.consensus) }} / 100</dd></div>
          <div><dt>{{ t('Chair since') }}</dt><dd>{{ t(college.chairSince) }}</dd></div>
          <div v-if="college.rotationMonths"><dt>{{ t('Rotation interval') }}</dt><dd>{{ months(college.rotationMonths) }}</dd></div>
        </template>
        <div><dt>{{ t('Assent to laws') }}</dt><dd>{{ translated(p.assent, law.assent) }}</dd></div>
        <div>
          <dt>{{ t(p.earlyVote ? 'Dissolution by the executive' : 'Dissolution of parliament') }}</dt>
          <dd>{{ p.dissolution === 'FailedConfidence' && p.ministry?.refusals
            ? t('After loss of confidence or rejected nominations') : translated(p.dissolution, law.dissolution) }}</dd>
        </div>
        <div v-if="p.earlyVote">
          <dt>{{ t('Parliamentary vote on early elections') }}</dt><dd>{{ translated(p.earlyVote, law.earlyVote) }}</dd>
        </div>
        <div v-if="p.electionDays">
          <dt>{{ t('Time to early elections') }}</dt><dd>{{ durationLabel(p.electionDays, 'day') }}</dd>
        </div>
        <div v-if="early">
          <dt>{{ t('Vote on early elections') }} · {{ t(early.on) }}</dt>
          <dd>
            {{ t(early.approved ? 'Approved' : 'Rejected') }}
            <br>{{ t('Votes and threshold') }} {{ early.votes.yes }} / {{ early.required }}
            <template v-if="early.quorum">
              <br>{{ t(early.votes.total - early.votes.absent - (early.votes.vacancies ?? 0) < early.quorum ? 'Quorum not met' : 'Attendance') }}
              {{ early.votes.total - early.votes.absent - (early.votes.vacancies ?? 0) }} / {{ early.quorum }}
            </template>
            <br>{{ t('Against') }} {{ early.votes.no }}
            <template v-if="early.votes.abstain"> · {{ t('Abstained') }} {{ early.votes.abstain }}</template>
            <template v-if="early.votes.vacancies"> · {{ t('Vacant seats') }} {{ early.votes.vacancies }}</template>
            <template v-if="early.votes.absent"> · {{ t('Absent') }} {{ early.votes.absent }}</template>
          </dd>
        </div>
        <div v-if="p.dissolution !== 'Fixed' && p.dissolutionInterval">
          <dt>{{ t('Minimum interval') }}</dt><dd>{{ months(p.dissolutionInterval) }}</dd>
        </div>
        <div v-if="limits?.firstMonths">
          <dt>{{ t(limits.retainCalendar ? 'Protection after a regular election' : 'Protection after a legislative election') }}</dt>
          <dd>{{ months(limits.firstMonths) }}<template v-if="limits.formationException"><br>{{ t('Except after failed nominations') }}</template></dd>
        </div>
        <div v-if="limits?.lastMonths">
          <dt>{{ t('Protection before the presidential term ends') }}</dt>
          <dd>{{ months(limits.lastMonths) }}<template v-if="limits.overlap"><br>{{ t('Except when both terms end together') }}</template></dd>
        </div>
        <div v-if="limits?.oncePerYear">
          <dt>{{ t('Dissolutions per calendar year') }}</dt><dd>1</dd>
        </div>
        <div v-if="limits?.retainCalendar">
          <dt>{{ t('Ordinary election date') }}</dt>
          <dd>{{ report.ordinaryPoll ? t(report.ordinaryPoll) : t('Unaffected by early elections') }}</dd>
        </div>
        <MinistryArticles v-if="p.ministry" :report="report" />
        <div v-else-if="report.confidence">
          <dt>{{ t('Taking office') }}</dt>
          <dd>{{ translated(p.investiture, law.investiture) }}</dd>
        </div>
        <template v-if="formation">
          <div v-if="formation.attempts > 1 || hearing">
            <dt>{{ t('Unsuccessful nominations') }}</dt>
            <dd>
              <template v-if="hearing">{{ hearing.rejections }} / </template>{{ formation.attempts }}
              <template v-if="formation.ranked"><br>{{ t('In order of parliamentary strength') }}</template>
            </dd>
          </div>
          <div v-if="formation.minimumDays || formation.minimumMonths">
            <dt>{{ t('Minimum time from first rejection') }}</dt>
            <dd>{{ formation.minimumMonths ? months(formation.minimumMonths) : durationLabel(formation.minimumDays, 'day') }}</dd>
          </div>
          <div v-if="hearing?.firstRejection">
            <dt>{{ t('First rejection') }}</dt><dd>{{ t(hearing.firstRejection) }}</dd>
          </div>
          <div>
            <dt>{{ t('If no cabinet wins support') }}</dt>
            <dd>
              {{ t(formation.mandatory ? 'Early elections required' : 'Early elections possible') }}
              <template v-if="formation.ordinaryWindow"><br>{{ t('Unless regular elections are due within') }} {{ months(formation.ordinaryWindow) }}</template>
              <template v-if="formation.overrideInterval && p.dissolutionInterval"><br>{{ t('Minimum interval waived') }}</template>
              <template v-if="formation.independentCaretaker"><br>{{ t('Independent caretaker cabinet') }}</template>
            </dd>
          </div>
        </template>
        <div v-if="ballot">
          <dt>{{ t('Last investiture') }} · {{ t(ballot.on) }}</dt>
          <dd>
            {{ translated(ballot.rule, law.investiture) }}<template v-if="ballot.secondBallot"> · {{ t('Second ballot') }}</template>
            <br>{{ t('For') }} {{ ballot.votes.yes }} · {{ t('Against') }} {{ ballot.votes.no }}
            <template v-if="ballot.votes.abstain"> · {{ t('Abstained') }} {{ ballot.votes.abstain }}</template>
            <template v-if="ballot.votes.vacancies"> · {{ t('Vacant seats') }} {{ ballot.votes.vacancies }}</template>
            <template v-if="ballot.votes.absent"> · {{ t('Absent') }} {{ ballot.votes.absent }}</template>
          </dd>
        </div>
        <div v-if="report.confidence && !p.ministry && p.negativeConfidence">
          <dt>{{ t('Motion of no confidence') }}</dt><dd>{{ t('Majority of all members') }}</dd>
        </div>
        <div v-if="report.confidence && !p.ministry"><dt>{{ t('Constructive vote of no confidence') }}</dt><dd>{{ yes(p.constructive) }}</dd></div>
        <div><dt>{{ t('Impeachment') }}</dt><dd>{{ yes(p.impeachment) }}</dd></div>
        <div v-if="p.appropriationMonths != null"><dt>{{ t('Temporary budget limit') }}</dt><dd>{{ months(p.appropriationMonths) }}</dd></div>
        <div v-if="p.guardianReview"><dt>{{ t('Religious review of candidates and laws') }}</dt><dd>{{ yes(true) }}</dd></div>
        <div v-if="report.excluded"><dt>{{ t('Excluded lists') }}</dt><dd>{{ report.excluded }}</dd></div>
        <div v-if="report.mandatoryBallot"><dt>{{ t('Constitutional referendum required') }}</dt><dd>{{ yes(true) }}</dd></div>
        <div v-if="report.communityVeto"><dt>{{ t('Community veto') }}</dt><dd>{{ yes(true) }}</dd></div>
        <div v-if="report.chiefs !== 'None'">
          <dt>{{ t('Council of chiefs') }}</dt><dd>{{ t(report.chiefs === 'Referral' ? 'Right of referral' : 'Advisory') }}</dd>
        </div>
        <div><dt>{{ t('Emergency powers') }}</dt><dd>{{ months(p.emergencyTerm) }} · {{ t('Renewals') }} {{ p.renewals }}</dd></div>
      </dl>
    </details>

    <details v-if="l || r || e || issues" class="assembly">
      <summary>{{ t('Disputes and constitutional decisions') }} <span v-if="issues" class="warning">· {{ t('Active') }}</span></summary>
      <dl v-if="l">
        <div><dt>{{ t('Budget authority') }}</dt><dd>{{ t(l.appropriations) }}</dd></div>
        <div v-if="l.dispute"><dt>{{ t('Point of dispute') }}</dt><dd>{{ t(l.dispute) }}</dd></div>
        <div v-if="l.budgetMonths"><dt>{{ t('Budget deadlock') }}</dt><dd>{{ months(l.budgetMonths) }}</dd></div>
        <div v-if="l.stalledMonths"><dt>{{ t('Legislative delay') }}</dt><dd>{{ months(l.stalledMonths) }}</dd></div>
        <div v-if="l.lastRejection"><dt>{{ t('Most recent rejection') }}</dt><dd>{{ t(l.lastRejection) }}</dd></div>
        <div v-if="l.dissolved"><dt>{{ t('Last dissolution') }}</dt><dd>{{ t(l.dissolved) }}</dd></div>
        <div v-if="l.caretakerUntil"><dt>{{ t('Caretaker mandate until') }}</dt><dd>{{ t(l.caretakerUntil) }}</dd></div>
        <template v-if="l.case">
          <div><dt>{{ t('Impeachment') }} · {{ t(l.case.filed) }}</dt><dd>{{ t(l.case.status) }}</dd></div>
          <div v-if="l.case.party"><dt>{{ t('Affiliation') }}</dt><dd>{{ t(l.case.party) }}</dd></div>
          <div><dt>{{ t('Votes and threshold') }}</dt><dd>{{ l.case.votes }} / {{ l.case.required }}</dd></div>
          <div v-if="l.case.decided"><dt>{{ t('Decision date') }}</dt><dd>{{ t(l.case.decided) }}</dd></div>
        </template>
      </dl>
      <p v-if="crown && crown.regency !== 'None'">{{ t('Regency') }} · {{ translated(crown.regency, law.regency) }}</p>
      <p v-if="committee?.vacancy">{{ t('Vacancy') }} · {{ months(committee.vacancy) }}</p>
      <p v-if="s.suspended">{{ t('Constitution and elections suspended') }}</p>
      <template v-if="e">
        <h4>{{ t('State of emergency') }} · {{ translated(e.cause, law.emergency) }}</h4>
        <dl>
          <div><dt>{{ t('Status') }}</dt><dd>{{ translated(e.outcome, law.emergency) }}</dd></div>
          <div><dt>{{ t('Declaration date') }}</dt><dd>{{ t(e.declared) }}</dd></div>
          <div><dt>{{ t(e.ended ? 'Ended' : 'Expires') }}</dt><dd>{{ t(e.ended ?? e.expires) }}</dd></div>
          <div><dt>{{ t('Renewals') }}</dt><dd>{{ e.renewals }} / {{ p.renewals }}</dd></div>
          <div v-if="e.seats"><dt>{{ t('Votes in favour') }}</dt><dd>{{ e.votes }} / {{ e.seats }}</dd></div>
        </dl>
      </template>
      <template v-if="r">
        <h4>{{ t(r.amendment ? 'Constitutional amendment' : 'New constitution') }} · {{ t(r.date) }}</h4>
        <dl>
          <div><dt>{{ t('Decision') }}</dt><dd>{{ t(r.passed ? 'Adopted' : 'Rejected') }}</dd></div>
          <div v-if="r.previous !== r.proposed">
            <dt>{{ t('Territorial organization') }}</dt>
            <dd>{{ translated(r.previous, structure) }} → {{ translated(r.proposed, structure) }}</dd>
          </div>
          <div v-if="r.delegates"><dt>{{ t('Delegates in favour') }}</dt><dd>{{ r.yes }} / {{ r.delegates }}</dd></div>
          <div v-if="r.support != null"><dt>{{ t('Referendum support') }}</dt><dd>{{ percentLabel(r.support / 100) }}</dd></div>
          <div v-if="r.turnout != null"><dt>{{ t('Turnout') }}</dt><dd>{{ percentLabel(r.turnout) }}</dd></div>
          <div v-if="r.objection"><dt>{{ t('Community veto') }}</dt><dd>{{ t(r.objection) }}</dd></div>
        </dl>
      </template>
    </details>

    <details class="assembly">
      <summary>{{ t('Military mandates') }} <span v-if="report.deployments?.length">· {{ report.deployments.length }}</span></summary>
      <dl>
        <div><dt>{{ t('Deployment abroad') }}</dt><dd>{{ t(report.territorialDefence ? 'Territorial defence only' : law.approval[p.deployment] ?? p.deployment) }}</dd></div>
        <template v-if="!report.territorialDefence">
          <div v-if="p.deployment === 'Prior' || p.deployment === 'Review'">
            <dt>{{ t('Required consent') }}</dt><dd>{{ translated(report.warChamber, law.warChamber) }}</dd>
          </div>
          <div v-if="report.ratificationDays"><dt>{{ t('Approval deadline') }}</dt><dd>{{ durationLabel(report.ratificationDays, 'day') }}</dd></div>
          <div><dt>{{ t('Review interval') }}</dt><dd>{{ months(p.reviewMonths) }}</dd></div>
        </template>
      </dl>
      <p v-if="!report.deployments?.length" class="comparison-note">{{ t('No deployment mandates under review.') }}</p>
      <div v-for="{conflict, opponent, consent} in report.deployments" :key="conflict">
        <h4>{{ display(opponent) }} · {{ translated(consent.mission, law.mission) }}</h4>
        <dl>
          <div><dt>{{ t(consent.on) }}</dt><dd>{{ t(consent.status) }} · {{ translated(consent.basis, law.basis) }}</dd></div>
          <div v-if="consent.seats"><dt>{{ t('Votes in favour') }}</dt><dd>{{ consent.votes }} / {{ consent.seats }}</dd></div>
          <div v-if="consent.upperSeats"><dt>{{ t('Upper chamber') }}</dt><dd>{{ consent.upperVotes }} / {{ consent.upperSeats }}</dd></div>
          <div v-if="consent.reviewOn"><dt>{{ t('Next review') }}</dt><dd>{{ t(consent.reviewOn) }}</dd></div>
        </dl>
      </div>
    </details>
  </section>
</template>

<style scoped>
.constitution { --outside-support: #80beed; min-width: 0; overflow-wrap: anywhere; font-variant-numeric: tabular-nums; }
:global(:root[data-theme=light] .constitution) { --outside-support: #3374a0; }
.constitution h3 { margin-bottom: 4px; }
.status { margin: 0 0 .7rem; font-size: .86rem; color: var(--muted); }
.balance { padding: .35rem 0 .5rem; }
.seats { display: flex; position: relative; height: 9px; }
.seats::after { position: absolute; content: ''; left: 50%; top: -3px; bottom: -3px; width: 2px; background: var(--panel); outline: 1px solid var(--text); }
.balance ul { list-style: none; display: flex; flex-wrap: wrap; gap: .35rem 1rem; margin: .65rem 0 0; padding: 0; font-size: .8rem; }
.balance li { display: flex; align-items: baseline; gap: .35rem; }
.balance li i { width: .56rem; height: .56rem; }
.constitution dt, .constitution dd { min-width: 0; overflow-wrap: anywhere; }
.constitution .warning { color: var(--gold); }
</style>
