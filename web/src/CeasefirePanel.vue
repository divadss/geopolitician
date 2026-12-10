<script setup lang="ts">
import { ref } from 'vue'
import { request } from './api'
import type { CeasefireCase } from './api'

const props = defineProps<{
  cases: CeasefireCase[]; countryId: string; worldId: string; revision: number; editable: boolean
}>()
const emit = defineEmits<{ updated: []; country: [id: string, name: string] }>()
const durations = ref<Record<string, number>>({})
const pending = ref(false)
const error = ref('')
type Action = 'ceasefire-propose' | 'ceasefire-accept' | 'ceasefire-decline'

async function submit(kind: Action, disputeId: string, offerId?: string) {
  if (!props.editable || pending.value) return
  pending.value = true
  error.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind, ceasefire: {
        disputeId, countryId: props.countryId, expectedRevision: props.revision,
        days: kind === 'ceasefire-propose' ? (durations.value[disputeId] ?? 7) : undefined, offerId,
      } }),
    })
    emit('updated')
  } catch (reason) {
    error.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    pending.value = false
  }
}
</script>

<template>
  <section class="security-relation" aria-label="Ceasefire negotiations">
    <h3>Ceasefire negotiations</h3>
    <section v-for="item in cases" :key="item.id" class="security-relation" :aria-label="item.name + ' ceasefire'">
      <h4>{{ item.name }}</h4>
      <fieldset v-if="item.canPropose" class="formation-orders" :disabled="!editable || pending">
        <legend>Propose a ceasefire</legend>
        <label>
          Duration
          <select :value="durations[item.id] ?? 7" @change="durations[item.id] = Number(($event.target as HTMLSelectElement).value)">
            <option v-for="days in [7, 14, 30]" :key="days" :value="days">{{ days }} days</option>
          </select>
        </label>
        <button type="button" @click="submit('ceasefire-propose', item.id)">Propose ceasefire</button>
      </fieldset>
      <div v-for="entry in item.offers" :key="entry.offer.id" class="security-relation">
        <dl>
          <div><dt>Proposal</dt><dd>{{ entry.proposer }} to {{ entry.recipient }} · {{ entry.offer.proposedOn }}</dd></div>
          <div><dt>Duration</dt><dd>{{ entry.offer.days }} days</dd></div>
          <div><dt>Status</dt><dd>{{ entry.status }}</dd></div>
          <div v-if="entry.status === 'Awaiting response'"><dt>Respond before</dt><dd>{{ entry.offer.respondBy }}</dd></div>
          <div v-if="entry.offer.startsOn"><dt>Start</dt><dd>{{ entry.offer.startsOn }}</dd></div>
          <div v-if="entry.offer.endsOn"><dt>Agreed end</dt><dd>{{ entry.offer.endsOn }}</dd></div>
        </dl>
        <fieldset v-if="entry.canRespond" class="formation-orders" :disabled="!editable || pending">
          <legend>Respond to the ceasefire offer</legend>
          <button type="button" @click="submit('ceasefire-accept', item.id, entry.offer.id)">Accept ceasefire</button>
          <button type="button" @click="submit('ceasefire-decline', item.id, entry.offer.id)">Decline ceasefire</button>
        </fieldset>
      </div>
      <button type="button" class="text-button" @click="emit('country', item.counterpartId, item.counterpart)">
        View {{ item.counterpart }} diplomacy
      </button>
    </section>
    <p v-if="error" role="alert">{{ error }}</p>
  </section>
</template>
