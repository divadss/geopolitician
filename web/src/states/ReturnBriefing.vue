<script setup lang="ts">
import { computed } from 'vue'
import { dated, place, tx } from './catalog'
import { type agenda, measure } from './desk'
import type { Cabinet, Checkpoint } from './model'
import { label } from './standing'

const props = defineProps<{ cabinet: Cabinet; last?: Checkpoint; inbox: ReturnType<typeof agenda> }>()
const emit = defineEmits<{ open: []; locate: [id: string] }>()
const baseline = computed(() => props.last ?? props.cabinet.office.checkpoint)
const recent = computed(() => props.cabinet.office.continuity?.log.filter(l => l.on > baseline.value.on) ?? [])
const changes = computed(() => {
  const keys = ['approval','food','power','losses','fronts','output'] as const
  return keys.filter(k => props.cabinet.today[k] !== baseline.value[k]).map(k =>
    [label(k), measure(k, props.cabinet.today[k] - baseline.value[k], true)].join(' '))
})
const areas = computed(() => [...new Set([
  ...props.cabinet.office.minutes.filter(n => n.on > baseline.value.on && n.region).map(n => n.region!),
  ...recent.value.filter(n => n.reason === 'measure' && n.result === 'implemented' && n.subject).map(n => n.subject!),
])])
</script>

<template>
  <div v-if="inbox.reminders || cabinet.today.on > baseline.on" class="state-note return-briefing">
    <strong>{{ last ? tx('Since your last visit', 'Od poslední návštěvy') : tx('Since last review', 'Od poslední kontroly') }} · {{ dated(baseline.on) }}</strong>
    <p v-if="changes.length">{{ changes.join(' · ') }}</p>
    <p v-if="recent.length">{{ tx('Cabinet entries', 'Zápisy vlády') }} · {{ recent.length }} · {{ tx('Skipped or expired', 'Nevyřízené nebo prošlé') }} {{ recent.filter(e => ['expired', 'skipped'].includes(e.result)).length }}</p>
    <button v-for="id in areas" :key="id" type="button" class="state-text" @click="emit('locate', id)">{{ place(id) }}</button>
    <button type="button" class="state-text" @click="emit('open')">{{ tx('Standing orders', 'Stálé pokyny') }} <b v-if="inbox.reminders">({{ inbox.reminders }})</b> →</button>
  </div>
</template>
