<script setup lang="ts">
import WarCouncil from './WarCouncil.vue'
import CountryField from '../CountryField.vue'
import { computed, nextTick, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { amount, chapter, dated, formName, place, tx } from './catalog'
import { decisionReason, peaceLabel, preparationLabel, term, topic } from './actions'
import { explain } from './messages'
import { officeName, portfolio } from './offices'
import AgendaMotion from './AgendaMotion.vue'
import NationalOrder from './NationalOrder.vue'
import { flagAsset } from '../map-assets'
import { displayCountry } from '../observer/preferences'
import { durationLabel } from '../format'
import { groupPowers } from './powers'
import { funded, validTransfer } from './transfers'
import BudgetTransfer from './BudgetTransfer.vue'
import BudgetLedger from './BudgetLedger.vue'
import DecisionValue from './DecisionValue.vue'
import OfficeIcon from './OfficeIcon.vue'
import PartnerOpinions from './PartnerOpinions.vue'
import PreparationField from './PreparationField.vue'
import PeaceModeField from './PeaceModeField.vue'
import VoteThreshold from './VoteThreshold.vue'
import { chapters, problem, stateApi, type Appointment, type Career, type Decision, type PeaceMode, type PreparationMode, type Response as Receipt } from './model'

const props = defineProps<{ world: string; office: Appointment; career: Career; today: string }>()
const emit = defineEmits<{ working: [boolean]; updated: []; refresh: []; locate: [id: string] }>()
const action = ref('')
const target = ref('')
const option = ref('')
const limits = ref<import('./model').CampaignLimits>()
const preparation = ref<PreparationMode>('automatic')
const peaceMode = ref<PeaceMode>('automatic')
const value = ref(0)
const confirmed = ref(false)
const busy = ref(false)
const error = ref('')
const result = ref('')
const power = computed(() => props.office.powers.find(a => a.id === action.value))
const destinations = computed(() => props.office.portfolio?.chapters.length ? props.office.portfolio.chapters : chapters)
const country = computed(() => props.career.country.startsWith('PS-') ? props.office.name :
  displayCountry({ id: props.career.country, name: props.office.name }))
const groups = computed(() => groupPowers(props.office.powers))
const agenda = computed(() => [...props.office.agenda].sort((a,b) => a.review.localeCompare(b.review)))
const countersign = computed(() => props.office.role !== 'executive' && props.office.executive)
const targets = computed(() => [...props.office.countries].sort((a,b) => place(a).localeCompare(place(b))))
const restrictions = computed(() => props.office.restrictions?.filter(r => r.partner === target.value) ?? [])
const choices = computed(() => {
  switch (action.value) {
    case 'war': return ['limited', 'contain']
    case 'peace': return ['week', 'fortnight', 'truce']
    case 'treaty': return ['sanctions', 'embargo', 'lift'].filter(kind =>
      kind === 'lift' ? restrictions.value.length > 0 : !restrictions.value.some(r => r.kind === kind))
    case 'emergency': return props.office.portfolio?.emergency ? [props.office.portfolio.emergency] : ['food', 'power', 'services']
    case 'delegation': return ['territorial', 'collective', 'guard']
    default: return []
  }
})
function reset() {
  const office = props.office
  error.value = result.value = ''
  target.value = option.value = ''
  preparation.value = 'automatic'
  peaceMode.value = 'automatic'
  limits.value = undefined
  value.value = 0
  confirmed.value = false
  switch (action.value) {
    case 'tax': value.value = Math.round(office.incomeTaxRate * 100); break
    case 'budget':
      value.value = 1
      target.value = office.portfolio?.chapters[0] ?? 'Healthcare'
      option.value = funded(office.chapters).find(l => l.id !== target.value)?.id ?? ''
      break
    case 'prioritize': target.value = office.portfolio?.chapters[0] ?? office.policy.priority; break
    case 'minister':
      target.value = office.ministries[0]?.office ?? ''
      option.value = office.parties[0]?.id ?? ''
      break
    case 'emergency': value.value = 1; break
    case 'delegation': option.value = office.policy.defence; break
    case 'peace': target.value = office.wars[0]?.id ?? ''; break
    case 'intelligence': value.value = 10; break
  }
  if (!option.value) option.value = choices.value[0] ?? ''
}
const orderForm = ref<HTMLFormElement>()
const levy = ref('')
watch([action, () => props.office.mandate], () => { levy.value = ''; reset() })
async function fromLedger(id: string, context?: string) {
  if (busy.value) return
  action.value = id
  await nextTick()
  if (id === 'levy') levy.value = context ?? ''
  if (id === 'budget' && context && destinations.value.includes(context)) {
    target.value = context
    if (option.value === context) option.value = funded(props.office.chapters).find(l => l.id !== context)?.id ?? ''
  }
  orderForm.value?.scrollIntoView({ block: 'nearest' })
  orderForm.value?.querySelector('select')?.focus({ preventScroll: true })
}
watch(() => props.office.powers, list => {
  if (!power.value) action.value = list.find(a => !a.obstacle)?.id ?? list[0]?.id ?? ''
}, { immediate: true })
watch(choices, options => {
  if (action.value === 'treaty' && !options.includes(option.value)) option.value = options[0] ?? ''
})
watch(limits, () => { confirmed.value = false }, { deep: true })
watch([action, target, option, value, preparation, peaceMode], () => { confirmed.value = false })
const requiresConfirmation = computed(() => ['war', 'minister', 'treaty'].includes(action.value))
const incomplete = computed(() => {
  switch (action.value) {
    case 'tax': return !Number.isInteger(value.value) || value.value < 0 || value.value > 65 ||
      Math.abs(value.value - 100 * props.office.incomeTaxRate) < .005
    case 'war': case 'treaty': return !targets.value.includes(target.value) || !choices.value.includes(option.value)
    case 'peace': return !props.office.wars.some(w => w.id === target.value)
    case 'minister': return !option.value || !target.value
    case 'budget': return !validTransfer(props.office.chapters, { source: option.value, destination: target.value, share: value.value },
      destinations.value, props.office.portfolio?.transferLimit ?? 20)
    default: return false
  }
})
function money(id: string) {
  const line = props.office.chapters?.find(c => c.id === id)
  return chapter(id) + (line ? ' · ' + amount(line.total) : '')
}
async function submit(input?: Decision) {
  if (!input && power.value?.choices) return
  if (busy.value || (!input && (!power.value || power.value.obstacle || incomplete.value ||
      (requiresConfirmation.value && !confirmed.value)))) return
  const { seat, country: stateId, branch } = props.career
  const decision = input ?? (action.value === 'delegation'
    ? { action: action.value, policy: { ...props.office.policy, defence: option.value } }
    : { action: action.value, target: target.value || undefined, option: option.value || undefined,
      limits: action.value === 'war' ? limits.value : undefined,
      preparation: action.value === 'war' ? preparation.value : undefined,
      peaceMode: action.value === 'war' ? peaceMode.value : undefined,
      value: value.value, confirm: confirmed.value })
  busy.value = true
  emit('working', true)
  error.value = result.value = ''
  try {
    const receipt = await stateApi<Receipt>(props.world, 'orders', {
      ...decision, id: crypto.randomUUID(), seat, branch, stateId, mandate: props.office.mandate,
    })
    result.value = topic(receipt.action) + ' · ' + term(receipt.result) + ' · ' + dated(receipt.submitted)
    confirmed.value = false
    emit('updated')
  } catch (reason) { error.value = problem(reason); emit('refresh') }
  finally { busy.value = false; emit('working', false) }
}
</script>

<template>
  <div class="state-scroll office-desk office-page">
    <div class="minister-heading">
      <svg v-if="office.flagId" viewBox="0 0 640 480" width="56" height="42" aria-hidden="true">
        <use :href="flagAsset(office.flagId)" width="100%" height="100%" />
      </svg>
      <OfficeIcon v-else name="office" />
      <div>
        <h3>{{ country }} · {{ officeName(office.role, office.form, office.title) }}</h3>
        <small>{{ formName(office.form) }} · {{ t(office.party) }} · {{ tx('In office since', 'Ve funkci od') }} {{ dated(office.since) }}</small>
      </div>
      <button type="button" class="state-text office-link" @click="emit('locate', career.country)">
        <OfficeIcon name="pin" />{{ t('Show on map') }}
      </button>
    </div>
    <WarCouncil v-if="office.council" :council="office.council" :powers="office.powers" :busy="busy" @decide="fromLedger" />
    <div class="office-layout">
      <form ref="orderForm" class="office-order" @submit.prevent="submit()">
        <h3>{{ tx('New decision', 'Nové rozhodnutí') }}</h3>
        <p>{{ portfolio(office.role) }}</p>
        <fieldset :disabled="busy">
          <label>{{ tx('Decision', 'Rozhodnutí') }}
            <select v-model="action" data-testid="office-action">
              <optgroup v-for="group in groups" :key="group.id" :label="group.title">
                <option v-for="p in group.items" :key="p.id" :value="p.id">{{ topic(p.id) }}</option>
              </optgroup>
            </select>
          </label>
          <div v-if="power" class="decision-process">
            <span v-if="countersign"><OfficeIcon name="actions" />{{ tx('Cabinet approval', 'Souhlas vedení vlády') }}</span>
            <span><OfficeIcon name="office" />{{ term(power.authority) }}</span>
            <span><OfficeIcon name="clock" />{{ 'Time to decision' }} {{ durationLabel(power.days, 'day') }}</span>
          </div>
          <VoteThreshold v-if="power?.approval" :rule="power.approval" />
          <small v-if="countersign" class="minister-expiry">
            {{ tx('The head of government must approve the proposal by the deadline in the joint agenda.',
                  'Vedení vlády musí návrh schválit do termínu uvedeného ve společném programu.') }}
          </small>
          <p v-if="power?.obstacle" class="state-note">{{ explain(power.obstacle) }}</p>
          <p v-else-if="!power">{{ tx('No current authority.', 'Momentálně nemáte žádné pravomoci.') }}</p>
          <NationalOrder v-else-if="power.choices" :key="power.id" :law="power" :initial-option="levy" :defence="office.defence" :busy="busy" @submit="submit" />
          <template v-else>
            <DecisionValue
              v-if="action === 'tax'" v-model="value" :min="0" :max="65" :current="100 * office.incomeTaxRate"
              :label="tx('Personal income tax rate', 'Sazba daně z příjmů fyzických osob')"
            />
            <BudgetTransfer
              v-if="action === 'budget'" v-model:source="option" v-model:destination="target" v-model:share="value"
              :lines="office.chapters" :destinations="destinations" :limit="office.portfolio?.transferLimit ?? 20" :currency="office.currency"
            />
            <label v-if="action === 'prioritize'">{{ tx('Priority chapter', 'Prioritní kapitola') }}
              <select v-model="target" :disabled="destinations.length === 1">
                <option v-for="id in destinations" :key="id" :value="id">{{ money(id) }}</option>
              </select>
            </label>
            <template v-if="action === 'minister'">
              <label>{{ tx('Ministry', 'Resort') }}
                <select v-model="target"><option v-for="m in office.ministries" :key="m.office" :value="m.office">{{ officeName(m.office, office.form, office.title) }} · {{ t(m.party) }}</option></select>
              </label>
              <label>{{ tx('Incoming party', 'Strana nového ministra') }}
                <select v-model="option"><option v-for="p in office.parties" :key="p.id" :value="p.id">{{ p.name }}</option></select>
              </label>
              <small>{{ tx('Replacement ends the current minister’s career.', 'Výměnou skončí kariéra dosavadního ministra.') }}</small>
            </template>
            <label v-if="action === 'emergency'">{{ tx('Monthly spending share', 'Podíl měsíčních výdajů') }} (1–{{ office.portfolio?.reliefLimit ?? 5 }} %)
              <input v-model.number="value" type="number" min="1" :max="office.portfolio?.reliefLimit ?? 5" required>
            </label>
            <label v-if="action === 'intelligence'">{{ tx('Share of monthly spending', 'Podíl měsíčních výdajů') }}
              <select v-model.number="value"><option v-for="n in (office.role === 'executive' ? [0, 10, 25, 50] : [0, 10, 25])" :key="n" :value="n">{{ n / 100 }} %</option></select>
            </label>
            <label v-if="action === 'war' || action === 'treaty'">{{ tx('Country', 'Stát') }}
              <CountryField>
                <select v-model="target" :aria-label="tx('Country', 'Stát')" required><option disabled value="">—</option><option v-for="id in targets" :key="id" :value="id">{{ place(id) }}</option></select>
              </CountryField>
            </label>
            <label v-if="action === 'peace'">{{ tx('Conflict', 'Konflikt') }}
              <CountryField>
                <select v-model="target" :aria-label="tx('Conflict', 'Konflikt')"><option v-for="war in office.wars" :key="war.id" :value="war.id" :data-country="war.opponent">{{ place(war.opponent) }}</option></select>
              </CountryField>
            </label>
            <label v-if="choices.length">{{ action === 'delegation' ? tx('Defence mandate', 'Mandát k obraně') : tx('Terms', 'Podmínky') }}
              <select v-model="option"><option v-for="id in choices" :key="id" :value="id">{{ term(id) }}</option></select>
            </label>
            <PreparationField v-if="action === 'war'" v-model="preparation" />
            <PeaceModeField v-if="action === 'war'" v-model="peaceMode" v-model:limits="limits" />
            <template v-if="action === 'treaty'">
              <PartnerOpinions v-if="office.opinions?.[target]" :opinion="office.opinions[target]!" />
              <small v-for="r in restrictions" :key="r.kind">
                {{ term(r.kind) }}<template v-if="r.expires"> · {{ tx('Expires', 'Vyprší') }} {{ dated(r.expires) }}</template>
              </small>
              <small v-if="option === 'sanctions'">Restrict payments for 180 days. No new loans, investments or arms contracts between the two countries.</small>
              <small v-if="option === 'embargo'">Suspend industrial trade and arms contracts for 180 days. Essential civilian supplies remain exempt.</small>
              <small v-if="option === 'lift'">{{ tx('Other countries’ restrictions remain in force.', 'Omezení ostatních zemí zůstanou v platnosti.') }}</small>
            </template>
            <label v-if="requiresConfirmation" class="confirm-action">
              <input v-model="confirmed" type="checkbox" required>
              <span v-if="(action === 'treaty' || action === 'war') && target">
                {{ tx('I confirm', 'Potvrzuji') }} · <b>{{ place(target) }}</b> · {{ term(option) }}
                <template v-if="action === 'war'"> · {{ preparationLabel(preparation) }} · {{ peaceLabel(peaceMode) }}</template>
              </span>
              <span v-else>{{ tx('I confirm this decision', 'Potvrzuji toto rozhodnutí') }}</span>
            </label>
            <button type="submit" class="primary" data-testid="office-submit" :disabled="incomplete || (requiresConfirmation && !confirmed)">
              {{ tx('Submit decision', 'Předložit rozhodnutí') }}
            </button>
          </template>
          <p v-if="error" class="state-error" role="alert">{{ explain(error) }}</p>
          <p v-if="result" class="state-note" role="status">{{ result }}</p>
        </fieldset>
      </form>
      <aside class="office-brief">
        <h3>{{ tx('Joint agenda', 'Společný program vlády') }}</h3>
        <div v-for="offer in office.truces" :key="offer.id" class="state-row">
          <span>{{ place(offer.country) }} · {{ term(offer.clause) }}
            <small>{{ tx('Expires', 'Vyprší') }} {{ dated(offer.expires) }}</small>
          </span>
          <button
            type="button" :disabled="busy || office.agenda.some(m => m.action === 'peace')"
            @click="submit({ action: 'peace', target: offer.dispute, option: offer.clause, confirm: true, talks: { offer: offer.id, response: 'accept' } })"
          >
            {{ tx('Submit for approval', 'Předložit ke schválení') }}
          </button>
        </div>
        <small v-if="!office.agenda.length && !office.truces.length">{{ tx('No pending business.', 'Žádné nevyřízené návrhy.') }}</small>
        <AgendaMotion
          v-for="m in agenda" :key="m.action + m.id" :m="m" :appointment="office" :currency="office.currency" :active="office.role === 'executive'" :today="today" :busy="busy"
          :opponent="office.wars.find(w => w.id === m.target)?.opponent" @submit="submit"
        />
        <details v-if="office.settlement" class="ministry-settlement">
          <summary>{{ tx('Budget and monthly accounts', 'Rozpočet a měsíční uzávěrky') }}</summary>
          <BudgetLedger
            compact :lines="office.chapters" :settlement="office.settlement" :currency="office.currency"
            :powers="office.powers" @decide="fromLedger"
          />
        </details>
        <h4 class="office-rule">{{ tx('Recent decisions', 'Poslední rozhodnutí') }}</h4>
        <small v-if="!office.minutes.length">No decisions recorded.</small>
        <p v-for="(m,i) in office.minutes" :key="i">
          {{ dated(m.on) }} · {{ topic(m.action) }} · {{ term(m.result) }}
          <small v-if="['failed', 'rejected', 'expired', 'cancelled'].includes(m.result)">{{ decisionReason(m) }}</small>
        </p>
        <h4 class="office-rule">{{ tx('Cabinet', 'Vláda') }}</h4>
        <dl class="office-ledger office-members">
          <div><dt>{{ officeName('executive', office.form, office.title) }}</dt><dd>{{ office.executive ? tx('Player', 'Hráč') : tx('Simulation', 'Simulace') }}</dd></div>
          <div v-for="m in office.ministries" :key="m.office" :class="{ incumbent: m.office === office.role }">
            <dt>{{ officeName(m.office, office.form, office.title) }}</dt><dd>{{ t(m.party) }} · {{ m.occupied ? tx('Player', 'Hráč') : tx('Simulation', 'Simulace') }}</dd>
          </div>
        </dl>
      </aside>
    </div>
  </div>
</template>

<style scoped>
.ministry-settlement summary { font-weight: 700; cursor: pointer; color: var(--office-blue); padding-block: .8em }
.minister-heading { display: flex; align-items: center; gap: .8em; padding-bottom: 18px; margin-bottom: 20px; border-bottom: 1px solid var(--line) }
.minister-heading > svg { flex: none; width: 52px; height: auto }
.minister-heading > .office-icon { color: var(--gold); width: 42px }
.minister-heading button { margin-left: auto }
.office-order { min-width: 0 }
.office-order fieldset > label { margin-bottom: 14px }
.office-order label.confirm-action { display: flex; align-items: center }
.office-order button[type=submit] { margin-top: 6px }
.office-order .minister-expiry { margin: 0 0 18px; padding-left: 12px; border-left: 2px solid var(--gold) }
.office-members .incumbent dt, .office-members .incumbent dd { color: var(--mint); font-weight: 650 }
@container office-page (max-width: 560px) {
  .minister-heading { flex-wrap: wrap; gap: .45em .8em; padding-bottom: 8px; margin-bottom: 14px }
  .minister-heading > div { flex: 1 1 70% }
  .minister-heading button { margin-left: 0 }
  .office-order button[type=submit] { width: 100%; min-height: 42px }
}
</style>
