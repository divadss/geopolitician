<script setup lang="ts">
import { computed } from 'vue'
import CampaignActivity from './CampaignActivity.vue'
import type { CampaignReview, ConflictEpisode } from './api'
import { t } from './observer/locale'
import { operationDays, postures, roles } from './campaignReview'
const props = defineProps<{ episode: ConflictEpisode; op: CampaignReview; location: (id: string) => string }>()
const aim = computed(() => props.episode.chronicle?.strategy?.members.find(m => m.country === props.episode.initiator)?.primary)
const days = computed(() => operationDays(props.op))
</script>

<template>
  <section class="campaign" :aria-label="t('Operational status')">
    <h4>{{ t('Operational status') }} <small>{{ t(op.on) }}</small></h4>
    <dl>
      <template v-if="aim">
        <dt>{{ t('Primary objective') }}</dt>
        <dd>{{ t(aim.goal) }}<span v-if="aim.region"> · {{ location(aim.region) }}</span></dd>
      </template>
      <template v-if="postures[op.posture]">
        <dt>{{ t('Military posture') }}</dt><dd>{{ t(postures[op.posture]!) }}</dd>
      </template>
      <template v-if="op.obstacle && !episode.end">
        <dt>{{ t('Obstacle') }}</dt><dd class="cause">{{ t(op.obstacle) }}</dd>
      </template>
      <dt>{{ t('Days without progress') }}</dt><dd>{{ op.idleDays }}</dd>
      <template v-if="op.idleDays && op.lastProgress && op.lastProgress !== episode.start">
        <dt>{{ t('Last recorded progress') }}</dt><dd>{{ t(op.lastProgress) }}</dd>
      </template>
      <template v-if="op.replans">
        <dt>{{ t('Route reviews') }}</dt><dd>{{ op.replans }}</dd>
      </template>
      <template v-if="op.partner">
        <dt>{{ t('Operational partner') }}</dt><dd>{{ location(op.partner) }}</dd>
        <dt v-if="op.role">{{ t('Assigned role') }}</dt><dd v-if="op.role">{{ t(roles[op.role] ?? op.role) }}</dd>
        <dt v-if="op.hub">{{ t('Forward hub') }}</dt><dd v-if="op.hub">{{ location(op.hub) }}</dd>
      </template>
      <template v-if="op.talks">
        <dt>{{ t('Talks opened') }}</dt><dd>{{ t(op.talks) }}</dd>
      </template>
      <template v-if="op.standDown">
        <dt>{{ t('Offensive suspended') }}</dt><dd>{{ t(op.standDown) }}</dd>
      </template>
    </dl>
    <p v-if="op.rivalClaim">{{ t('Both partners claim the same territory.') }}</p>
    <details v-if="days.length">
      <summary>{{ t('Days by activity') }}</summary>
      <dl>
        <template v-for="[label, count] in days" :key="label">
          <dt>{{ t(label) }}</dt><dd>{{ count }}</dd>
        </template>
      </dl>
    </details>
    <CampaignActivity :id="episode.id" :op="op" :ended="!!episode.end" :location="location" />
  </section>
</template>

<style scoped>
.campaign { margin: 12px 0; border-block: 1px solid var(--line); padding-block: 10px; }
h4, dl { margin: 0; }
h4 { display: flex; justify-content: space-between; gap: 6px; flex-wrap: wrap; }
small, dt { color: var(--muted); font-weight: normal; }
dl { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.15fr); gap: 6px 12px; margin-top: 9px; }
dd { margin: 0; font-weight: 600; text-align: end; }
.cause { text-decoration: underline dotted; text-underline-offset: 3px; }
summary { color: var(--mint); cursor: pointer; margin-top: 9px; }
p { margin: 8px 0 0; }
</style>
