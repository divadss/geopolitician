<script setup lang="ts">
import type { LogisticsDepot } from './api'
import { depotStatus } from './logistics'

defineProps<{ status: LogisticsDepot['status'] }>()
</script>

<template>
  <svg class="depot-icon" width="20" height="20" viewBox="-2 -2 24 24" aria-hidden="true">
    <rect x="-2" y="-2" width="24" height="24" rx="3" :fill="depotStatus[status].color" />
    <path
      :d="depotStatus[status].path" :stroke="status === 'Shortage' ? '#3d3307' : 'white'"
      stroke-width="2.1" stroke-linejoin="round" stroke-linecap="round" fill="none"
    />
  </svg>
</template>

<style scoped>
.depot-icon { flex:none; vertical-align:middle; }
</style>
