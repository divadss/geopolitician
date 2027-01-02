<script setup lang="ts">
import education from './visual/education-2000.json'
import Signals from './visual/MetricPlot.vue'

import DisasterPanel from './DisasterPanel.vue'
import DiasporaRoutes from './DiasporaRoutes.vue'
import AgeComparison from './AgeComparison.vue'
import ReviewPanel from './ReviewPanel.vue'
import RuralPanel from './RuralPanel.vue'
import MineralAtlas from './MineralAtlas.vue'
import { localTerritory } from './observer/place-names'
import { t } from './observer/locale'
import { tx } from './states/catalog'
import LongTermPanel from './LongTermPanel.vue'
import { computed } from 'vue'
import { numberFormat, dateFormat, percentLabel as pct } from './format'
import type { AtlasCountry, Country, CountryProgress, Region } from './api'
import { displayCountry } from './observer/preferences'
import { formatMoney } from './money'

const props = defineProps<{ dates:string[]; country:Country; report:CountryProgress; countries:Country[]; region?:Region; atlas:AtlasCountry[]; snapshot:string; scenario?:string }>()
const names = computed(()=>new Map(props.countries.map(c=>[c.id,displayCountry(c)])))
const insurance = computed(() => props.region?.district?.insurance)
const attainment = computed(() => {
  const values = (education as Record<string,(number|null)[]>)[props.country.id]
  if (!values || props.scenario !== 'world-2000') return
  const names = [tx('Primary','Základní (1. stupeň)'), tx('Lower secondary','Základní (2. stupeň)'), tx('Upper secondary','Střední'), tx('Short-cycle tertiary','Krátký terciární program')]
  return { year: values[0], rows: values.slice(1).flatMap((v,i) => v == null ? [] : [{ name:names[i]!, value:v/10000 }]) }
})
const domestic = (value: number) => formatMoney(value, props.country.currency, props.country.unitsPerDollar)
const area = computed(()=>props.region?.district ?? props.report)
const money = (x:number)=>formatMoney(x,'USD',1)
const precisions: ReturnType<typeof numberFormat>[] = []
const num = (x: number, digits = 1) => (precisions[digits] ??= numberFormat({ maximumFractionDigits: digits })).format(x)
const date = dateFormat({dateStyle:'medium',timeZone:'UTC'})
const emit = defineEmits<{ select: [section: 'economy' | 'diplomacy']; locate: [metric: 'learningGap' | 'returnRisk' | 'hazardRisk' | 'hazardImpact'] }>()
const weight = numberFormat({ maximumSignificantDigits: 5 })
const tonnes = (x:number) => weight.format(x) + ' t'
const flows = computed(()=>props.report.finance)
const project = computed(()=>props.report.industry)
const course = computed(() => props.region ? undefined : props.report.course)
const change = computed(() => course.value?.changes)
const partyName = (id: string) => props.country.politics?.parties.find(p => p.id === id)?.name ?? id
const points = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 2 }).format
const recovery = computed(()=>props.report.reconstruction)
</script>

<template>
  <section class="development" aria-label="Population and development">
    <p class="note">{{ date.format(new Date(report.published)) }}</p>
    <div class="stats">
      <div>People per home<strong>{{ num(area.householdSize,2) }}</strong></div>
      <div>Life expectancy (years)<strong>{{ num(area.lifeExpectancy) }}</strong></div>
      <template v-if="!region && report.care">
        <div>HIV prevalence (15–49)<strong>{{ pct(report.care.hiv) }}</strong></div>
        <div>HIV treatment coverage<strong>{{ pct(report.care.treatment) }}</strong></div>
        <div>TB cases per 100,000 per year<strong>{{ num(report.care.tuberculosis,0) }}</strong></div>
      </template>
      <div v-if="!region && report.farmDisruption">Farm disruption<strong>{{ pct(report.farmDisruption) }}</strong></div>
      <div>Health pressure<strong>{{ pct(area.healthBurden) }}</strong></div>
      <div>Damage awaiting repair<strong>{{ pct(area.damage) }}</strong></div>
      <template v-if="insurance">
        <div>Disaster preparedness<strong>{{ pct(insurance.protection) }}</strong></div>
        <div>Insurance reserve<strong>{{ domestic(insurance.reserve) }}</strong></div>
        <div>Premiums this month<strong>{{ domestic(insurance.premium) }}</strong></div>
        <div>Claims paid this month<strong>{{ domestic(insurance.paid) }}</strong></div>
      </template>
    </div>
    <DisasterPanel
      v-if="scenario === 'world-2000'" :key="region?.id ?? country.id" :hits="country.disasters ?? []"
      :region="region" @locate="emit('locate', $event)"
    />
    <LongTermPanel
      v-if="report.history" :key="region?.id ?? country.id" :history="report.history" :region="region"
      @locate="emit('locate', $event)"
    />
    <details v-if="change">
      <summary>What changed this month?</summary>
      <p>Real output change <b>{{ pct(change.output) }}</b></p>
      <p>Employment contribution (pp) <b>{{ points(100 * change.employment) }}</b></p>
      <p>Output per worker contribution (pp) <b>{{ points(100 * change.productivity) }}</b></p>
      <p>Population change <b>{{ points(change.population) }}</b></p>
      <p>Births / deaths <b>{{ num(change.births, 0) }} / {{ num(change.deaths, 0) }}</b></p>
      <p>Net migration <b>{{ points(change.netMigration) }}</b></p>
      <p v-if="change.otherPopulation">Other population changes <b>{{ points(change.otherPopulation) }}</b></p>
      <p>Change in exports <b>{{ money(change.exportsUsd) }}</b></p>
      <p>Change in imports <b>{{ money(change.importsUsd) }}</b></p>
      <p>Change in foreign reserves <b>{{ money(change.reservesUsd) }}</b></p>
      <p>Approval change (pp) <b>{{ points(change.approval) }}</b></p>
    </details>
    <ReviewPanel v-if="!region && report.review" :review="report.review" :mobility="report.mobility" :country="country" :names="names" />
    <details v-if="course">
      <summary>National strategy and promises</summary>
      <p>Primary objective <b>{{ course.priority }}</b></p>
      <p>Secondary objective <b>{{ course.secondary }}</b></p>
      <p>Adopted <b>{{ date.format(new Date(course.adopted)) }}</b></p>
      <p v-if="course.sequence">Supply crisis stage <b>{{ course.sequence.stage }} / 3</b></p>
      <p v-if="course.importStress">Supplier stress <b>{{ pct(course.importStress) }}</b></p>
      <p v-if="course.flight">Capital flight pressure <b>{{ pct(course.flight) }}</b></p>
      <template v-if="course.mandate">
        <h4>{{ partyName(course.mandate.party) }}</h4>
        <p>Tax pledge (pp) <b>{{ points(course.mandate.taxChange * 100) }}</b></p>
        <p>Transfer share pledge (pp) <b>{{ points(course.mandate.welfareChange * 100) }}</b></p>
        <p>Promise delivery <b>{{ pct(course.mandate.delivery) }}</b></p>
        <p v-if="course.reformCost">Political cost of reforms <b>{{ num(course.reformCost) }} / 8</b></p>
      </template>
      <h4 v-if="course.trackRecord.length">Annual reviews · kept / missed</h4>
      <p v-for="entry in course.trackRecord" :key="entry.party">{{ partyName(entry.party) }} <b>{{ entry.kept }} / {{ entry.missed }}</b></p>
    </details>
    <template v-if="region?.district">
      <p>Regional identity <b>{{ num(region.district.identity) }} / 100</b></p>
      <p>Capacity restored <b>{{ pct(region.district.rebuilt) }}</b></p>
      <h4>{{ displayCountry(country) }}</h4>
    </template>
    <details>
      <summary>Age and social mobility</summary>
      <Signals
        v-if="country.economyReport" :title="tx('Skills in the labour force','Kvalifikace pracovní síly')" kind="ring" :format="v=>pct(v)"
        :rows="[{name:tx('Skilled','Kvalifikovaní'),value:country.economyReport.labour.skilledShare},{name:tx('Other workers','Ostatní pracovníci'),value:1-country.economyReport.labour.skilledShare}]"
      />
      <AgeComparison :country="country" :dates="dates" :snapshot="snapshot" />
      <Signals
        v-if="attainment" :title="tx('Completed education · age 25+','Dokončené vzdělání · věk 25+')+' · '+attainment.year"
        :limit="1" :rows="attainment.rows" :format="v=>pct(v)"
        :note="tx('Each level includes people with a higher qualification.','Každý stupeň zahrnuje i lidi s vyšším vzděláním.')"
      />
      <p>Relative poverty <b>{{ pct(country.economyReport?.households.poverty ?? 0) }}</b></p>
      <p>Moving up / down one fifth <b>{{ num(report.upwardMoves) }} / {{ num(report.downwardMoves) }}</b></p>
      <p>Regional income gap <b>{{ num(report.regionalGap,3) }}</b></p>
    </details>
    <DiasporaRoutes :report="report" :countries="countries" />
    <details v-if="recovery && (recovery.displaced || recovery.returned || recovery.recoveringRegions || recovery.repairSpendingUsd)">
      <summary>Civilian recovery</summary>
      <p>Still displaced <b>{{ num(recovery.displaced,0) }}</b></p>
      <p>Returned this month <b>{{ num(recovery.returned,0) }}</b></p>
      <p>Regions rebuilding <b>{{ num(recovery.recoveringRegions,0) }}</b></p>
      <p v-if="recovery.recoveringRegions">Damage repaired <b>{{ pct(recovery.restoredShare) }}</b></p>
      <p>Repair spending <b>{{ money(recovery.repairSpendingUsd) }}</b></p>
    </details>
    <details v-if="project">
      <summary>{{ project.name }} · {{ pct(project.progress) }}</summary>
      <progress :value="project.progress" max="1" :aria-label="project.name" style="width:100%;accent-color:var(--mint)" />
      <p>Construction progress <b>{{ pct(project.progress) }}</b></p>
      <p>Spent / total budget <b>{{ money(project.spentUsd) }} / {{ money(project.budgetUsd) }}</b></p>
      <p>Invested this month <b>{{ money(project.investmentUsd) }}</b></p>
      <p>Capacity in operation <b>{{ pct(project.operatingShare) }}</b></p>
      <p v-if="project.outputTwh > 0">Additional energy <b>{{ num(project.outputTwh,4) }} TWh</b></p>
      <p v-if="project.capacityGain > 0">Capacity growth <b>{{ pct(project.capacityGain) }}</b></p>
    </details>
    <RuralPanel :country="country.id" :region="region?.id" :snapshot="snapshot" :scenario="scenario" :period="report.published" :atlas="atlas" />
    <details>
      <summary>Strategic minerals</summary>
      <Signals
        v-if="report.minerals.some(m=>m.demand)" kind="tanks" :title="tx('Inventory in days of demand','Zásoby ve dnech poptávky')"
        :rows="report.minerals.filter(m=>m.demand>0).map(m=>({name:m.mineral,value:30*m.inventory/m.demand,detail:tonnes(m.inventory)}))"
      />
      <MineralAtlas :names="report.minerals.map(m=>m.mineral)" :country="country.id" :atlas="atlas" :snapshot="snapshot" :scenario="scenario" :period="report.published" />
      <details v-for="m in report.minerals" :key="m.mineral">
        <summary>{{ t(m.mineral) }} · {{ tonnes(m.reserves) }} <span v-if="m.demand && m.processing && m.processing.componentOutput < .85*m.demand" class="state-negative"> · {{ tx('Shortage','Nedostatek') }}</span></summary>
        <p>Extracted / discovered <b>{{ tonnes(m.extracted) }} / {{ tonnes(m.discovery) }}</b></p>
        <p v-if="m.capacity">Monthly extraction capacity <b>{{ tonnes(m.capacity) }}</b></p>
        <p v-if="m.depletion">Deposit depletion <b>{{ pct(m.depletion) }}</b></p>
        <p v-if="m.reserves>0">Cost per tonne <b>{{ num(m.unitCost) }} USD</b></p>
        <p v-if="m.worldPrice">World price per tonne <b>{{ num(m.worldPrice) }} USD</b></p>
        <p>Imports / exports <b>{{ tonnes(m.imported) }} / {{ tonnes(m.exported) }}</b></p>
        <p>Used / required <b>{{ tonnes(m.used) }} / {{ tonnes(m.demand) }}</b></p>
        <template v-if="m.demand>0">
          <p>Demand covered <b>{{ pct((m.processing?.componentOutput ?? m.used) / m.demand) }}</b></p>
          <p>Demand beyond domestic extraction <b>{{ pct(Math.max(0, 1 - m.extracted / m.demand)) }}</b></p>
        </template>
        <p>Inventory <b>{{ tonnes(m.inventory) }}</b></p>
        <p v-if="m.demand">{{ tx('Days of consumption','Dny spotřeby') }} <b>{{ num(30*m.inventory/m.demand) }}</b></p>
        <template v-if="m.processing">
          <Signals
            kind="flow" :title="tx('Supply and use','Dodávky a využití')" :format="tonnes"
            :rows="[{name:tx('Extraction','Těžba'),value:m.extracted},{name:tx('Imports','Dovoz'),value:m.imported},{name:tx('Recycling','Recyklace'),value:m.processing.recycled},{name:tx('Use','Spotřeba'),value:m.used},{name:tx('Component output','Výstup komponent'),value:m.processing.componentOutput}]"
          />
          <p>{{ tx('State reserve within stocks','Z toho státní rezerva') }} <b>{{ tonnes(m.processing.strategicStock) }}</b></p>
          <p v-if="m.processing.released">{{ tx('Released from reserve','Uvolněno z rezervy') }} <b>{{ tonnes(m.processing.released) }}</b></p>
          <p>{{ tx('Processing capacity','Kapacita zpracování') }} <b>{{ tonnes(m.processing.refiningCapacity) }}</b></p>
          <p v-if="m.mineral==='Bauxite'">{{ tx('Primary aluminium','Primární hliník') }} <b>{{ tonnes(m.used/4) }}</b></p>
          <p>{{ tx('Recovered / substituted','Recyklace / náhrady') }} <b>{{ tonnes(m.processing.recycled) }} / {{ tonnes(m.processing.substituted) }}</b></p>
          <p v-if="m.processing.defenceDemand">{{ tx('Defence orders filled','Pokrytí zbrojní výroby') }} <b>{{ pct(m.processing.defenceDelivered/m.processing.defenceDemand) }}</b></p>
          <p v-if="m.processing.coordinatedCut">{{ tx('Joint export restraint','Společné omezení vývozu') }}</p>
        </template>
        <article v-for="(s,i) in m.sites" :key="s.region+i">
          <strong>{{ localTerritory(s.region) }} · {{ s.occupied ? tx('Occupied','Okupováno') : s.buildMonths ? tx('Construction','Výstavba') : s.capacity ? tx('Active','V provozu') : tx('Closed','Uzavřeno') }}</strong>
          <p>{{ tx('In ground / recoverable','Geologické / vytěžitelné zásoby') }} <b>{{ tonnes(s.geological) }} / {{ tonnes(s.economic) }}</b></p>
          <p>{{ tx('Grade index / extraction','Index kvality / těžba') }} <b>{{ num(s.grade,2) }} / {{ tonnes(s.output) }}</b></p>
          <p>{{ tx('Pollution / opposition','Znečištění / odpor obyvatel') }} <b>{{ pct(s.pollution) }} / {{ pct(s.opposition) }}</b></p>
          <p v-if="s.investor">{{ localTerritory(s.investor) }} <b>{{ pct(s.foreignShare) }}</b></p>
          <p v-if="s.nationalised">{{ tx('Nationalised','Znárodněno') }}</p>
        </article>
        <article v-for="d in m.deliveries" :key="d.supplier">
          <strong>{{ localTerritory(d.supplier) }} · {{ m.imported?pct(d.delivered/m.imported):'—' }}</strong>
          <p>{{ tx('Deliveries / spot','Dodávky / z toho spot') }} <b>{{ tonnes(d.delivered) }} / {{ tonnes(d.spot) }}</b></p>
          <p v-if="d.contract">{{ tx('Contract until','Smlouva do') }} {{ d.until }} <b>{{ tonnes(d.contract) }}</b></p>
          <p v-if="d.diverted">{{ tx('Indirect trade','Nepřímý obchod') }} <b>{{ tonnes(d.diverted) }}</b></p>
        </article>
      </details>
    </details>
    <details>
      <summary>Industrial supply chains</summary>
      <button class="overview-link" @click="emit('select','economy')">Open economy</button>
      <article v-for="chain in report.chains" :key="chain.sector">
        <p><strong>{{ t(chain.sector) }}</strong><b>{{ pct(chain.capacity) }}</b></p>
        <p v-if="chain.productionTonnes">{{ tx('Monthly production','Měsíční výroba') }} <b>{{ tonnes(chain.productionTonnes) }}</b></p>
        <p>Materials / components <b>{{ pct(chain.materialCoverage) }} / {{ pct(chain.supplierCoverage) }}</b></p>
      </article>
    </details>
    <details>
      <summary>Investment and financial exposure</summary>
      <button class="overview-link" @click="emit('select','economy')">Open economy</button>
      <p>Foreign capital <b>{{ money(flows.capitalUsd) }}</b></p>
      <p>Investment appeal <b>{{ pct(flows.investmentAppeal) }}</b></p>
      <p>Imported financial stress <b>{{ pct(flows.contagion) }}</b></p>
      <p v-if="flows.financialCentre">Profits shifted to {{ names.get(flows.financialCentre) }} <b>{{ money(flows.shiftedUsd) }}</b></p>
      <p>Profits booked from abroad <b>{{ money(flows.hostedUsd) }}</b></p>
      <article v-for="link in flows.investors" :key="link.partner">
        <strong>{{ names.get(link.partner) ?? link.partner }}</strong>
        <p>Economic influence <b>{{ num(link.influence) }} / 100</b></p>
        <p>Capital / new investment <b>{{ money(link.capitalUsd) }} / {{ money(link.newInvestmentUsd) }}</b></p>
        <p>Bank exposure <b>{{ money(link.exposureUsd) }}</b></p>
      </article>
    </details>
    <details>
      <summary>Development assistance</summary>
      <p>Grants received <b>{{ money(flows.aidUsd) }}</b></p>
      <p v-if="flows.projectFundingUsd">Infrastructure grants and loans <b>{{ money(flows.projectFundingUsd) }}</b></p>
      <p>Development debt <b>{{ money(flows.loanBalanceUsd) }}</b></p>
      <p>Debt service <b>{{ money(flows.serviceUsd) }}</b></p>
      <article v-for="p in flows.programs" :key="[p.organization, p.purpose, p.recipient].join(':')">
        <strong>{{ names.get(p.recipient) }} · {{ p.purpose }} <small v-if="p.organization">({{ p.organization }})</small></strong>
        <p>Program started <b>{{ p.started }}</b></p>
        <p>Grants / new loans <b>{{ money(p.grantUsd) }} / {{ money(p.disbursedUsd) }}</b></p>
        <p>Outstanding principal <b>{{ money(p.outstandingUsd) }}</b></p>
        <p>Principal repaid / interest <b>{{ money(p.principalUsd) }} / {{ money(p.interestUsd) }}</b></p>
        <p>Months in arrears <b>{{ p.arrears }}</b></p>
      </article>
    </details>
    <details>
      <summary>Reputation and political memory</summary>
      <button class="overview-link" @click="emit('select','diplomacy')">Open diplomacy</button>
      <p>International reputation <b>{{ num(report.reputation) }} / 100</b></p>
      <p>Memory of crises <b>{{ pct(report.crisisMemory) }}</b></p>
      <article v-for="bloc in country.blocs" :key="bloc.id">
        <strong>{{ bloc.name ?? bloc.id }}</strong>
        <p v-if="bloc.dissolved">Dissolved on {{ bloc.dissolved }}</p>
        <p v-else-if="bloc.former.includes(country.id)">Former member</p>
        <template v-else>
          <p>Current members <b>{{ bloc.members.length }}</b></p>
          <p>Bloc cohesion <b>{{ num(bloc.cohesion) }} / 100</b></p>
        </template>
      </article>
    </details>
  </section>
</template>

<style scoped>
.development {font-variant-numeric:tabular-nums;overflow-wrap:anywhere}
.stats {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:7px;margin:12px 0}
.stats div,article {padding:10px;background:var(--raised);border-radius:8px;font-size:.92em}
.stats strong {display:block;font-size:1.28em;color:var(--mint);margin-top:5px}
details {border-top:1px solid var(--line);padding:10px 0}
details details {margin:4px 0 0 8px}
summary {cursor:pointer;font-weight:600;line-height:1.5}
details details summary,article strong {color:var(--mint)}
article {margin-top:7px}
p {display:flex;flex-wrap:wrap;justify-content:space-between;gap:4px;margin:8px 0}
.note {color:var(--muted);font-size:.87em}
</style>
