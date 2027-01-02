<script setup lang="ts">
import RegionInset from './RegionInset.vue'
import WarRoom from './WarRoom.vue'
import { decision } from './campaign'
import StaffBrief from './StaffBrief.vue'
import { durationLabel } from '../format'
import { computed, ref } from 'vue'
import { t } from '../observer/locale'
import { dated, decimal, place, tx } from './catalog'
import { preparationLabel, peaceLabel, term } from './actions'
import type { Cabinet, Decision } from './model'

const props = defineProps<{ cabinet: Cabinet; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision]; peace: [id: string]; locate: [id: string] }>()
const power = computed(() => props.cabinet.powers.find(a => a.id === 'peace'))
const invitation = ref('')
const cancellation = ref('')
function standDown(target: string) {
  cancellation.value = ''
  emit('submit', { action: 'war', target, option: 'standDown', confirm: true })
}
function vote(target: string, option: string) {
  invitation.value = ''
  emit('submit', { action: 'peace', target, option, confirm: true })
}
</script>

<template>
  <section v-if="cabinet.preparations?.length || cabinet.alerts?.length || cabinet.settlement || cabinet.wars.length || cabinet.conferences?.length || cabinet.afterAction?.length">
    <h4 v-if="cabinet.preparations?.length">{{ tx('Military preparations', 'Vojenské přípravy') }}</h4>
    <article v-for="p in cabinet.preparations" :key="p.opponent" class="state-file">
      <div class="state-row">
        <strong>{{ place(p.opponent) }} · {{ t(p.goal) }}</strong>
        <time :datetime="p.since">{{ dated(p.since) }}</time>
      </div>
      <p>{{ preparationLabel(p.mode) }}</p>
      <label>{{ tx('Readiness', 'Připravenost') }} · {{ decimal(p.readiness) }} %
        <progress :value="p.readiness" max="100" />
      </label>
      <p>{{ tx('Troops in position', 'Vojáci na místě') }} · {{ decimal(p.present) }}</p>
      <template v-if="cabinet.powers.some(power => power.id === 'war' && !power.obstacle)">
        <div v-if="cancellation === p.opponent" class="state-row">
          <button type="button" class="state-text" :disabled="busy" @click="standDown(p.opponent)">{{ tx('Confirm stand-down', 'Potvrdit odvolání') }}</button>
          <button type="button" class="state-text" @click="cancellation = ''">{{ tx('Continue preparing', 'Pokračovat v přípravách') }}</button>
        </div>
        <button v-else type="button" class="state-text" :disabled="busy" @click="cancellation = p.opponent">{{ tx('Call off preparations', 'Odvolat přípravy') }}</button>
      </template>
    </article>
    <h4 v-if="cabinet.alerts?.length">{{ tx('Reported deployments', 'Hlášené přesuny vojsk') }}</h4>
    <details v-for="a in cabinet.alerts" :key="a.subject + '/' + a.observation.region" class="state-file">
      <summary>{{ place(a.subject) }} · {{ place(a.observation.region) }} · {{ t(a.observation.activity) }}</summary>
      <div class="state-row">
        <time :datetime="a.on">{{ dated(a.on) }}</time>
        <span>{{ tx('Confidence', 'Věrohodnost') }} · {{ a.confidence }} %</span>
      </div>
      <p>{{ tx('Troops', 'Vojáci') }} · {{ decimal(a.observation.personnel) }}
        · {{ tx('Equipment', 'Technika') }} · {{ decimal(a.observation.equipment) }}
        · {{ tx('Supplies', 'Zásoby') }} · {{ decimal(a.observation.supply) }}</p>
      <RegionInset
        v-if="a.sheet" :country="a.sheet" :region="a.observation.region"
        :available="new Set([a.observation.region])" :caption="a.subject" @pick="emit('locate', $event)"
      />
    </details>
    <h4 v-if="cabinet.settlement || cabinet.wars.length || cabinet.conferences?.length || cabinet.afterAction?.length">War aims and negotiations</h4>
    <p v-if="cabinet.settlement">{{ t(cabinet.settlement.kind) }} · {{ place(cabinet.settlement.sponsor) }} · {{ dated(cabinet.settlement.since) }}</p>
    <article v-for="w in cabinet.wars" :key="w.id" class="state-file">
      <div class="state-row">
        <b>{{ place(w.sideA) }} / {{ place(w.sideB) }}</b>
        <time :datetime="w.warSince">{{ dated(w.warSince) }}</time>
      </div>
      <div v-if="w.aim" class="state-row">
        <span>{{ t(w.aim.goal) }}
          <button v-if="w.aim.region" type="button" class="state-text" @click="emit('locate', w.aim.region)">{{ place(w.aim.region) }}</button>
        </span>
        <span>{{ 'Progress' }} · {{ decimal(w.aim.progress) }} %</span>
      </div>
      <details v-if="w.aim?.targets?.length">
        <summary>{{ tx('Target regions', 'Cílové regiony') }} · {{ w.aim.targets.length }}</summary>
        <button v-for="id in w.aim.targets" :key="id" type="button" class="state-text" @click="emit('locate', id)">{{ place(id) }}</button>
      </details>
      <div v-if="w.peaceMode" class="state-row">
        <span>{{ tx('When to seek peace', 'Ukončení války') }}</span>
        <b>{{ peaceLabel(w.peaceMode) }}</b>
      </div>
      <small v-if="w.limits">
        {{ w.limits.scope === 'objective' ? tx('No new fronts', 'Bez nových front') :
          w.limits.scope === 'regional' ? tx('Two fronts', 'Dvě fronty') : tx('General campaign', 'Bez územního omezení') }}
        <template v-if="w.limits.military"> · {{ tx('Military deaths', 'Padlí') }} {{ decimal(w.limits.military) }}</template>
        <template v-if="w.limits.civilian"> · {{ tx('Civilian deaths', 'Civilní oběti') }} {{ decimal(w.limits.civilian) }}</template>
        <template v-if="w.limits.outputPercent"> · {{ w.limits.outputPercent }} % {{ tx('GDP', 'HDP') }}</template>
        · {{ decision(w.limits.response) }}
      </small>
      <WarRoom v-if="w.briefing?.review" :review="w.briefing.review" :report="w.briefing" :limits="w.limits" @locate="emit('locate',$event)" />
      <StaffBrief v-if="w.briefing" :report="w.briefing" />
      <div v-if="power && (w.peaceMode || w.truce || w.conference || w.districts?.length)" class="state-actions">
        <button type="button" :disabled="busy || !!power.obstacle" @click="emit('peace', w.id)">Peace talks</button>
        <small v-if="w.districts?.length">{{ 'Occupied regions' }} · {{ w.districts.length }}</small>
      </div>
    </article>
    <details v-if="cabinet.afterAction?.length">
      <summary>{{ tx('Postwar reviews', 'Poválečná hodnocení') }} · {{ cabinet.afterAction.length }}</summary>
      <article v-for="w in cabinet.afterAction" :key="w.id" class="state-file">
        <b>{{ place(w.sideA) }} / {{ place(w.sideB) }}</b>
        <WarRoom v-if="w.briefing.review" :review="w.briefing.review" :report="w.briefing" @locate="emit('locate',$event)" />
        <StaffBrief :report="w.briefing" />
      </article>
    </details>
    <article v-for="m in cabinet.conferences" :key="m.id" class="state-file">
      <div class="state-row">
        <b>{{ 'Peace conference' }} · {{ place(m.convenor) }}</b>
        <span>{{ dated(m.opened) }} · {{ term(m.phase) }}</span>
      </div>
      <small>{{ m.parties.map(place).join(' · ') }} ({{ m.votes }} / {{ m.parties.length }})</small>
      <div v-if="power && m.invited && !power.obstacle" class="state-actions">
        <button v-if="invitation !== m.id" type="button" :disabled="busy" @click="invitation = m.id">Review invitation</button>
        <template v-else>
          <small>{{ term(power.authority) }} · {{ durationLabel(power.days, 'day') }}</small>
          <button type="button" class="primary" :disabled="busy" @click="vote(m.id, 'endorse')">{{ term('endorse') }}</button>
          <button type="button" :disabled="busy" @click="vote(m.id, 'object')">{{ term('object') }}</button>
          <button type="button" @click="invitation = ''">Cancel</button>
        </template>
      </div>
    </article>
  </section>
</template>

<style scoped>
progress { display: block; width: 100%; height: .6rem; margin-top: .35rem; accent-color: var(--mint) }
</style>
