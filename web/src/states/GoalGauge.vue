<script setup lang="ts">
import { computed } from 'vue'
import { term } from './actions'
import { dated, place, tx } from './catalog'
import { goalTitle, measure, type Commitment } from './desk'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ entry: Commitment; compact?: boolean }>()
const g = computed(() => props.entry.goal)
const scale = computed(() => Math.max(g.value.metric === 'approval' ? 100 : 1, props.entry.actual ?? 0, g.value.target))
const width = (value: number) => Math.max(0, 100 * value / scale.value) + '%'
const positive = computed(() => g.value.status === 'open' ? props.entry.ok : g.value.status === 'kept')
const icon = computed(() => {
  switch (g.value.metric) {
    case 'power': return 'energy'
    case 'food': return 'food'
    case 'approval': case 'jobs': return 'people'
    case 'debtRatio': return 'finance'
    default: return 'programme'
  }
})
</script>

<template>
  <div class="goal-gauge" :data-metric="g.metric" :class="{ 'goal-positive': positive }">
    <div class="goal-title">
      <OfficeIcon :name="icon" />
      <b>{{ goalTitle(g.metric) }}<template v-if="g.allocation?.region"> · {{ place(g.allocation.region) }}</template></b>
      <span>{{ entry.actual != null ? measure(g.metric, entry.actual) : '—' }}</span>
    </div>
    <div v-if="entry.actual != null" class="goal-track" aria-hidden="true">
      <i :style="{ width: width(entry.actual) }" />
      <i :style="{ left: width(g.target) }" />
    </div>
    <div class="goal-legend">
      <span>{{ 'Target' }} {{ entry.ceiling ? '≤' : '≥' }} {{ measure(g.metric, g.target) }}</span>
      <span v-if="g.status !== 'open'" class="goal-result">{{ term(g.status) }}</span>
      <span v-else-if="entry.actual == null" class="goal-result">No current observation</span>
      <span v-else-if="g.interruptions > 1" class="goal-result">{{ tx('Repeated shortfalls', 'Opakované výpadky') }}</span>
      <span v-else-if="entry.met" class="goal-result"><OfficeIcon name="tick" />{{ tx('On target', 'Cíl nyní plníme') }}</span>
      <span v-else class="goal-result">
        {{ entry.ceiling ? tx('Over by', 'Nad limitem o') : tx('Short by', 'Chybí') }}
        {{ measure(g.metric, Math.abs(g.target - entry.actual), true).replace(/^\+/, '') }}
      </span>
      <time v-if="!compact" :datetime="g.deadline">{{ 'Review' }} {{ dated(g.deadline) }}</time>
    </div>
  </div>
</template>

<style scoped>
.goal-gauge { --mark: var(--gold); min-width: 0 }
.goal-positive { --mark: var(--ok) }
.goal-title, .goal-legend, .goal-result { display: flex; align-items: center; gap: .55em }
.goal-title { font-size: .99em }
.goal-title .office-icon { color: var(--muted) }
.goal-title span { margin-left: auto; font-size: 1.12em; font-weight: 650; white-space: nowrap }
.goal-track { position: relative; margin: 8px 1px; height: 6px; background: var(--line); border-radius: 2px }
.goal-track i:first-child { display: block; height: 100%; background: var(--mark); border-radius: inherit }
.goal-track i:last-child { position: absolute; top: -3px; bottom: -3px; width: 2px; margin-left: -1px; background: var(--text); box-shadow: 0 0 0 1px var(--panel) }
.goal-legend { flex-wrap: wrap; column-gap: 1.25em; row-gap: 2px; justify-content: space-between; font-size: .9em; color: var(--muted) }
.goal-result { color: var(--mark); gap: .3em; font-weight: 600 }
.goal-result .office-icon { width: 1.2em; height: 1.2em; stroke-width: 2.4 }
</style>
