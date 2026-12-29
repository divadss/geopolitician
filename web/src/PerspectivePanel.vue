<script setup lang="ts">
import CountryField from './CountryField.vue'
import { computed, onMounted, ref, watch } from 'vue'
import type { AtlasCountry, CountryComparison, CountryPerspective } from './api'
import { dateFormat, durationLabel, numberFormat } from './format'
import { flagAsset } from './map-assets'
import { t } from './observer/locale'
import { displayCountry } from './observer/preferences'
import { localTerritory } from './observer/place-names'
import { fields, figure, interval, observerColor, unknownColor, type AssessmentField, type PerspectiveMode } from './observer/perspective'
import type { Theme } from './observer/atlas'
import AgreementList from './AgreementList.vue'
import DiplomaticContacts from './DiplomaticContacts.vue'

const props = defineProps<{
  countries: AtlasCountry[]; report?: CountryPerspective; comparison?: CountryComparison
  pending: boolean; failed: boolean; chart: Theme
}>()
const observer = defineModel<string>('observer', { required: true })
const subject = defineModel<string>('subject', { required: true })
const field = defineModel<AssessmentField>('field', { required: true })
const mode = defineModel<PerspectiveMode>('mode', { required: true })
const compare = computed(() => mode.value !== 'estimate')
const deviation = computed(() => mode.value === 'deviation')
const emit = defineEmits<{ close: []; retry: []; locate: [country: string] }>()
const collapsed = ref(false)
const confidential = ref(false)
const toggle = ref<HTMLButtonElement>()
const panel = ref<HTMLElement>()
const narrow = () => matchMedia('(max-width: 640px)').matches
function inset() {
  const box = panel.value?.getBoundingClientRect()
  if (!box) return undefined
  return narrow() ? { left: 0, top: box.height + 16 } : { left: box.width + 24, top: 0 }
}
defineExpose({ inset })
const stamp = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const score = numberFormat({ maximumFractionDigits: 1 }).format
const observerInfo = computed(() => props.countries.find(c => c.id === observer.value))
const files = computed(() => props.report?.assessments ?? [])
const record = computed(() => files.value.find(f => f.subject === subject.value))
const initiatives = computed(() => (props.report?.initiatives ?? []).filter(i => i.partner === subject.value)
  .sort((a, b) => b.opened.localeCompare(a.opened)))
const reality = computed(() => props.comparison?.countries.find(c => c.subject === subject.value))
const candidates = computed(() => [...files.value].sort((a, b) => Number(b.conflicting) - Number(a.conflicting)
  || b.confidence - a.confidence || a.subject.localeCompare(b.subject)))
const ranked = computed(() => !deviation.value ? candidates.value : candidates.value
  .filter(c => props.chart.values.has(c.subject))
  .sort((a, b) => Math.abs(props.chart.values.get(b.subject)!) - Math.abs(props.chart.values.get(a.subject)!)))
const unknown = computed(() => {
  const known = new Set(files.value.map(f => f.subject))
  return props.countries.filter(c => !known.has(c.id))
})
const noEconomy = computed(() => field.value === 'stability' && !props.chart.values.size && ready.value)
const content = ref<HTMLDivElement>()
const age = computed(() => record.value && props.report
  ? Math.round((Date.parse(props.report.date) - Date.parse(record.value.on)) / 86400000) : 0)
const details = computed(() => (['personnel', 'readiness', 'stability'] as const).map(key => {
  const alternate = key === 'readiness' ? record.value?.alternateReadiness :
    key === 'personnel' ? record.value?.alternatePersonnel : record.value?.alternateStability
  return { key, alternate, point: record.value?.[key], range: record.value ? interval(record.value, key) : '—',
    actual: reality.value?.[key] }
}))
const privateCount = computed(() => (props.report?.confidential.length ?? 0) +
  (props.report?.claims.length ?? 0) + (props.report?.contacts.length ?? 0))
const flags = computed(() => files.value.filter(f => f.conflicting).length)
const ready = computed(() => !!props.report && (!compare.value || !!props.comparison))
function setObserver(id: string) {
  observer.value = id
  if (subject.value === id) subject.value = ''
  confidential.value = false
  mode.value = 'estimate'
}
function pick(id: string) {
  subject.value = id
  confidential.value = collapsed.value = false
  content.value?.scrollTo(0, 0)
  if (id && narrow()) emit('locate', id)
}
function locate() {
  if (narrow()) collapsed.value = true
  emit('locate', subject.value)
}
let previousSubject = ''
function togglePrivate() {
  if (!confidential.value) previousSubject = subject.value
  confidential.value = !confidential.value
  subject.value = confidential.value ? '' : previousSubject
  content.value?.scrollTo(0, 0)
}
watch(subject, id => {
  if (id) confidential.value = false
  collapsed.value = false
  content.value?.scrollTo(0, 0)
})
watch(compare, () => { if (confidential.value) togglePrivate() })
watch([ready, privateCount], () => {
  if (ready.value && !privateCount.value && confidential.value) togglePrivate()
})
onMounted(() => toggle.value?.focus({ preventScroll: true }))
</script>

<template>
  <section ref="panel" class="briefing" :class="{ collapsed }" :aria-label="t('Intelligence map')">
    <div class="topline">
      <button ref="toggle" type="button" class="view-toggle" :aria-expanded="!collapsed" @click="collapsed = !collapsed">
        <svg v-if="observerInfo?.flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(observerInfo.flag)" /></svg>
        <span>{{ t(compare ? 'Comparison' : 'Country perspective') }}</span>
        <span v-if="collapsed"> · {{ localTerritory(observer) }}</span>
        <span class="arrow" aria-hidden="true">{{ collapsed ? '▾' : '▴' }}</span>
        <small v-if="collapsed && subject">{{ localTerritory(subject) }} · {{ chart.label }} · {{ chart.display.get(subject) ?? t('No data') }}</small>
      </button>
      <button v-if="subject && !collapsed" class="aim" type="button" :aria-label="t('Locate on map')" :title="t('Locate on map')" @click="locate">
        <svg viewBox="0 0 24 24" width="19" height="19" fill="none" stroke="currentColor" stroke-width="1.7" aria-hidden="true">
          <circle cx="12" cy="12" r="7" /><circle cx="12" cy="12" r="1.5" /><path d="M12 1v6m0 10v6M1 12h6m10 0h6" />
        </svg>
      </button>
      <button class="leave" type="button" :aria-label="t('Return to regular map')" :title="t('Return to regular map')" @click="emit('close')">×</button>
    </div>
    <div v-show="!collapsed" ref="content" class="content">
      <div class="inputs">
        <label>
          {{ t('Observing country') }}
          <CountryField>
            <select :value="observer" @change="setObserver(($event.target as HTMLSelectElement).value)">
              <option v-if="!observerInfo" :value="observer">{{ localTerritory(observer) }}</option>
              <option v-for="c in countries" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
            </select>
          </CountryField>
        </label>
        <label>
          {{ t('Map indicator') }}
          <select v-model="field">
            <option v-for="(label, key) of fields" :key="key" :value="key" :disabled="compare && key === 'confidence'">{{ t(label) }}</option>
          </select>
        </label>
      </div>
      <div class="mode" role="group" :aria-label="t('Map perspective')">
        <button type="button" :aria-pressed="!compare" @click="mode = 'estimate'">{{ t('Country estimates') }}</button>
        <button type="button" :aria-pressed="mode === 'actual'" @click="mode = 'actual'">{{ t('Actual situation') }}</button>
        <button type="button" :aria-pressed="deviation" @click="mode = 'deviation'">{{ t('Deviation') }}</button>
      </div>
      <p v-if="failed" role="alert">{{ t('Could not load intelligence reports.') }} <button type="button" @click="emit('retry')">{{ t('Retry') }}</button></p>
      <p v-else-if="!ready || !report" role="status">{{ t(pending ? 'Loading reports…' : 'Waiting for the current date…') }}</p>
      <template v-else>
        <p v-if="noEconomy">{{ t('No economic reports are available for this date.') }}</p>
        <div v-else class="scale" :aria-label="chart.label">
          <span v-for="(level, i) of chart.legend" :key="level" :style="{ borderColor: chart.colors?.[i] }">{{ t(level) }}</span>
        </div>
        <div v-if="deviation && !noEconomy" class="key difference">
          <span>− {{ t('Underestimated') }}</span>
          <b>{{ t(field === 'personnel' ? '% of actual' : 'in points') }}</b>
          <span>{{ t('Overestimated') }} +</span>
        </div>
        <div class="key">
          <span v-if="!compare"><i :style="{ background: observerColor }" />{{ t('Observer') }}</span>
          <span><i :style="{ background: unknownColor }" />{{ t('No data') }}</span>
          <span>{{ stamp(Date.parse(report.date)) }}</span>
        </div>
        <div class="sources">
          <span>{{ t('Service quality') }} <b>{{ report.quality }}</b></span>
          <span>{{ t('Reports') }} <b>{{ files.length }}</b></span>
          <span v-if="flags" class="caution">{{ t('Report disagreements') }} <b>{{ flags }}</b></span>
        </div>
        <CountryField v-if="!confidential">
          <select class="subject" :aria-label="t('Assessed country')" :value="subject" @change="pick(($event.target as HTMLSelectElement).value)">
            <option value="">{{ t('Select a country on the map or here') }}</option>
            <option v-if="subject && !record && !unknown.some(c => c.id === subject)" :value="subject">{{ localTerritory(subject) }}</option>
            <optgroup v-if="candidates.length" :label="t('Reports')">
              <option v-for="item in candidates" :key="item.subject" :value="item.subject">
                {{ localTerritory(item.subject) }}{{ item.conflicting ? ' · ' + t('Report disagreements') : '' }}
              </option>
            </optgroup>
            <optgroup v-if="unknown.length" :label="t('No assessment')">
              <option v-for="c in unknown" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
            </optgroup>
          </select>
        </CountryField>
        <template v-if="subject && !confidential">
          <p v-if="!record" role="status">{{ t(subject === observer ? 'This is the observing country.' : 'No current assessment. Unknown values are left blank.') }}</p>
          <div v-else class="summary">
            <span>{{ stamp(Date.parse(record.on)) }}<template v-if="age"> · {{ durationLabel(age, 'day') }}</template></span>
            <span>{{ t('Confidence') }} <b>{{ record.confidence }} / 100</b></span>
          </div>
          <table v-if="record || reality">
            <thead>
              <tr><th>{{ t('Indicator') }}</th><th>{{ t('Estimate') }}</th><th>{{ t(compare ? 'Actual' : 'Range') }}</th></tr>
            </thead>
            <tbody>
              <template v-for="item in details" :key="item.key">
                <tr :class="{ emphasized: field === item.key }">
                  <th scope="row">{{ t(fields[item.key]) }}</th>
                  <td>{{ figure(item.key, item.point) }}</td>
                  <td>{{ compare ? figure(item.key, item.actual) : item.range }}</td>
                </tr>
                <tr v-if="item.alternate != null" class="caution">
                  <th scope="row">{{ t('Other estimate') }}</th><td>{{ figure(item.key, item.alternate) }}</td><td>{{ t('Report disagreements') }}</td>
                </tr>
              </template>
            </tbody>
          </table>
          <div v-if="deviation && chart.display.has(subject)" class="summary delta">
            <span>{{ t('Estimate minus actual') }}</span>
            <b>{{ chart.display.get(subject) }}</b>
          </div>
          <p v-else-if="deviation && record">{{ t('The difference cannot be calculated for this indicator.') }}</p>
          <p v-if="record?.sharedBy">{{ t('Shared by ally') }} · {{ localTerritory(record.sharedBy) }}</p>
          <p v-if="record && record.signal !== 'Routine'" class="caution">{{ t(record.signal) }}</p>
          <p v-if="record && age > 30" class="caution">{{ t('Older report. Confidence falls with age.') }}</p>
          <p v-if="compare && record && age > 0">{{ t('The estimate predates the current situation.') }}</p>
          <p v-if="record && !compare && field === 'stability'">{{ t('The index reflects inflation, public finances and supply disruptions.') }}</p>
          <details v-if="initiatives.length && !compare" :key="observer + '/' + subject" class="grounds">
            <summary>{{ t('Basis for our proposals') }} · {{ initiatives.length }}</summary>
            <div v-for="item in initiatives" :key="item.topic + item.opened">
              <b>{{ t(item.topic) }} · {{ stamp(Date.parse(item.opened)) }}</b>
              <p>{{ t(item.review.reason) }}</p>
              <p v-if="item.review.observedOn && item.review.stability != null">
                {{ t('Economic stability') }} {{ item.review.stability }} / 100 · {{ stamp(Date.parse(item.review.observedOn)) }}<br>
                {{ t('Report confidence') }} {{ item.review.confidence }} / 100
                <span v-if="item.review.conflicting" class="caution"> · {{ t('Conflicting reports') }}</span>
              </p>
              <p v-else>{{ t('No estimate of economic stability was available.') }}</p>
              <p>{{ t('Trust') }} {{ score(item.review.trust) }} / 100 · {{ t('Reliability') }} {{ score(item.review.reliability) }} / 100</p>
            </div>
          </details>
          <div class="actions">
            <button class="locate" type="button" @click="locate">{{ t('Locate on map') }}</button>
            <button type="button" @click="pick('')">{{ t('All reports') }}</button>
          </div>
        </template>
        <template v-else-if="!confidential">
          <p v-if="!report.quality">{{ t('The service is inactive.') }}</p>
          <p v-else-if="!files.length">{{ t('No current intelligence reports.') }}</p>
          <p v-else-if="!ranked.length && !noEconomy">{{ t('The difference cannot be calculated for this indicator.') }}</p>
          <div v-else class="list">
            <button v-for="item in ranked" :key="item.subject" type="button" @click="pick(item.subject)">
              <strong>{{ localTerritory(item.subject) }}</strong>
              <span v-if="item.conflicting" class="caution">{{ t('Report disagreements') }}</span>
              <span v-if="deviation">{{ chart.display.get(item.subject) }}</span>
              <span v-else>{{ compare || field === 'confidence' ? figure(field, chart.values.get(item.subject)) : interval(item, field) }}</span>
            </button>
          </div>
        </template>
        <template v-if="!compare && privateCount">
          <button type="button" class="private-toggle" :aria-expanded="confidential" @click="togglePrivate">
            <span v-if="confidential">← {{ t('Back to reports') }}</span>
            <span v-else>{{ t('Confidential records') }} · {{ privateCount }} →</span>
          </button>
          <template v-if="confidential">
            <strong>{{ t('Confidential records') }} · {{ privateCount }}</strong>
            <p>{{ t('Visible only to the governments involved.') }}</p>
            <AgreementList :items="report.confidential" private-view @inspect="pick" />
            <DiplomaticContacts :items="report.contacts" private-view />
            <p v-for="claim in report.claims" :key="claim.target">
              {{ localTerritory(claim.target) }} · {{ t('Diplomatic bluff') }} · {{ t(claim.request) }}
            </p>
          </template>
        </template>
      </template>
    </div>
  </section>
</template>

<style scoped>
.briefing {
  position: absolute; z-index: 3; left: 12px; top: var(--toolbar-top);
  width: min(358px, calc(100vw - 76px)); max-height: calc(100dvh - var(--toolbar-top) - var(--lower-height, 52px) - 6px);
  display: flex; flex-direction: column; background: var(--panel); color: var(--text);
  border: 1px solid var(--line); box-shadow: var(--shadow); font-size: 13px;
  font-variant-numeric: tabular-nums; line-height: 1.35; overflow-wrap: anywhere;
}
.collapsed { width: fit-content; max-width: calc(100vw - 64px) }
.topline, .actions, .key, .sources, .summary { display: flex; justify-content: space-between; align-items: center; gap: 4px }
.topline { padding-left: 10px; border-bottom: 1px solid var(--line) }
.topline button { border: none; background: transparent; padding: 4px 2px; min-height: 35px }
.topline .view-toggle { flex: 1; text-align: left; color: var(--text); font: 600 17px var(--serif) }
.topline span { vertical-align: middle }
.topline .arrow { padding-left: 6px; font-size: 13px; color: var(--muted) }
.topline small { display: block; font: 12px/1.35 var(--sans, sans-serif); color: var(--muted); padding-block: 4px }
.topline .aim { display: none; width: 36px; color: var(--text) }
.view-toggle svg { width: 21px; height: 16px; vertical-align: middle; margin-right: 7px }
.topline .leave { width: 36px; font-size: 23px; line-height: 1; color: var(--muted) }
.content { overflow: auto; overscroll-behavior: contain; padding: 10px 12px 0; scrollbar-width: thin }
.content::after { display: block; content: ''; height: 10px }
.inputs, .mode { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 6px }
.inputs label { min-width: 0; color: var(--muted); font-size: 12px }
.briefing select { background: var(--raised); border: 1px solid var(--line); color: var(--text); width: 100%; margin-top: 3px; font-size: 13px; height: 33px; text-overflow: ellipsis; padding: 3px 4px }
.briefing .country-field { margin-top: 3px }
.briefing .country-field select { margin-top: 0; height: auto }
.mode { grid-template-columns: 1.15fr 1.15fr 1fr; gap: 0; margin-top: 8px; background: var(--raised) }
.mode button, .list button, .private-toggle { border: 0; background: transparent; border-radius: 0; padding: 7px 4px; color: var(--muted); font-size: 13px }
.briefing button:hover { background: var(--hover) }
.mode button[aria-pressed=true] { box-shadow: inset 0 -2px var(--mint); font-weight: 600; color: var(--mint); background: var(--panel) }
.scale { margin: 11px 0 4px; display: flex; font-size: 11px }
.scale span { border-top: 7px solid; text-align: center; flex: 1 1 auto; padding: 3px 1px }
.key { color: var(--muted); font-size: 11px; flex-wrap: wrap }
.difference { color: var(--text); margin-bottom: 5px }
.difference b { font-weight: 400; color: var(--muted) }
.key i { display: inline-block; vertical-align: baseline; width: 10px; height: 10px; margin-right: 4px; outline: 1px solid var(--line) }
.sources, .summary { margin: 7px 0; font-size: 12px; color: var(--muted); flex-wrap: wrap }
.sources { border-top: 1px solid var(--line); padding-top: 8px }
.sources b, .summary b { color: var(--text) }
.list { display: grid; margin-top: 6px; max-height: 24dvh; overflow-y: auto; scrollbar-width: thin }
.list button { display: flex; gap: 7px; align-items: center; text-align: left; border-bottom: 1px solid var(--line) }
.list strong { color: var(--text); font-weight: 500; flex: 1 }
.briefing p { color: var(--muted); margin: 8px 0; line-height: 1.4 }
.briefing .caution { color: var(--bad); font-size: 12px }
.briefing table { border-collapse: collapse; width: 100%; font-size: 12px; line-height: 1.35; color: var(--text) }
.briefing :is(th,td) { text-align: right; padding: 6px 3px; border-bottom: 1px solid var(--line); background: transparent; font-weight: 400 }
.briefing tr > :first-child { text-align: left }
.briefing thead th { color: var(--muted); position: static }
.briefing .emphasized :is(th,td) { background: var(--raised); font-weight: 600 }
.actions { margin: 8px 0 }
.grounds { padding-block: 6px; border-block: 1px solid var(--line); font-size: 12px }
.grounds summary { cursor: pointer; color: var(--mint); font-weight: 600 }
.grounds > div { margin-block: 9px; border-left: 2px solid var(--line); padding-left: 8px }
.grounds p { margin: 4px 0 }
.actions button { font-size: 12px; background: transparent; padding: 5px 7px; color: var(--text) }
.private-toggle { text-align: left; color: var(--mint); border-top: 1px solid var(--line); width: 100%; padding: 8px 0 2px; margin-top: 8px }
@media (max-width: 640px) {
  .briefing { left: 8px; width: min(376px, calc(100vw - 16px)); max-height: min(50dvh, calc(100dvh - var(--toolbar-top) - var(--lower-height, 52px) - 10px)) }
  .collapsed { width: fit-content }
  .topline .aim { display: grid; place-items: center }
  .actions .locate { display: none }
  .content { padding: 6px 8px 0 }
  .briefing select { height: 34px }
  .briefing :is(th,td) { padding: 4px 2px }
  .sources, .summary { margin: 4px 0 }
  .sources { padding-top: 4px }
  .mode { margin-top: 5px }
  .list { max-height: 16dvh }
  .briefing .scale { margin-top: 7px }
  .list button { min-height: 35px }
}
@media (max-width: 355px) {
  .briefing select, .mode button { font-size: 12px }
  .briefing table { font-size: 11px }
}
</style>
