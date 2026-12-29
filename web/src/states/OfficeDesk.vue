<script setup lang="ts">
import CountryField from '../CountryField.vue'
import { computed, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { amount, chapter, dated, formName, place, tx } from './catalog'
import { term, topic } from './actions'
import { explain } from './messages'
import { officeName, portfolio } from './offices'
import MinistryProposals from './MinistryProposals.vue'
import NationalOrder from './NationalOrder.vue'
import { chapters, problem, stateApi, type Appointment, type Career, type Decision, type Response as Receipt } from './model'

const props = defineProps<{ world: string; office: Appointment; career: Career }>()
const emit = defineEmits<{ working: [boolean]; updated: []; refresh: []; locate: [id: string] }>()
const action = ref('')
const target = ref('')
const option = ref('')
const value = ref(0)
const confirmed = ref(false)
const busy = ref(false)
const error = ref('')
const result = ref('')
const power = computed(() => props.office.powers.find(a => a.id === action.value))
const destinations = computed(() => props.office.portfolio?.chapters.length ? props.office.portfolio.chapters : chapters)
const country = computed(() => props.career.country.startsWith('PS-') ? props.office.name : place(props.career.country))
const targets = computed(() => [...props.office.countries].sort((a,b) => place(a).localeCompare(place(b))))
const choices = computed(() => {
  switch (action.value) {
    case 'war': return ['limited', 'contain']
    case 'peace': return ['week', 'fortnight', 'truce']
    case 'treaty': return ['sanctions', 'embargo', 'lift']
    case 'emergency': return props.office.portfolio?.emergency ? [props.office.portfolio.emergency] : ['food', 'power', 'services']
    case 'delegation': return ['territorial', 'collective', 'guard']
    default: return []
  }
})
function reset() {
  const office = props.office
  error.value = result.value = ''
  target.value = option.value = ''
  value.value = 0
  confirmed.value = false
  switch (action.value) {
    case 'tax': value.value = Math.round(office.incomeTaxRate * 100); break
    case 'budget':
      value.value = 1
      target.value = office.portfolio?.chapters[0] ?? 'Healthcare'
      option.value = target.value === 'Administration' ? 'Maintenance' : 'Administration'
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
watch(action, reset)
watch(() => props.office.powers, list => {
  if (!power.value) action.value = list.find(a => !a.obstacle)?.id ?? list[0]?.id ?? ''
}, { immediate: true })
watch([action, target, option, value], () => { confirmed.value = false })
const requiresConfirmation = computed(() => ['war', 'minister', 'treaty'].includes(action.value))
const incomplete = computed(() => {
  switch (action.value) {
    case 'war': case 'treaty': return !targets.value.includes(target.value)
    case 'peace': return !props.office.wars.some(w => w.id === target.value)
    case 'minister': return !option.value || !target.value
    case 'budget': return option.value === target.value || !option.value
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
  <div class="state-scroll office-desk">
    <div class="state-row">
      <div>
        <h3>{{ country }} · {{ officeName(office.role, office.form, office.title) }}</h3>
        <small>{{ formName(office.form) }} · {{ t(office.party) }} · {{ tx('In office since', 'Ve funkci od') }} {{ dated(office.since) }}</small>
      </div>
      <button type="button" class="state-text" @click="emit('locate', career.country)">{{ t('Show on map') }}</button>
    </div>
    <p>{{ portfolio(office.role) }}</p>
    <MinistryProposals v-if="office.role === 'executive'" :agenda="office.agenda" :busy="busy" @submit="submit" />
    <p v-else-if="office.executive" class="state-note">{{ tx('The head of government has 14 game days to approve submission. Otherwise the proposal expires.',
                                                             'Vedení vlády má na souhlas s předložením návrhu 14 herních dní. Bez souhlasu návrh vyprší.') }}</p>
    <div class="state-columns">
      <form class="office-order" @submit.prevent="submit()">
        <fieldset :disabled="busy">
          <label>{{ tx('Decision', 'Rozhodnutí') }}
            <select v-model="action" data-testid="office-action">
              <option v-for="p in office.powers" :key="p.id" :value="p.id">{{ topic(p.id) }}</option>
            </select>
          </label>
          <p v-if="power">
            {{ term(power.authority) }} <span v-if="power.approval">· {{ tx('Votes required', 'Potřebné hlasy') }} {{ power.approval.required }}/{{ power.approval.members }}
              <template v-if="power.approval.upperRequired"> · {{ power.approval.upperRequired }}/{{ power.approval.upperMembers }}</template>
            </span>
          </p>
          <p v-if="power?.obstacle" class="state-note">{{ explain(power.obstacle) }}</p>
          <p v-else-if="!power">{{ tx('No current authority.', 'Momentálně nemáte žádné pravomoci.') }}</p>
          <NationalOrder v-else-if="power.choices" :key="power.id" :law="power" :defence="office.defence" :busy="busy" @submit="submit" />
          <template v-else>
            <label v-if="action === 'tax'">{{ tx('Income tax', 'Daň z příjmů') }} (%) · {{ tx('Current', 'Nyní') }} {{ amount(office.incomeTaxRate * 100) }} %
              <input v-model.number="value" type="number" min="0" max="65" required>
            </label>
            <template v-if="action === 'budget' || action === 'prioritize'">
              <label v-if="action === 'budget'">{{ tx('Source chapter', 'Zdrojová kapitola') }}
                <select v-model="option"><option v-for="id in chapters" :key="id" :value="id" :disabled="id === target">{{ money(id) }}</option></select>
              </label>
              <label>{{ tx('Destination chapter', 'Cílová kapitola') }}
                <select v-model="target" :disabled="destinations.length === 1"><option v-for="id in destinations" :key="id" :value="id" :disabled="id === option">{{ money(id) }}</option></select>
              </label>
              <label v-if="action === 'budget'">{{ tx('Share of source', 'Podíl zdrojové kapitoly') }} (1–{{ office.portfolio?.transferLimit ?? 20 }} %)
                <input v-model.number="value" type="number" min="1" :max="office.portfolio?.transferLimit ?? 20" required>
              </label>
            </template>
            <template v-if="action === 'minister'">
              <label>{{ tx('Ministry', 'Resort') }}
                <select v-model="target"><option v-for="m in office.ministries" :key="m.office" :value="m.office">{{ t(m.office) }} · {{ t(m.party) }}</option></select>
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
                <select v-model="target" required><option disabled value="">—</option><option v-for="id in targets" :key="id" :value="id">{{ place(id) }}</option></select>
              </CountryField>
            </label>
            <label v-if="action === 'peace'">{{ tx('Conflict', 'Konflikt') }}
              <CountryField>
                <select v-model="target"><option v-for="war in office.wars" :key="war.id" :value="war.id" :data-country="war.opponent">{{ place(war.opponent) }}</option></select>
              </CountryField>
            </label>
            <label v-if="choices.length">{{ action === 'delegation' ? tx('Defence mandate', 'Mandát k obraně') : tx('Terms', 'Podmínky') }}
              <select v-model="option"><option v-for="id in choices" :key="id" :value="id">{{ term(id) }}</option></select>
            </label>
            <label v-if="requiresConfirmation" class="confirm-action">
              <input v-model="confirmed" type="checkbox" required> {{ tx('I confirm this decision', 'Potvrzuji toto rozhodnutí') }}
            </label>
            <button type="submit" class="primary" data-testid="office-submit" :disabled="incomplete || (requiresConfirmation && !confirmed)">
              {{ tx('Submit decision', 'Předložit rozhodnutí') }}
            </button>
          </template>
          <p v-if="error" class="state-error" role="alert">{{ explain(error) }}</p>
          <p v-if="result" class="state-note" role="status">{{ result }}</p>
        </fieldset>
      </form>
      <div>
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
        <small v-if="!office.agenda.length">{{ tx('No pending business.', 'Žádné nevyřízené návrhy.') }}</small>
        <div v-for="m in office.agenda" :key="m.id + m.action" class="state-row">
          <span>{{ topic(m.action) }} {{ m.value ? '· ' + m.value : '' }} · {{ term(m.stage) }}
            <small v-if="m.action === 'budget'">{{ chapter(m.option!) }} → {{ chapter(m.target!) }}</small>
          </span>
          <div v-if="m.stage === 'assent' && office.role === 'executive'" class="state-actions">
            <button
              v-for="opt in ['sign', 'return']" :key="opt" type="button" :disabled="busy"
              @click="submit({ action: 'assent', target: m.id, option: opt, confirm: true })"
            >{{ opt === 'sign' ? tx('Sign', 'Podepsat') : tx('Return', 'Vrátit') }}</button>
          </div>
        </div>
        <h4>{{ tx('Cabinet', 'Vláda') }}</h4>
        <dl class="office-members">
          <div><dt>{{ officeName('executive', office.form, office.title) }}</dt><dd>{{ office.executive ? tx('Player', 'Hráč') : tx('Simulation', 'Simulace') }}</dd></div>
          <div v-for="m in office.ministries" :key="m.office">
            <dt>{{ t(m.office) }}</dt><dd>{{ t(m.party) }} · {{ m.occupied ? tx('Player', 'Hráč') : tx('Simulation', 'Simulace') }}</dd>
          </div>
        </dl>
        <h4>{{ tx('Recent decisions', 'Poslední rozhodnutí') }}</h4>
        <p v-for="(m,i) in office.minutes" :key="i">
          {{ dated(m.on) }} · {{ topic(m.action) }} · {{ term(m.result) }}
          <small v-if="m.result === 'failed' || m.result === 'rejected'">{{ term(m.reason) }}</small>
        </p>
      </div>
    </div>
  </div>
</template>

<style scoped>
.office-order { padding: 18px; border: 1px solid var(--line); border-radius: 6px; background: var(--raised); align-self: start }
.office-order label { margin-bottom: 12px }
.office-order label.confirm-action { display: flex; align-items: center }
.office-order button { margin-top: 8px; width: 100% }
.office-members > div { display: flex; justify-content: space-between; gap: 12px; padding: 6px 0; border-bottom: 1px solid var(--line) }
.office-members dd { text-align: right }
</style>
