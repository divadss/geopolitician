<script setup lang="ts">
import type { NuclearDoctrine } from './api'
import { t } from './observer/locale'
import { alertLabel, credibilityScore } from './strategic'

defineProps<{ doctrine: NuclearDoctrine; canLocate?: boolean }>()
const emit = defineEmits<{ locate: [] }>()
</script>

<template>
  <section class="doctrine" :aria-label="t('Nuclear doctrine')">
    <div class="policy">
      <strong>{{ t(doctrine.posture) }}</strong>
      <time :datetime="doctrine.since">{{ t(doctrine.since) }}</time>
    </div>
    <div v-if="doctrine.pledgeOn || !doctrine.statement" class="indicator">
      <span>{{ t('Pledge credibility') }}</span>
      <b v-if="doctrine.pledgeOn">{{ credibilityScore(doctrine.credibility) }}</b>
      <span v-else>{{ t('No recorded pledge') }}</span>
    </div>
    <small v-if="doctrine.pledgeOn">{{ t('Even a credible pledge can be broken. A new regime may revise it.') }}</small>
    <div v-if="doctrine.statement && !doctrine.reviewStarted" class="indicator">
      <b>{{ t(doctrine.statement.decision) }}</b>
      <time :datetime="doctrine.statement.on">{{ t(doctrine.statement.on) }}</time>
    </div>
    <div v-if="doctrine.breachOn" class="breach">{{ t('Last breach') }} · {{ t(doctrine.breachOn) }}</div>
    <div v-if="doctrine.regimeChangedOn" class="indicator">
      <span>{{ t('Change of regime') }}</span>
      <time :datetime="doctrine.regimeChangedOn">{{ t(doctrine.regimeChangedOn) }}</time>
    </div>
    <div v-if="doctrine.reviewStarted" class="indicator">
      <b>{{ t('Pledge under review') }}</b>
      <time :datetime="doctrine.reviewStarted">{{ t(doctrine.reviewStarted) }}</time>
      <small>{{ t('The pledge remains in effect during the review.') }}</small>
    </div>
    <div v-if="doctrine.available" class="indicator" :data-level="doctrine.alert">
      <span>{{ t('Nuclear readiness') }}</span>
      <b><i v-for="level in 3" :key="level" :class="{ active: level <= doctrine.alert }" />{{ alertLabel(doctrine.alert) }}</b>
    </div>
    <div v-else class="indicator">{{ t('No available reserve') }}</div>
    <div class="inventory">
      <span>{{ t('Available reserve') }} <b>{{ doctrine.available }}</b></span>
      <span>{{ t('Secured') }} <b>{{ doctrine.sealed }}</b></span>
      <span>{{ t('Lost') }} <b>{{ doctrine.lost }}</b></span>
      <span>{{ t('Dismantled') }} <b>{{ doctrine.retired }}</b></span>
    </div>
    <small>{{ t('Abstract game units. No warhead count or storage location is inferred.') }}</small>
    <small v-if="doctrine.inspectionMonths">{{ t('Months under inspection') }} · {{ doctrine.inspectionMonths }}</small>
    <button v-if="canLocate" type="button" class="text-button" @click="emit('locate')">
      {{ t('Show nuclear situation on the map') }} →
    </button>
  </section>
</template>

<style scoped>
.doctrine { font-variant-numeric: tabular-nums; margin: .55rem 0 1rem; }
.policy, .indicator { display:flex; flex-wrap:wrap; justify-content:space-between; align-items:baseline; gap:.3rem .6rem; padding:.28rem 0; }
.policy { border-block: 1px solid var(--line); padding-block: .5rem; margin-bottom: .2rem; }
.policy strong { font: 1.15rem var(--serif); color: var(--gold); }
.indicator, time, .inventory, .breach { font-size: .85rem; }
.indicator span, time, small { color:var(--muted); }
.indicator i { display:inline-block; width:.4rem; height:.68rem; background:var(--line); margin-right:2px; }
.indicator i:last-of-type { margin-right:.4rem; }
.indicator i.active { background:var(--gold); }
.indicator[data-level="3"] i.active { background:var(--bad); }
.indicator[data-level="3"] b, .breach { color:var(--bad); }
.inventory { display:flex; flex-wrap:wrap; gap:.3rem .85rem; border-top: 1px solid var(--line); margin-top:.3rem; padding-top:.55rem; }
.inventory b { margin-inline-start:.2rem; }
small { display:block; font-size:.76rem; margin-top:.25rem; }
</style>
