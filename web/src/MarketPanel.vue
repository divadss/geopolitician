<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { copy } from './folio'
import { displayCountry } from './observer/preferences'
import CommercePanel from './CommercePanel.vue'
import EconomicHistory from './EconomicHistory.vue'
import CreditButton from './CreditButton.vue'
import { numberFormat } from './format'
import { computed, ref } from 'vue'
import { formatMoney, currencyUnits } from './money'
import type { CommodityExchange, Country, EconomicReport, HousingMarket } from './api'

const props = defineProps<{
  worldId?: string
  country: string
  archive: string
  report: EconomicReport
  regional: boolean
  housing?: HousingMarket
  exchange?: CommodityExchange
  currency: string
  unitsPerDollar: number
  referenceUnitsPerDollar: number
  isState: boolean
  countries: Country[]
}>()
const compact = numberFormat({ maximumFractionDigits: 2 })
const whole = numberFormat({ maximumFractionDigits: 0 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const delta = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 2 })
const fmt = (v: number) => compact.format(v)
const pct = (v: number | null) => v == null ? '—' : percent.format(v)
const count = (v: number) => whole.format(v)
const usd = (v: number) => formatMoney(v, 'USD', 1)
const oil = computed(() => props.report.petroleum)
const unit = computed(() => currencyUnits.value[props.currency] ?? props.report.displayUnit)
const displayCurrency = computed(() => unit.value?.code ?? props.currency)
const divisor = computed(() => unit.value?.divisor ?? 10 ** (oil.value?.removedZeros ?? 0))
const money = (v: number, rate = props.unitsPerDollar) => formatMoney(v / divisor.value, displayCurrency.value, rate / divisor.value)
const month = (v: string) => v.slice(0, 7)
const home = computed(() => props.regional ? props.housing : props.report.housing)
const holders = computed(() => props.report.balanceSheet)
const tax = computed(() => props.report.treasury)
const finance = computed(() => props.report.finance)
const foreign = computed(() => props.report.external)
const work = computed(() => props.report.labour)
const residents = computed(() => work.value.residents)
const mobility = computed(() => work.value.mobility)
const income = computed(() => props.report.livelihoods)
const crisis = computed(() => props.report.crisis)
const living = computed(() => props.report.households)
const selected = ref(0)
const branch = computed(() => props.report.industries[selected.value])
const fifth = ref(2)
const group = computed(() => living.value.groups[fifth.value])
const deliveries = computed(() => props.report.suppliers.reduce((sum, item) => sum + item.deliveredUsd, 0))
const customs = computed(() => props.report.customs)
const rate = numberFormat({ style: 'percent', maximumFractionDigits: 2 }).format
const partner = (id: string) => displayCountry({ id, name: props.countries.find(country => country.id === id)?.name ?? id })
const series = computed(() => props.report.history)
const maximum = computed(() => Math.max(.001, ...series.value.map(p => p.real)))
const focus = ref<number | null>(null)
const point = computed(() => series.value[focus.value ?? -1] ?? series.value.at(-1)!)
const contributions = computed(() => [...props.report.contributions].sort((a, b) => Math.abs(b.points) - Math.abs(a.points)))
const change = computed(() => contributions.value.reduce((sum, row) => sum + row.points, 0))
const scale = computed(() => Math.max(.001, ...contributions.value.map(row => Math.abs(row.points))))
const debtStock=computed(()=>tax.value.shortBonds+tax.value.mediumBonds+tax.value.longBonds)
const quintiles=computed(()=>living.value.groups.map((g,i)=>({
 name:(20*i)+'–'+(20*i+20)+' %',value:g.income,detail:copy('Essential expenses','Nezbytné výdaje')+' '+pct(g.essentialShare)
})))
const wages=computed(()=>series.value.filter(s=>s.realWage>0))
const supplierRows=computed(()=>props.report.suppliers.filter(r=>r.deliveredUsd>0).sort((a,b)=>b.deliveredUsd-a.deliveredUsd).map(r=>({
 name:partner(r.supplier),value:r.deliveredUsd,detail:pct(r.deliveredUsd/deliveries.value)
})))
</script>

<template>
  <section v-if="!regional" class="markets" aria-label="Economic dashboard">
    <header><span>{{ month(report.month) }} · Settled</span><strong>{{ report.cycle }}</strong></header>
    <p v-if="divisor > 1"><span>Currency conversion in this report</span> · 1 {{ displayCurrency }} = {{ count(divisor) }} <span>original units</span></p>
    <div class="readings">
      <div>Real GDP · year<strong>{{ pct(report.annualGrowth) }}</strong></div>
      <div>GDP · 3 months<strong>{{ pct(report.quarterGrowth) }}</strong></div>
      <div>Inflation · year<strong>{{ pct(report.inflation) }}</strong></div>
      <div>Unemployment<strong>{{ pct(work.workforce > 0 ? work.unemployed / work.workforce : null) }}<CreditButton metric="unemployment" /></strong></div>
      <div v-if="isState">Debt / output<strong>{{ pct(tax.debtRatio) }}<CreditButton metric="debt" /></strong></div>
      <div v-if="isState">Credit rating<strong>{{ tax.rating }}</strong></div>
    </div>
    <p v-if="report.annualGrowth == null">Annual comparisons appear after 13 monthly reports.</p>
    <EconomicHistory
      v-if="report.links" :links="report.links" :money="money" :usd="usd" :partner="partner"
      :intervention="foreign.interventionUsd"
    />
    <div v-else class="chart">
      <header><span>Real GDP · {{ month(point.month) }}</span><b>{{ usd(point.real) }}</b></header>
      <div v-if="series.length > 1" class="bars" role="group" aria-label="Monthly real GDP at opening exchange rates" @mouseleave="focus = null" @focusout="focus = null">
        <button
          v-for="(sample, i) in series" :key="sample.month" type="button"
          :aria-label="month(sample.month) + ' · ' + usd(sample.real)" :class="{ active: sample === point }"
          @focus="focus = i" @mouseenter="focus = i" @click="focus = i"
        >
          <span :style="{ height: (100 * sample.real / maximum) + '%' }" />
        </button>
      </div>
      <small v-if="series.length < 2">Opening USD</small>
      <header v-else><span>{{ month(series[0]?.month ?? report.month) }}</span><span>Opening USD</span><span>{{ month(report.month) }}</span></header>
    </div>
    <p>Changes are measured over settled months.</p>
    <details v-if="contributions.length" open>
      <summary>Monthly real GDP change · {{ delta.format(change) }}%</summary>
      <div v-for="row in contributions" :key="row.name" class="bridge">
        <span>{{ row.name }}</span>
        <span class="track"><i :class="{ negative: row.points < 0 }" :style="{ width: (50 * Math.abs(row.points) / scale) + '%' }" /></span>
        <b>{{ delta.format(row.points) }} pp</b>
      </div>
      <p>Contributions in percentage points.</p>
    </details>
    <details>
      <summary>Households and living standards</summary>
      <Signals
        v-if="wages.length>1" kind="line" :title="copy('Wage purchasing power · first month = 100','Kupní síla mzdy · první měsíc = 100')"
        :rows="wages.map(x=>({name:month(x.month),value:x.realWage/wages[0]!.realWage*100}))"
      />
      <Signals :title="copy('Income by population fifth','Příjmy podle pětin obyvatelstva')" :rows="quintiles" :format="money" @pick="fifth=$event" />
      <Signals
        :title="copy('Net financial position by fifth','Čisté finanční jmění podle pětin')" :note="copy('Savings less debt, excluding property','Úspory po odečtení dluhů, bez nemovitostí')"
        :rows="living.groups.map((g,i)=>({name:quintiles[i]!.name,value:g.savings-g.debt,detail:copy('Reserves in months','Rezervy v měsících')+' '+fmt(g.reserveMonths)}))" :format="money" @pick="fifth=$event"
      />
      <dl>
        <div><dt>Real GDP per person · month</dt><dd>{{ fmt(report.realPerCapita) }} USD</dd></div>
        <div><dt>Purchasing power</dt><dd>{{ fmt(report.purchasingPowerPerCapita) }} int. dollars</dd></div>
        <div><dt>Median monthly pay</dt><dd>{{ fmt(living.medianWage / divisor) }} {{ displayCurrency }}</dd></div>
        <div><dt>Real pay · annual change</dt><dd>{{ pct(report.annualWageGrowth) }}</dd></div>
        <div><dt>Gini coefficient · five groups</dt><dd>{{ fmt(living.gini) }}</dd></div>
        <div><dt>Below 60% of median income</dt><dd>{{ pct(living.poverty) }}</dd></div>
        <div><dt>Income mobility</dt><dd>{{ pct(living.mobility) }}</dd></div>
        <div><dt>Under one month of reserves</dt><dd>{{ pct(living.vulnerable) }}</dd></div>
      </dl>
      <select v-model="fifth" aria-label="Income group">
        <option v-for="(item, i) in living.groups" :key="item.fifth" :value="i">Income percentile {{ i * 20 }}–{{ (i + 1) * 20 }}</option>
      </select>
      <p>Totals for this fifth of the population</p>
      <dl v-if="group">
        <div><dt>Disposable income</dt><dd>{{ money(group.income) }}</dd></div>
        <div><dt>Spending</dt><dd>{{ money(group.expenses) }}</dd></div>
        <div><dt>Income tax paid</dt><dd>{{ money(group.directTax) }}</dd></div>
        <div><dt>Essential costs / income</dt><dd>{{ pct(group.essentialShare) }}</dd></div>
        <div><dt>Savings</dt><dd>{{ money(group.savings) }}</dd></div>
        <div><dt>Outstanding debt</dt><dd>{{ money(group.debt) }}</dd></div>
        <div><dt>Debt service</dt><dd>{{ money(group.debtService) }}</dd></div>
      </dl>
    </details>
    <details>
      <summary>Industries and businesses · {{ report.industries.length }}</summary>
      <Signals
        kind="ring" :title="copy('Value added by sector','Přidaná hodnota podle odvětví')" :format="money"
        :rows="report.industries.map(b=>({name:b.name,value:b.valueAdded,icon:b.name}))" @pick="selected=$event"
      />
      <select v-model="selected" aria-label="Industry breakdown">
        <option v-for="(item, i) in report.industries" :key="item.name" :value="i">{{ item.name }}</option>
      </select>
      <dl v-if="branch">
        <div><dt>Value added</dt><dd>{{ money(branch.valueAdded) }}</dd></div>
        <div><dt>Demand</dt><dd>{{ money(branch.demand) }}</dd></div>
        <div><dt>Jobs</dt><dd>{{ count(branch.workers) }}</dd></div>
        <div><dt>Value added per worker</dt><dd>{{ fmt(branch.productivity * 1e6 / divisor) }} {{ displayCurrency }}</dd></div>
        <div><dt>Payroll</dt><dd>{{ money(branch.payroll) }}</dd></div>
        <div><dt>Operating profit</dt><dd>{{ money(branch.profit) }}</dd></div>
        <div><dt>Capital · opening prices</dt><dd>{{ money(branch.capital, referenceUnitsPerDollar) }}</dd></div>
        <div><dt>Investment</dt><dd>{{ money(branch.investment) }}</dd></div>
        <div><dt>Inventory</dt><dd>{{ money(branch.stock) }}</dd></div>
        <div><dt>Small / medium / large firms</dt><dd>{{ count(branch.small) }} / {{ count(branch.medium) }} / {{ count(branch.large) }}</dd></div>
        <div v-if="branch.independentWorkers || branch.independentOutput">
          <dt>Independent or informal producers</dt>
          <dd>{{ fmt(branch.independentWorkers ?? 0) }} · {{ money(branch.independentOutput ?? 0) }}</dd>
        </div>
        <div><dt>New / closed firms</dt><dd>{{ count(branch.opened) }} / {{ count(branch.closed) }}</dd></div>
        <div><dt>Public ownership</dt><dd>{{ pct(branch.publicShare) }}</dd></div>
        <div><dt>Concentration index</dt><dd>{{ fmt(branch.concentration) }}</dd></div>
      </dl>
    </details>
    <details>
      <summary>Employment and skills</summary>
      <dl>
        <div><dt>Labour force</dt><dd>{{ count(work.workforce) }}</dd></div>
        <template v-if="income">
          <div><dt>Informal workers</dt><dd>{{ count(income.informalWorkers) }}</dd></div>
          <div><dt>Underemployed</dt><dd>{{ count(income.underemployed) }}</dd></div>
        </template>
        <div><dt>Unemployed / long-term</dt><dd>{{ count(work.unemployed) }} / {{ count(work.longTerm) }}</dd></div>
        <div v-if="work.discouraged"><dt>Discouraged workers</dt><dd>{{ count(work.discouraged) }}</dd></div>
        <div v-if="work.mismatch"><dt>Unemployed due to skills mismatch</dt><dd>{{ count(work.mismatch) }}</dd></div>
        <div><dt>Youth unemployment</dt><dd>{{ pct(work.youthRate) }}</dd></div>
        <div><dt>Vacancies</dt><dd>{{ count(work.vacancies) }}<CreditButton metric="vacancies" /></dd></div>
        <div><dt>Qualified workforce</dt><dd>{{ pct(work.skilledShare) }}<CreditButton metric="skilled" /></dd></div>
        <div><dt>Skills gap / retrained</dt><dd>{{ count(work.skillShortage) }} / {{ count(work.retrained) }}<CreditButton metric="retraining" /></dd></div>
        <div><dt>Commuters</dt><dd>{{ count(work.commuters) }}</dd></div>
        <div><dt>Net skilled migration</dt><dd>{{ count(work.skilledMigration) }}</dd></div>
        <div><dt>Jobs automated</dt><dd>{{ count(work.automated) }}</dd></div>
        <div v-if="work.retirementMen != null && work.retirementWomen != null">
          <dt>Retirement age (men / women)</dt><dd>{{ fmt(work.retirementMen) }} / {{ fmt(work.retirementWomen) }}</dd>
        </div>
        <div v-else><dt>Retirement age</dt><dd>{{ fmt(work.retirementAge) }}</dd></div>
      </dl>
    </details>
    <details v-if="residents">
      <summary>Residents and employment</summary>
      <dl>
        <div><dt>Citizens</dt><dd>{{ count(residents.citizens) }}</dd></div>
        <div><dt>Foreign contract workers</dt><dd>{{ count(residents.contractWorkers) }}</dd></div>
        <div><dt>Other foreign residents</dt><dd>{{ count(residents.otherResidents) }}</dd></div>
        <div><dt>Citizen unemployment</dt><dd>{{ pct(residents.citizenWorkforce > 0 ? residents.citizenUnemployed / residents.citizenWorkforce : null) }}</dd></div>
        <div><dt>Foreign resident unemployment</dt><dd>{{ pct(residents.foreignWorkforce > 0 ? residents.foreignUnemployed / residents.foreignWorkforce : null) }}</dd></div>
        <div><dt>Public / private jobs</dt><dd>{{ count(residents.publicJobs) }} / {{ count(residents.privateJobs) }}</dd></div>
        <div><dt>Public / private wage (% of mean)</dt><dd>{{ pct(residents.publicWageIndex) }} / {{ pct(residents.privateWageIndex) }}</dd></div>
      </dl>
    </details>
    <details v-if="mobility">
      <summary>Cross-border work and remittances</summary>
      <dl>
        <div><dt>Temporary foreign workers</dt><dd>{{ count(mobility.temporaryWorkers) }}</dd></div>
        <div><dt>Temporary workers abroad</dt><dd>{{ count(mobility.workersAbroad) }}</dd></div>
        <div><dt>Visas issued / expired</dt><dd>{{ count(mobility.visasIssued) }} / {{ count(mobility.visasExpired) }}</dd></div>
        <div><dt>Commuters in / out</dt><dd>{{ count(mobility.incomingCommuters) }} / {{ count(mobility.outgoingCommuters) }}</dd></div>
        <div><dt>Net commuter income</dt><dd>{{ usd(mobility.commuterIncomeUsd) }}</dd></div>
        <div><dt>Remittances received</dt><dd>{{ usd(mobility.remittancesReceivedUsd) }}</dd></div>
        <div><dt>Remittances sent</dt><dd>{{ usd(mobility.remittancesPaidUsd) }}</dd></div>
      </dl>
    </details>
    <details v-if="income">
      <summary>Resident income and transit</summary>
      <dl>
        <div><dt>Gross national income</dt><dd>{{ usd(income.residentIncomeUsd) }}</dd></div>
        <div><dt>Household income</dt><dd>{{ usd(income.householdIncomeUsd) }}</dd></div>
        <div><dt>Value added by foreign firms</dt><dd>{{ usd(income.foreignValueAddedUsd) }}</dd></div>
        <div><dt>Profits paid abroad</dt><dd>{{ usd(income.profitPaidAbroadUsd) }}</dd></div>
        <div><dt>Profits from abroad</dt><dd>{{ usd(income.profitReceivedUsd) }}</dd></div>
        <template v-if="income.transitCargoUsd > 0">
          <div><dt>Goods in transit</dt><dd>{{ usd(income.transitCargoUsd) }}</dd></div>
          <div><dt>Transit fees</dt><dd>{{ usd(income.transitRevenueUsd) }}</dd></div>
          <div><dt>Domestic transit value added</dt><dd>{{ usd(income.transitValueAddedUsd) }}</dd></div>
        </template>
      </dl>
    </details>
    <CommercePanel v-if="worldId==='world-2000'" :world-id="worldId" :country="country" :period="report.month" :archive="archive" />
    <details>
      <summary>Trade and suppliers · {{ report.suppliers.length }}</summary>
      <Signals v-if="supplierRows.length" kind="flow" :title="copy('Deliveries by supplier','Dodávky podle dodavatele')" :rows="supplierRows" :format="usd" />
      <dl>
        <div><dt>Exports / imports</dt><dd>{{ usd(foreign.exportsUsd) }} / {{ usd(foreign.importsUsd) }}</dd></div>
        <template v-if="foreign.other">
          <div><dt>Imported components</dt><dd>{{ usd(foreign.other.inputs) }}</dd></div>
          <div><dt>Component orders fulfilled</dt><dd>{{ pct(foreign.other.inputCoverage) }}</dd></div>
          <div v-if="foreign.other.sales"><dt>Export capacity sold</dt><dd>{{ pct(foreign.other.exportDemand) }}</dd></div>
        </template>
        <div><dt>Trade balance</dt><dd>{{ usd(foreign.tradeUsd) }}</dd></div>
        <div><dt>Net income / transfers</dt><dd>{{ usd(foreign.incomeUsd) }} / {{ usd(foreign.transfersUsd) }}</dd></div>
        <div><dt>Current account</dt><dd>{{ usd(foreign.currentUsd) }}</dd></div>
        <div><dt>Direct investment · in / out</dt><dd>{{ usd(foreign.investmentInUsd) }} / {{ usd(foreign.investmentOutUsd) }}</dd></div>
        <div><dt>Net portfolio flow</dt><dd>{{ usd(foreign.portfolioUsd) }}</dd></div>
      </dl>
      <p>Industrial inputs · invoiced / ordered · share of purchases</p>
      <article v-for="item in report.suppliers" :key="item.supplier">
        <header><b>{{ partner(item.supplier) }}</b><span v-if="item.historical">Opening route</span></header>
        {{ usd(item.deliveredUsd) }} / {{ usd(item.orderedUsd) }} · {{ pct(deliveries ? item.deliveredUsd / deliveries : 0) }}
        <p v-if="item.replacementUsd"><span>Replacement purchases</span> · {{ usd(item.replacementUsd) }}</p>
        <p>Freight {{ pct(item.freight) }} · Tariff {{ rate(item.tariff) }} · Quota {{ pct(item.quota) }}</p>
        <template v-if="item.duties">
          <p v-if="item.agreement" class="agreement">{{ item.agreement }} · Preferential terms</p>
          <details>
            <summary>Sector tariffs</summary>
            <dl>
              <div><dt>Machinery</dt><dd>{{ rate(item.duties.machinery) }}</dd></div>
              <div><dt>Electronics</dt><dd>{{ rate(item.duties.electronics) }}</dd></div>
              <div><dt>Metals</dt><dd>{{ rate(item.duties.metals) }}</dd></div>
              <div><dt>Vehicles</dt><dd>{{ rate(item.duties.vehicles) }}</dd></div>
              <div><dt>Duty assessed</dt><dd>{{ usd(item.deliveredUsd * item.tariff) }}</dd></div>
              <div><dt>Invoice including duty</dt><dd>{{ usd(item.deliveredUsd * (1 + item.tariff)) }}</dd></div>
              <div><dt>Supplier discount</dt><dd>{{ usd(item.exportDiscountUsd ?? 0) }}</dd></div>
              <div><dt>Redirected here</dt><dd>{{ usd(item.redirectedUsd ?? 0) }}</dd></div>
            </dl>
          </details>
        </template>
      </article>
    </details>
    <details v-if="customs">
      <summary>Customs and trade disputes · {{ customs.disputes.filter(d => d.stage !== 'Settled').length }} active</summary>
      <header><b>{{ partner(customs.authority) }}</b><span>Opening MFN rates</span></header>
      <dl>
        <div><dt>Manufactures<span v-if="customs.manufacturesYear"> · {{ customs.manufacturesYear }}</span></dt><dd>{{ rate(customs.manufactures) }}</dd></div>
        <div><dt>Primary products<span v-if="customs.primaryYear"> · {{ customs.primaryYear }}</span></dt><dd>{{ rate(customs.primary) }}</dd></div>
        <div><dt>Government adjustment</dt><dd>{{ delta.format(customs.policyAdjustment * 100) }} pp</dd></div>
        <div><dt>Industry · assessed</dt><dd>{{ usd(customs.industrialDutyUsd) }}</dd></div>
        <div><dt>Food · assessed</dt><dd>{{ usd(customs.foodDutyUsd) }}</dd></div>
        <div><dt>Energy · assessed</dt><dd>{{ usd(customs.energyDutyUsd) }}</dd></div>
        <div v-if="customs.otherDutyUsd"><dt>Other goods · assessed</dt><dd>{{ usd(customs.otherDutyUsd) }}</dd></div>
        <div><dt>Customs collected</dt><dd>{{ money(tax.receipts.customs) }}</dd></div>
        <div><dt>Redirected industrial imports</dt><dd>{{ usd(customs.redirectedUsd) }}</dd></div>
      </dl>
      <p>Only duties collected enter the budget.</p>
      <p v-if="!customs.disputes.length">No recent tariff disputes.</p>
      <article v-for="d in customs.disputes" :key="d.eventId">
        <header><b>{{ d.stage }} · Round {{ d.round }}</b><span>{{ d.updated }}</span></header>
        <p>{{ partner(d.initiator) }} · {{ d.sector }} +{{ rate(d.surcharge) }}</p>
        <p>{{ partner(d.respondent) }} · {{ d.counterSector }} +{{ rate(d.counterDuty) }}</p>
        <p>{{ d.reason }}</p>
      </article>
    </details>
    <details v-if="oil">
      <summary>Oil production and public finances</summary>
      <p v-if="oil.strikeMonths > 0">Oil workers are on strike.</p>
      <dl>
        <div><dt>Crude · light / heavy / extra heavy</dt><dd>{{ fmt(oil.light) }} / {{ fmt(oil.heavy) }} / {{ fmt(oil.extraHeavy) }} TWh</dd></div>
        <div><dt>Gross production value</dt><dd>{{ usd(oil.revenueUsd) }}</dd></div>
        <div><dt>Extraction costs</dt><dd>{{ usd(oil.costsUsd) }}</dd></div>
        <div><dt>Public claim</dt><dd>{{ usd(oil.publicClaimUsd) }}</dd></div>
        <div><dt>Reinvestment in production</dt><dd>{{ usd(oil.investmentUsd) }}</dd></div>
        <div><dt>Retained result</dt><dd>{{ usd(oil.retainedUsd) }}</dd></div>
        <div><dt>State ownership</dt><dd>{{ pct(oil.ownership) }}</dd></div>
        <div><dt>Maintenance / expertise</dt><dd>{{ pct(oil.maintenance) }} / {{ pct(oil.expertise) }}</dd></div>
        <div><dt>Diluent availability</dt><dd>{{ pct(oil.diluentCoverage) }}</dd></div>
        <div><dt>Usable refining capacity</dt><dd>{{ pct(oil.refineryYield) }}</dd></div>
        <div><dt>Unmet fuel demand</dt><dd>{{ pct(oil.fuelGap) }}</dd></div>
        <div><dt>Medicine availability</dt><dd>{{ pct(oil.medicine) }}</dd></div>
        <div><dt>Informal market pressure</dt><dd>{{ pct(oil.informal) }}</dd></div>
        <div><dt>Monetary deficit financing</dt><dd>{{ usd(oil.moneyFinanceUsd) }}</dd></div>
        <div><dt>Dollar share of savings</dt><dd>{{ pct(oil.dollarization) }}</dd></div>
      </dl>
    </details>
    <details v-if="exchange">
      <summary>Commodity prices</summary>
      <p>Price index · opening = 100. Supply, demand and stocks in months of normal supply. Food in food units.</p>
      <dl>
        <div v-for="item in exchange.markets" :key="item.name">
          <dt>{{ item.name }} · {{ fmt(100 * item.price) }}</dt>
          <dd>Supply {{ fmt(item.supply) }} · demand {{ fmt(item.demand) }} · stock {{ fmt(item.stock) }}</dd>
        </div>
        <div><dt>Domestic electricity</dt><dd>{{ fmt(100 * foreign.electricity) }}</dd></div>
      </dl>
    </details>
    <details>
      <summary>Currency and financial stability</summary>
      <dl v-if="oil"><div><dt>Official exchange rate</dt><dd>{{ fmt(unitsPerDollar / divisor) }} {{ displayCurrency }}/USD</dd></div></dl>
      <dl v-if="crisis">
        <div><dt>Banking stress</dt><dd>{{ pct(crisis.bankingStress) }}</dd></div>
        <div><dt>Currency stress</dt><dd>{{ pct(crisis.currencyStress) }}</dd></div>
        <div><dt>Monthly inflation</dt><dd>{{ pct(crisis.monthlyInflation) }}</dd></div>
        <div v-if="crisis.hyperinflation"><dt>Hyperinflation</dt><dd>✓</dd></div>
        <div v-if="crisis.parallelPremium > .001"><dt>Parallel exchange rate</dt><dd>{{ fmt(crisis.parallelRate / divisor) }} {{ displayCurrency }}/USD (+{{ pct(crisis.parallelPremium) }})</dd></div>
        <div v-if="crisis.debtRelief > 0"><dt>Debt written off</dt><dd>{{ money(crisis.debtRelief) }}</dd></div>
        <div v-if="crisis.rescheduled > 0"><dt>Debt rescheduled</dt><dd>{{ money(crisis.rescheduled) }}</dd></div>
      </dl>
      <dl>
        <div><dt>Prices / inflation target</dt><dd>{{ foreign.priceRegime }} / {{ pct(foreign.target) }}</dd></div>
        <div><dt>Central bank independence</dt><dd>{{ pct(foreign.independence) }}</dd></div>
        <div><dt>Credibility</dt><dd>{{ pct(foreign.credibility) }}</dd></div>
        <div><dt>Foreign exchange reserves</dt><dd>{{ usd(foreign.reservesUsd) }}<CreditButton metric="reserves" /></dd></div>
        <div><dt>Net sales of reserves</dt><dd>{{ usd(foreign.interventionUsd) }}</dd></div>
        <div v-if="foreign.floatingAfterCrisis"><dt>Exchange rate regime</dt><dd>Floating after reserve depletion</dd></div>
        <template v-if="report.funding">
          <div><dt>Funding stress · domestic</dt><dd>{{ pct(report.funding.stress) }}</dd></div>
          <div><dt>Funding stress · trade partners</dt><dd>{{ pct(report.funding.partnerStress) }}</dd></div>
        </template>
        <div><dt>Banking conditions</dt><dd>{{ finance.condition }}</dd></div>
        <div><dt>Corporate lending</dt><dd>{{ money(finance.businessLoans) }}</dd></div>
        <div><dt>Consumer loans</dt><dd>{{ money(finance.consumerLoans) }}</dd></div>
        <div><dt>Mortgages</dt><dd>{{ money(finance.mortgages) }}</dd></div>
        <div><dt>Insured deposits</dt><dd>{{ money(finance.insuredDeposits) }}</dd></div>
        <div><dt>Interbank claims / funding abroad</dt><dd>{{ usd(finance.interbankAssetsUsd) }} / {{ usd(finance.interbankFundingUsd) }}</dd></div>
      </dl>
    </details>
    <details v-if="isState">
      <summary>Taxes, public spending and debt</summary>
      <Signals
        :title="copy('Debt and exposure','Zadlužení a expozice')" :format="pct" :limit="1"
        :rows="[{name:'Debt / GDP',value:tax.debtRatio},{name:copy('Foreign creditors','Zahraniční věřitelé'),value:debtStock?tax.foreignHeld/debtStock:NaN},{name:copy('Foreign currency','Cizí měna'),value:debtStock?tax.foreignCurrency/debtStock:NaN}]"
        :note="copy('Credit rating','Úvěrové hodnocení')+' · '+tax.rating+' · '+copy('Months in distress','Měsíce v tísni')+' '+tax.distressMonths"
      />
      <p v-if="tax.annualNominal != null">Debt uses twelve months of nominal GDP in local currency.</p>
      <p>{{ tax.progressive ? 'Progressive' : 'Flat' }} income tax distribution · {{ pct(tax.informalShare) }} informal activity</p>
      <dl>
        <div><dt>Corporate tax</dt><dd>{{ money(tax.receipts.corporation) }}</dd></div>
        <div><dt>Property tax</dt><dd>{{ money(tax.receipts.property) }}</dd></div>
        <div><dt>Resource royalties</dt><dd>{{ money(tax.receipts.resources) }}</dd></div>
        <div><dt>Customs</dt><dd>{{ money(tax.receipts.customs) }}</dd></div>
        <div><dt>State dividends</dt><dd>{{ money(tax.receipts.stateDividends) }}</dd></div>
        <div v-if="tax.receipts.production"><dt>Production taxes</dt><dd>{{ money(tax.receipts.production) }}</dd></div>
        <div v-if="tax.receipts.fees"><dt>Fees and services</dt><dd>{{ money(tax.receipts.fees) }}</dd></div>
        <div v-if="tax.receipts.recovered"><dt>Recovered corporate arrears</dt><dd>{{ money(tax.receipts.recovered) }}</dd></div>
        <div v-if="tax.receipts.deductions"><dt>Business tax relief</dt><dd>{{ money(tax.receipts.deductions) }}</dd></div>
        <div><dt>Uncollected assessments</dt><dd>{{ money(tax.receipts.uncollected) }}</dd></div>
        <div><dt>Excise included in sales taxes</dt><dd>{{ money(tax.excise) }}</dd></div>
        <div><dt>Schools / healthcare</dt><dd>{{ money(tax.schools) }} / {{ money(tax.healthcare) }}</dd></div>
        <div><dt>Administration / subsidies</dt><dd>{{ money(tax.administration) }} / {{ money(tax.subsidies) }}</dd></div>
        <div><dt>Funded research · opening prices</dt><dd>{{ money(tax.research, referenceUnitsPerDollar) }}</dd></div>
        <div><dt>Short / medium / long debt</dt><dd>{{ money(tax.shortBonds) }} / {{ money(tax.mediumBonds) }} / {{ money(tax.longBonds) }}</dd></div>
        <div v-if="tax.foreignBidShare"><dt>Foreign demand for new bonds</dt><dd>{{ pct(tax.foreignBidShare) }}</dd></div>
        <div><dt>Foreign-held debt</dt><dd>{{ money(tax.foreignHeld) }}</dd></div>
        <template v-if="report.exportCycle">
          <div><dt>External risk premium</dt><dd>{{ pct(report.exportCycle.spread) }}</dd></div>
          <div><dt>Export competitiveness index</dt><dd>{{ pct(report.exportCycle.competitiveness) }}</dd></div>
          <div><dt>Foreign demand change</dt><dd>{{ pct(report.exportCycle.orders) }}</dd></div>
          <div><dt>Commodity cycle</dt><dd>{{ pct(report.exportCycle.commodityCycle) }}</dd></div>
          <div><dt>Investment demand index</dt><dd>{{ pct(report.exportCycle.investmentFactor) }}</dd></div>
        </template>
        <template v-if="holders">
          <div><dt>Domestic banks</dt><dd>{{ money(holders.banks) }}</dd></div>
          <div><dt>Domestic pension funds</dt><dd>{{ money(holders.pensionFunds) }}</dd></div>
          <div><dt>Domestic insurers</dt><dd>{{ money(holders.insurers) }}</dd></div>
          <div><dt>Central bank holdings</dt><dd>{{ money(holders.centralBank) }}</dd></div>
          <div><dt>Other domestic holders</dt><dd>{{ money(holders.otherDomestic) }}</dd></div>
          <div><dt>Net bond purchases this month</dt><dd>{{ money(holders.purchases) }}</dd></div>
          <div><dt>Public financial assets</dt><dd>{{ money(holders.assets) }}</dd></div>
          <div><dt>Net debt / GDP</dt><dd>{{ pct(holders.netDebtRatio) }}</dd></div>
        </template>
        <div v-if="tax.annualNominal != null">
          <dt>Annual GDP for debt ratio</dt><dd>{{ money(tax.annualNominal) }}</dd>
        </div>
        <div><dt>Foreign currency debt</dt><dd>{{ money(tax.foreignCurrency) }}</dd></div>
        <template v-if="tax.externalPrincipal && (tax.externalPrincipal.principal || tax.externalPrincipal.revaluation)">
          <div><dt>Original principal in millions</dt><dd>{{ fmt(tax.externalPrincipal.principal) }} {{ tax.externalPrincipal.currency }}</dd></div>
          <div><dt>Exchange rate revaluation</dt><dd>{{ money(tax.externalPrincipal.revaluation) }}</dd></div>
        </template>
        <div><dt>Rolled over / restructured</dt><dd>{{ money(tax.refinanced) }} / {{ money(tax.restructured) }}</dd></div>
        <div v-if="tax.forcedExtension > 0"><dt>Maturities extended under pressure</dt><dd>{{ money(tax.forcedExtension) }}</dd></div>
        <div v-if="tax.programMonths"><dt>IMF program · months left</dt><dd>{{ tax.programMonths }}</dd></div>
        <div><dt>IMF program · draw / outstanding</dt><dd>{{ money(tax.fundDraw) }} / {{ money(tax.fundBalance) }}</dd></div>
      </dl>
    </details>
  </section>
  <details v-if="home" class="housing">
    <summary>Housing · {{ home.phase }}</summary>
    <Signals
      :title="copy('Rent burden','Zatížení domácností nájemným')" :format="pct" :limit="1"
      :rows="[{name:copy('Share of income','Podíl příjmů'),value:home.rentBurden}]"
    />
    <dl>
      <div><dt>Dwellings / completed</dt><dd>{{ count(home.homes) }}<CreditButton metric="homes" /> / {{ count(home.built) }}<CreditButton metric="construction" /></dd></div>
      <div><dt>Vacancy rate</dt><dd>{{ pct(home.vacancy) }}</dd></div>
      <div><dt>Price / rent index · opening = 100</dt><dd>{{ fmt(home.price * 100) }}<CreditButton metric="housePrice" /> / {{ fmt(home.rent * 100) }}<CreditButton metric="rent" /></dd></div>
      <div><dt>Rent / income</dt><dd>{{ pct(home.rentBurden) }}</dd></div>
      <div><dt>Mortgage payments / income</dt><dd>{{ pct(home.mortgageBurden) }}</dd></div>
    </dl>
  </details>
</template>

<style scoped>
.markets { font-size: 13px; font-variant-numeric: tabular-nums; container-type: inline-size; }
.markets header { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: .35rem; }
.markets header span, .markets p { color: var(--muted); font-size: 12px; }
.markets p { margin-block: .45rem; }
.markets header strong { color: var(--gold); }
.readings { display: grid; grid-template-columns: repeat(3,minmax(0,1fr)); gap: 1px; border: 1px solid var(--line); background: var(--line); border-radius: 7px; overflow: hidden; margin: .75rem 0; }
.readings div { padding: .65rem; background: var(--raised); color: var(--muted); font-size: 12px; overflow-wrap: anywhere; }
.readings strong { display: block; color: var(--text); font-size: 1.12rem; margin-top: .25rem; }
.chart { margin: 1rem 0; }
.bars { display: flex; height: 80px; gap: 3px; margin-block: .6rem .3rem; border-bottom: 1px solid var(--line); }
.bars button { display: flex; align-items: flex-end; justify-content: center; padding: 0; background: transparent; border: none; flex: 1; min-width: 0; }
.bars span { background: #527d84; border-radius: 3px 3px 0 0; width: 100%; max-width: 40px; }
.bars button:is(.active,:hover) span { background: var(--mint); }
.markets details, .housing { border-top: 1px solid var(--line); padding-top: .75rem; }
.markets summary { margin-bottom: .5rem; }
.markets select { width: 100%; margin-top: .5rem; }
.bridge { display: grid; align-items: center; grid-template-columns: 1.4fr 1fr auto; gap: 8px; padding-block: .3rem; font-size: 12px; }
.bridge b { text-align: right; min-width: 65px; font-weight: 500; }
.track { position: relative; height: .75rem; background: linear-gradient(90deg, transparent 49%, #76949d 49% 51%, transparent 51%); }
.track i { position: absolute; left: 50%; height: 70%; top: 15%; background: var(--mint); }
.track .negative { left: auto; right: 50%; background: #f0ad79; }
.markets article { padding: .6rem .7rem; border-left: 2px solid #639aa1; background: var(--raised); margin-block: .5rem; overflow-wrap: anywhere; }
.markets p.agreement { color: var(--mint); }
.markets article header { margin-bottom: .35rem; }
@container (max-width: 360px) {
  .readings { grid-template-columns: repeat(2,minmax(0,1fr)); }
  .bridge { grid-template-columns: 1.4fr .7fr auto; }
}
</style>
