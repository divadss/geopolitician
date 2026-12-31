<script setup lang="ts">
import { computed, ref } from 'vue'
import { t } from './observer/locale'
import { dateFormat, numberFormat, periodLabel } from './format'
import { copy } from './folio'
import { economicSeries, matchingMonths, type Observation } from './economic-series'
import type { EconomicLinks } from './api'

const props = defineProps<{
  links: EconomicLinks
  partner: (id: string) => string
  money: (n: number) => string
  usd: (n: number) => string
  intervention: number
}>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 2 }).format
const number = numberFormat({ maximumFractionDigits: 1 }).format
const measures = {
  output: 'Real GDP', income: 'Real household income', price: 'Price index',
  exportsUsd: 'Exports', importsUsd: 'Imports', reservesUsd: 'Foreign reserves',
}
const labels: Record<string, string> = {
  labour: 'Hours worked', capital: 'Capital', technology: 'Technology and efficiency',
  utilizationResidual: 'Capacity use and remaining effects', imports: 'Trade deficit',
  outflows: 'Other net outflows', surplus: 'Trade surplus', inflows: 'Other net inflows',
  none: 'No intervention', currency: 'Foreign currency shortage', prices: 'Hyperinflation',
  banks: 'Deposit flight', inputs: 'Input shortage', war: 'War',
}
const key = ref<keyof typeof measures>('output')
const annual = ref(false)
// Pin a calendar month, not an array position. Toggling granularity must not
// erase a reader's place. An unpinned chart follows newly settled periods.
const selected = ref<string>()
const compare = ref(true)
const matching = computed(() => annual.value ? matchingMonths(props.links.series) : undefined)
const aligned = computed(() => compare.value && !!matching.value)
const shortMonth = dateFormat({ month:'short',timeZone:'UTC' })
const scope = computed(() => {
  const months = matching.value?.months
  if (!months) return ''
  const names = months.map(m => shortMonth.format(new Date('2000-' + m + '-01T00:00:00Z')))
  return names.length > 1 && Number(months.at(-1)) - Number(months[0]) === names.length-1
    ? names[0] + '–' + names.at(-1) : names.join(', ')
})
const samples = computed(() => economicSeries(compare.value && matching.value ? matching.value.series : props.links.series, annual.value))
const index = computed(() => {
  const target = selected.value
  const i = target ? samples.value.findIndex(p => p.through === target || (annual.value && p.value.month === target.slice(0,4))) : -1
  return i < 0 ? samples.value.length-1 : i
})
const current = computed(() => samples.value[index.value])
const latest = computed(() => samples.value.length-1)
const priceIndex = numberFormat({maximumFractionDigits:3,minimumFractionDigits:2}).format
const signed = numberFormat({style:'percent',signDisplay:'exceptZero',maximumFractionDigits:2}).format
const change = computed(() => {
  const item = current.value
  if (!item || !item.previous) return
  const before = item.previous[key.value]
  return before > 0 ? signed(item.value[key.value] / before - 1) : undefined
})
const selectedLabel = computed(() => current.value?.value.month.slice(0,7))
const period = (p:Observation) => annual.value ? p.value.month : periodLabel(p.through)
function select(position:number) {
  const item = samples.value[position]
  if (item) selected.value = position === latest.value ? undefined : item.through
}
function selectPoint(event:MouseEvent) {
  const box = (event.currentTarget as SVGSVGElement).getBoundingClientRect()
  if (!box.width) return
  const fraction = ((event.clientX - box.left) * 400 / box.width - 6) / 388
  select(Math.round(Math.min(1,Math.max(0,fraction)) * latest.value))
}
const graph = computed(() => {
  const values = samples.value.map(p => p.value[key.value])
  const low = Math.min(...values)
  const span = Math.max(...values) - low
  const yearlyFlow = annual.value && !aligned.value && key.value !== 'price' && key.value !== 'reservesUsd'
  return values.map((value, i) => ({
    x:6 + 388 * i / Math.max(1, values.length - 1),
    y:span ? 90 - 82 * (value - low) / span : 49,
    partial:yearlyFlow && samples.value[i]!.months < 12,
  }))
})
// Keep partial flow totals visible without drawing a false collapse in output.
const path = computed(() => graph.value.map((p,i) =>
  (i && (!aligned.value || samples.value[i]!.previous) && !p.partial && !graph.value[i-1]?.partial ? 'L' : 'M') + p.x + ',' + p.y).join(' '))
const cursor = computed(() => graph.value[index.value])
function value(amount:number) {
  return key.value === 'price' ? priceIndex(amount*100) : key.value === 'income' ? props.money(amount) : props.usd(amount)
}
const maxTrade = computed(() => Math.max(.001, ...props.links.partners.flatMap(p => [p.importsUsd, p.exportsUsd])))
const events = computed(() => [...props.links.shocks].reverse())
</script>

<template>
  <div v-if="current" class="history">
    <div class="history-controls">
      <select v-model="key" :aria-label="t('Economic indicator')">
        <option v-for="(label, name) in measures" :key="name" :value="name">{{ t(label) }}</option>
      </select>
      <div role="group" :aria-label="copy('Frequency','Četnost')">
        <button type="button" :aria-pressed="!annual" @click="annual=false">{{ t('Monthly') }}</button>
        <button type="button" :aria-pressed="annual" @click="annual=true">{{ t('Yearly') }}</button>
      </div>
    </div>
    <label v-if="matching" class="history-compare">
      <input v-model="compare" type="checkbox">
      <span>{{ copy('Same months each year','Stejné měsíce v každém roce') }} · {{ scope }}</span>
    </label>
    <div class="history-reading" aria-live="polite" aria-atomic="true">
      <div>
        <time :datetime="selectedLabel">{{ period(current) }}</time>
        <span v-if="annual && current.months<12" class="incomplete">
          · {{ current.months }} / 12 {{ copy('months','měsíců') }}
        </span>
      </div>
      <strong>{{ value(current.value[key]) }}</strong>
      <small v-if="change">
        {{ annual ? copy('Same period last year','Oproti stejnému období loni') : copy('From previous month','Oproti minulému měsíci') }}
        <b>{{ change }}</b>
      </small>
    </div>
    <template v-if="cursor && samples.length>1">
      <svg viewBox="0 0 400 98" role="img" :aria-label="t(measures[key]) + ' · ' + period(current) + ' · ' + value(current.value[key])" @click="selectPoint">
        <path d="M6 90H394 M6 49H394 M6 8H394" stroke="currentColor" opacity=".18" />
        <path :d="path" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round" />
        <template v-if="annual || samples.length<=24">
          <circle
            v-for="(point,i) in graph" :key="i" :cx="point.x" :cy="point.y" :r="point.partial?4:2.5"
            :fill="point.partial?'var(--raised)':'currentColor'" stroke="currentColor"
          />
        </template>
        <path :d="'M'+cursor.x+' 4V95'" stroke="var(--mint)" stroke-dasharray="3 3" />
        <circle :cx="cursor.x" :cy="cursor.y" r="5" stroke="var(--mint)" stroke-width="2" :fill="cursor.partial?'var(--raised)':'var(--mint)'" />
      </svg>
      <div class="history-range">
        <button type="button" :disabled="index<=0" :aria-label="copy('Previous period','Předchozí období')" @click="select(index-1)">‹</button>
        <input
          type="range" min="0" :max="latest" :value="index"
          :aria-label="t('Reporting period')" :aria-valuetext="selectedLabel" @input="select(($event.target as HTMLInputElement).valueAsNumber)"
        >
        <button type="button" :disabled="index===latest" :aria-label="copy('Next period','Další období')" @click="select(index+1)">›</button>
      </div>
      <div class="history-ends">
        <button type="button" @click="select(0)">{{ period(samples[0]!) }}</button>
        <button type="button" @click="select(latest)">{{ period(samples[latest]!) }}</button>
      </div>
    </template>
    <small v-if="annual">{{ t('Flows are summed over available months. Prices and reserves show the last month.') }}</small>
    <small v-if="key==='price'">{{ copy('Opening index = 100','Výchozí index = 100') }}</small>
    <small v-if="key==='output'">{{ t('Opening USD') }}</small>
    <div class="line"><strong>{{ t('Latest report') }}</strong>{{ links.series.at(-1)?.month.slice(0,7) }}</div>
    <details v-if="links.growth.length">
      <summary>{{ t('Monthly GDP change by factor') }}</summary>
      <div v-for="item in links.growth" :key="item.name" class="line">
        {{ t(labels[item.name] ?? item.name) }}<b>{{ number(100 * item.points) }} {{ t('pp') }}</b>
      </div>
    </details>
    <details>
      <summary>{{ t('Largest trading partners') }}</summary>
      <small>{{ t('Exports') }} / {{ t('Imports') }} · USD</small>
      <div v-for="p in links.partners" :key="p.country" class="pair">
        <div class="line">{{ partner(p.country) }} <b>{{ usd(p.exportsUsd) }} / {{ usd(p.importsUsd) }}</b></div>
        <i :style="{ width: 100 * p.exportsUsd / maxTrade + '%' }" />
        <i :style="{ width: 100 * p.importsUsd / maxTrade + '%' }" />
      </div>
      <p v-if="!links.partners.length">{{ t('No settled trade') }}</p>
    </details>
    <details>
      <summary>{{ t('Import dependence and utilization') }}</summary>
      <small>{{ t('Imported inputs / installed capacity in use') }}</small>
      <div v-for="p in links.producers" :key="p.name" class="line">{{ t(p.name) }}
        <b>{{ percent(p.importShare) }} / {{ p.installed ? percent(p.used / p.installed) : '—' }}</b>
      </div>
    </details>
    <details>
      <summary>{{ t('Household finances by quintile') }}</summary>
      <section v-for="b in links.baskets" :key="b.fifth">
        <strong>{{ t('Quintile') }} {{ b.fifth }}</strong>
        <div class="line">{{ t('Real household income') }}<b>{{ money(b.realIncome) }}</b></div>
        <div class="line">{{ t('Monthly inflation') }}<b>{{ percent(b.monthlyInflation) }}</b></div>
        <div class="quintile-bars" aria-hidden="true">
          <i :style="{width:100*Math.max(0,b.realIncome)/Math.max(1,...links.baskets.map(x=>x.realIncome))+'%'}" />
          <i :style="{width:100*Math.abs(b.monthlyInflation)/Math.max(.0001,...links.baskets.map(x=>Math.abs(x.monthlyInflation)))+'%',background:b.monthlyInflation>0?'var(--bad)':'var(--ok)'}" />
        </div>
        <div class="line">{{ t('Rent / owner burden') }}<b>{{ percent(b.tenantBurden) }} / {{ percent(b.ownerBurden) }}</b></div>
        <div class="line">{{ t('Deposits') }}<b>{{ money(b.deposits) }}</b></div>
        <div class="line">{{ t('Securities') }}<b>{{ money(b.securities) }}</b></div>
        <div class="line">{{ t('Property') }}<b>{{ money(b.property) }}</b></div>
      </section>
    </details>
    <details>
      <summary>{{ t('Reserve operations') }}</summary>
      <div v-if="intervention" class="line">{{ t(intervention > 0 ? 'FX sold' : 'FX bought') }}<b>{{ usd(Math.abs(intervention)) }}</b></div>
      <div>{{ t(labels[links.fx.reason] ?? links.fx.reason) }}</div>
      <div class="line">{{ t('Receipts / payments') }}<b>{{ usd(links.fx.receiptsUsd) }} / {{ usd(links.fx.paymentsUsd) }}</b></div>
      <div class="line">{{ t('Liquid reserves') }}<b>{{ usd(links.fx.liquidUsd) }}</b></div>
      <div class="line">{{ t('Pledged reserves') }}<b>{{ usd(links.fx.pledgedUsd) }}</b></div>
      <div class="line">{{ t('Frozen reserves') }}<b>{{ usd(links.fx.frozenUsd) }}</b></div>
      <div class="line">{{ t('Short / medium / long yields') }}
        <b>{{ percent(links.bonds.shortRate) }} / {{ percent(links.bonds.mediumRate) }} / {{ percent(links.bonds.longRate) }}</b>
      </div>
      <div class="line">{{ t('Equity index') }}<b>{{ number(links.credit.equityIndex) }}</b></div>
    </details>
    <details v-if="events.length">
      <summary>{{ t('Crisis timeline') }}</summary>
      <small>{{ t('Monthly change in GDP, prices and reserves') }}</small>
      <div v-for="item in events" :key="item.month" class="event">
        {{ item.month.slice(0,7) }} · {{ t(labels[item.cause] ?? item.cause) }}
        <div>{{ percent(item.outputChange) }} · {{ percent(item.inflation) }} · {{ usd(item.reserveChangeUsd) }}</div>
      </div>
    </details>
    <details v-if="links.defence.wars.length" open>
      <summary>{{ t('War economy') }}</summary>
      <section v-for="w in links.defence.wars" :key="w.id">
        <strong>{{ w.id }}</strong>
        <div class="line">{{ t('Allocated military spending') }}<b>{{ money(w.spending) }}</b></div>
        <div class="line">{{ t('Mobilized workers') }}<b>{{ number(w.workers) }}</b></div>
        <div class="line">{{ t('Civilian capacity diverted') }}<b>{{ money(w.civilCapacityLost) }}</b></div>
      </section>
    </details>
  </div>
</template>

<style scoped>
.history { font-variant-numeric:tabular-nums; margin-block:1rem }
.line { display:flex; flex-wrap:wrap; justify-content:space-between; align-items:baseline; gap:.3rem; padding:.22rem 0 }
.history-controls { display:flex; flex-wrap:wrap; gap:5px; align-items:stretch }
.history-controls select { flex:1 1 175px; min-width:0; max-width:100%; min-height:40px }
.history-controls [role=group] { display:flex; flex:1 0 auto }
.history-controls button { flex:auto; min-height:40px; font-size:14px; padding:4px 9px }
.history-controls button+button { margin-inline-start:-1px }
.history-controls button[aria-pressed=true] { position:relative; border-color:currentColor; color:var(--mint); font-weight:650; box-shadow:inset 0 -2px }
.history-compare { display:flex; align-items:center; gap:7px; cursor:pointer; padding-block:5px; font-size:14px; min-height:36px }
.history-compare input { accent-color:var(--mint) }
.history-reading { display:flex; flex-wrap:wrap; align-items:baseline; justify-content:space-between; gap:2px 6px; margin-block:10px; overflow-wrap:anywhere }
.history-reading strong { margin-inline-start:auto; text-align:right; font-size:1.04em }
.history-reading small { flex:1 1 100%; margin:0; font-size:13px }
.history-reading small b { color:var(--text); white-space:nowrap; margin-left:3px }
.incomplete { display:inline-block; font-size:13px; font-weight:600; color:var(--mint); margin-left:.35em }
.history svg { display:block; width:100%; height:auto; margin:4px 0; cursor:crosshair; color:var(--blue-ink) }
.history-range { display:grid; grid-template-columns:42px minmax(0,1fr) 42px; gap:8px; align-items:center }
.history-range button { font-size:22px; min-height:42px; padding:0 }
.history-range input { width:100%; min-width:0; height:42px; margin:0; cursor:pointer; padding:0 }
.history-ends { display:flex; justify-content:space-between; gap:5px }
.history-ends button { border:none; background:none; padding:1px 3px; font-size:13px; min-height:30px; color:var(--blue-ink) }
.history-ends button:hover { text-decoration:underline }
@media (max-width:720px),(pointer:coarse),(max-height:500px) {
  .history-ends button,.history-controls button,.history-controls select { min-height:42px }
}
.history details { border-top:1px solid var(--line); margin:0; padding:.6rem 0 }
.history summary { font-weight:600; cursor:pointer }
.history small { display:block; margin-block:.45rem; color:var(--muted) }
.pair, .event, .history section { padding:.45rem 0; overflow-wrap:anywhere }
.pair i { display:block; height:4px; background:#489c91; margin:.2rem 0 }
.pair i:last-child { background:#bc8b47 }
</style>
