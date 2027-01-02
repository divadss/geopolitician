<script setup lang="ts">
import { localList } from '../folio'
import CountryField from '../CountryField.vue'
import { durationLabel } from '../format'
import { computed, nextTick, onActivated, onDeactivated, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { chapter, dated, decimal, formName, place, powerName, ratio, tx } from './catalog'
import PreparationField from './PreparationField.vue'
import PeaceModeField from './PeaceModeField.vue'
import { amendmentName, danger, peaceLabel, preparationLabel, term, topic } from './actions'
import { preparationModes, type PreparationMode, chapters, type Cabinet, type CoalitionSeat, type Decision, type PeaceMode, type ProgrammeProposal } from './model'
import { explain } from './messages'
import ProgrammeEditor from './ProgrammeEditor.vue'
import CoalitionEditor from './CoalitionEditor.vue'
import RegionInset from './RegionInset.vue'
import PolicyEditor from './PolicyEditor.vue'
import VoteThreshold from './VoteThreshold.vue'
import NationalOrder from './NationalOrder.vue'

import OfficeIcon from './OfficeIcon.vue'
import PartnerOpinions from './PartnerOpinions.vue'
import BudgetTransfer from './BudgetTransfer.vue'
import DecisionValue from './DecisionValue.vue'
import { groupPowers } from './powers'
import { officeName } from './offices'
import { funded, validTransfer } from './transfers'

const props = defineProps<{ cabinet: Cabinet; requested?: string; partner?: string; busy: boolean; draft?:string }>()
const emit = defineEmits<{ submit: [decision: Decision]; save:[draft:string] }>()
const choicesPanel = ref<HTMLDivElement>()
const detail = ref<HTMLFormElement>()
const action = ref('')
const query = ref('')
const readyOnly = ref(false)
const groups = computed(() => groupPowers(props.cabinet.powers, query.value, readyOnly.value))
const count = computed(() => groups.value.reduce((sum, group) => sum + group.items.length, 0))
const searchLabel = computed(() => tx('Find a decision or ministry', 'Hledat rozhodnutí či resort'))
watch([query, readyOnly], () => choicesPanel.value?.scrollTo(0, 0))
const target = ref('')
const option = ref('')
const limits = ref<import('./model').CampaignLimits>()
const preparation = ref<PreparationMode>('automatic')
const peaceMode = ref<PeaceMode>('automatic')
const timing = computed(() => action.value === 'peace' && option.value === 'timing')
const value = ref(0)
const lobby = ref(false)
const confirm = ref(false)
onDeactivated(() => { confirm.value = false; lobby.value = false })
const policy = ref({ ...props.cabinet.office.policy })
const c = computed(() => props.cabinet)
const law = computed(() => c.value.powers.find(a => a.id === action.value))
const unchangedInstructions = computed(() => {
  const office = c.value.office
  if (action.value === 'prioritize')
    return target.value === office.policy.priority && !office.agenda.some(p =>
      p.stage === 'request' && p.action === 'supplies' && p.act !== 'prioritySet')
  return action.value === 'delegation' &&
    (Object.keys(policy.value) as (keyof typeof policy.value)[]).every(k => policy.value[k] === office.policy[k])
})
const listed = computed(() => groups.value.some(group => group.items.some(p => p.id === action.value)))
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
const campaign = computed(() => c.value.campaigns?.[target.value])
const warRegions = ref<string[]>([])
const selecting = computed(() => action.value === 'war' && ['territories','partition'].includes(option.value))
const candidates = computed(() => (option.value === 'partition' ? campaign.value?.separable : campaign.value?.districts) ?? [])
const automaticAreas = computed(() => option.value === 'historic' ? campaign.value?.historic :
  option.value === 'liberate' ? campaign.value?.occupied : undefined)
const maximum = computed(() => Math.min(128, candidates.value.length, (campaign.value?.districts.length ?? 1) - 1))
const minimum = computed(() => option.value === 'partition' ? 1 : 2)
const invalidCampaign = computed(() => (selecting.value && (warRegions.value.length < minimum.value ||
  warRegions.value.length > maximum.value || warRegions.value.some(id => !candidates.value.includes(id)))) ||
  (['historic','liberate'].includes(option.value) && !automaticAreas.value?.length))
const aimHint = computed(() => ({
  annex: tx('Requires control of the whole country and unconditional surrender. Expect resistance and costly administration.',
    'Vyžaduje kontrolu celé země a bezpodmínečnou kapitulaci. Po anexi přetrvává odpor a náklady na správu.'),
  territories: tx('Claim the selected regions in a peace settlement.', 'Požadovat postoupení vybraných regionů při uzavření míru.'),
  partition: tx('After unconditional surrender the selected regions form a new state.', 'Po bezpodmínečné kapitulaci vytvoří vybrané obsazené regiony nový stát.'),
  historic: tx('Recover former territory recorded in this game.', 'Získat zpět území, které státu dříve patřilo v této hře.'),
  liberate: tx('Return occupied regions to their sovereign states.', 'Vrátit okupované regiony jejich původním státům.'),
  surrender: tx('Force the enemy to surrender without changing borders.', 'Vynutit kapitulaci bez změny hranic.'),
  overthrow: tx('An interim government takes office after surrender.', 'Po kapitulaci převezme moc přechodná vláda.'),
  friendly: tx('Install a friendly cabinet until the next change of government.', 'Po kapitulaci dosadit spřátelený kabinet do další změny vlády.'),
  puppet: tx('Replace the government, control declarations of war and collect payments.', 'Po kapitulaci vyměnit vládu, omezit její vojenskou samostatnost a vybírat odvody.'),
  protectorate: tx('Guarantee defence and restrict independent wars. The cabinet stays in office.', 'Po kapitulaci převzít ochranu státu a omezit vyhlašování válek. Vláda zůstává.'),
} as Record<string,string>)[option.value])
const assembling = computed(() => c.value.preparations?.some(p => p.opponent === target.value))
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
  return [...(x.peaceMode ? ['timing'] : []), ...(x.truce !== false ? ['truce', 'fortnight', 'week'] : []), ...(x.conference ? ['conference'] : []),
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
    a.on <= c.value.state.date && !a.suspended && (!a.ended || a.ended > c.value.state.date) &&
    (!a.expires || a.expires > c.value.state.date || !!a.credit?.outstanding))
  const sanctions = x.sanctions || active('sanctions')
  const embargo = x.embargo || active('embargo')
  const ownCrown = !!c.value.model.crown
  if (x.basis === 'war' || border.value?.atWar) return ['sanctions','embargo', ...(active('sanctions') || active('embargo') ? ['lift'] : [])].filter(k => !active(k))
  return [
    (joint.value || x.transit) && (border.value?.passage ?? !c.value.frontier) && !embargo && 'transit',
    (joint.value || x.embassy) && 'embassy', (joint.value || x.settlement) && !sanctions && 'banking',
    (joint.value || x.credit) && !sanctions && active('banking') && 'loan',
    (joint.value || x.recognition) && border.value?.legal && uncovered.value.length && c.value.state.charter.alignment !== 'neutral' && 'guarantee',
    (joint.value || x.recognition) && border.value?.legal && 'federation', (joint.value || x.recognition) && ownCrown && 'union',
    x.country === c.value.state.parent && c.value.state.claimant && 'settlement',
    x.country === c.value.state.parent && x.recognition && !sanctions && !embargo && 'citizenship',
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
const ministry = computed(() => c.value.people.ministries?.find(m => m.office === target.value))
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
const amendments = computed(() => law.value?.amendments ?? [])
const invalidAmendment = computed(() => action.value === 'reform' &&
  !['law', 'override'].includes(option.value) && !amendments.value.includes(option.value))
const chaptersToCut = computed(() => funded(c.value.finances.chapters))
const cost = computed(() => {
  const base = (c.value.finances.total ?? 0) / 12
  if (action.value === 'intelligence') return base * value.value / 10000
  if (action.value === 'emergency') return base * value.value / 100
  if (action.value === 'audit') return base / 10000
  return 0
})
const noInput = computed(() => ['tax', 'audit', 'admission', 'resign', 'campaign', 'career', 'inherit', 'restore',
  'delegation', 'intelligence'].includes(action.value))
const disable = computed(() => props.busy || !law.value || !!law.value.obstacle || unchangedInstructions.value ||
  (mustConfirm.value && !confirm.value) || invalidAmendment.value ||
  (action.value === 'tax' && (!Number.isInteger(value.value) || value.value < 0 || value.value > 65 ||
    Math.abs(value.value - 100 * c.value.finances.incomeTaxRate) < .005)) ||
  (action.value === 'war' && (assembling.value || invalidCampaign.value || !selected.value || !option.value || selected.value.basis === 'war' || opponentBlocked(target.value))) ||
  (action.value === 'peace' && !peaceChoices.value.includes(option.value)) ||
  (timing.value && peaceMode.value === war.value?.peaceMode &&
    limits.value?.scope === war.value?.limits?.scope && limits.value?.response === war.value?.limits?.response &&
    limits.value?.military === war.value?.limits?.military && limits.value?.civilian === war.value?.limits?.civilian &&
    limits.value?.outputPercent === war.value?.limits?.outputPercent &&
    JSON.stringify(limits.value?.directive ?? null) === JSON.stringify(war.value?.limits?.directive ?? null)) ||
  (action.value === 'minister' && !nominations.value?.some(p => p.id === option.value)) ||
  ((territorial.value || option.value === 'territory') && !selectable.value.includes(region.value)) ||
  (action.value === 'treaty' && (!choices.value.includes(option.value) || option.value === 'guarantee' && !region.value)) ||
  (action.value === 'pledge' && (!goal.value || option.value === 'amend' && Math.abs(value.value - prior.value) < .01)) ||
  (action.value === 'plan' ? !plan.value : action.value === 'coalition' ? !majority.value : !noInput.value && !target.value && !option.value) ||
  (action.value === 'budget' && !validTransfer(c.value.finances.chapters, { source: option.value, destination: target.value, share: value.value })) ||
  (['peace', 'minister', 'treaty'].includes(action.value) && (!option.value || !target.value)))
const mustConfirm = computed(() => danger(action.value) || territorial.value || timing.value ||
  action.value === 'pledge' && option.value !== 'adopt' ||
  action.value === 'treaty' && ['guarantee', 'federation', 'union', 'loan', 'settlement', 'citizenship', 'sanctions', 'embargo', 'lift'].includes(option.value))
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
const waiting=localList<string>('later')
const prefix=computed(()=>[c.value.clock?.branchId,c.value.state.id,c.value.office.leader.since,''].join('/'))
const postponed=computed(()=>waiting.value.filter(k=>k.startsWith(prefix.value)).map(k=>k.slice(prefix.value.length)))
function postpone(){
  const k=prefix.value+action.value
  waiting.value=waiting.value.includes(k)?waiting.value.filter(item=>item!==k):[k,...waiting.value].slice(0,100)
}
const context=computed(()=>{
  const n=c.value.today
  const rows=[tx('Approval','Podpora')+' '+decimal(n.approval)+' %']
  if(['war','peace','mobilize','defence','army'].includes(action.value))rows.push(tx('Personnel','Vojáci')+' '+decimal(n.personnel),tx('Fronts','Fronty')+' '+n.fronts)
  else if(['tax','budget','transfer','plan'].includes(action.value))rows.push(tx('Cash','Hotovost')+' '+decimal(n.cash),tx('Debt','Dluh')+' '+decimal(n.debt))
  else if(['emergency','prioritize'].includes(action.value))rows.push(tx('Food','Potraviny')+' '+ratio(n.food),tx('Electricity','Elektřina')+' '+ratio(n.power))
  return rows.join(' · ')
})
const favorites=localList<string>('decisions')
const lastUsed=localList<string>('recent')
const shortcuts=computed(()=>[...new Set([...postponed.value,...favorites.value,...lastUsed.value])]
  .filter(id=>groups.value.some(g=>g.items.some(item=>item.id===id))))
function bookmark(){
  favorites.value=favorites.value.includes(action.value)?favorites.value.filter(a=>a!==action.value):[...favorites.value,action.value]
}
function openPower(id: string) {
  lastUsed.value=[id,...lastUsed.value.filter(a=>a!==id)].slice(0,4)
  if (id !== action.value) choose(id)
  void nextTick(() => {
    const form = detail.value
    if (!form) return
    if (getComputedStyle(form).overflowY === 'visible') form.scrollIntoView({ block: 'start' })
    else form.closest('.office-page')?.scrollTo(0, 0)
    form.querySelector('h3')?.focus({ preventScroll: true })
  })
}
function revealSelection() {
  const panel = choicesPanel.value
  const active = panel?.querySelector('[aria-pressed=true]')
  if (!active || !panel) return
  const item = active.getBoundingClientRect()
  const area = panel.getBoundingClientRect()
  if (item.top < area.top || item.bottom > area.bottom)
    panel.scrollTop += item.top - area.top - (area.height - item.height) / 2
}
onActivated(() => { void nextTick(revealSelection) })
function choose(id: string, context = '') {
  action.value = id
  void nextTick(() => {
    detail.value?.scrollTo(0, 0)
    revealSelection()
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
      target.value = commitments.value.find(g => g.metric === context)?.metric ?? commitments.value[0]?.metric ?? ''
      changeSubject()
      break
    case 'levy': option.value = context; break
    case 'tax': value.value = Math.max(0, Math.min(65, Math.round(100 * state.finances.incomeTaxRate))); break
    case 'budget':
      option.value = chaptersToCut.value.find(l => l.id !== context)?.id ?? ''
      target.value = context && chapters.includes(context) ? context : chapters.find(k => k !== option.value) ?? ''
      value.value = 5
      break
    case 'prioritize': target.value = state.office.policy.priority; break
    case 'emergency': option.value = ['food','power','services'].includes(context) ? context : 'food'; value.value = 1; break
    case 'intelligence': value.value = 10; break
    case 'minister':
      target.value = state.people.ministries?.find(m => m.office === context)?.office ?? state.people.ministries?.[0]?.office ?? ''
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
    case 'war': preparation.value = 'automatic'; limits.value = undefined; option.value = 'limited'; peaceMode.value = 'automatic'; break
    case 'peace': target.value = context || state.wars[0]?.id || ''; option.value = peaceChoices.value[0] ?? ''; break
    case 'treaty': target.value = context || state.state.parent || partners.value[0]?.country || ''; option.value = choices.value[0] ?? ''; break
  }
}
watch(() => [props.cabinet.office.leader.mandate, props.requested, props.partner].join('/'), () => {
  const initial = props.requested && c.value.powers.some(p => p.id === props.requested) ? props.requested :
    available.value[0]?.id ?? c.value.powers[0]?.id
  choose(initial ?? '', props.partner)
  if (initial && props.requested === initial) openPower(initial)
}, { immediate: true })
watch(selectable, items => {
  if (!items.includes(region.value)) region.value = items[0] ?? ''
}, { immediate: true })
watch([option, target], () => { years.value = 0; share.value = 100 })
watch([timing, target, () => war.value?.peaceMode], () => {
  if (timing.value) {
    limits.value = war.value?.limits ? JSON.parse(JSON.stringify(war.value.limits)) : undefined
    peaceMode.value = war.value?.peaceMode ?? 'automatic'
  }
}, { flush: 'sync' })
watch([target, option, action], () => { warRegions.value = [] }, { flush: 'sync' })
watch([warRegions, () => automaticAreas.value?.join(',')], () => { confirm.value = false })
watch(limits, () => { confirm.value = false }, { deep: true })
watch([target, option, value, region, years, share, lobby, preparation, peaceMode, () => war.value?.warSince, () => war.value?.peaceMode, () => ministry.value?.occupied, () => ministry.value?.party], () => { confirm.value = false })
watch(() => c.value.office.policy, (current, previous) => {
  // Retain local edits across a live update without reverting unrelated decisions.
  if (action.value === 'delegation') {
    const edits = (Object.keys(policy.value) as (keyof typeof policy.value)[])
      .filter(k => policy.value[k] !== previous[k]).map(k => [k, policy.value[k]])
    policy.value = { ...current, ...Object.fromEntries(edits) }
  }
  if (action.value === 'prioritize' && target.value === previous.priority) target.value = current.priority
})
watch(() => c.value.office.leader.capital, capital => { if (capital < 10) lobby.value = false })
watch(() => c.value.powers, powers => {
  if (!powers.some(p => p.id === action.value)) choose(available.value[0]?.id ?? powers[0]?.id ?? '')
})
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
const editable = ['budget','tax','prioritize','emergency','levy','intelligence','minister','treaty','delegation','peace','war','pledge']
function saveDraft() {
  emit('save',JSON.stringify({ warRegions:warRegions.value, action:action.value, target:target.value, option:option.value,
    value:value.value, preparation:preparation.value, peaceMode:peaceMode.value, limits:limits.value, policy:policy.value }))
}
function loadDraft() {
  try {
    const d = JSON.parse(props.draft ?? '')
    if(!d || !editable.includes(d.action) || !props.cabinet.powers.some(p=>p.id===d.action) ||
      typeof d.target!=='string' || typeof d.option!=='string' || !Number.isFinite(d.value)) return
    query.value=''; readyOnly.value=false
    choose(d.action,d.target)
    option.value=d.option
    target.value=d.target
    value.value=d.value
    if(selecting.value && Array.isArray(d.warRegions))
      warRegions.value=candidates.value.filter(id=>d.warRegions.includes(id)).slice(0,maximum.value)
    if (preparationModes.includes(d.preparation)) preparation.value = d.preparation
    if(['automatic','manual','objective','urgent'].includes(d.peaceMode)) peaceMode.value=d.peaceMode
    if(d.limits && typeof d.limits === 'object') limits.value={...d.limits}
    if(d.action==='delegation' && d.policy && typeof d.policy==='object') policy.value={...policy.value,...d.policy}
    confirm.value=false; lobby.value=false
  } catch { /* An unsupported draft cannot trigger a submission. */ }
}
function submit() {
  if (!listed.value || law.value?.choices || disable.value) return
  if (action.value === 'plan' && plan.value) {
    emit('submit', { action: 'plan', ...plan.value, lobby: !!approval.value && lobby.value, confirm: confirm.value })
    confirm.value = false
    return
  }
  const amend = action.value === 'reform' && !['law', 'override'].includes(option.value)
  emit('submit', { action: action.value, target: amend ? c.value.model.id : target.value || undefined,
    coalition: action.value === 'coalition' ? { members: coalition.value.map(s => ({ ...s })) } : undefined,
    talks: timed.value ? { years: years.value } : option.value === 'loan' ? { share: share.value } : undefined,
    warRegions: selecting.value ? [...warRegions.value] : undefined,
    region: selectable.value.length ? region.value : undefined,
    limits: action.value === 'war' || timing.value ? limits.value : undefined,
    preparation: action.value === 'war' ? preparation.value : undefined,
    peaceMode: action.value === 'war' || timing.value ? peaceMode.value : undefined,
    option: option.value || undefined, value: value.value, lobby: !!approval.value && lobby.value,
    confirm: confirm.value, policy: action.value === 'delegation' ? { ...policy.value } : undefined })
  confirm.value = false
}
</script>

<template>
  <div v-if="!cabinet.powers.length" class="state-empty">No executive authority is available during this transition.</div>
  <div v-else class="state-columns state-choice state-decision">
    <div class="state-list-side">
      <div class="office-heading">
        <h3>{{ tx('Decisions', 'Rozhodnutí') }}</h3>
        <small>{{ count }} / {{ cabinet.powers.length }}</small>
      </div>
      <div v-if="draft" class="standing-line">
        <button type="button" class="state-text" @click="loadDraft">{{ tx('Resume draft','Otevřít koncept') }}</button>
        <button type="button" class="state-text" @click="emit('save','')">{{ tx('Delete','Smazat') }}</button>
      </div>
      <label class="office-search">
        <OfficeIcon name="search" />
        <input
          v-model="query" type="search" :placeholder="searchLabel" :aria-label="searchLabel" data-testid="power-search"
          @keydown.enter.prevent="count === 1 && !busy && openPower(groups[0]!.items[0]!.id)"
        >
      </label>
      <label class="state-check office-filter">
        <input v-model="readyOnly" type="checkbox">
        {{ tx('Available now', 'Jen dostupná rozhodnutí') }}
      </label>
      <div ref="choicesPanel" class="state-options">
        <section v-if="shortcuts.length && !query" class="office-shortcuts">
          <h4>{{ tx('Saved and recent','Oblíbené a nedávné') }}</h4>
          <button v-for="id in shortcuts" :key="id" class="state-text" type="button" :disabled="busy" @click="openPower(id)">{{ postponed.includes(id)?tx('Later','Později'):favorites.includes(id)?'★':'↶' }} {{ topic(id) }}</button>
        </section>
        <section v-for="group in groups" :key="group.id" :data-group="group.id">
          <h4><OfficeIcon :name="group.icon" />{{ group.title }}</h4>
          <button
            v-for="a in group.items" :key="a.id" type="button" class="state-option" :aria-pressed="action === a.id"
            :data-action="a.id" :disabled="busy" @click="openPower(a.id)"
          >
            <span>{{ topic(a.id) }}<small v-if="a.obstacle" class="state-negative">{{ explain(a.obstacle) }}</small></span>
            <OfficeIcon :name="a.obstacle ? 'lock' : 'chevron'" />
          </button>
        </section>
        <div v-if="!groups.length" class="state-empty">
          <p>{{ tx('No matching decisions.', 'Žádné rozhodnutí neodpovídá hledání.') }}</p>
          <button type="button" @click="query = ''; readyOnly = false">{{ tx('Show all', 'Zobrazit vše') }}</button>
        </div>
      </div>
    </div>
    <div v-if="!listed && count" class="state-empty office-select-result">
      <OfficeIcon name="office" />
      {{ tx('Select a decision from the results.', 'Vyberte rozhodnutí z výsledků hledání.') }}
    </div>
    <form v-if="law" v-show="listed" ref="detail" class="state-detail" @submit.prevent="submit">
      <div class="office-heading">
        <h3 tabindex="-1">{{ topic(action) }}</h3>
        <button type="button" class="state-text" :aria-pressed="favorites.includes(action)" :aria-label="tx('Favourite','Oblíbené')" @click="bookmark">{{ favorites.includes(action)?'★':'☆' }}</button>
        <button type="button" class="state-text" :aria-pressed="postponed.includes(action)" @click="postpone">{{ postponed.includes(action)?tx('Remove from later','Odebrat z odložených'):tx('Read later','Odložit na později') }}</button>
        <small>{{ powerName(law.power) }} · {{ term(law.sponsor) }}</small>
      </div>
      <small>{{ context }}</small>
      <div class="decision-process">
        <span><OfficeIcon name="office" />{{ term(law.authority) }}</span>
        <span><OfficeIcon name="clock" />{{ 'Time to decision' }} {{ durationLabel(law.days, 'day') }}</span>
        <span v-if="law.mayReturn">{{ t('Days to sign or return a bill') }} {{ law.enactmentDays }}</span>
        <span v-else-if="law.enactmentDays && !bypass">{{ 'After approval' }} {{ durationLabel(law.enactmentDays, 'day') }}</span>
      </div>
      <VoteThreshold v-if="approval && (action !== 'coalition' || law.obstacle)" :rule="approval" />
      <p v-if="descriptions[action]">{{ descriptions[action] }}</p>
      <div v-if="pendingWar" class="state-note">
        <b>{{ place(pendingWar.target) }} · {{ term(pendingWar.option) }}<template v-if="pendingWar.region"> · {{ place(pendingWar.region) }}</template></b>
        <p v-if="pendingWar.preparation">{{ preparationLabel(pendingWar.preparation) }}</p>
        <p v-if="pendingWar.peaceMode">{{ peaceLabel(pendingWar.peaceMode) }}</p>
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
        v-else-if="law.choices" :key="law.id" :law="law" :initial-option="option" :defence="cabinet.defence" :public-order="cabinet.publicOrder" :busy="busy"
        :capital="cabinet.office.leader.capital" @submit="emit('submit', $event)"
      />
      <fieldset v-else :disabled="busy">
        <PolicyEditor v-if="action === 'delegation'" v-model="policy" :cabinet="cabinet" />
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
        <DecisionValue
          v-else-if="action === 'tax'" v-model="value" :min="0" :max="65" :current="100 * cabinet.finances.incomeTaxRate"
          :label="tx('Personal income tax rate', 'Sazba daně z příjmů fyzických osob')"
        />
        <BudgetTransfer
          v-else-if="action === 'budget'" v-model:source="option" v-model:destination="target" v-model:share="value"
          :lines="cabinet.finances.chapters" :currency="cabinet.currency ?? cabinet.state.monetary?.code ?? cabinet.state.partition?.currency"
        />
        <label v-else-if="action === 'prioritize'">Spending priority
          <select v-model="target"><option v-for="key in chapters" :key="key" :value="key">{{ chapter(key) }}</option></select>
          <small v-if="target !== cabinet.office.policy.priority">
            {{ tx('Current priority', 'Dosavadní priorita') }} · {{ chapter(cabinet.office.policy.priority) }}
          </small>
          <small v-else-if="!unchangedInstructions">{{ tx('Keep this priority if the supply request expires.', 'Zachovat prioritu i po vypršení žádosti o zásobování.') }}</small>
        </label>
        <template v-else-if="action === 'emergency'">
          <label>Emergency programme
            <select v-model="option">
              <option value="food">Food purchasing support</option>
              <option value="power">Power infrastructure</option>
              <option value="services">Public services</option>
            </select>
          </label>
          <DecisionValue v-model="value" :min="1" :max="5" :label="tx('Share of monthly spending', 'Podíl měsíčních výdajů')" />
          <small v-if="option === 'power'">{{ tx('Paid equipment reduces industrial energy demand from the next month.',
                                                 'Zaplacené vybavení snižuje energetickou náročnost průmyslu od následujícího měsíce.') }}</small>
          <small v-else-if="option === 'food'">{{ tx('Payments help households buy food. The quantity available still depends on supply.',
                                                     'Příspěvky pomohou domácnostem s nákupem jídla. Dostupné množství závisí na dodávkách.') }}</small>
          <small v-else>{{ tx('The programme funds public services through the next two monthly budgets.',
                              'Příspěvek na veřejné služby se čerpá ve dvou měsíčních splátkách.') }}</small>
        </template>
        <template v-else-if="action === 'intelligence'">
          <label>Share of monthly spending
            <select v-model="value"><option v-for="points in [0,10,25,30,50]" :key="points" :value="points">{{ ratio(points / 10000) }}</option></select>
          </label>
          <p v-if="value === 0" class="state-negative">
            {{ tx('A zero allocation suspends the service and stops new reports.', 'Nulový příděl zastaví činnost služby i vydávání nových zpráv.') }}
          </p>
        </template>
        <template v-else-if="action === 'minister'">
          <label>Ministry
            <select v-model="target" required>
              <option v-for="m in cabinet.people.ministries" :key="m.office" :value="m.office">{{ officeName(m.office, cabinet.model.id, cabinet.model.role) }} · {{ m.name }}</option>
            </select>
          </label>
          <label>Nominating party
            <select v-model="option" required>
              <option v-for="a in nominations" :key="a.id" :value="a.id">{{ a.name }}</option>
            </select>
          </label>
          <p v-if="ministry?.occupied" class="state-error">
            {{ tx('A player holds this office. Replacement ends their term and cancels unfinished proposals.',
                  'Resort vede hráč. Výměnou skončí jeho mandát a zruší se dosud neschválené návrhy.') }}
          </p>
          <small v-else>{{ tx('Replacing a coalition minister can cost the government its majority.',
                              'Výměna koaličního ministra může vládu připravit o většinu.') }}</small>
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
            <select v-model="option" data-testid="reform-procedure">
              <option value="law">Change form of government</option>
              <option v-for="id in amendments" :key="id" :value="id">{{ amendmentName(id) }}</option>
              <option v-if="cabinet.state.charter.chambers" value="override">Bypass parliament</option>
            </select>
          </label>
          <label v-if="['law','override'].includes(option)">New form of government
            <select v-model="target" required>
              <option v-for="g in eligible" :key="g.id" :value="g.id">{{ formName(g.id,g.name) }}</option>
            </select>
          </label>
          <p v-if="invalidAmendment" class="state-error" role="alert">
            {{ tx('This amendment is no longer available. Choose another change.', 'Tato úprava už není dostupná. Vyberte jinou změnu.') }}
          </p>
          <p v-else-if="option === 'proportional'">
            {{ tx('The next election will use Sainte-Laguë with a 2% threshold. Current seats stay unchanged.', 'V dalších volbách se mandáty rozdělí metodou Sainte-Laguë s hranicí 2 % hlasů. Současné rozdělení mandátů zůstane zachované.') }}
          </p>
          <p v-else-if="['market', 'social', 'planned'].includes(option)">
            {{ tx('The amendment changes economic law. Ownership stays intact and economic practice adjusts over time.', 'Změní se pravidla hospodářství. Vlastnictví majetku zůstane zachované a hospodářská praxe se přizpůsobí postupně.') }}
          </p>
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
              <select v-model="target" aria-label="Country" data-testid="decision-country" required @change="changeSubject">
                <option value="" disabled>Choose a country</option>
                <option v-for="item in partners" :key="item.country" :value="item.country" :disabled="action === 'war' && (item.basis === 'war' || opponentBlocked(item.country))">
                  {{ item.label }}
                </option>
              </select>
            </CountryField>
          </label>
          <small v-if="selected">
            {{ selected.recognition ? tx('Recognises our state', 'Uznává náš stát') : tx('Does not recognise our state', 'Neuznává náš stát') }}
            <template v-if="!['recognition','government','sanctions','embargo'].includes(selected.basis)"> · {{ term(selected.basis) }}</template>
          </small>
          <PartnerOpinions v-if="cabinet.opinions?.[target]" :opinion="cabinet.opinions[target]!" />
          <template v-if="action === 'war'">
            <p v-if="assembling" class="state-note">{{ tx('Preparations are already in progress. See Security.', 'Přípravy už probíhají. Přehled najdete v sekci Bezpečnost.') }}</p>
            <PreparationField v-model="preparation" />
            <label>Political objective
              <select v-model="option" data-testid="war-aim" required>
                <option value="limited">{{ term('limited') }}</option>
                <option value="contain">{{ term('contain') }}</option>
                <option value="territory" :disabled="!warTargets.length">{{ term('territory') }}</option>
                <option value="territories" :disabled="(campaign?.districts.length ?? 0) < 3">{{ term('territories') }}</option>
                <option value="historic" :disabled="!campaign?.historic.length">{{ term('historic') }}</option>
                <option value="liberate" :disabled="!campaign?.occupied.length">{{ term('liberate') }}</option>
                <option value="annex">{{ term('annex') }}</option>
                <option value="partition" :disabled="!campaign?.separable.length || campaign.districts.length < 2">{{ term('partition') }}</option>
                <option v-for="key in ['surrender','overthrow','friendly','puppet','protectorate']" :key="key" :value="key">{{ term(key) }}</option>
              </select>
            </label>
            <small v-if="aimHint">{{ aimHint }}</small>
            <small v-else-if="target && !warTargets.length">{{ border?.across.length ?
              tx('No open crossing to a border region. Check occupation and control on both sides.', 'Žádný přechod do pohraničí není volný. Zkontrolujte okupaci a správu na obou stranách hranice.') :
              tx('A single border claim requires a shared land border.', 'Nárok na jeden pohraniční region vyžaduje společnou pozemní hranici.') }}</small>
            <small v-else>{{ option === 'territory' ? 'The mandate concerns the selected region. A peace agreement decides sovereignty.'
              : option === 'contain' ? 'Progress measures the reduction in the opposing military threat.'
                : 'A limited campaign seeks concessions without claiming territory.' }}</small>
            <fieldset v-if="selecting" class="campaign-regions">
              <legend>{{ tx('Regions', 'Regiony') }} · {{ warRegions.length }} / {{ maximum }} · {{ tx('minimum', 'nejméně') }} {{ minimum }}</legend>
              <label v-for="id in candidates" :key="id" class="state-check">
                <input v-model="warRegions" type="checkbox" :value="id" :disabled="warRegions.length >= maximum && !warRegions.includes(id)">
                {{ place(id) }}
              </label>
            </fieldset>
            <small v-if="automaticAreas?.length">{{ automaticAreas.map(id => place(id)).join(' · ') }}</small>
          </template>
          <small v-if="selected?.sanctions || selected?.embargo" class="state-negative">
            {{ tx('Restrictions in force', 'Platná omezení') }} · {{ [selected.sanctions && term('sanctions'), selected.embargo && term('embargo')].filter(Boolean).join(' · ') }}
          </small>
          <label v-if="action === 'treaty'">Proposal
            <select v-model="option" required><option v-for="kind in choices" :key="kind" :value="kind">{{ term(kind) }}</option></select>
          </label>
          <template v-if="action === 'treaty'">
            <small v-if="joint && !['sanctions', 'embargo', 'lift'].includes(option)">
              {{ tx('The other government has at least 138 game days to respond. Silence ends the talks.', 'Druhá vláda má na odpověď alespoň 138 herních dní. Bez odpovědi jednání skončí.') }}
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
            <small v-else-if="option === 'sanctions'">Restrict payments for 180 days. No new loans, investments or arms contracts between the two countries.</small>
            <small v-else-if="option === 'embargo'">Suspend industrial trade and arms contracts for 180 days. Essential civilian supplies remain exempt.</small>
            <small v-else-if="option === 'lift'">
              {{ tx('Lift your own sanctions and embargo. The other country’s restrictions still apply.',
                    'Zrušíte vlastní sankce a embargo. Omezení druhé země zůstanou v platnosti.') }}
            </small>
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
          <small v-if="war?.peaceMode">{{ tx('Current instruction', 'Platný pokyn') }} · {{ peaceLabel(war.peaceMode) }}</small>
          <small v-if="territorial">{{ option === 'cede'
            ? 'The occupying state receives sovereignty and taxes at the first accounting boundary after peace.'
            : option === 'civil' ? 'Civil administration changes at peace. Sovereignty and taxes stay with the current authorities.'
              : 'Peace restores control to the sovereign state.' }}</small>
        </template>
        <PeaceModeField
          v-if="action === 'war' || timing" v-model="peaceMode" v-model:limits="limits"
          :current="timing ? war?.peaceMode : null" :territorial="timing ? !!war?.aim?.region : ['territory','territories','historic','liberate','partition','annex'].includes(option)"
        />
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
        <div class="decision-review">
          <span v-if="action==='tax'">{{ topic(action) }} · {{ ratio(cabinet.finances.incomeTaxRate) }} → <b>{{ value }} %</b></span>
          <span v-if="action==='prioritize'">{{ chapter(cabinet.office.policy.priority) }} → <b>{{ chapter(target) }}</b></span>
          <span v-if="action==='budget'">{{ chapter(option) }} → <b>{{ chapter(target) }}</b></span>
          <span v-if="approval">{{ t('Political capital') }} · {{ cabinet.office.leader.capital }} → <b>{{ cabinet.office.leader.capital-(lobby?10:0) }}</b></span>
        </div>
        <div v-if="cost > 0" class="state-row">
          <span>{{ action === 'intelligence' ? 'Monthly allocation' : tx('Cost', 'Náklady') }}</span>
          <b>{{ decimal(cost) }} {{ t('million') }} {{ cabinet.currency ?? cabinet.state.monetary?.code ?? cabinet.state.partition?.currency }}</b>
        </div>
        <label v-if="approval" class="state-check">
          <input v-model="lobby" type="checkbox" :disabled="cabinet.office.leader.capital < 10">
          {{ 'Negotiate with undecided members' }} · {{ 'Political capital' }} −10
        </label>
        <div v-if="mustConfirm" class="panel-line">
          <b>{{ topic(action) }}</b>
          <span v-if="selected">{{ selected.label }}</span>
          <span v-if="region">{{ place(region) }}</span>
          <span>{{ term(law.authority) }} · {{ durationLabel(law.days,'day') }}</span>
        </div>
        <label v-if="mustConfirm" class="state-check">
          <input v-model="confirm" type="checkbox" required>
          <span v-if="action === 'war' && selected">
            {{ tx('I confirm the declaration of war against', 'Potvrzuji vyhlášení války proti zemi') }}
            <b>{{ selected.label }}</b> · {{ term(option) }}<template v-if="selecting"> · {{ warRegions.map(id => place(id)).join(', ') }}</template><template v-if="option === 'territory' && region"> · {{ place(region) }}</template>
            · {{ preparationLabel(preparation) }} · {{ peaceLabel(peaceMode) }}
          </span>
          <span v-else-if="timing && war">
            {{ tx('I confirm', 'Potvrzuji') }} · {{ place(war.sideA) }} / {{ place(war.sideB) }} · {{ peaceLabel(peaceMode) }}
          </span>
          <span v-else-if="action === 'treaty' && selected">
            {{ tx('I confirm', 'Potvrzuji') }} · <b>{{ selected.label }}</b> · {{ term(option) }}
            <template v-if="option === 'guarantee' && region"> · {{ place(region) }}</template>
          </span>
          <span v-else-if="action === 'minister' && ministry">
            {{ tx('Confirm replacement', 'Potvrzuji výměnu') }} · {{ ministry.name }} → {{ nominations?.find(p => p.id === option)?.name }}
          </span>
          <template v-else>I confirm this decision and its consequences.</template>
        </label>
        <div class="state-actions decision-send">
          <button v-if="editable.includes(action)" type="button" class="state-text" @click="saveDraft">{{ tx('Save draft','Uložit koncept') }}</button>
          <button type="submit" class="primary" :disabled="disable">{{ law.power === 'Decide' ? 'Issue instruction' : 'Submit proposal' }}</button>
          <small v-if="unchangedInstructions">{{ tx('These instructions are already in effect.', 'Tyto pokyny už platí.') }}</small>
          <button v-else-if="action === 'delegation'" type="button" class="state-text office-link" @click="policy = { ...cabinet.office.policy }">
            {{ tx('Discard changes', 'Zahodit změny') }}
          </button>
        </div>
      </fieldset>
    </form>
  </div>
</template>

<style scoped>
.campaign-regions {
  margin: 0;
  min-width: 0;
  max-height: 15rem;
  overflow: auto;
  border: 1px solid currentColor;
  padding: .5rem .75rem;
}
.campaign-regions label { min-height: 2rem; }
</style>
