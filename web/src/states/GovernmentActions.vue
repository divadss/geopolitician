<script setup lang="ts">
import CountryField from '../CountryField.vue'
import { durationLabel } from '../format'
import { computed, nextTick, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { chapter, dated, decimal, formName, place, powerName, ratio, tx } from './catalog'
import { danger, term, topic } from './actions'
import { chapters, type Cabinet, type CoalitionSeat, type Decision, type ProgrammeProposal } from './model'
import { explain } from './messages'
import ProgrammeEditor from './ProgrammeEditor.vue'
import CoalitionEditor from './CoalitionEditor.vue'
import RegionInset from './RegionInset.vue'
import PolicyEditor from './PolicyEditor.vue'
import VoteThreshold from './VoteThreshold.vue'
import NationalOrder from './NationalOrder.vue'

const props = defineProps<{ cabinet: Cabinet; requested?: string; partner?: string; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const choicesPanel = ref<HTMLDivElement>()
const detail = ref<HTMLFormElement>()
const action = ref('')
const target = ref('')
const option = ref('')
const value = ref(0)
const lobby = ref(false)
const confirm = ref(false)
const policy = ref({ ...props.cabinet.office.policy })
const c = computed(() => props.cabinet)
const law = computed(() => c.value.powers.find(a => a.id === action.value))
const available = computed(() => c.value.powers.filter(a => !a.obstacle))
const partners = computed(() => c.value.state.diplomacy.positions.map(p => ({ ...p, label: place(p.country) }))
  .sort((a,b) => a.label.localeCompare(b.label)))
const selected = computed(() => partners.value.find(p => p.country === target.value))
const years = ref(0)
const share = ref(100)
const joint = computed(() => c.value.counterparts?.includes(target.value))
const timed = computed(() => action.value === 'treaty' && ['transit', 'embassy', 'banking'].includes(option.value))
const region = ref('')
const border = computed(() => c.value.frontier?.borders.find(b => b.country === target.value))
const warTargets = computed(() => border.value?.territorialTargets ?? [])
const pendingWar = computed(() => action.value === 'war' && c.value.office.agenda.find(m => m.action === 'war' && m.stage !== 'request'))
const opponentBlocked = (id: string) => c.value.state.federalMembers?.includes(id) ||
  c.value.frontier?.borders.some(b => b.country === id && b.atWar)
const uncovered = computed(() => (c.value.frontier?.districts ?? []).filter(d => d.open && d.sovereign === c.value.state.id &&
  !c.value.state.diplomacy.treaties.some(a => a.kind === 'guarantee' && a.partner === target.value &&
    !a.ended && (a.subject ?? c.value.state.region) === d.region)))
const war = computed(() => c.value.wars.find(w => w.id === target.value))
const areas = computed(() => war.value?.districts ?? [])
const district = computed(() => areas.value.find(r => r.regionId === region.value))
const peaceChoices = computed(() => {
  const x = war.value
  if (!x) return []
  return [...(x.truce !== false ? ['truce', 'fortnight', 'week'] : []), ...(x.conference ? ['conference'] : []),
    ...(areas.value.length ? ['return'] : []), ...(areas.value.some(d => !d.disrupted) ? ['civil','cede'] : [])]
})
const territorial = computed(() => action.value === 'peace' && ['return', 'civil', 'cede'].includes(option.value))
const selectable = computed(() => {
  if (action.value === 'restore') return law.value?.returnRegions ?? []
  if (territorial.value) return areas.value.filter(d => option.value === 'return' || !d.disrupted).map(d => d.regionId)
  if (action.value === 'war' && option.value === 'territory') return warTargets.value
  if (option.value === 'guarantee') return uncovered.value.map(d => d.region)
  return []
})
const sheet = computed(() => c.value.sheets?.[region.value] ?? '')
const choices = computed(() => {
  const x = selected.value
  if (!x) return []
  const active = (kind: string) => c.value.state.diplomacy.treaties.some(a => a.partner === x.country && a.kind === kind &&
    !a.ended && (!a.expires || a.expires > c.value.state.date || !!a.credit?.outstanding))
  const ownCrown = !!c.value.model.crown
  if (x.basis === 'war' || border.value?.atWar) return ['sanctions','embargo', ...(active('sanctions') || active('embargo') ? ['lift'] : [])].filter(k => !active(k))
  return [
    (joint.value || x.transit) && (border.value?.passage ?? !c.value.frontier) && !active('embargo') && 'transit',
    (joint.value || x.embassy) && 'embassy', (joint.value || x.settlement) && !active('sanctions') && 'banking',
    (joint.value || x.credit) && !active('sanctions') && active('banking') && 'loan',
    (joint.value || x.recognition) && border.value?.legal && uncovered.value.length && c.value.state.charter.alignment !== 'neutral' && 'guarantee',
    (joint.value || x.recognition) && border.value?.legal && 'federation', (joint.value || x.recognition) && ownCrown && 'union',
    x.country === c.value.state.parent && c.value.state.claimant && 'settlement',
    x.country === c.value.state.parent && x.recognition && !active('sanctions') && !active('embargo') && 'citizenship',
    'sanctions', 'embargo', (active('sanctions') || active('embargo')) && 'lift',
  ].filter((kind): kind is string => !!kind && (kind === 'guarantee' || !active(String(kind))))
})
const commitments = computed(() => c.value.office.goals.filter(g => g.status === 'open' &&
  (!g.decision || g.mandate !== c.value.office.leader.mandate)))
const goal = computed(() => commitments.value.find(g => g.metric === target.value))
const prior = computed(() => goal.value ? goal.value.target * (target.value === 'approval' ? 1 : 100) : 0)
const plan = ref<ProgrammeProposal | null>(null)
const pledgeMin = computed(() => target.value === 'approval' ? 35 : target.value === 'debtRatio' ? 0 :
  goal.value?.allocation ? Math.floor(goal.value.opening * 100) + 1 : 85)
const pledgeMax = computed(() => target.value === 'approval' ? 95 :
  target.value === 'debtRatio' ? Math.min(500, Math.ceil((goal.value?.opening ?? 0) * 100) - 1) :
  target.value === 'rail' ? Math.min(100, Math.floor((goal.value?.opening ?? 0) * 100 + 9 + 1e-8)) : 100)
const inheritGoal = computed(() => !!goal.value && goal.value.mandate !== c.value.office.leader.mandate)
const openParties = computed(() => c.value.people.parties?.filter(p => p.eligible) ?? [])
const nominations = computed(() => c.value.people.parties?.filter(a =>
  !c.value.office.agreement?.partners.some(p => !p.departed && p.seat.outside && p.seat.party === a.id)))
const coalition = ref<CoalitionSeat[]>([])
const majority = computed(() => {
  const members = new Set(coalition.value.map(x => x.party))
  const own = c.value.office.party
  const support = c.value.people.parties?.filter(p => p.seats > 0 && (p.id === own || members.has(p.id))) ?? []
  return members.size > 0 && support.length === members.size + 1 &&
    coalition.value.filter(p => !p.outside).length <= (c.value.people.ministries?.length ?? 0) &&
    support.reduce((sum,p) => sum + p.seats, 0) * 2 > c.value.people.seats
})
const eligible = computed(() => c.value.templates.filter(g => g.id !== c.value.model.id &&
  (g.id !== 'rotating' || c.value.state.charter.structure === 'federal')))
const chaptersToCut = computed(() => c.value.finances.chapters?.filter(l => chapters.includes(l.id) && l.total > 0) ?? [])
const cost = computed(() => {
  const base = (c.value.finances.total ?? 0) / 12
  if (action.value === 'budget') return (chaptersToCut.value.find(x => x.id === option.value)?.total ?? 0) * value.value / 100
  if (action.value === 'intelligence') return base * value.value / 10000
  if (action.value === 'emergency') return base * value.value / 100
  if (action.value === 'audit') return base / 10000
  return 0
})
const noInput = computed(() => ['tax', 'audit', 'admission', 'resign', 'campaign', 'career', 'inherit', 'restore',
  'delegation', 'intelligence'].includes(action.value))
const disable = computed(() => props.busy || !law.value || !!law.value.obstacle ||
  (mustConfirm.value && !confirm.value) ||
  (action.value === 'war' && (!selected.value || !option.value || selected.value.basis === 'war' || opponentBlocked(target.value))) ||
  (action.value === 'peace' && !peaceChoices.value.includes(option.value)) ||
  (action.value === 'minister' && !nominations.value?.some(p => p.id === option.value)) ||
  ((territorial.value || option.value === 'territory') && !selectable.value.includes(region.value)) ||
  (action.value === 'treaty' && (!choices.value.includes(option.value) || option.value === 'guarantee' && !region.value)) ||
  (action.value === 'pledge' && (!goal.value || option.value === 'amend' && Math.abs(value.value - prior.value) < .01)) ||
  (action.value === 'plan' ? !plan.value : action.value === 'coalition' ? !majority.value : !noInput.value && !target.value && !option.value) ||
  (action.value === 'budget' && (!target.value || !option.value || target.value === option.value)) ||
  (['peace', 'minister', 'treaty'].includes(action.value) && (!option.value || !target.value)))
const mustConfirm = computed(() => danger(action.value) || territorial.value ||
  action.value === 'pledge' && option.value !== 'adopt' ||
  action.value === 'treaty' && ['guarantee', 'federation', 'union', 'loan', 'settlement', 'citizenship'].includes(option.value))
const bypass = computed(() => action.value === 'reform' && option.value === 'override')
const approval = computed(() => bypass.value ? null : law.value?.approval)
const descriptions: Record<string, string> = {
  tax: 'The new rate applies after enactment and review.',
  budget: 'Reallocate an existing appropriation. The total spending envelope stays the same.',
  prioritize: 'Give this chapter priority in the next budget negotiations.',
  emergency: 'Request two instalments for urgent support. Available cash and market access limit payment.',
  intelligence: 'Authorise posts within the administration budget. Unpaid services lose access to new reports.',
  audit: 'Review public contracts. An investigation can clear the cabinet or reveal a conflict of interest.',
  join: 'Join an opposition party. A nomination still requires support from its members.',
  party: 'Register a new party and commit 15 points of political capital.',
  coalition: 'A new cabinet needs both an agreement and a majority of seats.',
  reform: 'Review may include a second chamber, a court, regional consent or a binding referendum.',
  war: 'This can open an armed conflict. Deployment still requires legal authority and forces.',
  peace: 'A proposal alone does not end the fighting.',
  treaty: 'The partner reviews the proposal. Obligations and active agreements survive a change of government.',
  admission: 'Admission needs nine Security Council votes without a permanent veto, then two thirds of votes cast in the General Assembly.',
  resign: 'Resignation ends this mandate. Unsigned motions are withdrawn.',
  restore: 'Seek a host and recognition for a negotiated return. An occupation may require withdrawal first.',
  career: 'Continue in the same country as a new individual in opposition. The founding right remains used.',
  inherit: 'Take office only after a lawful succession. The state and its obligations continue.',
  pledge: 'The deadline and all deliveries stay on record. Weakening or withdrawing a target counts as a broken promise. You can revise each commitment once per term and review period.',
  campaign: 'Contest the next election. Forming a government still depends on the result.',
  succession: 'Record a preferred successor subject to the succession law.',
}
function choose(id: string) {
  action.value = id
  void nextTick(() => {
    detail.value?.scrollTo(0, 0)
    const panel = choicesPanel.value
    const active = panel?.querySelector('[aria-pressed=true]')
    if (!active || !panel) return
    const item = active.getBoundingClientRect()
    const area = panel.getBoundingClientRect()
    if (item.top < area.top || item.bottom > area.bottom)
      panel.scrollTop += item.top - area.top - (area.height - item.height) / 2
  })
  target.value = ''
  value.value = 0
  option.value = ''
  confirm.value = false
  lobby.value = false
  policy.value = { ...c.value.office.policy }
  const state = c.value
  switch (id) {
    case 'pledge':
      target.value = commitments.value[0]?.metric ?? ''
      changeSubject()
      break
    case 'tax': value.value = Math.max(0, Math.min(65, Math.round(100 * state.finances.incomeTaxRate))); break
    case 'budget':
      option.value = chaptersToCut.value[0]?.id ?? ''
      target.value = chapters.find(k => k !== option.value) ?? ''
      value.value = 5
      break
    case 'prioritize': target.value = state.office.policy.priority; break
    case 'emergency': option.value = 'food'; value.value = 1; break
    case 'intelligence': value.value = 10; break
    case 'minister':
      target.value = state.people.ministries?.[0]?.office ?? ''
      option.value = nominations.value?.[0]?.id ?? ''
      break
    case 'join': target.value = openParties.value[0]?.id ?? ''; break
    case 'party': option.value = 'social'; break
    case 'coalition':
      coalition.value = state.office.agreement?.partners.filter(p => !p.departed).map(p => ({
        ...p.seat, pledge: state.office.goals.some(g => g.status === 'open' && g.metric === p.seat.pledge) ? p.seat.pledge : undefined,
      })) ?? []
      break
    case 'reform': option.value = 'law'; target.value = eligible.value[0]?.id ?? ''; break
    case 'succession': option.value = 'deputy'; break
    case 'war': option.value = 'limited'; break
    case 'peace': target.value = props.partner ?? state.wars[0]?.id ?? ''; option.value = peaceChoices.value[0] ?? ''; break
    case 'treaty': target.value = props.partner || state.state.parent || partners.value[0]?.country || ''; option.value = choices.value[0] ?? ''; break
  }
}
watch(() => [props.cabinet.office.leader.mandate, props.requested, props.partner].join('/'), () => {
  const initial = props.requested && c.value.powers.some(p => p.id === props.requested) ? props.requested :
    available.value[0]?.id ?? c.value.powers[0]?.id
  choose(initial ?? '')
}, { immediate: true })
watch(selectable, items => {
  if (!items.includes(region.value)) region.value = items[0] ?? ''
}, { immediate: true })
watch([option, target], () => { years.value = 0; share.value = 100 })
watch([target, option, value, region, years, share], () => { confirm.value = false })
watch(plan, (now, before) => {
  if (JSON.stringify(now) !== JSON.stringify(before)) confirm.value = false
})
function pledgeValue() {
  value.value = option.value === 'amend' ? Math.min(pledgeMax.value, Math.round(prior.value)) : 0
}
function changeSubject() {
  if (action.value === 'pledge') {
    option.value = inheritGoal.value ? 'adopt' : 'amend'
    pledgeValue()
  }
  if (action.value === 'treaty') option.value = choices.value[0] ?? ''
  if (action.value === 'peace') option.value = peaceChoices.value[0] ?? ''
  if (action.value === 'war') option.value = 'limited'
}
function submit() {
  if (law.value?.choices || disable.value) return
  if (action.value === 'plan' && plan.value) {
    emit('submit', { action: 'plan', ...plan.value, lobby: !!approval.value && lobby.value, confirm: confirm.value })
    return
  }
  const amend = action.value === 'reform' && !['law', 'override'].includes(option.value)
  emit('submit', { action: action.value, target: amend ? c.value.model.id : target.value || undefined,
    coalition: action.value === 'coalition' ? { members: coalition.value.map(s => ({ ...s })) } : undefined,
    talks: timed.value ? { years: years.value } : option.value === 'loan' ? { share: share.value } : undefined,
    region: selectable.value.length ? region.value : undefined,
    option: option.value || undefined, value: value.value, lobby: !!approval.value && lobby.value,
    confirm: confirm.value, policy: action.value === 'delegation' ? policy.value : undefined })
}
</script>

<template>
  <div v-if="!cabinet.powers.length" class="state-empty">No executive authority is available during this transition.</div>
  <div v-else class="state-columns state-choice state-decision">
    <div class="state-list-side">
      <h3>Official powers</h3>
      <div ref="choicesPanel" class="state-options">
        <button
          v-for="a in cabinet.powers" :key="a.id" type="button" class="state-option" :aria-pressed="action === a.id"
          :data-action="a.id" :disabled="busy" @click="choose(a.id)"
        ><span><b>{{ topic(a.id) }}</b><small>{{ a.obstacle ? explain(a.obstacle) : term(a.sponsor) }}</small></span>
          <small>{{ powerName(a.power) }}</small>
        </button>
      </div>
    </div>
    <form v-if="law" ref="detail" class="state-detail" @submit.prevent="submit">
      <h3>{{ topic(action) }}</h3>
      <div class="state-row">
        <small>{{ term(law.authority) }} · {{ 'Time to decision' }} {{ durationLabel(law.days, 'day') }}</small>
        <small v-if="law.mayReturn">{{ t('Days to sign or return a bill') }} {{ law.enactmentDays }}</small>
        <small v-else-if="law.enactmentDays && !bypass">{{ 'After approval' }} {{ durationLabel(law.enactmentDays, 'day') }}</small>
      </div>
      <VoteThreshold v-if="approval && (action !== 'coalition' || law.obstacle)" :rule="approval" />
      <p v-if="descriptions[action]">{{ descriptions[action] }}</p>
      <div v-if="pendingWar" class="state-note">
        <b>{{ place(pendingWar.target) }} · {{ term(pendingWar.option) }}<template v-if="pendingWar.region"> · {{ place(pendingWar.region) }}</template></b>
        <p>{{ term(pendingWar.stage) }} · {{ t('Decision due') }} {{ dated(pendingWar.review) }}</p>
      </div>
      <div v-else-if="law.obstacle" class="state-error">
        {{ explain(law.obstacle) }}
        <p v-if="law.nextRequestOn">{{ 'Next filing date' }} · {{ dated(law.nextRequestOn) }}</p>
        <p v-if="approval?.body === 'chamber' && !approval.members && cabinet.people.nextElection">
          {{ 'Next election' }} · {{ dated(cabinet.people.nextElection) }}
        </p>
      </div>
      <NationalOrder
        v-else-if="law.choices" :key="law.id" :law="law" :defence="cabinet.defence" :busy="busy"
        :capital="cabinet.office.leader.capital" @submit="emit('submit', $event)"
      />
      <fieldset v-else :disabled="busy">
        <PolicyEditor v-if="action === 'delegation'" v-model="policy" />
        <ProgrammeEditor v-else-if="action === 'plan'" v-model="plan" :cabinet="cabinet" />
        <template v-else-if="action === 'pledge'">
          <label>Commitment
            <select v-model="target" required @change="changeSubject">
              <option v-for="g in commitments" :key="g.metric" :value="g.metric">{{ term(g.metric) }}</option>
            </select>
          </label>
          <template v-if="goal">
            <small>{{ 'Target' }} · {{ decimal(prior) }} % · {{ dated(goal.deadline) }}</small>
            <label>Decision
              <select v-model="option" required @change="pledgeValue">
                <option v-if="inheritGoal" value="adopt">{{ term('adopt') }}</option>
                <option value="amend">{{ term('amend') }}</option>
                <option value="withdraw">{{ term('withdraw') }}</option>
              </select>
            </label>
            <label v-if="option === 'amend'">New target (%)
              <input v-model.number="value" type="number" :min="pledgeMin" :max="pledgeMax" step="1" required>
            </label>
            <small v-if="option === 'withdraw' || option === 'amend' && (target === 'debtRatio' ? value > prior : value < prior)" class="state-negative">
              {{ 'Political capital' }} −{{ option === 'withdraw' ? 8 : 4 }}
            </small>
          </template>
        </template>
        <label v-else-if="action === 'tax'">Personal income tax rate (%)
          <input v-model.number="value" type="number" min="0" max="65" step="1" required>
        </label>
        <template v-else-if="action === 'budget'">
          <label>From chapter
            <select v-model="option" required><option v-for="a in chaptersToCut" :key="a.id" :value="a.id">{{ chapter(a.id) }} · {{ decimal(a.total) }}</option></select>
          </label>
          <label>To chapter
            <select v-model="target" required><option v-for="key in chapters" :key="key" :value="key" :disabled="key === option">{{ chapter(key) }}</option></select>
          </label>
          <label>Share of source chapter (%)<input v-model.number="value" type="number" min="1" max="20" required></label>
        </template>
        <label v-else-if="action === 'prioritize'">Spending priority
          <select v-model="target"><option v-for="key in chapters" :key="key" :value="key">{{ chapter(key) }}</option></select>
        </label>
        <template v-else-if="action === 'emergency'">
          <label>Emergency programme
            <select v-model="option">
              <option value="food">Food purchasing support</option>
              <option value="power">Power infrastructure</option>
              <option value="services">Public services</option>
            </select>
          </label>
          <label>Share of monthly spending (%)<input v-model.number="value" type="number" min="1" max="5" required></label>
        </template>
        <label v-else-if="action === 'intelligence'">Share of monthly spending
          <select v-model="value"><option v-for="points in [0,10,25,50]" :key="points" :value="points">{{ ratio(points / 10000) }}</option></select>
        </label>
        <template v-else-if="action === 'minister'">
          <label>Ministry
            <select v-model="target" required>
              <option v-for="m in cabinet.people.ministries" :key="m.office" :value="m.office">{{ term(m.office) }} · {{ m.name }}</option>
            </select>
          </label>
          <label>Nominating party
            <select v-model="option" required>
              <option v-for="a in nominations" :key="a.id" :value="a.id">{{ a.name }}</option>
            </select>
          </label>
        </template>
        <label v-else-if="action === 'join'">Opposition party
          <select v-model="target" required>
            <option v-for="p in openParties" :key="p.id" :value="p.id">{{ p.name }} · {{ decimal(p.support) }} %</option>
          </select>
        </label>
        <label v-else-if="action === 'party'">Party programme
          <select v-model="option"><option v-for="p in ['social','liberal','conservative','regional']" :key="p" :value="p">{{ term(p) }}</option></select>
        </label>
        <CoalitionEditor v-else-if="action === 'coalition'" v-model="coalition" :cabinet="cabinet" />
        <template v-else-if="action === 'reform'">
          <label>Reform procedure
            <select v-model="option">
              <option value="law">Change form of government</option>
              <option v-if="cabinet.state.charter.chambers" value="override">Bypass parliament</option>
              <option value="regional">Regional autonomy</option>
              <option value="proportional">Proportional representation</option>
              <option value="market">Market economy</option>
              <option value="social">Social market economy</option>
              <option value="planned">Central planning</option>
            </select>
          </label>
          <label v-if="['law','override'].includes(option)">New form of government
            <select v-model="target" required>
              <option v-for="g in eligible" :key="g.id" :value="g.id">{{ formName(g.id,g.name) }}</option>
            </select>
          </label>
          <p v-if="option === 'override'" class="state-error">Bypassing the legislature can provoke a constitutional crisis and a coup.</p>
          <p v-else-if="cabinet.state.charter.ballots === 'binding'">Requires a binding referendum.</p>
        </template>
        <label v-else-if="action === 'succession'">Preferred successor
          <select v-model="option">
            <option v-if="cabinet.people.heir || cabinet.model.id === 'personal'" value="family">Royal family or dynasty</option>
            <option value="deputy">Constitutional deputy</option>
            <option value="council">Council</option>
          </select>
        </label>
        <template v-else-if="action === 'war' || action === 'treaty'">
          <label>Country
            <CountryField>
              <select v-model="target" data-testid="decision-country" required @change="changeSubject">
                <option value="" disabled>Choose a country</option>
                <option v-for="item in partners" :key="item.country" :value="item.country" :disabled="action === 'war' && (item.basis === 'war' || opponentBlocked(item.country))">
                  {{ item.label }}
                </option>
              </select>
            </CountryField>
          </label>
          <small v-if="selected">{{ selected.recognition ? 'Recognised' : 'No recognition' }} · {{ term(selected.basis) }}</small>
          <template v-if="action === 'war'">
            <label>Political objective
              <select v-model="option" data-testid="war-aim" required>
                <option value="limited">{{ term('limited') }}</option>
                <option value="contain">{{ term('contain') }}</option>
                <option value="territory" :disabled="!warTargets.length">{{ term('territory') }}</option>
              </select>
            </label>
            <small v-if="target && !warTargets.length">{{ border?.across.length ?
              tx('No open crossing to a border region. Check occupation and control on both sides.', 'Žádný přechod do pohraničí není volný. Zkontrolujte okupaci a správu na obou stranách hranice.') :
              tx('A territorial objective requires a shared land border.', 'Územní cíl vyžaduje společnou pozemní hranici.') }}</small>
            <small v-else>{{ option === 'territory' ? 'The mandate concerns the selected region. A peace agreement decides sovereignty.'
              : option === 'contain' ? 'Progress measures the reduction in the opposing military threat.'
                : 'A limited campaign seeks concessions without claiming territory.' }}</small>
          </template>
          <label v-if="action === 'treaty'">Proposal
            <select v-model="option" required><option v-for="kind in choices" :key="kind" :value="kind">{{ term(kind) }}</option></select>
          </label>
          <template v-if="action === 'treaty'">
            <small v-if="joint && !['sanctions', 'embargo', 'lift'].includes(option)">
              The other government must approve this text within 30 days. Silence ends the talks.
            </small>
            <label v-if="timed">Treaty duration
              <select v-model="years">
                <option :value="0">Indefinite</option>
                <option v-for="y in [1,3,5]" :key="y" :value="y">{{ durationLabel(y, 'year') }}</option>
              </select>
            </label>
            <label v-if="option === 'loan'">Share of available credit
              <select v-model="share"><option v-for="s in [25,50,75,100]" :key="s" :value="s">{{ s }} %</option></select>
            </label>
            <template v-if="option === 'guarantee'">
              <small>Only this region is added to the guarantee. Further changes require a new vote.</small>
            </template>
            <small v-else-if="option === 'loan'">One-year note in domestic currency at the sovereign borrowing rate. An overdue balance blocks new treaty loans.</small>
            <small v-else-if="option === 'citizenship'">Residents may keep their previous citizenship. Both governments must approve reciprocal residence and work rights.</small>
            <small v-else-if="option === 'transit'">Customs clearance requires an open border and operating ports. War can cut the route.</small>
            <small v-else-if="option === 'sanctions'">Restrict payments and suspend new investments and lending for 180 days.</small>
            <small v-else-if="option === 'embargo'">Stop industrial trade for 180 days. Essential civilian supplies remain exempt.</small>
          </template>
        </template>
        <template v-else-if="action === 'peace'">
          <label>Conflict
            <select v-model="target" required @change="changeSubject"><option v-for="w in cabinet.wars" :key="w.id" :value="w.id">{{ place(w.sideA) }} / {{ place(w.sideB) }}</option></select>
          </label>
          <label v-if="peaceChoices.length">Proposal
            <select v-model="option" required><option v-for="k in peaceChoices" :key="k" :value="k">{{ term(k) }}</option></select>
          </label>
          <small v-else>No negotiable front or district at present.</small>
          <small v-if="territorial">{{ option === 'cede'
            ? 'The occupying state receives sovereignty and taxes at the first accounting boundary after peace.'
            : option === 'civil' ? 'Civil administration changes at peace. Sovereignty and taxes stay with the current authorities.'
              : 'Peace restores control to the sovereign state.' }}</small>
        </template>
        <template v-if="selectable.length">
          <label>{{ option === 'guarantee' ? 'Covered region' : 'Region' }}
            <select v-model="region" data-testid="decision-region" required>
              <option v-for="id in selectable" :key="id" :value="id">{{ place(id) }}</option>
            </select>
          </label>
          <small v-if="district">{{ 'Sovereignty' }} · {{ place(district.sovereign) }} / {{ 'Occupation' }} · {{ place(district.controller) }}</small>
          <template v-if="action === 'restore'">
            <small>{{ 'Occupation' }} · {{ place(cabinet.frontier?.districts.find(d => d.region === region)?.occupier) }}</small>
            <small>The petition covers this occupation only. An agreed withdrawal takes 14 days. Your return to office is a separate decision.</small>
          </template>
          <RegionInset
            v-if="sheet" :country="sheet" :caption="district?.sovereign ?? (action === 'war' ? target : cabinet.state.id)"
            :region="region" :available="new Set(selectable)" @pick="id => region = id"
          />
        </template>
        <div v-if="cost > 0" class="state-row">
          <span>{{ action === 'budget' ? 'Appropriation transfer' : action === 'intelligence' ? 'Monthly allocation' : 'Estimated cost' }}</span>
          <b>{{ decimal(cost) }} {{ t('million') }} {{ cabinet.currency ?? cabinet.state.monetary?.code ?? cabinet.state.partition?.currency }}</b>
        </div>
        <label v-if="approval" class="state-check">
          <input v-model="lobby" type="checkbox" :disabled="cabinet.office.leader.capital < 10">
          {{ 'Negotiate with undecided members' }} · {{ 'Political capital' }} −10
        </label>
        <label v-if="mustConfirm" class="state-check">
          <input v-model="confirm" type="checkbox" required>
          <span v-if="action === 'war' && selected">
            {{ tx('I confirm the declaration of war against', 'Potvrzuji vyhlášení války proti zemi') }}
            <b>{{ selected.label }}</b> · {{ term(option) }}<template v-if="option === 'territory' && region"> · {{ place(region) }}</template>
          </span>
          <template v-else>I confirm this decision and its consequences.</template>
        </label>
        <div class="state-actions">
          <button type="submit" class="primary" :disabled="disable">{{ law.power === 'Decide' ? 'Issue instruction' : 'Submit proposal' }}</button>
        </div>
      </fieldset>
    </form>
  </div>
</template>
