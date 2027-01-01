<script setup lang="ts">
import { computed } from 'vue'
import { durationLabel } from '../format'
import { amount, dated, decimal, place, tx } from './catalog'
import { topic } from './actions'
import type { Cabinet, Decision } from './model'
import { nationalOption } from './national'
import OfficeIcon from './OfficeIcon.vue'
import CabinetWars from './CabinetWars.vue'
import ForceSummary from './ForceSummary.vue'
import SecretService from './SecretService.vue'

const props = defineProps<{ cabinet: Cabinet; active: boolean; currency?: string; busy: boolean }>()
const emit = defineEmits<{ decide: [id: string, target?: string]; submit: [decision: Decision]; locate: [id: string] }>()
const intel = computed(() => props.cabinet.intelligence)
const army = computed(() => props.cabinet.defence)
const postsManaged = computed(() => !!props.cabinet.state.parent || !!props.cabinet.office.intelligenceDirected ||
  props.cabinet.office.intelligenceStaff > 0)
const office = computed(() => props.cabinet.office)
const can = (id: string) => props.cabinet.powers.some(p => p.id === id)
</script>

<template>
  <div class="office-heading">
    <h3>{{ tx('National security', 'Bezpečnost státu') }}</h3>
    <div v-if="active" class="office-links">
      <button v-for="id in ['doctrine','mobilization','procurement'].filter(can)" :key="id" type="button" class="state-text" @click="emit('decide', id)">{{ topic(id) }}</button>
    </div>
  </div>
  <p v-if="!active">Access to new confidential reports is suspended.</p>
  <template v-else>
    <div v-if="cabinet.defence" class="state-meters">
      <span>Troops in service<b>{{ amount(cabinet.defence.activePersonnel) }}</b></span>
      <span>{{ tx('Mobilised', 'Mobilizováno') }}<b>{{ amount(cabinet.defence.mobilizedPersonnel) }}</b></span>
      <span>{{ tx('Reserves', 'Zálohy') }}<b>{{ cabinet.defence.reserves == null ? '—' : amount(cabinet.defence.reserves) }}</b></span>
      <span>Active fronts<b>{{ amount(cabinet.today.fronts) }}</b></span>
    </div>
    <CabinetWars :cabinet="cabinet" :busy="busy" @submit="emit('submit', $event)" @locate="emit('locate', $event)" @peace="emit('decide', 'peace', $event)" />
    <div class="office-layout security-layout">
      <div v-if="army">
        <h3 class="office-rule">{{ tx('Armed forces', 'Ozbrojené síly') }}</h3>
        <dl class="office-ledger">
          <div v-if="army.serviceSystem">
            <dt>{{ topic('service') }}</dt><dd>{{ nationalOption(army.serviceSystem) }}</dd>
          </div>
          <div v-if="army.doctrine">
            <dt>{{ tx('Doctrine in use', 'Uplatňovaná doktrína') }}</dt><dd>{{ nationalOption(army.doctrine) }}</dd>
          </div>
          <div v-if="army.orders?.doctrine && army.orders.doctrine !== army.doctrine">
            <dt>
              {{ tx('Ordered doctrine', 'Nařízená doktrína') }}
              <small v-if="army.orders.doctrineOrderedOn">{{ dated(army.orders.doctrineOrderedOn) }}</small>
            </dt>
            <dd>{{ nationalOption(army.orders.doctrine) }}</dd>
          </div>
          <div>
            <dt>{{ tx('Call-ups last month', 'Povoláno za poslední měsíc') }}</dt>
            <dd>{{ amount(army.lastCallups) }}</dd>
          </div>
          <div>
            <dt>{{ tx('Releases last month', 'Propuštěno za poslední měsíc') }}</dt>
            <dd>{{ amount(army.lastReleases) }}</dd>
          </div>
          <div v-if="army.orders?.reservePercent != null">
            <dt>{{ tx('Reserve target', 'Cílový podíl záloh') }}</dt><dd>{{ army.orders.reservePercent }} %</dd>
          </div>
          <div v-if="army.orders?.recruitment != null">
            <dt>{{ tx('Recruitment ceiling', 'Strop náboru') }}</dt><dd>{{ army.orders.recruitment }} %</dd>
          </div>
          <div>
            <dt>{{ tx('Available for procurement', 'Volné prostředky na výzbroj') }}</dt>
            <dd>{{ decimal(army.budget) }} {{ 'million' }} {{ army.currency }}</dd>
          </div>
        </dl>
        <div class="office-links">
          <button v-for="id in ['service', 'recruitment'].filter(can)" :key="id" class="state-text office-link" type="button" @click="emit('decide', id)">
            {{ topic(id) }} <OfficeIcon name="arrow" />
          </button>
        </div>
        <ForceSummary :army="army" />
        <template v-if="army.nuclear">
          <h4 class="office-rule">{{ tx('Nuclear policy', 'Jaderná politika') }}</h4>
          <dl class="office-ledger">
            <div><dt>{{ topic('alert') }}</dt><dd>{{ army.nuclear.alert }} / 3</dd></div>
            <div><dt>{{ tx('No first use pledge', 'Závazek nepoužít jaderné zbraně jako první') }}</dt><dd>{{ army.nuclear.pledged ? 'Yes' : 'No' }}</dd></div>
          </dl>
        </template>
        <div v-if="army.purchases.length">
          <h4 class="office-rule">{{ tx('Recent purchases', 'Poslední nákupy') }}</h4>
          <dl class="office-ledger">
            <div v-for="(p, i) in army.purchases" :key="i">
              <dt>{{ amount(p.quantity) }} × {{ nationalOption(p.type) }}<small>{{ place(p.regionId) }}</small></dt>
              <dd>
                {{ nationalOption(p.status) }}
                <small v-if="p.instalments > 1">
                  {{ tx('Payments', 'Splátky') }} {{ p.paid }}/{{ p.instalments }} · {{ decimal(p.monthlyPayment) }} mil. {{ army.currency }}
                </small>
              </dd>
            </div>
          </dl>
        </div>
      </div>
      <aside :class="{ 'office-brief': army }">
        <h3 class="office-rule">Confidential briefing</h3>
        <dl v-if="postsManaged" class="office-ledger">
          <div><dt>Staff</dt><dd>{{ amount(office.intelligenceStaff) }}</dd></div>
          <div><dt>Monthly allocation</dt><dd>{{ decimal(office.intelligenceSpending) }} {{ 'million' }} {{ currency }}</dd></div>
          <div v-if="intel"><dt>Capability</dt><dd>{{ intel.quality }} / 100</dd></div>
          <div v-if="intel"><dt>Last reviewed</dt><dd>{{ dated(intel.reviewedOn) }}</dd></div>
        </dl>
        <p v-else class="state-help">{{ tx('The service operates under its existing mandate. An approved staffing budget is required for private briefings.',
                                           'Služba pokračuje v dosavadní činnosti. Pro přístup k důvěrným zprávám musí vláda schválit financování pracovních míst.') }}</p>
        <p v-if="postsManaged && !office.intelligenceStaff">New reports need an approved mandate and paid posts.</p>
        <p v-else-if="office.intelligenceStaff && !intel">Waiting for the first assessment.</p>
        <button v-if="can('intelligence')" class="state-text office-link" type="button" @click="emit('decide', 'intelligence')">
          {{ 'Review intelligence funding' }} <OfficeIcon name="arrow" />
        </button>
      </aside>
    </div>
    <SecretService
      v-if="cabinet.directorate && can('intelligence')" :key="cabinet.office.leader.mandate"
      :cabinet="cabinet" :data="cabinet.directorate" :busy="busy" @submit="emit('submit', $event)"
    />
    <template v-if="intel">
      <h4>Security reports</h4>
      <p v-if="!intel.reports.length">No current reports.</p>
      <article v-for="(r, i) in intel.reports" :key="i" class="state-file">
        <div class="state-row"><b>{{ place(r.subject) }} · {{ r.kind }}</b><time>{{ dated(r.on) }}</time></div>
        <small>{{ place(r.concerned) }} · {{ r.confidence }} % · {{ r.verified ? 'Verified' : 'Unconfirmed' }} · {{ durationLabel(r.age, 'day') }}</small>
      </article>
      <h4>{{ tx('Country assessments', 'Hodnocení zemí') }}</h4>
      <table v-if="intel.assessments.length">
        <thead><tr><th>Country</th><th>Confidence</th><th>Personnel</th><th>Readiness</th><th>Stability</th></tr></thead>
        <tbody><tr v-for="a in intel.assessments" :key="a.subject">
          <th scope="row">{{ place(a.subject) }}<small>{{ dated(a.on) }}</small></th>
          <td>{{ a.confidence }} %<small v-if="a.conflicting">Conflicting reports</small></td>
          <td>{{ a.personnel == null ? '—' : amount(a.personnel) }}</td><td>{{ a.readiness ?? '—' }}</td><td>{{ a.stability ?? '—' }}</td>
        </tr></tbody>
      </table>
      <p v-else>{{ tx('No country reports available.', 'Zatím chybí zprávy o dalších zemích.') }}</p>
    </template>
  </template>
</template>

<style scoped>
.security-layout { margin: 1.5em 0 }
.security-layout :is(h3, h4) { font-size: 1.18em }
.security-layout :is(div, aside) > h3:first-child { margin-top: 0 }
.security-layout dl { margin-bottom: .65em }
.security-layout p { line-height: 1.6; margin-bottom: .85em }
.security-layout button { text-align: left }
</style>
