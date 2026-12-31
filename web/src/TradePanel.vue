<script setup lang="ts">
import CountryField from './CountryField.vue'
import { copy } from './folio'
import { localCountry } from './observer/place-names'
import { displayCountry } from './observer/preferences'
import { t } from './observer/locale'
import { durationLabel, numberFormat } from './format'
import { ref } from 'vue'
import { request } from './api'
import type { TradeAction, TradeDocket } from './api'

const props = defineProps<{
  docket: TradeDocket; countryId: string; worldId: string; revision: number; editable: boolean
}>()
const emit = defineEmits<{ updated: []; country: [id: string, name: string] }>()
const pending = ref(false)
const error = ref('')
const respondent = ref('')
const numbers = numberFormat({ maximumFractionDigits: 2 })
const dollars = numberFormat({ style: 'currency', currency: 'USD', maximumFractionDigits: 4 })
const labels: Record<TradeAction, string> = {
  'trade-request': 'Request consultations',
  'trade-reply': 'Reply to the request',
  'trade-talk': 'Begin consultations',
  'trade-agree': 'Confirm settlement',
  'trade-panel': 'Request a panel',
  'trade-appeal': 'File an appeal',
  'trade-implement': 'Implement the finding',
  'trade-review': 'Request a compliance review',
}

async function submit(kind: TradeAction, caseId: string, respondentId?: string) {
  if (pending.value || !props.editable) return
  pending.value = true
  error.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind, trade: {
        countryId: props.countryId, caseId, expectedRevision: props.revision, respondentId,
      } }),
    })
    if (respondentId) respondent.value = ''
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
      </div>
    </dl>
    <form
      v-if="editable && docket.consultationPartners?.length"
      @submit.prevent="submit('trade-request', 'modeled-wto-' + countryId + '-' + respondent, respondent)"
    >
      <label>
        Consultation partner
        <CountryField>
          <select v-model="respondent" required>
            <option value="" disabled>Choose a WTO member</option>
            <option v-for="partner in docket.consultationPartners" :key="partner.id" :value="partner.id">{{ displayCountry(partner) }}</option>
          </select>
        </CountryField>
      </label>
      <button type="submit" :disabled="pending || !respondent">Open consultations</button>
    </form>
    <section v-for="item in docket.cases" :key="item.id" class="security-relation" :aria-label="t(item.title)">
      <h4>{{ item.title }}</h4>
      <p>{{ localCountry(item.complainantName) }} (complainant) · {{ localCountry(item.respondentName) }} (respondent)</p>
      <dl v-if="item.progress">
        <div><dt>Consultations requested</dt><dd>{{ item.progress.requestedOn }}</dd></div>
        <div><dt>Dispute duration</dt><dd>{{ durationLabel(item.elapsedDays ?? 0, 'day') }}</dd></div>
        <div v-if="item.progress.repliedOn"><dt>Reply filed</dt><dd>{{ item.progress.repliedOn }}</dd></div>
        <div v-if="item.progress.talksOn"><dt>Consultations began</dt><dd>{{ item.progress.talksOn }}</dd></div>
        <div v-if="item.progress.complainantAgreedOn">
          <dt>{{ localCountry(item.complainantName) }} confirmed settlement</dt><dd>{{ item.progress.complainantAgreedOn }}</dd>
        </div>
        <div v-if="item.progress.respondentAgreedOn">
          <dt>{{ localCountry(item.respondentName) }} confirmed settlement</dt><dd>{{ item.progress.respondentAgreedOn }}</dd>
        </div>
        <div v-if="item.progress.settledOn"><dt>Settled by agreement</dt><dd>{{ item.progress.settledOn }}</dd></div>
        <div v-else-if="item.progress.panelRequestedOn"><dt>Panel requested</dt><dd>{{ item.progress.panelRequestedOn }}</dd></div>
        <div v-else><dt>Earliest panel request under current status</dt><dd>{{ item.progress.panelEligibleOn }}</dd></div>
        <template v-if="item.progress.panel">
          <div><dt>Panel established</dt><dd>{{ item.progress.panel.establishedOn }}</dd></div>
          <div v-if="item.progress.panel.reportedOn">
            <dt>Report circulated</dt><dd>{{ item.progress.panel.reportedOn }} · {{ item.progress.panel.finding }}</dd>
          </div>
          <template v-if="item.progress.panel.appeal">
            <div>
              <dt>Appeal filed</dt>
              <dd>{{ item.progress.panel.appeal.filedOn }} · {{ item.progress.panel.appeal.filedBy === item.complainant ? localCountry(item.complainantName) : localCountry(item.respondentName) }}</dd>
            </div>
            <div v-if="item.progress.panel.appeal.reportedOn">
              <dt>Appeal report circulated</dt>
              <dd>{{ item.progress.panel.appeal.reportedOn }} · {{ item.progress.panel.appeal.finding }}</dd>
            </div>
          </template>
          <div v-if="item.progress.panel.adoptedOn">
            <dt>{{ item.progress.panel.appeal ? 'Appeal report adopted' : 'Report adopted' }}</dt>
            <dd>{{ item.progress.panel.adoptedOn }}</dd>
          </div>
          <div v-if="item.progress.panel.implementationDueOn">
            <dt>Implementation due</dt>
            <dd>{{ item.progress.panel.implementationDueOn }}<template v-if="item.implementationOverdue"> · Overdue</template></dd>
          </div>
          <div v-if="item.progress.panel.implementationOrderedOn && !item.progress.panel.implementedOn">
            <dt>Implementation ordered</dt><dd>{{ item.progress.panel.implementationOrderedOn }}</dd>
          </div>
          <div v-if="item.progress.panel.implementedOn">
            <dt>Measure withdrawn</dt><dd>{{ item.progress.panel.implementedOn }}</dd>
          </div>
          <template v-for="review in item.progress.panel.reviews ?? []" :key="review.filedOn">
            <div><dt>Compliance review requested</dt><dd>{{ review.filedOn }}</dd></div>
            <div v-if="review.reportedOn">
              <dt>Compliance report</dt>
              <dd>{{ review.reportedOn }} · {{ review.compliant ? 'Measure no longer in force' : 'Measure remains in force' }}</dd>
            </div>
          </template>
          <div v-if="item.progress.panel.closedOn"><dt>Case closed</dt><dd>{{ item.progress.panel.closedOn }}</dd></div>
        </template>
      </dl>
      <p v-else-if="!item.standing">Both governments need current membership to request consultations.</p>
      <p v-else>Awaiting a request for consultations.</p>
      <details v-if="item.impact">
        <summary>Monthly trade impact</summary>
        <p>{{ item.impact.month.slice(0, 7) }} · {{ localCountry(item.respondentName) }} → {{ localCountry(item.complainantName) }}</p>
        <dl>
          <div><dt>Route capacity</dt><dd>{{ numbers.format(item.impact.capacity) }} / {{ numbers.format(item.impact.capacityWithoutRestriction) }} units without the measure</dd></div>
          <div><dt>Delivered</dt><dd>{{ numbers.format(item.impact.delivered) }} / {{ numbers.format(item.impact.deliveredWithoutRestriction) }} units without the measure</dd></div>
          <div><dt>Export receipts forgone</dt><dd>{{ dollars.format(item.impact.lostExportReceiptsUsd) }}</dd></div>
          <div><dt>Extra cost to replace missing imports</dt><dd>{{ dollars.format(item.impact.extraReplacementCostUsd) }}</dd></div>
        </dl>
      </details>
      <fieldset v-if="item.actions.length" class="formation-orders" :disabled="!editable || pending">
        <legend>Available steps</legend>
        <button v-for="action in item.actions" :key="action" type="button" @click="submit(action, item.id)">{{ labels[action] }}</button>
      </fieldset>
      <button
        v-if="!item.progress?.settledOn && !item.progress?.panel?.closedOn"
        type="button" class="text-button" @click="emit('country', item.counterpartId, item.counterpart)"
      >
        {{ copy('View ' + item.counterpart + ' trade cases', 'Obchodní spory · ' + displayCountry({id:item.counterpartId, name:item.counterpart})) }}
      </button>
    </section>
    <template v-if="docket.archive.length">
      <h4>Historical WTO cases</h4>
      <details v-for="item in docket.archive" :key="item.id">
        <summary>{{ item.title }}</summary>
        <p>{{ localCountry(item.complainant) }} (complainant) · {{ localCountry(item.respondent) }} (respondent)</p>
        <dl>
          <div v-for="milestone in item.milestones" :key="milestone.on + '/' + milestone.title">
            <dt>{{ milestone.title }}</dt>
            <dd>{{ milestone.on }}<template v-if="milestone.detail"> · {{ milestone.detail }}</template></dd>
          </div>
        </dl>
      </details>
    </template>
    <p v-if="error" role="alert">{{ error }}</p>
  </section>
</template>
