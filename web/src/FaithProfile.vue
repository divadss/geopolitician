<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'

import { computed, ref } from 'vue'
import { numberFormat } from './format'
import { t } from './observer/locale'
import type { FaithBrief } from './faith'

const props = defineProps<{ shares: Record<string,number>; report?: FaithBrief|null }>()
const percentage = numberFormat({style:'percent',maximumFractionDigits:2})
const ordered = computed(() => Object.entries(props.shares).sort((a,b) => b[1]-a[1]))
const expanded = ref(false)
const selected = ref('')
const current = computed(() => ordered.value.some(([name]) => name === selected.value) ? selected.value : ordered.value[0]?.[0] ?? '')
const history = computed(() => (props.report?.history ?? []).map(row => ({
  year:row.date.slice(0,4), value:row.shares[current.value] ?? 0
})))
const line = computed(() => {
  const values = history.value.map(row => row.value)
  const min = Math.min(...values)
  const span = Math.max(.001, Math.max(...values) - min)
  return values.map((y,i) => (2 + 296*i/Math.max(1,values.length-1)) + ',' + (55 - (y-min)/span*50)).join(' ')
})
const drivers = computed(() => {
  const r = props.report
  return r ? [['Unequal treatment',r.exclusion],['Political divisions',r.polarization],
    ['Lack of tolerance',r.tolerance == null ? undefined : 100-r.tolerance],['Policy backlash',r.law?.reaction]]
    .filter((row):row is [string,number] => typeof row[1]==='number' && row[1]>0).sort((a,b)=>b[1]-a[1]) : []
})
</script>
<template>
  <section class="faith-profile">
    <h3>{{ t('Religion') }}</h3>
    <p v-if="report?.site">{{ t('Sacred site') }} · {{ report.site }}</p>
    <p v-if="report?.law">{{ report.law.established ? t('Established religion') + ' · ' + t(report.law.established) : t('Secular state') }}</p>
    <Signals v-if="ordered.length" :title="t('Religion')" kind="ring" :format="percentage.format" :rows="ordered.map(([name,value])=>({name,value}))" />
    <div v-for="[name, share] in expanded ? ordered : ordered.slice(0,5)" :key="name" class="belief-row">
      <span>{{ t(name) }}</span><strong>{{ share < .0001 ? '&lt; 0.01 %' : percentage.format(share) }}</strong>
      <i><b :style="{width:share*100+'%'}" /></i>
    </div>
    <button v-if="ordered.length>5" type="button" class="see" :aria-expanded="expanded" @click="expanded=!expanded">
      {{ t(expanded?'Show less':'All affiliations') }} · {{ ordered.length }}
    </button>
    <template v-if="history.length>1">
      <label class="chart-choice">{{ t('Affiliation over time') }}
        <select v-model="selected">
          <option value="">{{ t(ordered[0]![0]) }}</option>
          <option v-for="[name] in ordered.slice(1)" :key="name" :value="name">{{ t(name) }}</option>
        </select>
      </label>
      <svg viewBox="0 0 300 60" role="img" :aria-label="t(current)" class="trend">
        <path d="M2 5H298 M2 30H298 M2 55H298" stroke="currentColor" opacity=".14" />
        <polyline :points="line" stroke="currentColor" fill="none" stroke-width="2.4" stroke-linejoin="round" />
        <title>{{ history.map(h=>h.year+' · '+percentage.format(h.value)).join(' / ') }}</title>
      </svg>
      <div class="timeline"><span v-for="h of [history[0]!,history.at(-1)!]" :key="h.year">{{ h.year }} · {{ percentage.format(h.value) }}</span></div>
      <details>
        <summary>{{ t('Annual shares') }}</summary>
        <dl><div v-for="h in history" :key="h.year"><dt>{{ h.year }}</dt><dd>{{ percentage.format(h.value) }}</dd></div></dl>
      </details>
    </template>
    <template v-if="report">
      <h3>{{ t('Society and institutions') }}</h3>
      <dl>
        <div><dt>{{ t('Religious practice') }}</dt><dd>{{ Math.round(report.practice) }}/100</dd></div>
        <div v-if="report.freedom!=null"><dt>{{ t('Religious freedom') }}</dt><dd>{{ Math.round(report.freedom) }}/100</dd></div>
        <div v-if="report.tolerance!=null"><dt>{{ t('Tolerance') }}</dt><dd>{{ Math.round(report.tolerance) }}/100</dd></div>
        <div><dt>{{ t('Community outreach') }}</dt><dd>{{ Math.round(report.services) }}/100</dd></div>
        <div><dt>{{ t('Social tension') }}</dt><dd>{{ Math.round(report.tension) }}/100</dd></div>
        <div v-if="report.refugees"><dt>{{ t('Departures due to persecution') }}</dt><dd>{{ report.refugees }}</dd></div>
        <div v-if="report.protest"><dt>{{ t('Last protest') }}</dt><dd>{{ t(report.protest) }}</dd></div>
      </dl>
      <details v-if="drivers.length">
        <summary>{{ t('Sources of tension') }}</summary>
        <Signals :title="t('Sources of tension')" :limit="100" :rows="drivers.map(([name,value])=>({name,value}))" />
        <dl><div v-for="[cause,value] in drivers" :key="cause"><dt>{{ t(cause) }}</dt><dd>{{ Math.round(value) }}/100</dd></div></dl>
      </details>
    </template>
  </section>
</template>
<style scoped>
.faith-profile { min-width:0; font-variant-numeric:tabular-nums }
.belief-row,.timeline,.chart-choice { display:flex; flex-wrap:wrap; align-items:baseline; justify-content:space-between; gap:4px 10px; margin:.6rem 0 }
.belief-row i { width:100%; background:color-mix(in srgb,currentColor 10%,transparent); height:4px; border-radius:2px }
.belief-row b { display:block; height:100%; background:#38988a; border-radius:2px }
.see,summary { font:inherit; font-size:.88em; cursor:pointer; padding:.45rem 0 }
.see { border:none; background:none; color:inherit; text-decoration:underline; text-underline-offset:3px }
.chart-choice { margin-top:1rem }
.chart-choice select { max-width:100%; min-width:0 }
.trend { color:#359581; width:100%; display:block }
.timeline { font-size:.87em }
</style>
