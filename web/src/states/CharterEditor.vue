<script setup lang="ts">
import { computed } from 'vue'
import { denominations } from '../faith'
import { t } from '../observer/locale'
import { localPlace } from '../observer/place-names'
import { place } from './catalog'
import type { Article, Form, Charter } from './model'

const props = defineProps<{ model: Form; articles?: Article[]; cities: string[]; federalPartner?: string | null; currency: string }>()
const charter = defineModel<Charter>({ required: true })
const appointed = computed(() => ['personal', 'absolute', 'junta'].includes(props.model.id))
const veto = computed(() => !appointed.value && !(props.model.crown && props.model.executive === 'Parliamentary') &&
  !['clerics', 'directory'].includes(props.model.id))
</script>

<template>
  <div class="state-fields">
    <label>Territorial organisation
      <select v-model="charter.structure" :disabled="model.id === 'rotating'">
        <option value="unitary">Unitary state</option>
        <option value="federal" :disabled="!federalPartner">Federation</option>
        <option value="confederation" :disabled="!federalPartner">Confederation</option>
      </select>
    </label>
    <label>Local government
      <select v-model="charter.autonomy">
        <option value="central" :disabled="charter.structure !== 'unitary'">Central administration</option>
        <option value="municipal">Municipal powers</option>
        <option value="regional">Regional autonomy</option>
      </select>
    </label>
    <label>Chambers
      <select v-model="charter.chambers">
        <option v-if="appointed" :value="0">No chamber</option>
        <option :value="1">One chamber</option>
        <option v-if="!appointed" :value="2">Two chambers</option>
      </select>
    </label>
    <small v-if="!federalPartner" class="span">A federation needs a willing member government.</small>
    <small v-else-if="charter.structure !== 'unitary'" class="span">Prospective member · {{ place(federalPartner) }}</small>
    <label v-if="charter.chambers">Term in years
      <select v-model="charter.years"><option v-for="i in [4,5,6]" :key="i" :value="i">{{ i }}</option></select>
    </label>
    <label v-if="!appointed && model.executive !== 'Royal'">Term limit
      <select v-model="charter.terms">
        <option :value="0">No term limit</option><option :value="1">One term</option><option :value="2">Two terms</option>
      </select>
    </label>
    <label v-if="veto">Head of state
      <select v-model="charter.assent">
        <option value="formal">Formal assent</option>
        <option value="return">Return a bill</option>
        <option v-if="articles?.some(a => a.effect === 'qualified')" value="qualified">Veto with a two-thirds override</option>
        <option value="court">Constitutional review</option>
      </select>
    </label>
    <label v-if="model.crown === 'hereditary'">Royal succession
      <select v-model="charter.succession">
        <option value="equal">Equal primogeniture</option>
        <option value="malePreference">Male preference</option>
        <option value="maleLine">Male line</option>
      </select>
    </label>
    <label>Referendums
      <select v-model="charter.ballots">
        <option value="consultative">Advisory</option><option value="binding">Binding</option><option value="none">None</option>
      </select>
    </label>
    <label>Economic system
      <select v-model="charter.economy">
        <option value="market">Market economy</option>
        <option value="social">Social market economy</option>
        <option value="mixed">Mixed economy</option>
        <option value="state">State capitalism</option>
        <option value="planned">Central planning</option>
      </select>
    </label>
    <label>Currency policy
      <select v-model="charter.money">
        <option value="retain">{{ currency }} · {{ 'Continue using' }}</option>
        <option value="union">Seek a currency union</option>
        <option value="own">Prepare a new currency</option>
      </select>
    </label>
    <label>Official languages
      <select v-model="charter.languages">
        <option value="retain">Retain existing rules</option><option value="single">One language</option><option value="multiple">Multilingual</option>
      </select>
      <small v-if="charter.languages !== 'retain'">Where there is demand, public support depends on local access and funding for language services.</small>
    </label>
    <label>Religion
      <select v-model="charter.religion" :disabled="model.id === 'clerics'" @change="charter.denomination = null">
        <option value="secular">Secular state</option><option value="established">Established religion</option>
      </select>
    </label>
    <label v-if="charter.religion === 'established'">{{ t('Established religion') }}
      <select v-model="charter.denomination">
        <option :value="null">{{ t('Largest religious community') }}</option>
        <option v-for="name in denominations" :key="name" :value="name">{{ t(name) }}</option>
      </select>
    </label>
    <label>Seat of government
      <select v-if="cities.length" v-model="charter.capital">
        <option v-for="city in cities" :key="city" :value="city">{{ localPlace(city) }}</option>
      </select>
      <span v-else class="state-static">Local administrative seat</span>
    </label>
    <label>Foreign policy
      <select v-model="charter.alignment">
        <option value="open">Open diplomacy</option>
        <option value="neutral">Neutrality</option>
        <option value="alliance">Seek an alliance</option>
        <option value="integration">Regional integration</option>
      </select>
    </label>
    <label>Military service
      <select v-model="charter.service">
        <option value="voluntary">Voluntary</option><option value="compulsory">Conscription</option><option value="mixed">Mixed service</option>
      </select>
    </label>
    <small v-if="charter.money === 'own'" class="span">The new monetary authority needs three funded monthly closes and liquid reserves for one month of imports plus 5% of deposits. Domestic accounts convert at par.</small>
    <small v-else-if="charter.money === 'union'" class="span">Each member must approve entry. Until then the original currency remains in use without a policy vote.</small>
    <small v-else class="span">The issuing authority keeps control of interest rates.</small>
    <small v-if="charter.alignment === 'alliance'" class="span">An alliance needs the consent of its members.</small>
  </div>
</template>
