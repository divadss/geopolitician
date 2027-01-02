<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import SectorIcon from './visual/SectorIcon.vue'
import {ink} from './visual/ink'
import BalanceBars from './BalanceBars.vue'
import CreditButton from './CreditButton.vue'
import { computed } from 'vue'
import { copy } from './folio'
import { durationLabel, numberFormat, periodLabel } from './format'
import type { Country } from './api'
import { t } from './observer/locale'
import { indicators, type Indicator } from './rankings'
import Spark from './observer/AtlasSpark.vue'
const props = defineProps<{ energy:Country['energy'];region?:string;countryName:string;location:(id:string)=>string }>()
const carrier = defineModel<number | null>('carrier', { required: true })
defineEmits<{map:[Indicator]}>()
const p = computed(() => props.energy.physical)
const origin = computed(() => props.energy.origin!)
const nuclear = computed(() => p.value?.nuclear)
const safetyLabel = (key: string) => {
  const labels: Record<string, string> = {
    retired: copy('Retired', 'Vyřazeno'), normal: copy('Undamaged', 'Bez poškození'), minor: copy('Minor damage', 'Lehké poškození'),
    serious: copy('Major accident', 'Vážná havárie'), destroyed: copy('Destroyed', 'Zničeno'),
    inspection: copy('International inspection', 'Mezinárodní inspekce'),
    occupation: copy('Occupied', 'Okupace'), withdrawal: copy('Withdrawal', 'Stažení vojsk'),
    shutdown: copy('Precautionary shutdown', 'Preventivní odstávka'),
    damage: copy('Wartime damage', 'Válečné poškození'), accident: copy('Accident', 'Havárie')
  }
  return labels[key] ?? key
}
const nuclearFleet = computed(() => p.value?.plants[3])
const nuclearShortfall = computed(() => {
  const fleet = nuclearFleet.value
  return fleet ? Math.max(0, fleet.capacity - fleet.offline - fleet.output) : 0
})
const localStations = computed(() => nuclear.value?.stations.filter(s => !props.region || s.region === props.region) ?? [])
const grid = computed(() => p.value?.regions.find(r=>r.region === props.region))
const last = computed(() => p.value?.history.at(-1))
const mix = computed(() => p.value?.plants.map(x=>x.output) ?? origin.value.generation)
const total = computed(() => mix.value.reduce((sum,x)=>sum+x,0))
const sources = ['Coal','Natural gas','Oil and residual','Nuclear power','Hydropower','Wind','Solar','Other renewables']
const colors = computed(()=>sources.map((_,i)=>ink([11,2,1,4,0,7,3,5][i]!)))
const icons=['Coal','Gas','Oil','Nuclear','Hydro','Wind','Solar','Renewables']
const carriers = ['Crude oil','Natural gas','Coal','Refined products','Electricity']
const sectors = ['Industry','Agriculture','Transport','Households','Services']
const layers:Indicator[] = ['generation','powerPrice','unserved','independence','cleanPower','energyPoverty']
const intertie = computed(() => {
  if (!props.region) return null
  const site = p.value?.regions.find(r => r.tie && (r.region === props.region || r.tie.peer === props.region))
  return site?.tie ? { ...site.tie, other: site.region === props.region ? site.tie.peer : site.region } : null
})
const drivers = ['fuel','weather','currency','grid','regulation'] as const
const labels = ['Production and fuel','Weather','Currency','Grid and scarcity','Price relief']
const series = ['price','generation','demand'] as const
const deals = computed(() => [...(p.value?.purchases ?? []).map(f=>({f,id:f.supplier,sign:'←'})),
  ...(props.energy.sales ?? []).map(s=>({f:s.flow,id:s.buyer,sign:'→'}))]
  .filter(x=>carrier.value === null || carrier.value < 0 || x.f.carrier === carrier.value).sort((a,b)=>b.f.volume-a.f.volume))
const smallAmount = numberFormat({ maximumFractionDigits: 5 })
const amount = numberFormat({ maximumFractionDigits: 3 })
const tinyAmount = numberFormat({ maximumSignificantDigits: 2 })
const num = (x:number) => (x !== 0 && Math.abs(x) < .00001 ? tinyAmount : Math.abs(x) < .1 ? smallAmount : amount).format(x)
const pct = numberFormat({style:'percent', maximumFractionDigits:1}).format
const period = computed(() => last.value ? t('Closed month')+' · '+periodLabel(last.value.month) : t('Opening year 2000'))
</script>

<template>
  <section class="power" aria-label="Electricity and fuels">
    <div v-if="region && grid" class="local">
      <div class="line"><strong>{{ location(region) }}</strong><small>{{ period }}</small></div>
      <p>Electricity generation</p>
      <div class="total">{{ num(grid.generation) }} <small>TWh</small></div>
      <p>Net transfer · {{ num(grid.netIn) }} TWh</p>
      <p>Grid capacity · {{ num(grid.capacity) }} TWh<CreditButton metric="grid" /> · Electricity shortfall · {{ num(grid.unserved) }} TWh</p>
      <p>Electricity price · {{ num(grid.price) }}</p>
      <p v-for="(s,i) in localStations" :key="i">{{ s.name || t('Nuclear power') }} · {{ num(s.output) }} TWh
        <span v-if="s.safety && ['destroyed','retired'].includes(s.safety.condition)" class="alert">{{ safetyLabel(s.safety.condition) }}</span>
        <span v-else-if="s.recoveryMonths || s.safety?.shutdown" class="alert">{{ s.recoveryMonths ? copy('Emergency shutdown','Nouzové odstavení') : safetyLabel('shutdown') }}</span>
      </p>
      <template v-if="intertie && (intertie.capacityMw || intertie.buildingMw)">
        <p>{{ t('Grid connection') }} ↔ {{ location(intertie.other) }}
          <span v-if="intertie.capacityMw"> · {{ num(intertie.capacityMw) }} MW</span>
        </p>
        <p v-if="intertie.buildingMw">{{ t('Under construction') }} · +{{ num(intertie.buildingMw) }} MW
          · {{ t('Funded months') }} · {{ num(intertie.fundedMonths) }}
        </p>
      </template>
      <p v-if="p?.accident === region" class="alert">Industrial energy accident · {{ location(region) }}</p>
    </div>
    <component :is="region ? 'details' : 'div'">
      <summary v-if="region">{{ countryName }} · <span>National energy balance</span></summary>
      <div class="line"><strong>Electricity generation</strong><small>{{ period }}</small></div>
      <div class="total">{{ num(total) }} <small>TWh</small></div>
      <div v-if="total" class="mix">
        <i v-for="(value,i) in mix" :key="i" :title="t(sources[i]!)+' · '+num(value)+' TWh · '+pct(value/total)" :style="{width:100*value/total+'%', background:colors[i]}" />
      </div>
      <div class="key">
        <Signals
          v-if="total" kind="ring" :title="copy('Electricity mix','Skladba výroby elektřiny')" :format="v=>num(v)+' TWh'"
          :rows="mix.map((value,i)=>({name:sources[i]!,value,color:colors[i],icon:icons[i]})).filter(r=>r.value>0)"
        />
        <template v-for="(value,i) in mix" :key="i">
          <span v-if="value>0"><i :style="{background:colors[i]}" />{{ t(sources[i]!) }} · {{ pct(value/total) }}</span>
        </template>
      </div>
      <template v-if="p">
        <BalanceBars :rows="[['Electricity generation',total],['Delivered',p.used],['Imports',p.imports],['Exports',p.exports]]" unit="TWh" />
        <p v-if="p.accident" class="alert">Industrial energy accident · {{ location(p.accident) }}</p>
        <div class="figures">
          <div><small>Delivered</small><b>{{ num(p.used) }} TWh</b></div>
          <div><small>Electricity shortfall</small><b :class="{alert:p.unserved>.05*p.demand}">{{ p.demand ? pct(p.unserved/p.demand) : '—' }}</b></div>
          <div><small>Electricity price</small><b>{{ num(p.price) }} ×</b></div>
          <div><small>Energy independence</small><b>{{ pct(p.independence) }}</b></div>
        </div>
        <details>
          <summary>Demand and grid losses</summary>
          <template v-if="p.restrictions">
            <p class="alert">Load shedding stage · {{ p.restrictions.stage }}</p>
            <p>Industrial restrictions · {{ pct(p.restrictions.industry) }}</p>
            <p>Household restrictions · {{ pct(p.restrictions.households) }}</p>
            <p>Essential service restrictions · {{ pct(p.restrictions.essential) }}</p>
          </template>
          <p>Gross demand by sector · TWh</p>
          <div v-for="(v,i) in p.sectors" :key="i" class="line"><span>{{ t(sectors[i]!) }}</span><b>{{ num(v) }}</b></div>
          <p>Net demand · {{ num(p.demand) }} TWh</p>
          <p>Imports · {{ num(p.imports) }} TWh · Exports · {{ num(p.exports) }} TWh</p>
          <p>Losses · {{ num(p.lost) }} TWh · Curtailment · {{ num(p.spill) }} TWh</p>
          <p>Temperature anomaly · {{ num(p.temperatureAnomaly) }} °C · Runoff · {{ pct(p.runoff) }}</p>
          <article v-for="basin in p.basins" :key="basin.name">
            <strong>{{ basin.name }} · {{ t('Stored water') }} {{ num(basin.stored) }} TWh</strong>
            <p>{{ t('Inflow / release') }} · {{ num(basin.inflow) }} / {{ num(basin.release) }} TWh</p>
            <p>{{ t('Drought stress') }} · {{ pct(basin.drought) }}</p>
          </article>
          <article v-for="(s,i) in p.storage" :key="i">
            <strong>{{ i ? t('Batteries') : t('Pumped storage') }}</strong>
            <p>{{ num(s.closing) }} / {{ num(s.capacity) }} TWh · {{ pct(s.efficiency) }}</p>
            <small>Charge · {{ num(s.charge) }} TWh · Discharge · {{ num(s.discharge) }} TWh</small>
          </article>
        </details>
        <details>
          <summary>Fuel stocks and refining</summary>
          <Signals kind="tanks" :title="copy('Days of fuel in storage','Zásoby paliv ve dnech')" :rows="p.fuels.map((f,i)=>({name:carriers[i]!,value:f.reserveDays,detail:num(f.closing)+' TWh'}))" />
          <Signals
            :title="copy('Imports / demand','Dovoz vůči poptávce')" :limit="1" :format="pct"
            :rows="p.fuels.flatMap((f,i)=>f.demand>0?[{name:carriers[i]!,value:f.imports/f.demand}]:[])"
          />
          <article v-for="(f,i) in p.fuels" :key="i">
            <div class="line"><strong>{{ t(carriers[i]!) }}</strong><b>{{ num(f.reserveDays) }} {{ t('days') }}</b></div>
            <p>Production · {{ num(f.production) }} / {{ num(f.capacity) }} TWh<CreditButton v-if="i < 3 && f.capacity" :metric="i === 0 ? 'oilProduction' : i === 1 ? 'gasProduction' : 'coalProduction'" /></p>
            <p>Used · {{ num(f.used) }} / {{ num(f.demand) }} TWh</p>
            <p>Imports · {{ num(f.imports) }} TWh · Exports · {{ num(f.exports) }} TWh</p>
            <p>Stock · {{ num(f.opening) }} → {{ num(f.closing) }} TWh</p>
            <p v-if="f.inTransit">{{ t('In transit') }} · {{ num(f.inTransit) }} TWh</p>
            <p v-if="f.targetStock != null">{{ t('Stock target') }} · {{ num(f.targetStock) }} TWh · {{ t('Released from reserves') }} · {{ num(f.released ?? 0) }} TWh</p>
            <p v-if="f.deposit">Underground · {{ num(f.deposit) }} TWh · Discoveries · {{ num(f.discovery) }} TWh</p>
            <p v-if="f.wells">{{ t('Wells under construction') }} · {{ num(f.wells.capacity) }} {{ t('TWh per month') }} ·
              {{ t('Funded months') }} {{ num(f.wells.fundedMonths) }} / {{ f.wells.duration }}</p>
            <p v-else-if="i < 2 && f.deposit > 0 && !f.capacity" class="note">{{ t('Reserves without active wells') }}</p>
            <p v-if="i===0 && p.quota">Oil quota · {{ num(p.quota) }} TWh · Compliance · {{ pct(p.compliance) }}</p>
            <small v-if="energy.prices">World price index · {{ num(energy.prices[i]!) }}</small>
          </article>
        </details>
        <details>
          <summary>Energy trade and routes</summary>
          <Signals
            v-if="p.lines?.some(l=>l.carrier===4&&l.capacity)" :title="copy('Power line utilisation','Vytížení elektrického vedení')" :limit="1" :format="pct"
            :rows="p.lines!.filter(l=>l.carrier===4&&l.capacity).map(l=>({name:location(l.a)+' ↔ '+location(l.b),value:l.used/l.capacity,color:l.used/l.capacity>=.95?'var(--bad)':ink(0)}))"
          />
          <div v-if="p.trade" class="figures">
            <div><small>Energy purchases</small><b>{{ num(p.trade.purchasesUsd) }} M USD</b></div>
            <div><small>Energy sales</small><b>{{ num(p.trade.salesUsd) }} M USD</b></div>
            <div><small>Transit revenue</small><b>{{ num(p.trade.transitUsd) }} M USD</b></div>
            <div><small>Net energy trade</small><b :class="{alert:p.trade.netUsd<0}">{{ num(p.trade.netUsd) }} M USD</b></div>
          </div>
          <p v-if="p.trade">{{ t('Wholesale electricity') }} · {{ num(p.wholesalePrice ?? 1) }} × · {{ t('Local gas price') }} · {{ num(p.gasPrice ?? 1) }} ×</p>
          <label for="power-routes">Map energy flows</label>
          <select id="power-routes" v-model="carrier">
            <option :value="null">List only</option>
            <option :value="-1">All contracts</option>
            <option v-if="p.lines" :value="-2">{{ t('Network utilisation') }}</option>
            <option v-for="(name,i) in carriers" :key="name" :value="i">{{ t(name) }}</option>
          </select>
          <p v-if="carrier !== null" class="note">Map lines show schematic routes between countries.</p>
          <p>Supplier concentration · {{ pct(p.concentration) }}</p>
          <p v-if="p.atSea || p.lngSent">LNG · {{ num(p.atSea) }} TWh {{ t('in transit') }} · {{ num(p.lngSent) }} TWh {{ t('sent') }}</p>
          <p v-if="p.gasBuildMonths">{{ t('Gas expansion · funded months') }} · {{ num(p.gasBuildMonths) }} / 40</p>
          <p v-if="(p.lngImportCapacity ?? p.lngCapacity) || (p.lngExportCapacity ?? p.lngCapacity)">
            {{ t('LNG capacity in / out') }} · {{ num(p.lngImportCapacity ?? p.lngCapacity) }} / {{ num(p.lngExportCapacity ?? p.lngCapacity) }} {{ t('TWh per month') }}
          </p>
          <article v-if="p.terminal">
            <div class="line"><strong>{{ t(p.terminal.export ? 'LNG export terminal' : 'LNG import terminal') }}</strong>
              <span>{{ location(p.terminal.region) }}</span></div>
            <p>{{ t('Design capacity') }} · {{ num(p.terminal.capacity) }} {{ t('TWh per month') }}</p>
            <p>{{ t('Funded months') }} · {{ num(p.terminal.fundedMonths) }} / {{ p.terminal.duration }}</p>
          </article>
          <template v-if="carrier===-2">
            <p class="note">{{ t('Purple lines are under construction. Red lines are at least 90% in use.') }}</p>
            <p v-if="!p.lines?.length">No fixed connections</p>
            <article v-for="l in p.lines" :key="[l.carrier,l.a,l.b].join('/')">
              <div class="line"><strong>{{ location(l.a) }} ↔ {{ location(l.b) }}</strong><b>{{ l.capacity ? pct(l.used/l.capacity) : t('Under construction') }}</b></div>
              <meter v-if="l.capacity" min="0" max="1" :value="l.used/l.capacity" :aria-label="t(carriers[l.carrier]!)" />
              <p>{{ t(carriers[l.carrier]!) }}
                <span v-if="l.capacity"> · {{ num(l.used) }} / {{ num(l.capacity) }} TWh</span>
                <span v-else-if="l.pendingCapacity"> · {{ t('Design capacity') }} {{ num(l.pendingCapacity) }} {{ t('TWh per month') }}</span>
              </p>
              <small v-if="l.capacity && l.constructionMonths">Expansion in progress</small>
              <small v-if="l.constructionMonths">{{ t('Months of work remaining') }} · {{ num(l.constructionMonths) }}</small>
            </article>
          </template>
          <template v-else>
            <p v-if="!deals.length" class="note">No settled routes</p>
            <article v-for="({f,id,sign},i) in deals" :key="i">
              <div class="line"><strong>{{ sign }} {{ location(id) }}</strong><span>{{ t(carriers[f.carrier]!) }}</span></div>
              <p>{{ t(f.mode) }} {{ (f.via ?? (f.transit ? [f.transit] : [])).map(location).join(' → ') }} · {{ num(f.volume) }} / {{ num(f.capacity) }} TWh</p>
              <p v-if="f.invoiceUsd != null">{{ t('Invoice') }} · {{ num(f.invoiceUsd) }} M USD <span v-if="f.minimum"> · {{ t('Contract minimum') }} {{ num(f.minimum) }} TWh</span></p>
              <small>{{ f.contractMonths ? t('Contract') : t('Spot') }} · {{ num(f.price) }} × · {{ t('Fee index') }} +{{ num(f.fee) }}</small>
            </article>
          </template>
        </details>
        <details>
          <summary>Power plants and investment</summary>
          <p>{{ t('Power generation capacity') }} · {{ num(p.plants.reduce((sum, plant) => sum + plant.capacity, 0)) }} TWh<CreditButton metric="generation" /></p>
          <p>Investment · {{ num(p.investmentUsd) }} M USD · Jobs · {{ num(Math.round(p.jobs)) }}</p>
          <p>Efficiency index · {{ num(p.efficiency) }}<CreditButton metric="efficiency" /></p>
          <template v-for="(g,i) in p.plants" :key="i">
            <article v-if="g.capacity || g.building">
              <div class="line"><strong><SectorIcon :name="icons[i]!" /> {{ t(sources[i]!) }}</strong>{{ location(g.region) }}</div>
              <p>{{ num(g.output) }} / {{ num(g.capacity) }} TWh · {{ durationLabel(g.age,'year') }} · {{ num(g.cost) }} USD/MWh</p>
              <p v-if="g.maintenanceBacklog">Maintenance backlog · {{ pct(g.maintenanceBacklog) }}</p>
              <small>Offline · {{ num(g.offline) }} TWh · Retired · {{ num(g.retired) }} TWh</small>
              <p v-if="g.building">Under construction · {{ num(g.building) }} TWh · {{ durationLabel(g.progress,'month') }}</p>
            </article>
          </template>
        </details>
        <details v-if="nuclear">
          <summary>
            {{ copy('Nuclear power and fuel','Jaderná energie a palivo') }} · {{ nuclear.stations.filter(s => s.capacity > 0).length }}
            <span v-if="nuclear.emergencyUsd" class="alert"> · {{ copy('Emergency shutdown','Nouzové odstavení') }}</span>
            <span v-else-if="nuclearShortfall > 1e-8" class="alert"> · {{ copy('Fuel shortage','Nedostatek paliva') }}</span>
          </summary>
          <p v-if="nuclearShortfall > 1e-8" class="alert">{{ copy('Generation lost to fuel shortages','Nevyrobeno kvůli nedostatku paliva') }} · {{ num(nuclearShortfall) }} TWh</p>
          <p v-if="nuclearFleet?.building">{{ copy('Capacity under construction','Kapacita ve výstavbě') }} · {{ num(nuclearFleet.building) }} TWh</p>
          <div class="line"><span>{{ copy('Technical expertise','Technologická úroveň') }}</span><b>{{ pct(nuclear.expertise) }}</b></div>
          <div class="line"><span>{{ copy('Qualified staff','Odborné personální zajištění') }}</span><b>{{ pct(nuclear.staffing) }}</b></div>
          <template v-if="nuclear.stations.length || nuclear.legacyTonnes || nuclear.fuel.closing || nuclear.fuel.contract || nuclear.fuel.pending">
            <p v-if="nuclear.legacyTonnes">{{ copy('Long-term uranium stocks','Dlouhodobé zásoby uranu') }} · {{ num(nuclear.legacyTonnes) }} t</p>
            <p v-if="nuclear.releasedTonnes">{{ copy('Drawn from long-term stocks','Čerpání dlouhodobých zásob') }} · {{ num(nuclear.releasedTonnes) }} t</p>
            <p>{{ copy('Finished fuel in storage','Zásoba hotového paliva') }} · {{ num(nuclear.fuel.closing) }} TWh</p>
            <small>{{ copy('Fuel volumes in equivalent electricity output','Množství paliva v přepočtu na výrobu elektřiny') }}</small>
            <p>{{ copy('Processed / consumed','Zpracováno / spotřebováno') }} · {{ num(nuclear.fuel.processed) }} / {{ num(nuclear.fuel.used) }} TWh</p>
            <p>{{ copy('Imports / exports','Dovoz / vývoz') }} · {{ num(nuclear.fuel.imports) }} / {{ num(nuclear.fuel.exports) }} TWh</p>
            <p v-if="nuclear.fuel.salesUsd">{{ copy('Fuel service revenue','Příjem za zpracování paliva') }} · {{ num(nuclear.fuel.salesUsd) }} M USD</p>
            <p v-if="nuclear.fuel.feed">{{ copy('New material for processing','Nová surovina ke zpracování') }} · {{ num(nuclear.fuel.feed) }} TWh</p>
            <p v-if="nuclear.fuel.pending">{{ copy('Awaiting processing','Čeká na zpracování') }} · {{ num(nuclear.fuel.pending) }} TWh</p>
            <article v-if="nuclear.fuel.contract">
              <strong>{{ copy('Fuel supplier','Dodavatel paliva') }} · {{ location(nuclear.fuel.contract.supplier) }}</strong>
              <p>{{ copy('Delivered / contracted','Dodáno / sjednáno') }} · {{ num(nuclear.fuel.contract.delivered) }} / {{ num(nuclear.fuel.contract.volume) }} TWh</p>
              <p>{{ copy('Processing fees paid','Zaplaceno za zpracování') }} · {{ num(nuclear.fuel.contract.delivered * nuclear.fuel.contract.price) }} M USD</p>
              <small>{{ copy('Contract term remaining','Do konce smlouvy') }} · {{ durationLabel(nuclear.fuel.contract.remaining,'month') }}</small>
            </article>
          </template>
          <p v-if="nuclear.extensionUsd">{{ copy('Life extensions','Prodloužení životnosti') }} · {{ num(nuclear.extensionUsd) }} M USD</p>
          <p v-if="nuclear.decommissionUsd">{{ copy('Decommissioning','Vyřazení z provozu') }} · {{ num(nuclear.decommissionUsd) }} M USD</p>
          <p v-if="nuclear.emergencyUsd" class="alert">{{ copy('Emergency response','Řešení havárie') }} · {{ num(nuclear.emergencyUsd) }} M USD</p>
          <article v-for="(s,i) in nuclear.stations" :key="i">
            <div class="line"><strong>{{ s.name || t('Nuclear power') }}</strong>{{ location(s.region) }}</div>
            <p>{{ num(s.output) }} / {{ num(s.capacity) }} TWh · {{ durationLabel(s.age,'year') }}</p>
            <div v-if="s.safety" class="site">
              <strong v-if="s.safety.condition !== 'normal'" class="alert">{{ safetyLabel(s.safety.condition) }}</strong>
              <strong v-else-if="s.safety.shutdown" class="alert">{{ safetyLabel('shutdown') }}</strong>
              <p v-if="s.safety.release" class="alert">{{ copy('Radioactive release', 'Radioaktivní únik') }}</p>
              <p v-if="s.safety.controller">{{ safetyLabel('occupation') }} · {{ location(s.safety.controller) }}</p>
              <p v-if="s.safety.protectedZone">{{ copy('Safety zone in effect','Platí bezpečnostní pásmo') }}</p>
              <p v-if="s.evacuated">{{ copy('Shelter needed','Potřeba náhradního ubytování') }} · {{ num(s.evacuated) }}</p>
              <details>
                <summary>{{ copy('Safety and history', 'Bezpečnost a historie') }} · {{ copy('Generation', 'Generace') }} {{ s.safety.generation }}</summary>
                <div class="line"><span>{{ copy('Safety standards','Bezpečnostní standardy') }}</span><b>{{ pct(s.safety.standards) }}</b></div>
                <div class="line"><span>{{ copy('Staff available','Dostupnost personálu') }}</span><b>{{ pct(s.safety.staffing) }}</b></div>
                <div v-if="s.safety.warDamage" class="line"><span>{{ safetyLabel('damage') }}</span><b>{{ pct(s.safety.warDamage) }}</b></div>
                <p v-if="s.safety.inspected">{{ safetyLabel('inspection') }} · {{ periodLabel(s.safety.inspected) }}</p>
                <p v-for="h in [...s.safety.history].reverse()" :key="h.on">
                  {{ periodLabel(h.on) }} · {{ safetyLabel(h.kind) }}
                  <span v-if="h.release" class="alert"> · {{ copy('Radioactive release', 'Radioaktivní únik') }}</span>
                  <span v-if="h.controller"> · {{ location(h.controller) }}</span>
                  <span v-if="h.shelter"> · {{ copy('Shelter needed','Potřeba náhradního ubytování') }} {{ num(h.shelter) }}</span>
                </p>
              </details>
            </div>
            <small v-if="s.recoveryMonths" class="alert">{{ copy('Recovery work', 'Sanace') }} · {{ durationLabel(s.recoveryMonths,'month') }}</small>
            <small v-else-if="s.refuelling">{{ copy('Refuelling outage','Odstávka pro výměnu paliva') }}</small>
            <small v-else-if="s.life > 54">{{ copy('Extended service life','Prodloužená životnost') }}</small>
          </article>
        </details>
        <details v-if="last">
          <summary>Prices and history</summary>
          <p>Energy poverty · {{ pct(p.poverty) }} · Relief share · {{ pct(p.reliefShare) }}</p>
          <p>Retail price contributions · base 1</p>
          <div v-for="(key,i) in drivers" :key="key" class="line"><span>{{ t(labels[i]!) }}</span><b>{{ last[key]>0?'+':'' }}{{ num(last[key]) }}</b></div>
          <template v-if="p.history.length>1">
            <article v-for="(key,i) in series" :key="key">
              <strong>{{ t(['Electricity price','Generation','Net demand'][i]!) }}</strong>
              <Spark :label="key" :values="p.history.map(v=>v[key])" />
              <small class="line"><span>{{ periodLabel(p.history[0]!.month) }} · {{ num(p.history[0]![key]) }}</span><span>{{ periodLabel(last.month) }} · {{ num(last[key]) }}</span></small>
            </article>
          </template>
        </details>
        <details>
          <summary>Energy maps</summary>
          <div class="key"><button v-for="key in layers" :key="key" @click="$emit('map',key)">{{ t(indicators[key][0]) }}</button></div>
        </details>
      </template>
      <p v-else>Annual electricity demand · {{ num(origin.demand) }} TWh</p>
    </component>
  </section>
</template>

<style scoped>
.power{padding:14px;background:var(--raised);border:1px solid var(--line);border-radius:12px;overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
.power small,.note{color:var(--muted)}
.total{font-size:1.55rem;font-weight:650;margin-top:8px}
.mix,.key,.line{display:flex;align-items:center}
.line{justify-content:space-between;gap:8px;flex-wrap:wrap}
.mix{height:10px;border-radius:6px;overflow:hidden;margin:12px 0}
.mix i{height:100%}
.key{flex-wrap:wrap;gap:6px 12px;font-size:.81rem}
.key i{display:inline-block;width:8px;height:8px;border-radius:50%;margin-right:5px}
.figures{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(126px,100%),1fr));gap:7px;margin:12px 0}
.figures div,.local{background:var(--panel);padding:10px;border-radius:8px}
.local{margin-bottom:10px}
.figures b{display:block;margin-top:4px}
.power details,.power article{border-top:1px solid var(--line);padding:7px 0}
.power summary{cursor:pointer;font-weight:600;padding:5px 0}
.power p{font-size:.85rem;margin:7px 0}
.power meter{width:100%;accent-color:var(--mint)}
.power select{width:100%;margin:8px 0}
.power .site details{border:0;padding:0}
.power .site summary{font-size:.84rem;font-weight:500;color:var(--mint)}
.power .site details p{border-inline-start:2px solid var(--line);padding-inline-start:8px}
.power .alert{color:var(--gold)}
.power .spark{display:block;color:var(--mint);width:100%;height:50px;margin:6px 0}
</style>
