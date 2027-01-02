<script setup lang="ts">
import { computed, ref } from 'vue'
import { t } from '../observer/locale'
import { dated, decimal, place, ratio, tx } from './catalog'
import { decision } from './campaign'
import RegionInset from './RegionInset.vue'
import type { CampaignLimits, CampaignRecord, StaffReport } from './model'

const props = defineProps<{ report: StaffReport; review: CampaignRecord; limits?: CampaignLimits | null }>()
const emit = defineEmits<{ locate: [id: string] }>()
const now = computed(() => props.review.current)
const selected = ref('')
const fronts = computed(() => props.report.fronts ?? [])
const focus = computed(() => fronts.value.find(f => f.id === selected.value) ?? fronts.value[0])
const layer = ref<'delivery'|'cohesion'|'ammunition'|'wear'>('delivery')
const layers = computed(() => ({
  delivery: tx('Supply', 'Zásobování'), cohesion: tx('Cohesion', 'Soudržnost'),
  ammunition: tx('Ammunition', 'Munice'), wear: tx('Wear', 'Opotřebení')
}))
const shading = computed(() => {
  const values = new Map<string, number>()
  for (const front of fronts.value) {
    const score = layer.value === 'wear' ? 1 - front.wear : front[layer.value]
    values.set(front.regionId, Math.min(score, values.get(front.regionId) ?? 1))
  }
  return new Map([...values].map(([region, score]) =>
    [region, score < .35 ? '#cd7650' : score < .65 ? '#dcb75d' : '#52a69e']))
})
const obstacle = computed(() => {
  const f = focus.value
  if (!f) return tx('No ground force in contact', 'Bez hlášeného pozemního nasazení')
  if (f.withdrawal) return t(f.withdrawal)
  if (f.isolation || !f.routes) return tx('No open route', 'Bez průchodné trasy')
  if (now.value.action !== 'normal') return decision(now.value.reason)
  if (f.delivery < .5 || f.ammunition < .25) return tx('Supply shortage', 'Nedostatek zásob')
  if (f.failures > 1) return tx('Repeated failed advances', 'Opakované neúspěšné útoky')
  if (f.fatigue > .7 || f.cohesion < .4) return tx('Units need relief', 'Jednotky potřebují vystřídat')
  return t(f.phase)
})
const measures = computed(() => ({
  committed: tx('Deployed', 'Nasazeno'), engaged: tx('Engaged', 'V boji'), supply: tx('Supply %', 'Zásobování %'),
  readiness: tx('Readiness %', 'Připravenost %'), equipment: tx('Equipment %', 'Technika %'),
  losses: tx('Reported deaths', 'Hlášení padlí'), progress: tx('Progress %', 'Splnění cíle %')
}))
const metric = ref<keyof typeof measures.value>('committed')
const samples = computed(() => [...props.review.history.filter(s => s.on < now.value.on), now.value])
const series = computed(() => {
  const data = samples.value
  const top = Math.max(1, ...data.map(r => r[metric.value]))
  const start = Date.parse(data[0]!.on)
  const span = Math.max(1, Date.parse(now.value.on) - start)
  return data.map(r => ({ x: 4 + 292 * (Date.parse(r.on) - start) / span,
    y: 66 - r[metric.value] * 60 / top, on: r.on, value: r[metric.value] }))
})
const cost = computed(() => props.report.annualOutput ? 100 * now.value.costUsd / props.report.annualOutput : null)
const rows = computed(() => [
  [tx('Military deaths', 'Padlí'), now.value.losses, props.limits?.military],
  [tx('Civilian deaths', 'Civilní oběti'), props.report.civilDeaths, props.limits?.civilian],
  [tx('Cost / entry GDP (%)', 'Výdaje / výchozí HDP (%)'), cost.value, props.limits?.outputPercent],
  [tx('Deployed / starting force', 'Nasazení / výchozí síla'), now.value.committed, props.report.personnel]
] as const)
</script>

<template>
  <details class="war-room">
    <summary>{{ tx('Operations room', 'Válečný štáb') }} · {{ dated(now.on) }} · {{ decision(now.action) }}</summary>
    <p v-if="now.action !== 'normal'" role="status">{{ decision(now.reason) }}
      <template v-if="review.clearSince"> · {{ tx('Condition cleared', 'Příčina pominula') }} {{ dated(review.clearSince) }}</template>
    </p>
    <div class="numbers">
      <span>{{ tx('Deployed', 'Nasazeno') }}<b>{{ decimal(now.committed) }}</b></span>
      <span>{{ tx('Engaged', 'V boji') }}<b>{{ decimal(now.engaged) }}</b></span>
      <span>{{ tx('Incoming', 'Na cestě') }}<b>{{ decimal(now.relief) }}</b></span>
      <span>{{ tx('Isolated fronts', 'Odříznuté fronty') }}<b>{{ now.isolated }} / {{ now.fronts }}</b></span>
    </div>
    <p v-if="report.secondaryAim">{{ t(report.secondaryAim) }} · {{ now.secondary }} %</p>
    <p v-if="review.stalledSince && review.stalledSince < now.on">{{ tx('No progress since', 'Bez postupu od') }} {{ dated(review.stalledSince) }}</p>
    <details>
      <summary>{{ tx('Fronts and equipment', 'Fronty a technika') }} · {{ fronts.length }}</summary>
      <template v-if="focus">
        <label>{{ tx('Layer', 'Vrstva') }}
          <select v-model="layer"><option v-for="(label,id) in layers" :key="id" :value="id">{{ label }}</option></select>
        </label>
        <div class="fronts">
          <button
            v-for="f in fronts" :key="f.id" type="button" class="state-text"
            :aria-pressed="focus.id === f.id" @click="selected = f.id"
          >
            {{ place(f.regionId) }} · {{ ratio(f[layer]) }}
          </button>
        </div>
        <RegionInset
          :country="focus.administrator" :region="focus.regionId" :available="new Set(fronts.map(f => f.regionId))"
          :shading="shading" :caption="layers[layer]" @pick="emit('locate',$event)"
        />
        <small class="scale">{{ tx('Critical · strained · stable', 'Kritické · oslabené · stabilní') }}</small>
        <button class="state-text" type="button" @click="emit('locate', focus.regionId)">{{ tx('Locate', 'Ukázat na mapě') }} · {{ place(focus.regionId) }}</button>
        <p>{{ decimal(focus.present) }} + {{ decimal(focus.incoming) }} · {{ focus.lineDays }} {{ tx('days on line', 'dní na linii') }}</p>
        <div class="numbers">
          <span v-for="(label,id) in layers" :key="id">{{ label }}<b>{{ ratio(focus[id]) }}</b></span>
          <span>{{ tx('Fatigue', 'Únava') }}<b>{{ ratio(focus.fatigue) }}</b></span>
          <span>{{ tx('Long-term stress', 'Dlouhodobá zátěž') }}<b>{{ ratio(focus.trauma) }}</b></span>
        </div>
        <details v-if="focus.condition?.length">
          <summary>{{ tx('Equipment ready / assigned', 'Provozuschopná / přidělená technika') }}</summary>
          <p v-for="lot in focus.condition" :key="lot.role">{{ t(lot.role) }} · {{ lot.ready }} / {{ lot.assigned }}
            <small>{{ tx('In transit', 'Na cestě') }} {{ lot.transit }} · {{ tx('Unserviceable', 'Mimo provoz') }} {{ lot.unserviceable }}</small>
          </p>
        </details>
      </template>
      <p>{{ tx('Operational status', 'Stav operace') }} · {{ obstacle }}</p>
    </details>
    <details>
      <summary>{{ tx('Trend and limits', 'Vývoj a meze') }}</summary>
      <div v-for="[label,value,limit] in rows" :key="label" class="ledger">
        <span>{{ label }}</span><b>{{ value == null ? '—' : decimal(value) }}{{ limit ? ' / ' + decimal(limit) : '' }}</b>
      </div>
      <label>{{ tx('History', 'Historie') }}
        <select v-model="metric"><option v-for="(label,id) in measures" :key="id" :value="id">{{ label }}</option></select>
      </label>
      <svg v-if="series.length > 1" viewBox="0 0 300 70" role="img" :aria-label="measures[metric]">
        <path d="M4 66H296 M4 36H296 M4 6H296" fill="none" stroke="currentColor" opacity=".18" />
        <polyline :points="series.map(p => [p.x,p.y].join(',')).join(' ')" fill="none" stroke="currentColor" stroke-width="1.7" />
        <circle v-for="p in series" :key="p.on" :cx="p.x" :cy="p.y" r="2" fill="currentColor">
          <title>{{ dated(p.on) }} · {{ decimal(p.value) }}</title>
        </circle>
      </svg>
      <div class="ledger">
        <span v-if="series.length > 1">{{ dated(series[0]!.on) }} · {{ decimal(series[0]!.value) }}</span>
        <b>{{ dated(now.on) }} · {{ decimal(now[metric]) }}</b>
      </div>
    </details>
    <details v-if="report.assistance?.length">
      <summary>{{ tx('Military assistance', 'Vojenská pomoc') }} · {{ report.assistance.length }}</summary>
      <p v-for="(mission,i) in report.assistance" :key="i">{{ place(mission.donor) }} ·
        {{ mission.delivered ? tx('Delivered', 'Doručeno') : tx('In transit', 'Na cestě') }}
        · {{ mission.usable }} / {{ mission.kits }} {{ tx('usable kits', 'použitelných sad') }}
        · {{ mission.volunteers }} {{ tx('volunteers', 'dobrovolníků') }}
        <small v-if="mission.defenceOnly">{{ tx('Defensive use only', 'Pouze na obranu') }}</small>
      </p>
    </details>
    <details>
      <summary>{{ tx('Reliability and decisions', 'Spolehlivost a rozhodnutí') }}</summary>
      <p>{{ tx('Confirmed deaths', 'Potvrzení padlí') }} {{ decimal(report.publicDeaths ?? report.confirmed) }}
        · {{ tx('Headquarters report', 'Hlášení štábu') }} {{ decimal(now.losses) }}</p>
      <p v-if="report.assessment">{{ tx('Wounded', 'Ranění') }} {{ decimal(report.wounded ?? 0) }}
        · {{ tx('Died of wounds', 'Zemřelí na následky zranění') }} {{ decimal(report.diedOfWounds ?? 0) }}</p>
      <p v-if="now.lastContact">{{ tx('Reported enemy strength', 'Hlášená síla protivníka') }} {{ decimal(now.enemyReported) }}
        · {{ dated(now.lastContact) }} · {{ tx('Confidence', 'Důvěra') }} {{ now.confidence }} %</p>
      <p v-else>{{ tx('No current contact report', 'Chybí aktuální hlášení o protivníkovi') }}</p>
      <p>{{ tx('Conflicting reports', 'Rozporná hlášení') }} {{ now.discrepancies }}
        · {{ tx('Last confirmation', 'Poslední potvrzení') }} {{ dated(report.confirmedOn) }}
        <template v-if="now.correction"> · {{ tx('Change after checks', 'Změna po kontrole') }} {{ decimal(now.correction) }}</template>
      </p>
      <p>{{ tx('Public support', 'Podpora') }} {{ decimal(report.support ?? 0) }} % ·
        {{ tx('Exhaustion', 'Vyčerpání') }} {{ decimal(report.exhaustion ?? 0) }} %</p>
      <ol>
        <li v-for="(d,i) in [...review.decisions].reverse()" :key="i">
          <time>{{ dated(d.on) }}</time> · {{ decision(d.decision) }}<template v-if="d.decision !== d.basis"> · {{ decision(d.basis) }}</template>
          <button v-if="d.theatre" class="state-text" type="button" @click="emit('locate',d.theatre)">{{ place(d.theatre) }}</button>
        </li>
      </ol>
    </details>
  </details>
</template>

<style scoped>
.war-room { font-variant-numeric: tabular-nums; min-width: 0; overflow-wrap: anywhere; }
summary { cursor: pointer; font-weight: 600; padding-block: .45rem; }
details details { border-top: 1px solid #87978b60; margin-block: .45rem; }
.numbers { display: grid; grid-template-columns: repeat(auto-fit,minmax(min(100%,7.5rem),1fr)); gap: .55rem; margin-block: .55rem; }
.numbers b, small { display: block; }
.ledger, .fronts, label { display: flex; flex-wrap: wrap; align-items: baseline; gap: .35rem; justify-content: space-between; margin-block: .5rem; }
.fronts { justify-content: flex-start; }
.fronts [aria-pressed=true] { text-decoration: underline; font-weight: bold; }
select { min-width: 0; max-width: 100%; }
.scale { margin-block: .4rem; width: fit-content; padding-top: .2rem; }
.scale::before { content: ''; display: block; height: .3rem; background: linear-gradient(to right,#cd7650 33%,#dcb75d 33% 66%,#52a69e 66%); }
svg { width: 100%; display: block; }
ol { list-style: none; border-inline-start: 1px solid #87978b80; margin: .4rem; padding-inline-start: 1rem; }
li { padding-block: .18rem; }
</style>
