<script setup lang="ts">
import { numberFormat } from './format'
import { localPlace, localRegion } from './observer/place-names'
import CreditButton from './CreditButton.vue'
import { computed, ref } from 'vue'
import type { Country, Region, RegionalTransport } from './api'
import { formatMoney } from './money'
import { compact } from './observer/preferences'
import { t } from './observer/locale'

const props = withDefaults(defineProps<{ country: Country; region?: Region; freight?: boolean }>(), { region: undefined, freight: undefined })
defineEmits<{ freight: [] }>()
const focus = ref('')
const transportMetrics = { motorwayAccess: 'roadAccess', motorwayQuality: 'road', railAccess: 'railAccess', railQuality: 'rail' } as const
const regions = computed(() => (props.region ? [props.region] : props.country.regions)
  .flatMap(r => r.transport ? [{ id:r.id, name:localRegion(r), weight:r.presentPopulation, data:r.transport }] : []))
const rows = computed(() => regions.value.filter(r => !focus.value || r.id === focus.value))
const scores = {
  motorwayAccess: 'Motorway coverage', motorwayQuality: 'Motorway quality',
  railAccess: 'Rail coverage', railQuality: 'Rail quality',
}
const causes = { drought:'Low water', flood:'Flooding', ice:'Ice', closed:'No open route', damage:'Damaged waterway', blockade:'River blockade' }
const average = (key:keyof typeof scores | 'carsPerThousand') =>
  rows.value.reduce((sum,r) => sum + r.weight*r.data[key],0) /
  Math.max(1,rows.value.reduce((sum,r) => sum + r.weight,0))
type Activity = NonNullable<RegionalTransport['activity']>
const volume = (key:'carKm' | 'roadTonneKm' | 'railTonneKm' | 'riverTonneKm' | 'fuelLitres') =>
  rows.value.reduce((sum,r) => sum + (r.data.activity?.[key] ?? 0),0)
const month = computed(() => rows.value[0]?.data.activity?.month)
const rivers = computed(() => rows.value.filter(r => r.data.river))
const works = computed(() => rows.value.flatMap(r => r.data.project ? [{name:r.name, id:r.id, ...r.data.project}] : []))
const number = numberFormat({ maximumFractionDigits: 1 }).format
const percent = (v:number) => number(100*v)+'%'
const money = (v:number) => formatMoney(v,'USD',1)
const condition = (a:Activity) => a.restriction ? causes[a.restriction] : 'Open to navigation'
</script>

<template>
  <section class="mobility" aria-label="Regional transport">
    <button v-if="freight != null" class="text-button" :aria-pressed="freight" @click="$emit('freight')">
      {{ t(freight ? 'Hide supply chains' : 'Show supply chains on map') }}
    </button>
    <label v-if="regions.length > 1" class="territory-picker">
      Compare transport in
      <select v-model="focus">
        <option value="">All regions</option>
        <option v-for="r in regions" :key="r.id" :value="r.id">{{ r.name }}</option>
      </select>
    </label>
    <p v-if="!rows.length" class="scope-note">No transport data for this territory.</p>
    <p v-else class="hint">Scores out of 100. National averages are weighted by population.</p>
    <div v-for="(label,key) in scores" :key="key" class="score">
      <span>{{ label }}</span><strong>{{ number(average(key)) }}<CreditButton v-if="!focus" :metric="transportMetrics[key]" /></strong>
      <div class="track"><i :style="{width:average(key)+'%'}" /></div>
    </div>
    <div class="metric"><span>Cars per 1,000 residents</span><strong>{{ number(average('carsPerThousand')) }}<CreditButton v-if="!focus" metric="cars" /></strong></div>
    <template v-if="month">
      <h4>Monthly traffic · {{ month.slice(0,7) }}</h4>
      <div class="metric"><span>Fuel consumed</span><strong>{{ compact(volume('fuelLitres')) }} L</strong></div>
      <div class="metric"><span>Car travel</span><strong>{{ compact(volume('carKm')) }} km</strong></div>
      <div class="metric"><span>Road freight</span><strong>{{ compact(volume('roadTonneKm')) }} tkm</strong></div>
      <div class="metric"><span>Rail freight</span><strong>{{ compact(volume('railTonneKm')) }} tkm</strong></div>
      <div class="metric"><span>River freight</span><strong>{{ compact(volume('riverTonneKm')) }} tkm</strong></div>
      <p class="hint">One tonne-kilometre (tkm) means one tonne carried one kilometre.</p>
    </template>
    <p v-else class="hint">No settled month yet.</p>
    <details v-if="rivers.length" open>
      <summary>Inland waterways</summary>
      <article v-for="r in rivers" :key="r.id">
        <strong><template v-for="(water,index) in r.data.river?.split(' · ')" :key="water"><span v-if="index"> · </span><span>{{ water }}</span></template> · {{ r.name }}</strong>
        <template v-if="r.data.activity">
          <div class="metric">
            <span>{{ condition(r.data.activity) }}</span>
            <span>{{ percent(r.data.activity.navigability) }} · {{ compact(r.data.activity.riverTonneKm) }} tkm</span>
          </div>
          <template v-if="r.data.activity.waterway">
            <div class="metric"><span>Handled / capacity</span><span>{{ compact(r.data.activity.waterway.handledTonnes) }} / {{ compact(r.data.activity.waterway.capacityTonnes) }} t</span></div>
            <div v-if="r.data.activity.waterway.throughTonnes > 0" class="metric"><span>Transit cargo</span><span>{{ compact(r.data.activity.waterway.throughTonnes) }} t</span></div>
            <div v-if="r.data.activity.waterway.gateway" class="metric">
              <span>Sea gateway</span><span>{{ localPlace(r.data.activity.waterway.gateway) }}</span>
            </div>
            <div v-if="r.data.activity.waterway.locks" class="metric"><span>Sections with locks</span><span>{{ r.data.activity.waterway.locks }}</span></div>
            <div v-if="r.data.activity.waterway.damage > 0" class="metric"><span>Waterway damage</span><span>{{ percent(r.data.activity.waterway.damage) }}</span></div>
          </template>
          <div class="metric"><span>Local freight discount</span><span>{{ percent(r.data.activity.riverSaving) }}</span></div>
        </template>
      </article>
    </details>
    <details v-if="works.length" open>
      <summary>Infrastructure projects</summary>
      <article v-for="p in works" :key="p.id">
        <strong>{{ p.kind === 'cargoPort' ? 'Port expansion' : p.kind === 'waterway' ? 'Waterway improvements' : scores[p.kind] }} · {{ p.name }}</strong>
        <div class="metric">
          <span>{{ p.completedOn ? 'Completed' : p.lastSpendMillionsUsd > 0 ? 'Under construction' : 'Funding paused' }}</span>
          <span>{{ percent(p.spentMillionsUsd / p.costMillionsUsd) }}</span>
        </div>
        <div class="track"><i :style="{width:(100*p.spentMillionsUsd / p.costMillionsUsd)+'%'}" /></div>
        <div class="metric"><span>Started</span><span>{{ p.startedOn.slice(0,7) }}</span></div>
        <div class="metric"><span>Paid this month</span><span>{{ money(p.lastSpendMillionsUsd) }}</span></div>
        <div class="metric"><span>Paid / budget</span><span>{{ money(p.spentMillionsUsd) }} / {{ money(p.costMillionsUsd) }}</span></div>
      </article>
    </details>
  </section>
</template>

<style scoped>
.mobility {overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
.hint {color:var(--muted);font-size:.85em}
.score,.metric {display:grid;grid-template-columns: minmax(0,1fr) minmax(0,auto);gap:4px 12px;margin:9px 0}
.metric > :last-child,.score strong {text-align:right}
.track {background:var(--line);height:5px;border-radius:4px;overflow:hidden;grid-column:1/-1}
.track i {display:block;height:100%;background:var(--mint)}
.score:nth-of-type(n+3) i {background:var(--gold)}
h4,details {margin-top:16px}
summary {cursor:pointer;font-weight:600}
article {background:var(--raised);border:1px solid var(--line);border-radius:10px;padding:10px;margin-top:8px;font-size:.92em}
article strong {color:var(--mint)}
article .metric:last-child {margin-bottom:0}
select {max-width:100%}
</style>
