<script setup lang="ts">
import { computed } from 'vue'
import { chapter, dated, decimal, ratio, tx } from './catalog'
import { term, topic } from './actions'
import { fiscalSpace, type StatementReview } from './transfers'
import type { Cabinet } from './model'
import BudgetLedger from './BudgetLedger.vue'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ cabinet: Cabinet; currency?: string; review?: StatementReview }>()
const emit = defineEmits<{ decide: [id: string, target?: string] }>()
const budget = computed(() => props.cabinet.finances)
const office = computed(() => props.cabinet.office)
const policy = computed(() => office.value.policy)
const money = (value?: number | null) => value == null ? '—' : decimal(value)
const room = computed(() => fiscalSpace(budget.value, policy.value))
const can = (id: string) => props.cabinet.powers.some(p => p.id === id)
</script>

<template>
  <div class="office-heading">
    <h3>{{ tx('State budget', 'Státní rozpočet') }}</h3>
    <button v-if="can('budget')" class="primary office-link" type="button" @click="emit('decide', 'budget')">
      <OfficeIcon name="swap" />{{ topic('budget') }}
    </button>
  </div>
  <small>{{ 'Amounts in millions' }} · {{ currency }}</small>
  <div class="state-meters">
    <span>Treasury cash<b>{{ money(budget.cash) }}</b></span>
    <span>Free cash<b>{{ money(room.cash) }}</b></span>
    <span>Public debt<b>{{ decimal(cabinet.today.debt) }}</b></span>
    <span>Payment arrears<b :class="{ 'state-negative': (budget.arrears ?? 0) > 0 }">{{ money(budget.arrears) }}</b></span>
  </div>
  <div class="office-layout budget-layout">
    <BudgetLedger
      :review="review" :lines="budget.chapters" :settlement="budget.settlement" :currency="currency" :powers="cabinet.powers"
      @decide="(id, target) => emit('decide', id, target)"
    />
    <aside class="office-brief">
      <h3>Budget limits</h3>
      <dl class="office-ledger">
        <div><dt>Spending priority</dt><dd>{{ chapter(policy.priority) }}</dd></div>
        <div><dt>Minimum cash reserve</dt><dd>{{ money(room.reserve) }} · {{ policy.reserve }} %</dd></div>
        <div><dt>{{ tx('Already committed', 'Vázané prostředky') }}</dt><dd>{{ money(budget.held) }}</dd></div>
        <div><dt>Monthly borrowing cap</dt><dd>{{ money(room.cap) }} · {{ policy.borrowing }} %</dd></div>
        <div><dt>{{ tx('Current credit limit', 'Aktuální úvěrový limit') }}</dt><dd>{{ money(budget.limit) }}</dd></div>
        <div><dt>New borrowing</dt><dd>{{ money(budget.issued) }}</dd></div>
        <div><dt>{{ tx('Available credit', 'Zbývá k čerpání') }}</dt><dd>{{ money(room.credit) }}</dd></div>
        <div><dt>Income tax</dt><dd>{{ ratio(budget.incomeTaxRate) }}</dd></div>
        <div v-for="item in office.additionalRelief" :key="item.kind"><dt>{{ term(item.kind) }} · {{ dated(item.until) }}</dt><dd>{{ decimal(item.monthly) }}</dd></div>
        <div v-if="office.emergency"><dt>{{ term(office.emergency) }} · {{ dated(office.emergencyUntil) }}</dt><dd>{{ decimal(office.monthlyEmergency) }}</dd></div>
      </dl>
      <div class="office-shortcuts">
        <button
          v-for="id in ['delegation', 'prioritize', 'tax', 'levy', 'audit'].filter(can)" :key="id"
          type="button" class="state-text office-link" @click="emit('decide', id)"
        >
          {{ id === 'delegation' ? 'Edit instructions' : topic(id) }}<OfficeIcon name="arrow" />
        </button>
      </div>
    </aside>
  </div>
</template>

<style scoped>
.office-shortcuts { display: grid; gap: 5px; margin-top: 20px }
.office-shortcuts .office-link { justify-content: space-between }
</style>
