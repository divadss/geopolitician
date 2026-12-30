<script setup lang="ts">
import {t} from './observer/locale'
import Spark from './observer/AtlasSpark.vue'
import CountryField from './CountryField.vue'
import { displayCountry } from './observer/preferences'
import { durationLabel, numberFormat } from './format'
import { computed, ref } from 'vue'
import type { SecurityProfile } from './api'
import { formatMoney } from './money'

const props = defineProps<{ profile: SecurityProfile }>()
const selected = ref('')
const peer = computed(() => props.profile.peers?.find(item => item.countryId === selected.value))
const report = computed(() => props.profile.defense?.service)
const months = computed(() => (props.profile.defense?.budgetHistory ?? []).filter(row => row.service).reverse())
const metrics = computed(() => report.value ? [
  ['Professionalism', report.value.professionalism], ['Experience', report.value.experience],
  ['Morale', report.value.morale], ['War weariness', report.value.weariness],
  ['Recovery burden', report.value.recoveryBurden],
] as const : [])
const number = numberFormat({ maximumFractionDigits: 1 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 2 })
function display(value?: number | null, format = number) {
  return value == null ? '—' : format.format(value)
}
</script>

<template>
  <section v-if="profile.defense" class="ministry" aria-label="Ministry of defense">
    <h3>Ministry of defense</h3>
    <template v-if="report">
      <small>Indices out of 100 · {{ profile.defense.settledMonth?.slice(0, 7) }}</small>
      <div v-for="([name, value], i) in metrics" :key="name" class="indicator">
        <span>{{ name }}</span>
        <span class="track" aria-hidden="true"><i :class="{ burden: i >= 3 }" :style="{ width: value + '%' }" /></span>
        <strong>{{ display(value) }}</strong>
      </div>
      <dl>
        <div><dt>Reserves</dt><dd>{{ report.reserveStatus }}</dd></div>
        <div><dt>Intake / in training</dt><dd>{{ display(report.recruits) }} / {{ display(report.training) }}</dd></div>
        <div><dt>Entered / left regular service</dt><dd>{{ display(report.graduates) }} / {{ display(report.departures) }}</dd></div>
        <div><dt>Participation days</dt><dd>{{ report.activeDays }}</dd></div>
        <div><dt>Additional spending and benefits</dt><dd>{{ formatMoney(report.extraCost, profile.currencyId, profile.unitsPerDollar) }}</dd></div>
        <div><dt>Recorded conflict deaths to date</dt><dd>{{ display(report.deaths) }}</dd></div>
        <div><dt>Residents still displaced</dt><dd>{{ display(report.displaced) }}</dd></div>
      </dl>
      <details>
        <summary>Personnel and spending · {{ durationLabel(months.length, 'month') }}</summary>
        <div v-if="months.length>1" class="folio">
          <div class="line">{{ t('Mobilized reserves') }}<Spark style="width:55%;height:44px" :values="months.map(r=>r.service!.mobilized).reverse()" label="Mobilized reserves" /></div>
          <div class="line">{{ t('Regulars') }}<Spark style="width:55%;height:44px" :values="months.map(r=>r.service!.regulars).reverse()" label="Regulars" /></div>
        </div>
        <div class="scroll">
          <table aria-label="Monthly defense ledger">
            <thead><tr><th>Month</th><th>Regulars</th><th>Called up</th><th>Spending (m {{ profile.currencyId }})</th><th>GDP share¹</th></tr></thead>
            <tbody>
              <tr v-for="row in months" :key="row.month">
                <td>{{ row.month.slice(0, 7) }}</td><td>{{ display(row.service?.regulars) }}</td>
                <td>{{ display(row.service?.mobilized) }}</td><td>{{ display(row.spending) }}</td>
                <td>{{ display(row.service?.spendingShare, percent) }}</td>
              </tr>
            </tbody>
          </table>
        </div>
        <small>¹ Based on the latest GDP available at budget settlement.</small>
      </details>
    </template>
    <details v-if="profile.peers?.length">
      <summary>Compare countries</summary>
      <CountryField>
        <select v-model="selected" aria-label="Compare defense with">
          <option value="">Select a country</option>
          <option v-for="other in profile.peers" :key="other.countryId" :value="other.countryId">{{ displayCountry({ id: other.countryId, name: other.name }) }}</option>
        </select>
      </CountryField>
      <table v-if="peer" aria-label="Defense comparison">
        <thead><tr><th>Indicator</th><th>{{ profile.countryId }}</th><th>{{ peer.countryId }}</th></tr></thead>
        <tbody>
          <tr><td>Active</td><td>{{ display(profile.defense.activePersonnel) }}</td><td>{{ display(peer.activePersonnel) }}</td></tr>
          <tr><td>Reserves</td><td>{{ display(profile.defense.reserves) }}</td><td>{{ display(peer.reserves) }}</td></tr>
          <tr><td>Readiness</td><td>{{ display(profile.defense.readiness) }}</td><td>{{ display(peer.readiness) }}</td></tr>
          <tr><td>Spending / GDP</td><td>{{ display(report?.spendingShare, percent) }}</td><td>{{ display(peer.spendingShare, percent) }}</td></tr>
          <tr><td>Weariness</td><td>{{ display(report?.weariness) }}</td><td>{{ display(peer.weariness) }}</td></tr>
        </tbody>
      </table>
    </details>
  </section>
</template>

<style scoped>
.ministry { padding: 14px; border: 1px solid var(--line); background: var(--raised); border-radius: 8px; margin-block: 12px; }
.ministry h3 { margin: 0 0 6px; }
.ministry small { color: var(--muted); }
.indicator { display: grid; grid-template-columns: minmax(0, 1fr) minmax(40px, 1fr) 40px; align-items: center; gap: 8px; font-size: 13px; margin-top: 9px; }
.indicator strong { text-align: right; font-variant-numeric: tabular-nums; }
.track { background: var(--line); height: 6px; border-radius: 3px; overflow: hidden; }
.track i { display: block; height: 100%; background: var(--mint); }
.track .burden { background: var(--gold); }
.ministry details { margin-top: 12px; }
.scroll { overflow-x: auto; }
.ministry .country-field { margin-top: 10px; }
.ministry table { font-size: 12px; font-variant-numeric: tabular-nums; }
</style>
