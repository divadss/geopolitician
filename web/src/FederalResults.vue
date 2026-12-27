<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { numberFormat } from './format'
import { t } from './observer/locale'
import type { PoliticalReport } from './api'

const props = defineProps<{
  life: PoliticalReport
  congress: NonNullable<PoliticalReport['congress']>
  regionId?: string | null
}>()
const count = numberFormat({ maximumFractionDigits: 0 })
const candidates = computed(() => [...props.congress.primaries ?? []].sort((a, b) =>
  a.party.localeCompare(b.party) || b.delegates - a.delegates || b.states - a.states))
const election = computed(() => props.life.presidentialElection)
const division = computed(() => election.value?.division)
const states = computed(() => props.life.regions
  .filter(r => r.id in props.congress.districts || (props.congress.separateElectors?.[r.id] ?? 0) > 0)
  .sort((a, b) => a.name.localeCompare(b.name)))
const state = ref('')
watch(() => props.regionId, id => { state.value = states.value.find(s => s.id === id)?.id ?? '' }, { immediate: true })
const seats = computed(() => state.value ? props.congress.districts[state.value] ?? 0
  : Object.values(props.congress.districts).reduce((a, b) => a + b, 0))
const senators = computed(() => props.congress.senators.filter(s => !state.value || s.state === state.value))
const party = (id: string) => props.life.parties.find(p => p.id === id)?.name ?? t('Independent (nonpartisan)')
const results = computed(() => {
  const vote = election.value
  if (!vote) return []
  const rows = vote.states.filter(s => !state.value || s.state === state.value)
  return Object.entries(vote.candidates).map(([id, name]) => ({
    id, name,
    electors: rows.reduce((total, s) => total + (s.electors[id] ?? 0), 0),
    votes: rows.reduce((total, s) => total + (s.votes[id] ?? 0), 0),
  })).sort((a, b) => b.electors - a.electors || b.votes - a.votes)
})
const total = computed(() => results.value.reduce((sum, r) => ({
  electors: sum.electors + r.electors,
  votes: sum.votes + r.votes,
}), { electors: 0, votes: 0 }))
const popularWinner = computed(() => results.value.reduce<typeof results.value[number] | undefined>(
  (best, row) => !best || row.votes > best.votes ? row : best, undefined))
</script>

<template>
  <details class="assembly federal">
    <summary>Federal elections</summary>
    <dl v-if="congress.appropriations">
      <div><dt>Federal budget</dt><dd>{{ congress.appropriations }}</dd></div>
      <div v-if="congress.houseBudgetVotes != null"><dt>House votes for budget</dt><dd>{{ congress.houseBudgetVotes }}</dd></div>
      <div v-if="congress.senateBudgetVotes != null"><dt>Senate votes for budget</dt><dd>{{ congress.senateBudgetVotes }}</dd></div>
    </dl>
    <details v-if="candidates.length">
      <summary><span>Presidential primaries</span> · {{ candidates[0]?.year }}</summary>
      <p v-for="(candidate, index) in candidates" :key="candidate.party + index">
        <b>{{ party(candidate.party) }}</b><br>
        <span>{{ candidate.office }}</span>
        <template v-if="candidate.home"> · {{ states.find(s => s.id === candidate.home)?.name }}</template>
        · <span>Campaigns</span> {{ candidate.campaigns }}<br>
        <span>Delegates</span> {{ candidate.delegates }} · <span>Contests won</span> {{ candidate.states }}
      </p>
    </details>
    <select v-model="state" aria-label="State or district">
      <option value="">All delegations</option>
      <option v-for="s in states" :key="s.id" :value="s.id">{{ s.name }}</option>
    </select>
    <dl>
      <div><dt>House seats</dt><dd>{{ seats }}</dd></div>
      <div><dt>Senate seats</dt><dd>{{ senators.length }}</dd></div>
      <div><dt>Census year</dt><dd>{{ congress.censusYear }}</dd></div>
    </dl>
    <template v-if="state">
      <p v-for="s in senators" :key="s.class">
        <b>{{ party(s.party) }}</b> · <span>Senate class</span> {{ s.class }}<br>
        <span>Next regular election</span> {{ s.pollYear + congress.senateTerm }}
      </p>
    </template>
    <template v-if="election">
      <p><b>Presidential election</b> · {{ election.poll }}</p>
      <p v-if="election.winner">
        <span>{{ election.houseDecision ? 'Elected by the House' : 'Winner' }}</span> · {{ election.candidates[election.winner] }}
      </p>
      <p v-else>{{ election.houseDecision ? 'Waiting for a majority of state delegations' : 'No electors appointed' }}</p>
      <template v-if="division">
        <dl>
          <div><dt>Delegation ballot</dt><dd>{{ division.round }}</dd></div>
          <div><dt>States represented</dt><dd>{{ division.present }} / {{ division.states }}</dd></div>
          <div><dt>Votes needed</dt><dd>{{ division.required }}</dd></div>
        </dl>
        <p v-if="!division.quorum">Quorum not met</p>
        <p v-if="state && state in congress.districts">
          <span>Delegation vote</span> · {{ election.candidates[division.delegations[state] ?? ''] ?? 'No majority' }}
        </p>
        <template v-else-if="!state">
          <p v-for="(n, id) in division.votes" :key="id">{{ election.candidates[id] }} · {{ n }} / {{ division.states }}</p>
        </template>
      </template>
      <p v-if="!state && election.winner && popularWinner && popularWinner.id !== election.winner">
        <span>Most popular votes</span> · {{ popularWinner.name }}
      </p>
      <table>
        <thead><tr><th>Candidate</th><th>Popular vote</th><th>Electors</th></tr></thead>
        <tbody>
          <tr v-for="r in results" :key="r.id">
            <th scope="row">{{ r.name }}</th><td>{{ count.format(r.votes) }}</td><td>{{ r.electors }}</td>
          </tr>
        </tbody>
        <tfoot><tr><th scope="row">Total</th><td>{{ count.format(total.votes) }}</td><td>{{ total.electors }}</td></tr></tfoot>
      </table>
    </template>
  </details>
</template>

<style scoped>
select { width: 100%; margin-top: .6rem; }
table { width: 100%; font-size: .85rem; font-variant-numeric: tabular-nums; }
th, td { text-align: right; padding: .3rem .1rem; }
th:first-child { text-align: left; overflow-wrap: anywhere; }
tbody th { font-weight: normal; }
</style>
