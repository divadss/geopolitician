<script setup lang="ts">
import { numberFormat } from './format'
import { computed } from 'vue'
import type { NuclearAffairs, StrategicSituation } from './api'
import type { StrategicLocation } from './strategic-map'
import { formatMoney } from './money'
import { localCountry, localPlace, localRegion } from './observer/place-names'
import { agreementStatus } from './observer/reports'
import { t } from './observer/locale'
import { delivery, outcome, scope, severity } from './strategic'
import NuclearDoctrinePanel from './NuclearDoctrinePanel.vue'

const props = defineProps<{ affairs: NuclearAffairs; currency: string; rate: number; strategic?: StrategicSituation | null }>()
const emit = defineEmits<{ locate: [target: StrategicLocation] }>()
const position = computed(() => props.affairs.position)
const mapped = computed(() => {
  const ids = new Set(props.strategic?.reports.map(r => r.eventId))
  for (const area of props.strategic?.areas ?? []) ids.add(area.eventId)
  return ids
})
const changes = computed(() => position.value.treaties.filter(item => item.changedOn))
const regions = computed(() => {
  const names = new Map<string, string>()
  for (const { regionId, region } of props.affairs.doctrine?.inventory?.stores ?? [])
    if (regionId && region) names.set(regionId, localRegion({ id: regionId, name: region }))
  return names
})
const number = numberFormat({ maximumFractionDigits: 1 })
const signed = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
</script>

<template>
  <section class="nuclear-affairs" :aria-label="t('Nuclear diplomacy')">
    <h3>{{ t('Nuclear diplomacy') }}</h3>
    <NuclearDoctrinePanel
      v-if="affairs.doctrine" :doctrine="affairs.doctrine" :country-id="position.countryId" :strategic="strategic"
      @locate="emit('locate', $event)"
    />
    <div v-for="council in affairs.councils" :key="council.eventId" class="notice">
      <strong>{{ t(council.decided ? 'Review completed' : 'Emergency consultations') }} · {{ localCountry(council.partner) }}</strong>
      <p>{{ t(council.since) }} · {{ t(council.reason) }}</p>
    </div>
    <div
      v-for="report in affairs.reports" :key="report.eventId" class="notice"
      :class="{ impact: report.usedBy, stopped: report.action && report.action.committed === report.action.stopped }"
    >
      <template v-if="report.action">
        <strong>{{ outcome(report.action) }} · {{ localCountry(report.actor ?? report.action.actor) }}</strong>
        <p>{{ delivery(report.action) }} · {{ t('Intercepted') }} {{ report.action.stopped }} / {{ report.action.committed }}</p>
        <p v-if="report.action.committed > report.action.stopped">
          {{ t('Severity') }} · {{ severity(report.action) }} · {{ t('Cumulative impact') }} · {{ scope(report.action) }}
        </p>
        <p v-else>{{ t('No impact has been confirmed.') }}</p>
        <p v-if="report.region">{{ t('Affected region') }} · {{ localPlace(report.region) }}</p>
        <p v-if="report.action.answerTo">{{ t('Response to confirmed use') }}</p>
        <p v-if="report.action.breach" class="breach">{{ t('First-use pledge broken') }}</p>
      </template>
      <strong v-else-if="report.usedBy">{{ t('Nuclear use confirmed') }} · {{ localCountry(report.usedBy) }}</strong>
      <template v-else-if="report.diplomaticAlert">
        <strong>{{ t('Strategic alert') }}</strong>
        <p>{{ t('Diplomatic consultations continue. No launch has been confirmed.') }}</p>
      </template>
      <strong v-else>{{ t('Unverified report of nuclear use') }}</strong>
      <p><time :datetime="report.on">{{ t(report.on) }}</time> · {{ t('Other party to the conflict') }} · {{ report.partner ? localCountry(report.partner) : '—' }}</p>
      <p v-if="report.carePressure > 0">{{ t('Additional medical demand') }} · {{ percent.format(report.carePressure) }}</p>
      <button
        v-if="report.action && mapped.has(report.eventId)" type="button" class="text-button"
        @click="emit('locate', { kind: 'report', id: report.eventId })"
      >{{ t('Show report on the map') }} →</button>
    </div>
    <details v-if="affairs.decisions?.length" class="minutes" :open="!!affairs.councils?.length">
      <summary>{{ t('Recent decisions') }} · {{ affairs.decisions.length }}</summary>
      <ol>
        <li v-for="item in affairs.decisions" :key="item.eventId">
          <time :datetime="item.on">{{ t(item.on) }}</time>
          <div>
            <b>{{ t(item.decision) }}</b>
            <small>{{ t(item.reason) }}<template v-if="item.partner"> · {{ localCountry(item.partner) }}</template></small>
            <small v-if="item.destroyed || item.sealed">
              <template v-if="item.regionId">{{ regions.get(item.regionId) ?? item.regionId }} · </template>
              <template v-if="item.destroyed">{{ t('Destroyed') }} {{ number.format(item.destroyed) }}</template>
              <template v-if="item.destroyed && item.sealed"> · </template>
              <template v-if="item.sealed">{{ t('Secured') }} {{ number.format(item.sealed) }}</template>
            </small>
          </div>
        </li>
      </ol>
    </details>
    <p><strong>{{ t(position.posture) }}</strong> · {{ t(position.lastDecision ?? 'Opening position') }}</p>
    <p v-if="position.demonstrations" class="alert">{{ t('Public demonstrations for disarmament') }}</p>
    <div v-for="crisis in affairs.crises" :key="crisis.eventId" class="notice">
      <strong>{{ t(crisis.name) }}</strong>
      <p>{{ t(crisis.response) }} · {{ t(crisis.openedOn) }} – {{ t(crisis.resolvedOn ?? 'ongoing') }}</p>
    </div>
    <p v-if="affairs.restrictionUntil" class="notice">{{ t('Fuel service exports restricted until') }} {{ t(affairs.restrictionUntil) }}</p>
    <div v-for="item in affairs.emergencies" :key="item.regionId" class="notice" :class="{ impact: item.aftermath }">
      <strong>{{ t('Humanitarian emergency') }} · {{ localPlace(item.region) }}</strong>
      <p>{{ t('Since') }} {{ t(item.on) }} · {{ number.format(item.displaced) }} {{ t('displaced') }} · {{ number.format(item.awaitingCare) }} {{ t('awaiting care') }}</p>
      <dl v-if="item.aftermath">
        <div><dt>{{ t('Contamination index') }}</dt><dd>{{ percent.format(item.aftermath.contamination) }}</dd></div>
        <template v-if="item.plant">
          <div><dt>{{ t('Land contamination') }}</dt><dd>{{ percent.format(item.plant.land) }}</dd></div>
          <div><dt>{{ t('Water contamination') }}</dt><dd>{{ percent.format(item.plant.water) }}</dd></div>
          <div v-if="item.plant.exclusion"><dt>{{ t('Restricted area') }}</dt><dd>{{ percent.format(item.plant.exclusion) }}</dd></div>
        </template>
        <div><dt>{{ t('Infrastructure damage') }}</dt><dd>{{ percent.format(item.aftermath.damage) }}</dd></div>
        <div><dt>{{ t('Recovery progress') }}</dt><dd>{{ percent.format(item.aftermath.recovery) }}</dd></div>
      </dl>
      <p v-else>{{ t('Remaining disruption') }} · {{ percent.format(item.burden) }}</p>
      <p v-if="item.lastMonthReliefTreatments">{{ number.format(item.lastMonthReliefTreatments) }} {{ t('treatments funded by international relief') }}</p>
    </div>
    <div class="opinion">
      <label>{{ t('Public concern') }} <b>{{ number.format(position.concern) }} / 100</b>
        <progress :value="position.concern" max="100" />
      </label>
      <label>{{ t('Support for disarmament') }} <b>{{ number.format(position.disarmamentSupport) }} / 100</b>
        <progress :value="position.disarmamentSupport" max="100" />
      </label>
    </div>
    <small>{{ t('Simulated opinion indices') }}</small>
    <dl v-if="affairs.settledMonth">
      <div v-if="position.assuranceConfidence"><dt>{{ t('Confidence in external assurances') }}</dt><dd>{{ percent.format(position.assuranceConfidence) }}</dd></div>
      <div><dt>{{ t('Effect on government support') }}</dt><dd>{{ signed.format(position.approvalChange) }} {{ t('points') }}</dd></div>
      <div v-if="position.policySpending">
        <dt>{{ t('Included in operations') }} · {{ affairs.settledMonth.slice(0, 7) }}</dt>
        <dd>{{ formatMoney(position.policySpending, currency, rate) }}</dd>
      </div>
      <div v-if="position.reliefContribution">
        <dt>{{ t('Of which medical relief') }}</dt><dd>{{ formatMoney(position.reliefContribution, currency, rate) }}</dd>
      </div>
      <div v-if="affairs.marketShock"><dt>{{ t('Global market disruption') }}</dt><dd>{{ percent.format(affairs.marketShock) }}</dd></div>
      <div v-if="affairs.climateStress"><dt>{{ t('Climate stress') }}</dt><dd>{{ percent.format(affairs.climateStress) }}</dd></div>
      <div v-if="affairs.harvestLoss"><dt>{{ t('Global harvest loss') }}</dt><dd>{{ percent.format(affairs.harvestLoss) }}</dd></div>
    </dl>
    <details v-if="changes.length">
      <summary>{{ t('Simulated treaty decisions') }} · {{ changes.length }}</summary>
      <p v-for="item in changes" :key="item.id">{{ t(item.name) }} · {{ agreementStatus(item.status) }} · {{ t(item.changedOn ?? '') }}</p>
    </details>
  </section>
</template>

<style scoped>
.nuclear-affairs { margin: 1rem 0; font-variant-numeric: tabular-nums; }
.nuclear-affairs h3 { margin-top: 0; }
.opinion { display: grid; gap: .75rem; margin-block: .8rem .35rem; }
.opinion label { display: grid; grid-template-columns: 1fr auto; gap: .3rem; font-size: .88rem; }
.opinion progress { grid-column: 1 / -1; width: 100%; height: .45rem; accent-color: var(--ok); }
.opinion label:first-child progress { accent-color: var(--gold); }
.nuclear-affairs small, .minutes time { color: var(--muted); font-size:.8rem; }
.notice { padding: .5rem .75rem; border-left: 3px solid var(--gold); margin-block: .75rem; background: var(--raised); }
.notice p { margin: .25rem 0 0; font-size: .87rem; }
.notice.impact { border-color: var(--bad); }
.notice.stopped { border-color: var(--ok); }
.breach { color: var(--bad); }
.alert { color: var(--gold); }
.minutes ol { padding:0; margin:.45rem 0; }
.minutes li { display:flex; align-items:baseline; flex-wrap:wrap; gap:.25rem .75rem; padding:.4rem 0; border-top:1px solid var(--line); font-size:.87rem; }
.minutes time { min-width:7rem; }
.minutes li div { flex:1 1 11rem; }
.minutes small { display:block; }
</style>
