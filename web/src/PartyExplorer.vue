<script setup lang="ts">
import { localRegion } from './observer/place-names'
import { t } from './observer/locale'
import CreditButton from './CreditButton.vue'
import { computed, ref } from 'vue'
import { numberFormat } from './format'
import type { PoliticalReport, PartySystem } from './api'
import PartyMap from './PartyMap.vue'

const props = defineProps<{
  life: PoliticalReport; model: PartySystem; axes: Record<string, string>; partyId: string; color: (id: string) => string
}>()
const emit = defineEmits<{ select: [id: string] }>()
const compare = ref('')
const tab = ref('profile')
const tabs = [
  ['profile', 'Organisation'], ['trend', 'Support over time'], ['compare', 'Compare parties'], ['flows', 'Voter flows'],
] as const
const party = computed(() => props.life.parties.find(p => p.id === props.partyId) ?? props.life.parties[0]!)
const other = computed(() => props.life.parties.find(p => p.id !== party.value.id && p.id === compare.value)
  ?? props.life.parties.find(p => p.id !== party.value.id))
const org = computed(() => party.value.organization)
const home = computed(() => props.life.regions.find(r => r.id === org.value?.home))
const impact = computed(() => props.model.changes.find(x => x.party === party.value.id))
const comparison = computed(() => props.model.relations.find(r => (r.a === other.value?.id && r.b === party.value.id)
  || (r.b === other.value?.id && r.a === party.value.id)))
const steps = ['Local delegate', 'Regional officer', 'National committee', 'Executive council']
const format = numberFormat({ maximumFractionDigits: 1 })
const n = (value: number) => format.format(value)
const signed = numberFormat({ signDisplay:'exceptZero', minimumFractionDigits:2, maximumFractionDigits:2 }).format
const name = (id: string) => props.life.parties.find(p => p.id === id)?.name ??
  props.model.archive.find(p => p.id === id)?.name ?? (id === 'undecided' ? 'Undecided' : id)
const lines = computed(() => {
  const data = props.model.samples
  const limit = Math.max(10, Math.ceil(Math.max(...data.flatMap(r => Object.values(r.support))) / 10) * 10)
  const paths = props.life.parties.map(p => {
    const points = data.flatMap((s, i) => s.support[p.id] == null ? [] :
      [[30 + 277 * i / Math.max(1, data.length - 1), 128 - s.support[p.id]! / limit * 112].join(',')])
    return { id: p.id, name: p.name, points: points.join(' ') }
  })
  return { limit, paths, first: data[0]?.date, last: data.at(-1)?.date }
})
const flows = computed(() => [...props.model.flows].sort((a, b) => b.points - a.points))
const promises = computed(() => props.model.commitments.filter(g => g.sponsor === party.value.id))
const rows = computed(() => {
  const m = impact.value
  return m ? [['Performance and reputation', m.performance], ['Organisation and campaign', m.organization],
    ['Programme and tactical votes', m.programme], ['Composition and other changes', m.other]] as const : []
})
</script>
<template>
  <div class="explore">
    <div class="switch" role="group" aria-label="Party analysis">
      <button v-for="[key, label] in tabs" :key="key" type="button" :aria-pressed="tab === key" @click="tab = key">{{ label }}</button>
    </div>
    <div v-if="tab === 'profile' && org">
      <h4>{{ party.name }}</h4>
      <p>{{ org.ideology }} · {{ org.character }} · {{ org.status }}</p>
      <small>{{ org.origin }} · {{ org.since }}</small>
      <p v-if="org.home">{{ home ? localRegion(home) : org.home }}</p>
      <p v-if="org.parent">Split from · {{ name(org.parent) }} · {{ org.defectors }} MPs</p>
      <p v-if="org.bloc">Electoral alliance · {{ org.bloc }}</p>
      <p v-if="org.listPartner">Joint list · {{ name(org.listPartner) }}</p>
      <dl>
        <div><dt>Members</dt><dd>{{ n(org.members) }}</dd></div>
        <div><dt>Active members</dt><dd>{{ n(org.activists) }}<CreditButton v-if="org.members" :party="party.id" :subject="party.name" metric="activists" /></dd></div>
        <div><dt>Mean member age</dt><dd>{{ n(org.memberAge) }}</dd></div>
        <div><dt>Core / floating</dt><dd>{{ n(org.core) }}% / {{ n(100 - org.core) }}%</dd></div>
        <div><dt>Reputation / rejection</dt><dd>{{ n(org.reputation) }} / {{ n(org.opposition) }}</dd></div>
      </dl>
      <details>
        <summary>Party accounts</summary>
        <small>Monthly dues equivalents</small>
        <dl>
          <div><dt>Dues</dt><dd>{{ n(org.dues) }}</dd></div>
          <div><dt>Public grants</dt><dd>{{ n(org.publicGrant) }}</dd></div>
          <div><dt>Donations</dt><dd>{{ n(org.donations) }}</dd></div>
          <div><dt>Spending</dt><dd>{{ n(org.spending) }}</dd></div>
          <div><dt>Cash / debt</dt><dd>{{ n(org.cash) }} / {{ n(org.debt) }}</dd></div>
        </dl>
      </details>
      <details>
        <summary>Factions and congress</summary>
        <p v-if="org.congress">{{ org.congress.held }} · {{ org.congress.chair }} · {{ n(org.congress.votes) }}%</p>
        <article v-for="wing in org.wings" :key="wing.name">
          <strong>{{ wing.name }} · {{ n(wing.share) }}%</strong>
          <div>{{ wing.candidate }} · {{ steps[wing.rank] }}</div>
          <small>{{ wing.patron }} · Loyalty {{ n(wing.loyalty) }}</small>
        </article>
      </details>
      <details v-if="promises.length">
        <summary>Party pledges · {{ promises.length }}</summary>
        <article v-for="(g, i) in promises" :key="i">
          <strong>{{ g.policy }} · {{ g.status }}</strong>
          <div>{{ g.announced }} · {{ n(g.start) }} → {{ n(g.target) }} · Actual {{ n(g.actual) }}</div>
          <small v-if="g.reason">{{ g.reason }}</small>
        </article>
      </details>
    </div>
    <div v-else-if="tab === 'trend'">
      <h4>{{ party.name }} · {{ n(party.support) }}%</h4>
      <p v-if="model.samples.length < 2">Trends appear after the second monthly report.</p>
      <template v-else>
        <svg viewBox="0 0 320 158" role="img" aria-label="Monthly party support">
          <g v-for="i in [0, 1, 2]" :key="i">
            <line x1="30" x2="308" :y1="128-i*56" :y2="128-i*56" />
            <text x="1" :y="131-i*56">{{ lines.limit * i / 2 }}%</text>
          </g>
          <polyline
            v-for="line in lines.paths" :key="line.id" :points="line.points" fill="none"
            :stroke="color(line.id)" :stroke-width="line.id === party.id ? 3 : 1.4"
            :opacity="line.id === party.id ? 1 : .58"
          ><title>{{ line.name }}</title></polyline>
          <text x="30" y="146">{{ lines.first }}</text><text x="308" y="146" text-anchor="end">{{ lines.last }}</text>
        </svg>
        <p v-if="impact">Monthly change · {{ signed(impact.change) }} pp</p>
        <dl>
          <div v-for="[key, value] in rows" :key="key"><dt>{{ key }}</dt><dd>{{ signed(value) }}</dd></div>
        </dl>
      </template>
      <button v-for="p in life.parties" :key="p.id" type="button" class="key" :aria-pressed="party.id === p.id" @click="emit('select', p.id)">
        <i :style="{ background: color(p.id) }" />{{ p.name }}
      </button>
    </div>
    <div v-else-if="tab === 'compare' && other">
      <label>Compare with
        <select :value="other.id" @change="compare = ($event.target as HTMLSelectElement).value">
          <option v-for="p in life.parties.filter(x => x.id !== party.id)" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </label>
      <p v-if="comparison?.rivalry">Political rivalry · {{ n(comparison.rivalry) }} / 100</p>
      <p v-if="comparison">Mutual trust · {{ n(comparison.trust) }} / 100</p>
      <svg viewBox="0 0 320 200" role="group" aria-label="Political compass">
        <rect x="28" y="20" width="264" height="152" fill="#7397ae18" />
        <line x1="28" x2="292" y1="96" y2="96" /><line x1="160" x2="160" y1="20" y2="172" />
        <text x="160" y="14" text-anchor="middle">Social change</text><text x="160" y="188" text-anchor="middle">Tradition</text>
        <text x="26" y="188">State</text><text x="292" y="188" text-anchor="end">Market</text>
        <circle
          v-for="p in life.parties" :key="p.id" :cx="28+2.64*p.program.market!" :cy="172-1.52*p.program.progress!"
          :r="p.id === party.id ? 7 : 5" :fill="color(p.id)" :stroke="p.id === party.id ? 'white' : '#10202b'"
          :opacity="p.id === party.id || p.id === other.id ? 1 : .6" role="button" tabindex="0" :aria-label="t(p.name)"
          @click="emit('select',p.id)" @keydown.enter="emit('select',p.id)" @keydown.space.prevent="emit('select',p.id)"
        >
          <title>{{ p.name }}</title>
        </circle>
      </svg>
      <small><i :style="{ background: color(party.id) }" />A · {{ party.name }}</small>
      <small><i :style="{ background: color(other.id) }" />B · {{ other.name }}</small>
      <table aria-label="Programme comparison">
        <thead><tr><th>Programme</th><th>A</th><th>B</th></tr></thead>
        <tbody>
          <tr v-for="(title, key) in axes" :key="key">
            <th scope="row">{{ title }}</th><td>{{ n(party.program[key]!) }}</td><td>{{ n(other.program[key]!) }}</td>
          </tr>
        </tbody>
      </table>
    </div>
    <div v-else>
      <p>Undecided · {{ n(model.undecided) }}%</p>
      <small>Net changes since the last monthly report, including undecided voters.</small>
      <p v-if="!flows.length">No recorded transfers</p>
      <article v-for="flow in flows" :key="flow.from + '/' + flow.to">
        {{ name(flow.from) }} → {{ name(flow.to) }} · {{ signed(flow.points) }} pp
        <div class="flow" :style="{ width: 100 * flow.points / flows[0]!.points + '%', background: 'linear-gradient(90deg,' + color(flow.from) + ',' + color(flow.to) + ')' }" />
      </article>
    </div>
    <PartyMap :life="life" :color="color" />
  </div>
</template>
<style scoped>
.explore { margin: 12px 0; font-variant-numeric: tabular-nums; min-width: 0; }
.switch { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 5px; }
button { min-height: 34px; padding: 5px; font-size: .82rem; white-space: normal; }
button[aria-pressed=true] { border-color: #71d5c6; background: #245751; color: #fff; }
.key { text-align: left; width: 100%; margin-top: 3px; }
svg { display: block; width: 100%; background:#122630; border-radius: 6px; margin-block: 10px; }
svg line { stroke: #88adc160; stroke-dasharray: 3 3; }
text { fill: #d3e2e8; font-size: 10px; }
circle { cursor: pointer; }
i { display: inline-block; width: 10px; height: 10px; border-radius: 50%; margin-right: 6px; }
small { display: block; }
select { width: 100%; margin-top: 5px; }
article { border-top: 1px solid #87979d55; padding-block: 7px; }
.flow { height: 6px; margin-top: 4px; border-radius: 3px; }
details { margin: 10px 0; }
summary { cursor: pointer; }
</style>
