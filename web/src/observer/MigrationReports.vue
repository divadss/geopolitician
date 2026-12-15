<script setup lang="ts">
import { reportText } from './reports'
import { computed } from 'vue'
import type { WorldEvent } from '../api'

const props = defineProps<{ reports: WorldEvent[]; locationName:(id:string)=>string }>()
defineEmits<{ story:[event: WorldEvent]; trace:[id: string] }>()
const entries = computed(() => props.reports.filter(r => r.type === 'war_entry'))
const accepted = computed(() => new Set(entries.value.map(r => r.causeId)))
const visible = computed(() => props.reports.filter(r => !accepted.value.has(r.id)))
const heading = computed(() => {
  const type = props.reports[0]?.type
  if (type === 'war_entry' || type === 'negotiation') return entries.value.length === visible.value.length ? 'Countries joining' : 'Decisions on participation'
  if (type === 'foreign_response' || type === 'allied_refusal') return 'Allied responses'
  if (type === 'coalition_joined' || type === 'coalition_left') return 'Regional participation changes'
  return 'Monthly migration reports'
})
</script>

<template>
  <details>
    <summary><span>{{ heading }}</span> · {{ visible.length }} · {{ reports[0]?.date.slice(0, heading === 'Monthly migration reports' ? 7 : 10) }}</summary>
    <ul>
      <li v-for="report in visible" :key="report.id">
        <button @click="$emit('story', report)">{{ locationName(heading === 'Monthly migration reports' ? report.regionId ?? report.countryId : report.type === 'negotiation' ? report.partnerCountryId ?? report.countryId : report.countryId) }} · {{ report.date }}</button>
        <strong v-if="report.type !== 'residential_migration'">{{ report.title }}</strong>
        <p>{{ reportText(report.explanation) }}</p>
        <button v-if="report.causeId" @click="$emit('trace', report.id)">Trace causes</button>
      </li>
    </ul>
  </details>
</template>
