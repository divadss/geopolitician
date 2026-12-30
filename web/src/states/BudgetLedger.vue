<script setup lang="ts">
import { computed, nextTick, onMounted, ref } from 'vue'
import { change, chapter, dated, decimal, ratio, tx } from './catalog'
import { chapters, type BudgetSettlement, type Legal, type ReceiptId } from './model'
import type { Lines, StatementReview } from './transfers'
import { decisionDetail, fiscalText } from './actions'

const props = defineProps<{
  powers: Legal[]; settlement?: BudgetSettlement | null; lines: Lines; currency?: string; compact?: boolean; review?: StatementReview
}>()
const emit = defineEmits<{ decide: [id: string, target?: string] }>()
const modes = computed(() => [
  { id: 'plan', name: tx('Annual plan', 'Roční plán') },
  { id: 'paid', name: tx('Payments', 'Výdaje') },
  { id: 'revenue', name: tx('Receipts', 'Příjmy') }
] as const)
type View = typeof modes.value[number]['id']
const selected = ref<View>(props.review?.mode ?? (props.compact && props.settlement ? 'revenue' : 'plan'))
const view = computed(() => props.settlement ? selected.value : 'plan')
const dismissed = ref(false)
const reviewing = computed(() => !dismissed.value && props.review?.mode === view.value ? props.review : undefined)
const measure = computed(() => {
  const n = reviewing.value?.note
  return n?.bill ? fiscalText(n.action, n.target, n.bill) : n ? decisionDetail(n) : ''
})
const header = ref<HTMLElement>()
onMounted(() => {
  if (reviewing.value) void nextTick(() => {
    const section = header.value?.closest('.office-page')
    if (!section || !header.value) return
    header.value.focus({ preventScroll: true })
    const entries = Array.from(section.querySelectorAll('.ledger-affected'))
    const last = entries.at(-1) ?? header.value
    if (last.getBoundingClientRect().bottom > section.getBoundingClientRect().bottom)
      header.value.scrollIntoView({ block: 'start' })
  })
})
const current = computed(() => props.settlement?.current)
const previous = computed(() => props.settlement?.previous)
const annual = computed(() => view.value === 'plan')
const revenue = computed(() => view.value === 'revenue')
const compared = computed(() => !annual.value && !!previous.value)
const can = (id: string) => props.powers.some(p => p.id === id)
const receipts: Record<ReceiptId, [string, string, string?]> = {
  income: ['Income tax', 'Daň z příjmů', 'tax'],
  standard: ['Standard VAT', 'DPH v základní sazbě', 'standard'],
  reduced: ['Reduced VAT', 'DPH ve snížené sazbě', 'reduced'],
  social: ['Social contributions', 'Sociální pojištění', 'social'],
  health: ['Health contributions', 'Zdravotní pojištění', 'health'],
  excise: ['Excise duties', 'Spotřební daně', 'excise'],
  company: ['Corporate tax', 'Daň ze zisku firem', 'company'],
  property: ['Property tax', 'Majetková daň', 'property'],
  dividends: ['Dividends', 'Dividendy', 'dividend'],
  recovered: ['Back taxes', 'Vymožené nedoplatky', 'enforcement'],
  fees: ['Fees', 'Poplatky'],
  customs: ['Customs', 'Cla'],
  extraction: ['Extraction', 'Těžba'],
  production: ['Production taxes', 'Daně z výroby'],
  grants: ['Grants', 'Dotace a granty']
}
type Line = {
  id: string; label: string; total: number; prior?: number; link?: string; target?: string
}
const lines = computed(() => {
  const month = current.value
  const rows: Line[] = []
  if (month && revenue.value) {
    for (const id of Object.keys(receipts) as ReceiptId[]) {
      const [en, cs, target] = receipts[id]
      const link = target === 'tax' ? 'tax' : target ? 'levy' : undefined
      rows.push({ id, label: tx(en, cs), total: month.revenue[id] ?? 0, prior: previous.value?.revenue[id] ?? 0,
        link: link && can(link) ? link : undefined, target })
    }
  } else {
    const source = month && view.value === 'paid' ? month.chapters.map(r => ({ id: r.id, total: r.paid })) : props.lines ?? []
    for (const row of source) {
      rows.push({ ...row, label: chapter(row.id), prior: previous.value?.chapters.find(c => c.id === row.id)?.paid,
        link: chapters.includes(row.id) && can('budget') ? 'budget' : undefined, target: row.id })
    }
  }
  const targets = reviewing.value?.targets
  if (targets) {
    // Pin both sides of a transfer, preserving the original size ranking below.
    const rank = (r: Line) => r.target && targets.includes(r.target) ? targets.indexOf(r.target) : targets.length
    return rows.sort((a, b) => rank(a) - rank(b) || b.total - a.total)
  }
  return rows.sort((a, b) => b.total - a.total)
})
const amount = computed(() => lines.value.reduce((sum, line) => sum + line.total, 0))
const widest = computed(() => Math.max(0, ...lines.value.map(l => Math.abs(l.total))))
const label = computed(() => annual.value ? tx('Approved annual spending', 'Schválené roční výdaje') :
  revenue.value ? tx('Collected', 'Vybráno') : tx('Paid', 'Zaplaceno'))
const actionName = (link: string) => link === 'budget' ? tx('Fund', 'Navýšit') :
  link === 'tax' ? tx('Change income tax', 'Změnit daň z příjmů') : tx('Change levy', 'Upravit sazbu nebo výběr')
</script>

<template>
  <div class="budget-ledger" :class="{ 'budget-ledger-compact': compact }">
    <div v-if="settlement" class="ledger-modes" role="group" :aria-label="tx('Budget figures', 'Rozpočtové údaje')">
      <button
        v-for="mode in modes" :key="mode.id" type="button" class="state-text"
        :data-testid="'ledger-' + mode.id" :aria-pressed="mode.id === view" @click="selected = mode.id"
      >{{ mode.name }}</button>
    </div>
    <div class="office-heading">
      <h3>{{ label }}</h3>
      <b>{{ decimal(amount) }}<small v-if="currency"> {{ tx('m', 'mil.') }} {{ currency }}</small></b>
    </div>
    <small v-if="annual && can('budget')">{{ tx('Select a chapter to direct more funds to it.', 'Výběrem kapitoly navrhnete její navýšení.') }}</small>
    <small v-else-if="!annual && current">
      {{ tx('Closed on', 'Uzavřeno k') }} {{ dated(current.last) }}<template v-if="compared">
        · {{ tx('Change since', 'Změna od') }} {{ dated(previous?.last) }}</template>
    </small>
    <div v-if="reviewing && current" ref="header" class="ledger-review" tabindex="-1">
      <div>
        <span>{{ tx('Decision', 'Rozhodnutí') }} · <time :datetime="reviewing.note.on">{{ dated(reviewing.note.on) }}</time></span>
        <b>{{ measure }}</b>
        <small v-if="current.last < reviewing.note.on">
          {{ tx('The last statement predates this change.', 'Poslední uzávěrka tuto změnu ještě nezahrnuje.') }}
        </small>
        <small v-else>
          {{ tx('Figures cover the entire month, including other changes.', 'Částky zahrnují celý měsíc i vliv dalších změn.') }}
        </small>
      </div>
      <button type="button" class="state-text" :aria-label="tx('Clear highlight', 'Zrušit zvýraznění')" @click="dismissed = true">×</button>
    </div>
    <dl v-if="lines.length" class="office-ledger office-chapters" :data-view="view">
      <div v-for="line in lines" :key="line.id" :class="{ 'ledger-affected': line.target && reviewing?.targets.includes(line.target) }">
        <dt>
          <button
            v-if="line.link" type="button" class="state-text" :data-testid="'ledger-link-' + line.id"
            :aria-label="actionName(line.link) + ' · ' + line.label" @click="emit('decide', line.link, line.target)"
          >{{ line.label }}</button>
          <span v-else>{{ line.label }}</span>
        </dt>
        <dd>
          <span class="spending-track" aria-hidden="true">
            <i :style="{ width: (widest > 0 ? 100 * Math.abs(line.total) / widest : 0) + '%' }" />
          </span>
          <span>{{ decimal(line.total) }}</span>
          <small v-if="compared" :title="tx('Change in millions', 'Změna v milionech')">{{ line.prior == null ? '—' : change(line.total - line.prior) }}</small>
          <small v-else>{{ amount ? ratio(line.total / amount) : '—' }}</small>
        </dd>
      </div>
    </dl>
    <p v-else>{{ tx('There are no approved chapters.', 'Rozpočet zatím nemá schválené kapitoly.') }}</p>
    <small v-if="current && view === 'paid'" class="ledger-note">
      {{ tx('New obligations this month', 'Závazky za tento měsíc') }} · {{ decimal(current.due) }} {{ tx('m', 'mil.') }} {{ currency }}.
      {{ tx('Payments include settled arrears and exclude unpaid bills.', 'Ve výdajích jsou i úhrady starších závazků. Nezaplacené faktury se započtou až při úhradě.') }}
    </small>
  </div>
</template>

<style scoped>
.budget-ledger { container: ledger / inline-size; min-width: 0 }
.ledger-modes { display: flex; gap: .35em; border-bottom: 1px solid var(--line); margin-bottom: 1em }
.ledger-modes button.state-text { font-size: .94em; padding: .5em .6em; border-bottom: 3px solid transparent; text-decoration: none; flex: 1; text-align: center }
.ledger-modes button[aria-pressed="true"] { border-color: var(--office-blue); font-weight: 700; color: var(--text) }
.office-heading b { font-variant-numeric: tabular-nums }
.office-ledger.office-chapters > div { align-items: center; gap: .6em; padding-block: .37em }
.office-ledger.office-chapters dt { width: 32%; line-height: 1.24 }
.office-ledger.office-chapters dd { display: grid; align-items: center; gap: .5em; flex: 1; grid-template-columns: minmax(0, 1fr) minmax(5em, auto) minmax(4.5em, auto); white-space: nowrap }
.office-chapters small { font-weight: normal; font-size: .92em }
.spending-track { height: 7px; background: var(--line); border-radius: 1px }
.spending-track i { display: block; height: 100%; background: var(--office-blue); border-radius: inherit }
.ledger-review { scroll-margin-top: min(5em, 12vh); display: flex; justify-content: space-between; gap: .75em; margin-top: .8em; padding: .65em .8em; background: var(--office-wash); line-height: 1.5 }
.ledger-review b { display: block }
.ledger-review time { white-space: nowrap }
@container ledger (max-width: 20em) {
  .ledger-review { scroll-margin-top: .5em; padding: .5em .65em; line-height: 1.35; gap: .25em }
}
@media (max-height: 510px) {
  .ledger-review { scroll-margin-top: 2.2em; padding-block: .4em; line-height: 1.35 }
  .ledger-review b { display: inline; margin-inline-start: .7em }
  .ledger-review small { display: block }
}
.ledger-review span, .ledger-review small { color: var(--muted); font-size: .9em }
.ledger-review button.state-text { font-size: 1.35em; height: 1.7em; min-width: 1.7em; text-decoration: none }
.office-chapters > .ledger-affected { box-shadow: inset 3px 0 var(--office-blue); padding-inline: .8em; background: var(--office-wash) }
.ledger-note { display: block; margin-top: .8em; line-height: 1.5 }
.budget-ledger-compact { margin-top: .7em }
@container ledger (max-width: 25em) {
  .office-ledger.office-chapters > div { display: block; padding-block: .55em }
  .office-ledger.office-chapters dt { width: 100%; margin-bottom: 4px }
  .office-ledger.office-chapters dd { max-width: none }
  .ledger-modes button.state-text { padding-inline: .12em }
}
@container ledger (max-width: 18em) {
  .office-ledger.office-chapters dd { grid-template-columns: 1fr auto; white-space: normal }
  .spending-track { grid-column: 1 / -1; height: 4px }
  .office-ledger.office-chapters dd span { text-align: left }
}
</style>
