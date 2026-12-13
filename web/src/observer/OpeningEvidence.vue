<script setup lang="ts">
import type { Region } from '../api'

defineProps<{ region: Region; evidence: NonNullable<Region['openingEvidence']> }>()
</script>

<template>
  <details class="overview-disclosure evidence">
    <summary><span>Opening sources and estimates</span> · {{ evidence.year }} · {{ evidence.country }}</summary>
    <p>These are inputs to the simulation. Later values reflect simulated changes.</p>
    <div
      v-for="row in [
        { label: 'GDP per capita', source: evidence.nationalGdp, local: evidence.outputSource },
        { label: 'Education coverage', source: evidence.education, local: null },
        { label: 'Purchasing power', source: evidence.consumption, local: evidence.incomeSource },
      ]" :key="row.label"
    >
      <h4>{{ row.label }} · {{ region.id }}</h4>
      <p v-if="row.label === 'GDP per capita'">
        {{ row.local ? 'Regional GDP shares rescaled to the national total.' : 'Model estimate of the regional share of national GDP.' }}
        <span>Annualized real output divided by current residents.</span>
      </p>
      <p v-else-if="row.label === 'Education coverage'">Estimated school coverage using secondary enrollment as a proxy.</p>
      <p v-else>{{ row.local ? 'Consumption index adjusted for regional disposable income per resident.' : 'Regional estimate based on national household consumption.' }}</p>
      <p v-if="row.local"><a :href="row.local" target="_blank" rel="noopener noreferrer">Regional source</a> · {{ evidence.year }}</p>
      <template v-if="row.source">
        <a :href="row.source.url" target="_blank" rel="noopener noreferrer">{{ row.source.name }}</a>
        <p>{{ row.source.matches ? 'National figure matches the period reference.' : 'National figure differs from the period reference.' }}</p>
      </template>
      <p v-else class="missing">Scenario estimate. No matching national observation in the opening data.</p>
    </div>
  </details>
</template>

<style scoped>
.evidence { margin-block: .6rem; }
.evidence div { border-inline-start: 2px solid var(--line); padding-inline-start: .7rem; margin-block: .9rem; }
.evidence p { margin-block: .25rem; }
.evidence a { color: var(--mint); overflow-wrap: anywhere; }
.missing { color: var(--gold); }
</style>
