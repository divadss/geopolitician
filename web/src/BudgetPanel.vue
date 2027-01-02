<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { copy } from './folio'
import { computed, ref, watch } from 'vue'
import type { BudgetVote, FiscalPeriod, PublicAccounts } from './api'
import { cashFlow, chapters, fiscalYear, incomeLines, outlayKinds, statement } from './budget'
import { dateFormat, durationLabel, fiscalPercent as percent, numberFormat, periodLabel } from './format'
import { formatMoney, localUnits, shortMoney } from './money'
import { t } from './observer/locale'

const props = defineProps<{
  ledger: PublicAccounts; currency: string; rate: number; full?: boolean; partnerLabel: (id: string) => string
}>()
const count = numberFormat({ maximumFractionDigits: 0 }).format
const shortDate = dateFormat({ month:'short', year:'numeric', timeZone:'UTC' })
const month = (d: string) => shortDate.format(new Date(d.slice(0, 7) + '-01T00:00:00Z'))
const money = (value: number) => props.full ? formatMoney(value, props.currency, props.rate) : shortMoney(value, props.currency)
const dollars = (value: number) => props.full ? formatMoney(value, 'USD', 1) : shortMoney(value, 'USD')
const summary = ['Revenue', 'Spending', 'Balance']
const sections = ['Statement', 'Payments and debt', 'Budget law']
const tab = ref(0)
const choice = ref('current')
const comparison = ref('plan')
const years = computed(() => [...props.ledger.archive].reverse())
const closed = computed(() => years.value.find(y => choice.value === y.law.start))
const monthly = computed(() => props.ledger.months.find(m => choice.value === 'm' + m.first))
const annual = computed(() => !monthly.value && choice.value !== 'trailing')
const law = computed(() => closed.value?.law ?? props.ledger.law)
const result = computed(() => choice.value === 'trailing' ? props.ledger.trailing
  : monthly.value ?? closed.value?.accounts ?? props.ledger.toDate)
const outside = computed(() => {
  const p = result.value
  const health = p?.insuredHealth ?? 0
  const pensions = p?.insuredPensions ?? 0
  const services = p?.localServices ?? 0
  const direct = p?.support?.regional?.services ?? 0
  const investment = p?.localInvestment ?? 0
  const balance = p?.localGrantBalance ?? 0
  return { health, pensions, direct, investment, balance,
    local: Math.max(0, services - health - direct), total: services + pensions + investment }
})
const roll = computed(() => result.value?.pensionRoll)
const fund = computed(() => result.value?.fund)
const support = computed(() => result.value?.support)
const resourceShare = computed(() => {
  const p = result.value
  if (!p || !actual.value) return 0
  const receipts = p.charges.revenue
  const own = actual.value.income - receipts.grants
  return own <= 0 ? 0 : (receipts.extraction + (p.resourceDividends ?? 0)) / own
})
const coverage = (p: FiscalPeriod) => p.months === 1 ? periodLabel(p.first)
  : month(p.first) + ' – ' + month(p.last)
const previous = computed(() => years.value.find(y => y.law.start < law.value.start && y.accounts.months === 12))
const comparable = computed(() => result.value?.months === 12 && previous.value != null)
const basis = computed(() => {
  if (!annual.value) return null
  if (comparison.value === 'last' && comparable.value) return previous.value!.accounts.charges
  if (comparison.value === 'initial') return law.value.original
  return law.value.revised ?? law.value.original
})
const reference = computed(() => basis.value ? statement(basis.value) : null)
const actual = computed(() => result.value ? statement(result.value.charges) : null)
const awards = computed(() => (actual.value?.costs[chapters.indexOf('Pensions')] ?? 0) + outside.value.pensions)
const flow = computed(() => result.value ? cashFlow(result.value) : null)
const referenceLabel = computed(() => {
  if (comparison.value === 'last' && comparable.value) return fiscalYear(previous.value!.law.start)
  if (law.value.provisionalMonths > 0) return 'Carried over'
  if (comparison.value === 'initial') return 'Original plan'
  return law.value.revised ? 'Amended plan' : 'Annual plan'
})
const groups = computed(() => [
  { title: 'Revenue breakdown', key: 'revenue', rows: Object.values(incomeLines) },
  { title: 'Spending by chapter', key: 'costs', rows: chapters },
  { title: 'Spending by purpose', key: 'categories', rows: Object.values(outlayKinds) },
] as const)
const trend = computed(() => {
  const available = props.ledger.months
  if (closed.value?.balances) return closed.value.balances.map(x => ({
    first: x.first, value: x.balance, available: available.some(p => p.first === x.first),
  }))
  const rows = annual.value ? available.filter(p => p.first >= law.value.start && result.value && p.last <= result.value.last) : available
  return rows.map(p => ({ first: p.first, value: statement(p.charges).balance, available: true }))
})
const peak = computed(() => Math.max(1e-10, ...trend.value.map(x => Math.abs(x.value))))
const hover = ref('')
const reading = computed(() => trend.value.find(x => x.first === hover.value || !hover.value && x.first === monthly.value?.first) ?? trend.value.at(-1))
const votes = computed(() => {
  const { vote, supplement, rejections } = law.value
  const list: BudgetVote[] = vote ? [vote] : []
  if (supplement) list.unshift(supplement)
  if (rejections) list.push(...[...rejections].reverse().filter(v => v.date !== vote?.date))
  return list
})
const headline = computed(() => {
  if (law.value.status === 'Opening') return 'Opening budget'
  if (law.value.status === 'Provisional') return 'Provisional budget'
  if (law.value.status === 'Shutdown') return 'Funding interrupted'
  return law.value.revised ? 'Amended budget' : 'Enacted budget'
})
function revealDetails(event: Event) {
  const panel = event.target
  if (panel instanceof HTMLDetailsElement && panel.open)
    panel.scrollIntoView({ block: 'nearest', inline: 'nearest' })
}

watch([choice, annual, closed, () => props.ledger.trailing], () => {
  if ((!annual.value && tab.value === 2) || (!result.value && tab.value === 1)) tab.value = 0
  hover.value = ''
  if (choice.value !== 'current' && !closed.value && !monthly.value && !(choice.value === 'trailing' && props.ledger.trailing))
    choice.value = 'current'
  if (!comparable.value && comparison.value === 'last') comparison.value = 'plan'
})
</script>

<template>
  <section class="treasury" aria-label="Annual budget" @toggle.capture="revealDetails">
    <header>
      <h3>State budget</h3>
      <select v-model="choice" aria-label="Accounting period">
        <option value="current">{{ fiscalYear(ledger.law.start) }} · Current year</option>
        <option v-if="ledger.trailing" value="trailing">Last 12 months</option>
        <option v-for="y in years" :key="y.law.start" :value="y.law.start">
          {{ fiscalYear(y.law.start) }} · {{ y.accounts.months < 12 ? 'Partial year' : 'Final accounts' }}
        </option>
        <option v-for="m in [...ledger.months].reverse()" :key="m.first" :value="'m' + m.first">{{ periodLabel(m.first) }}</option>
      </select>
    </header>
    <div class="scope">
      <span v-if="annual" :class="{ warn: law.provisionalMonths }">{{ headline }} · {{ periodLabel(law.start) }}</span>
      <span v-if="result">{{ coverage(result) }} · {{ durationLabel(result.months, 'month') }}</span>
      <span v-else>No settled month in this fiscal year.</span>
    </div>
    <div v-if="annual && (law.revised || comparable)" class="comparison">
      <label>Compare with
        <select v-model="comparison" aria-label="Budget comparison">
          <option value="plan">{{ law.revised ? 'Amended plan' : law.provisionalMonths ? 'Carried over' : 'Annual plan' }}</option>
          <option v-if="law.revised" value="initial">Original plan</option>
          <option v-if="comparable && previous" value="last">{{ fiscalYear(previous.law.start) }} · Final accounts</option>
        </select>
      </label>
    </div>
    <details v-if="actual || reference" class="spending-graph">
      <summary>{{ copy('Where the money goes','Kam směřují peníze') }} · {{ actual ? copy('Actual','Skutečnost') : referenceLabel }}</summary>
      <template v-for="book in [actual??reference!]" :key="book.income">
        <Signals
          :title="copy('Sources of revenue','Příjmy rozpočtu')" kind="flow" :format="money"
          :rows="book.revenue.map((value,i)=>({name:Object.values(incomeLines)[i]!,value})).filter(r=>r.value!==0)"
        />
        <p style="text-align:center">↓ {{ money(book.income) }} · {{ copy('Balance','Saldo') }} {{ money(book.balance) }} ↓</p>
        <Signals
          :title="copy('Spending by chapter','Výdaje podle kapitol')" kind="ring" :format="money"
          :rows="book.costs.map((value,i)=>({name:chapters[i]!,value})).filter(r=>r.value!==0)"
        />
      </template>
    </details>
    <div class="statement" :class="{ wide: full }">
      <div class="row heading" :class="{ single: !reference }">
        <span>{{ annual ? fiscalYear(law.start) : 'Period' }}</span>
        <span v-if="reference">{{ referenceLabel }}</span>
        <span>{{ result && result.months < 12 && annual ? 'To date' : 'Actual' }}</span>
      </div>
      <div v-for="(label, i) of summary" :key="label" class="row main" :class="{ single: !reference, net: i === 2 }">
        <span>{{ label }}</span>
        <span v-if="reference">{{ money(reference.summary[i]!) }}<i v-if="i<2" class="plan-bar" :style="{width:100*reference.summary[i]!/Math.max(1,...reference.summary.slice(0,2),...actual?.summary.slice(0,2)??[])+'%'}" /></span>
        <strong v-if="actual" :class="{ warn: i === 2 && actual.balance < 0 }">{{ money(actual.summary[i]!) }}<i v-if="i<2" class="plan-bar" :style="{width:100*actual.summary[i]!/Math.max(1,...actual.summary.slice(0,2),...reference?.summary.slice(0,2)??[])+'%'}" /></strong>
        <span v-else>—</span>
      </div>
    </div>
    <div v-if="actual && result" class="ratios">
      <template v-if="reference && comparison !== 'last'">
        <span v-if="reference.income > 0">Collected · {{ percent(actual.income / reference.income) }}</span>
        <span v-if="reference.spending > 0">Spent · {{ percent(actual.spending / reference.spending) }}</span>
      </template>
      <span v-if="result.nominalOutput > 0">Balance / GDP · {{ percent(actual.balance / result.nominalOutput) }}</span>
      <span v-if="resourceShare >= .05">Extraction / own revenue · {{ percent(resourceShare) }}</span>
    </div>
    <details v-if="outside.total > 0 || outside.balance > 0" class="regional">
      <summary>Outside the state budget · {{ money(outside.total) }}</summary>
      <dl>
        <div v-if="outside.local"><dt>Local taxes and fees spent on services</dt><dd>{{ money(outside.local) }}</dd></div>
        <div v-if="outside.direct"><dt>Services funded by direct grants</dt><dd>{{ money(outside.direct) }}</dd></div>
        <div v-if="outside.investment"><dt>Equipment bought by regions</dt><dd>{{ money(outside.investment) }}</dd></div>
        <div v-if="outside.health"><dt>Care paid by health insurance</dt><dd>{{ money(outside.health) }}</dd></div>
        <div v-if="outside.pensions"><dt>Pensions paid by social insurance</dt><dd>{{ money(outside.pensions) }}</dd></div>
      </dl>
      <p v-if="outside.balance">Reserved for outstanding orders · {{ money(outside.balance) }}</p>
      <p v-if="outside.direct || outside.investment || outside.balance">Only completed purchases count toward spending. Direct grants bypass the state treasury.</p>
      <p v-else>Only payments from own revenue are listed here. State transfers are already included above.</p>
    </details>
    <p v-if="flow && flow.overdue > 0" class="alert">Overdue payments · {{ money(flow.overdue) }}
      <template v-if="choice === 'current' && ledger.monthsLate"> · {{ durationLabel(ledger.monthsLate, 'month') }}</template>
    </p>
    <div class="tabs" role="group" aria-label="Budget detail">
      <template v-for="(label, i) in sections" :key="label">
        <button v-if="i !== 2 || annual" :aria-pressed="tab === i" :disabled="i === 1 && !result" @click="tab = i">{{ label }}</button>
      </template>
    </div>
    <div v-if="tab === 0" class="statement" :class="{ wide: full }">
      <dl v-if="result?.fishingFees || result?.resortRent || result?.sharedRoyalties" class="licence-income">
        <div v-if="result?.sharedRoyalties"><dt>Shared oil fields within extraction receipts</dt><dd>{{ money(result.sharedRoyalties) }}</dd></div>
        <div v-if="result?.fishingFees"><dt>Fishing licences within fees</dt><dd>{{ money(result.fishingFees) }}</dd></div>
        <div v-if="result?.resortRent"><dt>Resort leases within fees</dt><dd>{{ money(result.resortRent) }}</dd></div>
      </dl>
      <details v-if="support" class="budget-support">
        <summary>Budget support agreements<template v-if="support.donor"> · {{ partnerLabel(support.donor) }}</template></summary>
        <dl>
          <div v-if="support.operating"><dt>Compact operating grants</dt><dd>{{ money(support.operating) }}</dd></div>
          <div v-if="support.projects"><dt>Reimbursed investment</dt><dd>{{ money(support.projects) }}</dd></div>
          <div v-if="support.materials"><dt>Materials paid for by the donor</dt><dd>{{ money(support.materials) }}</dd></div>
          <div v-if="support.regional?.services"><dt>Paid to regions for services</dt><dd>{{ money(support.regional.services) }}</dd></div>
          <div v-if="support.regional?.capital"><dt>Paid to regions for investment</dt><dd>{{ money(support.regional.capital) }}</dd></div>
          <div v-if="support.contributions"><dt>Compact contributions</dt><dd>{{ money(support.contributions) }}</dd></div>
          <div v-if="support.bridgeMonths"><dt>Interim extension</dt><dd>{{ durationLabel(support.bridgeMonths, 'month') }}</dd></div>
          <div v-if="support.suspendedMonths" class="warn"><dt>Disbursements suspended</dt><dd>{{ durationLabel(support.suspendedMonths, 'month') }}</dd></div>
        </dl>
        <p v-if="support.donor">Operating and project grants are included in revenue. Deliveries in kind stay outside cash receipts.</p>
      </details>
      <details v-if="roll" class="beneficiaries">
        <summary>Pension payments · {{ money(roll.paid) }}</summary>
        <dl>
          <div><dt>Recipients at period end</dt><dd>{{ count(roll.recipients) }}</dd></div>
          <div v-if="roll.recipientMonths > 0"><dt>Average monthly pension</dt><dd>{{ localUnits(awards * 1_000_000 / roll.recipientMonths, currency) }}</dd></div>
          <div><dt>Due from the state</dt><dd>{{ money(awards - outside.pensions) }}</dd></div>
          <div v-if="outside.pensions"><dt>Paid directly by social insurance</dt><dd>{{ money(outside.pensions) }}</dd></div>
          <div v-if="Math.abs(awards - roll.paid) > 1e-8">
            <dt>{{ awards > roll.paid ? 'Increase in unpaid pensions' : 'Pension arrears repaid' }}</dt>
            <dd :class="{ warn: awards > roll.paid }">{{ money(Math.abs(awards - roll.paid)) }}</dd>
          </div>
        </dl>
      </details>
      <details v-for="g in groups" :key="g.key">
        <summary>{{ g.title }}</summary>
        <div class="row heading" :class="{single: !reference}">
          <span>{{ g.key === 'revenue' ? 'Revenue' : 'Spending' }}</span>
          <span v-if="reference">{{ referenceLabel }}</span>
          <span>Actual</span>
        </div>
        <template v-for="(name, i) in g.rows" :key="name">
          <div v-if="reference?.[g.key][i] || actual?.[g.key][i]" class="row" :class="{single: !reference}">
            <span>{{ name }}</span>
            <span v-if="reference">{{ money(reference[g.key][i] ?? 0) }}</span>
            <span>{{ actual ? money(actual[g.key][i] ?? 0) : '—' }}</span>
          </div>
        </template>
      </details>
    </div>
    <div v-else-if="tab === 1 && result && flow" class="funding">
      <dl>
        <div><dt>Cash at start</dt><dd>{{ money(result.openingCash) }}</dd></div>
        <div><dt>Payments made</dt><dd>{{ money(flow.paid) }}</dd></div>
        <div v-if="result.bilateralInterest"><dt>Of which interest on bilateral loans</dt><dd>{{ money(result.bilateralInterest) }}</dd></div>
        <div><dt>Change in overdue bills</dt><dd>{{ money(flow.unpaid) }}</dd></div>
        <div><dt>Cash balance before financing</dt><dd>{{ money(flow.cashBalance) }}</dd></div>
        <div><dt>New borrowing</dt><dd>{{ money(result.borrowing) }}</dd></div>
        <div><dt>Principal repaid</dt><dd>{{ money(result.redemption) }}</dd></div>
        <div v-if="result.assetPurchases"><dt>Net financial asset purchases</dt><dd>{{ money(result.assetPurchases) }}</dd></div>
        <div v-if="result.cashTransferred"><dt v-if="result.cashTransferred < 0">Cash inherited</dt><dt v-else>Cash transferred out</dt><dd>{{ money(Math.abs(result.cashTransferred)) }}</dd></div>
        <div><dt>Cash at close</dt><dd>{{ money(result.cash) }}</dd></div>
        <div v-if="result.claimsTransferred"><dt v-if="result.claimsTransferred < 0">Tax claims inherited</dt><dt v-else>Tax claims transferred out</dt><dd>{{ money(Math.abs(result.claimsTransferred)) }}</dd></div>
        <div><dt>Debt at start</dt><dd>{{ money(result.openingDebt) }}</dd></div>
        <div v-if="result.relief"><dt>Debt relief</dt><dd>{{ money(result.relief) }}</dd></div>
        <div v-if="result.officialRelief"><dt>Of which negotiated with official creditors</dt><dd>{{ money(result.officialRelief) }}</dd></div>
        <div v-if="result.revaluation"><dt>Debt revaluation</dt><dd>{{ money(result.revaluation) }}</dd></div>
        <div v-if="result.debtTransferred"><dt v-if="result.debtTransferred < 0">Debt inherited</dt><dt v-else>Debt transferred out</dt><dd>{{ money(Math.abs(result.debtTransferred)) }}</dd></div>
        <div><dt>Debt at close</dt><dd>{{ money(result.debt) }}</dd></div>
      </dl>
      <details v-if="fund" class="reserves">
        <summary>Sovereign reserves</summary>
        <dl>
          <div v-if="fund.openingCash || fund.cash">
            <dt>Within treasury cash</dt><dd>{{ money(fund.openingCash) }} → {{ money(fund.cash) }}</dd>
          </div>
          <div v-if="fund.cashTransferred"><dt v-if="fund.cashTransferred < 0">Restricted cash inherited</dt><dt v-else>Restricted cash transferred</dt><dd>{{ money(Math.abs(fund.cashTransferred)) }}</dd></div>
          <template v-if="fund.openingUsd || fund.closingUsd || fund.sales">
            <div><dt>Portfolio at start</dt><dd>{{ dollars(fund.openingUsd) }}</dd></div>
            <div v-if="fund.purchases"><dt>Invested abroad</dt><dd>{{ shortMoney(fund.purchases, currency) }}</dd></div>
            <div v-if="fund.sales"><dt>Sold to fund spending</dt><dd>{{ shortMoney(fund.sales, currency) }}</dd></div>
            <div v-if="fund.investmentUsd"><dt>Net investment at transaction rates</dt><dd>{{ dollars(fund.investmentUsd) }}</dd></div>
            <div><dt>Reinvested return</dt><dd :class="{warn: fund.returnUsd < 0}">{{ dollars(fund.returnUsd) }}</dd></div>
            <div v-if="fund.transferredUsd"><dt v-if="fund.transferredUsd < 0">Assets inherited</dt><dt v-else>Assets transferred out</dt><dd>{{ dollars(Math.abs(fund.transferredUsd)) }}</dd></div>
            <div><dt>Portfolio at close</dt><dd>{{ dollars(fund.closingUsd) }}</dd></div>
          </template>
        </dl>
        <p>Sales finance payments without increasing tax receipts.</p>
      </details>
      <details v-if="flow.overdue || result.openingOverdue || result.arrearsTransferred">
        <summary>Overdue by chapter</summary>
        <dl>
          <div v-if="result.arrearsTransferred"><dt v-if="result.arrearsTransferred < 0">Arrears inherited</dt><dt v-else>Arrears transferred out</dt><dd>{{ money(Math.abs(result.arrearsTransferred)) }}</dd></div>
          <template v-for="(name, i) in chapters" :key="name">
            <div v-if="result.openingOverdue?.[i] || result.overdue?.[i]">
              <dt>{{ name }}</dt><dd>{{ money(result.openingOverdue?.[i] ?? 0) }} → {{ money(result.overdue?.[i] ?? 0) }}</dd>
            </div>
          </template>
        </dl>
      </details>
    </div>
    <div v-else-if="tab === 2" class="law">
      <dl>
        <div><dt>Budget in force since</dt><dd>{{ law.decided }}</dd></div>
        <div><dt>Priority</dt><dd>{{ law.priority }}</dd></div>
        <div v-if="law.reason"><dt>Budget amendment</dt><dd>{{ law.reason }} · {{ law.revisedOn }}</dd></div>
        <div v-if="law.deficitLimit != null"><dt>Deficit limit / GDP</dt><dd>{{ percent(law.deficitLimit) }} · {{ law.suspended ? 'Suspended' : 'In force' }}</dd></div>
        <div v-if="law.debtLimit != null"><dt>Borrowing ceiling</dt><dd>{{ money(law.debtLimit) }}</dd></div>
        <div><dt>Inflation weight in pension indexation</dt><dd>{{ percent(law.taxes.pensionIndex) }}</dd></div>
        <div><dt>Pension adjustment since opening</dt><dd>{{ percent(law.pensionFactor - 1) }}</dd></div>
        <div v-if="law.insurance?.premium"><dt>Separate pension premium on wages</dt><dd>{{ percent(law.insurance.premium) }}</dd></div>
        <div v-if="law.retirement?.lastReform">
          <dt>Last pension age reform · {{ month(law.retirement.lastReform) }}</dt>
          <dd>+{{ durationLabel(law.retirement.phasedMonths, 'month') }}</dd>
        </div>
        <template v-if="law.needs && law.status === 'Enacted'">
          <div><dt>Schools · shift for pupil needs</dt><dd>{{ money(law.needs.schoolChange) }}</dd></div>
          <div><dt>Healthcare · shift for age structure</dt><dd>{{ money(law.needs.careChange) }}</dd></div>
        </template>
        <div v-if="closed?.promiseGap"><dt>Unfulfilled commitments</dt><dd>{{ percent(closed.promiseGap) }}</dd></div>
      </dl>
      <details v-if="law.reserve" class="saving-rule">
        <summary>Stabilization fund · {{ law.reserve.established }}</summary>
        <dl>
          <div><dt>New deposits</dt><dd>{{ law.reserve.paused || law.provisionalMonths || law.emergencyUntil
            ? 'Suspended' : 'In force' }}</dd></div>
          <div><dt>Share of eligible receipts</dt><dd>{{ percent(law.reserve.share) }}</dd></div>
          <div><dt>Share invested abroad</dt><dd>{{ percent(law.reserve.abroad) }}</dd></div>
          <div v-if="law.reserve.abroad"><dt>Monthly withdrawal ceiling</dt><dd>{{ percent(law.reserve.monthlyDraw) }}</dd></div>
          <div v-if="!closed && ledger.openingPortfolioUsd"><dt>Portfolio at start</dt><dd>{{ dollars(ledger.openingPortfolioUsd) }}</dd></div>
        </dl>
        <p>Only extraction receipts above 2% of own revenue qualify. Deposits require a surplus after overdue bills.</p>
      </details>
      <div v-if="ledger.talks && !closed" class="talks">
        <h4>Budget negotiations · {{ ledger.talks.phase === 'Consultation' ? 'Budget consultation' : ledger.talks.phase }}</h4>
        <p>{{ ledger.talks.lead }}<template v-if="ledger.talks.partners.length"> · {{ ledger.talks.partners.map(t).join(', ') }}</template></p>
        <p>{{ ledger.talks.dispute }} · Round {{ ledger.talks.rounds }}</p>
      </div>
      <article v-for="(vote, i) in votes" :key="i">
        <h4>{{ vote === law.supplement ? 'Supplementary budget' : 'Budget decision' }} · {{ vote.date }}</h4>
        <p :class="{ warn: !vote.passed }">{{ vote.procedure === 'Supply' ? 'Supply vote' : vote.procedure }} · {{ vote.passed ? 'Approved' : 'Rejected' }}
          <template v-if="vote.assent"> · {{ vote.assent }}</template>
        </p>
        <p v-if="vote.seats > 0">In favour · {{ vote.inFavor }} / {{ vote.seats }} · Required {{ vote.required }}</p>
        <p v-if="vote.upperVotes != null">Upper chamber · {{ vote.upperVotes }} / {{ vote.upperSeats }}</p>
        <p v-for="a in vote.amendments" :key="a.sponsor">
          {{ a.sponsor }} · {{ chapters[a.from] }} → {{ chapters[a.to] }} · {{ money(a.amount) }} · {{ a.adopted ? 'Included in bill' : 'Rejected' }}
        </p>
      </article>
    </div>
    <div v-if="trend.length > 1 && reading" class="chart">
      <div>Monthly balance · {{ month(reading.first) }} <strong :class="{warn: reading.value < 0}">{{ money(reading.value) }}</strong></div>
      <div class="bars" role="group" aria-label="Monthly budget balances" @mouseleave="hover = ''" @focusout="hover = ''">
        <button
          v-for="x in trend" :key="x.first" :aria-pressed="monthly?.first === x.first"
          :aria-label="periodLabel(x.first) + ' · ' + money(x.value)"
          @mouseenter="hover = x.first" @focus="hover = x.first" @click="x.available ? choice = 'm' + x.first : hover = x.first"
        >
          <span :class="{ loss: x.value < 0 }" :style="{ height: (47 * Math.abs(x.value) / peak) + '%' }" />
        </button>
      </div>
      <div class="ends"><span>{{ month(trend[0]!.first) }}</span><span>{{ month(trend.at(-1)!.first) }}</span></div>
    </div>
  </section>
</template>

<style scoped>
.plan-bar{display:block;height:4px;margin:4px 0 0 auto;background:var(--muted)}
strong .plan-bar{background:var(--mint)}
.treasury { container-type:inline-size; font-size:13px; margin-block:12px 18px; font-variant-numeric:tabular-nums }
.treasury header,.scope,.ratios,.ends { display:flex; flex-wrap:wrap; align-items:center; justify-content:space-between; gap:4px 10px }
.treasury header h3 { margin:0; font: bold 20px/1.2 var(--serif); color:var(--text); text-transform:none; letter-spacing:-.02em }
.treasury select { max-width:100%; min-width:0; font-size:13px; min-height:32px; padding:4px 6px }
.scope,.ratios,.ends,.heading,.chart { font-size:12px; color:var(--muted) }
.scope { margin:7px 0 12px }
.scope span:first-child { color:var(--text) }
.treasury .warn,.scope .warn:first-child,.treasury .alert { color:var(--bad) }
.comparison { text-align:right; margin-bottom:6px }
.comparison select { margin-left:6px }
.statement .row { display:grid; grid-template-columns: minmax(0,1.15fr) repeat(2,minmax(0,1fr)); gap:4px 10px; align-items:baseline; padding:6px 0; border-bottom:1px solid var(--line); line-height:1.28; overflow-wrap:anywhere }
.statement .row.single { grid-template-columns:1fr 1fr }
.statement .row:not(.heading) > :nth-child(2):not(:last-child) { color:var(--muted) }
.statement .row > :not(:first-child) { text-align:right }
.statement .main { font-size:clamp(13px,3cqi,16px) }
.statement .net { border-bottom-color:var(--muted); font-weight:600 }
.ratios { margin:6px 0 }
.treasury .tabs { display:flex; margin-top:12px; border-bottom:1px solid var(--line) }
.tabs button { flex:1 1 auto; background:none; border:none; padding:6px; border-radius:0; color:var(--muted); font-size:13px; line-height:1.25 }
.tabs button[aria-pressed=true] { box-shadow:inset 0 -2px var(--mint); color:var(--text); font-weight:600 }
.treasury details.regional { color:var(--muted); font-size:12px }
.treasury details.regional summary { font-weight:normal }
.treasury :is(.regional,.beneficiaries,.budget-support) dl { font-size:13px; margin:0 0 6px; color:var(--text); font-variant-numeric:tabular-nums }
.treasury :is(.regional,.beneficiaries,.budget-support) dl div { display:flex; flex-wrap:wrap; gap:2px 8px; padding:3px 0 }
.treasury :is(.regional,.beneficiaries,.budget-support) dd { margin-inline-start:auto; text-align:right }
.treasury details { padding:0; margin:0; border:none; border-bottom:1px solid var(--line); background:none; border-radius:0 }
.treasury summary { padding:9px 0; cursor:pointer; font-weight:600; color:var(--text) }
.treasury summary::marker { color:var(--muted) }
.treasury p { margin:5px 0; line-height:1.4; font-size:13px }
.law h4 { margin:10px 0 4px; font-size:14px }
.law article,.talks { border-top:1px solid var(--line); padding-bottom:6px }
.chart { margin-top:12px }
.chart strong { float:right; color:var(--ok) }
.bars { clear:both; display:flex; height:56px; gap:3px; margin-top:3px; background:linear-gradient(to bottom,transparent 50%,var(--muted) 50% calc(50% + 1px),transparent calc(50% + 1px)) }
.bars button { position:relative; flex:1; border:none; min-width:0; background:none; border-radius:0; padding:0 }
.bars button:hover,.bars button[aria-pressed=true] { background:var(--hover) }
.bars button span { position:absolute; inset:auto 12% 50%; min-height:1px; background:var(--ok) }
.bars button .loss { top:calc(50% + 1px); bottom:auto; background:var(--bad) }
.statement.wide .row:not(.heading) { grid-template-columns:1fr 1fr }
.statement.wide .row:not(.heading)>:first-child { grid-column:1/-1; font-weight:600 }
.statement.wide .row:not(.heading)>:last-child { grid-column:2 }
.statement.wide .heading { grid-template-columns:1fr 1fr }
.statement.wide .heading>:first-child { display:none }
.statement.wide .heading.single>:last-child { grid-column:2 }
@container (max-width:380px) {
  .scope { gap:3px }
  .statement .row:not(.single) { grid-template-columns:minmax(0,.84fr) repeat(2,minmax(0,1fr)); column-gap:5px; font-size:12px }
  .statement.wide .row:not(.single) { grid-template-columns:1fr 1fr }
  .tabs button { font-size:12px; padding:5px }
}
</style>
