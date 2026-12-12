<script setup lang="ts">
import { computed } from 'vue'
import type { DefenseIndustryMonth } from './api'
import { formatMoney } from './money'
import { t } from './observer/locale'
import { prefs } from './observer/preferences'

const props = defineProps<{book:DefenseIndustryMonth;country:string;location:(id:string)=>string;currency:string;rate:number}>()
const review = computed(()=>props.book.review)
const vote = computed(()=>review.value.vote)
const program = computed(()=>props.book.program)
const jobs = computed(()=>props.book.firms.reduce((sum,f)=>sum+f.jobs,0))
const deals = computed(()=>[...props.book.deals].sort((a,b)=>b.value-a.value))
const indices = computed(()=>[
  ['Cabinet preference',review.value.cabinetPreference],['Public support for orders',review.value.publicSupport],
  ['Business pressure',review.value.businessPressure],['Union pressure',review.value.unionPressure],
] as const)
const num = (x:number)=>x.toLocaleString(prefs.language,{maximumFractionDigits:2})
const pct = (x:number)=>x.toLocaleString(prefs.language,{style:'percent',maximumFractionDigits:3})
const usd = (x:number)=>formatMoney(x,'USD',1)
const local = (x:number)=>formatMoney(x,props.currency,props.rate)
</script>

<template>
  <section class="contractors" aria-label="Defense industry">
    <div class="line"><h3>Defense industry</h3><small>{{ book.month.slice(0,7) }}</small></div>
    <p>Monthly estimates · included in defense spending</p>
    <div class="tiles">
      <div><small>Domestic orders</small><strong>{{ usd(book.domestic) }}</strong></div>
      <div><small>Industrial jobs</small><strong>{{ num(jobs) }}</strong></div>
      <div><small>Imports</small><strong>{{ usd(book.imports) }}</strong></div>
      <div><small>Exports</small><strong>{{ usd(book.exports) }}</strong></div>
    </div>
    <details>
      <summary>Regional contractors · {{ book.firms.length }}</summary>
      <p>Available investment · {{ usd(book.budget) }}</p>
      <p>Other investment · {{ usd(book.otherInvestment) }}</p>
      <p>Input cost index · {{ num(book.costIndex) }}</p>
      <article v-for="firm in book.firms" :key="firm.id">
        <div class="line"><strong>{{ location(firm.regionId) }}</strong><b>{{ firm.public ? t('State-owned') : t('Private') }}</b></div>
        <small>{{ firm.id }} · {{ num(firm.jobs) }} {{ t('jobs') }}</small>
        <div class="line"><span>Revenue</span>{{ usd(firm.revenue) }}</div>
        <div class="line"><span>Costs</span>{{ usd(firm.costs) }}</div>
        <div class="line"><span>Operating result</span>{{ usd(firm.revenue-firm.costs) }}</div>
        <div class="line"><span>Equity</span>{{ usd(firm.equity) }}</div>
        <p v-if="firm.cancelled">Order cuts · {{ usd(firm.cancelled) }}</p>
        <b v-if="firm.change && firm.change!=='Order cuts'">{{ t(firm.change) }}</b>
      </article>
    </details>
    <details>
      <summary>Trade and export controls · {{ deals.length }}</summary>
      <article v-if="program">
        <strong>Joint industrial programme</strong>
        <p>{{ program.since.slice(0,7) }} · {{ location(program.first) }} {{ usd(program.firstShare) }} · {{ location(program.second) }} {{ usd(program.secondShare) }}</p>
      </article>
      <article v-for="deal in deals" :key="deal.seller+deal.buyer">
        <div class="line"><strong>{{ deal.buyer===country ? t('Imports') : t('Exports') }} · {{ location(deal.buyer===country ? deal.seller : deal.buyer) }}</strong>{{ usd(deal.value) }}</div>
        <small>Consecutive months · {{ deal.months }}</small>
      </article>
      <p v-if="!deals.length">No settled contracts</p>
      <article v-for="ban in book.restrictions" :key="ban.seller+ban.buyer">
        <b>{{ t(ban.reason) }}</b>
        <p>{{ location(ban.seller) }} → {{ location(ban.buyer) }}</p>
      </article>
    </details>
    <details>
      <summary>Spending debate</summary>
      <p>Estimated indices · out of 100</p>
      <div v-for="[label,value] in indices" :key="label" class="index">
        <div class="line"><span>{{ t(label) }}</span><strong>{{ num(value) }}</strong></div>
        <div class="meter"><i :style="{width:value+'%'}" /></div>
      </div>
      <article v-if="vote">
        <div class="line"><strong>{{ t(vote.authority) }}</strong><b>{{ vote.approved>0 ? t('Approved') : t('Rejected') }}</b></div>
        <p>{{ t(vote.reason) }} · {{ vote.yes }}/{{ vote.total }} <span v-if="vote.upperTotal"> · {{ t('Upper chamber') }} {{ vote.upperYes }}/{{ vote.upperTotal }}</span></p>
        <p>Extraordinary request · {{ local(vote.requested) }}</p>
        <p>Approved supplement · {{ local(vote.approved) }}</p>
        <div v-if="vote.approved>0">
          <div class="line"><span>School and health funding cut</span><strong>{{ pct(review.serviceCut) }}</strong></div>
          <div class="line"><span>Infrastructure budget cut</span><strong>{{ pct(review.projectCut) }}</strong></div>
        </div>
      </article>
      <p v-else>No extraordinary vote this month</p>
      <article>
        <strong>Civilian funding needs</strong>
        <div class="line"><span>Education shortfall</span>{{ pct(review.schoolGap) }}</div>
        <div class="line"><span>Healthcare shortfall</span>{{ pct(review.healthGap) }}</div>
        <div class="line"><span>Infrastructure condition gap</span>{{ pct(review.infrastructureGap) }}</div>
      </article>
    </details>
  </section>
</template>

<style scoped>
.contractors{margin:12px 0;padding:14px;background:var(--raised);border:1px solid var(--line);border-radius:12px;overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
.contractors h3{margin:0}
.contractors p,.contractors small{color:var(--muted);margin:7px 0}
.contractors b{color:var(--gold)}
.line{display:flex;justify-content:space-between;align-items:baseline;gap:6px;flex-wrap:wrap;margin:5px 0}
.tiles{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(126px,100%),1fr));gap:7px;margin:12px 0}
.tiles div{padding:9px;background:var(--panel);border-radius:8px}
.tiles strong{display:block;margin-top:3px}
.contractors article,.contractors details{border-top:1px solid var(--line);padding:7px 0}
.contractors summary{cursor:pointer;font-weight:600;padding:5px 0}
.index{margin:10px 0}
.meter{height:5px;background:var(--panel);border-radius:4px;overflow:hidden}
.meter i{display:block;background:var(--mint);height:100%}
</style>
