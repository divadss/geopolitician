<script setup lang="ts">
import { computed } from 'vue'
import type { ResearchView } from './api'
import { numberFormat, periodLabel } from './format'
import { localTerritory } from './observer/place-names'
import { t } from './observer/locale'

const props = defineProps<{ funding: ResearchView }>()
const year = computed(() => props.funding.review)
const sectors = ['industry', 'services'] as const
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 3 })
const show = (value: number | null) => value == null ? '—' : percent.format(value)
function row(label: string, total: number | null, budget: number | null) {
  return { label, budget, total, other: total == null || budget == null ? null : Math.max(0, total - budget) }
}
const periods = computed(() => {
  const { through, months, outputShare, governmentShare, review } = props.funding
  const rows = []
  if (months > 0) rows.push(row(periodLabel(through), outputShare, governmentShare))
  if (review) rows.push(row(String(review.year), review.outputShare, review.governmentShare))
  return rows
})
</script>

<template>
  <div class="research-ledger">
    <h4>{{ t('Research funding as a share of GDP') }}</h4>
    <p v-if="funding.months > 0" class="comparison-note">{{ t('Year to date') }} · {{ periodLabel(funding.through) }}</p>
    <table :aria-label="t('Research funding as a share of GDP')">
      <thead>
        <tr><th scope="col">{{ t('Funding') }}</th><th v-for="p in periods" :key="p.label" scope="col">{{ p.label }}</th></tr>
      </thead>
      <tbody>
        <tr><th scope="row">{{ t('Public funding') }}</th><td v-for="p in periods" :key="p.label">{{ show(p.budget) }}</td></tr>
        <tr><th scope="row">{{ t('Other funding') }}</th><td v-for="p in periods" :key="p.label">{{ show(p.other) }}</td></tr>
        <tr><th scope="row">{{ t('Total research') }}</th><td v-for="p in periods" :key="p.label"><strong>{{ show(p.total) }}</strong></td></tr>
      </tbody>
    </table>
    <p v-if="funding.unpaidShare" class="unpaid">
      {{ t('Unpaid research bills') }} · {{ periodLabel(funding.through) }} · {{ show(funding.unpaidShare) }}
    </p>
    <template v-if="year">
      <h4>{{ t('Change in available technology') }} · {{ year.year }}</h4>
      <table :aria-label="t('Change in available technology')">
        <thead>
          <tr><th scope="col">{{ t('Contribution') }}</th><th scope="col">{{ t('Industry') }}</th><th scope="col">{{ t('Services') }}</th></tr>
        </thead>
        <tbody>
          <tr>
            <th scope="row">{{ t('Domestic results') }}</th>
            <td v-for="s in sectors" :key="s">{{ show(year[s].researchGain) }}</td>
          </tr>
          <tr>
            <th scope="row">{{ t('Transfer from abroad') }}</th>
            <td v-for="s in sectors" :key="s">{{ show(year[s].transferGain) }}</td>
          </tr>
          <tr v-if="year.industry.partner || year.services.partner">
            <th scope="row">{{ t('Main partner') }}</th>
            <td v-for="s in sectors" :key="s">{{ year[s].partner ? localTerritory(year[s].partner) : '—' }}</td>
          </tr>
          <tr v-if="year.industry.partner || year.services.partner">
            <th scope="row">{{ t('Months of contact') }}</th>
            <td v-for="s in sectors" :key="s">{{ year[s].partner ? year[s].contactMonths : '—' }}</td>
          </tr>
        </tbody>
      </table>
      <p class="comparison-note">
        {{ t('Active partners') }} · {{ year.partners }}
        <template v-if="year.restricted"> · {{ t('Restricted contacts') }} · {{ year.restricted }}</template>
      </p>
      <p v-if="year.months < 12" class="comparison-note">{{ t('Months recorded') }} · {{ year.months }} / 12</p>
    </template>
    <p class="comparison-note">{{ t('The effects of funded research appear after the work is completed.') }}</p>
  </div>
</template>

<style scoped>
.research-ledger { font-variant-numeric: tabular-nums; min-width: 0; }
.research-ledger h4 { margin: 14px 0 5px; font-size: 1em; }
.research-ledger table { width: 100%; table-layout: fixed; }
.research-ledger :is(td, th) { white-space: normal; overflow-wrap: anywhere; padding-inline: 5px; }
.research-ledger th:first-child { width: 42%; text-align: left; }
.research-ledger :is(td, th:not(:first-child)) { text-align: right; }
.research-ledger .unpaid { color: var(--gold); }
</style>
