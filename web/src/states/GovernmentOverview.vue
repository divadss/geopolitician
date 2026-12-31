<script setup lang="ts">
import { computed } from 'vue'
import { timeLeft } from './standing'
import ReturnBriefing from './ReturnBriefing.vue'
import { durationLabel } from '../format'
import { dated, days, formName, place, tx } from './catalog'
import { eventName, incidentEffect, incidentName } from './transitions'
import { term, topic } from './actions'
import { explain } from './messages'
import { decisionHistory, measure, type agenda, type Commitment, type Section } from './desk'
import type { Cabinet, Checkpoint, Decision } from './model'
import AgendaMotion from './AgendaMotion.vue'
import JointTalks from './JointTalks.vue'
import CabinetWars from './CabinetWars.vue'
import GoalGauge from './GoalGauge.vue'
import OfficeIcon from './OfficeIcon.vue'

const props = defineProps<{
  cabinet: Cabinet; last?: Checkpoint; active: boolean; dissolved: boolean; currency?: string; busy: boolean
  commitments: Commitment[]; inbox: ReturnType<typeof agenda>
}>()
const emit = defineEmits<{
  navigate: [id: Section]; decide: [id: string, target?: string]; submit: [decision: Decision]; locate: [id: string]
}>()
const office = computed(() => props.cabinet.office)
const current = computed(() => props.cabinet.today)
const previous = computed(() => office.value.checkpoint)
const compare = computed(() => current.value.on !== previous.value.on)
const leader = computed(() => office.value.leader)
const available = computed(() => props.cabinet.powers.filter(a => !a.obstacle))
const blocked = computed(() => props.cabinet.powers.filter(a => a.obstacle))
const notes = computed(() => decisionHistory(office.value.minutes).slice(0, 3).map(item => item.latest))
const goals = computed(() => props.commitments.filter(c => c.goal.status === 'open').slice(0, 3))
const schedule = computed(() => {
  const events: { on: string; title: string; page: Section }[] = []
  const on = (date: string | null | undefined, title: string, page: Section) => {
    if (date && date >= current.value.on) events.push({ on: date, title, page })
  }
  on(office.value.nextReview, tx('Programme review', 'Kontrola programu'), 'programme')
  on(props.cabinet.people.nextElection, tx('Next election', 'Příští volby'), 'politics')
  on(office.value.auditDue, tx('Audit report', 'Výsledek auditu'), 'politics')
  on(office.value.emergencyUntil, tx('Relief ends', 'Konec mimořádné pomoci'), 'finance')
  for (const { goal } of props.commitments)
    if (goal.status === 'open' && goal.allocation) on(goal.deadline, term(goal.metric), 'programme')
  return events.sort((a, b) => a.on.localeCompare(b.on)).slice(0, 4)
})
const groups: { title: string; metrics: [keyof Omit<Checkpoint, 'on'>, string][] }[] = [
  { title: 'Residents', metrics: [['residents', 'Residents'], ['approval', 'Government support'],
    ['food', 'Food coverage'], ['power', 'Energy coverage']] },
  { title: 'Budget', metrics: [['cash', 'Treasury cash'], ['debt', 'Public debt']] },
  { title: 'Defence', metrics: [['personnel', 'Troops in service'], ['losses', 'Military casualties'], ['fronts', 'Active fronts']] },
]
const queues = computed(() => [
  { id: 'required', entries: props.inbox.required },
  { id: 'pending', entries: props.inbox.pending },
])
</script>

<template>
  <ReturnBriefing v-if="active" :last="last" :cabinet="cabinet" :inbox="inbox" @open="emit('navigate', 'standing')" @locate="emit('locate', $event)" />
  <div v-if="cabinet.transition" class="state-note">
    <b>{{ eventName(cabinet.transition.route) }}</b> · {{ dated(cabinet.transition.on) }}
    <p>{{ formName(cabinet.transition.from) }} → {{ formName(cabinet.transition.to) }}</p>
    <strong v-if="cabinet.transition.incident && cabinet.transition.incidentOn">
      {{ dated(cabinet.transition.incidentOn) }} · {{ incidentName(cabinet.transition.incident) }}
    </strong>
    <p v-if="cabinet.transition.incident">{{ incidentEffect(cabinet.transition.incident) }}</p>
  </div>
  <div class="office-layout" :class="{ 'office-single': dissolved }">
    <div>
      <div class="office-heading">
        <h3>{{ active ? tx('For review', 'K vyřízení') : leader.status === 'deceased' ? 'Next steps' : term(leader.status) }}</h3>
        <button v-if="active && cabinet.powers.length" type="button" class="primary office-link" @click="emit('navigate', 'actions')">
          <OfficeIcon name="plus" />{{ tx('New decision', 'Nové rozhodnutí') }}
        </button>
      </div>
      <div v-if="!active" class="state-note">
        <template v-if="leader.status === 'deceased'">
          <b>{{ 'Age at death' }} · {{ durationLabel(cabinet.age, 'year') }}</b>
          <p v-if="available.some(a => a.id === 'career')">Continue in the same country as a new individual in opposition. The founding right remains used.</p>
          <p v-else>The state remains linked to your account.</p>
        </template>
        <template v-else>
          <b>{{ term(leader.cause ?? leader.status) }}</b> · {{ dated(leader.since) }}
          <p v-if="leader.host">Host government · {{ place(leader.host) }}</p>
          <p v-if="leader.leaveUntil">First medical review · {{ dated(leader.leaveUntil) }}</p>
          <p v-if="!dissolved">Access to new confidential reports is suspended.</p>
        </template>
        <div v-if="available.length && !dissolved" class="state-actions">
          <button v-for="a in available" :key="a.id" type="button" :disabled="busy" @click="emit('decide', a.id)">{{ topic(a.id) }}</button>
        </div>
        <small v-for="a in blocked" :key="a.id">
          <b>{{ topic(a.id) }}</b> · {{ explain(a.obstacle) }}
          <span v-if="a.nextRequestOn">{{ 'Next filing date' }} · {{ dated(a.nextRequestOn) }}</span>
        </small>
      </div>
      <div v-else-if="!inbox.count" class="office-clear">
        <OfficeIcon name="tick" />{{ tx('Nothing needs your signature.', 'Na vaše rozhodnutí teď nic nečeká.') }}
      </div>
      <template v-for="queue in queues" :key="queue.id">
        <template v-if="queue.id === 'pending'">
          <CabinetWars
            v-if="!dissolved" :cabinet="cabinet" :busy="busy" @submit="emit('submit', $event)"
            @locate="emit('locate', $event)" @peace="emit('decide', 'peace', $event)"
          />
          <h4 v-if="queue.entries.length" class="office-rule">{{ tx('In progress', 'V jednání') }}</h4>
        </template>
        <template v-for="entry in queue.entries" :key="entry.key">
          <small v-if="entry.needsReview" :id="entry.key" class="office-deadline">{{ tx('Real time left', 'Zbývá v reálném čase') }} · {{ timeLeft(cabinet, entry.on) }}</small>
          <AgendaMotion
            v-if="'motion' in entry" :m="entry.motion" :cabinet="cabinet" :active="active" :today="current.on"
            :currency="currency" :busy="busy" @submit="emit('submit', $event)"
          />
          <JointTalks
            v-else-if="'offer' in entry" :offer="entry.offer" :cabinet="cabinet" :busy="busy || !active"
            @submit="emit('submit', $event)" @locate="emit('locate', $event)"
          />
          <div v-else class="state-note">
            <b>{{ 'Confidence review' }} · {{ dated(entry.on) }}</b>
            <p>Secure majority support before the vote or the government will lose confidence.</p>
            <button v-if="entry.needsReview" type="button" :disabled="busy" @click="emit('decide', 'coalition')">Renegotiate</button>
          </div>
        </template>
      </template>
      <section v-if="$slots.reports" class="office-reports">
        <h3>{{ tx('Cabinet reports', 'Podklady vlády') }}</h3>
        <slot name="reports" />
      </section>
      <div v-if="dissolved" class="state-file" data-testid="dissolved-state">
        <h4>State records</h4>
        <p>Diplomacy retains the last review, the charter and the handover record.</p>
        <button type="button" @click="emit('navigate', 'diplomacy')">Diplomacy</button>
      </div>
      <template v-else>
        <section v-if="goals.length" class="office-preview">
          <div class="office-heading">
            <h3>{{ tx('Programme goals', 'Cíle vlády') }}</h3>
            <button type="button" class="state-text office-link" @click="emit('navigate', 'programme')">
              {{ tx('Full programme', 'Celý program') }}<OfficeIcon name="arrow" />
            </button>
          </div>
          <div v-for="entry in goals" :key="entry.goal.metric">
            <GoalGauge :entry="entry" compact />
            <button v-if="!entry.met" type="button" class="state-text office-link" @click="emit('navigate','programme')">
              {{ tx('Review measures','Možná opatření') }} →
            </button>
          </div>
        </section>
        <section v-if="schedule.length" class="office-calendar">
          <h3>{{ tx('Upcoming dates', 'Nejbližší termíny') }}</h3>
          <button v-for="event in schedule" :key="event.title + event.on" type="button" @click="emit('navigate', event.page)">
            <OfficeIcon name="calendar" />
            <time :datetime="event.on">{{ dated(event.on) }}</time>
            <span>{{ event.title }}</span>
            <small>{{ durationLabel(days(current.on, event.on), 'day') }} · {{ timeLeft(cabinet,event.on) }}</small>
            <OfficeIcon name="chevron" />
          </button>
        </section>
      </template>
    </div>

    <aside v-if="!dissolved" class="office-brief">
      <div class="office-heading">
        <h3>{{ tx('Country brief', 'Stav země') }}</h3>
        <time :datetime="current.on">{{ dated(current.on) }}</time>
      </div>
      <small v-if="compare">{{ tx('Changes since', 'Změny od') }} {{ dated(previous.on) }}</small>
      <section v-for="(group, index) in groups" :key="group.title">
        <h4 v-if="index">{{ group.title }} <small v-if="index === 1">{{ 'million' }} {{ currency }}</small></h4>
        <dl class="office-ledger">
          <div v-for="[key, title] in group.metrics.filter(([k])=>compare || !(k==='approval'||goals.some(g=>g.goal.metric===k)))" :key="key">
            <dt>{{ title }}</dt>
            <dd>
              {{ measure(key, current[key]) }}
              <small v-if="compare && current[key] !== previous[key]">{{ measure(key, current[key] - previous[key], true) }}</small>
            </dd>
          </div>
        </dl>
      </section>
      <details v-if="compare" class="office-checkpoint">
        <summary>{{ tx('Review changes', 'Porovnat s minulou kontrolou') }}</summary>
        <b>{{ dated(previous.on) }} → {{ dated(current.on) }}</b>
        <dl class="office-ledger">
          <template v-for="group in groups" :key="group.title">
            <div v-for="[key, title] in group.metrics" :key="key">
              <dt>{{ title }}</dt><dd>{{ measure(key, previous[key]) }} → {{ measure(key, current[key]) }}</dd>
            </div>
          </template>
        </dl>
        <button type="button" :disabled="busy" @click="emit('submit', { action: 'acknowledge' })">Mark as reviewed</button>
      </details>
      <div class="office-heading office-recent">
        <h3>Recent decisions</h3>
        <button type="button" class="state-text office-link" @click="emit('navigate', 'history')">
          {{ tx('All', 'Vše') }}<OfficeIcon name="arrow" />
        </button>
      </div>
      <small v-if="!notes.length">No decisions recorded.</small>
      <dl v-else class="office-ledger">
        <div v-for="(n, i) in notes" :key="i">
          <dt>{{ topic(n.action) }}<small>{{ dated(n.on) }}</small></dt><dd>{{ term(n.result) }}</dd>
        </div>
      </dl>
    </aside>
  </div>
</template>
