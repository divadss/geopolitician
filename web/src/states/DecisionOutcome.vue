<script setup lang="ts">
import { decisionReason, tally, term } from './actions'
import { decimal } from './catalog'
import type { Note } from './model'
import { incidentName } from './transitions'

defineProps<{ n: Note; currency?: string }>()
</script>

<template>
  <span>{{ term(n.result) }}</span>
  <small v-if="n.result !== 'clearance' && (n.result !== 'filed' || n.reason === 'cabinet') && n.reason !== n.authority && n.reason !== n.option">
    {{ n.result === 'crisis' ? incidentName(n.reason) : decisionReason(n) }}
  </small>
  <template v-if="n.chambers">
    <small>{{ 'Lower chamber' }} · {{ tally(n.chambers.lowerVotes, n.chambers.lowerRequired) }}</small>
    <small>{{ 'Upper chamber' }} · {{ tally(n.chambers.upperVotes, n.chambers.upperRequired) }}</small>
  </template>
  <small v-else-if="n.votes != null && n.required != null">
    {{ n.action === 'programme' ? n.votes + ' / ' + n.required : tally(n.votes, n.required) }}
  </small>
  <small v-if="n.cost">{{ decimal(n.cost) }} {{ 'million' }} {{ currency }}</small>
</template>
