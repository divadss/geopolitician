<script setup lang="ts">
import { computed } from 'vue'
import type { AtlasCountry, AtlasRegion, FrontDeployment } from './api'
import { fieldEquipmentName } from './equipment'
import { controlPercent, numberFormat } from './format'
import { symbolNames, type Flank, type SideTotals, type UnitDescription } from './front-layout'
import { localCountry, localRegion } from './observer/place-names'
import { t } from './observer/locale'

const props = defineProps<{
  unitTint: (unit: UnitDescription) => string
  report: FrontDeployment
  units: UnitDescription[]
  sides: Record<Flank, SideTotals & { color: string }>
  selected?: UnitDescription
  stack?: UnitDescription[]
  sector?: number
  atlas: ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
}>()
defineEmits<{ unit: [id: string]; sector: [index: number] }>()
const n = numberFormat({ maximumFractionDigits: 0 }).format
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const side = computed(() => props.selected && props.report[props.selected.side])
const home = computed(() => props.selected?.unit.home && props.atlas.get(props.selected.unit.home)?.region)
const country = computed(() => {
  const id = props.selected?.unit.country
  return localCountry(id ? props.atlas.get(id)?.country.name ?? id : t(side.value?.name ?? ''))
})
const lane = computed(() => props.sector === undefined ? undefined : props.report.sectors[props.sector])
const control = computed(() => {
  const rows = lane.value ? [lane.value] : props.report.sectors
  const left = rows.reduce((sum, s) => sum + s.a, 0) / rows.length
  const right = rows.reduce((sum, s) => sum + s.b, 0) / rows.length
  return { left, right, gap: Math.max(0, 1 - left - right) }
})
const roles = computed(() => Object.entries(props.selected?.unit.equipment ?? {}).sort((a, b) => b[1] - a[1]))
const sectors = computed(() => {
  const p = props.selected?.unit.position
  return p?.strength.flatMap((people, offset) => people > 0 ? [{ people, i: p.first + offset }] : []) ?? []
})
function inSector(unit: UnitDescription) {
  const position = unit.unit.position
  return props.sector === undefined ? 0 : position.strength[props.sector - position.first] ?? 0
}
const people = computed(() => {
  if (!props.selected) return []
  const s = props.selected, p = s.unit.position
  return [
    { label: 'Holding the line', amount: s.forward },
    { label: 'Operational reserve', amount: p.reserve },
    { label: 'Support personnel', amount: p.support },
    { label: 'Forming up', amount: p.forming },
  ].filter(r => r.amount)
})
const flanks = ['left', 'right'] as const
</script>

<template>
  <div v-if="selected && side" class="posting" :data-side="selected.side" :style="{ '--flank': unitTint(selected) }">
    <h3><span>{{ selected.code }}</span> {{ country }}</h3>
    <div>{{ t(symbolNames[selected.symbol]) }} · {{ t(selected.echelon) }}</div>
    <div v-if="home" class="minor">{{ t('Home region') }} · {{ localRegion(home) }}</div>
    <p v-if="!selected.unit.formation" class="minor">{{ t('Only the combined strength of this force is known.') }}</p>
    <p v-if="side.cutOffDays" class="warning">{{ t('Days cut off by land') }} · {{ side.cutOffDays }}</p>
    <p v-if="selected.trapped" class="warning">{{ t('Encircled personnel') }} · {{ n(selected.trapped) }} · {{ selected.days }} d</p>
    <div class="total"><b>{{ n(selected.unit.present) }}</b><span>{{ t('Personnel present') }}</span></div>
    <dl>
      <div v-for="row in people" :key="row.label"><dt>{{ t(row.label) }}</dt><dd>{{ n(row.amount) }}</dd></div>
      <div v-if="selected.unit.arrived"><dt>{{ t('Arrived today') }}</dt><dd>{{ n(selected.unit.arrived) }}</dd></div>
    </dl>
    <div class="gauge">
      {{ t('In direct combat') }} <b>{{ n(selected.fighting) }}</b>
      <span><i :style="{ width: 100 * selected.fighting / selected.unit.present + '%' }" /></span>
    </div>
    <div v-if="sectors.length" class="choices" role="group" :aria-label="t('Front sectors')">
      <button
        v-for="s of sectors" :key="s.i" type="button" class="lane-link"
        :title="t('Front sector') + ' ' + (s.i + 1) + ' · ' + n(s.people) + ' · ' + (report.sectors[s.i]?.hours ?? 0) + ' h'"
        :class="{ fighting: report.sectors[s.i]?.hours }"
        :aria-label="t('Front sector') + ' ' + (s.i + 1) + ' · ' + n(s.people)" @click="$emit('sector', s.i)"
      >#{{ s.i + 1 }} <span>{{ n(s.people) }}</span></button>
    </div>
    <div v-if="selected.unit.readiness != null" class="gauge">
      {{ t('Unit readiness') }} <b>{{ percent(selected.unit.readiness) }}</b>
      <span><i :class="{ low: selected.unit.readiness < .35 }" :style="{ width: selected.unit.readiness * 100 + '%' }" /></span>
    </div>
    <div class="gauge">
      {{ t('Supply coverage') }} · {{ t('Whole side') }} <b>{{ percent(side.delivery) }}</b>
      <span><i :class="{ low: side.delivery < .35 }" :style="{ width: side.delivery * 100 + '%' }" /></span>
    </div>
    <dl>
      <div><dt>{{ t('Ammunition') }} / {{ t('Fuel') }}</dt><dd>{{ percent(side.ammunition) }} / {{ percent(side.fuel) }}</dd></div>
      <div><dt>{{ t('Unit fatigue') }}</dt><dd>{{ percent(selected.unit.position.strain) }}</dd></div>
    </dl>
    <template v-if="roles.length">
      <h4>{{ t('Ready equipment at start of day') }}</h4>
      <dl>
        <div v-for="[role, count] of roles" :key="role"><dt>{{ t(fieldEquipmentName(role)) }}</dt><dd>{{ n(count) }}</dd></div>
      </dl>
    </template>
    <p v-else-if="selected.unit.formation" class="minor">{{ t('No serviceable equipment reported.') }}</p>
  </div>
  <div v-else-if="stack?.length" class="posting" :data-side="stack[0]!.side">
    <h3>{{ t('Grouped units') }}</h3>
    <div class="total"><b>{{ n(stack.reduce((sum, u) => sum + u.unit.present, 0)) }}</b><span>{{ t('Personnel present') }}</span></div>
    <div class="choices stack">
      <button v-for="u in stack" :key="u.id" type="button" :data-side="u.side" :style="{ '--flank': unitTint(u) }" @click="$emit('unit', u.id)">
        <b>{{ u.code }}</b><span>{{ t(u.echelon) }}</span><b>{{ n(u.unit.present) }} ›</b>
      </button>
    </div>
  </div>
  <div v-else-if="lane && sector !== undefined" class="posting">
    <h3>{{ t('Front sector') }} {{ sector + 1 }} · {{ lane.hours ? lane.hours + ' h' : t('No direct fighting') }}</h3>
    <div v-if="lane.hours" class="minor">{{ t('Intensity') }} · {{ percent(lane.intensity ?? 0) }}</div>
    <div v-for="flank in flanks" :key="flank" :data-side="flank" :style="{ '--flank': sides[flank].color }">
      <h4 class="flank">{{ sides[flank].label }}</h4>
      <dl>
        <div><dt>{{ t('Holding the line') }}</dt><dd>{{ n((flank === 'left' ? lane.engagedA : lane.engagedB) ?? 0) }}</dd></div>
        <div><dt>{{ t('Fortifications') }}</dt><dd>{{ percent(flank === 'left' ? lane.worksA : lane.worksB) }}</dd></div>
      </dl>
      <div class="choices">
        <button
          v-for="u of units.filter(u => u.side === flank && inSector(u))" :key="u.id" type="button"
          :data-side="flank" :style="{ '--flank': unitTint(u) }" @click="$emit('unit', u.id)"
        >{{ u.code }} · {{ n(inSector(u)) }}</button>
      </div>
    </div>
  </div>
  <div v-else class="posting">
    <h3>{{ t('Front deployment') }}</h3>
    <div v-for="(s, flank) of sides" :key="flank" :data-side="flank" :style="{ '--flank': s.color }">
      <h4 class="flank">{{ s.label }}</h4>
      <table v-if="s.members.length > 1" class="partners" :aria-label="s.label">
        <thead>
          <tr><th>{{ t('Force') }}</th><th>{{ t('Present') }}</th><th>{{ t('On the line') }}</th><th>{{ t('In combat') }}</th></tr>
        </thead>
        <tbody>
          <tr v-for="(actor, i) of s.members" :key="i">
            <th scope="row">{{ actor.name }}</th><td>{{ n(actor.present) }}</td><td>{{ n(actor.forward) }}</td><td>{{ n(actor.fighting) }}</td>
          </tr>
        </tbody>
        <tfoot>
          <tr><th scope="row">{{ t('Total') }}</th><td>{{ n(s.present) }}</td><td>{{ n(s.forward) }}</td><td>{{ n(s.fighting) }}</td></tr>
        </tfoot>
      </table>
      <dl v-else>
        <div><dt>{{ t('Personnel present') }}</dt><dd>{{ n(s.present) }}</dd></div>
        <div><dt>{{ t('Holding the line') }}</dt><dd>{{ n(s.forward) }}</dd></div>
        <div><dt>{{ t('In direct combat') }}</dt><dd>{{ n(s.fighting) }}</dd></div>
      </dl>
    </div>
  </div>
  <template v-if="!selected && !stack?.length">
    <h4>{{ t(lane ? 'Territorial control' : 'Battlefield control') }}</h4>
    <div class="control-strip" aria-hidden="true">
      <span v-for="flank in flanks" :key="flank" :data-side="flank" :style="{ width: 100 * control[flank] + '%' }" />
    </div>
    <dl class="field-control">
      <div v-for="flank in flanks" :key="flank" :data-side="flank">
        <dt class="flank">{{ sides[flank].label }}</dt><dd>{{ controlPercent(control[flank]) }}</dd>
      </div>
      <div v-if="control.gap > 1e-9">
        <dt class="flank">{{ t('Unheld ground') }}</dt><dd>{{ controlPercent(control.gap) }}</dd>
      </div>
    </dl>
    <h4>{{ t('Front sectors') }}</h4>
    <div class="choices">
      <button
        v-for="(s,i) of report.sectors" :key="i" type="button" class="lane-link"
        :aria-pressed="sector === i" :class="{ fighting: s.hours }"
        :aria-label="t('Front sector') + ' ' + (i + 1) + ' · ' + (s.hours ? s.hours + ' h' : t('No direct fighting'))"
        @click="$emit('sector', i)"
      >{{ i + 1 }}</button>
    </div>
  </template>
  <h4>{{ t('Units on this front') }}</h4>
  <div class="choices roster">
    <button
      v-for="u in units" :key="u.id" type="button" :data-side="u.side" :style="{ '--flank': unitTint(u) }" :aria-pressed="selected?.id === u.id"
      :title="u.code + ' · ' + n(u.unit.present)" @click="$emit('unit', u.id)"
    >{{ u.code }}</button>
  </div>
  <p class="minor">{{ t('Positions are schematic. Unit counts break down the forces on this front.') }}</p>
</template>

<style scoped>
[data-side=left] { --flank: #185879; }
[data-side=right] { --flank: #a13f21; }
h3 { display: flex; align-items: center; gap: .6rem; font: bold 21px/1.12 var(--serif); margin: 11px 0 6px; }
h3 span { background: var(--flank); color: white; font: 700 12px/1.5 'Segoe UI', sans-serif; padding: 2px 6px; white-space: nowrap; }
h4 { font-size: 12px; margin: 10px 0 6px; padding-top: 7px; border-top: 1px solid var(--line); }
.flank::before { content: ''; display: inline-block; vertical-align: middle; margin-right: 6px; width: 15px; height: 10px; background: var(--flank); }
.field-control { --flank: #d3a454; font-variant-numeric: tabular-nums; }
.control-strip { display: flex; justify-content: space-between; height: 6px; margin-bottom: 5px; background: #d3a454; }
.control-strip span { background: var(--flank); }
.minor { color: var(--muted); font-size: 12px; }
p { margin: 8px 0 0; }
.warning { color: var(--bad); font-weight: bold; }
.total, dl div, .gauge { display: flex; justify-content: space-between; align-items: baseline; gap: 0 6px; }
.total { margin: 8px 0; background: var(--raised); padding: 2px 8px; border-inline-start: 4px solid var(--flank); }
.total b { font: 24px/1.3 var(--serif); }
dl { margin: 0; }
dl div { padding: 0; line-height: 1.35; }
dd { font-weight: 600; margin: 0; white-space: nowrap; }
.partners { width: 100%; font-size: 12px; border-collapse: collapse; }
.partners :is(td, th) { text-align: right; padding: 3px; white-space: nowrap; }
.partners th:first-child { text-align: left; white-space: normal; overflow-wrap: anywhere; }
.partners thead th { color: var(--muted); font-weight: 500; white-space: normal; }
.partners tfoot { border-top: 1px solid var(--line); font-weight: bold; }
.gauge { flex-wrap: wrap; margin-block: 8px 4px; }
.gauge span { height: 4px; display: block; flex: 0 0 100%; background: var(--line); margin-top: 3px; }
.gauge i { display: block; height: 100%; background: var(--ok); }
.gauge i.low { background: var(--bad); }
.choices { display: flex; gap: 4px; flex-wrap: wrap; margin-top: 6px; }
.choices button { font-size: 11px; line-height: 1.3; min-height: 27px; padding: 4px 6px; font-weight: 700; }
html[data-theme] .choices button[data-side] { border-inline-start: 4px solid var(--flank); }
html[data-theme] .choices button[data-side][aria-pressed=true] { background: var(--flank); color: white; }
.lane-link { min-width: 24px; }
.lane-link span { font-weight: normal; margin-left: 4px; white-space: nowrap; }
.choices.stack button { display: flex; align-items: center; gap: 10px; width: 100%; min-height: 38px; font-size: 13px; font-weight: normal; }
.stack button b:last-child { margin-left: auto; }
html[data-theme] .choices button.lane-link.fighting { border-bottom: 3px solid #d67033; }
@media (pointer: coarse), (max-width: 720px) {
  .choices button { min-width: 34px; min-height: 34px; }
}
</style>
