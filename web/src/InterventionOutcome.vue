<script setup lang="ts">
import { ref } from 'vue'
import { request } from './api'
import { t } from './observer/locale'
import { formatMoney } from './money'
import { numberFormat, dateFormat, percentLabel as pct } from './format'

const props = defineProps<{ base: string; eventId: string; date: string }>()
type Outcome = {
  through: string
  events: { id: string; title: string; date: string; countryId: string }[]
  outcomes: { published: string; population: number; realOutputUsd: number; employment: number
    support: number; debtUsd: number; shortfall: number }[]
}
const result = ref<Outcome>()
const busy = ref(false)
const failed = ref(false)
const num = numberFormat({ maximumFractionDigits: 2 }).format
const day = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
async function toggle(event: Event) {
  if (!(event.target as HTMLDetailsElement).open || busy.value || result.value) return
  const params = new URLSearchParams({ eventId: props.eventId })
  if (props.date) params.set('date', props.date)
  busy.value = true
  failed.value = false
  try {
    result.value = await request<Outcome>(props.base + '/outcome?' + params)
  } catch {
    failed.value = true
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <details class="outcome" @toggle="toggle">
    <summary>{{ t('Follow this intervention') }}</summary>
    <p v-if="busy">{{ t('Loading…') }}</p>
    <p v-if="failed">{{ t('History unavailable for this date or world.') }}</p>
    <template v-if="result">
      <h4>{{ t('Linked events through') }} {{ day(new Date(result.through)) }}</h4>
      <p v-for="e in result.events" :key="e.id">{{ day(new Date(e.date)) }} · {{ e.countryId }} · {{ e.title }}</p>
      <small v-if="!result.events.length">{{ t('No linked events yet.') }}</small>
      <small v-if="result.events.length === 50">{{ t('Showing up to 50 events.') }}</small>
      <h4>{{ t('National indicators over time') }}</h4>
      <small>{{ t('Many factors affect these figures. Only the events above are explicitly linked.') }}</small>
      <p v-if="!result.outcomes.length">{{ t('No published figures yet.') }}</p>
      <div v-else class="series" tabindex="0">
        <table>
          <thead><tr>
            <th v-for="label in ['Published','Population','Monthly real GDP','Employment','Government support','Debt','Food shortfall']" :key="label">{{ t(label) }}</th>
          </tr></thead>
          <tbody><tr v-for="o in result.outcomes" :key="o.published">
            <th scope="row">{{ day(new Date(o.published)) }}</th><td>{{ num(o.population) }}</td>
            <td>{{ formatMoney(o.realOutputUsd,'USD',1) }}</td><td>{{ pct(o.employment) }}</td>
            <td>{{ num(o.support) }} %</td><td>{{ formatMoney(o.debtUsd,'USD',1) }}</td><td>{{ pct(o.shortfall) }}</td>
          </tr></tbody>
        </table>
      </div>
    </template>
  </details>
</template>

<style scoped>
.outcome {margin-top:8px;min-width:0}
summary {cursor:pointer;color:var(--mint)}
.series {overflow:auto;max-height:300px;margin-top:8px}
th,td {font-size:.87em;text-align:right;padding:6px;white-space:nowrap;border-bottom:1px solid var(--line)}
th {background:var(--raised);position:sticky;left:0}
thead th {top:0;z-index:1}
thead th:first-child {z-index:2}
</style>
