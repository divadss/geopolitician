<script setup lang="ts">
import { computed, ref } from 'vue'
import { change, chapter, decimal, tx } from './catalog'
import { chapters } from './model'
import { adjustment, funded, validTransfer, type Lines, type Transfer } from './transfers'
import OfficeIcon from './OfficeIcon.vue'

const props = withDefaults(defineProps<{
  lines: Lines; destinations?: string[]; limit?: number; currency?: string
}>(), { destinations: () => chapters, limit: 20, currency: undefined })
const source = defineModel<string>('source', { required: true })
const destination = defineModel<string>('destination', { required: true })
const share = defineModel<number>('share', { required: true })
const current = computed(() => ({ source: source.value, destination: destination.value, share: share.value }))
const sources = computed(() => funded(props.lines))
const targets = computed(() => props.destinations.filter(id => props.lines?.some(l => l.id === id)))
const valid = (draft: Transfer) => validTransfer(props.lines, draft, props.destinations, props.limit)
const alternative = ref<Transfer>()
const active = ref<'A' | 'B'>('A')
const columns = computed(() => {
  if (!alternative.value) return [current.value]
  return active.value === 'A' ? [current.value, alternative.value] : [alternative.value, current.value]
})
const rows = computed(() => {
  const ids = new Set(columns.value.flatMap(d => [d.source, d.destination]))
  return [...ids].flatMap(id => props.lines?.find(l => l.id === id) ?? [])
})
const wideNumbers = computed(() => rows.value.some(line => decimal(line.total * 1.21).length > 10))
const draftLabel = (draft: Transfer, index: number) => {
  const name = alternative.value ? index === 0 ? 'A' : 'B' : tx('Proposed', 'Návrh')
  return name + ' · ' + (valid(draft) ? draft.share + ' %' : tx('Check', 'Opravit'))
}
const eligible = computed(() => valid(current.value))
const transfer = computed(() => eligible.value ? adjustment(destination.value, props.lines, current.value) : 0)
function compare() {
  if (!eligible.value) return
  alternative.value = { ...current.value }
  active.value = 'B'
}
function select(label: 'A' | 'B') {
  if (!alternative.value || label === active.value) return
  const swap = alternative.value
  alternative.value = { ...current.value }
  active.value = label
  source.value = swap.source
  destination.value = swap.destination
  share.value = swap.share
}
function reverse() {
  const before = source.value
  source.value = destination.value
  destination.value = before
}
function single() {
  alternative.value = undefined
  active.value = 'A'
}
</script>

<template>
  <div class="budget-transfer">
    <div v-if="alternative" class="transfer-toggle">
      <button
        v-for="k in (['A','B'] as const)" :key="k" type="button" :data-draft="k"
        :aria-pressed="active === k" @click="select(k)"
      >
        {{ tx('Option', 'Varianta') }} {{ k }}
      </button>
      <button type="button" class="state-text" @click="single">{{ tx('Keep only', 'Ponechat jen') }} {{ active }}</button>
    </div>
    <div class="transfer-fields">
      <label>From chapter
        <select v-model="source" required data-testid="transfer-source">
          <option v-for="a in sources" :key="a.id" :value="a.id" :disabled="a.id === destination">{{ chapter(a.id) }}</option>
        </select>
      </label>
      <button
        v-if="targets.length > 1" type="button" class="transfer-reverse"
        :aria-label="tx('Reverse transfer', 'Obrátit směr přesunu')" :title="tx('Reverse transfer', 'Obrátit směr přesunu')"
        :disabled="!valid({ source: destination, destination: source, share })"
        @click="reverse"
      ><OfficeIcon name="swap" /></button>
      <label>To chapter
        <select v-model="destination" :disabled="targets.length === 1" required data-testid="transfer-destination">
          <option v-for="key in targets" :key="key" :value="key" :disabled="key === source">{{ chapter(key) }}</option>
        </select>
      </label>
    </div>
    <div class="transfer-share">
      <label>
        {{ tx('Share of source', 'Podíl zdrojové kapitoly') }} (1–{{ limit }} %)
        <input v-model.number="share" type="range" min="1" :max="limit" step="1">
      </label>
      <label>{{ tx('Share', 'Podíl') }} (%)
        <input v-model.number="share" required type="number" min="1" :max="limit" step="1" data-testid="transfer-share">
      </label>
    </div>
    <p v-if="!eligible" class="state-negative">
      {{ !source || !sources.some(l => l.id === source && l.id !== destination)
        ? tx('Select a funded chapter as the source.', 'Vyberte zdrojovou kapitolu s kladným rozpočtem.')
        : tx('Check the destination and the allowed share.', 'Zkontrolujte cílovou kapitolu a povolený podíl.') }}
    </p>
    <template v-else>
      <div class="transfer-total" aria-live="polite">
        <span>{{ 'Appropriation transfer' }}<template v-if="alternative"> · {{ active }}</template></span>
        <b>{{ decimal(transfer) }} {{ 'million' }} {{ currency }}</b>
      </div>
      <table class="transfer-preview" :class="{ 'wide-numbers': wideNumbers }" data-testid="transfer-preview">
        <thead>
          <tr>
            <th>{{ tx('Chapter', 'Kapitola') }}</th>
            <th>{{ tx('Now', 'Nyní') }}</th>
            <th v-for="(draft, i) in columns" :key="i" :class="{ 'draft-active': draft === current }">
              {{ draftLabel(draft, i) }}
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="line in rows" :key="line.id" :data-line="line.id">
            <th scope="row">{{ chapter(line.id) }}</th>
            <td :data-caption="tx('Now', 'Nyní')">{{ decimal(line.total) }}</td>
            <td v-for="(draft, i) in columns" :key="i" :data-caption="draftLabel(draft, i)" :class="{ 'draft-active': draft === current }">
              {{ valid(draft) ? decimal(line.total + adjustment(line.id, lines, draft)) : '—' }}
              <small v-if="valid(draft) && adjustment(line.id, lines, draft) !== 0" :class="draft.source === line.id ? 'state-negative' : 'state-positive'">
                {{ change(adjustment(line.id, lines, draft)) }}
              </small>
            </td>
          </tr>
        </tbody>
      </table>
      <small v-if="[source, destination].includes('Defence')">{{ tx('The standing military budget also sets the limit for equipment orders. Actual spending depends on force activity.',
                                                                    'Z rozpočtu obrany vychází i limit nákupů techniky. Čerpání záleží na nasazení armády.') }}</small>
      <small v-if="[source, destination].includes('Emergency')">{{ tx('Contingency funds are released with an approved crisis budget.',
                                                                      'Z rezervy lze čerpat po schválení krizového rozpočtu.') }}</small>
      <small v-if="[source, destination].includes('Maintenance')">{{ tx('Maintenance pays for repairs as needed. Unused capacity does not trigger a payment.',
                                                                        'Údržba se platí podle potřeby oprav. Nevyužitý limit zůstává neutracený.') }}</small>
      <button v-if="!alternative" type="button" class="state-text office-link" data-testid="compare-transfer" @click="compare">
        <OfficeIcon name="plus" />{{ tx('Keep A and try option B', 'Uložit A a zkusit variantu B') }}
      </button>
    </template>
    <small v-if="alternative">
      {{ tx('Only the selected option is submitted', 'K předložení je vybrána pouze varianta') }} {{ active }}.
      {{ tx('Switch between A and B to edit each one.', 'Přepnutím mezi A a B upravíte každou zvlášť.') }}
    </small>
  </div>
</template>

<style scoped>
.budget-transfer { container: transfer / inline-size; margin: 0 0 1em }
.transfer-fields, .transfer-toggle, .transfer-total, .transfer-share { display: flex; align-items: end; gap: .75em; margin-bottom: .85em }
.transfer-fields label, .transfer-share label:first-child { flex: 1; align-self: stretch }
.transfer-share label:last-child { width: 7em }
.transfer-toggle, .transfer-total { align-items: center; flex-wrap: wrap }
.transfer-toggle .state-text { margin-left: auto }
.transfer-toggle button[aria-pressed=true] { border-color: var(--mint); background: var(--office-active); color: var(--mint); font-weight: 600 }
.transfer-reverse { padding: .3em; min-width: 36px; min-height: 36px }
.transfer-total { justify-content: space-between; gap: 4px; margin-bottom: .45em }
.transfer-total b { font-size: 1.1em }
.transfer-share input[type=range] { appearance: auto; padding: 0; cursor: pointer; margin: 0; accent-color: var(--office-blue); background: transparent; border: 0 }
.transfer-preview { width: 100%; font-variant-numeric: tabular-nums }
.transfer-preview :is(th,td) { text-align: right; padding: 7px; overflow-wrap: anywhere }
.transfer-preview :is(th,td):first-child { text-align: left; width: 27% }
.transfer-preview .draft-active { background: var(--office-wash); font-weight: 650; color: var(--text) }
.transfer-preview small { font-size: .88em }
@container transfer (max-width: 30em) {
  .transfer-fields { display: grid; grid-template-columns: minmax(0,1fr) auto; gap: 8px }
  .transfer-fields label { grid-column: 1 }
  .transfer-fields:not(:has(.transfer-reverse)) label { grid-column: 1/-1 }
  .transfer-reverse { grid-column: 2; grid-row: 1/3; align-self: center }
  .transfer-preview, .transfer-preview thead, .transfer-preview tbody { display: block }
  .transfer-preview tr { display: grid; grid-template-columns: repeat(2, minmax(0,1fr)) }
  .transfer-preview tr:has(:nth-child(4)) { grid-template-columns: repeat(3, minmax(0,1fr)) }
  .transfer-preview tbody tr > th:first-child { grid-column: 1 / -1; width: 100%; border: 0; font-weight: 600 }
  .transfer-preview thead th:first-child { display: none }
  .transfer-preview :is(th,td) { padding: .4em .22em; white-space: normal }
  .transfer-preview tbody td { text-align: right }
}
@container transfer (max-width: 46em) {
  .transfer-preview.wide-numbers, .wide-numbers tbody, .wide-numbers tr { display: block }
  .wide-numbers thead { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%) }
  .wide-numbers tbody tr > th:first-child { display: block; width: 100%; padding: .7em 0 .35em; border-bottom: 0 }
  .wide-numbers tbody td { display: block; padding: .3em .45em; text-align: right }
  .wide-numbers td::before { content: attr(data-caption); color: var(--muted); float: left; font-weight: normal }
}
@container transfer (max-width: 20em) {
  .transfer-preview { font-size: .83em }
  .transfer-preview small { font-size: .95em }
  .transfer-toggle { gap: .5em }
  .transfer-toggle button { padding: .44em }
  .transfer-toggle .state-text { margin: 0 }
}
</style>
