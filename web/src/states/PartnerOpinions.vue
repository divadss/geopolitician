<script setup lang="ts">
import { numberFormat } from '../format'
import { tx } from './catalog'
import type { PartnerOpinion } from './model'

defineProps<{ opinion: PartnerOpinion }>()
const directions = ['fromPartner', 'towardPartner'] as const
const score = numberFormat({ signDisplay: 'exceptZero', maximumFractionDigits: 0 })
const size = (n: number) => Math.min(50, Math.abs(n) / 2) + '%'
</script>

<template>
  <div class="partner-opinions">
    <div v-for="direction in directions" :key="direction" :data-opinion="direction">
      <span>{{ direction === 'fromPartner' ? tx('Their view', 'Oni o nás') : tx('Our view', 'My o nich') }}</span>
      <span aria-hidden="true" class="opinion-track">
        <i :class="{ adverse: opinion[direction] < 0 }" :style="{ width: size(opinion[direction]) }" />
      </span>
      <b>{{ score.format(opinion[direction]) }}</b>
    </div>
  </div>
</template>

<style scoped>
.partner-opinions { display: grid; gap: .18em; font-variant-numeric: tabular-nums }
.partner-opinions > div {
  display: grid; grid-template-columns: 5em minmax(0, 1fr) 3.3em; align-items: center;
  font-size: .9em; line-height: 1.35; color: var(--muted);
}
.partner-opinions b { text-align: right; color: var(--text); font-weight: 600 }
.opinion-track { position: relative; background: var(--line); height: 4px }
.opinion-track::after {
  content: ''; position: absolute; left: 50%; width: 1px; top: -2px; bottom: -2px; background: var(--muted);
}
.opinion-track i { position: absolute; inset: 0 auto 0 50%; background: var(--ok) }
.opinion-track i.adverse { left: auto; right: 50%; background: var(--bad) }
</style>
