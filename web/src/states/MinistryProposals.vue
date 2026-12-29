<script setup lang="ts">
import { chapter, dated, place, tx } from './catalog'
import { term, topic } from './actions'
import { nationalAction, nationalDetail } from './national'
import type { Appointment, Decision } from './model'

defineProps<{ agenda: Appointment['agenda']; busy: boolean }>()
defineEmits<{ submit: [decision: Decision] }>()
</script>

<template>
  <div v-if="agenda.some(m => m.stage === 'clearance')" class="state-note minister-files">
    <b>{{ tx('Ministerial proposals', 'Návrhy ministrů') }}</b>
    <div v-for="m in agenda.filter(x => x.stage === 'clearance')" :key="m.id" class="state-row">
      <span>
        {{ topic(m.action) }}
        <template v-if="m.action === 'budget'"> · {{ chapter(m.option!) }} → {{ chapter(m.target!) }}</template>
        <template v-if="m.action === 'tax' || m.action === 'budget'"> · {{ m.value }} %</template>
        <template v-if="m.action === 'treaty'"> · {{ place(m.target) }} · {{ term(m.option) }}</template>
        <template v-if="m.action === 'peace'"> · {{ m.target }} · {{ term(m.option) }}</template>
        <template v-if="nationalAction(m.action)"> · {{ nationalDetail(m) }}
          <template v-if="m.target && m.action !== 'procurement'"> · {{ m.target }}</template>
        </template>
        <small>{{ tx('Expires', 'Vyprší') }} {{ dated(m.review) }}</small>
      </span>
      <div class="state-actions">
        <button type="button" :disabled="busy" @click="$emit('submit', { action: 'clearance', target: m.id, option: 'reject', confirm: true })">{{ tx('Reject', 'Odmítnout') }}</button>
        <button type="button" class="primary" :disabled="busy" @click="$emit('submit', { action: 'clearance', target: m.id, option: 'approve', confirm: true })">{{ tx('Approve submission', 'Schválit předložení') }}</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.minister-files { max-height: 23dvh; overflow: auto; flex: none }
</style>
