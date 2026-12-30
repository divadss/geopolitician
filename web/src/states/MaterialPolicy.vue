<script setup lang="ts">
import {computed,ref,watch} from 'vue'
import {t} from '../observer/locale'
import {percentLabel as pct} from '../format'
import {decimal,place,tx} from './catalog'
import type {Cabinet,Decision,InstructionEdit} from './model'

const props=defineProps<{cabinet:Cabinet;busy:boolean}>()
const emit=defineEmits<{submit:[decision:Decision]}>()
const rows=computed(()=>[...props.cabinet.briefing?.materials??[]].sort((a,b)=>
 Number(b.critical)-Number(a.critical)||a.coverage-b.coverage||t(a.mineral).localeCompare(t(b.mineral))))
const partners=computed(()=>[...props.cabinet.briefing?.tradingPartners??[]].sort((a,b)=>place(a).localeCompare(place(b))))
const risks=computed(()=>rows.value.filter(m=>m.critical))
const ore=ref(rows.value[0]?.mineral)
const selected=computed(()=>rows.value.find(m=>m.mineral===ore.value))
const days=ref(0)
const quota=ref(100)
const partner=ref('')
const amount=ref(1)
watch(()=>[ore.value,selected.value?.target,selected.value?.quota,selected.value?.embargo],()=>{
  days.value=selected.value?.target??0
  quota.value=selected.value?.quota??100
  partner.value=selected.value?.embargo??''
},{immediate:true})
function act(mode:string,fields:Partial<InstructionEdit>={}){
  if(!selected.value||props.busy) return
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'mineral',key:selected.value.mineral,mode,...fields}})
}
</script>
<template>
  <details class="materials" :open="risks.length>0">
    <summary>{{ tx('Strategic minerals','Strategické suroviny') }} <span v-if="risks.length" class="state-negative"> · {{ risks.length }} {{ tx('at risk','v ohrožení') }}</span></summary>
    <div v-if="selected" class="body">
      <select v-model="ore" :aria-label="tx('Strategic mineral','Strategická surovina')">
        <option v-for="r in rows" :key="r.mineral" :value="r.mineral">{{ r.critical?'! ':'' }}{{ t(r.mineral) }} · {{ r.demand?pct(r.coverage):'—' }}</option>
      </select>
      <dl>
        <div><dt>{{ tx('Consumption covered','Pokrytí spotřeby') }}</dt><dd>{{ selected.demand?pct(selected.coverage):'—' }}</dd></div>
        <div><dt>{{ tx('Days in stock','Dny spotřeby') }}</dt><dd>{{ selected.demand?decimal(selected.stockDays):'—' }}</dd></div>
        <div><dt>{{ tx('Of which public','Z toho státní') }}</dt><dd>{{ selected.demand?decimal(selected.strategicDays):'—' }}</dd></div>
      </dl>
      <p v-if="selected.supplier" :class="{'state-negative':selected.critical}">
        {{ tx('Largest supplier','Hlavní dodavatel') }} · {{ place(selected.supplier) }} · {{ pct(selected.dependence) }} {{ tx('of supply needs','potřeby') }}
      </p>
      <p v-if="selected.triggered" role="status">{{ tx('Emergency procurement is active.','Aktivní krizový nákup.') }}</p>
      <form @submit.prevent="act('stock',{days})">
        <label>{{ tx('Target in days','Cíl ve dnech') }} <input v-model.number="days" type="number" min="0" max="365" required></label>
        <button type="submit" :disabled="busy||days===selected.target">{{ tx('Set reserve','Nastavit rezervu') }}</button>
      </form>
      <small>{{ tx('When supplies are critical, the cabinet may refill stocks at higher prices and cap exports at 20%.','V krizi může kabinet doplnit zásoby i při vyšší ceně a omezit vývoz nejvýše na 20 %.') }}</small>
      <button type="button" class="state-text" :aria-pressed="selected.emergency" :disabled="busy" @click="act('emergency',{amount:selected.emergency?0:1})">
        {{ selected.emergency?tx('Revoke emergency mandate','Odvolat krizový mandát'):tx('Authorise emergency action','Povolit krizový postup') }}
      </button>
      <template v-if="selected.mines||selected.quota!==100||selected.embargo">
        <form @submit.prevent="act('quota',{amount:quota})">
          <label>{{ tx('Exportable surplus (%)','Vývoz přebytků (%)') }} <input v-model.number="quota" type="number" min="0" max="100" required></label>
          <button type="submit" :disabled="busy||quota===selected.quota">{{ quota===0?tx('Ban exports','Zakázat vývoz'):tx('Set quota','Nastavit kvótu') }}</button>
        </form>
        <form @submit.prevent="act('embargo',{partner:partner||undefined})">
          <label>{{ tx('Embargo','Embargo') }} <select v-model="partner"><option value="">{{ tx('None','Bez embarga') }}</option>
            <option v-for="id in partners" :key="id" :value="id">{{ place(id) }}</option></select></label>
          <button type="submit" :disabled="busy||partner===(selected.embargo??'')">{{ partner?tx('Apply','Uplatnit'):tx('Lift','Zrušit') }}</button>
        </form>
      </template>
      <fieldset v-if="selected.mines" :disabled="busy">
        <legend>{{ tx('One-time investment','Jednorázová investice') }}</legend>
        <label>{{ tx('Share of monthly output','Podíl měsíčního výkonu') }} <select v-model="amount">
          <option v-for="n in 5" :key="n" :value="n">{{ pct(n/1000) }} · {{ decimal(n*(cabinet.choices?.monthlyOutput??0)/1000) }} {{ cabinet.currency }}</option>
        </select></label>
        <div class="actions">
          <button v-if="selected.survey" type="button" :disabled="selected.paidSurvey" @click="act('explore',{amount})">{{ selected.paidSurvey?tx('Survey funded','Průzkum zaplacen'):tx('Fund survey','Financovat průzkum') }}</button>
          <button type="button" :disabled="selected.paidMine" @click="act('expand',{amount})">{{ selected.paidMine?tx('Expansion funded','Rozšíření zaplaceno'):tx('Expand mines','Rozšířit těžbu') }}</button>
        </div>
        <small>{{ tx('A survey can fail. Building new shafts takes several years.','Průzkum může být neúspěšný. Výstavba nových dolů trvá několik let.') }}</small>
      </fieldset>
      <button v-if="selected.foreign" type="button" :disabled="busy||selected.takeover" @click="act('nationalise')">{{ tx('Nationalise mines','Znárodnit doly') }} · 8 {{ tx('political capital','politického kapitálu') }}</button>
    </div>
  </details>
</template>
<style scoped>
.materials{border-block:1px solid var(--line);margin:.6rem 0;padding:.6rem 0}
summary{font-weight:600;cursor:pointer;color:var(--office-blue)}
.body{display:grid;gap:.65rem;min-width:0;padding-top:.7rem}
dl{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:.5rem}
dt{font-size:.84em}dd{font-variant-numeric:tabular-nums;font-weight:650;font-size:1.15em}
dl,dd,p{margin:0}
form,.actions{display:flex;flex-wrap:wrap;gap:.45rem;align-items:end}
label{display:grid;gap:.15rem;min-width:0;flex:1 1 8rem}
input,select{min-width:0;width:100%;box-sizing:border-box}
fieldset{display:grid;gap:.45rem;border:0;border-top:1px solid var(--line);margin:0;padding:.5rem 0 0;min-width:0}
legend{font-weight:600}
button{min-height:36px}
</style>
