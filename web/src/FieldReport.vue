<script setup lang="ts">
import FieldEquipment from './FieldEquipment.vue'
import { computed } from 'vue'
import { numberFormat } from './format'
import { t } from './observer/locale'
import type { BattleTimelineEntry, FieldForce, FieldFront } from './api'

const props = defineProps<{ line: FieldFront; a: string; b: string; history: BattleTimelineEntry[] }>()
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
  ['Ground forces', [['committed', 'Deployed personnel', true], ['engaged', 'In contact', true],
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
    <h4>{{ t('Front line') }} · {{ t(line.phase) }} · {{ line.on }}</h4>
    <div class="key"><span>A · {{ a }} {{ percent.format(line.controlA) }}</span>
      <span>{{ t('Disputed') }} {{ percent.format(line.disputed) }}</span>
      <span>B · {{ b }} {{ percent.format(line.controlB) }}</span></div>
    <div class="sectors" aria-hidden="true">
      <div v-for="(sector, i) of line.sectors" :key="i">
        <i :class="{ pocket: sector.pocketA }" :style="{ width: sector.a * 100 + '%' }" />
        <i :class="{ pocket: sector.pocketB }" :style="{ width: sector.b * 100 + '%' }" />
      </div>
    </div>
    <template v-for="(pocket, index) in pockets" :key="index">
      <p v-if="pocket.sectors" class="cut-off">
        {{ index ? b : a }} · {{ t('Encircled sectors') }} {{ number.format(pocket.sectors) }}
        · {{ t('Longest encirclement in days') }} {{ number.format(pocket.longest) }}
      </p>
    </template>
    <p>{{ t('Front width') }} {{ number.format(line.widthKm) }} km · {{ t('Intensity') }} {{ percent.format(line.intensity) }}</p>
    <details v-if="reversals.length" class="security-relation">
      <summary>{{ t('Recent reversals') }}</summary>
      <p v-for="item of reversals" :key="item.on">
        {{ item.on }} · {{ t(item.phase) }} · {{ t('Losing ground') }} {{ item.side }}
        <template v-if="item.pressure"> · {{ t(item.pressure) }}</template>
      </p>
    </details>
    <details class="security-relation">
      <summary>{{ t('Forces and logistics') }}</summary>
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
.key, .sectors div, .trend div { display: flex; justify-content: space-between; }
.key { gap: .5rem; flex-wrap: wrap; font-size: .85rem; }
.sectors, .trend { background: repeating-linear-gradient(45deg, #85878955 0 2px, transparent 2px 5px); margin-block: .45rem; }
.sectors div { height: 6px; }
.sectors div + div { border-top: 1px solid #0002; }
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
