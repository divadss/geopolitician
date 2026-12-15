<script setup lang="ts">
import { numberFormat } from './format'
import { computed } from 'vue'
import type { NuclearAffairs } from './api'
import { formatMoney } from './money'

const props = defineProps<{ affairs: NuclearAffairs; currency: string; rate: number }>()
const position = computed(() => props.affairs.position)
const changes = computed(() => position.value.treaties.filter(item => item.changedOn))
const number = numberFormat({ maximumFractionDigits: 1 })
const signed = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
</script>

<template>
  <section class="nuclear-affairs" aria-label="Nuclear diplomacy">
    <h3>Nuclear diplomacy</h3>
    <div v-for="report in affairs.reports" :key="report.eventId" class="notice">
      <template v-if="report.usedBy">
        <strong><span>Nuclear use confirmed</span> · {{ report.usedBy }}</strong>
        <p>Foreign occupation threatened the state's survival. Emergency international talks begin.</p>
      </template>
      <template v-else-if="report.diplomaticAlert">
        <strong>Intercontinental missile crisis</strong>
        <p>Diplomatic consultations continue. No launch has been confirmed.</p>
      </template>
      <strong v-else>Nuclear bombing reported</strong>
      <p><time :datetime="report.on">{{ report.on }}</time> · <span>Other party to the conflict</span> · {{ report.partner }}</p>
      <p v-if="report.carePressure > 0">
        <span>Additional medical demand</span> · {{ percent.format(report.carePressure) }}
      </p>
    </div>
    <p><strong>{{ position.posture }}</strong> · {{ position.lastDecision ?? 'Opening position' }}</p>
    <p v-if="position.demonstrations" class="alert">Public demonstrations for disarmament</p>
    <div v-for="crisis in affairs.crises" :key="crisis.eventId" class="notice">
      <strong>{{ crisis.name }}</strong>
      <p>{{ crisis.response }} · {{ crisis.openedOn }} – {{ crisis.resolvedOn ?? 'ongoing' }}</p>
    </div>
    <div v-for="item in affairs.emergencies" :key="item.causeId" class="notice">
      <strong>Humanitarian emergency · {{ item.region }}</strong>
      <p>Since {{ item.on }} · {{ number.format(item.displaced) }} displaced · {{ number.format(item.awaitingCare) }} awaiting care</p>
      <p>Remaining disruption · {{ percent.format(item.burden) }} of initial level</p>
      <p v-if="item.lastMonthReliefTreatments">{{ number.format(item.lastMonthReliefTreatments) }} treatments funded by international relief</p>
    </div>
    <div class="opinion">
      <label>Public concern <b>{{ number.format(position.concern) }} / 100</b>
        <progress :value="position.concern" max="100" />
      </label>
      <label>Support for disarmament <b>{{ number.format(position.disarmamentSupport) }} / 100</b>
        <progress :value="position.disarmamentSupport" max="100" />
      </label>
    </div>
    <small>Simulated opinion indices</small>
    <dl v-if="affairs.settledMonth">
      <div v-if="position.assuranceConfidence"><dt>Confidence in external assurances</dt><dd>{{ percent.format(position.assuranceConfidence) }}</dd></div>
      <div><dt>Effect on government support</dt><dd>{{ signed.format(position.approvalChange) }} points</dd></div>
      <div v-if="position.policySpending">
        <dt>Included in operations · {{ affairs.settledMonth.slice(0, 7) }}</dt>
        <dd>{{ formatMoney(position.policySpending, currency, rate) }}</dd>
      </div>
      <div v-if="position.reliefContribution">
        <dt>Of which medical relief</dt><dd>{{ formatMoney(position.reliefContribution, currency, rate) }}</dd>
      </div>
      <div v-if="affairs.marketShock"><dt>Global market disruption</dt><dd>{{ percent.format(affairs.marketShock) }}</dd></div>
    </dl>
    <details v-if="changes.length">
      <summary>Simulated treaty decisions · {{ changes.length }}</summary>
      <p v-for="item in changes" :key="item.id">{{ item.name }} · {{ item.status }} · {{ item.changedOn }}</p>
    </details>
  </section>
</template>

<style scoped>
.nuclear-affairs { margin: 1rem 0; padding: 1rem; border: 1px solid var(--line); border-radius: 8px; background: var(--raised); }
.nuclear-affairs h3 { margin-top: 0; }
.opinion { display: grid; gap: .75rem; margin-block: .8rem .35rem; }
.opinion label { display: grid; grid-template-columns: 1fr auto; gap: .3rem; font-size: .88rem; }
.opinion progress { grid-column: 1 / -1; width: 100%; height: .55rem; accent-color: #69d7c0; }
.opinion label:first-child progress { accent-color: #f1b266; }
.nuclear-affairs small { color: #b8cbd7; }
.notice { padding: .5rem .75rem; border-left: 3px solid #f1b266; margin-block: .75rem; }
.notice p { margin: .25rem 0 0; }
.alert { color: #f1b266; }
</style>
