<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../observer/locale'
import { amount, chapter, dated, decimal, place, tx } from './catalog'
import { term, topic } from './actions'
import { measure, type Commitment } from './desk'
import type { Cabinet, Office } from './model'
import GoalGauge from './GoalGauge.vue'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{ cabinet: Cabinet; commitments: Commitment[]; currency?: string }>()
const emit = defineEmits<{ decide: [id: string, target?: string]; locate: [id: string] }>()
const can = (id: string) => props.cabinet.powers.some(p => p.id === id)
const amend = (g: Office['goals'][number]) => can('pledge') && (!g.decision || g.mandate !== props.cabinet.office.leader.mandate)
const pledgeRecord = (decision: string) => decision === 'amend' ? t('Target changed')
  : term(decision === 'adopt' ? 'adopted' : 'withdrawn')
const open = computed(() => props.commitments.filter(c => c.goal.status === 'open'))
const closed = computed(() => props.commitments.filter(c => c.goal.status !== 'open'))
</script>

<template>
  <div class="office-heading">
    <h3>Government programme</h3>
    <button v-if="can('plan')" type="button" class="primary office-link" @click="emit('decide', 'plan')">
      <OfficeIcon name="plus" />{{ topic('plan') }}
    </button>
  </div>
  <p>{{ tx('The marker shows the target for the review date.',
           'Ryska označuje hodnotu, které má vláda dosáhnout ke dni kontroly.') }}</p>
  <small v-if="open.some(c => c.goal.metric === 'power' || c.goal.metric === 'food')">
    {{ tx('Food and energy are also checked at each monthly close. A second month below 90% coverage breaks that commitment.',
          'Zásobování potravinami a energií se hodnotí i každý měsíc. Pokud pokrytí podruhé klesne pod 90 %, příslušný závazek už vláda nesplní.') }}
  </small>
  <section v-for="entry in open" :key="entry.goal.metric + entry.goal.started" class="office-goal">
    <GoalGauge :entry="entry" />
    <div class="goal-details">
      <small v-if="entry.goal.allocation">
        {{ chapter(entry.goal.allocation.source) }} → {{ entry.ceiling ? 'Spending cut' : chapter(entry.goal.funding) }}
        · {{ decimal(entry.goal.allocation.amount) }} {{ 'million' }} {{ currency }}
      </small>
      <small v-else>{{ term(entry.goal.office) }} · {{ chapter(entry.goal.funding) }}</small>
      <small
        v-if="entry.goal.metric === 'jobs' && cabinet.finances.programmeTraining != null &&
          cabinet.finances.settlement && cabinet.finances.settlement.current.last >= entry.goal.started"
      >
        {{ tx('Retrained through the programme', 'Rekvalifikováno z programu') }} ·
        {{ amount(cabinet.finances.programmeTraining) }} · {{ dated(cabinet.finances.settlement.current.last) }}
      </small>
      <small>{{ 'Baseline' }} {{ measure(entry.goal.metric, entry.goal.opening) }} · {{ dated(entry.goal.started) }}</small>
      <small v-if="entry.goal.originalTarget != null && entry.goal.originalTarget !== entry.goal.target">
        {{ 'Original target' }} · {{ measure(entry.goal.metric, entry.goal.originalTarget) }}
      </small>
      <small v-if="entry.goal.decision">{{ pledgeRecord(entry.goal.decision) }} · {{ dated(entry.goal.decidedOn) }}</small>
      <small v-if="entry.goal.metric === 'food' && entry.goal.delivered > 0">
        {{ tx('Food imports since the pledge', 'Dovoz potravin od přijetí závazku') }} ·
        {{ decimal(entry.goal.delivered) }} {{ 'units' }} · {{ decimal(entry.goal.paid) }} {{ 'million USD' }}<br>
        {{ 'Routes used last month' }} · {{ entry.goal.routes }}
      </small>
      <small v-if="entry.goal.interruptions === 1" class="state-negative">
        {{ tx('One month below 90%. One more would break this commitment.',
              'Jeden měsíc pod 90 %. Další výpadek už znamená nesplnění závazku.') }}
      </small>
      <small v-else-if="entry.goal.interruptions" class="state-negative">{{ 'Months below 90% coverage' }} · {{ entry.goal.interruptions }}</small>
      <div class="office-links">
        <button v-if="entry.goal.allocation?.region" type="button" class="state-text office-link" @click="emit('locate', entry.goal.allocation.region)">
          <OfficeIcon name="pin" />{{ place(entry.goal.allocation.region) }}
        </button>
        <button
          v-if="['food','power'].includes(entry.goal.metric) && !entry.met && can('emergency')"
          type="button" class="state-text office-link" @click="emit('decide', 'emergency', entry.goal.metric)"
        >
          {{ topic('emergency') }}<OfficeIcon name="arrow" />
        </button>
        <button v-if="!entry.met && can('budget')" class="state-text office-link" type="button" @click="emit('decide','budget',entry.goal.funding)">{{ topic('budget') }} →</button>
        <button v-if="amend(entry.goal)" type="button" class="state-text office-link" @click="emit('decide', 'pledge', entry.goal.metric)">
          {{ topic('pledge') }}<OfficeIcon name="arrow" />
        </button>
      </div>
    </div>
  </section>
  <p v-if="!open.length">{{ tx('No open commitments.', 'Všechny závazky jsou uzavřené.') }}</p>
  <details v-if="closed.length">
    <summary>{{ tx('Past reviews', 'Vyhodnocené závazky') }} ({{ closed.length }})</summary>
    <article v-for="entry in closed" :key="entry.goal.metric + entry.goal.started" class="state-file">
      <GoalGauge :entry="entry" />
      <small>{{ dated(entry.goal.started) }} · {{ 'Baseline' }} {{ measure(entry.goal.metric, entry.goal.opening) }}
        <template v-if="entry.goal.interruptions"> · {{ 'Months below 90% coverage' }} {{ entry.goal.interruptions }}</template>
      </small>
    </article>
  </details>
</template>

<style scoped>
.office-goal { margin-top: 16px; padding-top: 18px; border-top: 1px solid var(--line); display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, .85fr); gap: 2em }
.goal-details .office-links { margin-top: 6px }
@container office-page (max-width: 680px) {
  .office-goal { grid-template-columns: minmax(0, 1fr); gap: 8px }
}
</style>
