<script setup lang="ts">
import type { FreightPort } from './api'
import { durationLabel, numberFormat } from './format'
import { shortMoney } from './money'
import { t } from './observer/locale'
import { localPlace } from './observer/place-names'

defineProps<{ port: FreightPort; country: string; marked: boolean }>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
</script>

<template>
  <button type="button" class="row terminal" :aria-pressed="marked" :title="t('Locate on map')">
    <span>
      {{ localPlace(port.name) }} · {{ country }}
      <small v-if="port.congestedMonths >= 2">{{ t('Consecutive months of congestion') }} · {{ port.congestedMonths }}</small>
      <small v-if="port.waitingUsd > 0">
        {{ t('Queue') }} · {{ shortMoney(port.waitingUsd, 'USD') }} · {{ durationLabel(Math.round(port.waitDays * 10) / 10, 'day') }}
      </small>
      <small v-if="port.expansionPaid != null">{{ t('Port expansion paid') }} · {{ percent(port.expansionPaid) }}</small>
      <small v-if="port.extraCapacity">{{ t('Capacity added') }} · +{{ percent(port.extraCapacity) }}</small>
    </span>
    <b :class="{warn:port.closed || port.waitingUsd > 0 || port.load >= .85}">
      {{ port.closed ? t('Closed') : percent(port.load) }}
    </b>
  </button>
</template>

<style scoped>
.terminal[aria-pressed=true] span {color:var(--mint);font-weight:600}
.terminal span {overflow-wrap:anywhere}
.terminal small {display:block;color:var(--muted);font-size:11px;font-weight:400}
.terminal b {flex:none}
.terminal b.warn {color:var(--bad)}
</style>
