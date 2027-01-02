<script setup lang="ts">
import { computed } from 'vue'
import { durationLabel } from '../format'
import { t } from '../observer/locale'
import { dated, decimal, tx } from './catalog'
import { officeName } from './offices'
import { term, topic } from './actions'
import { measure } from './desk'
import ProgrammePromises from './ProgrammePromises.vue'
import type { Cabinet, Decision } from './model'
import CoalitionBalance from './CoalitionBalance.vue'
import ParliamentChart from './ParliamentChart.vue'

const props = defineProps<{ cabinet: Cabinet; active: boolean; died: string | null }>()
const emit = defineEmits<{ submit:[decision:Decision]; decide: [id: string, target?: string] }>()
const decide = (id: string, target?: string) => emit('decide', id, target)
const can = (id: string) => props.cabinet.powers.some(p => p.id === id)
const office = computed(() => props.cabinet.office)
const leader = computed(() => office.value.leader)
const people = computed(() => props.cabinet.people)
const partners = computed(() => office.value.agreement?.partners.filter(p => !p.departed).map(p => p.seat) ?? [])
const languageReview = {
  single: 'One official language. Local offices can help where they have authority.',
  unfunded: 'The administration lacks funds for multilingual services.',
  partial: 'The administration can only partly fund multilingual services.',
  funded: 'The administration has funds for multilingual services.',
}
const label = (id: string | null) => people.value.parties?.find(p => p.id === id)?.name ?? t('Independent (nonpartisan)')
</script>

<template>
  <div class="office-heading">
    <h3>Political situation</h3>
    <div class="office-links">
      <button v-for="id in ['coalition','minister','reform'].filter(can)" :key="id" class="state-text" type="button" @click="decide(id)">{{ topic(id) }}</button>
    </div>
  </div>
  <ProgrammePromises v-if="active || leader.status === 'opposition'" :cabinet="cabinet" :active="active" @submit="emit('submit',$event)" />
  <div class="state-meters">
    <template v-if="died">
      <span>Date of birth<b>{{ dated(leader.born) }}</b></span>
      <span>Date of death<b>{{ dated(died) }}</b></span>
      <span>Age at death<b>{{ durationLabel(cabinet.age, 'year') }}</b></span>
    </template>
    <template v-else>
      <span>Health<b>{{ decimal(leader.health) }} / 100</b></span>
      <span>Popularity<b>{{ decimal(leader.popularity) }} %</b></span>
      <span>Reputation abroad<b>{{ decimal(leader.standing) }} / 100</b></span>
    </template>
    <span>Next election<b>{{ dated(people.nextElection) }}</b></span>
  </div>
  <p v-if="people.languageServices">
    {{ dated(people.languageServices.on) }} · {{ languageReview[people.languageServices.status] }}
  </p>
  <p v-if="people.regency && people.regency !== 'None'">Regency · {{ term(people.regency) }}</p>
  <p v-if="people.acceded">Crown held since · {{ dated(people.acceded) }}</p>
  <p v-if="people.heirAge != null">Heir · {{ durationLabel(people.heirAge, 'year') }}
    <template v-if="people.heirSupport != null"> · {{ 'Support' }} {{ decimal(people.heirSupport) }} %</template>
  </p>
  <article v-if="office.agreement" class="state-file">
    <div class="state-row">
      <h4>{{ 'Coalition agreement' }} · {{ dated(office.agreement.signedOn) }}</h4>
      <button v-if="cabinet.powers.some(p => p.id === 'coalition')" type="button" class="state-text" @click="decide('coalition')">Renegotiate</button>
    </div>
    <CoalitionBalance :cabinet="cabinet" :members="partners" />
    <p v-if="office.agreement.confidenceOn" class="state-negative">{{ 'Confidence review' }} · {{ dated(office.agreement.confidenceOn) }}</p>
    <table>
      <thead><tr><th>Party</th><th>Role</th><th>Binding commitment</th></tr></thead>
      <tbody>
        <tr v-for="p in office.agreement.partners" :key="p.seat.party">
          <th scope="row">{{ label(p.seat.party) }}<small v-if="p.departed" class="state-negative">{{ dated(p.departed) }} · {{ term(p.cause) }}</small></th>
          <td>{{ p.seat.outside ? 'Outside support' : term(p.seat.portfolio ?? 'cabinet') }}</td>
          <td>{{ term(p.seat.pledge) }}
            <small v-if="p.seat.pledge && p.target != null">{{ measure(p.seat.pledge, p.target) }}</small>
            <small v-if="p.deadline">{{ dated(p.deadline) }}</small>
          </td>
        </tr>
      </tbody>
    </table>
  </article>
  <p v-if="office.coalition">Coalition partner · {{ label(office.coalition) }} · {{ dated(office.platformSigned) }}</p>
  <p v-if="office.appointedHeir">Preferred successor · {{ term(office.appointedHeir) }}</p>
  <p v-if="office.auditDue">Audit in progress · {{ dated(office.auditDue) }}</p>
  <template v-if="people.parties?.length">
    <h4 class="office-rule">Parties and seats</h4>
    <ParliamentChart v-if="people.seats" :people="people" :partners="partners" :approval="cabinet.powers.find(p=>p.id==='reform')?.approval" />
    <table class="state-groups" :class="{ 'state-two-houses': people.upper }">
      <thead><tr><th>Party</th><th>Support</th><th>Polls</th><th>Seats</th><th v-if="people.upper">Upper chamber</th></tr></thead>
      <tbody><tr v-for="p in people.parties" :key="p.id">
        <th scope="row">{{ p.name }}<small v-if="people.coalition?.includes(p.id)">Cabinet</small></th>
        <td>{{ decimal(p.support) }} %</td><td>{{ decimal(p.poll) }} %</td><td>{{ p.seats }}</td><td v-if="people.upper">{{ p.upper }}</td>
      </tr></tbody>
    </table>
  </template>
  <template v-if="office.interests.length">
    <h4 class="office-rule">Interests and demands</h4>
    <table class="state-groups state-interests">
      <thead><tr><th>Group</th><th>Influence</th><th>Trust</th><th>Priority</th></tr></thead>
      <tbody><tr v-for="g in office.interests" :key="g.id">
        <th scope="row">{{ term(g.id) }}</th><td>{{ decimal(g.influence) }}</td><td>{{ decimal(g.trust) }}</td><td>{{ term(g.demand) }}</td>
      </tr></tbody>
    </table>
  </template>
  <template v-if="people.ministries?.length">
    <h4 class="office-rule">Cabinet</h4>
    <table :class="{ 'state-groups state-ministries': active }">
      <thead><tr><th>Ministry</th><th>Party</th><th v-if="active">Competence</th><th v-if="active">Integrity</th></tr></thead>
      <tbody><tr v-for="m in people.ministries" :key="m.office">
        <th scope="row">
          <button v-if="can('minister')" type="button" class="state-text" @click="decide('minister', m.office)">{{ officeName(m.office, cabinet.model.id, cabinet.model.role) }}</button>
          <template v-else>{{ officeName(m.office, cabinet.model.id, cabinet.model.role) }}</template>
          <small v-if="m.occupied">{{ tx('Held by a player', 'Obsazeno hráčem') }}</small>
        </th><td>{{ m.name }}</td>
        <td v-if="active">{{ decimal(m.skill ?? 0) }}</td><td v-if="active">{{ decimal(m.integrity ?? 0) }}</td>
      </tr></tbody>
    </table>
  </template>
</template>

<style scoped>
.state-groups td { white-space:nowrap }
.state-interests td:last-child, .state-ministries td:first-of-type { white-space:normal }
@media (max-width:620px) {
  .state-groups, .state-groups thead, .state-groups tbody { display:block }
  .state-groups thead th:first-child { position:absolute; width:1px; height:1px; clip-path:inset(50%); overflow:hidden }
  .state-groups tr {
    display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); align-items:end;
    gap:2px 6px; padding-block:6px; border-bottom:1px solid var(--line)
  }
  .state-two-houses tr { grid-template-columns:repeat(4,minmax(0,1fr)) }
  .state-interests tr { grid-template-columns:1fr 1fr 2fr }
  .state-ministries tr { grid-template-columns:minmax(0,1fr) 5.6em 6.4em }
  .state-groups :is(th,td) { text-align:left; padding:0; border:0 }
  .state-groups thead th { font-size:.94em }
  .state-groups th[scope=row] { grid-column:1/-1; font-weight:600; color:inherit }
  .state-groups th small { display:inline; margin-inline-start:.55em; font-weight:400 }
}
</style>
