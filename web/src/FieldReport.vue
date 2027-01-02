<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import { copy } from './folio'
import InsetAtlas from './InsetAtlas.vue'
import FieldEquipment from './FieldEquipment.vue'
import { computed, ref, watch } from 'vue'
import { numberFormat } from './format'
import { t } from './observer/locale'
import type { BattleTimelineEntry, FieldForce, FieldFront } from './api'

const props = defineProps<{ line: FieldFront; a: string; b: string; history: BattleTimelineEntry[]; canLocate?: boolean }>()
defineEmits<{ locate: [] }>()
const active = computed(() => props.line.sectors.filter(s => s.hours))
const chosen = ref<number>()
const selected = computed(() => chosen.value === undefined ? undefined : props.line.sectors[chosen.value])
watch(() => props.line.sectors.length, () => { chosen.value = undefined })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const number = numberFormat({ maximumFractionDigits: 0 })
const trend = computed(() => props.history.filter(d => d.line?.on === d.date && d.date <= props.line.on).reverse())
const changes = computed(() => [1, 7, 30].flatMap(days => {
  const cutoff = Date.parse(props.line.on) - days * 86_400_000
  const prior = trend.value.find(d => Date.parse(d.date) === cutoff)?.line
  return prior ? [{ days, a: props.line.controlA - prior.controlA, b: props.line.controlB - prior.controlB }] : []
}))
const reversals = computed(() => {
  const events: { on: string; side: string; phase: string; pressure: string }[] = []
  let direction = 0
  for (let i = 1; i < trend.value.length; i++) {
    const current = trend.value[i]!.line!, prior = trend.value[i - 1]!.line!
    const change = current.controlA - prior.controlA
    if (Math.abs(change) < .001) continue
    if (direction && Math.sign(change) !== direction) {
      const side = change > 0 ? current.right : current.left
      const pressure = side.cutOffDays ? 'Cut off by land' : side.delivery < .2 ? 'Critical shortage' :
        side.rest ? 'Rotation' : side.fatigue > .7 ? 'Fatigue' : side.posture
      events.push({ on: current.on, side: change > 0 ? props.b : props.a, phase: current.phase, pressure: pressure ?? '' })
    }
    direction = Math.sign(change)
  }
  return events.slice(-3).reverse()
})
const pockets = computed(() => (['pocketA', 'pocketB'] as const).map(key => {
  const days = props.line.sectors.map(s => s[key] ?? 0)
  return { sectors: days.filter(d => d > 0).length, longest: Math.max(0, ...days) }
}))
const points = numberFormat({ maximumFractionDigits: 2, signDisplay: 'exceptZero' })
const groups: [string, [Exclude<keyof FieldForce, 'posture' | 'doctrine' | 'supplyRoute' | 'report'>, string, boolean?][]][] = [
  ['Ground forces', [['committed', 'Deployed personnel', true], ['engaged', 'Holding the line', true],
    ['experience', 'Experience'], ['fatigue', 'Fatigue'], ['stress', 'Stress'], ['rest', 'Rest days', true]]],
  ['Supply and care', [['delivery', 'Supply coverage'], ['routes', 'Land access routes', true],
    ['distance', 'Supply distance (km)', true], ['travelDays', 'Transit days', true], ['congestion', 'Supplies delayed by congestion'],
    ['cutOffDays', 'Days cut off by land', true], ['isolation', 'Days of critical shortage', true], ['ammunition', 'Ammunition'],
    ['fuel', 'Fuel'], ['parts', 'Spare parts'], ['aid', 'Medical access']]],
  ['Equipment and support', [['vehicles', 'Armoured vehicles', true], ['guns', 'Artillery', true],
    ['aircraft', 'Aircraft', true], ['ships', 'Ships', true], ['damage', 'Equipment damage'],
    ['repair', 'Repaired today'], ['air', 'Air support'], ['sea', 'Naval support'], ['recon', 'Reconnaissance'],
    ['nightShare', 'Night operations'], ['drones', 'Drone support'], ['jamming', 'Electronic jamming'],
    ['airDefenceSystems', 'Air defence systems', true], ['airDefence', 'Air defence ammunition'], ['escort', 'Convoy protection'], ['sorties', 'Support sorties', true]]],
]
</script>

<template>
  <section class="field-report">
    <h4>{{ t('Front line') }} · {{ t(line.phase) }} · {{ t(line.on) }}</h4>
    <div v-for="(force,i) of [line.left,line.right]" :key="i" class="panel-line">
      <b>{{ i?b:a }}</b>
      <span :class="{decline:force.delivery<.2}">{{ t('Supply coverage') }} · {{ percent.format(force.delivery) }}</span>
      <strong v-if="pockets[i]?.sectors" class="decline">{{ t('Encirclement') }} · {{ pockets[i]?.sectors }} / {{ line.sectors.length }}</strong>
      <span v-if="force.cutOffDays">{{ t('Days cut off by land') }} · {{ force.cutOffDays }}</span>
    </div>
    <div class="front-heading">
      <span>{{ t('Sectors in combat') }} <b>{{ active.length }} / {{ line.sectors.length }}</b></span>
      <button v-if="canLocate" class="locate-front" type="button" @click="$emit('locate')">{{ t('Show units on map') }}</button>
    </div>
    <div class="key"><span>A · {{ a }} {{ percent.format(line.controlA) }}</span>
      <span>{{ t('Disputed') }} {{ percent.format(line.disputed) }}</span>
      <span>B · {{ b }} {{ percent.format(line.controlB) }}</span></div>
    <div class="sectors" role="group" :aria-label="t('Front sectors')">
      <button
        v-for="(sector, i) of line.sectors" :key="i" type="button"
        :aria-pressed="chosen === i" :class="{ quiet: !sector.hours }"
        :aria-label="t('Front sector') + ' ' + (i + 1) + ' · ' + (sector.hours || 0) + ' h · ' + a + ' ' + (sector.engagedA || 0) + ' · ' + b + ' ' + (sector.engagedB || 0)"
        @click="chosen = i === chosen ? undefined : i"
      >
        <span>{{ i + 1 }}</span>
        <span class="holdings">
          <i :class="{ pocket: sector.pocketA }" :style="{ width: sector.a * 100 + '%' }" />
          <i :class="{ pocket: sector.pocketB }" :style="{ width: sector.b * 100 + '%' }" />
        </span>
        <b>{{ sector.hours ? sector.hours + ' h' : '–' }}</b>
      </button>
    </div>
    <p v-if="selected && chosen !== undefined" class="sector-info">
      {{ t('Front sector') }} {{ chosen + 1 }} · {{ selected.hours ? selected.hours + ' h' : t('No direct fighting') }}
      <br>{{ a }} <b>{{ number.format(selected.engagedA ?? 0) }}</b> · {{ b }} <b>{{ number.format(selected.engagedB ?? 0) }}</b>
      <br>{{ t('Fortifications') }} · {{ percent.format(selected.worksA) }} / {{ percent.format(selected.worksB) }}
    </p>
    <template v-for="(pocket, index) in pockets" :key="index">
      <p v-if="pocket.sectors" class="cut-off">
        {{ index ? b : a }} · {{ t('Encircled sectors') }} {{ number.format(pocket.sectors) }}
        · {{ t('Longest encirclement in days') }} {{ number.format(pocket.longest) }}
      </p>
    </template>
    <p>{{ t('Front width') }} {{ number.format(line.widthKm) }} km · {{ t('Intensity') }} {{ percent.format(line.intensity) }}</p>
    <div class="folio">
      <div class="line"><strong>{{ a }} · {{ number.format(line.left.committed) }}</strong><small>{{ t('Deployed personnel') }}</small><strong>{{ number.format(line.right.committed) }} · {{ b }}</strong></div>
      <span v-if="line.left.committed+line.right.committed>0" class="bar" style="background:#52799a"><i style="background:#b96043" :style="{width:100*line.left.committed/(line.left.committed+line.right.committed)+'%'}" /></span>
      <div class="line"><b>{{ percent.format(line.left.delivery) }}</b>{{ t('Supply coverage') }}<b>{{ percent.format(line.right.delivery) }}</b></div>
      <InsetAtlas v-if="line.left.supplyRoute?.length||line.right.supplyRoute?.length" wide :ids="[]" :routes="[line.left.supplyRoute??[],line.right.supplyRoute??[]]" :label="t('Supply coverage')" />
    </div>
    <details v-if="reversals.length" class="security-relation">
      <summary>{{ t('Recent reversals') }}</summary>
      <p v-for="item of reversals" :key="item.on">
        {{ item.on }} · {{ t(item.phase) }} · {{ t('Losing ground') }} {{ item.side }}
        <template v-if="item.pressure"> · {{ t(item.pressure) }}</template>
      </p>
    </details>
    <details class="security-relation">
      <summary>{{ t('Forces and logistics') }}</summary>
      <Signals
        v-for="(force,i) in [line.left,line.right]" :key="i" :title="(i?b:a)+' · '+t('Supply coverage')" :limit="1" :format="percent.format"
        :rows="[{name:'Supply coverage',value:force.delivery},{name:'Ammunition',value:force.ammunition},{name:'Fuel',value:force.fuel},{name:'Fatigue',value:force.fatigue,color:'var(--bad)'},{name:'Stress',value:force.stress,color:'var(--bad)'}]"
      />
      <table>
        <thead><tr><th>{{ t('Indicator') }}</th><th>A</th><th>B</th></tr></thead>
        <tbody>
          <tr v-if="line.left.doctrine || line.right.doctrine">
            <th scope="row">{{ t('Military doctrine') }}</th>
            <td v-for="(side, index) of [line.left, line.right]" :key="index">{{ side.doctrine ? t(side.doctrine) : '–' }}</td>
          </tr>
          <tr v-if="line.left.posture || line.right.posture">
            <th scope="row">{{ t('Operational posture') }}</th>
            <td v-for="(side, index) of [line.left, line.right]" :key="index">{{ side.posture ? t(side.posture) : '–' }}</td>
          </tr>
          <tr v-for="change in changes" :key="change.days">
            <th scope="row">{{ t('Change in points') }} · {{ change.days }} d</th>
            <td>{{ points.format(100 * change.a) }}</td><td>{{ points.format(100 * change.b) }}</td>
          </tr>
          <tr><th>{{ t('Population under control') }}</th><td>{{ percent.format(line.populationA) }}</td><td>{{ percent.format(line.populationB) }}</td></tr>
          <tr>
            <th>{{ t('In direct combat') }}</th>
            <td v-for="key in (['engagedA', 'engagedB'] as const)" :key="key">
              {{ number.format(active.reduce((sum, s) => sum + (s[key] ?? 0), 0)) }}
            </td>
          </tr>
          <tr><th>{{ t('Fortifications') }}</th>
            <td v-for="side in (['worksA', 'worksB'] as const)" :key="side">
              {{ percent.format(line.sectors.reduce((n, s) => n + s[side], 0) / line.sectors.length) }}
            </td></tr>
        </tbody>
        <tbody v-for="[title, rows] of groups" :key="title">
          <tr><th colspan="3">{{ t(title) }}</th></tr>
          <tr v-for="[id, label, count] of rows" :key="id">
            <th scope="row">{{ t(label) }}</th>
            <td v-for="(side, index) of [line.left, line.right]" :key="index">{{ (count ? number : percent).format(side[id] ?? 0) }}</td>
          </tr>
        </tbody>
      </table>
      <dl>
        <div><dt>{{ t('Civilian exposure') }}</dt><dd>{{ percent.format(line.civiliansAtRisk) }}</dd></div>
        <div><dt>{{ t('Local damage') }}</dt><dd>{{ percent.format(line.damage) }}</dd></div>
        <div><dt>{{ t('Mine hazard') }}</dt><dd>{{ percent.format(line.mines) }}</dd></div>
        <div><dt>{{ t('Weather suitability') }}</dt><dd>{{ percent.format(line.weather) }}</dd></div>
      </dl>
    </details>
    <FieldEquipment
      v-for="flank of (['left', 'right'] as const)" :key="flank"
      :line="line" :flank="flank" :label="flank === 'left' ? a : b" :history="trend"
    />
    <template v-if="trend.length > 1">
      <Signals
        kind="line" :title="copy('Territorial control','Kontrola území')+' · '+a" :format="percent.format"
        :rows="trend.map(d=>({name:d.date,value:d.line!.controlA,detail:b+' · '+percent.format(d.line!.controlB)}))"
      />
      <div class="trend" aria-hidden="true">
        <div v-for="day of trend" :key="day.date">
          <i :style="{ height: day.line!.controlA * 100 + '%' }" /><i :style="{ height: day.line!.controlB * 100 + '%' }" />
        </div>
      </div>
      <small>{{ t('Territorial control') }} · {{ trend[0]!.date }} – {{ line.on }}</small>
    </template>
  </section>
</template>

<style scoped>
.field-report { font-variant-numeric: tabular-nums; margin-block: 1rem; }
.key, .holdings, .trend div, .front-heading { display: flex; justify-content: space-between; }
.front-heading { align-items: center; gap: .3rem; margin-block: .4rem; flex-wrap: wrap; font-size: .85rem; }
.locate-front { font-size: inherit; padding: 5px 8px; }
.key { gap: .5rem; flex-wrap: wrap; font-size: .85rem; }
.holdings, .trend { background: repeating-linear-gradient(45deg, #85878955 0 2px, transparent 2px 5px); }
.holdings { height: 10px; }
.sectors, .trend { margin-block: .45rem; }
.sectors button { display: grid; width: 100%; padding: 1px 3px; min-height: 22px; grid-template-columns: 2ch 1fr 4ch;
  align-items: center; gap: 7px; color: var(--text); font-size: .76rem; background: transparent; border: 0; text-align: end; }
.sectors button:hover, .sectors button[aria-pressed=true] { background: var(--hover); }
.sectors b { color: var(--mint); }
.sectors .quiet b { color: var(--muted); }
.sector-info { padding: .5rem; border-inline-start: 2px solid var(--mint); font-size: .87rem; background: var(--raised); }
.sectors .pocket { background-image: repeating-linear-gradient(45deg, #0008 0 2px, transparent 2px 5px); }
.cut-off { font-weight: 600; font-size: .88rem; }
.trend { height: 46px; display: flex; gap: 1px; }
.trend div { flex-direction: column; flex: 1; }
i:first-child { background: #368baf; }
i:last-child { background: #c57742; }
.key span:first-child, .key span:last-child { border-bottom: 3px solid #368baf; }
.key span:last-child { border-color: #c57742; }
.field-report table { width: 100%; }
.field-report th { text-align: left; white-space: normal; }
.field-report td, thead th:not(:first-child) { text-align: right; }
th[scope] { font-weight: normal; }
</style>
