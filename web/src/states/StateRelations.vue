<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { fold } from '../observer/preferences'
import { t } from '../observer/locale'
import { term } from './actions'
import { amount, dated, decimal, formName, place, ratio, routeName, tx } from './catalog'
import type { Cabinet, State, Position, Frontier } from './model'
import OfficeIcon from './OfficeIcon.vue'
import PartnerOpinions from './PartnerOpinions.vue'
import StateFlag from './StateFlag.vue'
import FoundingHistory from './FoundingHistory.vue'
import DebtRecord from './DebtRecord.vue'
import PensionRecord from './PensionRecord.vue'
import CharterRecord from './CharterRecord.vue'
import TerritoryMap from './TerritoryMap.vue'
const props = defineProps<{
  state: State; currency?: string; frontier?: Frontier; sheets?: Cabinet['sheets']; settlements?: Cabinet['settlements']
  office?: { party: string | null; caretaker: boolean }; opinions?: Cabinet['opinions']; authorised?: boolean; archive?: boolean
}>()
const emit = defineEmits<{ locate: [id: string]; map: []; treaty: [id: string]; report: [] }>()
const find = ref('')
const restrict = ref('')
const order = ref('name')
const limit = ref(48)
watch([restrict, find, order], () => { limit.value = 48 })
const view = ref('recognition')
const crossings = computed(() => {
  const totals = new Map<string, { open: number; count: number }>()
  for (const link of props.frontier?.crossings ?? []) {
    const row = totals.get(link.country) ?? { open: 0, count: 0 }
    if (!link.obstacle) row.open++
    row.count++
    totals.set(link.country, row)
  }
  return totals
})
const p = computed(() => props.state.partition)
const monetary = computed(() => props.state.monetary)
const d = computed(() => props.state.diplomacy)
const dissolved = computed(() => props.state.status === 'Dissolved')
const historical = computed(() => dissolved.value || props.state.status === 'In exile')
const citizenship = computed(() => d.value.treaties.find(a => a.kind === 'citizenship' && a.partner === props.state.parent &&
  a.on <= props.state.date && (!a.ended || a.ended > props.state.date) && (!a.expires || a.expires > props.state.date)))
const vote = computed(() => d.value.unitedNations)
const total = computed(() => d.value.positions.filter(c => c.recognition).length)
const status = computed(() => total.value === 0 ? 'Unrecognised' :
  total.value * 3 >= 2 * d.value.positions.length ? 'Widely recognised' : 'Partially recognised')
const showOpinions = computed(() => !historical.value && !!props.opinions)
const partners = computed(() => {
  const collator = new Intl.Collator(tx('en', 'cs'))
  const rows = d.value.positions.map(p => {
    const opinion = props.opinions?.[p.country]
    const score = !opinion || order.value === 'name' ? 0
      : order.value === 'gap' ? Math.abs(opinion.fromPartner - opinion.towardPartner)
        : order.value === 'low' ? -opinion.fromPartner : opinion.fromPartner
    return { ...p, label: place(p.country), text: contacts(p), opinion, score }
  })
  return rows.sort((a,b) => b.score - a.score ||
    Number(b.country === props.state.parent) - Number(a.country === props.state.parent) ||
    collator.compare(a.label, b.label))
})
const list = computed(() => {
  const match = fold(find.value.trim())
  return partners.value.filter(x => (!match || fold(x.label + ' ' + x.country).includes(match)) &&
    (!restrict.value || (restrict.value === 'no' ? !x.recognition : x[restrict.value as keyof Position])))
})
const visible = computed(() => showOpinions.value ? list.value.slice(0, limit.value) : list.value)
const modes = { recognition: 'Recognition', no: 'No recognition', transit: 'Transit', embassy: 'Embassy',
  settlement: 'Banking access', credit: 'Loan', sanctions: 'Financial sanctions', embargo: 'Trade embargo' }
function contacts(x: Position) {
  return [x.transit && t('Transit'), x.embassy && t('Embassy'), x.settlement && t('Banking access'), x.credit && t('Loan')]
    .filter(Boolean).join(' · ') || '—'
}
const finance = computed(() => [
  ['Treasury cash', p.value.cash], ['Of which in stabilisation fund', p.value.stabilization],
  ['Public debt', p.value.debt], ['Payment arrears', p.value.arrears],
  ['Bank deposits', p.value.deposits], ['Bank loans', p.value.loans],
] as const)
</script>

<template>
  <div class="state-relations">
    <div :class="office ? 'office-heading' : 'state-row'">
      <div :class="office ? 'state-origin' : 'state-signature'">
        <StateFlag v-if="!office" :flag="state.flag" />
        <div>
          <h3 v-if="office">{{ tx('Diplomatic relations', 'Diplomatické vztahy') }}</h3>
          <h3 v-else v-text="state.name" />
          <small><template v-if="state.parent">{{ routeName(state.route) }} · {{ dated(state.effective) }} · </template><template v-if="!dissolved && state.form">{{ formName(state.form) }}</template></small>
        </div>
      </div>
      <div class="state-actions">
        <button v-if="!office && dissolved" type="button" @click="emit('locate', state.region)">{{ 'Founding region' }} · {{ place(state.region) }}</button>
        <button v-else-if="!office" type="button" @click="emit('locate', state.id)">Show on map</button>
        <button v-if="!dissolved" type="button" class="office-link" data-testid="recognition-map" @click="emit('map')">
          <OfficeIcon v-if="office" name="pin" />{{ t('Recognition map') }}
        </button>
      </div>
    </div>
    <div class="state-meters" :class="{ 'three-facts': !state.parent }">
      <span>{{ historical ? 'Last recorded recognition' : status }}<b>{{ total }} / {{ d.positions.length }}</b></span>
      <span v-if="dissolved">Dissolved on<b>{{ state.dissolvedOn ? dated(state.dissolvedOn) : '—' }}</b></span>
      <span v-else>United Nations<b>{{ state.member ? 'Member' : 'Not a member' }}</b></span>
      <span v-if="state.parent">{{ place(state.parent) }}<b>{{ term(d.response) }}</b></span>
      <span>Last reviewed<b>{{ dated(d.reviewed) }}</b></span>
    </div>
    <nav class="state-tabs state-sublinks" aria-label="State records">
      <button type="button" :aria-pressed="view === 'recognition'" @click="view = 'recognition'">Recognition</button>
      <button v-if="frontier" type="button" :aria-pressed="view === 'territory'" @click="view = 'territory'">Territory</button>
      <button type="button" :aria-pressed="view === 'agreements'" @click="view = 'agreements'">Agreements</button>
      <button type="button" :aria-pressed="view === 'charter'" @click="view = 'charter'">Constitution</button>
      <button v-if="p" type="button" :aria-pressed="view === 'division'" @click="view = 'division'">Handover record</button>
      <button v-if="!office && !archive && (!state.nameHidden || !state.flagHidden)" type="button" class="state-text" @click="emit('report')">Report name or flag</button>
    </nav>
    <template v-if="view === 'recognition'">
      <div class="state-row partner-filter" :class="{ 'with-opinions': showOpinions }">
        <label class="office-search">
          <OfficeIcon name="search" />
          <input v-model="find" type="search" placeholder="Find a partner" aria-label="Find a partner">
        </label>
        <select v-model="restrict" aria-label="Filter partners">
          <option value="">All countries</option>
          <option v-for="(label, key) in modes" :key="key" :value="key">{{ label }}</option>
        </select>
        <select v-if="showOpinions" v-model="order" :aria-label="tx('Order countries by', 'Řazení zemí')">
          <option value="name">{{ tx('Country name', 'Podle názvu') }}</option>
          <option value="high">{{ tx('Most favourable to us', 'Nejlepší mínění o nás') }}</option>
          <option value="low">{{ tx('Least favourable to us', 'Nejhorší mínění o nás') }}</option>
          <option value="gap">{{ tx('Largest difference', 'Největší rozdíl') }}</option>
        </select>
        <small aria-live="polite">{{ list.length }} / {{ partners.length }}</small>
      </div>
      <small v-if="historical">These positions and contacts reflect the last diplomatic review.</small>
      <slot v-else name="availability">
        <small>Available talks reflect current relations. A treaty needs ratification.</small>
      </slot>
      <table class="state-contacts" :class="{ 'with-opinions': showOpinions }">
        <thead>
          <tr>
            <th>Country</th>
            <th>Recognition</th>
            <th v-if="showOpinions">{{ tx('Mutual opinion', 'Vzájemné mínění') }} · ±100</th>
            <th>{{ historical ? 'Recorded contacts' : 'Available talks' }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="x in visible" :key="x.country" :data-partner="x.country">
            <th scope="row">
              <template v-if="dissolved">{{ x.label }}</template>
              <button
                v-else type="button" class="state-text office-link" :aria-label="t('Show on map') + ' · ' + x.label"
                @click="emit('locate', x.country)"
              ><OfficeIcon v-if="office" name="pin" />{{ x.label }}</button>
            </th>
            <td>
              <b :class="x.recognition ? 'state-positive' : 'state-negative'">
                <OfficeIcon v-if="office && x.recognition" name="tick" />
                <template v-if="office">{{ x.recognition ? tx('Recognised', 'Uznáno') : tx('Not recognised', 'Bez uznání') }}</template>
                <template v-else>{{ x.recognition ? 'Yes' : 'No' }}</template>
              </b>
              <small v-if="!['recognition','government','sanctions','embargo'].includes(x.basis)">{{ term(x.basis) }}</small>
              <small v-if="x.sanctions || x.basis === 'sanctions'" class="state-negative">{{ term('sanctions') }}</small>
              <small v-if="x.embargo || x.basis === 'embargo'" class="state-negative">{{ term('embargo') }}</small>
            </td>
            <td v-if="showOpinions">
              <PartnerOpinions v-if="x.opinion" :opinion="x.opinion" />
              <span v-else>—</span>
            </td>
            <td>
              <button
                v-if="authorised && !historical" type="button" class="state-text office-link"
                :aria-label="tx('Negotiate with', 'Zahájit jednání') + ' · ' + x.label" @click="emit('treaty', x.country)"
              >
                {{ x.text === '—' ? t('Diplomacy') : x.text }}<OfficeIcon name="chevron" />
              </button>
              <span v-else>{{ x.text }}</span>
            </td>
          </tr>
        </tbody>
      </table>
      <button v-if="visible.length < list.length" type="button" class="more-partners" @click="limit += 48">
        {{ tx('Show more countries', 'Ukázat další země') }} · {{ visible.length }} / {{ list.length }}
      </button>
      <div v-if="!list.length" class="state-empty">
        <p>No matching countries.</p>
        <button v-if="find || restrict" type="button" @click="find = ''; restrict = ''">{{ tx('Clear filters', 'Zrušit filtry') }}</button>
      </div>
    </template>
    <template v-else-if="view === 'territory' && frontier">
      <TerritoryMap
        v-if="frontier.districts.length && sheets" :frontier="frontier" :sheets="sheets" :country="state.id" :home="state.region"
        @locate="id => emit('locate', id)"
      />
      <div v-if="dissolved" class="state-note">
        <b>No territory remains under this state's sovereignty.</b>
        <p>Open the founding region to see the current administration.</p>
        <button type="button" @click="emit('locate', state.region)">{{ 'Founding region' }} · {{ place(state.region) }}</button>
      </div>
      <h4 v-if="frontier.districts.length">Regional administration</h4>
      <table v-if="frontier.districts.length" class="state-contacts">
        <thead><tr><th>Region</th><th>Sovereignty</th><th>Civil administration</th><th>Tax revenue</th></tr></thead>
        <tbody>
          <tr v-for="r in frontier.districts" :key="r.region">
            <th scope="row">
              <button type="button" class="state-text" @click="emit('locate', r.region)">{{ place(r.region) }}</button>
              <small v-if="r.effective">{{ dated(r.effective) }}</small>
            </th>
            <td>{{ place(r.sovereign) }}</td>
            <td>{{ place(r.administrator) }}
              <small v-if="r.occupier" class="state-negative">{{ 'Occupation' }} · {{ place(r.occupier) }}</small>
              <small v-else-if="r.contested" class="state-negative">Contested control</small>
            </td>
            <td>{{ place(r.treasury) }}</td>
          </tr>
        </tbody>
      </table>
      <template v-if="settlements?.length">
        <h4>Territorial agreements</h4>
        <article v-for="(s,i) in settlements" :key="i" class="state-file">
          <div class="state-row">
            <button type="button" class="state-text" @click="emit('locate', s.regionId)">{{ place(s.regionId) }}</button>
            <b>{{ term(s.outcome ?? s.term) }}</b> {{ place(s.partner) }}
          </div>
          <small>{{ 'Ratified' }} {{ dated(s.respondedOn) }} ·
            <template v-if="s.settledOn">{{ 'Peace' }} {{ dated(s.settledOn) }}</template>
            <template v-else>Awaiting peace settlement</template>
            <template v-if="s.effective"> · {{ 'Effective on' }} {{ dated(s.effective) }}</template>
          </small>
        </article>
      </template>
      <h4 v-if="!dissolved">Land borders</h4>
      <p v-if="!dissolved && !frontier.borders.length">No land neighbours.</p>
      <table v-if="!dissolved && frontier.borders.length" class="state-contacts">
        <thead><tr><th>Country</th><th>Shared border</th><th>Civil contact</th><th>Crossing</th></tr></thead>
        <tbody>
          <tr v-for="b in frontier.borders" :key="b.country">
            <th><button type="button" class="state-text" @click="emit('locate', b.country)">{{ place(b.country) }}</button></th>
            <td>{{ b.legal ? 'Yes' : 'No' }}</td>
            <td>{{ b.civil ? 'Yes' : 'No' }}</td>
            <td v-if="!b.legal">—</td>
            <td v-else-if="b.atWar" class="state-negative">Closed by war</td>
            <td v-else>
              {{ b.passage ? 'Accessible' : 'Blocked' }}
              <small v-if="(crossings.get(b.country)?.count ?? 0) > 1">
                {{ crossings.get(b.country)?.open }} / {{ crossings.get(b.country)?.count }}
              </small>
            </td>
          </tr>
        </tbody>
      </table>
      <small v-if="!dissolved">Commercial traffic also needs customs clearance. Occupation alone does not move a border.</small>
    </template>
    <template v-else-if="view === 'agreements'">
      <dl v-if="state.claimant || state.host || state.gateway" class="state-facts">
        <div v-if="state.claimant"><dt>Territorial claim</dt><dd>{{ place(state.claimant) }}</dd></div>
        <div v-if="state.host"><dt>Host government</dt><dd>{{ place(state.host) }}</dd></div>
        <div v-if="state.gateway"><dt>Freight gateway</dt><dd>{{ state.gateway.port || '—' }}</dd></div>
        <div v-if="state.gateway"><dt>Route availability</dt><dd>{{ ratio(state.gateway.transitAvailability) }}</dd></div>
      </dl>
      <template v-if="monetary">
        <h4>{{ 'Currency policy' }} · {{ monetary.code }}</h4>
        <dl class="state-facts">
          <div><dt>{{ dated(monetary.reviewed) }}</dt><dd>{{ term(monetary.stage) }}</dd></div>
          <div v-if="monetary.partner"><dt>Partner</dt><dd>{{ place(monetary.partner) }}</dd></div>
          <div v-if="state.charter.money === 'own' && monetary.stage !== 'issued'">
            <dt>Funded administrative periods</dt><dd>{{ monetary.settlements }} / 3</dd>
          </div>
          <div v-if="monetary.requiredUsd > 0">
            <dt>Available / required reserves</dt>
            <dd>{{ decimal(monetary.backingUsd) }} / {{ decimal(monetary.requiredUsd) }} {{ 'million' }} USD</dd>
          </div>
        </dl>
        <small v-if="monetary.stage === 'issued'">
          {{ p.currency }} → {{ monetary.code }} · {{ 'Domestic accounts converted at par. External contracts keep their agreed currency.' }}
        </small>
      </template>
      <h4>United Nations</h4>
      <p v-if="!vote">No admission vote recorded.</p>
      <dl v-else class="state-facts">
        <div><dt>{{ dated(vote.on) }}</dt><dd>{{ vote.admitted ? 'Admitted' : 'Not admitted' }}</dd></div>
        <div><dt>Security Council · {{ tx('For / against', 'Pro / proti') }}</dt><dd>{{ vote.councilYes }} / {{ vote.councilNo }}</dd></div>
        <div v-if="vote.vetoes.length"><dt>Veto</dt><dd>{{ vote.vetoes.map(place).join(', ') }}</dd></div>
        <div v-if="vote.assemblyYes + vote.assemblyNo"><dt>General Assembly · {{ tx('For / against', 'Pro / proti') }}</dt><dd>{{ vote.assemblyYes }} / {{ vote.assemblyNo }}</dd></div>
        <div v-if="vote.assemblyYes + vote.assemblyNo"><dt>Abstentions</dt><dd>{{ vote.abstentions }}</dd></div>
      </dl>
      <h4>Bilateral agreements</h4>
      <p v-if="!d.treaties.length">No agreements recorded.</p>
      <table v-else>
        <thead><tr><th>Partner</th><th>Agreement</th><th>Signed</th><th>End date</th></tr></thead>
        <tbody>
          <tr v-for="(agreement, i) in d.treaties" :key="i">
            <th>{{ place(agreement.partner) }}</th>
            <td>
              {{ term(agreement.kind) }}
              <small v-if="agreement.kind === 'guarantee' || agreement.kind === 'provider'">
                {{ place(agreement.subject ?? state.region) }}
              </small>
              <small v-if="agreement.suspended" class="state-negative">{{ term('suspended') }}</small>
              <small v-if="agreement.amountUsd">{{ decimal(agreement.amountUsd) }} {{ 'million USD' }}</small>
              <details v-if="agreement.credit">
                <summary :class="{ 'state-negative': agreement.credit.overdue }">
                  {{ agreement.credit.overdue ? 'Overdue principal' : 'Outstanding principal' }} ·
                  {{ decimal(agreement.credit.outstanding) }} {{ 'million' }} {{ currency ?? monetary?.code ?? p?.currency }}
                </summary>
                <small>{{ 'Principal repaid' }} · {{ decimal(agreement.credit.repaid) }}</small>
                <small>{{ 'Interest paid' }} · {{ decimal(agreement.credit.interest) }}</small>
                <small v-if="agreement.credit.relief">{{ 'Debt relief' }} · {{ decimal(agreement.credit.relief) }}</small>
              </details>
            </td>
            <td>{{ dated(agreement.on) }}</td><td>{{ dated(agreement.ended ?? agreement.expires) }}</td>
          </tr>
        </tbody>
      </table>
    </template>
    <template v-else-if="view === 'charter'">
      <h4 v-if="!dissolved">{{ 'Government' }} · {{ dated(state.date) }}</h4>
      <dl v-if="!dissolved" class="state-facts">
        <div><dt>Form of government</dt><dd>{{ state.form ? formName(state.form) : status }}</dd></div>
        <div><dt>{{ office?.caretaker ? 'Caretaker government' : 'Governing party' }}</dt><dd>{{ state.party || t('Independent') }}</dd></div>
        <div v-if="office?.party && office.party !== state.party"><dt>Your party affiliation</dt><dd>{{ office.party }}</dd></div>
        <div v-if="state.federalMembers?.length"><dt>Federation</dt><dd>{{ state.federalMembers.map(place).join(' · ') }}</dd></div>
      </dl>
      <FoundingHistory v-if="state.story" :story="state.story" />
      <h4 v-if="state.parent">{{ 'Founding charter' }} · {{ dated(state.effective) }}</h4>
      <CharterRecord v-if="state.parent" :charter="state.originalCharter ?? state.charter" :form="state.foundingForm" />
      <details v-if="state.originalCharter && state.form">
        <summary>Amended charter</summary>
        <CharterRecord :charter="state.charter" :form="state.form" />
      </details>
    </template>
    <template v-else>
      <h4>{{ dated(p.on) }} · {{ place(state.parent) }} → <span v-text="state.name" /></h4>
      <p>Residents and local facilities follow the territory. Financial stocks follow the agreed population share unless settled separately.</p>
      <div class="state-columns">
        <div>
          <h4>Public and bank accounts · {{ 'million' }} {{ p.currency }}</h4>
          <dl class="state-facts">
            <div v-for="[label, value] in finance" :key="label"><dt>{{ label }}</dt><dd>{{ decimal(value) }}</dd></div>
            <div><dt>Foreign reserves · {{ 'million USD' }}</dt><dd>{{ decimal(p.reservesUsd) }}</dd></div>
            <div><dt>Foreign fund · {{ 'million USD' }}</dt><dd>{{ decimal(p.fundUsd) }}</dd></div>
            <div v-if="p.outstanding || p.firstInstalment"><dt>Compensation paid</dt><dd>{{ decimal(state.paid) }}</dd></div>
            <div v-if="p.outstanding"><dt>Remaining compensation</dt><dd>{{ decimal(Math.max(0, p.firstInstalment + p.outstanding - state.paid)) }}</dd></div>
          </dl>
        </div>
        <div>
          <h4>Territory and services</h4>
          <dl class="state-facts">
            <div><dt>Region</dt><dd>{{ place(state.region) }}</dd></div>
            <div><dt>Residents</dt><dd>{{ amount(p.residents) }} · {{ ratio(p.share) }}</dd></div>
            <div v-if="p.pensionRecipients != null"><dt>Estimated pension recipients</dt><dd>{{ amount(p.pensionRecipients) }}</dd></div>
            <div><dt>Food stock</dt><dd>{{ decimal(p.foodStock) }} {{ 'food units' }}</dd></div>
            <div><dt>Energy stock</dt><dd>{{ decimal(p.energyStock) }} {{ 'units' }}</dd></div>
            <div v-if="p.gridCapacity"><dt>Cross-border grid capacity</dt><dd>{{ decimal(p.gridCapacity) }} TWh</dd></div>
            <div><dt>Transit</dt><dd>{{ place(p.transit) }}</dd></div>
            <div v-if="p.replacementSeat"><dt>New seat of former government</dt><dd>{{ place(p.replacementSeat) }}</dd></div>
            <div><dt>Troops in service</dt><dd>{{ amount(p.army) }}</dd></div>
            <div><dt>Of which defected</dt><dd>{{ amount(p.defectors) }}</dd></div>
            <div><dt>Military bases</dt><dd>{{ amount(p.bases) }}</dd></div>
            <div v-if="state.story?.withdrawal?.dispatched"><dt>Warheads dispatched</dt><dd>{{ amount(state.story.withdrawal.dispatched) }}</dd></div>
            <div v-if="state.story?.withdrawal?.diverted"><dt>Incoming warheads diverted</dt><dd>{{ amount(state.story.withdrawal.diverted) }}</dd></div>
          </dl>
        </div>
      </div>
      <small>Foreign forces keep their chain of command. Nuclear weapons remain under the control of their original owner.</small>
      <DebtRecord
        v-if="state.debtHandover" :ledger="state.debtHandover" :code="monetary?.code ?? p.currency"
        :original="p.currency" :parent="state.parent"
      />
      <h4>{{ 'Residents’ rights' }} · {{ dated(state.date) }}</h4>
      <dl class="state-facts" data-testid="resident-rights">
        <div><dt>Dual citizenship and residence</dt><dd>{{ citizenship ? dated(citizenship.on) : 'No bilateral agreement' }}</dd></div>
        <div v-if="citizenship"><dt>Reciprocal right to work</dt><dd>{{ state.citizenshipAccess ? 'Rights in force' : 'Suspended' }}</dd></div>
      </dl>
      <small v-if="citizenship">Residents at separation may keep their previous citizenship. War can suspend cross-border work without revoking citizenship.</small>
      <PensionRecord v-if="p.pensions" :division="p.pensions" :payments="state.pensionSettlement" :currency="p.currency" />
      <small v-else-if="p.pensionRecipients != null">The last pension roll is split by residence. The original government retains the record of payments already made.</small>
    </template>
  </div>
</template>
