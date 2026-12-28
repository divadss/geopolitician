<script setup lang="ts">
import { computed, ref } from 'vue'
import type { DevelopmentHistory, DevelopmentPeriod, Region } from './api'
import { durationLabel, numberFormat, periodLabel } from './format'
import { formatMoney } from './money'
import { t } from './observer/locale'

const props = defineProps<{ history: DevelopmentHistory; region?: Region }>()
const emit = defineEmits<{ locate: [metric: 'learningGap' | 'returnRisk'] }>()
const number = numberFormat({ maximumFractionDigits: 0 }).format
const fraction = numberFormat({ maximumFractionDigits: 2 }).format
const signed = numberFormat({ maximumFractionDigits: 0, signDisplay: 'exceptZero' }).format
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 }).format
const coverage = (period: DevelopmentPeriod) => periodLabel(period.through)
const ageRatio = (p: DevelopmentPeriod) => p.workingAge > 0 ? 100 * (p.population - p.workingAge) / p.workingAge : null
const measures = [
  { title: 'Residents', value: (p: DevelopmentPeriod) => p.population, format: number },
  { title: 'Ages 15–64', value: (p: DevelopmentPeriod) => p.workingAge, format: number },
  { title: 'Ages 65+', value: (p: DevelopmentPeriod) => p.seniors, format: number },
  { title: 'Dependants per 100 aged 15–64', value: ageRatio, format: fraction },
  { title: 'Life expectancy (years)', value: (p: DevelopmentPeriod) => p.lifeExpectancy, format: fraction },
  { title: 'Real output per person per month (2000 USD)',
    value: (p: DevelopmentPeriod) => p.residentMonths > 0 ? p.realOutputUsd * 1e6 / p.residentMonths : null, format: number },
  { title: 'Technology in use / world frontier', value: (p: DevelopmentPeriod) => p.technologyShare, format: percent },
  { title: 'Missed schooling per pupil (months)', value: (p: DevelopmentPeriod) => p.pupilGap, format: fraction },
  { title: 'Schooling gap among workers (months)', value: (p: DevelopmentPeriod) => p.workerGap, format: fraction },
  { title: 'Still displaced', value: (p: DevelopmentPeriod) => p.displaced, format: number },
]
const recovery = computed(() => props.region?.district?.recovery)
const series = computed(() => [...props.history.years, props.history.current])
const year = ref('')
const measure = ref(3)
const key = (p: DevelopmentPeriod) => p.through.slice(0, 4)
const index = computed(() => {
  const match = series.value.findIndex(p => key(p) === year.value)
  return match >= 0 ? match : series.value.length - 1
})
const entry = computed(() => series.value[index.value]!)
const earlier = computed(() => series.value[index.value - 1])
const periods = computed(() => earlier.value ? [entry.value, earlier.value] : [entry.value])
const indicator = computed(() => measures[measure.value]!)
type Measure = typeof measures[number]
function display(metric: Measure, p: DevelopmentPeriod) {
  const value = metric.value(p)
  return value == null ? '—' : metric.format(value)
}

const graph = computed(() => {
  const timeline = series.value
  const values = timeline.map(indicator.value.value)
  const numbers = values.filter((x): x is number => x != null)
  if (numbers.length < 2) return
  const floor = Math.min(...numbers)
  const top = Math.max(...numbers)
  const start = Number(key(timeline[0]!))
  const span = Math.max(1, Number(key(timeline.at(-1)!)) - start)
  let path = ''
  let prev = -1
  const dots = []
  for (const [i, period] of timeline.entries()) {
    const value = values[i]
    if (value == null) continue
    const here = Number(key(period))
    const x = 6 + 308 * (here - start) / span
    const y = top === floor ? 29 : 50 - 42 * (value - floor) / (top - floor)
    // Never draw an uninterrupted growth path across a boundary change.
    const move = period.boundaryChange || here !== prev + 1
    path += (move ? 'M' : 'L') + x + ' ' + y
    dots.push({ x, y, i, period })
    prev = here
  }
  return { path, dots, start, end: start + span }
})
</script>

<template>
  <details v-if="region" class="long-term">
    <summary>{{ t('Learning and recovery') }} <span v-if="recovery">{{ durationLabel(recovery.pupilGap, 'month') }}</span></summary>
    <dl v-if="recovery">
      <div><dt>{{ t('Missed schooling per pupil (months)') }}</dt><dd>{{ fraction(recovery.pupilGap) }}</dd></div>
      <div><dt>{{ t('Missed / made up this month') }}</dt><dd>{{ fraction(recovery.missed) }} / {{ fraction(recovery.caughtUp) }}</dd></div>
      <div><dt>{{ t('Schooling gap among workers (months)') }}</dt><dd>{{ fraction(recovery.workerGap) }}</dd></div>
      <div v-if="recovery.insecurity"><dt>{{ t('Insecurity after fighting (0–100)') }}</dt><dd>{{ fraction(100 * recovery.insecurity) }}</dd></div>
      <div v-if="recovery.insecurity"><dt>{{ t('Months without major fighting') }}</dt><dd>{{ recovery.quietMonths }}</dd></div>
    </dl>
    <p v-else class="hint">{{ t('No additional school disruption recorded.') }}</p>
    <p v-if="recovery?.insecurity" class="hint">{{ t('Families return more slowly while safety remains uncertain.') }}</p>
    <div class="maps">
      <button @click="emit('locate', 'learningGap')">{{ t('Map missed schooling') }}</button>
      <button @click="emit('locate', 'returnRisk')">{{ t('Map insecurity') }}</button>
    </div>
  </details>
  <details v-else class="long-term">
    <summary>{{ t('Long-term development') }} <span>{{ key(entry) }}</span></summary>
    <div v-if="series.length > 1" class="pickers">
      <select v-model="year" :aria-label="t('Development year')">
        <option value="">{{ t('Latest') }} · {{ key(history.current) }}</option>
        <option v-for="p in [...history.years].reverse()" :key="p.through" :value="key(p)">
          {{ key(p) }}{{ p.months < 12 ? ' · ' + durationLabel(p.months, 'month') : '' }}
        </option>
      </select>
      <select v-model="measure" :aria-label="t('Development indicator')">
        <option v-for="(row, i) of measures" :key="row.title" :value="i">{{ t(row.title) }}</option>
      </select>
    </div>
    <div v-if="graph" class="trend">
      <div class="range">
        <span>{{ t(indicator.title) }}</span>
        <strong>{{ key(entry) }} · {{ display(indicator, entry) }}</strong>
      </div>
      <svg viewBox="0 0 320 58" role="img" :aria-label="t(indicator.title) + ' · ' + graph.start + '–' + graph.end">
        <path d="M6 8H314 M6 29H314 M6 50H314" stroke="var(--line)" stroke-dasharray="2,3" />
        <path :d="graph.path" fill="none" stroke="var(--mint)" stroke-width="1.7" />
        <circle
          v-for="dot in graph.dots" :key="dot.i" :cx="dot.x" :cy="dot.y"
          :r="index === dot.i ? 4 : 2.4" :fill="index === dot.i ? 'var(--gold)' : 'var(--mint)'"
        >
          <title>{{ coverage(dot.period) }} · {{ display(indicator, dot.period) }}</title>
        </circle>
      </svg>
      <div class="range"><span>{{ graph.start }}</span><span>{{ graph.end }}</span></div>
    </div>
    <p v-if="entry.boundaryChange" class="boundary">
      {{ t('The area covered by these accounts changed during this period.') }}
    </p>
    <table :aria-label="t('Development by year')">
      <thead><tr>
        <th scope="col">{{ t('At period end') }}</th>
        <th v-for="p in periods" :key="p.through" scope="col">{{ coverage(p) }}</th>
      </tr></thead>
      <tbody>
        <tr v-for="(row, i) in measures" :key="row.title" :class="{ chosen: series.length > 1 && i === measure }">
          <th scope="row">
            <button v-if="series.length > 1" :aria-pressed="measure === i" @click="measure = i">{{ t(row.title) }}</button>
            <template v-else>{{ t(row.title) }}</template>
          </th>
          <td v-for="p in periods" :key="p.through">{{ display(row, p) }}</td>
        </tr>
      </tbody>
    </table>
    <h4>{{ t('Changes during the period') }} · {{ durationLabel(entry.months, 'month') }}</h4>
    <dl>
      <div><dt>{{ t('Population change') }}</dt><dd>{{ signed(entry.population - entry.openingPopulation) }}</dd></div>
      <div><dt>{{ t('Births / deaths') }}</dt><dd>{{ number(entry.births) }} / {{ number(entry.deaths) }}</dd></div>
      <div><dt>{{ t('Net migration') }}</dt><dd>{{ signed(entry.netMigration) }}</dd></div>
      <div v-if="entry.boundaryChange"><dt>{{ t('Changes in territory') }}</dt><dd>{{ signed(entry.territoryChange) }}</dd></div>
      <div v-if="entry.otherChange"><dt>{{ t('Other population changes') }}</dt><dd>{{ signed(entry.otherChange) }}</dd></div>
      <div><dt>{{ t('Turned 15 / turned 65') }}</dt><dd>{{ number(entry.turned15) }} / {{ number(entry.turned65) }}</dd></div>
      <div v-if="entry.returned"><dt>{{ t('Returned home') }}</dt><dd>{{ number(entry.returned) }}</dd></div>
      <div v-if="entry.repairSpendingUsd"><dt>{{ t('Repair spending') }}</dt><dd>{{ formatMoney(entry.repairSpendingUsd, 'USD', 1) }}</dd></div>
    </dl>
    <p v-if="entry.otherChange" class="hint">
      {{ t('Other changes include direct war deaths, internal displacement and population adjustments.') }}
    </p>
    <p class="hint">{{ t('Output is a monthly average. Schooling gaps count additional time lost since the start.') }}</p>
    <div v-if="index === series.length - 1" class="maps">
      <button @click="emit('locate', 'learningGap')">{{ t('Map missed schooling') }}</button>
      <button @click="emit('locate', 'returnRisk')">{{ t('Map insecurity') }}</button>
    </div>
  </details>
</template>

<style scoped>
.long-term { border-block: 1px solid var(--line); padding: 9px 0; font-variant-numeric: tabular-nums; min-width: 0; }
summary { display: list-item; cursor: pointer; font-weight: 650; line-height: 1.5; }
summary span { float: right; color: var(--mint); font-weight: 500; }
.pickers { display: grid; grid-template-columns: minmax(0, .9fr) minmax(0, 1.5fr); gap: 6px; margin-block: 9px; }
select { width: 100%; min-width: 0; font-size: .9em; }
.range, dl div { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 4px 8px; align-items: baseline; }
.range, .hint, .boundary { color: var(--muted); line-height: 1.45; font-size: .87em; }
.boundary, .range strong { color: var(--gold); }
.trend { margin: 10px 0; }
.trend svg { display: block; width: 100%; max-height: 136px; }
table { width: 100%; table-layout: fixed; font-size: .91em; margin: 8px 0; }
table :is(th,td) { text-align: right; padding: 6px 3px; white-space: normal; overflow-wrap: anywhere; line-height: 1.32; }
table th:first-child { width: 43%; text-align: left; }
tbody th { font-weight: 400; }
tbody button { display: block; width: 100%; text-align: left; min-height: 24px; padding: 0; font: inherit; color: inherit; background: none; border: 0; }
tbody button:hover { text-decoration: underline; }
.chosen > * { color: var(--mint); background: var(--raised); }
h4 { font-size: 1em; margin: 12px 0 6px; }
dl { margin: 8px 0; font-size: .94em; }
dl div { padding: 4px 0; }
dd { margin: 0 0 0 auto; text-align: right; }
.maps { display: flex; flex-wrap: wrap; gap: 6px; }
.maps button { flex: 1 1 120px; white-space: normal; font-size: .91em; min-height: 36px; }
</style>
