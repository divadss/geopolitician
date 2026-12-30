<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { t } from './observer/locale'
import { numberFormat } from './format'
import type { EconomicLinks, EconomicSample } from './api'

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
const index = ref<number>()
const samples = computed(() => {
  if (!annual.value) return props.links.series
  const years: EconomicSample[] = []
  for (const p of props.links.series) {
    const year = p.month.slice(0, 4)
    if (years.at(-1)?.month !== year) years.push({ ...p, month: year })
    else {
      const row = years.at(-1)!
      row.output += p.output
      row.income += p.income
      row.importsUsd += p.importsUsd
      row.exportsUsd += p.exportsUsd
      row.reservesUsd = p.reservesUsd
      row.price = p.price
    }
  }
  return years
})
// Keep the selected period across indicators and live updates. At the end,
// follow the newest close as fresh reports arrive.
watch([annual, () => props.links.series[0]?.month], () => { index.value = undefined })
watch(() => samples.value.length, length => {
  if (index.value != null && index.value >= length) index.value = undefined
})
function selectPeriod(event: Event) {
  const position = (event.target as HTMLInputElement).valueAsNumber
  index.value = position === samples.value.length - 1 ? undefined : position
}
const current = computed(() => samples.value[index.value ?? -1] ?? samples.value.at(-1))
const graph = computed(() => {
  const values = samples.value.map(p => p[key.value])
  const low = Math.min(...values)
  const span = Math.max(...values) - low
  return values.map((value, i) => ({
    x: 4 + 392 * i / Math.max(1, values.length - 1), y: span ? 90 - 82 * (value - low) / span : 49,
  }))
})
const cursor = computed(() => graph.value[index.value ?? -1] ?? graph.value.at(-1))
function value(amount: number) {
  return key.value === 'price' ? number(amount) : key.value === 'income' ? props.money(amount) : props.usd(amount)
}
const maxTrade = computed(() => Math.max(.001, ...props.links.partners.flatMap(p => [p.importsUsd, p.exportsUsd])))
const events = computed(() => [...props.links.shocks].reverse())
</script>

<template>
  <div v-if="current" class="history">
    <div class="controls">
      <select v-model="key" :aria-label="t('Economic indicator')">
        <option v-for="(label, name) in measures" :key="name" :value="name">{{ t(label) }}</option>
      </select>
      <button type="button" :aria-pressed="annual" @click="annual = !annual">{{ t(annual ? 'Yearly' : 'Monthly') }}</button>
    </div>
    <div class="line"><time>{{ current.month.slice(0,7) }}</time><strong>{{ value(current[key]) }}</strong></div>
    <svg v-if="cursor" viewBox="0 0 400 98" role="img" :aria-label="t(measures[key])">
      <path d="M4 90H396 M4 49H396 M4 8H396" stroke="currentColor" opacity=".14" />
      <polyline :points="graph.map(p => p.x + ',' + p.y).join(' ')" fill="none" stroke="currentColor" stroke-width="2" />
      <circle :cx="cursor.x" :cy="cursor.y" r="4" fill="currentColor" />
    </svg>
    <input
      v-if="samples.length > 1" type="range" min="0" :max="samples.length - 1" :value="index ?? samples.length - 1"
      :aria-label="t('Reporting period')" :aria-valuetext="current.month.slice(0,7)" @input="selectPeriod"
    >
    <small v-if="annual">{{ t('Flows are summed over available months. Prices and reserves show the last month.') }}</small>
    <small v-if="key === 'output'">{{ t('Opening USD') }}</small>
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
.history { font-variant-numeric: tabular-nums; margin-block: 1rem; }
.controls, .line { display:flex; flex-wrap:wrap; justify-content:space-between; align-items:baseline; gap:.3rem; padding:.22rem 0 }
.controls select { min-width:0; max-width:100% }
.history svg, .history input { display:block; width:100%; margin:.25rem 0 }
.history details { border-top:1px solid var(--line); margin:0; padding:.6rem 0 }
.history summary { font-weight:600; cursor:pointer }
.history small { display:block; margin-block:.45rem; color:var(--muted) }
.pair, .event, .history section { padding:.45rem 0; overflow-wrap:anywhere }
.pair i { display:block; height:4px; background:#489c91; margin:.2rem 0 }
.pair i:last-child { background:#bc8b47 }
</style>
