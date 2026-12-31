<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref } from 'vue'
import { chartX, chartY, dashes, inks, lineSample, night, savePlot, type Plot } from './chart-print'
import { copy } from './folio'
import { dateFormat, numberFormat } from './format'
import { t } from './observer/locale'
import { prefs } from './observer/preferences'

type Mark = { id:string; date:string; title:string; x:number }
type Series = { name:string; path:string; values:(number | undefined)[] }
const props = defineProps<{
  chart: Omit<Plot,'lines'> & { lines:Series[] }
  title:string
  format:(value?:number) => string
  indexed:boolean
  percentage:boolean
  percentageScale:number
  annotations:boolean
  declines:number[]
  turning:(Mark & { military:boolean })[]
  stories:Mark[]
  markers:Mark[]
}>()
const cursor = defineModel<number>('cursor')
const emit = defineEmits<{ trace:[id:string] }>()
const point = computed(() => cursor.value ?? props.chart.dates.length - 1)
const cursorX = computed(() => chartX(point.value, props.chart.dates.length))
const colors = computed(() => prefs.theme === 'dark' ? night : inks)
const date = dateFormat({ day:'numeric', month:'short', year:'numeric', timeZone:'UTC' })
const printed = (raw:string) => date.format(new Date(raw))
const current = computed(() => props.chart.dates[point.value]!)
const signed = numberFormat({ signDisplay:'exceptZero', maximumFractionDigits:2 })
const fine = numberFormat({ signDisplay:'exceptZero', maximumSignificantDigits:2 })
const bases = computed(() => props.chart.lines.map(line => line.values.findIndex(n => n !== undefined)))
const selected = computed(() => props.chart.lines.map((line,i) => {
  const value = line.values[point.value]
  const first = bases.value[i]!
  const base = line.values[first]
  let delta = ''
  if (value !== undefined && base !== undefined && point.value > first) {
    // Shares are read as changes in percentage points. Level indicators
    // keep their own units, even with zero or negative starting values.
    const change = (value - base) * (props.percentage ? props.percentageScale : 1)
    const suffix = props.percentage ? copy(' pp',' p. b.') : props.indexed ? ' %' : ''
    delta = (Math.abs(change) < 0.01 ? fine : signed).format(change) + suffix
  }
  return {
    value, delta, since:delta ? printed(props.chart.dates[first]!) : '',
    y:value === undefined ? undefined : chartY(value, props.chart.low, props.chart.high),
  }
}))
const description = computed(() => [printed(current.value), ...props.chart.lines.map((line,i) =>
  line.name + ' ' + props.format(selected.value[i]?.value))].join(' · '))
const caption = computed(() => props.title + (props.indexed ? ' · ' + t('First value = 100') : ''))
function choosePoint(event: MouseEvent) {
  const { left, width } = (event.currentTarget as SVGSVGElement).getBoundingClientRect()
  const fraction = ((event.clientX - left) * 640 / width - 8) / 624
  cursor.value = Math.round(Math.max(0, Math.min(1, fraction)) * (props.chart.dates.length - 1))
}

const overlay = ref<HTMLDialogElement>()
const toggle = ref<HTMLButtonElement>()
const wide = ref(false)
async function expand() {
  if (wide.value) { overlay.value?.close(); return }
  wide.value = true
  await nextTick()
  overlay.value?.showModal()
  toggle.value?.focus({ preventScroll:true })
}
async function restore() {
  wide.value = false
  await nextTick()
  toggle.value?.focus({ preventScroll:true })
}
function trace(id:string) {
  overlay.value?.close()
  emit('trace', id)
}
onBeforeUnmount(() => overlay.value?.close())
</script>

<template>
  <dialog ref="overlay" class="plot-overlay" :aria-label="caption" @close="restore" />
  <Teleport :to="overlay ?? 'body'" :disabled="!wide">
    <div class="chart" :class="{ 'chart-wide':wide }">
      <div class="series-key">
        <h3 v-if="wide">{{ caption }}</h3>
        <div class="plot-tools">
          <time :datetime="current">{{ printed(current) }}</time>
          <button ref="toggle" type="button" class="text-button" @click="expand">
            {{ wide ? copy('Restore','Zmenšit') : copy('Full screen','Celá obrazovka') }}
          </button>
          <button
            v-if="chart.dates.length > 1" type="button" class="text-button" :title="copy('Download chart','Stáhnout graf')"
            @click="savePlot(chart,caption,format)"
          >↓ PNG</button>
        </div>
        <div class="line-keys" :class="{ many:chart.lines.length > 2 }">
          <div v-for="(line, i) of chart.lines" :key="i" :style="{color:colors[i],'--sample':lineSample(i)}">
            <strong>{{ line.name }}</strong>
            <b>{{ format(selected[i]?.value) }}</b>
            <small v-if="chart.dates.length > 1">
              <template v-if="selected[i]?.delta">
                {{ selected[i]?.delta }}
                <span>{{ copy('since','od') }} {{ selected[i]?.since }}</span>
              </template>
              <template v-else-if="selected[i]?.value !== undefined">{{ copy('Starting value','Výchozí hodnota') }}</template>
              <template v-else>{{ copy('No value','Bez údaje') }}</template>
            </small>
          </div>
        </div>
      </div>
      <template v-if="chart.dates.length > 1">
        <small class="scale">{{ format(chart.high) }}</small>
        <div class="plot-area">
          <svg viewBox="0 0 640 180" preserveAspectRatio="none" role="img" :aria-label="caption + ' · ' + t('By publication date') + ' · ' + description" @pointermove="$event.pointerType === 'mouse' && choosePoint($event)" @click="choosePoint">
            <path d="M8 10H632M8 90H632M8 170H632" stroke="var(--line)" />
            <g v-if="annotations">
              <rect v-for="x of declines" :key="x" :x="Math.max(8,x-624/(chart.dates.length-1))" y="10" :width="624/(chart.dates.length-1)" height="160" fill="var(--bad)" opacity=".15" />
              <line v-for="e of turning" :key="e.id" :x1="e.x" :x2="e.x" y1="8" y2="170" :stroke="e.military?'var(--bad)':'var(--blue-ink)'" stroke-dasharray="3 4"><title>{{ e.date }} · {{ e.title }}</title></line>
            </g>
            <circle v-for="e in stories" :key="e.id" :cx="e.x" r="4" fill="var(--gold)" cy="170" @click.stop="trace(e.id)">
              <title>{{ e.title }}</title>
            </circle>
            <circle v-for="e in markers" :key="e.id" :cx="e.x" cy="158" r="5" fill="var(--ok)" @click.stop="trace(e.id)">
              <title>{{ e.date }} · {{ e.title }}</title>
            </circle>
            <path
              v-for="(line, i) in chart.lines" :key="i" :style="{color:colors[i]}" :stroke-dasharray="dashes[i]||undefined" :d="line.path" fill="none" stroke="currentColor"
              stroke-linecap="round" stroke-width="3" vector-effect="non-scaling-stroke"
            />
            <line
              :x1="cursorX" :x2="cursorX"
              y1="8" y2="172" stroke="var(--muted)" stroke-dasharray="4 4"
            />
          </svg>
          <template v-for="(sample,i) in selected" :key="i">
            <i
              v-if="sample.y !== undefined" aria-hidden="true"
              :style="{color:colors[i], left:cursorX / 6.4 + '%', top:sample.y / 1.8 + '%'}"
            />
          </template>
        </div>
        <small class="scale">{{ format(chart.low) }}</small>
        <div class="scrubber">
          <button :disabled="point === 0" :aria-label="copy('Earlier value','Předchozí hodnota')" @click="cursor = point - 1">‹</button>
          <input
            type="range" min="0" :max="chart.dates.length - 1" :value="point"
            aria-label="Chart date" :aria-valuetext="description" @input="cursor = Number(($event.target as HTMLInputElement).value)"
          >
          <button :disabled="point === chart.dates.length - 1" :aria-label="copy('Later value','Následující hodnota')" @click="cursor = point + 1">›</button>
        </div>
        <div class="date-range"><span>{{ printed(chart.dates[0]!) }}</span><span>{{ printed(chart.dates.at(-1)!) }}</span></div>
      </template>
    </div>
  </Teleport>
</template>

<style scoped>
.chart {
  background:var(--raised); padding:8px 12px; border-block:1px solid var(--line); font-variant-numeric:tabular-nums;
  color:var(--text); line-height:1.35; min-width:0; overflow-wrap:anywhere;
}
.plot-tools, .date-range, .scrubber { display:flex; align-items:center; gap:6px; justify-content:space-between }
.plot-tools time { margin-right:auto; font-size:15px; font-weight:650 }
.plot-tools button { min-height:34px; font-size:14px; padding:4px 8px; color:var(--blue-ink); white-space:nowrap; border:1px solid var(--line) }
.plot-tools button:hover { background:var(--hover) }
.series-key h3 { margin:0; font:600 1.3rem/1.2 var(--serif) }
.line-keys { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(345px,100%),1fr)); gap:4px 20px; margin-block:6px 10px }
.line-keys > div { display:grid; align-items:baseline; gap:0 10px; grid-template-columns:1fr auto auto; padding-block:4px; border-block-start:1px solid var(--line) }
.line-keys strong { font-weight:550; min-width:0; line-height:1.3 }
.line-keys strong::before { content:''; display:inline-block; vertical-align:middle; width:30px; height:3px; background:var(--sample); margin-inline-end:7px }
.line-keys b { text-align:end; font-size:16px }
.line-keys small { text-align:end; font-size:14px; color:var(--text) }
.line-keys small span { color:var(--muted); font-size:12px; white-space:nowrap }
.line-keys.many { grid-template-columns:repeat(auto-fit,minmax(min(265px,100%),1fr)) }
.line-keys.many > div { grid-template-columns:1fr auto }
.line-keys.many small { grid-column:1/-1 }
.plot-area { position:relative }
.plot-area svg { display:block; width:100%; height:clamp(170px,32dvh,350px); cursor:crosshair; touch-action:pan-y }
.plot-area :is(path,line,i) { pointer-events:none }
.plot-area circle { cursor:pointer }
.plot-area i { position:absolute; width:10px; height:10px; transform:translate(-50%,-50%); border:2px solid var(--raised); background:currentColor; border-radius:50% }
.scale,.date-range { color:var(--muted); font-size:12px }
.scale { display:block; line-height:1.1 }
.scrubber input { width:100%; min-width:0; min-height:36px; margin:0; cursor:pointer }
.scrubber button { flex:none; width:36px; min-height:34px; padding:0; font-size:21px; line-height:1; color:var(--text) }
.date-range { margin-top:1px }
dialog.plot-overlay {
  position:fixed; inset:0; width:100%; height:100dvh; max-width:none; max-height:none; border:none;
  margin:0; padding:0; overflow:auto; overscroll-behavior:contain; background:var(--raised); color:var(--text)
}
.chart-wide { padding:clamp(10px,2.4vw,36px); border:none; display:flex; flex-direction:column; min-height:100% }
.chart-wide .plot-area { flex:1 0 170px }
.chart-wide .plot-area svg { position:absolute; inset:0; height:100%; min-height:0 }
.chart-wide .plot-tools { position:sticky; top:0; z-index:1; background:var(--raised) }
@media (max-width:680px) {
  .chart { padding:6px 8px }
  .plot-tools { flex-wrap:wrap; gap:4px }
  .plot-tools time { font-size:13px }
  .plot-tools button { min-height:36px; font-size:13px; padding:4px 6px }
  .line-keys,.line-keys.many { grid-template-columns:1fr; gap:2px; margin-block:4px 6px }
  .line-keys > div { grid-template-columns:1fr auto; font-size:14px; gap:1px 5px; padding-block:3px }
  .line-keys strong::before { width:20px; margin-inline-end:5px }
  .line-keys b { font-size:14px }
  .line-keys small { grid-column:1/-1; font-size:13px; line-height:1.2 }
  .plot-area svg { height:clamp(138px,24dvh,208px) }
  .scrubber input,.scrubber button { min-height:40px }
  .scrubber button { width:40px }
  .chart-wide { padding:12px }
}
@media (max-height:480px) {
  .chart { padding-block:4px }
  .plot-area svg { height:140px }
  .chart-wide .plot-area { flex-basis:110px }
  .series-key h3 { font-size:16px }
  .line-keys { gap:0 12px; margin:2px 0; grid-template-columns:repeat(auto-fit,minmax(min(252px,100%),1fr)) }
  .line-keys > div { padding-block:2px; font-size:13px }
  .line-keys strong::before { width:20px }
  .line-keys b { font-size:14px }
  .line-keys small { font-size:12px }
  .line-keys small span { display:block }
}
</style>
