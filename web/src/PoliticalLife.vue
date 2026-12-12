<script setup lang="ts">
import { computed, ref } from 'vue'
import type { Country, PoliticalReport } from './api'

const props = defineProps<{ life: PoliticalReport; assembly: Country['assembly']; regionId?: string }>()
const power = computed(() => props.life.power)
const bySupport = computed(() => [...props.life.parties].sort((a, b) => b.support - a.support))
const focus = ref('')
const party = computed(() => bySupport.value.find(p => p.id === focus.value) ?? bySupport.value[0]!)
const region = computed(() => props.life.regions.find(r => r.id === props.regionId))
const fmt = new Intl.NumberFormat('en', { maximumFractionDigits: 1 })
const n = (value: number) => fmt.format(value)
const pct = (value: number) => n(value) + '%'
const colors = ['#7ddac4', '#78aff2', '#f4c274', '#be99ef', '#e88e91', '#a8cf82']
const axes: Record<string, string> = {
  market: 'Economic freedom', taxes: 'Taxation', welfare: 'Social protection', progress: 'Social change',
  migration: 'Migration', openness: 'Foreign openness', integration: 'Integration', environment: 'Environment',
  devolution: 'Decentralization', liberties: 'Civil liberties', secularism: 'Secularism', defence: 'Defence spending',
}
const seats = (id: string) => props.assembly?.groups.find(g => g.id === id)?.seats ?? 0
</script>

<template>
  <section class="life" aria-label="Political life">
    <small>Monthly estimates · {{ life.asOf }}</small>
    <h3>{{ power.regime }}</h3>
    <div class="metrics">
      <div v-for="[title, value] in [['Stability', power.stability], ['Legitimacy', power.legitimacy], ['Trust', life.trust]] as const" :key="title">
        <small>{{ title }}</small><strong>{{ n(value) }}</strong>
        <meter min="0" max="100" :value="value" :aria-label="title" />
      </div>
    </div>
    <p v-if="power.crisisMonths" class="warning">Leadership crisis · {{ power.crisisMonths }} months</p>
    <dl>
      <div><dt>Governing basis</dt><dd>{{ life.agreement }}</dd></div>
      <div><dt>Leading issue</dt><dd>{{ life.issue }}</dd></div>
      <div><dt>Private approval</dt><dd>{{ pct(power.approval) }}</dd></div>
      <div><dt>Declared approval</dt><dd>{{ pct(power.declared) }}</dd></div>
    </dl>
    <details class="assembly">
      <summary>Parties, seats and polls</summary>
      <template v-if="assembly">
        <p>{{ assembly.chamber }} · {{ n(assembly.seats) }} seats</p>
        <div class="bar" role="img" :aria-label="assembly.groups.map(g => g.name + ' ' + g.seats).join(', ')">
          <span v-for="(g, i) of assembly.groups" :key="g.id" :style="{ flex: g.seats, background: colors[i % colors.length] }" />
        </div>
        <div v-for="(g, i) of assembly.groups" :key="g.id" class="row">
          <i :style="{ background: colors[i % colors.length] }" />
          <span>{{ g.name }}<small v-if="g.governing"> · Cabinet</small></span><b>{{ n(g.seats) }}</b>
        </div>
      </template>
      <p v-if="life.parties.some(p => p.admitted)">
        {{ life.system.method }}<template v-if="life.system.threshold"> · {{ pct(life.system.threshold) }} threshold</template>
        <template v-if="life.system.preferential"> · Preferential</template>
      </p>
      <p v-if="life.turnout != null">Turnout on {{ life.pollDate }} · {{ pct(life.turnout) }}</p>
      <table aria-label="Party support">
        <thead><tr><th>Party or bloc</th><th>Support</th><th>Poll</th></tr></thead>
        <tbody>
          <tr v-for="p in bySupport" :key="p.id">
            <th scope="row">{{ p.name }}<small v-if="!p.admitted">Outside ballot</small></th>
            <td>{{ pct(p.support) }}</td><td>{{ pct(p.poll) }}</td>
          </tr>
        </tbody>
      </table>
      <small>Support estimates private preferences. Polls include reporting bias and sampling noise.</small>
      <label>Party profile
        <select :value="party.id" @change="focus = ($event.target as HTMLSelectElement).value">
          <option v-for="p in bySupport" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </label>
      <dl>
        <div><dt>Leader</dt><dd>{{ party.leader.name }} · {{ party.leader.age }}</dd></div>
        <div><dt>Experience / appeal</dt><dd>{{ n(party.leader.experience) }} / {{ n(party.leader.appeal) }}</dd></div>
        <div><dt>Seats</dt><dd>{{ seats(party.id) }}</dd></div>
        <div v-if="life.senate"><dt>Upper chamber</dt><dd>{{ life.senate[party.id] ?? 0 }} / {{ life.system.upperSeats }}</dd></div>
        <div v-if="party.votes != null"><dt>Last ballot</dt><dd>{{ n(party.votes) }} votes</dd></div>
        <div><dt>Credibility / loyalty</dt><dd>{{ n(party.credibility) }} / {{ n(party.loyalty) }}</dd></div>
        <div><dt>Unity / reform wing</dt><dd>{{ n(party.cohesion) }} / {{ pct(party.reformWing) }}</dd></div>
        <div v-if="party.campaign"><dt>Campaign strength</dt><dd>{{ n(party.campaign) }}</dd></div>
      </dl>
      <h4>Programme · 0–100</h4>
      <div v-for="(value, key) of party.program" :key="key" class="row">
        <span>{{ axes[key] }}</span><meter min="0" max="100" :value="value" :aria-label="axes[key]" />{{ n(value) }}
      </div>
    </details>
    <details class="assembly">
      <summary>Voters and regions</summary>
      <p>Remembered performance · {{ n(life.memory) }}</p>
      <table aria-label="Electorate">
        <thead><tr><th>Group and leading party</th><th>Share</th><th>Approval</th></tr></thead>
        <tbody><tr v-for="g in life.groups" :key="g.name">
          <th scope="row">{{ g.name }}<small>{{ g.preference }}</small></th><td>{{ pct(g.share) }}</td><td>{{ pct(g.approval) }}</td>
        </tr></tbody>
      </table>
      <template v-for="r of region ? [region] : life.regions" :key="r.id">
        <details>
          <summary>{{ r.name }} · authority {{ n(r.authority) }}</summary>
          <p>{{ n(r.eligible) }} eligible</p>
          <p v-if="r.council">Regional majority · {{ r.council }}</p>
          <p v-if="r.mayor">Municipal leadership · {{ r.mayor }}</p>
          <div v-for="(v, i) of r.support" :key="i" class="row"><span>{{ life.parties[i]?.name }}</span>{{ pct(v) }}</div>
        </details>
      </template>
    </details>
    <details class="assembly">
      <summary>Cabinet and legislation</summary>
      <table aria-label="Cabinet ministers">
        <thead><tr><th>Portfolio</th><th>Skill</th><th>Integrity</th></tr></thead>
        <tbody><tr v-for="m of life.ministers" :key="m.office">
          <th scope="row">{{ m.office }}<small>{{ m.name }} · {{ m.party }}</small></th>
          <td>{{ n(m.skill) }}</td><td>{{ n(m.integrity) }}</td>
        </tr></tbody>
      </table>
      <h4>Enacted budget adjustments</h4>
      <dl>
        <div><dt>Services</dt><dd>{{ pct(100 * life.services) }}</dd></div>
        <div><dt>Transfers</dt><dd>{{ pct(100 * life.transfers) }}</dd></div>
        <div><dt>Payroll contributions</dt><dd>{{ pct(100 * life.payroll) }}</dd></div>
      </dl>
      <article v-for="bill of [...life.bills].reverse()" :key="bill.proposed">
        <small>{{ bill.decided ?? bill.proposed }} · {{ bill.status }}</small>
        <div>{{ bill.title }}</div>
        <small v-if="bill.decided">For {{ bill.yes }}/{{ bill.total }}
          <template v-if="bill.upperYes != null"> · Upper {{ bill.upperYes }}/{{ life.system.upperSeats }}</template>
          <template v-if="bill.referendum != null"> · Referendum {{ pct(bill.referendum) }}</template>
          <template v-if="bill.status !== 'Rejected'"> · Implemented {{ pct(100 * bill.implementation) }}</template>
        </small>
      </article>
    </details>
    <details class="assembly">
      <summary>Power and influence</summary>
      <h4>{{ power.pillar }}</h4>
      <p>{{ power.leader.name }} · age {{ power.leader.age }}</p>
      <dl>
        <div><dt>Health / ambition</dt><dd>{{ n(power.leader.health) }} / {{ n(power.leader.ambition) }}</dd></div>
        <div><dt>Elite loyalty</dt><dd>{{ n(power.loyalty) }}</dd></div>
        <div><dt>Media control</dt><dd>{{ n(power.mediaControl) }}</dd></div>
        <div><dt>Patronage / corruption</dt><dd>{{ n(power.patronage) }} / {{ n(power.corruption) }}</dd></div>
        <div><dt>Strongest lobby</dt><dd>{{ power.lobby }}</dd></div>
        <div><dt>Pressure for reform</dt><dd>{{ n(power.reformPressure) }}</dd></div>
      </dl>
      <table aria-label="Power blocs">
        <thead><tr><th>Bloc and ally</th><th>Influence</th><th>Loyalty</th></tr></thead>
        <tbody><tr v-for="b of power.blocs" :key="b.name">
          <th scope="row">{{ b.name }}<small>Ally · {{ b.ally }}</small></th>
          <td>{{ pct(b.influence) }}</td><td>{{ n(b.loyalty) }}</td>
        </tr></tbody>
      </table>
    </details>
    <details v-if="life.history.length" class="assembly">
      <summary>Political history</summary>
      <article v-for="(item, i) of [...life.history].reverse()" :key="i">
        <small>{{ item.date }} · {{ item.kind }}</small><div>{{ item.detail }}</div>
      </article>
    </details>
    <small>Model estimates include party positions, local contests and personal traits. Some names are simulated.</small>
  </section>
</template>

<style scoped>
.life { overflow-wrap: anywhere; padding-bottom: 12px; }
.life h3, .life h4, .life p { margin: 8px 0; }
.life select { max-width: 100%; width: 100%; margin-top: 5px; }
.life label { display: block; margin: 12px 0; }
.metrics { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; }
.metrics strong { display: block; margin-top: 3px; font-size: 1.15rem; }
.metrics meter { width: 100%; }
.bar, .row { display: flex; align-items: center; }
.bar { height: 12px; border-radius: 4px; overflow: hidden; gap: 2px; margin-bottom: 8px; }
.bar span { height: 100%; }
.row { gap: 8px; margin: 5px 0; font-variant-numeric: tabular-nums; }
.row span { flex: 1; }
.row i { height: 9px; width: 9px; border-radius: 50%; }
.row meter { width: 32%; }
article { padding: 8px 0; border-top: 1px solid #87979d55; }
.warning { color: #efb56f; }
</style>
