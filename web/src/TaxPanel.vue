<script setup lang="ts">
import { computed } from 'vue'
import type { PublicAccounts } from './api'
import { durationLabel, percentLabel, periodLabel } from './format'
import { localUnits, shortMoney } from './money'

const props = defineProps<{ ledger: PublicAccounts; currency: string; rate: number }>()
const schedule = computed(() => props.ledger.law.taxes)
const scale = computed(() => schedule.value.personalScale)
const threshold = (value: number) => localUnits(value, props.currency)
const marginalRate = (rate: number) => {
  const reference = scale.value?.referenceRate
  return percentLabel(Math.min(.75, rate * (reference ? props.rate / reference : 1)))
}
const taxes = computed(() => props.ledger.taxes)
const insurance = computed(() => props.ledger.law.insurance)
const separateHealth = computed(() => (insurance.value?.healthShare ?? 0) > 0)
const healthPayment = computed(() => {
  // The tax view sends only the payment for the current collection period.
  const current = taxes.value
  if (current?.insuredHealth != null) return { date: current.month, amount: current.insuredHealth }
  const last = props.ledger.months.at(-1)
  if (last?.insuredHealth != null) return { date: last.first, amount: last.insuredHealth }
  return null
})
const money = (x: number) => shortMoney(x, props.currency)
const rates = computed(() => {
  const s = schedule.value
  const extra = props.rate > 0 ? s.upperSurcharge : 0
  return [
    ['Up to average earnings', props.rate * (1 - s.progression)],
    ['Above average earnings', props.rate + extra],
    ['Above 1.8 × average earnings', props.rate * (1 + s.progression) + extra],
  ] as const
})
</script>

<template>
  <section class="collection" aria-label="Tax system">
    <h3>Tax rates and allowances</h3>
    <dl>
      <template v-if="scale">
        <div v-if="scale.exemption"><dt>Annual personal allowance</dt><dd>{{ threshold(scale.exemption) }}</dd></div>
        <div v-if="scale.credit"><dt>Annual tax credit</dt><dd>{{ threshold(scale.credit) }}</dd></div>
      </template>
      <template v-else>
        <div><dt>Tax-free share of average earnings</dt><dd>{{ percentLabel(schedule.allowance) }}</dd></div>
        <div v-for="[label, value] in rates" :key="label"><dt>{{ label }}</dt><dd>{{ percentLabel(value) }}</dd></div>
      </template>
      <div><dt>Social contributions to the state budget</dt><dd>{{ percentLabel(schedule.social) }}</dd></div>
      <div v-if="insurance?.premium"><dt>Separate pension premium on wages</dt><dd>{{ percentLabel(insurance.premium) }}</dd></div>
      <div v-if="!separateHealth || schedule.health">
        <dt>Health contributions to the state budget</dt><dd>{{ percentLabel(schedule.health) }}</dd>
      </div>
      <template v-if="separateHealth">
        <div><dt>Health insurance</dt><dd>Separate fund</dd></div>
        <div v-if="healthPayment">
          <dt><span>Care paid by health insurance</span> · {{ periodLabel(healthPayment.date) }}</dt>
          <dd>{{ money(healthPayment.amount) }}</dd>
        </div>
      </template>
      <div v-if="schedule.resourceRate"><dt>Public share of fuel production</dt><dd>{{ percentLabel(schedule.resourceRate) }}</dd></div>
      <div v-if="schedule.reduced"><dt>Reduced sales tax</dt><dd>{{ percentLabel(schedule.reduced) }}</dd></div>
      <div><dt>Corporate tax</dt><dd>{{ percentLabel(schedule.company) }}</dd></div>
      <div><dt>Exempt share of consumption</dt><dd>{{ percentLabel(schedule.exemptShare) }}</dd></div>
    </dl>
    <details v-if="scale" :open="scale.bands.length <= 5">
      <summary>Annual income tax brackets</summary>
      <p>Each rate applies only to taxable income within that band.</p>
      <dl>
        <div v-for="band in scale.bands" :key="band.floor">
          <dt><span>From</span> {{ threshold(band.floor) }}</dt><dd>{{ marginalRate(band.rate) }}</dd>
        </div>
        <div v-if="scale.additionalRate"><dt>Local share of wage tax</dt><dd>{{ marginalRate(scale.additionalRate) }}</dd></div>
        <div v-if="schedule.upperSurcharge"><dt>Additional levy above average pay</dt><dd>{{ percentLabel(schedule.upperSurcharge) }}</dd></div>
      </dl>
    </details>
    <template v-if="taxes">
      <h3>Tax collection · {{ periodLabel(taxes.month) }}</h3>
      <dl>
        <div><dt>New assessments</dt><dd>{{ money(taxes.assessed) }}</dd></div>
        <div><dt>Collected on current bills</dt><dd>{{ money(taxes.collected) }}</dd></div>
        <div><dt>Tax relief</dt><dd>{{ money(taxes.relief) }}</dd></div>
        <div><dt>Recovered tax arrears</dt><dd>{{ money(taxes.recovered) }}</dd></div>
        <div><dt>Written off</dt><dd>{{ money(taxes.writtenOff) }}</dd></div>
        <div v-if="taxes.transferred"><dt v-if="taxes.transferred < 0">Tax claims inherited</dt><dt v-else>Tax claims transferred out</dt><dd>{{ money(Math.abs(taxes.transferred)) }}</dd></div>
        <div><dt>Outstanding assessments</dt><dd>{{ money(taxes.outstanding) }}</dd></div>
        <div><dt>Households</dt><dd>{{ money(taxes.households) }}</dd></div>
        <div><dt>Businesses</dt><dd>{{ money(taxes.firms) }}</dd></div>
        <div><dt>Limitation period</dt><dd>{{ durationLabel(schedule.limitationMonths, 'month') }}</dd></div>
      </dl>
      <figure v-if="taxes.byFifth.some(x => x > 0)">
        <figcaption>Share of income tax by income group</figcaption>
        <div v-for="(share, i) of taxes.byFifth" :key="i" class="band">
          <span>{{ percentLabel(i / 5) }} – {{ percentLabel((i + 1) / 5) }}</span>
          <div><i :style="{ width: (100 * share) + '%' }" /></div>
          <span>{{ percentLabel(share) }}</span>
        </div>
        <p>Five equally sized groups, from lowest to highest earnings.</p>
      </figure>
    </template>
  </section>
</template>

<style scoped>
.collection details { margin:10px 0; font-size:13px }
.collection summary { cursor:pointer; padding:6px 0; font-weight:600 }
.collection figure { margin:12px 0; font-size:13px; font-variant-numeric:tabular-nums }
.collection figcaption { margin-bottom:8px; font-weight:600 }
.collection p { margin:6px 0; font-size:12px; color:var(--muted) }
.band { display:grid; grid-template-columns:6.8em 1fr 5.2em; gap:8px; align-items:center; padding:4px 0 }
.band > div { background:var(--raised); height:7px }
.band i { display:block; height:100%; background:var(--mint) }
.band span:last-child { text-align:right }
</style>
