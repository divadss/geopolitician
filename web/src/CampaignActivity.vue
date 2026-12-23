<script setup lang="ts">
import { computed, inject, onBeforeUnmount, watch } from 'vue'
import type { CampaignReview } from './api'
import { roles, supplyLayer } from './campaignReview'
import { t } from './observer/locale'
import { numberFormat, periodLabel } from './format'

const props = defineProps<{ id: string; op: CampaignReview; ended: boolean; location: (id: string) => string }>()
const layer = inject(supplyLayer, null)
const canMap = layer !== null
const showing = computed(() => layer?.value?.id === props.id)
function display(enable: boolean) {
  if (!layer) return
  layer.value = enable && !props.ended && props.op.paths?.length ? { id: props.id, paths: props.op.paths } : null
}
watch(() => [props.op.paths, props.ended], () => { if (showing.value) display(true) })
onBeforeUnmount(() => { if (showing.value) display(false) })
const num = numberFormat({ maximumFractionDigits: 0 }).format
const months = computed(() => props.op.activity ?? [])
const metrics = ['killed', 'peakDeployed'] as const
const peaks = computed(() => ({
  killed: Math.max(1, ...months.value.map(m => m.killed)),
  peakDeployed: Math.max(1, ...months.value.map(m => m.peakDeployed)),
}))
const names = { killed: 'Military deaths', peakDeployed: 'Peak deployment' }
const kinds: Record<string, string> = { Opening: 'War begins', Command: 'Joint command', Stage: 'Campaign phase',
  Contact: 'First contact', Ended: 'Operation ended' }
</script>

<template>
  <div class="activity">
    <p v-if="op.stage && !ended">{{ t('Campaign phase') }} · <b>{{ t(op.stage) }}</b></p>
    <p v-if="op.settlementBarrier && !ended">{{ t('Settlement blocked by') }} ·
      <b>{{ /^[A-Z]{3}$/.test(op.settlementBarrier) ? location(op.settlementBarrier) : t(op.settlementBarrier) }}</b>
    </p>
    <details v-if="op.command">
      <summary>{{ t('Joint command') }} · {{ location(op.command.leader) }}</summary>
      <p>{{ t('Friction') }} · {{ op.command.friction }}/100</p>
      <p v-for="m in op.command.members" :key="m.country">{{ location(m.country) }} · {{ t(roles[m.role] ?? m.role) }}
        <span v-if="m.hub"> · {{ location(m.hub) }}</span>
        <span v-if="!m.priority"> · {{ t('Secondary claim') }}</span>
      </p>
    </details>
    <p v-if="op.deliveredKits">{{ t('Equipment kits delivered') }} · {{ num(op.deliveredKits) }}</p>
    <p v-if="op.volunteers">{{ t('Volunteers received') }} · {{ num(op.volunteers) }}</p>
    <p v-if="op.aidUsd">{{ t('Grants paid') }} · {{ num(op.aidUsd) }} USD</p>
    <details v-if="op.deployments?.length">
      <summary>{{ t('Deployment by country') }} · {{ op.deployments.length }}</summary>
      <article v-for="d in op.deployments" :key="d.country">
        <b>{{ location(d.country) }}</b>
        <p>{{ t('On site') }} · {{ num(d.front) }} / {{ t('In transit') }} · {{ num(d.travelling) }}
          / {{ t('Waiting') }} · {{ num(d.waiting) }}</p>
        <p v-if="d.nationalCapacity">{{ t('National transport used') }} · {{ num(d.nationalUsed) }} / {{ num(d.nationalCapacity) }}</p>
        <p v-if="d.cargoInTransit">{{ t('Equipment transport slots') }} · {{ num(d.cargoInTransit) }}</p>
        <p v-if="d.supplyInTransit">{{ t('Supplies in transit') }} · {{ num(d.supplyInTransit) }} {{ t('person-days') }}</p>
        <p v-if="d.constraint && !ended">{{ t(d.constraint) }}</p>
      </article>
    </details>
    <template v-if="canMap && op.paths?.length && !ended">
      <button type="button" :aria-pressed="showing" @click="display(!showing)">{{ t(showing ? 'Hide supply routes' : 'Map supply routes') }}</button>
      <div v-if="showing">
        <p>{{ t('Schematic links between active hubs') }}</p>
        <p v-for="(path, i) in op.paths" :key="i">
          <i class="swatch" :class="path.mode" /> {{ location(path.country) }} · {{ t(path.mode) }} · {{ path.regions.map(r => location(r)).join(' → ') }}
        </p>
      </div>
    </template>
    <details v-if="months.length">
      <summary>{{ t('Monthly losses and deployment') }}</summary>
      <div class="chart">
        <div v-for="metric in metrics" :key="metric">
          <b>{{ t(names[metric]) }}</b>
          <div v-for="m in months" :key="m.month" class="row">
            <time>{{ periodLabel(m.month) }}</time>
            <span><i :class="metric" :style="{width: 100*m[metric]/peaks[metric]+'%'}" /></span>
            <strong>{{ num(m[metric]) }}</strong>
          </div>
        </div>
      </div>
    </details>
    <details v-if="op.milestones?.length">
      <summary>{{ t('Campaign timeline') }}</summary>
      <p v-for="(e,i) in op.milestones" :key="i">{{ t(e.on) }} · {{ t(kinds[e.kind] ?? e.kind) }}
        <span v-if="e.detail"> · {{ e.kind === 'Stage' ? t(e.detail) : location(e.detail) }}</span>
        <span v-else-if="e.kind === 'Command'"> · {{ t('Dissolved') }}</span>
      </p>
    </details>
  </div>
</template>

<style scoped>
.activity { overflow-wrap: anywhere; font-variant-numeric: tabular-nums; }
summary { color: var(--mint); cursor: pointer; margin-top: 9px; }
article { border-top: 1px solid var(--line); padding-block: 7px; }
p { margin: 5px 0; }
button { margin-top: 8px; }
.chart, details[open] { max-height: 23rem; overflow: auto; }
.chart > div { margin-block: 10px; }
.row { display: grid; align-items: center; grid-template-columns: minmax(5em, 1fr) 2fr auto; gap: .5em; padding: 3px 0; }
time { color: var(--muted); }
.row span { background: var(--line); }
i { display: block; height: 7px; background: var(--mint); }
.killed { background: #d78363; }
.swatch { display: inline-block; width: 14px; background: #54dafa; }
.airport { background: #ef98e7; }
.land { background: #ffbe50; }
</style>
