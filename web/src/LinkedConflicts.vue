<script setup lang="ts">
import { ref } from 'vue'
import { request, type ConflictNetwork, type LinkedFront } from './api'
import { numberFormat } from './format'
import { t } from './observer/locale'
import { localPlace } from './observer/place-names'

const props = defineProps<{
  network: ConflictNetwork; countryId: string; worldId: string; revision: number; editable: boolean
  location: (id: string) => string
}>()
const emit = defineEmits<{ updated: []; inspect: [id: string, regionId: string] }>()
const integer = numberFormat({ maximumFractionDigits: 0 })
const pending = ref(false)
const error = ref('')
const stages: Record<string, string> = {
  Consulting: 'Waiting for signatures', Signed: 'Joint ceasefire signed', Monitoring: 'Joint ceasefire under observation',
  Ratifying: 'Regional settlement ready for ratification', Settled: 'Regional peace agreement concluded',
  Separate: 'Separate peace ends joint negotiations', Declined: 'Delegation rejects the joint ceasefire',
  Expired: 'Joint negotiations expire', Suspended: 'Joint negotiations suspended',
}
function sides(front: LinkedFront) {
  return props.location(front.sideA) + ' · ' + (front.internal ? t('Civil conflict') : props.location(front.sideB))
}
function inspect(front: LinkedFront) {
  if (front.battleId && front.regionId) emit('inspect', front.battleId, front.regionId)
}
async function submit(action: 'propose' | 'accept' | 'decline', disputeId: string, offerId?: string) {
  if (pending.value || !props.editable) return
  pending.value = true
  error.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ id: crypto.randomUUID(), kind: 'conference-' + action,
        ceasefire: { countryId: props.countryId, expectedRevision: props.revision, disputeId, offerId } }),
    })
    emit('updated')
  } catch (reason) {
    error.value = reason instanceof Error ? reason.message : String(reason)
  } finally { pending.value = false }
}
</script>

<template>
  <section class="linked-wars" aria-label="Linked conflicts">
    <h3>Linked conflicts</h3>
    <div v-if="network.invite" class="meeting">
      <b>Joint ceasefire</b>
      <p>{{ network.invite.parties.map(location).join(' · ') }}</p>
      <p><span>Conflicts covered</span> {{ network.invite.count }} · <span>30 days from the day after the last signature</span></p>
      <button type="button" :disabled="!editable || pending" @click="submit('propose', network.invite.dispute)">Convene peace conference</button>
    </div>
    <article v-for="c in network.conferences" :key="c.id" class="meeting">
      <header><b>{{ t(stages[c.phase] ?? c.phase) }}</b><time>{{ t(c.changed) }}</time></header>
      <p>{{ location(c.convenor) }} · <span>Conflicts covered</span> {{ c.count }}</p>
      <p v-if="c.effective && c.until && ['Signed', 'Monitoring', 'Ratifying'].includes(c.phase)">
        <span>Ceasefire term</span> {{ t(c.effective) }} – {{ t(c.until) }}
      </p>
      <p><span>Signatures</span> <b>{{ c.signed.length }}/{{ c.parties.length }}</b> · {{ c.signed.map(location).join(', ') }}</p>
      <p v-if="c.phase === 'Consulting'"><span>Awaiting</span> {{ c.parties.filter(id => !c.signed.includes(id)).map(location).join(', ') }}</p>
      <p v-if="c.objection"><span>Objection</span> · {{ location(c.objection) }}</p>
      <template v-if="c.canVote">
        <p>30 days from the day after the last signature</p>
        <div class="actions">
          <button type="button" :disabled="!editable || pending" @click="submit('accept', c.dispute, c.id)">Sign joint ceasefire</button>
          <button type="button" :disabled="!editable || pending" @click="submit('decline', c.dispute, c.id)">Decline</button>
        </div>
      </template>
    </article>
    <p v-if="!editable && (network.invite || network.conferences.some(c => c.canVote))">Pause the simulation to negotiate.</p>
    <p v-if="error" role="alert">{{ t(error) }}</p>
    <details v-if="network.borders.length" :open="network.borders[0]!.pressure >= 30">
      <summary><span>Border incidents and nearby fighting</span> · {{ network.borders.length }}</summary>
      <article v-for="b in network.borders" :key="b.front.id + b.country">
        <header><strong>{{ localPlace(b.region) }} · {{ location(b.country) }}</strong>
          <span :class="{ high: b.pressure >= 30 }"><span>Pressure</span> {{ integer.format(b.pressure) }}/100</span>
        </header>
        <p><span>Incidents</span> {{ b.incidents }} · <span>Since</span> {{ t(b.since) }}</p>
        <button type="button" class="front" :disabled="!b.front.battleId" :data-battle="b.front.battleId" @click="inspect(b.front)">
          {{ sides(b.front) }}<small v-if="b.front.region">{{ localPlace(b.front.region) }}</small>
        </button>
      </article>
    </details>
    <details v-if="network.connections.length" :open="network.connections.length <= 3">
      <summary><span>Connections between wars</span> · {{ network.connections.length }}</summary>
      <article v-for="link in network.connections" :key="link.first.id + '/' + link.second.id">
        <div class="pair">
          <button
            v-for="front in [link.first, link.second]" :key="front.id" type="button" class="front"
            :disabled="!front.battleId" :data-battle="front.battleId" @click="inspect(front)"
          >
            {{ sides(front) }}<small v-if="front.region">{{ localPlace(front.region) }}</small>
          </button>
        </div>
        <p v-if="link.belligerents.length"><span>Fighting on both fronts</span> · {{ link.belligerents.map(location).join(', ') }}</p>
        <p v-if="link.suppliers.length"><span>Shared suppliers</span> · {{ link.suppliers.map(location).join(', ') }}</p>
        <p v-if="link.adjacent">Fronts in contact</p>
      </article>
    </details>
    <details v-if="network.missions.length">
      <summary><span>Military support missions</span> · {{ network.missions.length }}</summary>
      <article v-for="m in network.missions" :key="[m.front.id, m.donor, m.recipient, m.departure].join('/')">
        <header><strong>{{ location(m.donor) }} → {{ location(m.recipient) }}</strong><time>{{ t(m.departure) }}</time></header>
        <p><span>{{ m.delivered ? 'Delivered' : 'In transit' }}</span><span v-if="m.defenceOnly"> · <span>Defensive use only</span></span></p>
        <p class="cargo">
          <span v-if="m.kits"><span>Equipment kits</span> {{ integer.format(m.kits) }}</span>
          <span v-if="m.volunteers"><span>Volunteers</span> {{ integer.format(m.volunteers) }}</span>
          <span v-if="m.trainees"><span>Trainees</span> {{ integer.format(m.trainees) }}</span>
        </p>
        <button class="front" type="button" :disabled="!m.front.battleId" :data-battle="m.front.battleId" @click="inspect(m.front)">{{ sides(m.front) }}</button>
      </article>
    </details>
  </section>
</template>

<style scoped>
.linked-wars { overflow-wrap: anywhere; font-variant-numeric: tabular-nums }
.linked-wars article, .meeting { padding: .5rem 0; border-top: 1px solid var(--line) }
.linked-wars header, .actions, .cargo { display: flex; flex-wrap: wrap; align-items: baseline; gap: .3rem .6rem }
.linked-wars header { justify-content: space-between }
.linked-wars p { margin: .25rem 0; font-size: .84rem; line-height: 1.4 }
.linked-wars summary { padding: .4rem 0; font-weight: 600 }
.pair { display: grid; grid-template-columns: repeat(auto-fit,minmax(min(100%,8.5rem),1fr)); gap: .3rem }
.linked-wars button { white-space: normal; overflow-wrap: anywhere; min-width: 0; max-width: 100%; height: auto }
.linked-wars .front { width: 100%; text-align: left; font-weight: 600; padding: .4rem .5rem; font-size: .83rem }
.front small { display: block; font-size: .78rem; font-weight: 400 }
.high { font-weight: 700; color: var(--danger) }
.meeting { border-inline-start: 2px solid currentColor; padding-inline-start: .65rem }
</style>
