<script setup lang="ts">
import CreditButton from './CreditButton.vue'
import { percentLabel, numberFormat, dateFormat } from './format'
import { computed, ref, watch, nextTick } from 'vue'
import type { PublicSafety, Region, SafetyMonth } from './api'
import { formatMoney } from './money'
import { localPlace } from './observer/place-names'

const props = defineProps<{ report: PublicSafety; currency: string; unitsPerDollar: number; region?: Region;
  location: (id: string) => string; focusedIssue?: string }>()
const emit = defineEmits<{ cause: [id: string] }>()
const view = ref<'crime' | 'justice' | 'civic'>('crime')
watch(() => props.focusedIssue, id => { if (id) {
    view.value = 'civic'
    void nextTick(() => document.getElementById('active-civic-case')?.scrollIntoView({block:'nearest'}))
  } }, { immediate: true })
const selectedMonth = ref('')
const number = numberFormat({ maximumFractionDigits: 2 })
const signed = numberFormat({ signDisplay: 'always' })
const date = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' })
const monthFormat = dateFormat({ month: 'long', year: 'numeric', timeZone: 'UTC' })
const shortMonth = dateFormat({ month: 'short', year: 'numeric', timeZone: 'UTC' })
const latest = computed(() => props.report.months.find(item => item.month === selectedMonth.value) ?? props.report.months.at(-1))
const previous = computed(() => props.report.months.filter(item => item.month < (latest.value?.month ?? '')).at(-1))
const trends = computed(() => props.report.months.map(item => ({
  month: item.month, incidents: total(item, 'incidents'), recorded: total(item, 'recorded'), trust: item.policeTrust,
})))
const peak = computed(() => Math.max(1, ...trends.value.map(item => Math.max(item.recorded, item.incidents))))
const justice = computed(() => {
  const item = latest.value
  if (!item) return []
  return [
    ['Police staff (full-time equivalents)', number.format(item.policeFte)],
    ['Police processing capacity', number.format(item.policeCapacity)],
    ['Police cases closed', number.format(item.policeClosed)],
    ['Closed without clearance', number.format(item.policeClosed - item.policeCleared)],
    ['Open police cases', number.format(item.policeOpen)],
    ['Referrals sent to court', number.format(item.courtReferred)],
    ['Referrals accepted this month', number.format(item.courtAcceptedReferrals)],
    ['Other court intake', number.format(item.courtOtherIntake)],
    ['Court processing capacity', number.format(item.courtCapacity)],
    ['Court cases closed', number.format(item.courtClosed)],
    ['Court closures without conviction', number.format(item.courtClosed - item.courtConvictions)],
    ['Open court cases', number.format(item.courtOpen)],
    ['Public safety allocation', money(item.funding)],
    ['Cleared within 12 months', item.cohortIntake && item.cohortCleared !== null
      ? percentage(item.cohortCleared / item.cohortIntake) : 'Awaiting a full cohort'],
  ] as const
})

function total(item: SafetyMonth, key: 'incidents' | 'reports' | 'recorded') {
  return item.crime.reduce((sum, group) => sum + group[key], 0)
}
const percentage = percentLabel
function money(value: number) { return formatMoney(value, props.currency, props.unitsPerDollar) }
function day(value: string) { return date.format(new Date(value + 'T00:00:00Z')) }
function month(value: string) { return monthFormat.format(new Date(value + 'T00:00:00Z')) }
</script>

<template>
  <section class="safety" aria-label="Public safety and civic life">
    <h3>Public safety and civic life</h3>
    <p v-if="region && view !== 'civic'" class="comparison-note">Crime and justice totals cover {{ report.territory }}.</p>
    <div class="tabs" role="group" aria-label="Public safety view">
      <button :aria-pressed="view === 'crime'" @click="view = 'crime'">Crime</button>
      <button :aria-pressed="view === 'justice'" @click="view = 'justice'">Police and courts</button>
      <button :aria-pressed="view === 'civic'" @click="view = 'civic'">Civic life</button>
    </div>

    <template v-if="view === 'civic'">
      <h4 v-if="region">{{ localPlace(region.name) }}</h4>
      <p v-if="!report.issues.length" class="comparison-note">No civic issues have been recorded.</p>
      <details v-for="issue in report.issues" :id="issue.id===focusedIssue ? 'active-civic-case' : undefined" :key="issue.id" class="ballot" :open="issue.id === focusedIssue || undefined">
        <summary><span v-if="!region">{{ location(issue.regionId) }} · </span>{{ issue.status }} · {{ issue.request }}</summary>
        <dl aria-label="Civic response">
          <div><dt>Responsible authority</dt><dd>{{ issue.authority }}</dd></div>
          <div v-if="issue.reviewOn !== '9999-12-31'"><dt>Next review</dt><dd>{{ day(issue.reviewOn) }}</dd></div>
          <div v-if="issue.committedFunding"><dt>Committed</dt><dd>{{ money(issue.committedFunding) }}</dd></div>
          <div v-if="issue.fulfilledFunding"><dt>Spent on the commitment</dt><dd>{{ money(issue.fulfilledFunding) }}</dd></div>
        </dl>
        <ol class="civic-timeline">
          <li v-for="episode in issue.timeline" :key="episode.date + episode.kind">
            <time :datetime="episode.date">{{ day(episode.date) }}</time>
            <b>{{ episode.kind }}</b>
            <p>{{ episode.detail }}</p>
            <p v-if="episode.lowAttendance !== null && episode.highAttendance !== null">
              Attendance {{ number.format(episode.lowAttendance) }}–{{ number.format(episode.highAttendance) }}
            </p>
            <p v-if="episode.interruptedHours">{{ number.format(episode.interruptedHours) }} net interrupted hours</p>
            <button v-if="episode.causeId" class="text-button" @click="emit('cause', episode.causeId)">Trace the cause</button>
          </li>
        </ol>
      </details>
    </template>
    <p v-else-if="!latest" class="comparison-note">The first report is published after the monthly close.</p>
    <template v-else>
      <label class="safety-period">Reporting month
        <select v-model="selectedMonth">
          <option value="">Latest report</option>
          <option v-for="item in [...report.months].reverse()" :key="item.month" :value="item.month">{{ month(item.month) }}</option>
        </select>
      </label>
      <p class="comparison-note">{{ month(latest.month) }} · Published {{ day(latest.published) }}</p>
      <template v-if="view === 'crime'">
        <table aria-label="Crime reporting">
          <thead><tr><th scope="col">Category</th><th scope="col">Incidents</th><th scope="col">Reported</th><th scope="col">Recorded</th></tr></thead>
          <tbody>
            <tr v-for="group in latest.crime" :key="group.category">
              <th scope="row">{{ group.category }}</th>
              <td>{{ number.format(group.incidents) }}</td><td>{{ number.format(group.reports) }}</td><td>{{ number.format(group.recorded) }}</td>
            </tr>
          </tbody>
          <tfoot>
            <tr><th scope="row">Tracked categories</th><td>{{ number.format(total(latest, 'incidents')) }}</td>
              <td>{{ number.format(total(latest, 'reports')) }}</td><td>{{ number.format(total(latest, 'recorded')) }}</td></tr>
            <tr v-if="previous"><th scope="row">Change from previous month</th>
              <td>{{ signed.format(total(latest, 'incidents') - total(previous, 'incidents')) }}</td>
              <td>{{ signed.format(total(latest, 'reports') - total(previous, 'reports')) }}</td>
              <td>{{ signed.format(total(latest, 'recorded') - total(previous, 'recorded')) }}</td></tr>
          </tfoot>
        </table>
        <dl aria-label="Reporting and public confidence">
          <div><dt>Reporting rate</dt><dd>{{ percentage(latest.reporting) }}</dd></div>
          <div><dt>Recording rate</dt><dd>{{ percentage(latest.recording) }}</dd></div>
          <div><dt>Sense of safety</dt><dd>{{ number.format(latest.senseOfSafety) }} / 100<CreditButton v-if="latest === report.months.at(-1)" metric="safety" /></dd></div>
          <div><dt>Trust in police</dt><dd>{{ number.format(latest.policeTrust) }} / 100<CreditButton v-if="latest === report.months.at(-1)" metric="police" /></dd></div>
          <div><dt>Trust in courts</dt><dd>{{ number.format(latest.courtTrust) }} / 100<CreditButton v-if="latest === report.months.at(-1)" metric="court" /></dd></div>
          <div v-if="report.summary.recordedPer100k !== null"><dt>Recorded per 100,000 in 12 months <small v-if="report.months.length">{{ month(report.months[0]!.month) }} – {{ month(report.months.at(-1)!.month) }}</small></dt>
            <dd>{{ number.format(report.summary.recordedPer100k) }}</dd></div>
          <div v-else><dt>Recorded per 100,000 in 12 months</dt><dd>{{ report.months.length }} / 12 months</dd></div>
        </dl>
        <details v-if="trends.length > 1" class="ballot">
          <summary>Monthly trends</summary>
          <table aria-label="Monthly safety trends">
            <thead><tr><th scope="col">Month</th><th scope="col">Incidents</th><th scope="col">Recorded</th><th scope="col">Police trust</th></tr></thead>
            <tbody><tr v-for="point in trends" :key="point.month">
              <th scope="row"><button class="text-button" :aria-pressed="point.month === latest.month" @click="selectedMonth = point.month">{{ shortMonth.format(new Date(point.month + 'T00:00:00Z')) }}</button></th>
              <td><meter :max="peak" :value="point.incidents">{{ point.incidents }}</meter>{{ number.format(point.incidents) }}</td>
              <td><meter :max="peak" :value="point.recorded">{{ point.recorded }}</meter>{{ number.format(point.recorded) }}</td>
              <td><meter max="100" :value="point.trust">{{ point.trust }}</meter>{{ number.format(point.trust) }} / 100</td>
            </tr></tbody>
          </table>
        </details>
      </template>
      <dl v-else aria-label="Police and court monthly balance">
        <div v-for="[label, value] in justice" :key="label"><dt>{{ label }}</dt><dd>{{ value }}</dd></div>
      </dl>
    </template>
  </section>
</template>

<style scoped>
.tabs { display: flex; gap: 5px; flex-wrap: wrap; margin-block: 10px 14px; }
.tabs button { flex: 1 0 auto; padding: 6px; font-size: 13px; }
.tabs button[aria-pressed="true"] { color: var(--mint); background: #29423f; border-color: #588579; font-weight: 600; }
.safety-period { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 5px; font-size: 12px; }
.safety-period select { min-height: 28px; }
.safety meter { display: block; width: min(100%, 70px); height: 7px; margin-left: auto; accent-color: var(--mint); }
.civic-timeline { display: grid; gap: 8px; padding-left: 20px; }
.civic-timeline time { display: block; color: var(--muted); font-size: 11px; }
.civic-timeline li { display: list-item; border-top: 0; padding: 2px 0; }
.civic-timeline p { margin: 3px 0; }
</style>
