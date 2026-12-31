<script setup lang="ts">
import CountryField from './CountryField.vue'
import InterventionOutcome from './InterventionOutcome.vue'
import { localRegion } from './observer/place-names'
import { prefs, displayCountry } from './observer/preferences'
import { t, creditUnit } from './observer/locale'
import { numberFormat } from './format'
import { computed, onMounted, ref, watch } from 'vue'
import { ApiError, request } from './api'
import type { InlineStatistic, InterventionContext, Shortcut } from './interventions'
import { metricName as label } from './metricNames'

type Place = { id: string; name: string }
type Metric = { id: string; group: string; label: string; mode: 'factor' | 'pp' | 'points'; price: number; regional: boolean }
type Policy = { enabled: boolean; version: number; prices: Record<string, number> }
type Catalog = { protected: boolean; canSetPolicyRate: boolean; accountId: string; branchId: string; policy: Policy; regionalPrices?: Record<string, number>; metrics: Metric[]
  partners: Place[]; parties: (Place & { members: number })[]; targets: (Place & { metric: string; region: string })[] }
type Order = {
  id: string; branch: string; version: number; direction: number; credits: number; country: string
  metric: string; region?: string; partner?: string; party?: string; target?: string; confirmWar: boolean
}
type Change = { metric: string; before: number; after: number; unit: string }
type Receipt = { eventId: string; date: string; order: Order; declaresWar: boolean; changes: Change[]; targetName?: string; partyName?: string }
type News = { id: string; title: string; date: string; explanation: string; regionId?: string }
type Tab = 'edit' | 'mine' | 'history' | 'admin'

const props = defineProps<InterventionContext & { inline?: InlineStatistic; accountTool?: 'mine'|'admin' }>()
const emit = defineEmits<{ applied: []; close: [] }>()
const base = '/' + encodeURIComponent(props.world) + '/interventions'
const dialog = ref<HTMLDialogElement>()
const visible = ref(false)
const tab = ref<Tab>('edit')
const catalog = ref<Catalog>()
const metric = ref('perCapita')
const local = ref(false)
const partner = ref('')
const party = ref('')
const target = ref('')
const amount = ref(100)
const direction = ref(1)
const confirmed = ref(false)
const preview = ref<Receipt>()
const paid = ref<Receipt>()
const retry = ref<Order>()
function pendingKey(scope: Catalog) {
  return 'worldsim.payment.' + scope.accountId + '.' + props.world
}
function pending(scope: Catalog): Order | undefined {
  const saved = localStorage.getItem(pendingKey(scope))
  return saved ? JSON.parse(saved) as Order : undefined
}
function resolved(scope: Catalog, order: Order) {
  if (pending(scope)?.id === order.id) localStorage.removeItem(pendingKey(scope))
  retry.value = undefined
}
async function checkReceipt(scope: Catalog, order: Order, seq: number) {
  const result = await request<{ receipt?: Receipt }>(base + '/receipt/' + encodeURIComponent(order.id))
  if (seq !== serial) return
  if (result.receipt) {
    paid.value = result.receipt
    resolved(scope, order)
    message.value = 'The previous payment went through. No additional credits were taken.'
    emit('applied')
  } else {
    message.value = 'No receipt yet. Wait or retry the original request.'
  }
}
const history = ref<News[]>([])
const mine = ref<Receipt[]>([])
const offset = ref(0)
const message = ref('')
const error = ref('')
const rejected = ref('')
const loading = ref(false)
const busy = ref(false)
const price = ref(0)
const enabled = ref(false)
const fmt = numberFormat({ maximumSignificantDigits: 12 })
const credits = (value:number) => fmt.format(value)+' '+creditUnit(value)
const selected = computed(() => catalog.value?.metrics.find(x => x.id === metric.value))
const available = computed(() => (catalog.value?.metrics ?? []).filter(m =>
  tab.value === 'admin' || ((!local.value || m.regional) && (m.id !== 'interest' || catalog.value?.canSetPolicyRate))))
const groups = computed(() => [...new Set(available.value.map(m => m.group))])
const bilateral = computed(() => ['opinion', 'trust'].includes(metric.value))
const crisisNotice = computed(() => {
  const other = catalog.value?.partners.find(p => p.id === partner.value)
  const pair = props.name + ' → ' + (other ? displayCountry(other) : partner.value)
  return pair + ' · −100. ' + t('I confirm a diplomatic crisis. The government may authorize war in 2–5 days, depending on the dispute, treaties, political support and military reach.')
})
const partisan = computed(() => ['party', 'activists'].includes(metric.value))
const transport = computed(() => ['seats', 'portFood'].includes(metric.value))
const parties = computed(() => catalog.value?.parties.filter(p => metric.value !== 'activists' || p.members > 0) ?? [])
const targets = computed(() => catalog.value?.targets.filter(p => p.metric === metric.value &&
  (!local.value || p.region === props.region?.id)) ?? [])
const rateLocked = computed(() => metric.value === 'interest' && !catalog.value?.canSetPolicyRate && tab.value === 'edit')
const missing = computed(() => {
  if (rateLocked.value) return true
  if (transport.value) return !targets.value.some(p => p.id === target.value)
  if (partisan.value) return !parties.value.some(p => p.id === party.value) || metric.value === 'party' && parties.value.length < 2
  return bilateral.value && !catalog.value?.partners.some(p => p.id === partner.value)
})
const restricted = computed(() => props.protected || catalog.value?.protected)
const canEdit = computed(() => !props.date && props.balance != null && !restricted.value)
const unitPrice = computed(() => catalog.value?.policy.prices[metric.value] ?? selected.value?.price ?? 0)
const unit = computed(() => selected.value?.mode === 'pp' ? '1 percentage point' : selected.value?.mode === 'factor' ? '+10 %' : '1 point')
const cost = computed(() => (rate.value ?? 0) * (selected.value?.mode === 'factor' ? 10 : 1))
const groupNames: Record<string,string> = {
  Ekonomika:'Economy', Obyvatelstvo:'Population', Politika:'Politics', Společnost:'Society',
  Diplomacie:'Diplomacy', Obchod:'Trade', Zdroje:'Resources', Doprava:'Transport', Bydlení:'Housing',
}
const units: Record<string, string> = {
  'os.':'people', 'os./km²':'people/km²', 'mil. USD/rok':'million USD/year', 'míst':'places', 'TWh/měs.':'TWh/month', 'b.':'points',
  'bytů':'dwellings', 'aut/1 000':'cars/1,000', 'j.':'units',
  'mil.':'million', 'mil. USD':'million USD', 'USD/rok':'USD/year', 'bodů':'points',
}
const percent = numberFormat({ style:'percent', maximumSignificantDigits:12 })
function number(n: number, unit: string) {
  if (unit === 'share' || unit === '%') return percent.format(unit === 'share' ? n : n/100)
  const suffix = prefs.language === 'en' ? units[unit] ?? unit.replace(/^mil\. /, 'million ') : unit
  return fmt.format(n) + (suffix ? ' ' + suffix : '')
}
function post<T>(path: string, value: unknown) {
  return request<T>(base + path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(value) },
    () => { message.value = prefs.language === 'cs' ? 'Kredity jsou rezervované. Zásah čeká na začátek dalšího dne.' : 'Credits reserved. The change is queued for the new day.' })
}
function problem(e: unknown) {
  return e instanceof ApiError ? e.message : 'Connection lost. Please try again.'
}
const draft = computed<Order | undefined>(() => {
  const data = catalog.value
  if (!visible.value || tab.value !== 'edit' || !canEdit.value || !data?.policy.enabled || missing.value ||
    !Number.isSafeInteger(amount.value) || amount.value <= 0 || busy.value || retry.value || paid.value) return
  return {
    id: crypto.randomUUID(), branch: data.branchId, version: data.policy.version, country: props.country,
    metric: metric.value, region: local.value ? props.region?.id : undefined, direction: direction.value,
    partner: bilateral.value ? partner.value : undefined, party: partisan.value ? party.value : undefined,
    target: transport.value ? target.value : undefined,
    credits: amount.value, confirmWar: false,
  }
})
watch(draft, (order, _, cleanup) => {
  confirmed.value = false
  preview.value = undefined
  if (!order) return
  error.value = ''
  let stale = false
  const timer = setTimeout(async () => {
    try {
      const result = await post<Receipt>('/preview', order)
      if (!stale) preview.value = result
    } catch (e) { if (!stale) error.value = problem(e) }
  }, props.inline && !typing.value ? 0 : 200)
  cleanup(() => { stale = true; clearTimeout(timer) })
})
watch([metric, unitPrice], () => { price.value = unitPrice.value })
watch([metric, direction, amount, partner, party, target, local], () => { rejected.value = ''; error.value = '' })
watch([metric, local], () => {
  if (!catalog.value) return
  if (!targets.value.some(t => t.id === target.value)) target.value = targets.value[0]?.id ?? ''
  if (!parties.value.some(p => p.id === party.value)) party.value = parties.value[0]?.id ?? ''
})
watch(local, active => { if (active && selected.value && !selected.value.regional) metric.value = 'perCapita' })
let serial = 0
async function show(section: Tab, start = 0, shortcut?: Shortcut) {
  const seq = ++serial
  tab.value = section
  offset.value = start
  loading.value = true
  paid.value = undefined
  error.value = message.value = rejected.value = ''
  const query = '?country=' + encodeURIComponent(props.country)
  try {
    if (section === 'history') {
      const rows = await request<News[]>(base + '/history' + query + '&offset=' + start + (props.date ? '&date=' + props.date : ''))
      if (seq === serial) history.value = rows
    } else if (section === 'mine') {
      const rows = await request<Receipt[]>(base + '/mine?offset=' + start)
      if (seq === serial) mine.value = rows
    } else {
      catalog.value = undefined
      const region = props.region ? '&region=' + encodeURIComponent(props.region.id) : ''
      const data = await request<Catalog>(base + query + region)
      if (seq !== serial) return
      if (!partner.value) partner.value = data.partners[0]?.id ?? ''
      if (section === 'edit') retry.value = pending(data)
      catalog.value = data
      if (section === 'edit' && data.protected) { await show('history'); return }
      if (shortcut && !selected.value?.regional) local.value = false
      if (!party.value) party.value = parties.value[0]?.id ?? ''
      if (!target.value) target.value = targets.value[0]?.id ?? ''
      enabled.value = data.policy.enabled
      price.value = unitPrice.value
      if (local.value && !selected.value?.regional && section === 'edit') metric.value = 'perCapita'
      if (section === 'edit' && retry.value) await checkReceipt(data, retry.value, seq)
    }
  } catch (e) { if (seq === serial) error.value = problem(e) }
  finally { if (seq === serial) loading.value = false }
}
function open(shortcut?: Shortcut) {
  visible.value = true
  local.value = !!props.region && !props.inline?.partner && !shortcut?.national
  partner.value = shortcut?.partner ?? props.inline?.partner ?? ''
  party.value = shortcut?.party ?? ''
  target.value = shortcut?.target ?? ''
  metric.value = shortcut?.metric ?? props.inline?.metric ?? 'perCapita'
  direction.value = 1
  amount.value = props.inline ? 0 : 100
  void show(props.accountTool ?? (canEdit.value && (shortcut || props.inline || !props.paused) ? 'edit' : 'history'), 0, shortcut)
  dialog.value?.showModal()
}
defineExpose({ open })
onMounted(() => { if (props.inline || props.accountTool) open() })
async function apply() {
  const quote = preview.value
  const order = retry.value ?? (quote && { ...quote.order, confirmWar: confirmed.value })
  const scope = catalog.value
  if (!order || !scope || busy.value || props.paused || !canEdit.value) return
  // Write before the POST. A navigation or lost reply must not create another payment ID.
  try {
    const outstanding = pending(scope)
    if (outstanding && outstanding.id !== order.id) {
      await show('edit')
      return
    }
    localStorage.setItem(pendingKey(scope), JSON.stringify(order))
  } catch {
    error.value = 'The payment ID could not be saved. Nothing was sent.'
    return
  }
  busy.value = true
  rejected.value = error.value = ''
  try {
    paid.value = await post<Receipt>('', order)
    resolved(scope, order)
    emit('applied')
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) resolved(scope, order)
    else retry.value = order
    rejected.value = problem(e)
    emit('applied')
  } finally { busy.value = false; message.value = '' }
}
async function save() {
  const data = catalog.value
  if (!data || busy.value) return
  busy.value = true
  error.value = message.value = rejected.value = ''
  try {
    data.policy = await post<Policy>('/policy', { ...data.policy, enabled: enabled.value,
      prices: { ...data.policy.prices, [metric.value]: price.value } })
    message.value = 'Rules saved.'
  } catch (e) { error.value = problem(e) }
  finally { busy.value = false }
}
const mainChange = computed(() => preview.value?.changes.find(c => c.metric === metric.value))
function scale(change: Change) {
  return change.unit === 'share' || change.metric === 'rent' || change.metric === 'housePrice' ? 100 : 1
}
function display(change: Change, value: number) {
  return change.metric === 'rent' || change.metric === 'housePrice' ? fmt.format(value * 100) : number(value, change.unit)
}
function desiredValue(event: Event) {
  const input = event.target as HTMLInputElement
  const change = mainChange.value
  if (!change || !Number.isFinite(input.valueAsNumber)) return
  const factor = selected.value?.mode === 'factor'
  const goal = input.valueAsNumber / scale(change)
  input.value = ''
  if (goal === change.before || (factor && goal <= 0)) {
    amount.value = 0
    return
  }
  const distance = factor ? 10 * Math.log(goal / change.before) / Math.log(1.1) : (goal - change.before) * scale(change)
  if (!Number.isFinite(distance) || distance === 0) {
    amount.value = 0
    return
  }
  const payment = Math.abs(distance) * (rate.value ?? 0)
  direction.value = Math.sign(distance)
  amount.value = Math.max(1, metric.value === 'opinion' && Math.abs(goal) === 100
    ? Math.ceil(payment - 1e-8) : Math.round(payment))
}
function desired(event: Event) {
  const input = event.target as HTMLInputElement
  const value = input.valueAsNumber
  if (!Number.isFinite(value) || value <= 0) return
  const factor = 1 + direction.value * value / 100
  if (selected.value?.mode === 'factor' && factor <= 0) {
    amount.value = 0
    error.value = 'The decrease must be less than 100%.'
    return
  }
  amount.value = Math.max(1, Math.round(cost.value * (selected.value?.mode === 'factor'
    ? Math.abs(Math.log(factor) / Math.log(1.1)) : value)))
  input.value = ''
}

// Keep the signed credit total separate from the displayed value. Rounding a
// population to whole people must never change the cost of the next click.
const input = ref<HTMLInputElement>()
const typing = ref(false)
const precision = (value: number) => String(Number(value.toPrecision(12)))
// A monthly close can change the reading between opening the card and the
// server's first quote. Keep that quote's starting value even while the user
// clears the field or enters an invalid target, which discards the preview.
const inlineBase = ref(props.inline?.value ?? 0)
const entered = ref(precision(inlineBase.value))
watch(mainChange, change => {
  const stat = props.inline
  // Per-capita output is shown in the selected display currency and uses the
  // server's multiplier, not the nominal USD amount from the receipt.
  if (change && stat && change.metric === stat.metric && stat.metric !== 'perCapita')
    inlineBase.value = change.before * scale(change)
})
const invalid = ref('')
const rate = computed(() => local.value ? catalog.value?.regionalPrices?.[metric.value] : unitPrice.value)
const result = computed(() => {
  const stat = props.inline
  const receipt = paid.value ?? preview.value
  if (!stat || !receipt || receipt.order.metric !== stat.metric) return
  const change = receipt.changes.find(c => c.metric === stat.metric)
  if (!change) return
  // The card uses real output in the selected display currency. The nominal
  // and real per-capita figures have the same multiplier.
  if (stat.metric === 'perCapita') return stat.value * change.after / change.before
  return change.after * (change.unit === 'share' ? 100 : 1)
})
watch(result, value => {
  if (!typing.value && value != null) entered.value = precision(value)
})
watch(input, field => { field?.select() }, { flush: 'post' })
function setCredits(signed: number) {
  direction.value = signed < 0 ? -1 : 1
  amount.value = Math.abs(signed)
  invalid.value = error.value = rejected.value = ''
}
function step(by: number) {
  typing.value = false
  const signed = direction.value * amount.value + by
  setCredits(signed)
  if (!signed) entered.value = precision(inlineBase.value)
}
function typeValue(event: Event) {
  const stat = props.inline!
  typing.value = true
  entered.value = (event.target as HTMLInputElement).value
  const text = entered.value.trim().replace(',', '.')
  const value = Number(text)
  const factor = selected.value?.mode === 'factor'
  if (!/^[+-]?(?:\d+(?:\.\d*)?|\.\d+)$/.test(text) || !Number.isFinite(value) ||
      (factor ? value <= 0 : value < (stat.metric === 'opinion' ? -100 : 0) || value > 100) ||
      stat.metric === 'population' && !Number.isSafeInteger(value)) {
    setCredits(0)
    invalid.value = 'Zadejte platnou hodnotu ukazatele.'
    return
  }
  const before = inlineBase.value
  if (precision(value) === precision(before)) return setCredits(0)
  const units = factor ? 10 * Math.log(value / before) / Math.log(1.1) : value - before
  const cost = Math.abs(units) * (rate.value ?? 0)
  const credits = stat.metric === 'opinion' && Math.abs(value) === 100 ? Math.ceil(cost - 1e-8) : Math.round(cost)
  if (!Number.isSafeInteger(credits) || !rate.value) {
    setCredits(0)
    invalid.value = 'The cost of this change is unavailable.'
    return
  }
  setCredits(Math.sign(units) * Math.max(1, credits))
}
</script>

<template>
  <div v-if="inline" class="stat-editor" @keydown.stop @keydown.esc.prevent="!busy && emit('close')">
    <p v-if="loading" role="status">Loading…</p>
    <template v-else-if="paid">
      <strong role="status">{{ label(paid.order.metric) }} · Completed for {{ credits(paid.order.credits) }}</strong>
      <span v-if="result != null">{{ fmt.format(result) }} {{ inline.unit }}</span>
    </template>
    <template v-else-if="retry">
      <p>Payment confirmation pending for {{ label(retry.metric) }} · {{ retry.country }} {{ retry.region }} {{ retry.partner }} · {{ credits(retry.credits) }}</p>
      <button :disabled="busy" @click="show('edit')">Check receipt</button>
      <button :disabled="busy || paused" @click="apply">Retry same payment</button>
    </template>
    <p v-else-if="catalog && !catalog.policy.enabled">Interventions have been disabled by the administrator.</p>
    <template v-else-if="catalog && balance != null">
      <p v-if="paused" role="status">Simulation paused. You can preview changes and confirm them when play resumes.</p>
      <div class="stat-value">
        <button type="button" aria-label="Decrease by 100 credits" :disabled="busy" @click="step(-100)">−</button>
        <input
          ref="input" :aria-label="label(metric)" inputmode="decimal" autocomplete="off" :disabled="busy"
          :value="entered" :aria-invalid="!!invalid" @input="typeValue"
        >
        <span v-if="inline.unit">{{ inline.unit }}</span>
        <button type="button" aria-label="Increase by 100 credits" :disabled="busy" @click="step(100)">+</button>
      </div>
      <div aria-live="polite">
        <span v-if="invalid" class="warn">{{ invalid }}</span>
        <span v-else-if="!amount">100 credits per step · Balance {{ credits(balance) }}</span>
        <span v-else-if="result != null">{{ fmt.format(inlineBase) }} → <b>{{ fmt.format(result) }} {{ inline.unit }}</b></span>
        <span v-else-if="preview && metric === 'population'">This change is below one person. The fraction carries over.</span>
        <span v-else-if="!error">{{ busy ? 'Saving…' : 'Recalculating…' }}</span>
        <p v-if="amount > balance" class="warn">Short by {{ credits(amount - balance) }}</p>
        <p v-if="amount && metric === 'perCapita'">GDP changes. Population stays the same.</p>
      </div>
      <label v-if="preview?.declaresWar" class="warn">
        <input v-model="confirmed" type="checkbox">
        {{ crisisNotice }}
      </label>
    </template>
    <p v-if="message" role="status">{{ message }}</p>
    <p v-if="rejected || error" class="warn" role="alert">{{ rejected || error }}</p>
    <div class="line">
      <button
        v-if="!paid && !retry && !paused && catalog?.policy.enabled && amount && balance != null"
        class="primary" :disabled="!preview || amount > balance || busy || (preview.declaresWar && !confirmed)" @click="apply"
      >
        Confirm for {{ credits(amount) }}
      </button>
      <button v-if="(error || rejected) && !retry && !busy" @click="show('edit')">Reload</button>
      <button :disabled="busy" @click="emit('close')">{{ paid ? 'Done' : 'Cancel' }}</button>
    </div>
  </div>
  <dialog v-else ref="dialog" class="influence" aria-labelledby="influence-title" @close="visible = false; emit('close')" @keydown.stop>
    <div class="top">
      <div>
        <small>Player interventions · {{ date || 'Live world' }}</small>
        <h2 id="influence-title">{{ accountTool==='mine' ? 'My spending' : accountTool==='admin' ? 'Intervention rules' : name }}</h2>
      </div>
      <strong v-if="canEdit && balance != null">{{ credits(balance) }}</strong>
      <button aria-label="Close" @click="dialog?.close()">×</button>
    </div>
    <nav v-if="!accountTool">
      <button v-if="canEdit" :aria-pressed="tab === 'edit'" :disabled="busy" @click="show('edit')">Change</button>
      <button :aria-pressed="tab === 'history'" :disabled="busy" @click="show('history')">Country history</button>
      <button v-if="canEdit" :aria-pressed="tab === 'mine'" :disabled="busy" @click="show('mine')">My spending</button>
      <button v-if="admin && !date" :aria-pressed="tab === 'admin'" :disabled="busy" @click="show('admin')">Administration</button>
    </nav>
    <div class="body">
      <p v-if="restricted && tab==='history'" class="scope-note">This territory is protected from credit interventions.</p>
      <p v-if="paused && canEdit && tab==='history'" class="scope-note">Changes are available when the world is running.</p>
      <p v-if="loading" role="status">Loading…</p>
      <template v-else-if="tab === 'history' || tab === 'mine'">
        <template v-if="tab === 'history'">
          <article v-for="e in history" :key="e.id">
            <small>{{ e.date }} {{ e.regionId }}</small>
            <h3>{{ e.title }}</h3>{{ e.explanation }}
            <InterventionOutcome :key="e.id + date" :base="base" :event-id="e.id" :date="date" />
          </article>
          <p v-if="!history.length">No interventions have been made in this country yet.</p>
        </template>
        <template v-else>
          <article v-for="r in mine" :key="r.eventId">
            <small>{{ r.date }} · {{ r.order.country }} {{ r.order.region }} {{ r.order.partner }} {{ r.partyName ?? r.order.party }} {{ r.targetName }}</small>
            <h3>{{ label(r.order.metric) }} · −{{ credits(r.order.credits) }}</h3>
            <details v-if="r.changes.length"><summary>Result of change</summary>
              <p v-for="c in r.changes" :key="c.metric">{{ label(c.metric) }} · {{ display(c,c.before) }} → {{ display(c,c.after) }}</p>
            </details>
            <InterventionOutcome v-if="!['foundState', 'governmentOffice'].includes(r.order.metric)" :key="r.eventId + date" :base="base" :event-id="r.eventId" :date="date" />
          </article>
          <p v-if="!mine.length">No payments on this page.</p>
        </template>
        <button v-if="offset" @click="show(tab, offset - 50)">Newer</button>
        <button v-if="(tab === 'history' ? history : mine).length === 50" @click="show(tab, offset + 50)">Older</button>
      </template>
      <template v-else-if="catalog">
        <small>Rule version {{ catalog.policy.version }} · {{ catalog.policy.enabled ? 'Interventions enabled' : 'Interventions disabled' }}</small>
        <div v-if="tab === 'edit' && retry">
          <p>Payment confirmation pending for {{ label(retry.metric) }} for the amount of {{ credits(retry.credits) }}</p>
          <p>{{ retry.country }} {{ retry.region }} {{ retry.partner }} {{ retry.party }} {{ retry.target }} · {{ retry.direction > 0 ? 'Increase' : 'Decrease' }}</p>
          <button :disabled="busy" @click="show('edit')">Check receipt</button>
          <button :disabled="busy || paused" @click="apply">Retry same payment</button>
        </div>
        <p v-else-if="tab === 'edit' && !paid && !catalog.policy.enabled">Interventions have been disabled by the administrator.</p>
        <template v-else>
          <fieldset v-if="!paid" :disabled="busy">
            <p v-if="tab === 'edit' && paused" role="status">Simulation paused. You can preview changes and confirm them when play resumes.</p>
            <label v-if="tab === 'admin'" class="line"><input v-model="enabled" type="checkbox"> Enable interventions in this world</label>
            <label v-if="region && tab === 'edit'">Territory
              <select v-model="local"><option :value="true">{{ localRegion(region) }}</option><option :value="false">{{ name }} · whole country</option></select>
            </label>
            <label>Indicator
              <select v-model="metric" aria-label="Indicator">
                <option v-if="rateLocked" value="interest" disabled>{{ label('interest') }}</option>
                <optgroup v-for="group in groups" :key="group" :label="t(groupNames[group] ?? group)">
                  <option v-for="m in available.filter(m => m.group === group)" :key="m.id" :value="m.id">{{ label(m.id) }}</option>
                </optgroup>
              </select>
            </label>
            <template v-if="tab === 'admin'">
              <label>{{ selected?.mode === 'factor' ? 'Base price (one tenth of the price for +10%)' : t('Price for')+' '+t(unit) }} Countrywide (credits)
                <input v-model.number="price" type="number" min="1" step="1">
              </label>
              <button :disabled="!Number.isSafeInteger(price) || price < 1" @click="save">Save rules</button>
            </template>
            <template v-else>
              <label v-if="bilateral">Target country
                <CountryField>
                  <select v-model="partner"><option v-for="p in catalog.partners" :key="p.id" :value="p.id">{{ displayCountry(p) }} ({{ p.id }})</option></select>
                </CountryField>
              </label>
              <label v-if="partisan">Party
                <select v-model="party"><option v-for="p in parties" :key="p.id" :value="p.id">{{ p.name }}</option></select>
              </label>
              <label v-if="transport">{{ t(metric === 'seats' ? 'Route' : 'Port') }}
                <select v-model="target"><option v-for="p in targets" :key="p.id" :value="p.id">{{ p.name }}</option></select>
              </label>
              <small v-if="rateLocked" role="status">This government cannot set the policy rate independently.</small>
              <small v-else-if="missing" role="status">{{ t('No eligible target for this change in the selected territory.') }}</small>
              <small v-if="['construction','schoolPlaces','medicalStaff','beds','seats','portFood','retraining','admissions','loanPremium'].includes(metric)">
                {{ t('This changes the rule for the next settlement. Published results stay unchanged.') }}
              </small>
              <small v-if="metric === 'activists'">{{ t('Total party membership stays unchanged.') }}</small>
              <small v-if="metric === 'health'">Coverage changes immediately. Actual visits depend on clinic capacity. Fractions carry over to the next month.</small>
              <small v-if="metric === 'education'">Coverage changes immediately. Schools admit pupils at intake and carry fractional places over to the next intake.</small>
              <small v-if="metric === 'interest' && !rateLocked">The rate also applies to economies using this currency. The issuing central bank may revise it later.</small>
              <small v-if="metric === 'vacancies'">The change affects hiring within the available workforce. Its effect halves each month.</small>
              <small v-if="metric === 'perCapita'">GDP and GDP per capita change by the same percentage. Population stays the same.</small>
              <small v-if="local">Regional cost is based on the opening share of GDP or population. At default prices, 100 credits change a value by up to 1% or one point.</small>
              <small v-if="cost">{{ unit }} for {{ credits(cost) }}</small>
              <div class="line">
                <button :aria-pressed="direction === -1" @click="direction = -1">− Decrease</button>
                <button :aria-pressed="direction === 1" @click="direction = 1">+ Increase</button>
              </div>
              <div class="line">
                <label>Credits<input v-model.number="amount" type="number" min="1" step="1"></label>
                <label v-if="cost">Or change ({{ selected?.mode === 'factor' ? '%' : selected?.mode === 'pp' ? 'pp' : 'points' }})
                  <input type="number" min="0" step="any" placeholder="Recalculate cost" @change="desired">
                </label>
              </div>
              <div class="line">
                <button v-for="n in [10, 25, 50, 100, 1000, 10000, 100000]" :key="n" :aria-pressed="amount === n" :disabled="n>(balance ?? 0)" @click="amount = n">{{ fmt.format(n) }}</button>
                <button :disabled="!balance" @click="amount = balance ?? 0">MAX</button>
              </div>
            </template>
          </fieldset>
          <section v-if="preview || paid" aria-live="polite">
            <small v-if="paid">{{ paid.date }} · {{ paid.order.country }} {{ paid.order.region }} · {{ label(paid.order.metric) }} {{ paid.order.partner }} {{ paid.partyName ?? paid.order.party }} {{ paid.targetName }}</small>
            <h3>{{ paid ? t('Completed') + ' · −' + credits(paid.order.credits) : 'Immediate effect' }}</h3>
            <div v-for="c in (paid ?? preview)?.changes" :key="c.metric" class="change">
              <span>{{ label(c.metric) }}</span>
              <span>{{ display(c,c.before) }} → <b>{{ display(c,c.after) }}</b></span>
            </div>
            <label v-if="!paid && mainChange && cost" class="target-value">
              {{ t('Target value') }} · {{ label(metric) }} {{ mainChange.unit === 'share' || mainChange.unit === '%' ? '%' : '' }}
              <input :key="preview?.order.id" type="number" step="any" :placeholder="precision(mainChange.before * scale(mainChange))" @change="desiredValue" @keydown.enter.prevent="desiredValue">
            </label>
          </section>
          <template v-if="tab === 'edit' && balance != null">
            <button v-if="paid" class="primary" @click="show('edit')">Another change</button>
            <template v-else>
              <label v-if="preview?.declaresWar" class="warn line"><input v-model="confirmed" type="checkbox">
                {{ crisisNotice }}
              </label>
              <small v-if="!Number.isSafeInteger(amount) || amount <= 0">Enter a positive whole number of credits.</small>
              <small v-else-if="amount > balance">Short by {{ credits(amount - balance) }}</small>
              <small v-else-if="preview">{{ t('Credit balance') }} · {{ fmt.format(balance) }} → {{ credits(balance - amount) }}</small>
              <button v-if="!paused" class="primary" :disabled="!preview || amount > balance || busy || (preview.declaresWar && !confirmed)" @click="apply">
                {{ busy ? 'Saving…' : t('Confirm for') + ' ' + credits(amount || 0) }}
              </button>
            </template>
          </template>
        </template>
      </template>
      <p v-if="message" role="status">{{ message }}</p>
      <p v-if="rejected" class="warn" role="alert">{{ rejected }}</p>
      <p v-if="error" class="warn" role="alert">{{ error }}</p>
      <button v-if="(error || rejected) && !retry && !busy" @click="show(tab, offset)">Reload</button>
    </div>
  </dialog>
</template>

<style scoped>
.stat-editor { display:grid; gap:7px; min-width:0; color:var(--text); font-size:13px; font-weight:400; line-height:1.4; letter-spacing:normal; text-align:left; overflow-wrap:anywhere; white-space:normal }
.stat-value { display:flex; gap:6px; align-items:center; min-width:0 }
.stat-value span { color:var(--muted); white-space:nowrap }
.stat-editor :is(input,button) { font:inherit; color:inherit; border:1px solid var(--line); background:var(--raised); border-radius:6px; padding:6px 9px; min-height:34px }
.stat-value input { flex:1; width:0; min-width:0; font-size:16px; font-variant-numeric:tabular-nums; text-align:center; background:#101c25 }
.stat-editor button { cursor:pointer }
.stat-value button { flex:none; width:34px; padding:0; color:var(--gold); font-size:20px; font-weight:600 }
.stat-editor button:disabled { opacity:.55; cursor:default }
.stat-editor button:hover:not(:disabled) { border-color:var(--mint) }
.stat-editor b { color:var(--mint) }
.stat-editor .primary { background:var(--mint); color:#102322; font-weight:700 }
.influence { width:min(520px,96vw); max-height:90dvh; margin:auto; padding:0; border:1px solid var(--line); border-radius:15px; background:var(--panel); color:var(--text); font-size:14px; line-height:1.45; box-shadow:0 12px 64px #0008; }
.influence::backdrop { background:#060f18ad }
.influence .top, .line, nav { display:flex; flex-wrap:wrap; gap:7px; align-items:center }
.top { padding:16px 18px 10px }
.top div { flex:1 }
.top strong { color:var(--gold); margin-right:6px }
h2,h3,p { margin:4px 0 }
h2 { font-size:19px }
h3 { font-size:14px; margin-bottom:8px }
nav { padding:0 14px 12px; border-bottom:1px solid var(--line) }
.body { display:grid; gap:14px; padding:18px; overflow-wrap:anywhere }
fieldset { padding:0; margin:0; border:0; min-width:0; display:grid; gap:12px }
label { display:grid; gap:5px; font-size:13px }
small { color:var(--muted); font-size:12px }
.influence :is(button,input,select) { border:1px solid var(--line); background:var(--raised); border-radius:8px; padding:8px; color:inherit; font:inherit; min-width:0 }
.influence :is(input[type=number],select) { width:100%; min-height:40px }
.influence input[type=checkbox] { width:18px; height:18px }
.influence button { cursor:pointer; font-size:13px }
.influence :is(.line,nav) > :is(button,label) { flex:1 1 auto }
.line > label { flex:1; min-width:120px }
.influence button:disabled { opacity:.48; cursor:default }
.influence button:is([aria-pressed=true],:hover:not(:disabled)) { border-color:var(--mint); color:var(--mint) }
.influence button.primary { background:var(--mint); color:#102322; font-weight:700; padding:12px }
.influence button.primary:hover:not(:disabled) { color:#102322; filter:brightness(1.08) }
section, article { background:#0b141d69; padding:12px; border-radius:10px }
.change { display:flex; flex-wrap:wrap; justify-content:space-between; gap:3px 12px; padding:5px 0; border-top:1px solid var(--line); font-variant-numeric:tabular-nums; font-size:13px }
.change b { color:var(--mint) }
.target-value { margin-top: 8px; color: var(--muted) }
.warn { color:#ffb5a7 }
@media (max-width: 540px) {
  .influence { width: 100%; max-width: 100%; margin: auto 0 0; border-radius: 15px 15px 0 0 }
  .body { padding: 12px 14px max(16px, env(safe-area-inset-bottom)); gap: 10px; grid-template-columns: minmax(0, 1fr) }
  .influence label { min-width: 0 }
  .influence .line > label { flex: 1 1 125px }
}
</style>
