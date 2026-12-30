<script setup lang="ts">
import { computed, ref } from 'vue'
import { dated, place, tx } from './catalog'
import { label } from './standing'
import { settlement } from './workplaces'
import type { Cabinet, InstructionEdit } from './model'

const props = defineProps<{cabinet:Cabinet}>()
const emit = defineEmits<{edit:[c:InstructionEdit]}>()
const plan = computed(()=>props.cabinet.office.continuity)
const live = computed(()=>plan.value?.bargaining)
const initial = live.value
const amount = ref(initial?.raise??0)
const years = ref(initial?.years??2)
const alternative = ref(initial?.alternative??'none')
const spending = ref(initial?.spending??0)
const floor = ref(initial?.investmentFloor??0)
const limit = ref(initial?.contributionLimit??3)
const months = ref(initial?.duration??6)
const partner = ref(initial?.partner??'')
const days = ref(365)
const ministry = (area:string)=>plan.value?.scheme.ministries.find(m=>m.area===area)?.mode
const labour = computed(()=>plan.value?.remit?.delegated.includes('strike') && ['rules','auto'].includes(ministry('interior')??''))
function authorize(){
  emit('edit',{kind:'bargaining',amount:amount.value,priority:years.value,threshold:spending.value,
    area:alternative.value,days:days.value,key:String(months.value),partner:partner.value||undefined,
    terms:{minimum:floor.value,penalty:limit.value}})
}
</script>
<template>
  <details class="mandate">
    <summary>{{ label('bargaining') }} · {{ live ? dated(live.until) : tx('Off','Vypnuto') }}</summary>
    <form @submit.prevent="authorize">
      <h4>{{ tx('Labour settlements','Pracovní dohody') }}</h4>
      <p>{{ tx('The cap covers a total pay rise in percent or the selected alternative in its own units. Zero disables settlements. Private employers pay their own wage increases.', 'Limit platí pro celkový růst mezd v procentech nebo pro zvolený ústupek v uvedených jednotkách. Nula vypne dohody. Soukromé firmy hradí zvýšení mezd samy.') }}</p>
      <div>
        <label>{{ tx('Concession limit','Limit ústupku') }}<input v-model.number="amount" type="number" min="0" max="10" required></label>
        <label>{{ tx('Alternative','Jiný ústupek') }}<select v-model="alternative"><option v-for="k in ['none','hours','leave','levy']" :key="k" :value="k">{{ settlement(k) }}</option></select></label>
        <label>{{ tx('Agreement in years','Délka dohody v letech') }}<select v-model.number="years"><option v-for="n in 3" :key="n">{{ n }}</option></select></label>
        <label>{{ tx('State cost, ‰ of monthly output','Výdaje státu, ‰ měsíční produkce') }}<input v-model.number="spending" type="number" min="0" max="10" required></label>
      </div>
      <p v-if="amount&&!labour" class="state-negative">{{ tx('Delegate labour disputes in the strategy and enable rules or automation for the interior ministry.', 'Ve strategii svěřte vládě pracovní spory a u vnitra zapněte pravidla nebo automatiku.') }}</p>
      <h4>{{ tx('Incoming investments','Příchozí investice') }}</h4>
      <p>{{ tx('Both sides match the same share of the smaller economy’s monthly output. A zero minimum switches off screening. The cabinet may counter once. You sign.', 'Obě strany přispívají stejným dílem podle měsíční produkce menší ekonomiky. Nulové minimum vypíná prověřování. Vláda smí poslat jediný protinávrh. Podpis zůstává na vás.') }}</p>
      <div>
        <label>{{ tx('Minimum, ‰','Minimum, ‰') }}<input v-model.number="floor" type="number" min="0" max="10" required></label>
        <label>{{ tx('Domestic cap, ‰','Domácí podíl nejvýše, ‰') }}<input v-model.number="limit" type="number" :min="floor" max="10" required></label>
        <label>{{ tx('Maximum months','Nejvýše měsíců') }}<select v-model.number="months"><option v-for="n in [1,6,12,36]" :key="n">{{ n }}</option></select></label>
        <label>{{ tx('Partner','Partner') }}<select v-model="partner"><option value="">{{ tx('Any eligible partner','Všichni způsobilí') }}</option><option v-for="id in cabinet.choices?.partners" :key="id" :value="id">{{ place(id) }}</option></select></label>
      </div>
      <p v-if="floor&&ministry('foreign')!=='auto'" class="state-negative">{{ tx('The foreign ministry requires automatic mode.', 'U zahraničí zapněte automatiku.') }}</p>
      <div>
        <label>{{ tx('Mandate in days','Platnost mandátu ve dnech') }}<select v-model.number="days"><option v-for="n in [184,365,730]" :key="n">{{ n }}</option></select></label>
        <button type="submit" :disabled="(!amount&&!floor)||floor>limit">{{ tx('Authorize','Schválit mandát') }}</button>
        <button v-if="live" type="button" class="state-text" @click="emit('edit',{kind:'bargaining',mode:'off'})">{{ tx('Revoke','Odvolat mandát') }}</button>
      </div>
    </form>
    <p v-for="e in plan?.log.filter(l=>l.reason==='screen').slice(-4)" :key="e.motion">{{ dated(e.on) }} · {{ place(e.subject) }} · {{ label(e.result) }} · {{ e.observed }} ‰</p>
    <details v-if="plan?.experience?.length"><summary>{{ tx('Cabinet experience','Zkušenosti vlády') }}</summary>
      <p v-for="e in plan.experience.slice(-10).reverse()" :key="e.issue+e.approach">{{ dated(e.last) }} · {{ settlement(e.approach) }} · {{ tx('Successes','Úspěchy') }} {{ e.successes }} · {{ tx('Failures','Neúspěchy') }} {{ e.failures }}</p>
    </details>
  </details>
</template>
<style scoped>
.mandate{border-bottom:1px solid var(--line);margin-block:.5rem;padding-bottom:.6rem}
summary{cursor:pointer;color:var(--office-blue);font-weight:600}
form>div{display:grid;align-items:end;grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));gap:.6rem;margin-block:.6rem}
label{display:grid;gap:.25rem;min-width:0}
input,select{width:100%;min-width:0}
</style>
