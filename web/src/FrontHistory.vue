<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import type { DeploymentSource, FrontFrame, FrontReview } from './api'
import { frontFrame } from './front-layout'
import { dateFormat } from './format'
import { localPlace } from './observer/place-names'
import { t } from './observer/locale'

const props = defineProps<{ review: FrontReview; source: DeploymentSource }>()
const emit = defineEmits<{ close: []; frame: [report: FrontFrame | undefined, day: string] }>()
const day = 86400000
const first = Date.parse(props.review.openedOn)
const length = Math.round((Date.parse(props.review.through) - first) / day)
const selected = ref(Math.round((Date.parse(props.review.start) - first) / day))
const preview = ref<number>()
// Keep the date input on the requested day across re-renders. The visible
// date over the map changes only when that day's response has arrived.
const displayed = ref(selected.value)
const iso = (index: number) => new Date(first + index * day).toISOString().slice(0, 10)
const date = computed(() => iso(displayed.value))
const compact = dateFormat({ day: 'numeric', month: 'numeric', year: 'numeric', timeZone: 'UTC' })
const playing = ref(false)
const state = ref<'ready' | 'loading' | 'missing' | 'failed'>('loading')
const bar = ref<HTMLElement>()
let pending: AbortController | undefined
let timer: ReturnType<typeof setTimeout> | undefined
const cache = new Map<number, FrontFrame | undefined>()

function pause() {
  playing.value = false
  clearTimeout(timer)
}
// Advance only after a response and only through the date the viewer opened.
// The shared simulation clock is independent and can continue in the meantime.
async function show(index: number, continuous = false) {
  if (!Number.isInteger(index) || index < 0 || index > length) return
  if (!continuous) pause()
  // A second confirmation of the same date must not restart a slow read.
  if (pending && selected.value === index && state.value === 'loading') return
  pending?.abort()
  const controller = new AbortController()
  pending = controller
  selected.value = index
  state.value = 'loading'
  try {
    if (!cache.has(index)) {
      const current = iso(index)
      const rows = await props.source.load(current, props.review.region.id, controller.signal)
      if (controller.signal.aborted) return
      cache.set(index, frontFrame(props.review, current, rows))
      if (cache.size > 14) cache.delete(cache.keys().next().value!)
    }
    const frame = cache.get(index)
    displayed.value = index
    state.value = frame ? 'ready' : 'missing'
    emit('frame', frame, date.value)
    // The opening day can precede the first field report. Display a gap
    // for a missing day and let a running replay reach subsequent reports.
    if (index >= length) pause()
    if (playing.value) timer = setTimeout(() => { void show(index + 1, true) }, 1200)
  } catch {
    if (controller.signal.aborted) return
    pause()
    displayed.value = index
    state.value = 'failed'
    emit('frame', undefined, date.value)
  }
}
function toggle() {
  if (playing.value) return pause()
  playing.value = true
  // At the end, restart with the most recent fortnight of confirmed dates.
  void show(selected.value === length ? Math.max(0, length - 13) : selected.value + 1, true)
}
// Scrubbing through a long battle should not start a request for every
// intermediate day. Only the slider and its date preview follow the pointer.
function scrub(event: Event) {
  pause()
  const index = (event.target as HTMLInputElement).valueAsNumber
  preview.value = index === selected.value ? undefined : index
}
function choose(event: Event) {
  const input = event.target as HTMLInputElement
  const i = input.type === 'date' ? (input.valueAsNumber - first) / day : input.valueAsNumber
  preview.value = undefined
  if (input.validity.valid && Number.isInteger(i)) void show(i)
  else input.value = iso(selected.value)
}
onMounted(() => {
  bar.value?.focus({ preventScroll: true })
  void show(selected.value)
})
onBeforeUnmount(() => { pause(); pending?.abort() })
</script>

<template>
  <section
    ref="bar" class="front-history" tabindex="-1" :aria-label="t('Front history')"
    :aria-busy="state === 'loading'" :title="t('Only this front is shown for the selected date.')" @keydown.esc.stop="emit('close')"
  >
    <strong><span>{{ t('Front history') }} · </span>{{ localPlace(review.region.name) }}</strong>
    <div>
      <button type="button" :aria-label="t('Previous day')" :disabled="!selected" @click="show(selected - 1)">‹</button>
      <button
        type="button" :aria-label="t(playing ? 'Stop replay' : 'Play front history')"
        :disabled="!length" :aria-pressed="playing" @click="toggle"
      >
        <svg aria-hidden="true" width="12" height="12" viewBox="0 0 12 12" fill="currentColor">
          <path :d="playing ? 'M1 0h4v12H1zM7 0h4v12H7z' : 'M1 0L11 6 1 12Z'" />
        </svg>
      </button>
      <button type="button" :aria-label="t('Next day')" :disabled="selected === length" @click="show(selected + 1)">›</button>
      <select v-if="length>=7" :aria-label="t('Front history')" value="" @change="show(length-Number(($event.target as HTMLSelectElement).value));($event.target as HTMLSelectElement).value=''">
        <option value="" disabled>↶</option>
        <option value="7">−7 d</option><option v-if="length>=30" value="30">−30 d</option>
        <option value="0">{{ t(iso(length)) }}</option>
      </select>
      <label class="date">
        <input
          type="date" :aria-label="t('Fronts on date')" :min="review.openedOn" :max="review.through"
          :value="iso(selected)" @pointerdown="pause" @change="choose"
        >
        <time :datetime="date" aria-hidden="true">
          <span>{{ t(date) }}</span><span>{{ compact.format(new Date(date)) }}</span>
        </time>
      </label>
    </div>
    <input
      type="range" min="0" :max="length" :value="preview ?? selected"
      :aria-valuetext="t(iso(preview ?? selected))" :aria-label="t('Review the battle')"
      @pointerdown="pause" @input="scrub" @change="choose" @pointercancel="preview = undefined" @blur="preview = undefined"
    >
    <span v-if="preview != null" class="scrub-date" aria-hidden="true">{{ t(iso(preview)) }}</span>
    <button class="leave-history" type="button" :aria-label="t('Exit front history')" @click="emit('close')">×</button>
    <span v-if="state !== 'ready' && preview == null" role="status">
      <button v-if="state === 'failed'" type="button" @click="show(selected)">{{ t('Retry') }}</button>
      <template v-else-if="state === 'loading'">{{ t('Loading…') }} {{ t(iso(selected)) }}</template>
      <template v-else>{{ t('No deployment report for this day.') }}</template>
    </span>
  </section>
</template>

<style scoped>
.front-history { position: absolute; z-index: 3; left: 12px; top: var(--toolbar-top); max-width: calc(100% - 24px);
  display: flex; align-items: center; gap: 6px; background: var(--panel); color: var(--text); box-shadow: var(--shadow);
  border: 1px solid var(--line); padding-left: 10px; outline: none; font-size: 13px; }
strong { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
div { display: flex; }
button, input { min-height: 34px; padding: 3px 6px; }
button { min-width: 34px; font-size: 19px; line-height: 1; }
button[aria-pressed] { font-size: 13px; }
.date { position: relative; display: flex; width: 156px; }
input[type=date] { flex: 1; min-width: 0; width: 100%; }
input[type=date]:not(:focus)::-webkit-datetime-edit { visibility: hidden; }
time { position: absolute; inset: 2px 27px 2px 2px; padding-left: 6px; display: flex; align-items: center;
  white-space: nowrap; background: var(--panel); font-variant-numeric: tabular-nums; pointer-events: none; }
input[type=date]:focus + time { display: none; }
time span:last-child { display: none; }
input[type=range] { width: clamp(90px,18vw,305px); cursor: ew-resize; padding: 0; min-width: 60px; accent-color: var(--mint); }
[role=status], .scrub-date { position: absolute; top: calc(100% + 6px); background: var(--panel); padding: 4px 8px; box-shadow: var(--shadow); }
[role=status] { left: 50%; }
.scrub-date { right: 40px; font-variant-numeric: tabular-nums; pointer-events: none; }
[role=status] button { font-size: 13px; }
@media (max-width: 960px), (max-height: 680px) {
  .front-history { left: 108px; max-width: calc(100% - 116px); }
  input[type=range] { display: none; }
}
@media (max-width: 650px) {
  .front-history { width: 100%; padding: 0 4px; display: grid; grid-template-columns: minmax(0, 1fr) 36px; gap: 0; }
  .leave-history { grid-column: 2; grid-row: 1; }
  div { grid-column: span 2; }
  .date { flex: 1; min-width: 0; }
  time { font-size: 12px; }
  [role=status] { left: 0; }
}
@media (max-width: 380px) {
  strong span { display: none; }
  time { padding-left: 3px; font-size: 11px; }
  time span:first-child { display: none; }
  time span:last-child { display: inline; }
}
</style>
