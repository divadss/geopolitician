<script setup lang="ts">
import CreditButton from './CreditButton.vue'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { agreementStatus } from './observer/reports'
export interface Society {
  published: string; administration: number; livingStandard: number; householdConfidence: number; businessConfidence: number
  localBudget: number; currency: string; urban: number; waterStress: number; reefHealth?: number; pollution: number; resources: number
  generationShift: number; mobility: number; priority: string; reason: string; decisionId: string | null
  civic?: { risk: number; reputationLoss: number; integrationLoad: number; ventureCapital: number; techCycle: number
    formalization?: number; serviceCapacity?: number; digitalExportsUsd: number; royaltiesUsd: number; riskPremium: number; dependency: number; autonomy: number
    relations: { partner: string; recognized: boolean; contact: number; commerce: number; dispute: number
      border: number; accord: boolean; breaches: number; mediation: number }[] }
  strata: { name: string; share: number; essentialShare: number; bufferMonths: number; opportunity: number; approval: number; relativeFertility?: number }[]
  relations: { partner: string; trust: number; honoured: number; breaches: number; lastContact: string }[]
  talks?: { forum: string; topic: string; stage: string; partner: string; round: number; reason: string; eventId: string; updated: string }
  forums: { name: string; members: string[]; founded: string; cohesion: number; agreements: number }[]
}
defineProps<{ report: Society; name: (id: string) => string }>()
const emit = defineEmits<{ trace: [id: string] }>()
const score = numberFormat({ maximumFractionDigits: 1 }).format
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 }).format
</script>

<template>
  <section aria-label="Society and cooperation">
    <small>{{ report.published }} · Scores out of 100</small>
    <h3>{{ report.priority }}</h3>
    <p>{{ report.reason }}</p>
    <button v-if="report.decisionId" @click="emit('trace', report.decisionId)">View decision</button>
    <div class="columns">
      <article>
        <h3>Households and firms</h3>
        <dl>
          <dt>Living standard</dt><dd>{{ score(report.livingStandard) }}<CreditButton national metric="livingStandard" /></dd>
          <dt>Household confidence</dt><dd>{{ score(report.householdConfidence) }}<CreditButton national metric="consumer" /></dd>
          <dt>Business confidence</dt><dd>{{ score(report.businessConfidence) }}<CreditButton national metric="businessConfidence" /></dd>
          <dt>Social mobility</dt><dd>{{ percent(report.mobility) }}<CreditButton national metric="mobility" /></dd>
          <dt>Generational shift</dt><dd>{{ score(report.generationShift) }} pts</dd>
        </dl>
      </article>
      <article>
        <h3>Public services and resources</h3>
        <dl>
          <dt>Administration</dt><dd>{{ score(report.administration) }}<CreditButton national metric="administration" /></dd>
          <dt>Local services</dt><dd>{{ score(report.localBudget) }} M {{ report.currency }}</dd>
          <dt>Urban residents</dt><dd>{{ percent(report.urban) }}<CreditButton national metric="urban" /></dd>
          <dt>Water stress</dt><dd>{{ percent(report.waterStress) }}<CreditButton national metric="waterStress" /></dd>
          <template v-if="report.reefHealth != null">
            <dt>Coral reef health</dt><dd>{{ percent(report.reefHealth) }}</dd>
          </template>
          <dt>Pollution</dt><dd>{{ percent(report.pollution) }}<CreditButton national metric="pollution" /></dd>
          <dt>Resources left</dt><dd>{{ percent(report.resources) }}<CreditButton national metric="resources" /></dd>
        </dl>
      </article>
    </div>
    <div class="columns groups">
      <article v-for="group in report.strata" :key="group.name">
        <h4>{{ group.name }} · {{ percent(group.share) }}</h4>
        <dl>
          <dt>Essentials</dt><dd>{{ percent(group.essentialShare) }}</dd>
          <dt>Reserves</dt><dd>{{ score(group.bufferMonths) }} mo.</dd>
          <template v-if="group.relativeFertility !== undefined">
            <dt>Relative fertility</dt><dd>{{ percent(group.relativeFertility) }}</dd>
          </template>
          <dt>Opportunity</dt><dd>{{ percent(group.opportunity) }}</dd>
          <dt>Approval</dt><dd>{{ score(group.approval) }}%</dd>
        </dl>
      </article>
    </div>
    <details v-if="report.civic">
      <summary>Regional pressure and foreign links</summary>
      <div class="columns">
        <article>
          <h3>Economic exposure</h3>
          <dl>
            <dt>Domestic disruption</dt><dd>{{ percent(report.civic.risk) }}</dd>
            <dt>Travel confidence loss</dt><dd>{{ percent(report.civic.reputationLoss) }}</dd>
            <dt>Integration pressure</dt><dd>{{ percent(report.civic.integrationLoad) }}</dd>
            <template v-if="report.civic.formalization">
              <dt>Share brought into the formal economy</dt><dd>{{ percent(report.civic.formalization) }}</dd>
            </template>
            <dt>Loan risk premium</dt><dd>{{ percent(report.civic.riskPremium) }}</dd>
            <dt>Partner dependence</dt><dd>{{ percent(report.civic.dependency) }}</dd>
            <dt>Economic autonomy</dt><dd>{{ percent(report.civic.autonomy) }}</dd>
          </dl>
        </article>
        <article>
          <h3>Technology and services</h3>
          <dl>
            <dt>Technology cycle</dt><dd>{{ percent(report.civic.techCycle) }}</dd>
            <dt>Venture capital</dt><dd>{{ score(report.civic.ventureCapital) }} M {{ report.currency }}</dd>
            <template v-if="report.civic.serviceCapacity">
              <dt>Growth in digital export capacity</dt><dd>{{ percent(report.civic.serviceCapacity) }}</dd>
            </template>
            <dt>Digital services exported</dt><dd>{{ score(report.civic.digitalExportsUsd) }} M USD</dd>
            <dt>Licensing receipts</dt><dd>{{ score(report.civic.royaltiesUsd) }} M USD</dd>
          </dl>
        </article>
      </div>
      <div class="columns groups">
        <article v-for="tie in report.civic.relations" :key="tie.partner">
          <h3>{{ name(tie.partner) }}</h3>
          <small v-if="!tie.recognized">No formal recognition</small>
          <small v-if="tie.accord">Peace agreement in force</small>
          <dl>
            <dt>Contact level</dt><dd>{{ percent(tie.contact) }}</dd>
            <dt>Commercial ties</dt><dd>{{ percent(tie.commerce) }}</dd>
            <dt>Border access</dt><dd>{{ percent(tie.border) }}</dd>
            <template v-if="tie.dispute"><dt>Dispute intensity</dt><dd>{{ percent(tie.dispute) }}</dd></template>
            <template v-if="tie.mediation"><dt>Mediation</dt><dd>{{ percent(tie.mediation) }}</dd></template>
            <template v-if="tie.breaches"><dt>Treaty breaches</dt><dd>{{ tie.breaches }}</dd></template>
          </dl>
        </article>
      </div>
    </details>
    <article v-if="report.talks">
      <small>{{ t(report.talks.forum) }} · Round {{ report.talks.round }} · {{ report.talks.updated }}</small>
      <h3>{{ name(report.talks.partner) }} · {{ agreementStatus(report.talks.stage) }}</h3>
      <p>{{ t(report.talks.topic) }} · {{ t(report.talks.reason) }}</p>
      <button @click="emit('trace', report.talks.eventId)">Negotiation history</button>
    </article>
    <article v-if="report.relations.length">
      <h3>Diplomatic memory</h3>
      <details :open="report.relations.length <= 4">
        <summary>{{ t('Trust') }} · {{ report.relations.length }}</summary>
        <p v-for="r in report.relations" :key="r.partner">
          <strong>{{ name(r.partner) }}</strong> · {{ r.lastContact }} · Trust {{ score(r.trust) }} · {{ r.honoured }} fulfilled · {{ r.breaches }} broken
        </p>
      </details>
    </article>
    <article v-for="forum in report.forums" :key="forum.name">
      <h3>{{ forum.name }}</h3>
      <p>Founded {{ forum.founded }} · Cohesion {{ score(forum.cohesion) }} · {{ forum.agreements }} agreements at review</p>
      <details>
        <summary>{{ forum.members.length }} members</summary>
        <p>{{ forum.members.map(name).sort().join(' · ') }}</p>
      </details>
    </article>
  </section>
</template>

<style scoped>
.columns { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(270px, 100%), 1fr)); gap: 12px; }
.groups { grid-template-columns: repeat(auto-fit, minmax(min(192px, 100%), 1fr)); }
article { border-top: 1px solid var(--line); padding: 12px 0; margin-top: 10px; }
dl { display: grid; grid-template-columns: 1fr auto; gap: 4px; margin: 8px 0; }
dd { margin: 0; font-variant-numeric: tabular-nums; color: var(--mint); text-align: right; }
small, dt, p { color: var(--muted); }
p { margin: 5px 0 10px; }
summary { cursor: pointer; }
</style>
