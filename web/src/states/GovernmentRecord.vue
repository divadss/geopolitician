<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { change, dated, decimal, role, routeName, tx } from './catalog'
import { decisionDetail, decisionReason, fiscalText, subject, term, topic } from './actions'
import { decisionHistory } from './desk'
import { statementFor, type StatementReview } from './transfers'
import DecisionOutcome from './DecisionOutcome.vue'
import { normalizeSearch } from './powers'
import type { Cabinet, Note } from './model'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ cabinet: Cabinet; currency?: string }>()
const emit = defineEmits<{ review: [statement: StatementReview] }>()
const office = computed(() => props.cabinet.office)
const people = computed(() => props.cabinet.people)
const label = (id: string | null) => people.value.parties?.find(p => p.id === id)?.name ?? t('Independent (nonpartisan)')

const notes = computed(() => decisionHistory(office.value.minutes).map(item => ({
  ...item, statement: props.cabinet.state.status !== 'Dissolved' && props.cabinet.finances.settlement
    ? statementFor(item.latest) : undefined
})))
const expanded = ref(new Set<string>())
function toggle(key: string) {
  if (expanded.value.has(key)) expanded.value.delete(key)
  else expanded.value.add(key)
}
const query = ref('')
const search = computed(() => tx('Find a decision or outcome', 'Hledat rozhodnutí či výsledek'))
const entryLabel = (entry: string, initial: boolean) =>
  entry === 'cabinet' ? tx('Assumption of office', 'Převzetí úřadu') : initial ? routeName(entry) : term(entry)
function includes(n: Note, pattern: string) {
  return normalizeSearch([dated(n.on), topic(n.action), term(n.authority), term(n.result),
    term(n.sponsor), decisionReason(n), subject(props.cabinet, n.target, n.action, n.counterparty),
    n.bill && fiscalText(n.action, n.target, n.bill), decisionDetail(n, props.cabinet)].join(' ')).includes(pattern)
}
const matching = computed(() => {
  const pattern = normalizeSearch(query.value)
  if (!pattern) return notes.value
  return notes.value.filter(item => includes(item.latest, pattern) || item.earlier.some(n => includes(n, pattern)))
})
watch(query, () => {
  const pattern = normalizeSearch(query.value)
  expanded.value = new Set(matching.value.filter(item => !includes(item.latest, pattern)).map(item => item.key))
})
</script>

<template>
  <h3>Terms of office</h3>
  <details v-if="office.terms.length > 1">
    <summary>{{ tx('Compare governments','Porovnat vlády') }}</summary>
    <div class="term-compare">
      <table>
        <thead><tr><th>{{ tx('Term','Období') }}</th><th>Δ {{ tx('Approval','Podpora') }}</th><th>Δ {{ tx('Debt','Dluh') }}</th><th>Δ {{ tx('Population','Populace') }}</th><th>{{ tx('Kept / broken','Splněno / porušeno') }}</th></tr></thead>
        <tbody><tr v-for="(a,i) in office.terms" :key="i">
          <td>{{ label(a.party) }} · {{ dated(a.opening.on) }}</td>
          <td>{{ decimal((a.closing ?? cabinet.today).approval - a.opening.approval) }}</td>
          <td>{{ decimal((a.closing ?? cabinet.today).debt - a.opening.debt) }}</td>
          <td>{{ decimal((a.closing ?? cabinet.today).residents - a.opening.residents) }}</td>
          <td>{{ a.kept }} / {{ a.broken }}</td>
        </tr></tbody>
      </table>
    </div>
  </details>
  <article v-for="(a, i) in office.terms.slice().reverse()" :key="i" class="state-file">
    <div class="state-row">
      <b>{{ cabinet.templates.find(g => g.id === a.form)?.role && role(cabinet.templates.find(g => g.id === a.form)!) }} · {{ label(a.party) }}</b>
      <small>{{ dated(a.opening.on) }} – {{ a.closing ? dated(a.closing.on) : 'to date' }}</small>
    </div>
    <small>{{ 'Political career' }} {{ a.generation }} · {{ entryLabel(a.entry, i === office.terms.length - 1) }}
      <template v-if="a.departure"> · {{ term(a.departure) }}</template>
    </small>
    <p>{{ 'Fulfilled' }} {{ a.kept }} · {{ 'Missed' }} {{ a.broken }} · {{ 'Crises' }} {{ a.crises }}</p>
    <p v-if="a.closing && a.kept+a.broken">{{ 'Fulfilled' }} · <b>{{ Math.round(100*a.kept/(a.kept+a.broken)) }} %</b> <meter min="0" max="1" :value="a.kept/(a.kept+a.broken)" /></p>
    <p v-if="a.closing">{{ 'Approval' }} {{ decimal(a.opening.approval) }} → {{ decimal(a.closing.approval) }} %
      · {{ 'Public debt' }} {{ change(a.closing.debt - a.opening.debt) }} {{ 'million' }} {{ currency }}</p>
  </article>
  <div class="office-heading office-rule">
    <h3>Recent decisions</h3>
    <label v-if="notes.length" class="office-search">
      <OfficeIcon name="search" />
      <input v-model="query" type="search" :aria-label="search" :placeholder="search">
    </label>
  </div>
  <p v-if="!notes.length">No decisions recorded.</p>
  <p v-else-if="!matching.length">{{ tx('No matching decisions.', 'Žádné rozhodnutí neodpovídá hledání.') }}</p>
  <table v-else class="state-minutes">
    <thead><tr><th>Date</th><th>Decision</th><th>Authority</th><th>Outcome</th></tr></thead>
    <tbody v-for="{ key, latest: n, earlier, statement } in matching" :key="key">
      <tr class="record-latest">
        <td>{{ dated(n.on) }}</td>
        <th scope="row">
          {{ topic(n.action) }}
          <small v-if="n.target && (n.action !== 'budget' || !n.bill) && n.action !== 'procurement'">{{ subject(cabinet, n.target, n.action, n.counterparty) }}</small>
          <small v-if="n.bill">{{ fiscalText(n.action, n.target, n.bill) }}</small>
          <small v-if="decisionDetail(n, cabinet)">{{ decisionDetail(n, cabinet) }}</small>
          <button
            v-if="earlier.length" type="button" class="state-text record-toggle"
            :aria-expanded="expanded.has(key)" :aria-controls="'record-' + key" @click="toggle(key)"
          >
            <OfficeIcon name="chevron" />{{ tx('Earlier steps', 'Předchozí kroky') }} ({{ earlier.length }})
          </button>
        </th>
        <td>{{ term(n.authority) }}<small>{{ term(n.sponsor) }}</small></td>
        <td>
          <DecisionOutcome :n="n" :currency="currency" />
          <button v-if="statement" type="button" class="state-text office-link record-review" @click="emit('review', statement)">
            {{ statement.mode === 'paid' ? tx('View payments', 'Ukázat výdaje') : tx('View receipts', 'Ukázat příjmy') }}
            <OfficeIcon name="arrow" />
          </button>
        </td>
      </tr>
      <tr v-if="earlier.length" v-show="expanded.has(key)" :id="'record-' + key" class="record-steps">
        <td colspan="4">
          <ol :aria-label="topic(n.action)">
            <li v-for="(step, index) in earlier" :key="index">
              <time :datetime="step.on">{{ dated(step.on) }}</time>
              <span>{{ term(step.authority) }}<small>{{ term(step.sponsor) }}</small></span>
              <div><DecisionOutcome :n="step" :currency="currency" /></div>
            </li>
          </ol>
        </td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
.office-search { width: min(100%, 22em) }
.state-minutes thead th:nth-child(2) { text-align:left }
.government-window button.record-toggle { display: flex; margin-top: .3em; font-weight: 500; font-size: .95em; align-items: center; gap: .25em }
.government-window button.record-review { display: flex; margin: .4em 0 0 auto; font-size: .95em }
.record-toggle[aria-expanded=true] .office-icon { transform: rotate(90deg) }
.state-minutes .record-steps td { background: var(--office-wash); text-align: left }
.record-steps ol { list-style: none; margin: 0; padding: .5em .9em .5em 1.8em }
.record-steps li { position: relative; display: grid; grid-template-columns: minmax(7em, .7fr) 1fr 1.5fr; padding: .5em 1.2em; gap: .75em; border-left: 1px solid var(--line) }
.record-steps li::before { content: ''; width: .56em; height: .56em; border: 1px solid var(--office-blue); background: var(--panel); position: absolute; top: .93em; left: 0; transform: translateX(-58%); border-radius: 50% }
.record-steps time { color: var(--muted) }
@media (max-width:620px) {
  .state-minutes .record-steps, .state-minutes .record-steps td { display: block }
  .record-steps ol { padding-left: 1.1em }
  .record-steps li { grid-template-columns: 1fr; gap: .15em; padding-inline: 1em .2em }
  .state-minutes, .state-minutes tbody { display:block }
  .state-minutes thead { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden }
  .state-minutes .record-latest {
    display:grid; grid-template-columns:minmax(0,1fr) max-content; gap:4px 8px;
    padding-block:10px; border-top:1px solid var(--line)
  }
  .state-minutes tbody :is(td,th) { padding:0; border:0; text-align:left; overflow-wrap:break-word }
  .state-minutes tbody th { grid-area:1/1; font-weight:600 }
  .state-minutes .record-latest td:first-child { grid-area:1/2; color:var(--muted); font-size:.92em }
  .state-minutes .record-latest td:nth-child(3) {
    grid-column:1/-1; display:flex; flex-wrap:wrap; gap:0 10px; align-items:baseline; color:var(--muted)
  }
  .state-minutes .record-latest td:last-child { grid-column:1/-1 }
}
</style>
<style scoped>
.term-compare { overflow:auto; max-width:100%; font-variant-numeric:tabular-nums }
</style>
