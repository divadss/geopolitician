<script setup lang="ts">
import { computed } from 'vue'
import { durationLabel, percentLabel } from './format'
import { t } from './observer/locale'
import { translated, type ConstitutionalReport } from './institutions'
import * as law from './constitutional-labels'

const props = defineProps<{ report: ConstitutionalReport }>()
const rule = computed(() => props.report.procedure.ministry)
const vote = computed(() => props.report.censure)
const upper = computed(() => props.report.upperInvestiture)
const confirmation = computed(() => !['NoInitialVote', 'Convention'].includes(props.report.procedure.investiture))
</script>

<template>
  <template v-if="rule">
    <div>
      <dt>{{ t('Cabinet nomination') }}</dt>
      <dd>{{ t(rule.majorityNominee ? 'President, subject to the parliamentary majority' : 'President') }}</dd>
    </div>
    <div>
      <dt>{{ t('Taking office') }}</dt>
      <dd>
        {{ translated(report.procedure.investiture, law.investiture) }}
        <template v-if="confirmation"><br>{{ translated(rule.chambers, law.warChamber) }}</template>
      </dd>
    </div>
    <div v-if="rule.onPresidency || rule.onLegislature">
      <dt>{{ t('New nomination required') }}</dt>
      <dd>
        <template v-if="rule.onPresidency">{{ t('At the start of a presidential term') }}</template>
        <br v-if="rule.onPresidency && rule.onLegislature">
        <template v-if="rule.onLegislature">{{ t('After a legislative election') }}</template>
      </dd>
    </div>
    <div v-if="report.nomination || rule.refusals">
      <dt>{{ t(report.nomination ? 'Unsuccessful nominations' : 'Rejections before an early election') }}</dt>
      <dd>
        <template v-if="report.nomination">
          {{ report.nomination.refusals }}<template v-if="rule.refusals"> / {{ rule.refusals }}</template>
        </template>
        <template v-else>{{ rule.refusals }}</template>
        <template v-if="rule.refusals">
          <br>{{ t(rule.actingOnRefusal ? 'Interim appointment before early elections' :
            rule.appointOnRefusal ? 'Appointment before early elections' : 'Early elections required') }}
        </template>
      </dd>
    </div>
    <div v-if="upper">
      <dt>{{ t('Upper chamber') }} · {{ t(upper.on) }}</dt>
      <dd>{{ t('For') }} {{ upper.votes.yes }} · {{ t('Against') }} {{ upper.votes.no }}</dd>
    </div>
    <div>
      <dt>{{ t('Dismissal by the president') }}</dt><dd>{{ t(rule.dismissible ? 'Yes' : 'No') }}</dd>
    </div>
    <div>
      <dt>{{ t('Motion of no confidence') }}</dt>
      <dd>
        {{ translated(rule.censure, law.censure) }}
        <template v-if="rule.censure !== 'None' && rule.chambers !== 'Assembly'">
          <br>{{ rule.eitherMayCensure ? t('Either chamber') : translated(rule.chambers, law.warChamber) }}
        </template>
        <template v-if="rule.annualCensure"><br>{{ t('One successful motion per year') }}</template>
        <template v-if="rule.repeatDissolution"><br>{{ t('Dissolution possible on a second two-thirds vote') }}</template>
      </dd>
    </div>
    <div v-if="rule.protectedMonths">
      <dt>{{ t('Protection after investiture') }}</dt><dd>{{ durationLabel(rule.protectedMonths, 'month') }}</dd>
    </div>
    <div v-if="rule.dissolveDays">
      <dt>{{ t('Time to dissolve parliament after censure') }}</dt><dd>{{ durationLabel(rule.dissolveDays, 'day') }}</dd>
    </div>
    <div v-if="vote">
      <dt>{{ t('Last motion of no confidence') }} · {{ t(vote.on) }}</dt>
      <dd>
        {{ translated(vote.outcome, law.censureOutcome) }}
        <template v-if="!vote.upperOnly"><br>{{ t('For') }} {{ vote.yes }} · {{ t('Required') }} {{ vote.required }}</template>
        <template v-if="vote.upperTotal">
          <br>{{ t('Upper chamber') }} · {{ t('For') }} {{ vote.upperYes }} · {{ t('Required') }} {{ vote.upperRequired }}
        </template>
        <template v-if="vote.publicSupport != null"><br>{{ t('Support in referendum') }} {{ percentLabel(vote.publicSupport / 100) }}</template>
      </dd>
    </div>
  </template>
</template>
