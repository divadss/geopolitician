<script setup lang="ts">
import { durationLabel } from '../format'
import { computed, ref, watch } from 'vue'
import { dated, decimal, place } from './catalog'
import { term } from './actions'
import { explain } from './messages'
import type { Cabinet, Decision, Proposal } from './model'

const props = defineProps<{ offer: Proposal; cabinet: Cabinet; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision]; locate: [id: string] }>()
const incoming = computed(() => props.offer.recipient.country === props.cabinet.state.id)
const partner = computed(() => incoming.value ? props.offer.sender.country : props.offer.recipient.country)
const power = computed(() => props.cabinet.powers.find(a => a.id === props.offer.topic))
const left = computed(() => Math.round((Date.parse(props.offer.expires) - Date.parse(props.cabinet.state.date)) / 86400000))
const tooLate = computed(() => left.value <= (power.value?.days ?? 0))
const answering = computed(() => props.cabinet.office.agenda.some(m => m.talks?.offer === props.offer.id))
const alternatives = computed(() => {
  const x = props.offer
  if (x.topic === 'peace') {
    const district = props.cabinet.wars.find(w => w.id === x.dispute)?.districts?.find(d => d.regionId === x.region)
    return (x.region ? district?.disrupted ? ['return'] : ['return', 'civil', 'cede'] : ['week', 'fortnight', 'truce'])
      .filter(k => k !== x.clause)
  }
  const active = (kind: string) => props.cabinet.state.diplomacy.treaties.some(a => a.kind === kind && a.partner === partner.value &&
    !a.ended && (!a.expires || a.expires > props.cabinet.state.date))
  const options = ['banking', 'embassy']
  if (props.cabinet.frontier?.borders.some(b => b.country === partner.value && b.passage)) options.push('transit')
  if (x.clause === 'loan' && x.share > 25) options.unshift('loan')
  return options.filter(o => !active(o))
})
const mode = ref('')
const clause = ref('')
const share = ref(100)
const years = ref(0)
const lobby = ref(false)
const voting = computed(() => ['accept','counter'].includes(mode.value))
const unchanged = computed(() => mode.value === 'counter' && clause.value === props.offer.clause &&
  (clause.value === 'loan' ? share.value === props.offer.share : years.value === props.offer.years))
const blocked = computed(() => !power.value || !!power.value.obstacle || tooLate.value)
const labels: Record<string, string> = { accept: 'Submit for ratification', decline: 'Decline', withdraw: 'Withdraw offer', counter: 'Submit counterproposal' }
function choose(next: string) {
  mode.value = next
  lobby.value = false
  clause.value = next === 'counter' ? alternatives.value.find(x => x !== props.offer.clause) ?? alternatives.value[0] ?? '' : props.offer.clause
}
watch([clause, mode], () => {
  years.value = mode.value === 'counter' ? 0 : props.offer.years
  share.value = mode.value === 'counter' && clause.value === 'loan' ? props.offer.share - 25 : props.offer.share
})
function sign() {
  const x = props.offer
  if (!mode.value || props.busy || voting.value && (blocked.value || !clause.value || unchanged.value)) return
  const talks = { offer: x.id, response: mode.value }
  if (!voting.value) emit('submit', { action: x.topic, talks })
  else {
    const counter = mode.value === 'counter'
    emit('submit', {
      action: x.topic, target: x.dispute ?? partner.value, option: clause.value, confirm: true, lobby: lobby.value,
      region: counter && x.topic === 'treaty' ? undefined : x.region ?? undefined,
      talks: { ...talks, years: counter ? years.value : x.years,
        share: counter ? clause.value === 'loan' ? share.value : 100 : x.share },
    })
  }
  mode.value = ''
}
</script>

<template>
  <article class="state-file" data-testid="joint-proposal">
    <div class="state-row">
      <h4>{{ term(offer.clause) }} · {{ place(partner) }}</h4>
      <time :datetime="offer.expires">{{ 'Expires' }} {{ dated(offer.expires) }}</time>
    </div>
    <small>{{ incoming ? 'Received' : 'Sent' }} {{ dated(offer.offered) }} · {{ 'Version' }} {{ offer.round }} ·
      {{ 'Domestic approval' }} · {{ place(offer.sender.country) }} ({{ term(offer.sender.authority) }})</small>
    <p v-if="offer.region">
      <button type="button" class="state-text" @click="emit('locate', offer.region)">{{ place(offer.region) }}</button>
      <template v-if="offer.clause === 'guarantee'"> · {{ 'Beneficiary' }} {{ place(offer.applicant) }}</template>
    </p>
    <small v-if="offer.topic === 'peace' && offer.region">{{ offer.clause === 'cede'
      ? 'The occupying state receives sovereignty and taxes at the first accounting boundary after peace.'
      : offer.clause === 'civil' ? 'Civil administration changes at peace. Sovereignty and taxes stay with the current authorities.'
        : 'Peace restores control to the sovereign state.' }}</small>
    <p v-if="offer.amountUsd">{{ 'Borrower' }} · {{ place(offer.applicant) }} · {{ decimal(offer.amountUsd) }} {{ 'million USD' }}</p>
    <p v-if="['transit','banking','embassy'].includes(offer.clause)">
      {{ 'Treaty duration' }} · <template v-if="offer.years">{{ durationLabel(offer.years, 'year') }}</template>
      <template v-else>Indefinite</template>
    </p>
    <small v-if="answering">Awaiting domestic approval.</small>
    <small v-else-if="incoming && tooLate" class="state-negative">There is no longer time to ratify this offer.</small>
    <small v-else-if="incoming && power?.obstacle">{{ explain(power.obstacle) }}</small>
    <small v-else-if="incoming && power">
      {{ term(power.authority) }} · {{ durationLabel(power.days, 'day') }}
      <template v-if="power.approval"> · {{ power.approval.required }} / {{ power.approval.members }}
        <template v-if="power.approval.upperRequired"> · {{ power.approval.upperRequired }} / {{ power.approval.upperMembers }}</template>
      </template>
    </small>
    <small v-else>Waiting for the other government. Silence ends the talks.</small>
    <div v-if="!mode" class="state-actions">
      <template v-if="incoming && !answering">
        <button type="button" :disabled="busy || blocked" class="primary" @click="choose('accept')">Accept</button>
        <button v-if="offer.round < 6 && alternatives.length" type="button" :disabled="busy || blocked" @click="choose('counter')">Counterproposal</button>
        <button type="button" :disabled="busy" @click="choose('decline')">Decline</button>
      </template>
      <button v-else-if="!incoming" type="button" :disabled="busy" @click="choose('withdraw')">Withdraw offer</button>
    </div>
    <form v-else @submit.prevent="sign">
      <template v-if="mode === 'counter'">
        <div class="state-fields">
          <label>Counterproposal
            <select v-model="clause" required>
              <option v-for="k in alternatives" :key="k" :value="k">{{ term(k) }}</option>
            </select>
          </label>
          <label v-if="clause === 'loan'">Principal
            <select v-model="share" required>
              <option v-for="s in [25,50,75].filter(s => s < offer.share)" :key="s" :value="s">
                {{ decimal(offer.amountUsd * s / offer.share) }} {{ 'million USD' }}
              </option>
            </select>
          </label>
          <label v-else-if="offer.topic === 'treaty'">Treaty duration
            <select v-model="years">
              <option :value="0">Indefinite</option>
              <option v-for="y in [1,3,5]" :key="y" :value="y">{{ durationLabel(y, 'year') }}</option>
            </select>
          </label>
        </div>
        <small>Changing the text requires fresh approval in both countries.</small>
      </template>
      <p v-else-if="!voting">This closes the offer for both countries.</p>
      <p v-else>Approval will bind both governments to this version.</p>
      <label v-if="voting && power?.approval" class="state-check">
        <input v-model="lobby" type="checkbox" :disabled="cabinet.office.leader.capital < 10">
        Negotiate with undecided members · {{ 'Political capital' }} −10
      </label>
      <div class="state-actions">
        <button type="submit" class="primary" :disabled="busy || voting && (unchanged || blocked)">{{ labels[mode] }}</button>
        <button type="button" @click="mode = ''">Cancel</button>
      </div>
    </form>
  </article>
</template>
