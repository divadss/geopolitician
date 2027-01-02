<script setup lang="ts">
import CampaignPlan from './CampaignPlan.vue'
import { computed } from 'vue'
import { tx } from './catalog'
import { peaceLabel } from './actions'
import type { CampaignLimits, PeaceMode } from './model'

const limits = defineModel<CampaignLimits | undefined>('limits')
function toggle() {
  limits.value = limits.value ? undefined : { scope: 'general', military: 0, civilian: 0, outputPercent: 0, response: 'defend' }
}
const mode = defineModel<PeaceMode>({ required: true })
defineProps<{ current?: PeaceMode | null; territorial?: boolean }>()
const modes: PeaceMode[] = ['automatic', 'manual', 'objective', 'urgent']
const help = computed(() => {
  switch (mode.value) {
    case 'manual': return tx('To seek peace later, open Peace talks and choose As soon as possible. Surrender or loss of authority can still end the war.',
      'Až budete chtít uzavřít mír, v mírových jednáních zvolte „Co nejrychleji“. Kapitulace nebo ztráta pravomoci může válku ukončit i dřív.')
    case 'objective': return tx('Peace talks start when the main objective is complete. The other side must agree.',
      'Vláda nabídne mír po splnění hlavního cíle. Protistrana musí souhlasit.')
    case 'urgent': return tx('Offer peace now, even without gains. The other side may refuse or demand compensation.',
      'Vláda nabídne mír i bez dosažení cíle. Protistrana může odmítnout nebo požadovat reparace.')
    default: return tx('The government weighs progress, losses and public support.',
      'Vláda zváží postup vojsk, ztráty a podporu veřejnosti.')
  }
})
</script>

<template>
  <label class="peace-rule">{{ tx('When to seek peace', 'Ukončení války') }}
    <select v-model="mode" data-testid="peace-mode" required>
      <option v-for="item in modes" :key="item" :value="item">
        {{ peaceLabel(item) }}{{ item === current ? tx(' (current)', ' (platí)') : '' }}
      </option>
    </select>
  </label>
  <small aria-live="polite">{{ mode === 'objective' && territorial ?
    tx('Offer peace once the region is under military control. The other side must agree to a border change.',
       'Vláda nabídne mír po obsazení kraje. Změnu hranic musí protistrana odsouhlasit.') : help }}</small>
  <label class="risk-toggle">
    <input type="checkbox" :checked="!!limits" @change="toggle">
    {{ tx('Set limits for this war', 'Stanovit meze války') }}
  </label>
  <fieldset v-if="limits" class="war-limits">
    <legend>{{ tx('Standing orders', 'Stálý pokyn vládě') }}</legend>
    <label>{{ tx('Scope', 'Rozsah') }}
      <select v-model="limits.scope">
        <option value="general">{{ tx('General campaign', 'Bez územního omezení') }}</option>
        <option value="regional">{{ tx('Up to two ground fronts', 'Nejvýše dvě pozemní fronty') }}</option>
        <option value="objective">{{ tx('No additional ground fronts', 'Neotevírat další pozemní fronty') }}</option>
      </select>
    </label>
    <small>{{ tx('The first limit reached triggers the order. Zero disables a limit.',
                 'Stačí dosáhnout jedné hranice. Nula znamená bez omezení.') }}</small>
    <label>{{ tx('Military deaths reported', 'Hlášení padlí') }}
      <input v-model.number="limits.military" type="number" min="0" max="100000000" required>
    </label>
    <label>{{ tx('Civilian deaths', 'Zemřelí civilisté') }}
      <input v-model.number="limits.civilian" type="number" min="0" max="100000000" required>
    </label>
    <label>{{ tx('Cost as % of annual GDP at entry', 'Výdaje v % ročního HDP při vstupu do války') }}
      <input v-model.number="limits.outputPercent" type="number" min="0" max="100" required>
    </label>
    <label>{{ tx('When reached', 'Po dosažení hranice') }}
      <select v-model="limits.response">
        <option value="defend">{{ tx('Switch to defence', 'Přejít do obrany') }}</option>
        <option value="recover">{{ tx('Pause to resupply', 'Přerušit útok a doplnit zásoby') }}</option>
        <option value="talks">{{ tx('Defend and request talks', 'Bránit se a navrhnout jednání') }}</option>
        <option value="contain">{{ tx('Limit the offensive', 'Omezit ofenzivu') }}</option>
      </select>
    </label>
    <small>{{ tx('Reports can be delayed. The peace instruction still applies.',
                 'Hlášení mohou mít zpoždění. Pravidlo pro sjednání míru zůstává v platnosti.') }}</small>
    <CampaignPlan v-model="limits.directive" :mode="mode" />
  </fieldset>
</template>

<style scoped>
.peace-rule { display: grid; gap: .3rem; }
.peace-rule + small { display: block; margin-block: .4rem; }
.war-limits input[type=number], .war-limits :deep(.campaign-plan input[type=number]) {
  box-sizing: border-box; border: 1px solid var(--line,#87978b80); color: inherit; background: transparent;
  border-radius: .25rem; padding: .36rem .5rem; min-height: 2.4rem; font: inherit; font-variant-numeric: tabular-nums;
}
.risk-toggle { display: flex; align-items: center; gap: .55rem; }
.risk-toggle input { width: auto; margin: 0; }
.war-limits { display: grid; min-width: 0; gap: .55rem; padding: .65rem; margin: 0; border: 1px solid #87978b80; }
.war-limits label { display: grid; gap: .2rem; }
.war-limits select, .war-limits input { width: 100%; min-width: 0; }
</style>
