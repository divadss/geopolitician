<script setup lang="ts">
import CountryField from './CountryField.vue'
import { computed, ref, shallowRef, watch } from 'vue'
import { request, type Country } from './api'
import { displayCountry } from './observer/preferences'
import { t } from './observer/locale'
import {
  institutions, points, relationship, shareOfSeats, structure, translated,
  type ConstitutionalComparison, type ConstitutionalSummary,
} from './institutions'

const props = defineProps<{
  countries: Country[]; country: Country; worldId: string; branch: string; date: string; archive: string
}>()
const options = computed(() => props.countries.filter(c => c.id !== props.country.id)
  .map(c => ({ id: c.id, label: displayCountry(c) })).sort((a, b) => a.label.localeCompare(b.label)))
const selected = ref('')
const reading = shallowRef<ConstitutionalComparison>()
const retry = ref(0)
const failed = ref(false)
const pending = ref(false)
const preferred = ref<'actual' | 'legal' | 'trust'>('actual')
const name = (id: string) => options.value.find(item => item.id === id)?.label ?? id
const fields: [string, (c: ConstitutionalSummary) => string][] = [
  ['Political rights and competition', s => t(s.level)],
  ['State form', s => t(s.form)],
  ['Territorial organization', s => translated(s.structure, structure)],
  ['System of government', s => translated(s.system)],
  ['Status of institutions', s => t(s.suspended ? 'Suspended' : s.emergency ? 'State of emergency' : 'In effect')],
  ['Succession', s => translated(s.succession)],
  ['Executive and legislature', s => translated(s.relationship, relationship)],
  ['Seats backing the cabinet', shareOfSeats],
  ['Legitimacy', s => points(s.legitimacy)], ['Stability', s => points(s.stability)],
  ['Decision capacity', s => points(s.capacity)], ['Information distortion', s => points(s.distortion)],
]
const comparison = computed(() => {
  const snapshot = reading.value
  return snapshot?.left.id === props.country.id && snapshot.right.id === selected.value &&
    snapshot.branchId === props.branch && (!props.archive || snapshot.date === props.archive) ? snapshot : null
})
const measure = computed({
  get: () => !comparison.value?.left[preferred.value] && !comparison.value?.right[preferred.value]
    ? 'legal' : preferred.value,
  set: (value: 'actual' | 'legal' | 'trust') => { preferred.value = value },
})
const comparisons = computed(() => {
  const snapshot = comparison.value
  return snapshot ? fields.map(([title, get]) => ({
    title, first: get(snapshot.left), second: get(snapshot.right),
  })).filter(row => row.first !== '—' || row.second !== '—') : []
})
// One read for both sides on opening, new month, archive selection or manual
// refresh. Animation frames and live clock ticks do not trigger requests.
watch([selected, () => props.country.id, () => props.worldId, () => props.archive,
  () => props.branch, () => props.date.slice(0, 7), retry],
async ([second, first, id, archive, branch], _, cleanup) => {
  failed.value = false
  pending.value = false
  if (!second || !id || !first || second === first) {
    reading.value = undefined
    return
  }
  const controller = new AbortController()
  cleanup(() => controller.abort())
  const params = new URLSearchParams({ first, second })
  if (archive) params.set('date', archive)
  pending.value = true
  try {
    const row = await request<ConstitutionalComparison>('/' + encodeURIComponent(id) + '/institutions?' + params,
      { signal: controller.signal })
    if (!controller.signal.aborted) {
      if (row.branchId !== branch || (archive && row.date !== archive)) failed.value = true
      else reading.value = row
    }
  } catch {
    if (!controller.signal.aborted) failed.value = true
  } finally {
    if (!controller.signal.aborted) pending.value = false
  }
})
</script>

<template>
  <div class="comparison">
    <label class="picker">
      {{ t('Comparison country') }}
      <CountryField>
        <select v-model="selected">
          <option value="">{{ t('Choose a country') }}</option>
          <option v-for="item in options" :key="item.id" :value="item.id">{{ item.label }}</option>
        </select>
      </CountryField>
    </label>
    <p v-if="failed" role="status">
      {{ t('Comparison unavailable for the selected date.') }}
      <button type="button" @click="retry++">{{ t('Retry') }}</button>
    </p>
    <span v-else-if="pending" role="status">{{ t('Loading comparison…') }}</span>
    <template v-if="comparison && !failed">
      <div class="compare-date">
        <time :datetime="comparison.date">{{ t(comparison.date) }}</time>
        <button v-if="!archive" type="button" :disabled="pending" @click="retry++">{{ t('Refresh') }}</button>
      </div>
      <table :aria-label="t('Comparison of institutions')">
        <thead>
          <tr>
            <th scope="col">{{ t('Indicator') }}</th>
            <th scope="col">{{ displayCountry(country) }}</th>
            <th scope="col">{{ name(comparison.right.id) }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="{ title, first, second } in comparisons" :key="title">
            <th scope="row">{{ t(title) }}</th>
            <td>{{ first }}</td>
            <td>{{ second }}</td>
          </tr>
        </tbody>
      </table>
      <label class="picker">
        {{ t('Institutional comparison') }}
        <select v-model="measure">
          <option value="actual" :disabled="!comparison.left.actual && !comparison.right.actual">{{ t('Actual influence') }}</option>
          <option value="legal">{{ t('Legal authority') }}</option>
          <option value="trust" :disabled="!comparison.left.trust && !comparison.right.trust">{{ t('Trust') }}</option>
        </select>
      </label>
      <p v-if="(!comparison.left.actual && comparison.left.legal) || (!comparison.right.actual && comparison.right.legal)" class="comparison-note">
        {{ t('Actual influence and trust appear after the first monthly review.') }}
      </p>
      <table :aria-label="t('Power by institution')">
        <thead>
          <tr>
            <th scope="col">{{ t('Institution') }}</th>
            <th scope="col">{{ displayCountry(country) }}</th>
            <th scope="col">{{ name(comparison.right.id) }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="[key, title] in institutions" :key="key">
            <th scope="row">{{ t(title) }}</th>
            <td v-for="state in [comparison.left, comparison.right]" :key="state.id">
              {{ points(state[measure]?.[key]) }}
              <span v-if="state[measure]" aria-hidden="true"><i :style="{width: (state[measure]?.[key] ?? 0) + '%'}" /></span>
            </td>
          </tr>
        </tbody>
      </table>
    </template>
  </div>
</template>

<style scoped>
.comparison { min-width: 0; overflow-wrap: anywhere; font-variant-numeric: tabular-nums; }
.picker { margin-block: 12px 8px; display: grid; gap: 5px; font-size: .82rem; }
.picker select { max-width: 100%; min-width: 0; width: 100%; min-height: 40px; }
.compare-date { display: flex; justify-content: space-between; gap: .4rem; align-items: center; margin: 8px 0; }
.comparison table { width: 100%; table-layout: fixed; font-size: .79rem; }
.comparison th, .comparison td { text-align: left; vertical-align: top; white-space: normal; overflow-wrap: anywhere; padding: 8px 4px; }
.comparison thead th { font-weight: 650; }
.comparison tr > :nth-child(2) { color: var(--ok); }
.comparison tr > :nth-child(3) { color: var(--gold); }
.comparison td span { display: block; margin-top: 5px; height: 4px; background: var(--line); }
.comparison td i { display: block; height: 100%; background: currentColor; }
</style>
