<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'
import PartyCompass from './visual/PartyCompass.vue'
import { reportText } from './observer/reports'
import { t } from './observer/locale'
import { localRegion } from './observer/place-names'
import CreditButton from './CreditButton.vue'
import { percentLabel, periodLabel, durationLabel, numberFormat } from './format'
import { computed, ref } from 'vue'
import FederalResults from './FederalResults.vue'
import RegimeTimeline from './RegimeTimeline.vue'
import SeatMap from './visual/SeatMap.vue'
import { partyIndices } from './visual/seating'
import { ink } from './visual/ink'
import { tx } from './states/catalog'
import PartyExplorer from './PartyExplorer.vue'
import type { Country, PoliticalReport } from './api'

const props = defineProps<{ life: PoliticalReport; assembly: Country['assembly']; regionId?: string }>()
const closed = computed(() => ['Non-competitive selection', 'Internal appointment', 'Appointed commission'].includes(props.life.system.method))
const order = computed(() => props.life.order)
const power = computed(() => props.life.power)
const bySupport = computed(() => [...props.life.parties].sort((a, b) => b.support - a.support))
const focus = ref('')
const party = computed(() => bySupport.value.find(p => p.id === focus.value) ?? bySupport.value[0]!)
const region = computed(() => props.life.regions.find(r => r.id === props.regionId))
const fmt = numberFormat({ maximumFractionDigits: 1 })
const n = (value: number) => fmt.format(value)
const pct = (value: number) => percentLabel(value / 100)
const axes: Record<string, string> = {
  market: 'Economic freedom', taxes: 'Taxation', welfare: 'Social protection', progress: 'Social change',
  migration: 'Migration', openness: 'Foreign openness', integration: 'Integration', environment: 'Environment',
  stateScope: 'Scope of government', devolution: 'Decentralization', liberties: 'Civil liberties', secularism: 'Secularism', defence: 'Defence spending',
}
const seats = (id: string) => props.assembly?.groups.find(g => g.id === id)?.seats ?? 0
const model = computed(() => props.life.partiesDetail)
const name = (id: string) => props.life.parties.find(p => p.id === id)?.name ??
  props.assembly?.groups.find(g => g.id === id)?.name ?? model.value?.archive.find(p => p.id === id)?.name ?? t('Independent (nonpartisan)')
const colors = computed(()=>partyIndices([...props.life.parties,...props.assembly?.groups??[],...props.assembly?.previous??[]].map(p=>p.id)))
const color = (id:string)=>ink(colors.value.get(id)??-1)
const senate=computed(()=>Object.entries(props.life.senate??{}).map(([id,count])=>{
 const g=props.assembly?.groups.find(g=>g.id===id)
 return {...g,id,name:name(id),seats:count}
}))
const duration = (a: string, b: string) => Math.round((Date.parse(b) - Date.parse(a)) / 86400000)
</script>

<template>
  <section class="life" aria-label="Political life">
    <small>{{ life.asOf }}</small>
    <h3>{{ t(order?.authority ?? power.regime) }}</h3>
    <p v-if="order && order.authority !== order.level">{{ t(order.level) }}</p>
    <p v-if="order?.suspended" class="warning">{{ t('Constitution and elections suspended') }}</p>
    <p v-if="order?.settlement">{{ t(order.settlement) }}</p>
    <p v-if="order?.transitionTerm">
      {{ t(order.transitionTerm.flexible ? 'Transition timetable' : 'End of agreed interim term') }}
      · {{ periodLabel(order.transitionTerm.review) }}
    </p>
    <div class="metrics">
      <div v-for="[title, value] in [['Stability', power.stability], ['Legitimacy', power.legitimacy], ['Trust', life.trust]] as const" :key="title">
        <small>{{ title }}</small><strong>{{ n(value) }}<CreditButton v-if="title !== 'Trust'" :metric="title === 'Stability' ? 'stability' : 'legitimacy'" /></strong>
        <meter min="0" max="100" :value="value" :aria-label="t(title)" />
      </div>
    </div>
    <p v-if="power.charterMonths">
      {{ t('Constitutional reform') }} ·
      {{ t(power.charterAdopted ? 'Constitution adopted' : power.charterMonths >= 66 ? 'Party registration' :
        power.charterMonths >= 42 ? 'Public consultations' : 'Drafting the constitution') }}
    </p>
    <details v-if="order">
      <summary>{{ tx('Social tension','Společenské napětí') }}</summary>
      <Signals
        :title="tx('Pressure on the government','Tlak na vládu')" :limit="100"
        :rows="[{name:tx('Protest','Protesty'),value:order.protest},{name:tx('Organised opposition','Organizovaná opozice'),value:order.organization},{name:tx('Rival control','Kontrola soupeřů'),value:order.rivalControl},{name:tx('Corruption','Korupce'),value:power.corruption}]"
      />
    </details>
    <p v-if="power.crisisMonths" class="warning">Leadership crisis · {{ durationLabel(power.crisisMonths, 'month') }}</p>
    <dl>
      <div><dt>Governing basis</dt><dd>{{ life.agreement }}</dd></div>
      <div v-if="life.defenseMandate != null">
        <dt>Collective defence mandate</dt><dd>{{ t(life.defenseMandate ? 'Approved' : 'Military neutrality') }}</dd>
      </div>
      <template v-if="life.presidentialPact">
        <div><dt>Coalition seats / majority needed</dt><dd>{{ life.presidentialPact.seats }} / {{ life.presidentialPact.majority }}</dd></div>
        <div><dt>Presidential coalition</dt><dd>{{ life.presidentialPact.partners.map(id => life.parties.find(p => p.id === id)?.name ?? id).join(' · ') }}</dd></div>
        <div v-if="life.presidentialPact.minorityMonths"><dt>Without a majority</dt><dd>{{ durationLabel(life.presidentialPact.minorityMonths, 'month') }}</dd></div>
        <div v-if="life.presidentialPact.crisis" class="warning"><dt>Presidential coalition crisis</dt><dd>{{ n(life.presidentialPact.pressure) }} / 100</dd></div>
      </template>
      <div><dt>Leading issue</dt><dd>{{ life.issue }}</dd></div>
      <div><dt>Private approval</dt><dd>{{ pct(power.approval) }}</dd></div>
      <div><dt>Declared approval</dt><dd>{{ pct(power.declared) }}</dd></div>
    </dl>
    <details v-if="order" class="assembly">
      <summary>{{ t('Government and constitution') }}</summary>
      <dl>
        <div><dt>{{ t('State form') }}</dt><dd>{{ t(order.form) }}</dd></div>
        <div v-if="!order.suspended"><dt>{{ t('System of government') }}</dt><dd>{{ t(order.system) }}</dd></div>
        <div
          v-for="[title, value] in [['Institutional resilience', order.resilience],
                                    ['Army loyalty', order.armyLoyalty], ['Officer ambition', order.officerAmbition],
                                    ['Police loyalty', order.securityLoyalty], ['Protest intensity', order.protest],
                                    ['Opposition organization', order.organization], ['Electoral bias', order.electoralBias]] as const" :key="title"
        >
          <dt>{{ t(title) }}</dt><dd>{{ n(value) }} / 100</dd>
        </div>
        <div v-if="order.strikeMonths"><dt>{{ t('General strike') }}</dt><dd>{{ durationLabel(order.strikeMonths, 'month') }}</dd></div>
        <div v-if="order.rivalControl >= 20"><dt>{{ t('Rival administration') }}</dt><dd>{{ n(order.rivalControl) }} / 100</dd></div>
        <div v-if="order.rivalControl >= 20 || order.exile"><dt>{{ t('Recognition of challengers') }}</dt><dd>{{ n(order.recognition) }} / 100</dd></div>
        <div v-if="order.suppressedParty"><dt>{{ t('Banned party') }}</dt><dd>{{ order.suppressedParty }}</dd></div>
      </dl>
      <p v-if="order.exile">{{ t('Government in exile') }}</p>
      <p v-if="order.unlimitedTerms && !order.suspended">{{ t('Presidential term limits lifted') }}</p>
    </details>
    <RegimeTimeline v-if="order" :history="order.history" />
    <FederalResults v-if="life.congress" :life="life" :congress="life.congress" :region-id="regionId" />
    <details class="assembly">
      <summary>{{ closed ? 'Representation and opinion blocs' : 'Parties, seats and polls' }}</summary>
      <template v-if="assembly">
        <SeatMap
          :title="t(assembly.chamber)" :groups="assembly.groups" :majority="assembly.majority" :previous="assembly.previous"
          :total="assembly.seats" :colors="color" :closed="closed" @select="focus=$event"
        />
        <SeatMap
          v-if="senate.length&&life.system.upperSeats" :title="tx('Upper chamber','Horní komora')" :groups="senate"
          :total="life.system.upperSeats" :colors="color" :closed="closed" @select="focus=$event"
        />
      </template>
      <p v-if="closed || life.parties.some(p => p.admitted)">
        {{ t(life.system.method) }}<template v-if="life.system.threshold">
          · {{ pct(life.system.threshold) }} {{ t(life.districtThreshold ? 'threshold in each constituency' : 'threshold') }}
          <template v-if="life.roundedThreshold"> ({{ t('vote shares rounded to whole percentages') }})</template>
        </template>
        <template v-if="life.system.preferential"> · Preferential</template>
      </p>
      <p v-if="!closed && life.turnout != null">Turnout on {{ life.pollDate }} · {{ pct(life.turnout) }}</p>
      <PartyCompass :life="life" :color="color" @select="focus=$event" />
      <Signals
        v-if="power.blocs?.length" :title="tx('Balance of power','Rozložení moci')" :limit="100"
        :rows="power.blocs.map(b=>({name:b.name,value:b.influence,detail:tx('Loyalty','Loajalita')+' '+n(b.loyalty)}))"
      />
      <table aria-label="Party support">
        <thead><tr><th>Party or bloc</th><th>Support</th><th v-if="!closed">Poll</th></tr></thead>
        <tbody>
          <tr v-for="p in bySupport" :key="p.id">
            <th scope="row">{{ p.name }}<small v-if="!p.admitted">Outside ballot</small></th>
            <td>{{ pct(p.support) }}<CreditButton :party="p.id" :subject="p.name" metric="party" /></td><td v-if="!closed">{{ pct(p.poll) }}</td>
          </tr>
        </tbody>
      </table>
      <small v-if="closed">Support includes views outside the legislature.</small>
      <label>Party profile
        <select :value="party.id" @change="focus = ($event.target as HTMLSelectElement).value">
          <option v-for="p in bySupport" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </label>
      <PartyExplorer v-if="model" :life="life" :model="model" :party-id="party.id" :axes="axes" :color="color" @select="focus = $event" />
      <dl>
        <div><dt>Leader</dt><dd>{{ party.name }}</dd></div>
        <div><dt>Seats</dt><dd>{{ seats(party.id) }}</dd></div>
        <div v-if="life.senate"><dt>Upper chamber</dt><dd>{{ life.senate[party.id] ?? 0 }} / {{ life.system.upperSeats }}</dd></div>
        <div v-if="party.votes != null"><dt>Last ballot</dt><dd>{{ n(party.votes) }} votes</dd></div>
        <div><dt>Credibility / loyalty</dt><dd>{{ n(party.credibility) }} / {{ n(party.loyalty) }}</dd></div>
        <div><dt>Unity / reform wing</dt><dd>{{ n(party.cohesion) }} / {{ pct(party.reformWing) }}</dd></div>
        <div v-if="party.campaign"><dt>Campaign strength</dt><dd>{{ n(party.campaign) }}</dd></div>
      </dl>
      <h4>Programme · 0–100</h4>
      <div v-for="(value, key) of party.program" :key="key" class="row">
        <span>{{ axes[key] }}</span><meter min="0" max="100" :value="value" :aria-label="t(axes[key] ?? key)" />{{ n(value) }}
      </div>
    </details>
    <details class="assembly" :open="!!region">
      <summary>Voters and regions</summary>
      <p v-if="model">Undecided · {{ pct(model.undecided) }}</p>
      <p>Remembered performance · {{ n(life.memory) }}</p>
      <table aria-label="Electorate">
        <thead><tr><th>Group and leading party</th><th>Share</th><th>Approval</th></tr></thead>
        <tbody><tr v-for="g in life.groups" :key="g.name">
          <th scope="row">{{ g.name }}<small>{{ g.preference }}</small><small v-if="g.undecided != null">Undecided · {{ pct(g.undecided) }}</small></th><td>{{ pct(g.share) }}</td><td>{{ pct(g.approval) }}</td>
        </tr></tbody>
      </table>
      <template v-for="r of region ? [region] : life.regions" :key="r.id">
        <details>
          <summary>{{ localRegion(r) }} · authority {{ n(r.authority) }}</summary>
          <p>{{ n(r.eligible) }} eligible</p>
          <template v-if="r.seats && life.system.method === 'Hagenbach–Bischoff'">
            <h4>{{ t('Cantonal seats') }} · {{ life.pollDate }}</h4>
            <div v-for="(count, id) of r.seats" :key="id" class="row"><span>{{ name(id) }}</span><b>{{ count }}</b></div>
          </template>
          <p v-if="!r.sharedCouncil && (r.council || r.regionalVote)">
            {{ t('Regional leadership') }}<template v-if="r.council"> · {{ t(r.council) }}</template>
            <small v-if="r.regionalVote?.elected">{{ t('Last regional election') }} · {{ periodLabel(r.regionalVote.elected) }}</small>
            <small v-if="r.regionalVote?.postponed">{{ t('Vote postponed since') }} · {{ periodLabel(r.regionalVote.postponed) }}</small>
          </p>
          <p v-if="r.mayor || r.municipalVote">
            {{ t(r.sharedCouncil ? 'Joint city and regional council' : 'Municipal leadership') }}<template v-if="r.mayor"> · {{ t(r.mayor) }}</template>
            <small v-if="r.municipalVote?.elected">{{ t('Last municipal election') }} · {{ periodLabel(r.municipalVote.elected) }}</small>
            <small v-if="r.municipalVote?.postponed">{{ t('Vote postponed since') }} · {{ periodLabel(r.municipalVote.postponed) }}</small>
          </p>
          <div v-for="(v, i) of r.support" :key="i" class="row"><span>{{ life.parties[i]?.name }}<small v-if="r.branches">Local network · {{ n(r.branches[i]!) }}</small></span>{{ pct(v) }}</div>
        </details>
      </template>
    </details>
    <details class="assembly">
      <summary>Cabinet and legislation</summary>
      <template v-if="model">
        <p v-if="!life.congress">Budget · {{ model.pact.budget }} · {{ model.pact.disputes }} disputes</p>
        <p v-if="model.pact.confidenceVotes != null">Votes of confidence · {{ model.pact.confidenceVotes }}</p>
        <details>
          <summary>Government commitments</summary>
          <small>Tax and service outcomes use percentage points. Other targets use the enacted policy index.</small>
          <article v-for="(g, i) of model.commitments.filter(g => g.term === model!.pact.term && g.agreed)" :key="i">
            <small>{{ name(g.sponsor) }} · {{ g.announced }}</small>
            <div>{{ g.policy }} · <b>{{ g.status }}</b></div>
            <div>{{ n(g.start) }} → {{ n(g.target) }} · Actual {{ n(g.actual) }}</div>
            <small v-if="g.reason">{{ g.reason }}</small>
          </article>
          <p v-if="!model.pact.priorities.length">No agreed priorities</p>
        </details>
        <details>
          <summary>Cabinet timeline</summary>
          <article v-for="(c, i) in [...model.cabinets].reverse()" :key="i">
            <small>{{ c.since }} · {{ durationLabel(duration(c.since, model.cabinets[model.cabinets.length-i]?.since ?? life.asOf), 'day') }}</small>
            <div>{{ c.arrangement }}</div>
            <small>{{ c.parties.map(id => t(name(id))).join(' · ') }}</small>
          </article>
        </details>
      </template>
      <table v-if="life.ministers.length" aria-label="Cabinet ministers">
        <thead><tr><th>Portfolio</th><th>Skill</th><th>Integrity</th></tr></thead>
        <tbody><tr v-for="m of life.ministers" :key="m.office">
          <th scope="row">{{ m.office }}<small>{{ m.party }}</small></th>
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
        <small v-if="bill.sponsor">Sponsor · {{ name(bill.sponsor) }}</small>
        <small v-if="bill.amendment">Amendment · {{ name(bill.amendment) }}</small>
        <Signals
          v-if="bill.decided&&bill.total" kind="ring" :title="tx('Recorded vote','Výsledek hlasování')+' · '+bill.decided"
          :rows="[{name:tx('In favour','Pro'),value:bill.yes},{name:tx('Other mandates','Ostatní mandáty'),value:bill.total-bill.yes}]"
        />
        <details v-if="bill.division && Object.keys(bill.division).length">
          <summary>Votes in favour by party</summary>
          <div v-for="(yes, id) in bill.division" :key="id" class="row"><span>{{ name(id) }}</span>{{ yes }}</div>
        </details>
        <template v-if="bill.publicVote">
          <small>{{ t(bill.publicVote.kind) }} · {{ bill.publicVote.deadline }}</small>
          <small v-if="bill.publicVote.kind !== 'Constitutional referendum'">
            <span>Signatures</span> {{ n(bill.publicVote.signatures) }} / {{ n(bill.publicVote.kind === 'Popular initiative' ? 100000 : 50000) }}
          </small>
          <small v-if="bill.publicVote.cantonsYes != null && bill.publicVote.kind !== 'Optional referendum'">
            <span>Cantonal votes</span> {{ bill.publicVote.cantonsYes }} / {{ bill.publicVote.cantonsTotal }}
          </small>
        </template>
        <small v-if="bill.decided"><template v-if="bill.total">For {{ bill.yes }}/{{ bill.total }}</template>
          <template v-if="bill.upperYes != null"> · Upper {{ bill.upperYes }}/{{ life.system.upperSeats }}</template>
          <template v-if="bill.delegationsYes != null"> · <span>State delegations</span> {{ bill.delegationsYes }}/4</template>
          <template v-if="bill.review"> · <span>{{ life.congress ? bill.review : bill.review === 'Cleared' ? 'Council approval' : bill.review === 'Mediated' ? 'Approved after mediation' : 'Returned by council' }}</span></template>
          <template v-if="bill.assent != null && !life.congress"> · <span>{{ bill.assent ? 'Royal assent' : 'Assent withheld' }}</span></template>
          <template v-if="bill.referendum != null"><span v-if="bill.total"> · </span>Referendum {{ pct(bill.referendum) }}</template>
          <template v-if="bill.status !== 'Rejected'"> · Implemented {{ pct(100 * bill.implementation) }}</template>
        </small>
      </article>
    </details>
    <details class="assembly">
      <summary>Power and influence</summary>
      <h4>{{ power.pillar }}</h4>
      <p>{{ life.officeParty }}</p>
      <dl>
        <template v-if="life.mandate">
          <div><dt>{{ t('Political polarization') }}</dt><dd>{{ pct(100 * life.mandate.polarization) }}</dd></div>
          <div v-if="life.mandate.resistance >= 0.01"><dt>{{ t('Regional resistance') }}</dt><dd>{{ pct(100 * life.mandate.resistance) }}</dd></div>
          <div v-if="life.mandate.militias >= 0.01"><dt>{{ t('Paramilitary activity') }}</dt><dd>{{ pct(100 * life.mandate.militias) }}</dd></div>
          <div v-if="life.mandate.veto"><dt>{{ t('Coalition veto') }}</dt><dd>{{ t('Executive powers') }}</dd></div>
          <div v-if="life.mandate.draft != null"><dt>{{ t('Military service') }}</dt><dd>{{ t(life.mandate.draft ? 'Conscription' : 'Volunteer service') }}</dd></div>
          <div v-if="life.mandate.crisisMonths"><dt>{{ t('Institutional crisis') }}</dt><dd>{{ durationLabel(life.mandate.crisisMonths, 'month') }}</dd></div>
        </template>
        <div><dt>Elite loyalty</dt><dd>{{ n(power.loyalty) }}<CreditButton metric="loyalty" /></dd></div>
        <div><dt>Media control</dt><dd>{{ n(power.mediaControl) }}<CreditButton metric="media" /></dd></div>
        <div><dt>Patronage / corruption</dt><dd>{{ n(power.patronage) }} / {{ n(power.corruption) }}<CreditButton metric="corruption" /></dd></div>
        <div><dt>Strongest lobby</dt><dd>{{ power.lobby }}</dd></div>
        <div><dt>Pressure for reform</dt><dd>{{ n(power.reformPressure) }}<CreditButton metric="reform" /></dd></div>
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
        <small>{{ item.date }} · {{ item.kind }}</small><div>{{ reportText(item.detail) }}</div>
      </article>
    </details>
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
.row { display: flex; align-items: center; }
.row { gap: 8px; margin: 5px 0; font-variant-numeric: tabular-nums; }
.row span { flex: 1; }
.row i { height: 9px; width: 9px; border-radius: 50%; }
.row meter { width: 32%; }
article { padding: 8px 0; border-top: 1px solid #87979d55; }
.warning { color: var(--gold); }
</style>
