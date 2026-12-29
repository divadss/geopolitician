<script setup lang="ts">
import { nextTick, onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { accountHistory, ApiError, listAccounts, setAccountCredits } from './api'
import type { AccountHistory, AccountSummary, AccountsPage } from './api'
import { numberFormat, dateFormat } from './format'
import { creditUnit } from './observer/locale'
import { czechName, prefs } from './observer/preferences'
import { regionCodes } from './observer/region-codes'

const emit = defineEmits<{ back: []; unauthorized: []; creditsChanged: [id: string] }>()
const title = ref<HTMLElement>()
const query = ref('')
const search = ref('')
const page = shallowRef<AccountsPage>()
const offsets = ref([0])
const selected = shallowRef<AccountSummary>()
const history = shallowRef<AccountHistory>()
const cursors = ref<(number | null)[]>([null])
const loading = ref(false)
const saving = ref(false)
const credits = ref<number | ''>('')
const saved = ref(false)
const saveError = ref('')
const error = ref('')
let pending: AbortController | undefined

const numbers = numberFormat({ maximumSignificantDigits: 16 })
const dates = dateFormat({
  timeZone: 'Europe/Prague', dateStyle: 'medium', timeStyle: 'medium',
})
const english = new Intl.DisplayNames(['en'], { type: 'region' })
function country(id: string) {
  const code = regionCodes[id]
  const name = prefs.language === 'cs' ? czechName(id) : code && english.of(code)
  return name ? name + ' (' + id + ')' : id
}
function value(n: number, unit: string) {
  return unit === 'share' ? numbers.format(n * 100) + ' %' : numbers.format(n) + ' ' + unit
}

async function load() {
  pending?.abort()
  const request = new AbortController()
  pending = request
  loading.value = true
  saved.value = false
  saveError.value = ''
  error.value = ''
  history.value = undefined
  page.value = undefined
  try {
    if (selected.value) {
      const result = await accountHistory(selected.value.id, cursors.value.at(-1) ?? null, request.signal)
      if (request.signal.aborted) return
      history.value = result
      selected.value = result.account
      credits.value = result.account.credits
    } else {
      const result = await listAccounts(offsets.value.at(-1) ?? 0, search.value, request.signal)
      if (!request.signal.aborted) page.value = result
    }
  } catch (e) {
    if (request.signal.aborted) return
    if (e instanceof ApiError && (e.status === 401 || e.status === 403)) emit('unauthorized')
    else error.value = selected.value ? 'The spending history could not be loaded.' : 'The account list could not be loaded.'
  } finally {
    if (!request.signal.aborted) loading.value = false
  }
}

async function saveCredits() {
  const current = history.value
  if (!current || saving.value || credits.value === '' || credits.value === current.account.credits) return
  saving.value = true
  saved.value = false
  saveError.value = ''
  try {
    const account = await setAccountCredits(current.account, credits.value)
    history.value = { ...current, account }
    selected.value = account
    credits.value = account.credits
    saved.value = true
    emit('creditsChanged', account.id)
  } catch (e) {
    if (e instanceof ApiError && (e.status === 401 || e.status === 403)) emit('unauthorized')
    else if (e instanceof ApiError && e.status === 409) {
      await load()
      saveError.value = 'The balance changed. Check the current balance and enter a new amount.'
    } else saveError.value = 'Could not confirm the balance change. Refresh the account before trying again.'
  } finally {
    saving.value = false
  }
}

function filter(text: string) {
  query.value = search.value = text.trim()
  offsets.value = [0]
  void load()
}

function show(account?: AccountSummary) {
  selected.value = account
  cursors.value = [null]
  query.value = search.value
  void load()
  void nextTick(() => title.value?.focus())
}

function move(forward: boolean) {
  if (selected.value) {
    if (!forward) cursors.value.pop()
    else if (history.value?.nextBefore != null) cursors.value.push(history.value.nextBefore)
  } else {
    if (!forward) offsets.value.pop()
    else if (page.value?.nextOffset != null) offsets.value.push(page.value.nextOffset)
  }
  void load()
  title.value?.focus()
}

onMounted(() => { void load() })
onUnmounted(() => pending?.abort())
</script>

<template>
  <section class="directory" aria-labelledby="account-directory-title" :aria-busy="loading || saving">
    <div class="toolbar">
      <button v-if="selected" type="button" :disabled="saving" @click="show()">← All accounts</button>
      <button v-else type="button" @click="emit('back')">← My account</button>
      <h3 id="account-directory-title" ref="title" tabindex="-1">{{ selected ? 'Credits and spending' : 'Accounts and credits' }}</h3>
      <button type="button" :disabled="loading || saving" @click="show(selected)">Refresh</button>
    </div>

    <form v-if="!selected" class="filter" role="search" @submit.prevent="filter(query)">
      <input
        v-model="query" type="search" maxlength="120" autocomplete="off" aria-label="Search accounts"
        placeholder="Name, provider or account ID" @input="!($event.target as HTMLInputElement).value && search && filter('')"
      >
      <button class="primary" type="submit">Search</button>
      <button v-if="search" type="button" @click="filter('')">Clear search</button>
    </form>
    <div v-else class="selected-user">
      <strong v-text="selected.name" />
      <small>{{ selected.provider }} · {{ selected.id }}</small>
    </div>
    <p v-if="loading" role="status">{{ selected ? 'Loading spending history…' : 'Loading accounts…' }}</p>
    <p v-else-if="error" role="alert">{{ error }}</p>

    <template v-else-if="page">
      <p v-if="!page.accounts.length" role="status">No accounts found.</p>
      <table v-else>
        <thead><tr>
          <th scope="col">Account</th><th scope="col">Credits</th><th scope="col">Credits spent</th>
          <th scope="col">Purchases</th><th scope="col">Last sign-in</th><th scope="col">Details</th>
        </tr></thead>
        <tbody>
          <tr v-for="account in page.accounts" :key="account.id">
            <th scope="row">
              <strong v-text="account.name" />
              <small>{{ account.provider }} · {{ account.id }}</small>
            </th>
            <td><span>Credits</span><b class="balance">{{ numbers.format(account.credits) }}</b></td>
            <td><span>Credits spent</span>{{ numbers.format(account.totalSpent) }}</td>
            <td><span>Purchases</span>{{ numbers.format(account.purchaseCount) }}</td>
            <td><span>Last sign-in</span><time :datetime="account.lastSignInAt">{{ dates.format(new Date(account.lastSignInAt)) }}</time></td>
            <td><button type="button" @click="show(account)">Credits and spending</button></td>
          </tr>
        </tbody>
      </table>
    </template>

    <template v-else-if="history">
      <dl class="totals">
        <div><dt>Available credits</dt><dd class="balance">{{ numbers.format(history.account.credits) }}</dd></div>
        <div><dt>Daily grants</dt><dd>{{ numbers.format(history.account.totalGranted) }}</dd></div>
        <div><dt>Admin adjustments</dt><dd>{{ numbers.format(history.account.totalAdjusted) }}</dd></div>
        <div><dt>Reserved credits</dt><dd>{{ numbers.format(history.account.reserved) }}</dd></div>
        <div><dt>Credits spent</dt><dd>{{ numbers.format(history.account.totalSpent) }}</dd></div>
        <div><dt>Purchases</dt><dd>{{ numbers.format(history.account.purchaseCount) }}</dd></div>
      </dl>
      <form class="credit-editor" @submit.prevent="saveCredits">
        <label for="account-credits">New available balance</label>
        <input
          id="account-credits" v-model.number="credits" type="number" inputmode="numeric" required
          min="0" max="999999999999" step="1" :disabled="saving" @input="saved = false; saveError = ''"
        >
        <button class="primary" type="submit" :disabled="saving || credits === '' || credits === history.account.credits">
          Save balance
        </button>
      </form>
      <p v-if="saveError" role="alert">{{ saveError }}</p>
      <p v-else-if="saved" class="balance" role="status">Balance updated.</p>
      <h4>Spending history</h4>
      <p v-if="!history.payments.length" role="status">No credits spent yet.</p>
      <template v-else>
        <p>All worlds · Payment times in Prague time</p>
        <details v-for="payment in history.payments" :key="payment.eventId">
          <summary>
            <b class="cost">−{{ numbers.format(payment.cost) }} {{ creditUnit(payment.cost) }}</b>
            <strong>{{ payment.direction > 0 ? '↑' : '↓' }} {{ payment.label }}</strong>
            <small>
              {{ country(payment.country) }}<template v-if="payment.partner"> → {{ country(payment.partner) }}</template>
              <template v-if="payment.region"> · {{ payment.regionName || payment.region }}</template>
              <template v-if="payment.party"> · {{ payment.partyName || payment.party }}</template>
              <template v-if="payment.targetName"> · {{ payment.targetName }}</template>
            </small>
            <small><time :datetime="payment.appliedAt">{{ dates.format(new Date(payment.appliedAt)) }}</time></small>
          </summary>
          <div class="receipt">
            <p>Simulation date <time :datetime="payment.date">{{ payment.date }}</time> · {{ payment.world }}</p>
            <div v-for="(change, i) in payment.changes" :key="i" class="change">
              <span>{{ change.label }}</span>
              <span>{{ value(change.before, change.unit) }} → <b>{{ value(change.after, change.unit) }}</b></span>
            </div>
          </div>
        </details>
      </template>
    </template>

    <div
      v-if="!loading && (offsets.length > 1 && !selected || cursors.length > 1 || page?.nextOffset != null || history?.nextBefore != null)"
      class="pager"
    >
      <button type="button" :disabled="saving || (selected ? cursors : offsets).length === 1" @click="move(false)">
        {{ selected ? 'Newer purchases' : 'Previous' }}
      </button>
      <button type="button" :disabled="saving || (page?.nextOffset == null && history?.nextBefore == null)" @click="move(true)">
        {{ selected ? 'Older purchases' : 'Next' }}
      </button>
    </div>
  </section>
</template>

<style scoped>
.directory { font-size: 14px; font-variant-numeric: tabular-nums; overflow-wrap: anywhere; }
.toolbar, .filter, .pager, .change { display: flex; align-items: center; gap: 8px; justify-content: space-between; }
.toolbar { padding: 12px 0; border-top: 1px solid var(--line); }
h3 { text-align: center; font-size: 16px; }
.filter { margin-bottom: 12px; }
.filter input, .credit-editor input { flex: 1; min-width: 0; background: var(--raised); border: 1px solid var(--line); padding: 9px; border-radius: 5px; color: var(--text); }
.credit-editor { display: flex; align-items: center; gap: 8px; margin-top: 16px; }
.directory [role="alert"] { color: var(--text); border-left: 3px solid var(--gold); padding-left: 10px; }
h4 { margin: 16px 0 0; padding-top: 12px; border-top: 1px solid var(--line); }
.filter input::placeholder { color: var(--muted); }
p, dt, small, thead th { color: var(--muted); font-weight: normal; font-size: 13px; }
small { display: block; margin-top: 4px; }
p { padding-block: 8px; }
table { width: 100%; text-align: right; border-collapse: collapse; }
td, th { padding: 10px 6px; border-bottom: 1px solid var(--line); }
th:first-child { width: 31%; text-align: left; }
td:last-child { width: 20%; }
td:nth-child(5) { width: 17%; font-size: 13px; }
tbody tr:hover { background: var(--raised); }
td span { display: none; }
.balance { color: var(--mint); }
.selected-user { margin: 8px 0 16px; font-size: 18px; }
.totals { display: grid; grid-template-columns: repeat(auto-fit, minmax(120px, 1fr)); gap: 8px; }
.totals > div { display: block; background: var(--raised); padding: 10px 12px; border-radius: 6px; }
dd { text-align: left; font-size: 21px; margin: 4px 0 0; }
details { border-bottom: 1px solid var(--line); }
summary { cursor: pointer; padding: 12px 6px; }
summary::marker { color: var(--mint); }
summary:hover { background: var(--raised); }
.cost { color: var(--gold); float: right; margin-left: 8px; }
.receipt { background: var(--raised); padding: 4px 12px 10px; border-radius: 5px; margin-bottom: 10px; }
.change { padding: 6px 0; flex-wrap: wrap; border-top: 1px solid var(--line); }
.pager { margin-top: 14px; }
@media (max-width: 760px) {
  .toolbar, .filter, .credit-editor { flex-wrap: wrap; }
  .credit-editor label { width: 100%; }
  h3 { order: -1; width: 100%; text-align: left; }
  .filter input { flex-basis: 100%; }
  .filter button { flex: 1; }
  .totals { grid-template-columns: repeat(2, minmax(0, 1fr)); }
  thead { display: none; }
  tbody, table { display: block; }
  tr { display: grid; padding: 10px 0; border-top: 1px solid var(--line); gap: 7px; }
  td, th { border: 0; padding: 0; }
  th:first-child, td:nth-child(5), td:last-child, td button { width: 100%; }
  td { display: flex; justify-content: space-between; gap: 8px; }
  td span { display: inline; text-align: left; color: var(--muted); }
  .cost { display: block; float: none; margin: 0 0 4px; }
  summary { list-style-position: outside; margin-left: 15px; }
}
</style>
