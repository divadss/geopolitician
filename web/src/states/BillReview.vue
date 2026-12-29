<script setup lang="ts">
import type { Approval, Note } from './model'
defineProps<{ original?: Note; rule?: Approval }>()
</script>

<template>
  <table v-if="original?.votes != null || rule" data-testid="bill-review">
    <thead>
      <tr>
        <th>First vote</th>
        <th>Votes in favour</th>
        <th>Votes required</th>
        <th v-if="rule">To override a veto</th>
      </tr>
    </thead>
    <tbody>
      <tr>
        <th scope="row">{{ original?.chambers || rule?.upperMembers ? 'Lower chamber' : 'Parliament' }}</th>
        <td>{{ original?.chambers?.lowerVotes ?? original?.votes ?? '—' }}</td>
        <td>{{ original?.chambers?.lowerRequired ?? original?.required ?? '—' }}</td>
        <td v-if="rule"><b>{{ rule.members ? rule.required : '—' }}</b></td>
      </tr>
      <tr v-if="original?.chambers || rule?.upperMembers">
        <th scope="row">Upper chamber</th>
        <td>{{ original?.chambers?.upperVotes ?? '—' }}</td>
        <td>{{ original?.chambers?.upperRequired ?? '—' }}</td>
        <td v-if="rule"><b>{{ rule.upperMembers ? rule.upperRequired : '—' }}</b></td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
table { margin-block:8px; table-layout:fixed }
th, td { vertical-align:bottom; text-align:right; font-size:.92em; padding-inline:4px }
th:first-child { text-align:left }
</style>
