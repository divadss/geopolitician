<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef } from 'vue'
import { ApiError } from '../api'
import { creditUnit, t } from '../observer/locale'
import { localPlace } from '../observer/place-names'
import { amount, dated, days, decimal, difficulty, formName, place, powerName, powersOf, risk, role, routeName, routeText, tx } from './catalog'
import { defaultPolicy, problem, stateApi, type Charter, type Claim, type Confirmation, type Draft, type Government,
  type Mine, type Offer, type Options, type Order, type Region, type Route } from './model'
import { explain } from './messages'
import type { Flag } from './flags'
import RegionPicker from './RegionPicker.vue'
import FlagEditor from './FlagEditor.vue'
import StateFlag from './StateFlag.vue'
import PolicyEditor from './PolicyEditor.vue'
import CharterEditor from './CharterEditor.vue'
import CharterChanges from './CharterChanges.vue'
import CharterRecord from './CharterRecord.vue'

const props = defineProps<{ world: string; initial: string; country: string; today: string; mine: Mine; paused: boolean }>()
const emit = defineEmits<{ reserved: [claim: Claim]; refresh: []; dirty: [value: boolean] }>()
const steps = ['Territory', 'Government', 'Founding event', 'Name and flag', 'Review']
const step = ref(0)
const history = ref(0)
const body = ref<HTMLElement>()
const nameInput = ref<HTMLInputElement>()
const failure = ref('')
const regions = shallowRef<Region[]>([])
const region = ref('')
const loading = ref(false)
const busy = ref(false)
const queued = ref(false)
const terms = shallowRef<Options>()
const current = computed(() => terms.value?.offer)
const route = ref('')
const form = ref('')
const signature = shallowRef<Confirmation>()
const retry = shallowRef<Order>()
const name = ref('')
const flag = ref<Flag>({ pattern: 'wedge', first: '183A4B', second: 'E9B249', third: 'FFF9E5' })
const charter = ref<Charter>()
const policy = ref(defaultPolicy())
const pinned = ref('')
const variant = computed(() => current.value?.forms.find(f => f.model.id === form.value))
const compare = computed(() => current.value?.forms.find(f => f.model.id === pinned.value && f.model.id !== form.value))
// Join the government's permitted events to the latest regional conditions.
function pathsFor(offer: Offer) {
  const routes = new Map(offer.routes.map(r => [r.id, r]))
  return new Map(offer.forms.map(f => {
    const open: Route[] = [], locked: Route[] = []
    for (const p of f.paths ?? []) {
      const row = routes.get(p.id)
      if (!row) continue
      const group = row.obstacle ? locked : open
      group.push({ ...row, risk: p.risk })
    }
    open.sort((a, b) => a.risk - b.risk || a.premium - b.premium)
    return [f.model.id, { open, locked }]
  }))
}
const paths = computed(() => current.value && pathsFor(current.value))
const options = computed(() => paths.value?.get(form.value))
const path = computed(() => options.value?.open.find(r => r.id === route.value))
const canChoose = (f: Government) => !f.obstacle && (paths.value?.get(f.model.id)?.open.length ?? 0) >= 2
const noRoute = computed(() => current.value && !current.value.obstacle && !current.value.forms.some(canChoose))
const government = computed(() => variant.value?.model)
const changes = computed(() => {
  const values = signature.value?.quote.draft.charter ?? charter.value
  return variant.value?.articles?.filter(a => String(values?.[a.field]) === a.value) ?? []
})
const articles = computed(() => changes.value.reduce((sum, a) => sum + a.premium, 0))
const price = computed(() => signature.value?.quote.credits ??
  (current.value?.price.credits ?? 0) + (step.value === 0 || noRoute.value ? 0 :
    (variant.value?.premium ?? 0) + (path.value?.premium ?? 0) + articles.value))
const gap = computed(() => price.value - props.mine.credits)
// Keep the signed calendar on the server. A date for a quoted day is
// informative only while that same day is on screen.
const date = computed(() => current.value?.date === props.today ? current.value.effective : undefined)
const risks = computed(() => current.value && path.value && variant.value ? difficulty(current.value, path.value, variant.value) : [])
const disabled = computed(() => busy.value || loading.value || !current.value || !!current.value.obstacle ||
  (step.value >= 1 && (!variant.value || !canChoose(variant.value))) ||
  (step.value >= 2 && !path.value) ||
  (step.value === 4 && (!signature.value || gap.value > 0 || !props.mine.enabled || props.paused || !signature.value.enabled)))
let reading: AbortController | undefined
const lifetime = new AbortController()
function move(index: number) {
  if (busy.value) return
  step.value = index
  history.value = Math.max(history.value, index)
  failure.value = ''
  if (index < 4) signature.value = undefined
  void nextTick(() => {
    if (index === 1 || index === 2)
      body.value?.querySelector('.state-options [aria-pressed="true"]')?.scrollIntoView({ block: 'nearest' })
    body.value?.scrollTo(0, 0)
    if (index === 3 && !name.value) nameInput.value?.focus({ preventScroll: true })
  })
}
async function pick(id: string) {
  reading?.abort()
  const keep = region.value === id && !!current.value && !current.value.obstacle
  if (!keep) history.value = 0
  region.value = id
  failure.value = ''
  terms.value = undefined
  signature.value = retry.value = undefined
  loading.value = false
  if (!id) return
  const controller = reading = new AbortController()
  loading.value = true
  try {
    const data = await stateApi<Options>(props.world, 'offer?region=' + encodeURIComponent(id), undefined, controller.signal)
    if (controller.signal.aborted) return
    const o = data.offer
    terms.value = data
    if (o.obstacle) {
      regions.value = regions.value.filter(r => r.id !== id)
      history.value = 0
      move(0)
      return
    }
    if (!keep || !variant.value || !canChoose(variant.value)) {
      form.value = o.forms.filter(canChoose).sort((a, b) => a.premium - b.premium)[0]?.model.id ?? ''
      pinned.value = ''
      route.value = ''
      history.value = 0
      resetCharter()
    } else if (!path.value) {
      route.value = ''
      history.value = Math.min(history.value, 2)
    }
  } catch (reason) {
    if (!controller.signal.aborted) {
      history.value = 0
      failure.value = problem(reason)
    }
  } finally { if (!controller.signal.aborted) loading.value = false }
}
function selectGovernment(id: string) {
  if (id === form.value) return
  form.value = id
  route.value = ''
  history.value = 1
  failure.value = ''
  retry.value = undefined
  resetCharter()
}
function selectEvent(id: string) {
  route.value = id
  failure.value = ''
  signature.value = retry.value = undefined
}
function resetCharter() {
  charter.value = variant.value ? { ...variant.value.defaults } : undefined
  signature.value = undefined
}
async function load() {
  loading.value = true
  failure.value = ''
  try {
    const list = await stateApi<{ regions: Region[] }>(props.world, 'regions', undefined, lifetime.signal)
    if (lifetime.signal.aborted) return
    regions.value = list.regions
    const wanted = region.value || props.initial
    const focus = list.regions.find(r => r.id === wanted)
    const first = focus ?? list.regions.find(r => r.parent === props.country)
    if (first && (!wanted || focus)) await pick(first.id)
    else if (wanted && !focus) {
      await pick('')
      failure.value = 'This region is unavailable. Select another territory.'
    }
  } catch (reason) { if (!lifetime.signal.aborted) failure.value = problem(reason) }
  finally { if (!lifetime.signal.aborted) loading.value = false }
}
async function conflict(reason: unknown) {
  const prior = current.value
  const previousRoute = route.value, model = form.value
  if (reason instanceof ApiError && reason.status === 409) {
    emit('refresh')
    const latest = await stateApi<Options>(props.world, 'offer?region=' + encodeURIComponent(region.value),
      undefined, lifetime.signal).catch(() => undefined)
    if (lifetime.signal.aborted) return
    const next = latest?.offer
    if (!next || next.obstacle || next.parent !== prior?.parent) {
      busy.value = false
      move(0)
      history.value = 0
      if (next?.obstacle) {
        regions.value = regions.value.filter(r => r.id !== region.value)
        await pick('')
      } else await pick(region.value)
    } else {
      terms.value = latest
      busy.value = false
      if (!next.forms.some(f => f.model.id === model && canChoose(f))) {
        selectGovernment(next.forms.find(canChoose)?.model.id ?? '')
        move(1)
      } else if (!options.value?.open.some(r => r.id === previousRoute)) {
        route.value = ''
        history.value = 2
        move(2)
      } else move(3)
    }
  }
  failure.value = problem(reason)
}
async function check() {
  if (!current.value || !charter.value || !path.value || busy.value) return
  busy.value = true
  failure.value = ''
  const draft: Draft = { parent: current.value.parent, region: region.value, route: route.value, form: form.value,
    name: name.value.trim(), flag: flag.value, charter: charter.value, policy: policy.value }
  try {
    const data = await stateApi<Confirmation>(props.world, 'quote', draft, lifetime.signal)
    if (lifetime.signal.aborted) return
    const previous = price.value
    if (terms.value) terms.value = { ...terms.value, offer: data.offer }
    signature.value = data
    busy.value = false
    move(4)
    emit('refresh')
    if (previous !== data.quote.credits) failure.value = 'The price has changed. Check the latest terms.'
  } catch (reason) {
    if (!lifetime.signal.aborted) await conflict(reason)
  } finally { busy.value = false }
}
async function reserve() {
  if (!signature.value || busy.value || disabled.value) return
  const { quote, branchId } = signature.value
  const order = retry.value ?? { id: crypto.randomUUID(), branch: branchId, draft: quote.draft, credits: quote.credits,
    version: quote.version, effective: quote.effective, flexibleDate: true, settlement: quote.settlement }
  busy.value = true
  emit('dirty', true)
  failure.value = ''
  try {
    const receipt = await stateApi<Claim>(props.world, 'reserve', order, undefined, () => { queued.value = true })
    retry.value = undefined
    emit('reserved', receipt)
  } catch (reason) {
    if (!(reason instanceof ApiError) || reason.status >= 500) retry.value = order
    else retry.value = undefined
    await conflict(reason)
    if (!(reason instanceof ApiError) || reason.status !== 409) emit('refresh')
  } finally {
    busy.value = queued.value = false
    emit('dirty', false)
  }
}
function advance() {
  if (disabled.value) return
  if (step.value === 4) void reserve()
  else if (step.value === 3) void check()
  else move(step.value + 1)
}
function back(index: number) {
  retry.value = undefined
  move(index)
}
onMounted(load)
onBeforeUnmount(() => { lifetime.abort(); reading?.abort() })
</script>

<template>
  <form class="state-main" @submit.prevent="advance">
    <nav class="state-tabs state-steps" aria-label="Founding steps">
      <button
        v-for="(label, i) in steps" :key="label" type="button" :aria-current="step === i ? 'step' : undefined"
        :aria-label="t(label)" :disabled="busy || loading || i > history || i === 4 && !signature" @click="back(i)"
      ><span>{{ i + 1 }}</span>{{ label }}</button>
    </nav>
    <div ref="body" class="state-scroll">
      <RegionPicker
        v-if="step === 0" :regions="regions" :region="region" :selected-country="country" :offer="current"
        :credits="mine.credits" :pending="loading" @pick="pick"
      />
      <div v-if="step === 0 && !loading && (!regions.length || failure || current?.obstacle)" class="state-row">
        <button type="button" @click="load">Refresh regions</button>
      </div>
      <div v-if="step === 1 && current" class="state-columns state-choice">
        <div class="state-list-side">
          <div class="state-row"><h3>Form of government</h3><small>{{ current.forms.length }} {{ 'forms' }}</small></div>
          <div class="state-options">
            <button
              v-for="f in current.forms" :key="f.model.id" type="button" class="state-option"
              :aria-pressed="form === f.model.id" :data-form="f.model.id" :disabled="!canChoose(f)"
              @click="selectGovernment(f.model.id)"
            >
              <span>
                <small v-if="f.premium === 0">{{ tx('Keep current regime', 'Zachovat současný režim') }}</small>
                <b>{{ formName(f.model.id, f.model.name) }}</b>
                <small>{{ f.obstacle ? explain(f.obstacle) : canChoose(f) ? role(f.model) : t('Event unavailable') }}</small>
              </span>
              <strong>+{{ amount(f.premium) }}</strong>
            </button>
          </div>
        </div>
        <div v-if="government && variant" class="state-detail">
          <div class="state-row">
            <small>Your office</small>
            <button type="button" class="state-text" @click="pinned = pinned ? '' : form">{{ pinned ? 'Clear comparison' : 'Pin for comparison' }}</button>
          </div>
          <h3>{{ role(government) }}</h3>
          <p v-if="variant.defaults.structure === 'federal' && current.federalPartner">
            {{ 'Federal partner' }} · <b>{{ place(current.federalPartner) }}</b>
          </p>
          <p v-for="line in powersOf(government)" :key="line">{{ line }}</p>
          <small v-if="pinned && !compare">Select a second government to compare powers.</small>
          <table>
            <thead>
              <tr><th>Authority</th><th>{{ compare ? role(government) : 'Your powers' }}</th><th v-if="compare">{{ role(compare.model) }}</th></tr>
            </thead>
            <tbody>
              <tr v-for="(power, key) in government.powers" :key="key">
                <th scope="row">{{ powerName(key) }}</th>
                <td :class="{ 'state-positive': power === 'Decide' }">{{ powerName(power) }}</td>
                <td v-if="compare">{{ powerName(compare.model.powers[key]!) }}</td>
              </tr>
              <tr><th scope="row">Institutional distance</th><td>{{ decimal(variant.distance) }} / 100</td><td v-if="compare">{{ decimal(compare.distance) }} / 100</td></tr>
              <tr><th scope="row">Available events</th><td>{{ options?.open.length }}</td><td v-if="compare">{{ paths?.get(compare.model.id)?.open.length }}</td></tr>
              <tr><th scope="row">Extra credits</th><td>{{ amount(variant.premium) }}</td><td v-if="compare">{{ amount(compare.premium) }}</td></tr>
            </tbody>
          </table>
          <small v-if="route || changes.length">Changing the government clears the event and resets the optional charter.</small>
        </div>
        <p v-else class="state-empty">No route is currently available. Choose another region.</p>
      </div>
      <div v-if="step === 2 && current && variant && government && options" class="state-columns state-choice state-events">
        <div class="state-list-side">
          <div class="state-row">
            <h3>{{ 'Founding events' }} · {{ options.open.length }}</h3>
            <small>Price / intervention risk</small>
          </div>
          <div class="state-options">
            <button
              v-for="r in options.open" :key="r.id" type="button" class="state-option" :aria-pressed="route === r.id"
              :data-route="r.id" @click="selectEvent(r.id)"
            >
              <span><b>{{ routeName(r.id) }}</b><small>{{ routeText(r, 'summary') }}</small></span>
              <span class="event-cost">
                <strong>+{{ amount(r.premium) }}</strong>
                <small :class="{ 'state-negative': r.risk >= 3 }">{{ risk(r.risk) }}</small>
              </span>
            </button>
            <details v-if="options.locked.length" class="other-events">
              <summary>{{ 'Other events and their requirements' }} ({{ options.locked.length }})</summary>
              <div v-for="r in options.locked" :key="r.id" :data-locked="r.id">
                <b>{{ routeName(r.id) }}</b>
                <small>{{ explain(r.obstacle) }}</small>
              </div>
            </details>
          </div>
        </div>
        <div class="state-detail">
          <small>{{ place(current.region) }} · {{ formName(form, government.name) }}</small>
          <h3>{{ path ? routeName(path.id) : t('How power changes hands') }}</h3>
          <p>{{ explain(variant.appointment) }}</p>
          <template v-if="path">
            <p>{{ routeText(path, 'effect') }}</p>
            <dl class="state-facts">
              <div><dt>Intervention risk</dt><dd :class="{ 'state-negative': path.risk >= 3 }">{{ risk(path.risk) }}</dd></div>
              <div><dt>Initial political capital</dt><dd>{{ amount(path.initialCapital) }}</dd></div>
              <div v-if="path.partner"><dt>Partner</dt><dd>{{ place(path.partner) }}</dd></div>
            </dl>
            <small>Local reactions can change your political capital during the handover.</small>
            <h4>Conditions</h4>
            <p>{{ routeText(path, 'requirement') }}</p>
          </template>
          <p v-else class="state-note">Choose how this government comes to power.</p>
          <dl class="state-facts">
            <div v-if="charter?.structure === 'federal' && current.federalPartner"><dt>Federal partner</dt><dd>{{ place(current.federalPartner) }}</dd></div>
            <div><dt>Domestic garrison</dt><dd>{{ amount(current.garrison) }}</dd></div>
            <div><dt>Support for independence</dt><dd>{{ decimal(current.support) }} %</dd></div>
            <div><dt>Turnout</dt><dd>{{ decimal(current.turnout) }} %</dd></div>
          </dl>
          <p v-if="current.nuclearWithdrawal" class="state-note" data-testid="withdrawal-rule">
            The parent state retains its nuclear weapons. It withdraws the warheads and redirects incoming shipments before independence.
          </p>
          <p v-if="current.capital" class="state-note">The former government must move its seat.</p>
          <small>Conditions are checked again at confirmation. Signatures do not guarantee international recognition.</small>
        </div>
      </div>
      <fieldset v-if="step === 3 && current && charter && terms && government" :disabled="busy" class="state-identity">
        <div class="state-columns">
          <div class="state-detail">
            <label>State name
              <input ref="nameInput" v-model="name" name="state-name" type="text" required minlength="3" maxlength="64" autocomplete="off" placeholder="Choose a name">
            </label>
            <small>3 to 32 visible characters. Use letters, spaces, apostrophes or hyphens.</small>
            <h4>National flag</h4>
            <FlagEditor v-model="flag" />
          </div>
          <div class="state-detail">
            <h3>Founding charter</h3>
            <p>{{ place(current.region) }} · {{ routeName(route) }}</p>
            <p>{{ formName(form, government.name) }} · {{ role(government) }}</p>
            <p>These choices take effect together. You can leave the remaining rules at their defaults.</p>
            <small>Hold office as one individual. The country can outlast your mandate.</small>
          </div>
        </div>
        <details>
          <summary>Constitution, economy and administration</summary>
          <CharterEditor v-model="charter" :model="government" :articles="variant?.articles" :cities="terms.cities" :federal-partner="current.federalPartner" :currency="current.currency" />
          <CharterChanges :articles="changes" />
          <button type="button" class="state-text" @click="resetCharter">Restore charter defaults</button>
        </details>
        <details>
          <summary>Instructions for the cabinet</summary>
          <PolicyEditor v-model="policy" />
        </details>
      </fieldset>
      <div v-if="step === 4 && signature && current && path && government" class="state-columns">
        <div class="state-detail">
          <div class="state-signature">
            <StateFlag :flag="signature.quote.draft.flag" />
            <div><h3 v-text="signature.quote.draft.name" /><p>{{ place(region) }} · {{ place(current.parent) }}</p></div>
          </div>
          <dl class="state-facts">
            <div><dt>Government</dt><dd>{{ formName(form, government.name) }}</dd></div>
            <div><dt>Founding event</dt><dd>{{ routeName(route) }}</dd></div>
            <div><dt>Your office</dt><dd>{{ role(government) }}</dd></div>
            <div v-if="charter?.capital"><dt>Seat of government</dt><dd>{{ localPlace(charter.capital) }}</dd></div>
            <div><dt>Independence after confirmation</dt><dd>{{ date ? dated(date) : t('8–38 game days') }}</dd></div>
            <div v-if="signature.quote.partner"><dt>Partner</dt><dd>{{ place(signature.quote.partner) }}</dd></div>
            <div v-if="charter?.structure !== 'unitary' && current.federalPartner"><dt>Federal partner</dt><dd>{{ place(current.federalPartner) }}</dd></div>
            <div><dt>Intervention risk</dt><dd>{{ risk(signature.quote.risk) }}</dd></div>
            <div v-if="signature.quote.compensation > 0"><dt>Compensation</dt><dd>{{ decimal(signature.quote.compensation) }} {{ 'million' }} {{ current.currency }}</dd></div>
          </dl>
          <h4>Starting difficulty</h4>
          <div class="state-meters">
            <span v-for="r in risks" :key="r.label">{{ r.label }}<b :class="{ 'state-negative': r.score > 1 }">{{ r.level }}</b></span>
          </div>
          <small>Difficulty is separate from the price.</small>
          <CharterChanges :articles="changes" />
          <details>
            <summary>Founding charter</summary>
            <CharterRecord :charter="signature.quote.draft.charter" :form="form" />
          </details>
        </div>
        <div class="state-detail">
          <h3>Confirm founding</h3>
          <dl class="state-facts">
            <div><dt>Region</dt><dd>{{ amount(signature.quote.basePrice) }}</dd></div>
            <div><dt>Change of government</dt><dd>+{{ amount(signature.quote.charterPrice - (signature.quote.articlePrice ?? 0)) }}</dd></div>
            <div><dt>Founding event</dt><dd>+{{ amount(signature.quote.routePrice) }}</dd></div>
            <div v-if="signature.quote.articlePrice"><dt>Optional articles</dt><dd>+{{ amount(signature.quote.articlePrice) }}</dd></div>
            <div><dt>Total</dt><dd><strong>{{ amount(price) }} {{ creditUnit(price) }}</strong></dd></div>
            <div><dt>Available after reservation</dt><dd>{{ amount(Math.max(0, -gap)) }}</dd></div>
          </dl>
          <p>The date is set when you confirm, within 40 game days. Changes to price or terms require a new review.</p>
          <p>Credits are reserved now and charged at independence. If the territory cannot be handed over, the reservation is released.</p>
          <p class="state-note">{{ tx('After your career ends you can start again the next real day, Prague time.', 'Po skončení kariéry můžete začít znovu následující skutečný den podle pražského času.') }}</p>
          <p v-if="current.nuclearWithdrawal" class="state-note" data-testid="withdrawal-rule">
            The parent state retains its nuclear weapons. It withdraws the warheads and redirects incoming shipments before independence.
          </p>
          <small>Paid interventions cannot target this state. Trade, elections and wars remain active.</small>
          <button type="button" class="state-text" :disabled="busy" @click="retry = undefined; check()">Refresh terms</button>
        </div>
      </div>
    </div>
    <div v-if="failure || step === 4 && (gap > 0 || paused || !mine.enabled)" class="state-error" role="alert">
      <template v-if="failure">{{ explain(failure) }}</template>
      <template v-else-if="!mine.enabled">Credit purchases are disabled.</template>
      <template v-else-if="gap > 0">Additional credits needed · {{ amount(gap) }}</template>
      <template v-else>The world must be running to confirm independence.</template>
    </div>
    <div v-else-if="step === 0 && noRoute" class="state-note" role="status">
      No path to independence is open for this region yet. Review the conditions or choose another region.
    </div>
    <p v-if="queued" class="state-note" role="status">{{ tx('Credits reserved. The order will be checked again when the new day starts.', 'Kredity jsou rezervované. Na začátku dalšího dne hra znovu ověří podmínky.') }}</p>
    <footer class="state-foot">
      <div v-if="current && !current.obstacle" class="state-total">
        <b>{{ amount(price) }} {{ creditUnit(price) }}</b>
        <span>{{ place(current.region) }}</span>
        <small v-if="noRoute || !step">{{ t('Base price') }}<template v-if="gap > 0"> · {{ tx('Short by', 'Chybí') }} {{ amount(gap) }}</template></small>
        <small v-else-if="!path">Subtotal before choosing an event</small>
        <small v-else-if="date">{{ dated(date) }} · {{ days(current.date, date) }} {{ 'game days' }}</small>
        <small v-else>8–38 game days</small>
        <small v-if="step && step < 4 && !noRoute">{{ amount(current.price.credits) }} + {{ amount(variant?.premium ?? 0) }}<template v-if="path"> + {{ amount(path.premium) }}</template><template v-if="articles"> + {{ amount(articles) }}</template></small>
      </div>
      <small v-else-if="!step" class="region-prompt">{{ tx('Select a region to continue.', 'Nejprve vyberte region.') }}</small>
      <div class="state-actions">
        <button v-if="step" type="button" :disabled="busy" @click="back(step - 1)">Back</button>
        <button type="submit" class="primary" :disabled="disabled" data-testid="state-advance">
          {{ busy ? 'Checking…' : step === 4 ? (retry ? 'Retry reservation' : tx('Reserve', 'Rezervovat') + ' ' + amount(price) + ' ' + creditUnit(price)) :
            step === 3 ? 'Review terms' : step === 0 && noRoute ? 'View conditions' : 'Continue' }}
        </button>
      </div>
    </footer>
  </form>
</template>

<style scoped>
.state-events .event-cost { flex: 0 0 auto; justify-items: end }
.state-events .other-events { margin: 0; padding: 8px 12px }
.other-events > div { padding: 9px 0; border-top: 1px solid var(--line) }
.other-events small { display: block; margin-top: 3px }
</style>
