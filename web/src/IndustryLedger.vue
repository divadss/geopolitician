<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'

import { computed } from 'vue'
import { copy } from './folio'
import { numberFormat, dateFormat } from './format'
import { fieldEquipmentName } from './equipment'
import { t } from './observer/locale'
import type { ArmamentPlan, NuclearAffairs } from './api'

const props = defineProps<{
  plan?: ArmamentPlan
  programme?: NuclearAffairs['position']['programme']
  location: (id:string) => string
  money: (x:number) => string
}>()
const last = computed(() => props.plan?.history.at(-1))
const peak = computed(() => Math.max(1,...(props.plan?.history.map(r=>r.delivered) ?? [])))
const count = numberFormat({maximumFractionDigits:0})
const ratio = numberFormat({style:'percent',maximumFractionDigits:1})
const date = dateFormat({month:'short',year:'numeric'})
function label(key:string) {
  const values:Record<string,string> = {
    Land:copy('Armour','Obrněná technika'), Guns:copy('Artillery','Dělostřelectvo'),
    Air:copy('Aircraft','Letectvo'), Naval:copy('Shipyards','Loděnice'), Systems:copy('Drones','Drony'),
    AirMissiles:copy('Air and interceptor missiles','Letecké a protiletadlové střely'),
    NavalMissiles:copy('Naval missiles','Námořní střely'), LandMissiles:copy('Land missiles','Pozemní střely'),
    Domestic:copy('Domestic','Domácí'), Import:copy('Import','Dovoz'), License:copy('Under licence','V licenci'),
    Cabinet:copy('Government order','Vládní zakázka'), Programme:copy('Programme in progress','Program probíhá'),
    Inputs:copy('Insufficient materials or capacity','Chybí materiál nebo odborné kapacity'),
    Renewal:copy('Renewal','Obnova'), Suspended:copy('Suspended','Pozastaveno'), Treaty:copy('Treaty restriction','Omezení dohodou'),
    Established:copy('Established','Zavedení do služby'), Reduction:copy('Reduction','Snižování'),
    automatic:copy('Government discretion','Rozhoduje vláda'), strategic:copy('Development','Rozvoj'),
    freeze:copy('Freeze','Pozastavení'), reduce:copy('Reduce stocks','Snížit zásoby'),
    Expansion:copy('Expansion','Rozšiřování'), Disarmed:copy('Disarmed','Odzbrojeno'), Review:copy('Under review','Přezkum')
  }
  return values[key] ?? t(key)
}
</script>

<template>
  <section class="works">
    <details v-if="plan && last">
      <summary>{{ copy('Production and deliveries','Výroba a dodávky') }} · {{ date.format(new Date(last.on)) }}</summary>
      <Signals
        :title="copy('Equipment in units','Počty kusů techniky')" :format="count.format"
        :rows="[{name:copy('Manufactured','Vyrobeno'),value:last.built},{name:copy('Delivered','Dodáno'),value:last.delivered},{name:copy('Replaced losses','Náhrada ztrát'),value:plan.receipts.filter(r=>r.on.slice(0,7)===last!.on.slice(0,7)).reduce((n,r)=>n+r.restored,0)},{name:copy('Retired','Vyřazeno'),value:last.retired}]"
      />
      <dl>
        <div><dt>{{ copy('Completed here / exported','Dokončeno v zemi / vyvezeno') }}</dt><dd>{{ count.format(last.built) }} / {{ count.format(last.exported) }}</dd></div>
        <div><dt>{{ copy('Received / imported','Převzato / dovezeno') }}</dt><dd>{{ count.format(last.delivered) }} / {{ count.format(last.imported) }}</dd></div>
        <div v-if="last.writtenOff"><dt>{{ copy('Undeliverable shipments, units','Nedoručitelné zásilky v kusech') }}</dt><dd>{{ count.format(last.writtenOff) }}</dd></div>
        <div v-if="plan.newSites"><dt>{{ copy('New plants to date','Nové závody celkem') }}</dt><dd>{{ count.format(plan.newSites) }}</dd></div>
        <div><dt>{{ copy('Retired','Vyřazeno') }}</dt><dd>{{ count.format(last.retired) }}</dd></div>
        <div><dt>{{ copy('Conventional missiles produced','Vyrobené konvenční střely') }}</dt><dd>{{ count.format(last.missiles) }}</dd></div>
        <div><dt>{{ copy('Drones produced / held','Drony vyrobené / ve skladu') }}</dt><dd>{{ count.format(last.drones) }} / {{ count.format(plan.drones) }}</dd></div>
      </dl>
      <details>
        <summary>{{ copy('Manufacturing contracts','Výrobní zakázky') }} · {{ plan.orders.length }}</summary>
        <article v-for="(o,i) of plan.orders" :key="i">
          <b>{{ count.format(o.quantity) }} × {{ t(fieldEquipmentName(o.type)) }}</b>
          <small>{{ label(o.mode) }} · {{ location(o.supplier) }} · {{ location(o.plant) }}</small>
          <small>{{ copy('Technology','Technologie') }} {{ o.grade }}/100 · {{ copy('Production stages completed','Dokončené výrobní etapy') }} {{ o.stages }}</small>
          <progress :value="o.paid" :max="o.price" :aria-label="copy('Paid','Uhrazeno')" />
          <small>{{ copy('Paid','Uhrazeno') }} {{ ratio.format(o.paid/o.price) }} ·
            {{ o.held ? copy('Suspended','Pozastaveno') : o.inTransit ? copy('In transit','Na cestě') : copy('In production','Ve výrobě') }}</small>
        </article>
      </details>
      <details>
        <summary>{{ copy('Workshops and capacity','Provozy a kapacita') }} · {{ plan.lines.length }}</summary>
        <small>{{ copy('Monthly line use in USD millions · inputs supplied','Využití měsíční kapacity v mil. USD · pokrytí vstupů') }}</small>
        <article v-for="line of plan.lines" :key="line.region+line.family">
          <b>{{ location(line.region) }} · {{ label(line.family) }}</b>
          <progress :value="line.used" :max="line.capacity" :aria-label="label(line.family)" />
          <small>{{ line.used.toFixed(2) }} / {{ line.capacity.toFixed(2) }} · {{ ratio.format(line.inputs) }}</small>
        </article>
      </details>
      <details>
        <summary>{{ copy('Equipment received by month','Převzatá technika po měsících') }}</summary>
        <div v-for="r of [...plan.history].reverse()" :key="r.on" class="flow">
          <time>{{ date.format(new Date(r.on)) }}</time>
          <span><i :style="{width:(100*r.delivered/peak)+'%'}" /></span>
          <b>{{ count.format(r.delivered) }}</b>
        </div>
      </details>
      <details v-if="plan.receipts.length">
        <summary>{{ copy('Latest deliveries','Poslední dodávky') }}</summary>
        <article v-for="(r,i) of [...plan.receipts].reverse()" :key="i">
          <b>{{ date.format(new Date(r.on)) }} · {{ count.format(r.quantity) }} × {{ t(fieldEquipmentName(r.type)) }}</b>
          <small>{{ label(r.mode) }} · {{ location(r.supplier) }} · {{ location(r.plant) }} · {{ copy('Technology','Technologie') }} {{ r.grade }}/100</small>
          <small v-if="r.restored">{{ copy('Replaced losses','Náhrada ztrát') }} · {{ count.format(r.restored) }}</small>
        </article>
      </details>
    </details>
    <details v-if="programme">
      <summary>{{ copy('Strategic programme','Strategický program') }} · {{ label(programme.status) }}</summary>
      <dl>
        <div><dt>{{ copy('Policy','Politika vlády') }}</dt><dd>{{ label(programme.policy) }}</dd></div>
        <div><dt>{{ copy('Operating funds used','Čerpání provozních prostředků') }}</dt><dd>{{ money(programme.spending) }}</dd></div>
        <div v-if="programme.requiredMonths && ['Programme','Inputs'].includes(programme.status)"><dt>{{ copy('Funded months','Financované měsíce') }}</dt><dd>{{ programme.fundedMonths }} / {{ programme.requiredMonths }}</dd></div>
        <div v-if="programme.materialAccess != null"><dt>{{ copy('Material supply','Dostupnost materiálu') }}</dt><dd>{{ ratio.format(programme.materialAccess) }}</dd></div>
        <div v-if="programme.scrutiny"><dt>{{ copy('International scrutiny','Mezinárodní dohled') }}</dt><dd>{{ ratio.format(programme.scrutiny) }}</dd></div>
        <div v-if="programme.withdrawn"><dt>{{ copy('Programme reductions','Vyřazeno v rámci programu') }}</dt><dd>{{ count.format(programme.withdrawn) }}</dd></div>
        <div><dt>{{ copy('International pressure','Mezinárodní tlak') }}</dt><dd>{{ ratio.format(programme.pressure) }}</dd></div>
        <div><dt>{{ copy('Replaced / added since opening','Obnoveno / přidáno od začátku') }}</dt><dd>{{ count.format(programme.renewed) }} / {{ count.format(programme.added) }}</dd></div>
      </dl>
    </details>
  </section>
</template>

<style scoped>
.works { font-variant-numeric:tabular-nums; min-width:0 }
.works dl > div { display:flex; flex-wrap:wrap; gap:4px 12px; align-items:baseline; justify-content:space-between }
.works dd { margin:0; text-align:end }
.works article { display:grid; gap:4px; padding:9px 0; border-top:1px solid var(--line); overflow-wrap:anywhere }
.works progress { width:100%; height:7px; accent-color:var(--mint) }
.works small { color:var(--muted) }
.works .flow { display:grid; grid-template-columns:6.5em 1fr 4em; gap:8px; align-items:center; font-size:var(--caption); padding:3px 0 }
.flow span { background:var(--raised) }
.flow i { display:block; height:7px; background:var(--mint) }
.flow b { text-align:end }
</style>
