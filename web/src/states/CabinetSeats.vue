<script setup lang="ts">
import CountryField from '../CountryField.vue'
import { computed, nextTick, onMounted, ref, shallowRef, watch } from 'vue'
import { t, creditUnit } from '../observer/locale'
import { amount, formName, place, powerName, powersOf, role, tx } from './catalog'
import { consequence, eventName, riskName } from './transitions'
import { explain } from './messages'
import { stateApi, problem, type Form, type Mine } from './model'
import { officeName, portfolio } from './offices'

type Job = { role: string; party: string; credits: number; percent: number; occupied: boolean }
type Route = { id: string; premium: number; forms: { id: string; premium: number; risk: string }[] }
type Country = { country: string; name: string; title: string; term: number; form: string; regions: number; credits: number; offices: Job[]; transitions: Route[] }
type Offers = { branchId: string; version: number; countries: Country[]; forms: Pick<Form, 'id' | 'name' | 'role' | 'powers' | 'authority' | 'limit' | 'mandate'>[] }
const props = defineProps<{ world: string; mine: Mine; country: string; paused: boolean }>()
const emit = defineEmits<{ working: [boolean]; updated: []; refresh: [] }>()
const offers = shallowRef<Offers>()
const selected = ref(props.country)
const step = ref(0)
const body = ref<HTMLElement>()
const choice = ref('')
const mode = ref('keep')
const event = ref('')
const regime = ref('')
const confirmed = ref(false)
const error = ref('')
const busy = ref(false)
const queued = ref(false)
const loading = ref(false)
const label = (c: Country) => c.country.startsWith('PS-') ? c.name : place(c.country)
const countries = computed(() => [...offers.value?.countries ?? []].sort((a, b) => label(a).localeCompare(label(b))))
const current = computed(() => countries.value.find(c => c.country === selected.value))
const job = computed(() => current.value?.offices.find(o => o.role === choice.value))
const executive = computed(() => current.value?.offices.find(o => o.role === 'executive'))
const available = computed(() => current.value?.offices.filter(o => !o.occupied) ?? [])
const steps = computed(() => [
  tx('Country', 'Stát'), tx('Office', 'Funkce'),
  ...(!job.value || job.value.role === 'executive' ? [tx('Regime', 'Režim')] : []),
  tx('Review', 'Kontrola'),
])
const review = computed(() => step.value === steps.value.length - 1)
const change = computed(() => job.value?.role === 'executive' && mode.value === 'change')
const route = computed(() => change.value ? current.value?.transitions.find(r => r.id === event.value) : undefined)
const variant = computed(() => route.value?.forms.find(f => f.id === regime.value))
const model = computed(() => offers.value?.forms.find(f => f.id === (change.value ? variant.value?.id : current.value?.form)))
const total = computed(() => (job.value?.credits ?? 0) + (route.value?.premium ?? 0) + (variant.value?.premium ?? 0))
const ready = computed(() => step.value === 0 ? available.value.length > 0 :
  !!job.value && !job.value.occupied && (step.value === 1 || !change.value || !!variant.value))
const waiting = computed(() => props.mine.career?.ready === false)
const disabled = computed(() => !review.value || !ready.value || waiting.value || !props.mine.enabled ||
  props.paused || busy.value || loading.value || total.value > props.mine.credits || change.value && !confirmed.value)
function go(index: number) {
  if (busy.value || loading.value || index < 0 || index >= steps.value.length || (index > step.value && !ready.value)) return
  step.value = index
  confirmed.value = false
  void nextTick(() => {
    body.value?.scrollTo(0, 0)
    body.value?.focus({ preventScroll: true })
  })
}
async function load() {
  loading.value = true
  step.value = 0
  choice.value = ''
  try {
    const result = await stateApi<Offers>(props.world, 'offices')
    if (result.branchId !== props.mine.branchId) { emit('refresh'); return }
    offers.value = result
    if (!current.value) selected.value = countries.value[0]?.country ?? ''
  } catch (reason) { error.value = problem(reason) }
  finally { loading.value = false }
}
onMounted(load)
watch(selected, () => { choice.value = ''; step.value = 0 })
watch(choice, () => { mode.value = 'keep'; event.value = ''; regime.value = ''; confirmed.value = false })
watch(mode, () => { confirmed.value = false })
watch(event, () => { regime.value = ''; confirmed.value = false })
watch(regime, () => { confirmed.value = false })
watch(() => props.mine.revision, () => { if (!busy.value && !choice.value && !loading.value) void load() })
async function purchase() {
  const c = current.value, o = job.value
  if (!o || !c || !offers.value || disabled.value) return
  busy.value = true
  emit('working', true)
  error.value = ''
  try {
    await stateApi(props.world, 'appoint', {
      id: crypto.randomUUID(), branch: offers.value.branchId, version: offers.value.version,
      country: c.country, term: c.term, form: c.form, party: o.party, role: o.role, credits: total.value,
      transition: route.value?.id, newForm: variant.value?.id,
    }, undefined, () => { queued.value = true })
    emit('updated')
  } catch (reason) {
    error.value = problem(reason)
    emit('refresh')
    await load()
  } finally { busy.value = queued.value = false; emit('working', false) }
}
</script>

<template>
  <div class="state-main">
    <nav class="state-tabs state-steps" :aria-label="tx('Steps to take office', 'Kroky nástupu do funkce')">
      <button
        v-for="(name, i) of steps" :key="name" type="button" :aria-current="i === step ? 'step' : undefined"
        :disabled="busy || loading || i > step" :aria-label="name" @click="i < step && go(i)"
      ><span>{{ i + 1 }}</span>{{ name }}</button>
    </nav>
    <div ref="body" class="state-scroll" tabindex="-1" :aria-label="steps[step]">
      <p v-if="error" class="state-error" role="alert">{{ explain(error) }}</p>
      <div v-if="!current" class="state-empty">
        <p v-if="!error">{{ loading ? t('Loading data…') : tx('No offices available. In a new game cabinets are formed at the first monthly close.', 'Zatím není dostupná žádná funkce. V nové hře se kabinety sestaví při první měsíční uzávěrce.') }}</p>
        <button type="button" :disabled="loading || busy" @click="error = ''; load()">{{ t('Refresh') }}</button>
      </div>
      <div v-else-if="step === 0" class="state-columns">
        <section class="state-detail">
          <h3>{{ tx('Where will you govern?', 'Kde chcete vládnout?') }}</h3>
          <label>{{ tx('Country', 'Stát') }}
            <CountryField>
              <select v-model="selected" :aria-label="tx('Country', 'Stát')" data-testid="office-country" :disabled="busy || loading">
                <option v-for="c in countries" :key="c.country" :value="c.country">{{ label(c) }}</option>
              </select>
            </CountryField>
          </label>
          <small class="search-hint">{{ tx('Search by country name or code.', 'V seznamu můžete hledat podle názvu nebo kódu země.') }}</small>
          <dl class="state-facts">
            <div><dt>{{ tx('Current regime', 'Současný režim') }}</dt><dd>{{ formName(current.form) }}</dd></div>
            <div><dt>{{ tx('Regions', 'Regiony') }}</dt><dd>{{ current.regions }}</dd></div>
            <div><dt>{{ tx('Vacant offices', 'Volné funkce') }}</dt><dd>{{ available.length }} / {{ current.offices.length }}</dd></div>
          </dl>
          <button type="button" class="state-text" :disabled="loading || busy" @click="error = ''; load()">{{ tx('Refresh offers', 'Obnovit nabídku') }}</button>
        </section>
        <section class="state-detail">
          <h3>{{ tx('Take over government', 'Převzít vládu celé země') }}</h3>
          <p v-if="executive">
            {{ officeName(executive.role, current.form, current.title) }} · {{ t(executive.party) }} ·
            <strong>{{ executive.occupied ? tx('Occupied', 'Obsazeno') : amount(current.credits) + ' ' + creditUnit(current.credits) }}</strong>
          </p>
          <p>{{ tx('Lead the cabinet under the current regime or choose a new regime and the event that brings it to power.',
                   'Můžete vést vládu se současným režimem nebo vybrat nový režim a událost, která k němu povede.') }}</p>
          <h4>{{ tx('Lead a ministry', 'Vést ministerstvo') }}</h4>
          <p>{{ tx('Compare the powers and prices of individual offices in the next step. Other players can serve in the same cabinet.',
                   'V dalším kroku porovnáte pravomoci a ceny jednotlivých funkcí. Ve stejné vládě mohou působit i další hráči.') }}</p>
          <p class="state-note">{{ available.length ? tx('The country retains its treaties, public finances and ongoing wars.',
                                                         'Státu zůstanou platné smlouvy, veřejné finance i probíhající války.') : tx('All offices are occupied.', 'Všechny funkce jsou obsazené.') }}</p>
        </section>
      </div>
      <div v-else-if="step === 1" class="state-columns state-choice">
        <div class="state-list-side">
          <h3>{{ label(current) }} · {{ tx('Office', 'Funkce') }}</h3>
          <div class="state-options">
            <button
              v-for="o in current.offices" :key="o.role" type="button" :data-office="o.role" class="state-option"
              :aria-pressed="choice === o.role" :disabled="busy || o.occupied" @click="choice = o.role"
            >
              <span>
                <small v-if="o.role === 'executive'">{{ tx('Take over government', 'Převzít vládu celé země') }}</small>
                <b>{{ officeName(o.role, current.form, current.title) }}</b>
                <small>{{ t(o.party) }}</small>
              </span>
              <small v-if="o.occupied">{{ tx('Occupied', 'Obsazeno') }}</small>
              <small v-else><strong>{{ amount(o.credits) }} {{ creditUnit(o.credits) }}</strong><br>{{ o.percent }} %</small>
            </button>
          </div>
        </div>
        <section class="state-detail">
          <h3>{{ job ? officeName(job.role, current.form, current.title) : tx('Choose an office', 'Vyberte funkci') }}</h3>
          <template v-if="job">
            <small>{{ t(job.party) }} · {{ formName(current.form) }}</small>
            <p>{{ portfolio(job.role) }}</p>
            <p v-if="job.role === 'executive'" class="state-note">{{ tx('In the next step you can keep the current regime or change it.',
                                                                        'V dalším kroku můžete zachovat současný režim nebo ho změnit.') }}</p>
            <p v-else class="state-note">{{ tx('When a player leads the government, ministerial proposals need their approval. Transfer limits are shares of the source chapter.',
                                               'Pokud vládu vede hráč, návrhy ministrů vyžadují jeho souhlas. Limity přesunů se počítají ze zdrojové kapitoly.') }}</p>
          </template>
          <p>{{ tx('Each price reflects the powers of the office. The percentage is its share of the price of taking over the entire government.',
                   'Cena vychází z rozsahu pravomocí. Procenta udávají podíl z ceny za převzetí celé vlády.') }}</p>
        </section>
      </div>
      <div v-else-if="!review" class="transition state-columns">
        <section class="state-detail">
          <h3>{{ label(current) }} · {{ formName(current.form) }}</h3>
          <div class="state-actions">
            <button type="button" :aria-pressed="!change" data-testid="keep-regime" @click="mode = 'keep'">
              {{ tx('Keep current regime', 'Zachovat současný režim') }}
            </button>
            <button type="button" :disabled="!current.transitions.length" :aria-pressed="change" data-testid="change-regime" @click="mode = 'change'">
              {{ tx('Change regime', 'Změnit režim') }}
            </button>
          </div>
          <p v-if="!change">{{ tx('The constitution and the current term remain in force. There is no transition fee.',
                                  'Ústava i současné funkční období zůstanou v platnosti. Za změnu režimu nic nepřiplácíte.') }}</p>
          <p v-if="!current.transitions.length" class="state-note">
            {{ current.offices.some(j => j.occupied) ? tx('Another player holds office here. A purchase cannot remove them.', 'Ve vládě už je jiný hráč. Nákupem ho nelze odvolat.') :
              tx('No transition is currently available.', 'Podmínky pro změnu režimu teď nejsou splněny.') }}
          </p>
          <template v-if="change">
            <label>{{ tx('Event', 'Událost') }}
              <select v-model="event" data-testid="transition-event">
                <option disabled value="">{{ tx('Select an event', 'Vyberte událost') }}</option>
                <option v-for="r in current.transitions" :key="r.id" :value="r.id">{{ eventName(r.id) }} · +{{ amount(r.premium) }}</option>
              </select>
            </label>
            <label>{{ tx('New regime', 'Nový režim') }}
              <select v-model="regime" :disabled="!route" data-testid="transition-form">
                <option disabled value="">{{ tx('Select a regime', 'Vyberte režim') }}</option>
                <option v-for="f in route?.forms" :key="f.id" :value="f.id">{{ formName(f.id) }} · +{{ amount(f.premium) }}</option>
              </select>
            </label>
            <p v-if="route">{{ consequence(route.id) }}</p>
          </template>
        </section>
        <section v-if="model" class="state-detail">
          <h3>{{ formName(model.id) }} · {{ role(model) }}</h3>
          <p v-if="variant" class="state-note">
            {{ tx('Risk of unrest in the first 90 days', 'Riziko nepokojů v prvních 90 dnech') }} · <b>{{ riskName(variant.risk) }}</b>
          </p>
          <p>{{ powersOf(model).join(' ') }}</p>
          <dl class="state-facts">
            <div v-for="(power, key) in model.powers" :key="key"><dt>{{ powerName(String(key)) }}</dt><dd>{{ powerName(power) }}</dd></div>
          </dl>
        </section>
      </div>
      <div v-else-if="job" class="state-columns">
        <section class="state-detail">
          <h3>{{ label(current) }} · {{ change && model ? role(model) : officeName(job.role, current.form, current.title) }}</h3>
          <p>{{ formName(current.form) }}<template v-if="variant"> → {{ formName(variant.id) }}</template></p>
          <p v-if="!change">{{ t(job.party) }}</p>
          <p>{{ change && model ? powersOf(model).join(' ') : portfolio(job.role) }}</p>
          <div v-if="route && variant" class="state-note">
            <b>{{ eventName(route.id) }} · {{ tx('Risk of unrest in the first 90 days', 'Riziko nepokojů v prvních 90 dnech') }} · {{ riskName(variant.risk) }}</b>
            <p>{{ consequence(route.id) }}</p>
            <label v-if="!waiting" class="state-check">
              <input v-model="confirmed" type="checkbox" :disabled="busy" data-testid="confirm-transition">
              {{ tx('I confirm the immediate change of regime and accept the risks.', 'Potvrzuji okamžitou změnu režimu a přijímám rizika.') }}
            </label>
          </div>
        </section>
        <section class="state-detail">
          <h3>{{ tx('Price in credits', 'Cena v kreditech') }}</h3>
          <dl class="state-facts">
            <div><dt>{{ tx('Office', 'Funkce') }}</dt><dd>{{ amount(job.credits) }}</dd></div>
            <div v-if="route"><dt>{{ eventName(route.id) }}</dt><dd>+{{ amount(route.premium) }}</dd></div>
            <div v-if="variant"><dt>{{ formName(variant.id) }}</dt><dd>+{{ amount(variant.premium) }}</dd></div>
            <div><dt>{{ tx('Total', 'Celkem') }}</dt><dd><strong>{{ amount(total) }}</strong></dd></div>
            <div v-if="total > mine.credits" class="state-negative"><dt>{{ tx('Missing credits', 'Chybějící kredity') }}</dt><dd>{{ amount(total - mine.credits) }}</dd></div>
            <div v-else><dt>{{ tx('Balance after payment', 'Zůstatek po zaplacení') }}</dt><dd>{{ amount(mine.credits - total) }}</dd></div>
          </dl>
          <p>{{ tx('Removal or a change of government can end the role. No refunds. Start again the next real day.',
                   'Odvolání nebo změna vlády může ukončit funkci. Kredity se nevrací. Novou kariéru lze začít další skutečný den.') }}</p>
        </section>
      </div>
    </div>
    <p v-if="review && !waiting && (paused || !mine.enabled)" class="state-note">{{ !mine.enabled ? tx('Credit purchases are disabled.', 'Kreditní nákupy jsou vypnuté.') :
      tx('Resume the game to take office.', 'Pro nástup do funkce spusťte čas.') }}</p>
    <p v-if="queued" class="state-note" role="status">{{ tx('Credits reserved. The order will be checked again when the new day starts.', 'Kredity jsou rezervované. Na začátku dalšího dne hra znovu ověří podmínky.') }}</p>
    <footer v-if="current" class="state-foot">
      <div class="state-total">
        <b v-if="step && job">{{ amount(total) }} {{ creditUnit(total) }}</b>
        <span>{{ label(current) }}</span>
        <small v-if="!step || !job">{{ tx('Vacant offices', 'Volné funkce') }} · {{ available.length }}</small>
        <small v-else-if="change && !variant">{{ tx('Subtotal', 'Mezisoučet') }}</small>
        <small v-else>{{ change && model ? role(model) : officeName(job.role, current.form, current.title) }}</small>
      </div>
      <div class="state-actions">
        <button v-if="step" type="button" data-testid="office-back" :disabled="busy" @click="go(step - 1)">{{ t('Back') }}</button>
        <button v-if="!review" type="button" class="primary" data-testid="office-next" :disabled="loading || !ready" @click="go(step + 1)">
          {{ t('Continue') }}
        </button>
        <button v-else-if="!waiting" class="primary" data-testid="office-purchase" type="button" :disabled="disabled" @click="purchase">
          {{ tx('Take office for', 'Nastoupit za') }} {{ amount(total) }} {{ creditUnit(total) }}
        </button>
      </div>
    </footer>
  </div>
</template>

<style scoped>
.search-hint { margin-top: 6px }
.transition label + label { margin-top: 12px }
.transition button[aria-pressed=true] { border-color: var(--gold); box-shadow: inset 0 0 0 1px var(--gold) }
.state-foot button { white-space: normal }
</style>
