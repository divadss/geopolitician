<script setup lang="ts">
import { computed, ref } from 'vue'
import { durationLabel } from '../format'
import { change, dated, days, decimal, place, tx } from './catalog'
import { decisionDetail, defaultAction, fiscalText, procedure, subject, term, topic } from './actions'
import { explain } from './messages'
import { adjustment } from './transfers'
import type { Appointment, Cabinet, Decision, Motion } from './model'
import BillReview from './BillReview.vue'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{
  m: Appointment['agenda'][number] & Partial<Motion>
  cabinet?: Cabinet
  appointment?: Appointment
  active: boolean
  busy: boolean
  today: string
  currency?: string
  opponent?: string
}>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const refuse = ref(false)
const reviewing = ref(false)
const reason = ref('unfunded')
const rule = computed(() => props.cabinet && procedure(props.cabinet, props.m))
const remaining = computed(() => days(props.today, props.m.review))
const actionable = computed(() => props.active && ['assent', 'clearance', 'request'].includes(props.m.stage))
const detail = computed(() => decisionDetail(props.m, props.cabinet))
const budget = computed(() => props.cabinet?.finances ?? props.appointment)
const rate = computed(() => {
  if (props.m.action === 'tax' && budget.value) return budget.value.incomeTaxRate * 100
  if (props.m.action !== 'levy') return
  const powers = props.cabinet?.powers ?? props.appointment?.powers
  return powers?.find(p => p.id === 'levy')?.choices?.find(c => c.option === props.m.option)?.observed
})
const moved = computed(() => {
  const { action, option, target, value } = props.m
  if (action !== 'budget' || !option || !target || !budget.value?.chapters) return
  return adjustment(target, budget.value.chapters, { source: option, destination: target, share: value })
})
const other = computed(() => {
  const { action, target } = props.m
  if (!target || ['budget', 'plan', 'procurement'].includes(action)) return ''
  if (props.m.counterparty) return place(props.m.counterparty)
  return props.cabinet ? subject(props.cabinet, target, action) : props.opponent ? place(props.opponent) : place(target)
})
function reviewBill(option: 'sign' | 'return') {
  if (props.busy || !reviewing.value) return
  reviewing.value = false
  emit('submit', { action: 'assent', target: props.m.id, option, confirm: true })
}
function refusal() {
  emit('submit', { action: 'answer', target: props.m.action, option: reason.value })
  refuse.value = false
}
</script>

<template>
  <article class="state-file office-motion" :data-stage="m.stage">
    <div class="state-row">
      <h4>{{ topic(m.action) }}<template v-if="other"> · {{ other }}</template></h4>
      <time :datetime="m.review" :class="{ 'state-negative': actionable && remaining <= 3 }">
        <OfficeIcon name="clock" />{{ dated(m.review) }}
        <template v-if="actionable"> · {{ remaining > 0 ? durationLabel(remaining, 'day') : tx('Today', 'Dnes') }}</template>
      </time>
    </div>
    <p v-if="['budget','plan'].includes(m.action) || (m.action === 'tax' && rate == null)">{{ fiscalText(m.action, m.target, m) }}</p>
    <p v-else-if="m.action === 'restore' && m.region">{{ place(m.region) }} · {{ 'Occupation' }} · {{ place(m.withdrawal?.controller) }}</p>
    <p v-else-if="detail">
      {{ detail }}
      <template v-if="m.talks?.years"> · {{ durationLabel(m.talks.years, 'year') }}</template>
    </p>
    <div v-if="rate != null || moved != null" class="motion-comparison">
      <template v-if="rate != null">
        <span>{{ tx('Current', 'Nyní') }} <b>{{ decimal(rate) }} %</b></span>
        <span v-if="m.action === 'tax'">{{ tx('Proposed', 'Návrh') }} <b>{{ decimal(m.value) }} %</b></span>
        <span>{{ tx('Difference', 'Rozdíl') }} <b>{{ change(m.value - rate) }}{{ tx(' pp', ' p. b.') }}</b></span>
      </template>
      <span v-else-if="moved != null">
        {{ tx('Transfer at current appropriations', 'Přesun podle platného rozpočtu') }}
        <b>{{ decimal(moved) }} {{ tx('million', 'mil.') }} {{ currency }}</b>
      </span>
    </div>
    <small>
      {{ term(m.stage) }}
      <template v-if="m.sponsor"> · {{ term(m.sponsor) }}</template>
      <template v-if="m.authority"> · {{ term(m.stage === 'request' ? rule?.authority : m.authority) }}</template>
      <template v-if="m.cost > 0">
        · <template v-if="m.action === 'procurement'">{{ tx('Contract', 'Zakázka') }} </template>
        <template v-if="m.action === 'intelligence'">{{ tx('Per month', 'Měsíčně') }} </template>
        {{ decimal(m.cost) }} {{ tx('million', 'mil.') }} {{ currency }}
      </template>
    </small>
    <small v-if="m.stage === 'signature'">
      {{ tx('After the deadline, the simulation reviews the proposal for the president.', 'Po uplynutí lhůty posoudí návrh za prezidenta simulace.') }}
    </small>
    <div v-if="m.stage === 'signature' && appointment?.role === 'presidency'" class="state-actions">
      <button v-for="choice in ['sign', 'delay', 'decline']" :key="choice" type="button" :disabled="busy" @click="emit('submit', { action: 'signature', target: m.id, option: choice, confirm: true })">
        {{ choice === 'sign' ? tx('Sign', 'Podepsat') : choice === 'delay' ? tx('Consult cabinet', 'Vrátit k jednání') : tx('Decline', 'Odmítnout') }}
      </button>
    </div>
    <div v-if="m.stage === 'clearance' && active" class="state-actions">
      <button type="button" class="primary" :disabled="busy" @click="emit('submit', { action: 'clearance', target: m.id, option: 'approve', confirm: true })">{{ tx('Approve submission', 'Schválit předložení') }}</button>
      <button type="button" :disabled="busy" @click="emit('submit', { action: 'clearance', target: m.id, option: 'reject', confirm: true })">{{ tx('Reject', 'Odmítnout') }}</button>
    </div>
    <template v-if="cabinet && (m.stage === 'assent' || m.stage === 'reconsider')">
      <BillReview
        :original="cabinet.office.minutes.find(n => n.motionId === m.id && n.result === 'assent')"
        :rule="cabinet.powers.find(a => a.id === m.action)?.reconsider"
      />
      <small v-if="cabinet.state.charter.assent === 'qualified'">An override requires two thirds of each chamber.</small>
      <small v-else>A second vote requires an absolute majority in each chamber.</small>
      <template v-if="m.stage === 'assent'">
        <p>The bill takes effect on the date shown unless you return it. Signing brings it into force the next day.</p>
      </template>
    </template>
    <template v-if="m.stage === 'assent'">
      <div v-if="active && (!cabinet || cabinet.powers.some(p => p.id === m.action && p.mayReturn))" class="state-actions">
        <button v-if="!reviewing" type="button" :disabled="busy" @click="reviewing = true">Review bill</button>
        <template v-else>
          <button type="button" class="primary" :disabled="busy" @click="reviewBill('sign')">Sign bill</button>
          <button type="button" :disabled="busy" @click="reviewBill('return')">Return to parliament</button>
          <button type="button" :disabled="busy" @click="reviewing = false">Cancel</button>
        </template>
      </div>
    </template>
    <template v-if="m.stage === 'request' && active && cabinet">
      <p>{{ defaultAction(cabinet, m) }}</p>
      <small v-if="rule?.obstacle">{{ explain(rule?.obstacle) }}</small>
      <div v-if="!refuse" class="state-actions">
        <button
          type="button" class="primary" :disabled="busy || !rule || !!rule?.obstacle"
          @click="emit('submit', { action: 'answer', target: m.action, option: 'accept' })"
        >
          {{ rule?.power === 'Decide' ? 'Approve' : 'Submit proposal' }}
        </button>
        <button type="button" :disabled="busy" @click="refuse = true">Decline</button>
      </div>
      <div v-else class="state-actions">
        <select v-model="reason" aria-label="Reason for refusal">
          <option v-for="key in ['unfunded','unlawful','alternative']" :key="key" :value="key">{{ term(key) }}</option>
        </select>
        <button type="button" :disabled="busy" @click="refusal()">Record refusal</button>
        <button type="button" @click="refuse = false">Cancel</button>
      </div>
    </template>
    <p v-else-if="m.stage === 'enacted'">Passed into law. The scheduled effective date survives a change in office.</p>
  </article>
</template>

<style scoped>
.motion-comparison {
  display: flex;
  flex-wrap: wrap;
  gap: .35em 1.7em;
  margin-block: .62em;
  font-size: .94em;
  color: var(--muted);
}
.motion-comparison b { color: var(--text); margin-left: .28em; font-variant-numeric: tabular-nums }
</style>
