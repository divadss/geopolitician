<script setup lang="ts">
import { t } from './observer/locale'
import { computed } from 'vue'
import type { WarStrategy, ConflictEpisode } from './api'

const props = defineProps<{
  strategy: WarStrategy; episode: ConflictEpisode; location: (id: string) => string; money: (n: number) => string
}>()
const sides = computed(() => [props.episode.sideA, props.episode.sideB].map(id => ({
  id, members: props.strategy.members.filter(m => m.side === id)
    .sort((a, b) => Number(b.country === id) - Number(a.country === id)),
})))
const offers = computed(() => [...props.strategy.bids].reverse())
const n = Math.round
</script>

<template>
  <section class="mandates">
    <h4>Campaign objectives</h4>
    <p v-if="strategy.scale"><span>Scale of conflict</span> · <b>{{ strategy.scale }}</b></p>
    <p v-if="strategy.reopenings">Resumptions after a freeze <b>{{ strategy.reopenings }}</b></p>
    <p v-if="strategy.frozenSince"><span>Frozen</span> · {{ strategy.frozenSince }}</p>
    <template v-for="side in sides" :key="side.id">
      <details v-for="m in side.members" :key="m.country">
        <summary>
          <strong>{{ location(m.country) }}</strong>
          <span>{{ m.primary.goal }}</span>
          <span v-if="m.primary.region">{{ location(m.primary.region) }}</span>
          <b>{{ n(m.primary.progress) }}%</b>
        </summary>
        <p v-if="episode.end || m.left"><b>{{ t(m.primary.progress >= 100 ? 'Objective achieved' :
          m.primary.progress > 0 ? 'Partial progress' : 'Objective unmet') }}</b></p>
        <p><time>{{ m.joined }}</time><span v-if="m.left || episode.end"> – {{ m.left ?? episode.end }}</span> · <span>{{ m.position }}</span></p>
        <p v-if="m.stalledMonths">Months without progress <b>{{ m.stalledMonths }}</b></p>
        <div v-for="(goal, i) in [m.primary, m.secondary]" :key="i" class="aim">
          <span>{{ i ? 'Secondary objective' : 'Primary objective' }}</span>
          <span>{{ goal.goal }}</span> <span v-if="goal.region">{{ location(goal.region) }}</span>
          <p><span>Priority</span> {{ n(goal.priority) }} / 100 <b>{{ n(goal.progress) }}%</b></p>
          <meter :aria-label="goal.goal" min="0" max="100" :value="goal.progress" />
        </div>
        <p>Government assessment <b>{{ n(m.perceived) }}%</b></p>
        <p>War support <b>{{ n(m.support) }}%</b></p>
        <p>War exhaustion <b>{{ n(m.exhaustion) }} / 100</b></p>
        <p>Radicalization <b>{{ n(m.radicalization) }} / 100</b></p>
        <p>Prestige at risk <b>{{ n(m.prestigeCost) }}</b></p>
        <p>Peace support <b>{{ n(m.willingness) }}%</b></p>
        <p>Minimum settlement score <b>{{ n(m.minimum) }} / 100</b></p>
        <p v-if="m.revisions">Objective changes <b>{{ m.revisions }}</b></p>
        <p>Military deaths / wounded <b>{{ m.killed }} / {{ m.wounded }}</b></p>
        <p v-if="m.shipsSunk || m.shipsDamaged">Ships sunk / damaged <b>{{ m.shipsSunk ?? 0 }} / {{ m.shipsDamaged ?? 0 }}</b></p>
        <p v-if="m.aircraftLost">Aircraft lost <b>{{ m.aircraftLost }}</b></p>
        <p v-if="m.navyDeaths || m.airDeaths">Deaths in naval / air service <b>{{ m.navyDeaths ?? 0 }} / {{ m.airDeaths ?? 0 }}</b></p>
        <p v-if="m.transportDeaths">Troops lost at sea <b>{{ m.transportDeaths }}</b></p>
        <p v-if="m.baseDeaths">Deaths in base attacks <b>{{ m.baseDeaths }}</b></p>
        <p v-if="m.nonCombatDeaths">Non-combat deaths <b>{{ m.nonCombatDeaths }}</b></p>
        <p v-if="m.diedOfWounds">Of all fatalities, died of wounds <b>{{ m.diedOfWounds }}</b></p>
        <p>Civilian deaths <b>{{ m.civilDeaths }}</b></p>
        <p>Operations cost <b>{{ money(m.costUsd) }}</b></p>
      </details>
    </template>
    <details v-if="offers.length">
      <summary><strong>Recent peace offers</strong> · <span>{{ offers[0]?.response }}</span></summary>
      <p>Equal terms give each side 50 points.</p>
      <p>Coalition disagreement <b>{{ n(strategy.disagreement) }}</b></p>
      <article v-for="offer in offers" :key="offer.on">
        <strong>{{ offer.on }} · {{ location(offer.author) }}</strong> · <span>{{ offer.response }}</span>
        <p>{{ location(episode.sideA) }} / {{ location(episode.sideB) }} <b>{{ n(offer.shareA) }} / {{ 100 - n(offer.shareA) }}</b></p>
        <p v-if="offer.payer">Reparations <b>{{ location(offer.payer) }} · {{ money(offer.reparationsUsd) }}</b></p>
        <p v-if="offer.observers">International observers</p>
      </article>
    </details>
  </section>
</template>

<style scoped>
.mandates summary { display: flex; flex-wrap: wrap; align-items: baseline; gap: 4px 10px; cursor: pointer; }
.mandates summary::before { content: '▸'; }
.mandates details[open] > summary::before { content: '▾'; }
.mandates details { padding-block: 6px; border-block-end: 1px solid var(--line); }
.mandates b { margin-inline-start: auto; font-variant-numeric: tabular-nums; }
.aim { margin-block: 10px; }
.aim > span:first-child { display: block; color: var(--muted); }
.aim meter { width: 100%; }
</style>
