<script setup lang="ts">
import { ref } from 'vue'
import { request } from './api'
import type { TradeAction, TradeDocket } from './api'

const props = defineProps<{
  docket: TradeDocket; countryId: string; worldId: string; revision: number; editable: boolean
}>()
const emit = defineEmits<{ updated: []; country: [id: string, name: string] }>()
const pending = ref(false)
const error = ref('')
const labels: Record<TradeAction, string> = {
  'trade-request': 'Request consultations',
  'trade-reply': 'Reply to the request',
  'trade-talk': 'Begin consultations',
  'trade-agree': 'Confirm settlement',
  'trade-panel': 'Request a panel',
}

async function submit(kind: TradeAction, caseId: string) {
  if (pending.value || !props.editable) return
  pending.value = true
  error.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind, trade: {
        countryId: props.countryId, caseId, expectedRevision: props.revision,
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
  <section class="security-relation" aria-label="Trade dispute settlement">
    <h3>Trade dispute settlement</h3>
    <dl v-if="docket.forums.length">
      <div v-for="forum in docket.forums" :key="forum.id">
        <dt>{{ forum.name }}</dt>
        <dd v-if="forum.member">Member<template v-if="forum.memberSince"> since {{ forum.memberSince }}</template></dd>
        <dd v-else>No membership on this date</dd>
        <dd v-if="forum.source"><a :href="forum.source" target="_blank" rel="noopener noreferrer">Membership source</a></dd>
      </div>
    </dl>
    <section v-for="item in docket.cases" :key="item.id" class="security-relation">
      <h4>{{ item.title }}</h4>
      <p>{{ item.complainantName }} (complainant) · {{ item.respondentName }} (respondent)</p>
      <p v-if="item.historicalRequest">
        <a v-if="item.source" :href="item.source" target="_blank" rel="noopener noreferrer">Historical case record</a>
        <span> · Decisions below are simulated.</span>
      </p>
      <p v-else>Simulated case</p>
      <dl v-if="item.progress">
        <div><dt>Consultations requested</dt><dd>{{ item.progress.requestedOn }}</dd></div>
        <div v-if="item.progress.repliedOn"><dt>Reply filed</dt><dd>{{ item.progress.repliedOn }}</dd></div>
        <div v-if="item.progress.talksOn"><dt>Consultations began</dt><dd>{{ item.progress.talksOn }}</dd></div>
        <div v-if="item.progress.complainantAgreedOn">
          <dt>{{ item.complainantName }} confirmed settlement</dt><dd>{{ item.progress.complainantAgreedOn }}</dd>
        </div>
        <div v-if="item.progress.respondentAgreedOn">
          <dt>{{ item.respondentName }} confirmed settlement</dt><dd>{{ item.progress.respondentAgreedOn }}</dd>
        </div>
        <div v-if="item.progress.settledOn"><dt>Settled by agreement</dt><dd>{{ item.progress.settledOn }}</dd></div>
        <div v-else-if="item.progress.panelRequestedOn"><dt>Panel requested</dt><dd>{{ item.progress.panelRequestedOn }}</dd></div>
        <div v-else><dt>Earliest panel request under current status</dt><dd>{{ item.progress.panelEligibleOn }}</dd></div>
      </dl>
      <p v-else-if="!item.standing">Both governments need current membership to request consultations.</p>
      <p v-else>Awaiting a request for consultations.</p>
      <fieldset v-if="item.actions.length" class="formation-orders" :disabled="!editable || pending">
        <legend>Available steps</legend>
        <button v-for="action in item.actions" :key="action" type="button" @click="submit(action, item.id)">{{ labels[action] }}</button>
      </fieldset>
      <button
        v-if="!item.progress?.settledOn && !item.progress?.panelRequestedOn"
        type="button" class="text-button" @click="emit('country', item.counterpartId, item.counterpart)"
      >
        Open {{ item.counterpart }} diplomacy
      </button>
    </section>
    <template v-if="docket.archive.length">
      <h4>Historical WTO cases</h4>
      <details v-for="item in docket.archive" :key="item.id">
        <summary>{{ item.title }}</summary>
        <p>{{ item.complainant }} (complainant) · {{ item.respondent }} (respondent)</p>
        <dl>
          <div v-for="milestone in item.milestones" :key="milestone.on + '/' + milestone.title">
            <dt>{{ milestone.title }}</dt>
            <dd>{{ milestone.on }}<template v-if="milestone.detail"> · {{ milestone.detail }}</template>
              <a :href="milestone.source" target="_blank" rel="noopener noreferrer"> Source</a>
            </dd>
          </div>
        </dl>
      </details>
    </template>
    <p v-if="error" role="alert">{{ error }}</p>
  </section>
</template>
