<script setup lang="ts">
import StaffBrief from './StaffBrief.vue'
import { durationLabel } from '../format'
import { computed, ref } from 'vue'
import { t } from '../observer/locale'
import { dated, decimal, place, tx } from './catalog'
import { peaceLabel, term } from './actions'
import type { Cabinet, Decision } from './model'

const props = defineProps<{ cabinet: Cabinet; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision]; peace: [id: string]; locate: [id: string] }>()
const power = computed(() => props.cabinet.powers.find(a => a.id === 'peace'))
const invitation = ref('')
function vote(target: string, option: string) {
  invitation.value = ''
  emit('submit', { action: 'peace', target, option, confirm: true })
}
</script>

<template>
  <section v-if="cabinet.wars.length || cabinet.conferences?.length || cabinet.afterAction?.length">
    <h4>War aims and negotiations</h4>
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
        · {{ w.limits.response === 'defend' ? tx('Defend', 'Přejít do obrany') : tx('Contain', 'Omezit útok') }}
      </small>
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
