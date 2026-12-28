import { computed, onUnmounted, ref, shallowRef, watch, type Ref } from 'vue'
import { request, type CountryAssessment, type CountryComparison, type CountryIndicators, type CountryPerspective, type World } from '../api'
import { numberFormat } from '../format'
import { accessible } from '../map-metrics'
import { t } from './locale'
import { prefs } from './preferences'
import type { Theme } from './atlas'

export const fields = {
  readiness: 'Military readiness', personnel: 'Troops in service', stability: 'Economic stability', confidence: 'Report confidence',
}
export type AssessmentField = keyof typeof fields
export type PerspectiveMode = 'estimate' | 'actual' | 'deviation'
export const observerColor = '#bb7641'
export const unknownColor = '#39434b'
const thousands = numberFormat({ maximumFractionDigits: 0 }).format
export function figure(field: AssessmentField, value?: number | null) {
  return value == null ? '—' : field === 'personnel' ? thousands(value) : value + ' / 100'
}

// The band widens with report age. It describes the quality of the estimate,
// not a prediction of changes in the country being observed.
export function interval(report: CountryAssessment, key: Exclude<AssessmentField, 'confidence'>) {
  const centre = report[key]
  if (centre == null) return '—'
  const personnel = key === 'personnel'
  const span = report.margin * (personnel ? centre : 50)
  const step = !personnel || centre < 100 ? 1 : centre < 1000 ? 10 : centre < 10000 ? 100 : centre < 100000 ? 1000 : 5000
  const low = Math.max(0, Math.floor((centre - span) / step) * step)
  const high = Math.min(personnel ? Infinity : 100, Math.ceil((centre + span) / step) * step)
  return low === high ? thousands(low) : thousands(low) + '–' + thousands(high)
}

// Compare the estimate on file to the confirmed value on the selected date.
// Relative headcount differences cannot be measured against an empty force.
function deviations(observer: string, key: Exclude<AssessmentField, 'confidence'>, brief?: CountryPerspective, current?: CountryComparison): Theme {
  const personnel = key === 'personnel'
  const values = new Map<string, number>()
  const display = new Map<string, string>()
  const facts = new Map(current?.countries.map(c => [c.subject, c[key]]))
  for (const file of brief?.assessments ?? []) {
    const observed = file[key], actual = facts.get(file.subject)
    if (observed == null || actual == null || (personnel && actual === 0)) continue
    const error = observed - actual
    const delta = personnel ? Math.sign(error) * Math.round(100 * Math.abs(error) / actual) : error
    values.set(file.subject, delta)
    display.set(file.subject, (delta < 0 ? '−' : delta > 0 ? '+' : '') + thousands(Math.abs(delta)) + (personnel ? ' %' : ''))
  }
  return {
    observer, actual: true, values, display,
    label: t(fields[key]) + ' · ' + t('Deviation'),
    bounds: personnel ? [-24, 0, 1, 25] : [-9, 0, 1, 10],
    legend: personnel ? ['≤ −25', '−24…−1', '0', '+1…+24', '≥ +25'] : ['≤ −10', '−9…−1', '0', '+1…+9', '≥ +10'],
    colors: prefs.contrast ? ['#2161dd', '#68befa', '#f8fafc', '#ffc746', '#cc5600'] :
      ['#256793', '#79b5d7', '#e4e6d9', '#ecb46d', '#c95b2e'],
  }
}

export function usePerspective(world: Ref<World | undefined>, scenario: Ref<string | undefined>, date: Ref<string>) {
  const observer = ref('')
  const subject = ref('')
  const field = ref<AssessmentField>('readiness')
  const perspectiveMode = ref<PerspectiveMode>('estimate')
  const compare = computed(() => perspectiveMode.value !== 'estimate')
  const pending = ref(false)
  const failed = ref(false)
  const retry = ref(0)
  const brief = shallowRef<CountryPerspective>()
  const actual = shallowRef<CountryComparison>()
  const scope = computed(() => [scenario.value, world.value?.branchId, date.value, observer.value].join('/'))
  const placed = (data?: CountryComparison | CountryPerspective) => {
    const w = world.value
    return !!data && !!w && data.branchId === w.branchId && data.revision === w.revision &&
      data.date === w.date && (date.value ? w.historical && w.date === date.value : !w.historical)
  }
  const report = computed(() => placed(brief.value) ? brief.value : undefined)
  const comparison = computed(() => compare.value && placed(actual.value) ? actual.value : undefined)
  let controller: AbortController | undefined
  let queued = false
  let disposed = false
  async function load() {
    if (!observer.value || !world.value || !scenario.value || disposed ||
      (date.value ? !world.value.historical || date.value !== world.value.date : world.value.historical)) return
    if (controller) { queued = true; return }
    const query = new URLSearchParams({ territory: observer.value })
    if (date.value) query.set('date', date.value)
    const path = '/' + scenario.value + '/security?' + query.toString()
    const { signal } = controller = new AbortController()
    pending.value = true
    failed.value = false
    try {
      const [government, reality] = await Promise.all([
        report.value ?? request<CountryPerspective>(path + '&view=perspective', { signal }),
        compare.value ? comparison.value ?? request<CountryComparison>(path + '&view=comparison', { signal }) : undefined,
      ])
      if (signal.aborted) return
      if (government.countryId !== observer.value || government.branchId !== world.value?.branchId ||
          (reality && reality.branchId !== world.value?.branchId)) {
        failed.value = !queued
        return
      }
      brief.value = government
      if (reality && compare.value) actual.value = reality
      // The clock may have advanced while a request was in flight. Never
      // combine two different revisions or display a future report on rewind.
      if (!queued && (!placed(government) || reality && !placed(reality))) {
        failed.value = !!date.value || !!world.value.paused
      }
    } catch { if (!signal.aborted) failed.value = true }
    finally {
      if (!signal.aborted) {
        pending.value = false
        controller = undefined
        if (queued) { queued = false; void load() }
      }
    }
  }
  function cancel() {
    controller?.abort()
    controller = undefined
    queued = pending.value = failed.value = false
  }
  watch(scope, () => {
    cancel()
    brief.value = actual.value = undefined
  }, { flush: 'sync' })
  watch([scope, () => world.value?.date, () => world.value?.historical,
    () => world.value?.revision, () => world.value?.paused, compare, retry], () => {
    if (compare.value && field.value === 'confidence') field.value = 'readiness'
    if (!report.value || compare.value && !comparison.value) void load()
    else failed.value = false
  })
  onUnmounted(() => { disposed = true; cancel() })

  const chart = computed<Theme>(() => {
    const key = field.value
    if (perspectiveMode.value === 'deviation' && key !== 'confidence')
      return deviations(observer.value, key, report.value, comparison.value)
    const values = new Map<string, number>()
    const display = new Map<string, string>()
    const reality = compare.value
    const rows: (CountryIndicators | CountryAssessment)[] = (reality
      ? comparison.value?.countries : report.value?.assessments) ?? []
    for (const row of rows) {
      const value = key === 'confidence' ? ('confidence' in row ? row.confidence : null) : row[key]
      if (value == null) continue
      values.set(row.subject, value)
      const label = !reality && key !== 'confidence' && 'confidence' in row
        ? interval(row, key) : figure(key, value)
      display.set(row.subject, label + ('conflicting' in row && row.conflicting ? ' · ' + t('Conflicting reports') : ''))
    }
    if (!reality) display.set(observer.value, t('Observing country'))
    const personnel = key === 'personnel'
    return {
      observer: observer.value, actual: reality, values, display, label: t(fields[key]),
      bounds: personnel ? [10000, 50000, 150000, 500000] : [20, 40, 60, 80],
      legend: personnel ? ['< 10k', '10–50k', '50–150k', '150–500k', '500k+'] : ['0–19', '20–39', '40–59', '60–79', '80–100'],
      colors: prefs.contrast ? accessible.slice(0, 5) : ['#435e7c', '#487d94', '#499e9f', '#84c5aa', '#d2e8ad'],
    }
  })
  return { observer, subject, field, perspectiveMode, pending, failed, retry, report, comparison, chart }
}
