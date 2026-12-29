<script setup lang="ts">
import { durationLabel } from '../format'
import { computed, nextTick, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { amount, change, chapter, dated, decimal, formName, place, ratio, role, routeName } from './catalog'
import { flagAsset } from '../map-assets'
import { eventName, incidentEffect, incidentName } from './transitions'
import { nationalAction, nationalDetail } from './national'
import { defaultAction, fiscalText, procedure, subject, tally, term, topic } from './actions'
import { explain } from './messages'
import type { Cabinet, Checkpoint, Decision } from './model'
import CabinetWars from './CabinetWars.vue'
import BillReview from './BillReview.vue'
import CoalitionBalance from './CoalitionBalance.vue'
import JointTalks from './JointTalks.vue'
import GovernmentActions from './GovernmentActions.vue'
import { stateView } from './views'
import StateFlag from './StateFlag.vue'

const StateRelations = stateView(() => import('./StateRelations.vue'))
const props = defineProps<{ cabinet: Cabinet; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision]; locate: [id: string]; map: [] }>()
const pledgeRecord = (decision: string) => decision === 'amend' ? t('Target changed')
  : term(decision === 'adopt' ? 'adopted' : 'withdrawn')
const tab = ref('desk')
const dissolved = computed(() => props.cabinet.state.status === 'Dissolved')
const tabs = computed((): Record<string, string> => dissolved.value
  ? { desk: 'Overview', diplomacy: 'Diplomacy', history: 'Record' }
  : { desk: 'Inbox', actions: 'Decisions', politics: 'Political situation', programme: 'Programme',
    diplomacy: 'Diplomacy', intelligence: 'Intelligence', history: 'Record' })
const keepsHome = computed(() => !props.cabinet.frontier || props.cabinet.frontier.districts.some(d =>
  d.region === props.cabinet.state.region && d.sovereign === props.cabinet.state.id))
const page = ref<HTMLElement>()
const refuse = ref('')
const reviewing = ref('')
const reason = ref('unfunded')
const requested = ref('')
const partner = ref('')
const office = computed(() => props.cabinet.office)
const current = computed(() => props.cabinet.today)
const compare = computed(() => current.value.on !== office.value.checkpoint.on)
const currency = computed(() => props.cabinet.currency ?? props.cabinet.state.monetary?.code ?? props.cabinet.state.partition?.currency)
const leader = computed(() => office.value.leader)
const people = computed(() => props.cabinet.people)
const partners = computed(() => office.value.agreement?.partners.filter(p => !p.departed).map(p => p.seat) ?? [])
const languageReview = {
  single: 'One official language. Local offices can help where they have authority.',
  unfunded: 'The administration lacks funds for multilingual services.',
  partial: 'The administration can only partly fund multilingual services.',
  funded: 'The administration has funds for multilingual services.',
}
const budget = computed(() => props.cabinet.finances)
const active = computed(() => leader.value.status === 'office')
const died = computed(() => leader.value.status === 'deceased' ? leader.value.dead ?? leader.value.since : null)
const available = computed(() => props.cabinet.powers.filter(a => !a.obstacle))
const blocked = computed(() => props.cabinet.powers.filter(a => a.obstacle))
const messages = computed(() => [...office.value.agenda].sort((a,b) => a.review.localeCompare(b.review)))
const proposals = computed(() => [...props.cabinet.proposals ?? []].sort((a, b) => a.expires.localeCompare(b.expires)))
const pending = computed(() => messages.value.filter(m => m.stage === 'request' || m.stage === 'assent').length +
  proposals.value.filter(p => p.recipient.country === props.cabinet.state.id &&
    !messages.value.some(m => m.talks?.offer === p.id)).length)
const notes = computed(() => office.value.minutes.slice().reverse())
const intel = computed(() => props.cabinet.intelligence)
const policy = computed(() => office.value.policy)
const held = computed(() => (budget.value.output ?? 0) * policy.value.reserve / 100)
const goals = computed(() => [...props.cabinet.office.goals].sort((a,b) => {
  if (a.status === 'open' && b.status === 'open') return a.deadline.localeCompare(b.deadline)
  if (a.status === 'open') return -1
  if (b.status === 'open') return 1
  return b.deadline.localeCompare(a.deadline)
}))
const numbers: [Exclude<keyof Checkpoint, 'on'>, string][] = [
  ['cash', 'Treasury cash'], ['debt', 'Public debt'], ['residents', 'Residents'],
  ['personnel', 'Troops in service'], ['losses', 'Military casualties'], ['fronts', 'Active fronts'],
  ['approval', 'Government support'], ['food', 'Food coverage'], ['power', 'Energy coverage'],
]
function measure(key: string, value: number, delta = false) {
  const format = delta ? change : decimal
  return ['food', 'power', 'rail', 'debtRatio', 'jobs'].includes(key) ? format(100 * value) + (delta ? ' pp' : ' %') :
    key === 'approval' ? format(value) + (delta ? ' pp' : ' %') : format(value)
}
function navigate(id: string) {
  if (props.busy) return
  requested.value = ''
  partner.value = ''
  refuse.value = ''
  reviewing.value = ''
  tab.value = id
  void nextTick(() => page.value?.scrollTo(0, 0))
}
function decide(id: string, country = '') {
  navigate('actions')
  requested.value = id
  partner.value = country
}
function reviewBill(target: string, option: 'sign' | 'return') {
  if (props.busy || target !== reviewing.value) return
  reviewing.value = ''
  emit('submit', { action: 'assent', target, option, confirm: true })
}
function refusal(action: string) {
  emit('submit', { action: 'answer', target: action, option: reason.value })
  refuse.value = ''
}
const label = (id: string | null) => people.value.parties?.find(p => p.id === id)?.name ?? t('Independent (nonpartisan)')
watch(() => leader.value.mandate, () => navigate('desk'))
watch(dissolved, () => { if (!tabs.value[tab.value]) tab.value = 'desk' })
</script>

<template>
  <div class="state-main">
    <div class="state-office-banner">
      <svg v-if="cabinet.flagId" viewBox="0 0 640 480" width="48" height="36" aria-hidden="true">
        <use :href="flagAsset(cabinet.flagId)" width="100%" height="100%" />
      </svg>
      <StateFlag v-else :flag="cabinet.state.flag" />
      <div>
        <h3 v-text="cabinet.flagId && !cabinet.state.nameHidden ? place(cabinet.state.id) : cabinet.state.name" />
        <button v-if="dissolved" type="button" class="state-text" @click="emit('locate', cabinet.state.region)">
          {{ 'Founding region' }} · {{ place(cabinet.state.region) }}
        </button>
        <button v-else type="button" class="state-text" @click="emit('locate', cabinet.state.id)">
          <template v-if="cabinet.state.parent && keepsHome">{{ place(cabinet.state.region) }} · </template>{{ 'Show on map' }}
        </button>
      </div>
      <div>
        <b>{{ active ? role(cabinet.model) : term(leader.status) }}</b>
        <small>{{ people.party ?? 'Independent (nonpartisan)' }} · {{ cabinet.age }} {{ 'years' }}</small>
      </div>
      <div v-if="dissolved"><small>Dissolved on</small><b>{{ cabinet.state.dissolvedOn ? dated(cabinet.state.dissolvedOn) : '—' }}</b></div>
      <div v-else><small>{{ active ? 'Approval' : 'Government support' }}</small><b>{{ decimal(current.approval) }} %</b></div>
      <div v-if="died"><small>Date of death</small><b>{{ dated(died) }}</b></div>
      <div v-else-if="!dissolved"><small>Political capital</small><b>{{ leader.capital }} / 100</b></div>
    </div>
    <div class="state-office-content">
      <nav class="state-tabs state-desk-tabs" aria-label="Government office">
        <button
          v-for="(title, key) in tabs" :key="key" type="button" :aria-current="tab === key ? 'page' : undefined"
          :data-section="key" :disabled="busy" @click="navigate(key)"
        >{{ title }} <b v-if="key === 'desk' && pending">{{ pending }}</b></button>
      </nav>
      <div ref="page" class="state-scroll">
        <template v-if="tab === 'desk'">
          <div v-if="cabinet.transition" class="state-note">
            <b>{{ eventName(cabinet.transition.route) }}</b> · {{ dated(cabinet.transition.on) }}
            <p>{{ formName(cabinet.transition.from) }} → {{ formName(cabinet.transition.to) }}</p>
            <strong v-if="cabinet.transition.incident && cabinet.transition.incidentOn">
              {{ dated(cabinet.transition.incidentOn) }} · {{ incidentName(cabinet.transition.incident) }}
            </strong>
            <p v-if="cabinet.transition.incident">{{ incidentEffect(cabinet.transition.incident) }}</p>
          </div>
          <div class="state-row">
            <h3>{{ active ? 'On your desk' : died ? 'Next steps' : term(leader.status) }}</h3>
            <button v-if="!dissolved" type="button" class="state-text" @click="navigate('actions')">View my powers</button>
          </div>
          <div v-if="!active" class="state-note">
            <template v-if="died">
              <b>{{ 'Age at death' }} · {{ cabinet.age }} {{ 'years' }}</b>
              <p v-if="available.some(a => a.id === 'career')">Continue in the same country as a new individual in opposition. The founding right remains used.</p>
              <p v-else>The state remains linked to your account.</p>
            </template>
            <template v-else>
              <b>{{ term(leader.cause ?? leader.status) }}</b> · {{ dated(leader.since) }}
              <p v-if="leader.host">Host government · {{ place(leader.host) }}</p>
              <p v-if="leader.leaveUntil">First medical review · {{ dated(leader.leaveUntil) }}</p>
              <p v-if="!dissolved">Access to new confidential reports is suspended.</p>
            </template>
            <div v-if="available.length" class="state-actions">
              <button v-for="a in available" :key="a.id" type="button" :disabled="busy" @click="decide(a.id)">{{ topic(a.id) }}</button>
            </div>
            <small v-for="a in blocked" :key="a.id">
              <b>{{ topic(a.id) }}</b> · {{ explain(a.obstacle) }}
              <span v-if="a.nextRequestOn">{{ 'Next filing date' }} · {{ dated(a.nextRequestOn) }}</span>
            </small>
          </div>
          <div v-if="office.agreement?.confidenceOn" class="state-note">
            <b>{{ 'Confidence review' }} · {{ dated(office.agreement.confidenceOn) }}</b>
            <p>Secure majority support before the vote or the government will lose confidence.</p>
            <button type="button" :disabled="busy" @click="decide('coalition')">Renegotiate</button>
          </div>
          <JointTalks
            v-for="offer in proposals" :key="offer.id" :offer="offer" :cabinet="cabinet" :busy="busy"
            @submit="input => emit('submit', input)" @locate="id => emit('locate', id)"
          />
          <CabinetWars
            v-if="!dissolved" :cabinet="cabinet" :busy="busy" @submit="input => emit('submit', input)"
            @locate="id => emit('locate', id)" @peace="id => decide('peace', id)"
          />
          <p v-if="active && !messages.length && !proposals.length && !cabinet.wars.length" class="state-empty">No pending decisions.</p>
          <article v-for="m in messages" :key="m.action + m.id" class="state-file">
            <div class="state-row">
              <h4>{{ topic(m.action) }}<span v-if="m.target && m.action !== 'budget'"> · {{ subject(cabinet, m.target) }}</span></h4>
              <time :datetime="m.review">{{ dated(m.review) }}</time>
            </div>
            <small>{{ term(m.sponsor) }} · {{ term(m.stage === 'request' ? procedure(cabinet, m)?.authority : m.authority) }} ·
              {{ term(m.stage) }} · {{ m.cost > 0 ? decimal(m.cost) + ' ' + t('million') + ' ' + currency : 'No direct cost' }}</small>
            <small v-if="['tax','budget','plan'].includes(m.action)">{{ fiscalText(m.action, m.target, m) }}</small>
            <small v-if="nationalAction(m.action) && m.option">
              {{ nationalDetail(m) }}
            </small>
            <small v-if="m.action === 'restore' && m.region">{{ place(m.region) }} · {{ 'Occupation' }} · {{ place(m.withdrawal?.controller) }}</small>
            <small v-if="['peace','treaty','war'].includes(m.action) && m.option">
              {{ term(m.option) }} <template v-if="m.region">· {{ place(m.region) }}</template>
              <template v-if="m.talks?.years"> · {{ durationLabel(m.talks.years, 'year') }}</template>
            </small>
            <template v-if="m.stage === 'assent' || m.stage === 'reconsider'">
              <BillReview
                :original="notes.find(n => n.motionId === m.id && n.result === 'assent')"
                :rule="cabinet.powers.find(a => a.id === m.action)?.reconsider"
              />
              <small v-if="cabinet.state.charter.assent === 'qualified'">An override requires two thirds of each chamber.</small>
              <small v-else>A second vote requires an absolute majority in each chamber.</small>
              <template v-if="m.stage === 'assent'">
                <p>The bill takes effect on the date shown unless you return it. Signing brings it into force the next day.</p>
                <div v-if="active && cabinet.powers.some(p => p.id === m.action && p.mayReturn)" class="state-actions">
                  <button v-if="reviewing !== m.id" type="button" :disabled="busy" @click="reviewing = m.id">Review bill</button>
                  <template v-else>
                    <button type="button" class="primary" :disabled="busy" @click="reviewBill(m.id, 'sign')">Sign bill</button>
                    <button type="button" :disabled="busy" @click="reviewBill(m.id, 'return')">Return to parliament</button>
                    <button type="button" :disabled="busy" @click="reviewing = ''">Cancel</button>
                  </template>
                </div>
              </template>
            </template>
            <template v-if="m.stage === 'request' && active">
              <p>{{ defaultAction(cabinet, m) }}</p>
              <small v-if="procedure(cabinet,m)?.obstacle">{{ explain(procedure(cabinet,m)?.obstacle) }}</small>
              <div v-if="refuse !== m.action" class="state-actions">
                <button
                  type="button" class="primary" :disabled="busy || !procedure(cabinet,m) || !!procedure(cabinet,m)?.obstacle"
                  @click="emit('submit', { action: 'answer', target: m.action, option: 'accept' })"
                >
                  {{ procedure(cabinet, m)?.power === 'Decide' ? 'Approve' : 'Submit proposal' }}
                </button>
                <button type="button" :disabled="busy" @click="refuse = m.action">Decline</button>
              </div>
              <div v-else class="state-actions">
                <select v-model="reason" aria-label="Reason for refusal">
                  <option v-for="key in ['unfunded','unlawful','alternative']" :key="key" :value="key">{{ term(key) }}</option>
                </select>
                <button type="button" :disabled="busy" @click="refusal(m.action)">Record refusal</button>
                <button type="button" @click="refuse = ''">Cancel</button>
              </div>
            </template>
            <p v-else-if="m.stage === 'enacted'">Passed into law. The scheduled effective date survives a change in office.</p>
          </article>
          <div v-if="dissolved" class="state-file" data-testid="dissolved-state">
            <h4>State records</h4>
            <p>The state remains linked to your account.</p>
            <p>Diplomacy retains the last review, the charter and the handover record.</p>
            <button type="button" @click="navigate('diplomacy')">Diplomacy</button>
          </div>
          <template v-else>
            <div class="state-row">
              <h3>{{ compare ? 'Since your last review' : 'Current situation' }}</h3>
              <button v-if="compare" type="button" :disabled="busy" @click="emit('submit', { action: 'acknowledge' })">Mark as reviewed</button>
            </div>
            <small>Cash and debt in millions of {{ currency }}</small>
            <dl v-if="!compare" class="state-facts state-today">
              <div v-for="[key, title] in numbers" :key="key"><dt>{{ title }}</dt><dd>{{ measure(key, current[key]) }}</dd></div>
            </dl>
            <table v-else>
              <thead><tr><th>Indicator</th><th>{{ dated(office.checkpoint.on) }}</th><th>{{ dated(current.on) }}</th><th>Change</th></tr></thead>
              <tbody><tr v-for="[key, title] in numbers" :key="key">
                <th scope="row">{{ title }}</th><td>{{ measure(key, office.checkpoint[key]) }}</td>
                <td>{{ measure(key, current[key]) }}</td><td>{{ measure(key, current[key] - office.checkpoint[key], true) }}</td>
              </tr></tbody>
            </table>
          </template>
          <h4>Recent decisions</h4>
          <p v-if="!notes.length">No decisions recorded.</p>
          <div v-for="(m, i) in notes.slice(0, 4)" :key="i" class="state-row">
            <small>{{ dated(m.on) }}</small><span>{{ topic(m.action) }}</span><b>{{ term(m.result) }}</b>
          </div>
          <button type="button" class="state-text" @click="navigate('history')">Full record</button>
        </template>
        <GovernmentActions
          v-else-if="tab === 'actions'" :cabinet="cabinet" :requested="requested || undefined" :partner="partner || undefined" :busy="busy"
          @submit="v => emit('submit', v)"
        />
        <template v-else-if="tab === 'politics'">
          <h3>Political situation</h3>
          <div class="state-meters">
            <template v-if="died">
              <span>Date of birth<b>{{ dated(leader.born) }}</b></span>
              <span>Date of death<b>{{ dated(died) }}</b></span>
              <span>Age at death<b>{{ cabinet.age }} {{ 'years' }}</b></span>
            </template>
            <template v-else>
              <span>Health<b>{{ decimal(leader.health) }} / 100</b></span>
              <span>Popularity<b>{{ decimal(leader.popularity) }} %</b></span>
              <span>Reputation abroad<b>{{ decimal(leader.standing) }} / 100</b></span>
            </template>
            <span>Next election<b>{{ dated(people.nextElection) }}</b></span>
          </div>
          <p v-if="people.languageServices">
            {{ dated(people.languageServices.on) }} · {{ languageReview[people.languageServices.status] }}
          </p>
          <p v-if="people.regency && people.regency !== 'None'">Regency · {{ term(people.regency) }}</p>
          <p v-if="people.acceded">Crown held since · {{ dated(people.acceded) }}</p>
          <p v-if="people.heirAge != null">Heir · {{ people.heirAge }} {{ 'years' }}
            <template v-if="people.heirSupport != null"> · {{ 'Support' }} {{ decimal(people.heirSupport) }} %</template>
          </p>
          <article v-if="office.agreement" class="state-file">
            <div class="state-row">
              <h4>{{ 'Coalition agreement' }} · {{ dated(office.agreement.signedOn) }}</h4>
              <button v-if="cabinet.powers.some(p => p.id === 'coalition')" type="button" class="state-text" @click="decide('coalition')">Renegotiate</button>
            </div>
            <CoalitionBalance :cabinet="cabinet" :members="partners" />
            <p v-if="office.agreement.confidenceOn" class="state-negative">{{ 'Confidence review' }} · {{ dated(office.agreement.confidenceOn) }}</p>
            <table>
              <thead><tr><th>Party</th><th>Role</th><th>Binding commitment</th></tr></thead>
              <tbody>
                <tr v-for="p in office.agreement.partners" :key="p.seat.party">
                  <th scope="row">{{ label(p.seat.party) }}<small v-if="p.departed" class="state-negative">{{ dated(p.departed) }} · {{ term(p.cause) }}</small></th>
                  <td>{{ p.seat.outside ? 'Outside support' : term(p.seat.portfolio ?? 'cabinet') }}</td>
                  <td>{{ term(p.seat.pledge) }}
                    <small v-if="p.seat.pledge && p.target != null">{{ measure(p.seat.pledge, p.target) }}</small>
                    <small v-if="p.deadline">{{ dated(p.deadline) }}</small>
                  </td>
                </tr>
              </tbody>
            </table>
          </article>
          <p v-if="office.coalition">Coalition partner · {{ label(office.coalition) }} · {{ dated(office.platformSigned) }}</p>
          <p v-if="office.appointedHeir">Preferred successor · {{ term(office.appointedHeir) }}</p>
          <p v-if="office.auditDue">Audit in progress · {{ dated(office.auditDue) }}</p>
          <template v-if="people.parties?.length">
            <h4>Parties and seats</h4>
            <table class="state-groups" :class="{ 'state-two-houses': people.upper }">
              <thead><tr><th>Party</th><th>Support</th><th>Polls</th><th>Seats</th><th v-if="people.upper">Upper chamber</th></tr></thead>
              <tbody><tr v-for="p in people.parties" :key="p.id">
                <th scope="row">{{ p.name }}<small v-if="people.coalition?.includes(p.id)">Cabinet</small></th>
                <td>{{ decimal(p.support) }} %</td><td>{{ decimal(p.poll) }} %</td><td>{{ p.seats }}</td><td v-if="people.upper">{{ p.upper }}</td>
              </tr></tbody>
            </table>
            <small v-if="people.seats">Votes required · {{ Math.floor(people.seats / 2) + 1 }} / {{ people.seats }}</small>
          </template>
          <template v-if="office.interests.length">
            <h4>Interests and demands</h4>
            <table class="state-groups state-interests">
              <thead><tr><th>Group</th><th>Influence</th><th>Trust</th><th>Priority</th></tr></thead>
              <tbody><tr v-for="g in office.interests" :key="g.id">
                <th scope="row">{{ term(g.id) }}</th><td>{{ decimal(g.influence) }}</td><td>{{ decimal(g.trust) }}</td><td>{{ term(g.demand) }}</td>
              </tr></tbody>
            </table>
          </template>
          <template v-if="people.ministries?.length">
            <h4>Cabinet</h4>
            <table :class="{ 'state-groups state-ministries': active }">
              <thead><tr><th>Ministry</th><th>Party</th><th v-if="active">Competence</th><th v-if="active">Integrity</th></tr></thead>
              <tbody><tr v-for="m in people.ministries" :key="m.office">
                <th scope="row">{{ term(m.office) }}</th><td>{{ m.name }}</td>
                <td v-if="active">{{ decimal(m.skill ?? 0) }}</td><td v-if="active">{{ decimal(m.integrity ?? 0) }}</td>
              </tr></tbody>
            </table>
          </template>
        </template>
        <template v-else-if="tab === 'programme'">
          <div class="state-row">
            <h3>Government programme</h3>
            <button v-if="cabinet.powers.some(p => p.id === 'plan')" type="button" class="state-text" @click="decide('plan')">New commitment</button>
            <button v-if="cabinet.powers.some(p => p.id === 'pledge')" type="button" class="state-text" @click="decide('pledge')">Review a commitment</button>
          </div>
          <p>Core services are reviewed after 90 days and then annually. Additional commitments have their own deadlines.</p>
          <div v-if="cabinet.state.gateway" class="state-row">
            <span>{{ 'Freight gateway' }} · {{ cabinet.state.gateway.port || '—' }}</span>
            <b>{{ 'Route availability' }} · {{ ratio(cabinet.state.gateway.transitAvailability) }}</b>
          </div>
          <table>
            <thead><tr><th>Commitment</th><th>Target</th><th>Actual</th><th>Review</th></tr></thead>
            <tbody><tr v-for="g in goals" :key="g.metric + g.started">
              <th scope="row">{{ term(g.metric) }}
                <button v-if="g.allocation?.region" type="button" class="state-text" @click="emit('locate', g.allocation.region)">{{ place(g.allocation.region) }}</button>
                <small v-if="g.allocation">
                  {{ chapter(g.allocation.source) }} → {{ g.metric === 'debtRatio' ? 'Spending cut' : chapter(g.funding) }}
                  · {{ decimal(g.allocation.amount) }} {{ 'million' }} {{ currency }}
                </small>
                <small v-else>{{ term(g.office) }} · {{ chapter(g.funding) }}</small>
              </th>
              <td>{{ g.metric === 'debtRatio' ? '≤ ' : '≥ ' }}{{ measure(g.metric, g.target) }}
                <small v-if="g.originalTarget != null && g.originalTarget !== g.target">{{ 'Original target' }} · {{ measure(g.metric, g.originalTarget) }}</small>
                <small v-if="g.decision">{{ pledgeRecord(g.decision) }} · {{ dated(g.decidedOn) }}</small>
              </td><td>{{ g.unavailable ? '—' : measure(g.metric, g.current) }}
                <small v-if="g.allocation">{{ 'Baseline' }} · {{ measure(g.metric, g.opening) }}</small>
                <small v-if="g.unavailable" class="state-negative">No current observation</small>
                <small v-if="g.metric === 'food'">{{ decimal(g.delivered) }} {{ 'units' }} · {{ decimal(g.paid) }} {{ 'million USD' }}</small>
                <small v-if="g.metric === 'food'">{{ 'Routes used last month' }} · {{ g.routes }}</small>
                <small v-if="g.metric !== 'approval' && g.interruptions" class="state-negative">{{ 'Months below 90% coverage' }} · {{ g.interruptions }}</small>
              </td>
              <td>{{ dated(g.deadline) }}<small>{{ term(g.status) }}</small></td>
            </tr></tbody>
          </table>
          <div class="state-row">
            <h4>Budget limits</h4>
            <button v-if="active" type="button" class="state-text" @click="decide('delegation')">Edit instructions</button>
          </div>
          <small>{{ 'Amounts in millions' }} · {{ currency }}</small>
          <dl class="state-facts">
            <div><dt>Spending priority</dt><dd>{{ chapter(policy.priority) }}</dd></div>
            <div><dt>Minimum cash reserve</dt><dd>{{ decimal(held) }} · {{ policy.reserve }} %</dd></div>
            <div><dt>Free cash</dt><dd>{{ decimal(Math.max(0, current.cash - budget.held - held)) }}</dd></div>
            <div><dt>Monthly borrowing cap</dt><dd>{{ decimal(budget.output * policy.borrowing / 100) }} · {{ policy.borrowing }} %</dd></div>
            <div><dt>Market limit</dt><dd>{{ budget.limit == null ? '—' : decimal(budget.limit) }}</dd></div>
            <div><dt>New borrowing</dt><dd>{{ decimal(budget.issued) }}</dd></div>
            <div><dt>Payment arrears</dt><dd>{{ decimal(budget.arrears) }}</dd></div>
            <div><dt>Income tax</dt><dd>{{ ratio(budget.incomeTaxRate) }}</dd></div>
            <div v-if="office.emergency"><dt>{{ term(office.emergency) }} · {{ dated(office.emergencyUntil) }}</dt><dd>{{ decimal(office.monthlyEmergency) }}</dd></div>
          </dl>
          <h4>Approved annual spending</h4>
          <dl class="state-facts">
            <div v-for="line in budget.chapters" :key="line.id">
              <dt>{{ chapter(line.id) }}</dt><dd>{{ decimal(line.total) }}</dd>
            </div>
          </dl>
        </template>
        <StateRelations
          v-else-if="tab === 'diplomacy'" :state="cabinet.state" :office="people" :frontier="cabinet.frontier" :sheets="cabinet.sheets"
          :settlements="cabinet.settlements" :authorised="active" :currency="currency"
          @locate="id => emit('locate', id)" @map="emit('map')" @treaty="id => decide('treaty', id)"
        />
        <template v-else-if="tab === 'intelligence'">
          <h3>Confidential briefing</h3>
          <p v-if="!active">Access to new confidential reports is suspended.</p>
          <template v-else>
            <div class="state-meters">
              <span>Staff<b>{{ amount(office.intelligenceStaff) }}</b></span>
              <span>Monthly allocation<b>{{ decimal(office.intelligenceSpending) }} {{ 'million' }} {{ currency }}</b></span>
              <span>Capability<b>{{ intel?.quality ?? '—' }}</b></span>
              <span>Last reviewed<b>{{ dated(intel?.reviewedOn) }}</b></span>
            </div>
            <button v-if="cabinet.powers.some(p => p.id === 'intelligence')" class="state-text" type="button" @click="decide('intelligence')">Review intelligence funding</button>
            <p v-if="!office.intelligenceStaff">New reports need an approved mandate and paid posts.</p>
            <p v-else-if="!intel">Waiting for the first assessment.</p>
            <template v-else>
              <h4>Security reports</h4>
              <p v-if="!intel.reports.length">No current reports.</p>
              <article v-for="(r, i) in intel.reports" :key="i" class="state-file">
                <div class="state-row"><b>{{ place(r.subject) }} · {{ r.kind }}</b><time>{{ dated(r.on) }}</time></div>
                <small>{{ place(r.concerned) }} · {{ r.confidence }} % · {{ r.verified ? 'Verified' : 'Unconfirmed' }} · {{ durationLabel(r.age, 'day') }}</small>
              </article>
              <h4>Estimates</h4>
              <table v-if="intel.assessments.length">
                <thead><tr><th>Country</th><th>Confidence</th><th>Personnel</th><th>Readiness</th><th>Stability</th></tr></thead>
                <tbody><tr v-for="a in intel.assessments" :key="a.subject">
                  <th scope="row">{{ place(a.subject) }}<small>{{ dated(a.on) }}</small></th>
                  <td>{{ a.confidence }} %<small>{{ a.conflicting ? 'Conflicting reports' : 'Estimate' }}</small></td>
                  <td>{{ a.personnel == null ? '—' : amount(a.personnel) }}</td><td>{{ a.readiness ?? '—' }}</td><td>{{ a.stability ?? '—' }}</td>
                </tr></tbody>
              </table>
              <p v-else>No current estimates.</p>
            </template>
          </template>
        </template>
        <template v-else>
          <h3>Terms of office</h3>
          <article v-for="(a, i) in office.terms.slice().reverse()" :key="i" class="state-file">
            <div class="state-row">
              <b>{{ cabinet.templates.find(g => g.id === a.form)?.role && role(cabinet.templates.find(g => g.id === a.form)!) }} · {{ label(a.party) }}</b>
              <small>{{ dated(a.opening.on) }} – {{ a.closing ? dated(a.closing.on) : 'to date' }}</small>
            </div>
            <small>{{ 'Political career' }} {{ a.generation }} · {{ i === office.terms.length - 1 ? routeName(a.entry) : term(a.entry) }}
              <template v-if="a.departure"> · {{ term(a.departure) }}</template>
            </small>
            <p>{{ 'Fulfilled' }} {{ a.kept }} · {{ 'Missed' }} {{ a.broken }} · {{ 'Crises' }} {{ a.crises }}</p>
            <p v-if="a.closing">{{ 'Approval' }} {{ decimal(a.opening.approval) }} → {{ decimal(a.closing.approval) }} %
              · {{ 'Public debt' }} {{ change(a.closing.debt - a.opening.debt) }} {{ 'million' }} {{ currency }}</p>
          </article>
          <h4>Recent decisions</h4>
          <p v-if="!notes.length">No decisions recorded.</p>
          <table v-else class="state-minutes">
            <thead><tr><th>Date</th><th>Decision</th><th>Authority</th><th>Outcome</th></tr></thead>
            <tbody>
              <tr v-for="(n, i) in notes" :key="i">
                <td>{{ dated(n.on) }}</td>
                <th scope="row">
                  {{ topic(n.action) }}
                  <small v-if="n.target && (n.action !== 'budget' || !n.bill)">{{ subject(cabinet, n.target) }}</small>
                  <small v-if="n.bill">{{ fiscalText(n.action, n.target, n.bill) }}</small>
                  <small v-if="n.action === 'war' && n.option">{{ term(n.option) }}<template v-if="n.region"> · {{ place(n.region) }}</template></small>
                  <small v-else-if="n.option">{{ nationalDetail(n) }}</small>
                </th>
                <td>{{ term(n.authority) }}<small>{{ term(n.sponsor) }}</small></td>
                <td>{{ term(n.result) }}
                  <small v-if="n.result !== 'filed' && n.reason !== n.authority && n.reason !== n.option">{{ n.result === 'crisis' ? incidentName(n.reason) : term(n.reason) }}</small>
                  <template v-if="n.chambers">
                    <small>{{ 'Lower chamber' }} · {{ tally(n.chambers.lowerVotes, n.chambers.lowerRequired) }}</small>
                    <small>{{ 'Upper chamber' }} · {{ tally(n.chambers.upperVotes, n.chambers.upperRequired) }}</small>
                  </template>
                  <small v-else-if="n.votes != null && n.required != null">{{ n.action === 'programme' ? n.votes + ' / ' + n.required : tally(n.votes, n.required) }}</small>
                  <span v-if="n.cost">{{ decimal(n.cost) }} {{ 'million' }} {{ currency }}</span>
                </td>
              </tr>
            </tbody>
          </table>
        </template>
      </div>
    </div>
  </div>
</template>

<style scoped>
.state-minutes thead th:nth-child(2) { text-align:left }
.state-groups td { white-space:nowrap }
.state-interests td:last-child, .state-ministries td:first-of-type { white-space:normal }
@media (max-width:620px) {
  .state-groups, .state-groups thead, .state-groups tbody { display:block }
  .state-groups thead th:first-child { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden }
  .state-groups tr {
    display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); align-items:end;
    gap:2px 6px; padding-block:6px; border-bottom:1px solid var(--line)
  }
  .state-two-houses tr { grid-template-columns:repeat(4,minmax(0,1fr)) }
  .state-interests tr { grid-template-columns:1fr 1fr 2fr }
  .state-ministries tr { grid-template-columns:minmax(0,1fr) 5.6em 6.4em }
  .state-groups :is(th,td) { text-align:left; padding:0; border:0 }
  .state-groups thead th { font-size:.94em }
  .state-groups th[scope=row] { grid-column:1/-1; font-weight:600; color:inherit }
  .state-groups th small { display:inline; margin-inline-start:.55em; font-weight:400 }
}
@media (max-width:620px) {
  .state-minutes, .state-minutes tbody { display:block }
  .state-minutes thead { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden }
  .state-minutes tbody tr {
    display:grid; grid-template-columns:minmax(0,1fr) max-content; gap:4px 8px;
    padding-block:10px; border-top:1px solid var(--line)
  }
  .state-minutes tbody :is(td,th) { padding:0; border:0; text-align:left; overflow-wrap:break-word }
  .state-minutes tbody th { grid-area:1/1; font-weight:600 }
  .state-minutes tbody td:first-child { grid-area:1/2; color:var(--muted); font-size:.92em }
  .state-minutes tbody td:nth-child(3) {
    grid-column:1/-1; display:flex; flex-wrap:wrap; gap:0 10px; align-items:baseline; color:var(--muted)
  }
  .state-minutes tbody td:last-child { grid-column:1/-1 }
}
</style>
