<script setup lang="ts">
import { term } from './actions'
import type { Approval } from './model'

defineProps<{ rule: Approval }>()
</script>

<template>
  <div v-if="rule.members" class="state-row state-threshold" data-testid="approval">
    <small>Votes required</small>
    <span>{{ rule.upperMembers ? 'Lower chamber' : term(rule.body) }} <b>{{ rule.required }} / {{ rule.members }}</b></span>
    <span v-if="rule.upperMembers">{{ term('upper') }} <b>{{ rule.upperRequired }} / {{ rule.upperMembers }}</b></span>
  </div>
</template>
