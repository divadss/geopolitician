<script setup lang="ts">
import { pressureLabel } from './observer/pressure'
import { computed } from 'vue'
import type { Country, CountryProgress, NationalReview } from './api'
import { formatMoney } from './money'
import { t } from './observer/locale'
import { dateFormat, numberFormat, percentLabel as pct } from './format'

const props = defineProps<{ review: NationalReview; country: Country; names: Map<string,string>; mobility?: CountryProgress['mobility'] }>()
const affairs = computed(() => props.review.affairs)
const reports = computed(() => [...affairs.value?.history ?? []].reverse())
const year = computed(() => props.review.annual)
const plan = computed(() => props.review.strategy)
const economy = computed(() => props.country.economyReport)
const money = (x: number) => formatMoney(x, 'USD', 1)
const local = (x: number) => formatMoney(x, props.country.currency, props.country.unitsPerDollar)
const num = numberFormat({ maximumFractionDigits: 2 }).format
const day = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const signed = numberFormat({ maximumFractionDigits: 3, signDisplay: 'exceptZero' }).format
const measure: Record<string,string> = {
  Industry: 'Real GDP per person · month', Households: 'Employment', Recovery: 'Damage',
  Security: 'Input coverage', Resilience: 'Import cover in months', Solvency: 'Debt to GDP'
}
const level = (n: number) => plan.value.goal === 'Industry' ? formatMoney(n,'USD',1,'units')
  : plan.value.goal === 'Resilience' ? num(n) : pct(n)
const flows = [
  ['children','Children'], ['working','Working age'], ['seniors','Seniors'],
  ['educated','Educated migrants'], ['skilled','Skilled workers']
] as const
const sectors = computed(() => [...props.review.industries].sort((a,b) => b.inflow - a.inflow))
</script>

<template>
  <div class="review">
    <details v-if="affairs && reports.length" class="pressures">
      <summary>{{ t('Crisis pressure') }} · {{ t(pressureLabel(reports[0]!.kind)) }} · {{ num(reports[0]!.score) }}</summary>
      <small>{{ t('The highest pressure is shown at each review. Contributions add up to its score out of 100.') }}</small>
      <details v-for="(row, i) in reports" :key="row.on" :open="i === 0">
        <summary>{{ day(new Date(row.on)) }} · {{ t(pressureLabel(row.kind)) }} · {{ num(row.score) }}</summary>
        <p v-for="factor in row.factors" :key="factor.name">
          <span>{{ t(pressureLabel(factor.name)) }}<template v-if="factor.partner"> · {{ names.get(factor.partner) ?? factor.partner }}</template></span>
          <b>{{ num(factor.points) }}</b>
          <meter min="0" max="100" :value="factor.points" :aria-label="t(pressureLabel(factor.name))" />
        </p>
      </details>
    </details>
    <details v-if="affairs">
      <summary>{{ t('National priorities') }} · {{ t(affairs.doctrine) }}</summary>
      <p>{{ day(new Date(affairs.adopted)) }} <b>{{ t(affairs.goal) }} · {{ t(affairs.complement) }}</b></p>
      <p>{{ t('Diplomatic credibility') }} <b>{{ pct(affairs.credibility) }}</b></p>
      <p v-if="affairs.patron">{{ t('Main foreign partner') }} <b>{{ names.get(affairs.patron) ?? affairs.patron }}</b></p>
      <p v-if="affairs.rival">{{ t('Second foreign partner') }} <b>{{ names.get(affairs.rival) ?? affairs.rival }}</b></p>
      <p>{{ t('Foreign ownership') }} <b>{{ pct(affairs.production.ownership) }}</b></p>
      <p>{{ t('Technology dependence') }} <b>{{ pct(affairs.production.reliance) }}</b></p>
      <p>{{ t('Supply disruption') }} <b>{{ pct(affairs.production.disruption) }}</b></p>
      <h4 v-if="affairs.claims.length">{{ t('Development loans outstanding') }}</h4>
      <p v-for="(loan, i) in affairs.claims" :key="i">
        {{ names.get(loan.creditor) ?? loan.creditor }} <b>{{ money(loan.outstanding) }} · {{ loan.remainingMonths }} {{ t('months') }}</b>
      </p>
    </details>
    <details v-if="year">
      <summary>{{ t('Annual report') }} · {{ year.year }}</summary>
      <p>{{ t('Real GDP') }} <b>{{ money(year.output) }}</b></p>
      <p v-if="year.growth != null">{{ t('Annual growth') }} <b>{{ pct(year.growth) }}</b></p>
      <p>{{ t('Average employment') }} <b>{{ pct(year.employment) }}</b></p>
      <p>{{ t('Average food shortfall') }} <b>{{ pct(year.shortfall) }}</b></p>
      <p>{{ t('Debt to GDP') }} <b>{{ pct(year.debtRatio) }}</b></p>
      <p>{{ t('Exports') }} <b>{{ money(year.exports) }}</b></p>
      <p>{{ t('Imports') }} <b>{{ money(year.imports) }}</b></p>
      <p>{{ t('Incoming investment') }} <b>{{ money(year.investment) }}</b></p>
      <p>{{ t('Foreign reserves') }} <b>{{ money(year.reserves) }}</b></p>
      <p>{{ t('Population') }} <b>{{ num(year.population) }}</b></p>
      <p>{{ t('Births') }} · {{ t('Deaths') }} <b>{{ num(year.births) }} · {{ num(year.deaths) }}</b></p>
      <p>{{ t('Net migration') }} <b>{{ signed(year.migration) }}</b></p>
      <p>{{ t('Net skilled migration') }} <b>{{ signed(year.skilledBalance) }}</b></p>
      <p>{{ t('Life expectancy (years)') }} <b>{{ num(year.life) }}</b></p>
      <p>{{ t('Government support') }} <b>{{ num(year.support) }} %</b></p>
      <p>{{ t('Months in financial distress') }} <b>{{ year.crisisMonths }}</b></p>
      <p>{{ t('Months at war') }} <b>{{ year.warMonths }}</b></p>
    </details>
    <details v-if="economy">
      <summary>{{ t('What drove output, debt and reserves?') }}</summary>
      <template v-if="economy.contributions.length">
        <h4>{{ t('Monthly real GDP change in percentage points') }}</h4>
        <p v-for="c in economy.contributions" :key="c.name">{{ t(c.name) }} <b>{{ signed(c.points) }}</b></p>
      </template>
      <h4>{{ t('Debt movements') }}</h4>
      <p>{{ t('New borrowing') }} <b>{{ local(review.borrowing) }}</b></p>
      <p>{{ t('Principal repaid') }} <b>{{ local(-review.redemption) }}</b></p>
      <p>{{ t('Currency revaluation') }} <b>{{ local(review.revaluation) }}</b></p>
      <p>{{ t('Debt relief') }} <b>{{ local(-review.relief) }}</b></p>
      <h4>{{ t('Foreign exchange flows') }}</h4>
      <p>{{ t('Current account') }} <b>{{ money(economy.external.currentUsd) }}</b></p>
      <p>{{ t('Net investment') }} <b>{{ money(economy.external.investmentInUsd - economy.external.investmentOutUsd) }}</b></p>
      <p v-if="country.progress">{{ t('Net foreign borrowing') }} <b>{{ money(country.progress.finance.netBorrowingUsd) }}</b></p>
      <p>{{ t('Portfolio flows') }} <b>{{ money(economy.external.portfolioUsd) }}</b></p>
      <p>{{ t('Net reserve purchases') }} <b>{{ money(-economy.external.interventionUsd) }}</b></p>
      <p v-if="economy.external.importsUsd > 0">{{ t('Import cover in months') }} <b>{{ num(review.reserveCover) }}</b></p>
    </details>
    <details>
      <summary>{{ t('Ten-year goal and reform progress') }}</summary>
      <p>{{ t(plan.goal) }} <b>{{ day(new Date(plan.adopted)) }}</b></p>
      <h4>{{ t(measure[plan.goal] ?? plan.goal) }}</h4>
      <p>{{ t('At adoption → now') }} <b>{{ level(plan.baseline) }} → {{ level(plan.current) }}</b></p>
      <p>{{ t('Policy target') }} <b>{{ level(plan.target) }}</b></p>
      <p>{{ t('Active reform') }} <b>{{ t(plan.reform) }} · {{ day(new Date(plan.enacted)) }}</b></p>
      <p>{{ t('Implementation') }} <b>{{ pct(plan.implementation) }}</b></p>
      <progress :value="plan.implementation" max="1" :aria-label="t('Implementation')" />
      <h4 v-if="review.partners.length">{{ t('Most influential partners') }}</h4>
      <details v-for="p in review.partners" :key="p.country">
        <summary>{{ names.get(p.country) ?? p.country }} · {{ pct(p.weight) }}</summary>
        <p>{{ t('Economic ties') }} <b>{{ pct(p.economic) }}</b></p>
        <p>{{ t('Security ties') }} <b>{{ pct(p.security) }}</b></p>
      </details>
    </details>
    <details v-if="mobility">
      <summary>{{ t('Migration by age and skills') }}</summary>
      <small>{{ t('Education and skills overlap with age groups.') }}</small>
      <div class="flow"><span /><b>{{ t('Arrivals') }}</b><b>{{ t('Departures') }}</b></div>
      <div v-for="[key,label] in flows" :key="key" class="flow">
        <span>{{ t(label) }}</span><b>{{ num(mobility.arrivals[key]) }}</b><b>{{ num(mobility.departures[key]) }}</b>
      </div>
    </details>
    <details v-if="sectors.length">
      <summary>{{ t('Foreign investment by industry') }}</summary>
      <p>{{ t('Productivity effect') }} <b>{{ pct(review.productivity) }}</b></p>
      <details v-for="i in sectors" :key="i.sector">
        <summary>{{ t(i.sector) }} · {{ money(i.inflow) }}</summary>
        <p>{{ t('Accumulated investment') }} <b>{{ money(i.capital) }}</b></p>
        <p>{{ t('Capacity moved in') }} <b>{{ money(i.relocatedIn) }}</b></p>
        <p>{{ t('Capacity moved out') }} <b>{{ money(i.relocatedOut) }}</b></p>
        <p>{{ t('Technology transfer') }} <b>{{ pct(i.transfer) }}</b></p>
        <p>{{ t('Productivity effect') }} <b>{{ pct(i.efficiency) }}</b></p>
      </details>
    </details>
  </div>
</template>

<style scoped>
.pressures p { display:grid; grid-template-columns:1fr auto; align-items:center }
.pressures meter { grid-column:1/-1; width:100%; height:.6rem }
.pressures b { font-variant-numeric:tabular-nums }
details {border-top:1px solid var(--line);padding:10px 0}
summary {cursor:pointer;font-weight:600;line-height:1.5}
details details summary {color:var(--mint)}
p,.flow {display:flex;flex-wrap:wrap;justify-content:space-between;gap:6px;margin:8px 0}
.flow {display:grid;grid-template-columns:1.5fr 1fr 1fr;overflow-wrap:anywhere;font-size:.92em}
.flow b {text-align:right}
small {color:var(--muted)}
progress {width:100%;height:8px;accent-color:var(--mint)}
</style>
