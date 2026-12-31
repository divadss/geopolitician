<script setup lang="ts">
import { computed } from 'vue'
import type { ConflictEpisode } from './api'

const props = defineProps<{ episode: ConflictEpisode; location: (id: string) => string }>()
const direct = computed(() => new Set(props.episode.chronicle?.participants ?? []))
const sides = computed(() => [props.episode.sideA, props.episode.sideB].map(id => ({
  id, members: props.episode.partners?.filter(p => p.ally === id) ?? [],
})))
</script>

<template>
  <details v-if="episode.partners?.length || episode.assistance?.length || episode.refusals?.length" class="war-coalitions">
    <summary>
      <span v-for="side in sides" :key="side.id">
        {{ location(side.id) }} <b v-if="side.members.some(m => !m.leftOn)">+{{ side.members.filter(m => !m.leftOn).length }}</b>
      </span>
    </summary>
    <p>{{ episode.name }} · {{ episode.start ?? 'Underway at scenario opening · exact start unrecorded' }}</p>
    <p v-if="direct.size"><span>Direct participation recorded</span> <b>{{ direct.size }}</b></p>
    <details v-if="episode.assistance?.length">
      <summary><span>Assistance pledged</span> · {{ episode.assistance.length }}</summary>
      <p v-for="aid in episode.assistance" :key="aid.countryId">{{ location(aid.countryId) }} · <span>{{ aid.decision }}</span></p>
    </details>
    <details v-if="episode.refusals?.length" class="coalition-refusals">
      <summary><span>Declined participation</span> · {{ episode.refusals.length }}</summary>
      <p v-for="refusal in episode.refusals" :key="refusal.countryId">
        <b>{{ location(refusal.countryId) }}</b> · <span>{{ refusal.reason }}</span>
        <small><span>Inviting side</span> · {{ location(refusal.ally) }} · <time :datetime="refusal.on">{{ refusal.on }}</time></small>
      </p>
    </details>
    <template v-for="side in sides" :key="side.id">
      <table v-if="side.members.length">
        <caption>{{ location(side.id) }} · {{ side.id === episode.initiator ? 'Initiating side' : episode.initiator ? 'Defense coalition' : 'Coalition partners' }}</caption>
        <thead><tr><th scope="col">Country</th><th scope="col">Reason</th><th scope="col">Since</th></tr></thead>
        <tbody>
          <tr v-for="member in side.members" :key="member.countryId">
            <th scope="row">{{ location(member.countryId) }}
              <small v-if="direct.has(member.countryId)">Direct participation recorded</small>
            </th>
            <td>
              {{ member.jointDeclaration ? 'Joint declaration of war' : member.basis }}
              <small v-if="member.sponsor !== member.ally">Invited by {{ location(member.sponsor) }}</small>
              <small v-if="member.jointPeace">Joint peace commitment</small>
              <small v-if="member.leftOn">{{ member.exitReason }}</small>
              <small v-else-if="member.consent != null && !episode.end"><span>Peace support</span> · {{ Math.round(member.consent) }}%</small>
            </td>
            <td><time :datetime="member.on">{{ member.on }}</time><small v-if="member.leftOn">– {{ member.leftOn }}</small></td>
          </tr>
        </tbody>
      </table>
    </template>
  </details>
</template>

<style scoped>
.war-coalitions { border-block-start: 1px solid var(--line); padding-block: 8px; }
.war-coalitions summary { display: flex; flex-wrap: wrap; gap: 4px 16px; }
.war-coalitions b { font-variant-numeric: tabular-nums; color: var(--text); }
.war-coalitions caption { text-align: left; padding-block: 6px; font-weight: 600; }
.war-coalitions :is(th,td) { text-align: left; overflow-wrap: anywhere; padding-inline: 5px; }
.war-coalitions :is(th,td):last-child { width: 1%; white-space: nowrap; text-align: right; }
.war-coalitions small { display: block; color: var(--muted); }
</style>
