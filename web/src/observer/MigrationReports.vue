<script setup lang="ts">
import type { WorldEvent } from '../api'

defineProps<{ reports: WorldEvent[]; locationName:(id:string)=>string }>()
defineEmits<{ story:[event: WorldEvent]; trace:[id: string] }>()
</script>

<template>
  <details>
    <summary><span>Monthly migration reports</span> · {{ reports.length }}</summary>
    <ul>
      <li v-for="report in reports" :key="report.id">
        <button @click="$emit('story', report)">{{ locationName(report.regionId ?? report.countryId) }} · {{ report.date }}</button>
        <strong v-if="report.type === 'political_migration'">{{ report.title }}</strong>
        <p>{{ report.explanation }}</p>
        <button v-if="report.causeId" @click="$emit('trace', report.id)">Trace causes</button>
      </li>
    </ul>
  </details>
</template>
