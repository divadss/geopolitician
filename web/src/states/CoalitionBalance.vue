<script setup lang="ts">
import { computed } from 'vue'
import type { Cabinet, CoalitionSeat } from './model'

const props = defineProps<{ cabinet: Cabinet; members: CoalitionSeat[] }>()
const seats = computed(() => new Map(props.cabinet.people.parties?.map(p => [p.id, p.seats])))
const own = computed(() => seats.value.get(props.cabinet.office.party ?? '') ?? 0)
const size = computed(() => props.cabinet.people.seats)
const required = computed(() => Math.floor(size.value / 2) + 1)
const sum = (outside: boolean) => props.members.reduce((n, m) =>
  n + (outside === m.outside ? seats.value.get(m.party) ?? 0 : 0), 0)
const ruling = computed(() => own.value + sum(false))
const supply = computed(() => sum(true))
</script>

<template>
  <div v-if="size" class="coalition-balance" data-testid="coalition-balance">
    <div class="state-row">
      <b>{{ cabinet.people.party }} · {{ own }}</b>
      <span>{{ 'Votes required' }} {{ required }} / {{ size }}</span>
    </div>
    <div class="seat-count" aria-hidden="true">
      <i :style="{ width: 100 * ruling / size + '%' }" />
      <i :style="{ width: 100 * supply / size + '%' }" />
    </div>
    <div class="state-row" aria-live="polite">
      <small>{{ 'Cabinet' }} {{ ruling }} · {{ 'Outside support' }} {{ supply }}</small>
      <b :class="ruling + supply >= required ? 'state-positive' : 'state-negative'">{{ ruling + supply }} / {{ size }}</b>
    </div>
  </div>
</template>

<style scoped>
.seat-count { background:var(--line); display:flex; position:relative; height:7px; overflow:hidden }
.seat-count::after { position:absolute; left:50%; inset-block:0; border-left:2px solid var(--panel); content:'' }
.seat-count i { background:var(--mint) }
.seat-count i + i { background:repeating-linear-gradient(45deg, var(--mint) 0 2px, var(--raised) 2px 4px) }
</style>
