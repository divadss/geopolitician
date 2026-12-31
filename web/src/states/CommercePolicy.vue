<script setup lang="ts">
import {computed,ref,watch} from 'vue'
import {commerceName as label,type CommerceBrief} from '../commerce'
import {decimal,place,tx} from './catalog'
import {percentLabel as pct} from '../format'
import type {Decision} from './model'

const props=defineProps<{market:CommerceBrief;partners:string[];busy:boolean}>()
const emit=defineEmits<{submit:[decision:Decision]}>()
const current=computed(()=>props.market.directive)
const item=ref('')
const mode=ref('balanced')
const measure=ref('normal')
const days=ref(60)
const limit=ref(100)
const priority=ref(5)
const percent=ref(100)
const partner=ref('')
const index=computed(()=>props.market.products.findIndex(p=>p.id===item.value))
const selected=computed(()=>props.market.products[index.value])
const physical=computed(()=>index.value>=0&&index.value<15)
const choices=computed(()=>['normal','industry','subsidy','quota','export',...(physical.value?['emergency']:[]),
  ...(['Electronics','Chips','Instruments','Licences'].includes(item.value)?['control']:[])])
const sorted=computed(()=>[...props.partners].sort((a,b)=>place(a).localeCompare(place(b))))
watch(()=>JSON.stringify(current.value),()=>{
  const p=current.value
  item.value=p?.product??props.market.products.find(x=>x.unmet>0)?.id??'Chips'
  mode.value=p?.mode??'balanced'
  measure.value=p?.instrument??'normal'
  days.value=p?.days??60
  limit.value=p?.supplierLimit??100
  priority.value=p?.priority??5
  percent.value=p?.percent??100
  partner.value=p?.partner??''
},{immediate:true})
watch(choices,options=>{if(!options.includes(measure.value))measure.value='normal'})
const rule=computed(()=>({mode:mode.value,product:item.value,priority:priority.value,days:physical.value?days.value:0,
  supplierLimit:limit.value,partner:partner.value||undefined,instrument:measure.value,
  percent:['quota','export'].includes(measure.value)?percent.value:100}))
const unchanged=computed(()=>Object.entries(rule.value).every(([k,v])=>v===(current.value?.[k as keyof typeof rule.value]??undefined)))
function submit(){
  const p=rule.value
  if(!selected.value||props.busy||unchanged.value)return
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'commerce',key:p.product,mode:p.mode,area:p.instrument,
    days:p.days,threshold:p.supplierLimit,priority:p.priority,partner:p.partner,amount:p.percent}})
}
</script>
<template>
  <details class="commercial-policy">
    <summary>{{ tx('Trade policy','Obchodní politika') }} · {{ label(current?.mode??'balanced') }}</summary>
    <p v-if="current">{{ tx('In force','Platí') }} · {{ label(current.product) }} · {{ label(current.instrument) }}
      <span v-if="market.support>0"> · {{ decimal(market.support) }} mil. USD</span></p>
    <form @submit.prevent="submit">
      <label>{{ tx('National strategy','Strategie země') }}
        <select v-model="mode"><option v-for="k in ['balanced','open','protect','secure']" :key="k" :value="k">{{ label(k) }}</option></select>
      </label>
      <label>{{ tx('Maximum share per supplier, %','Limit na dodavatele v % rozpočtu') }}<input v-model.number="limit" type="number" min="5" max="100" required></label>
      <label>{{ tx('Priority market','Prioritní trh') }}
        <select v-model="item"><option v-for="p in market.products" :key="p.id" :value="p.id">{{ label(p.id) }}</option></select>
      </label>
      <label>{{ tx('Priority from 1 to 10','Priorita od 1 do 10') }}<input v-model.number="priority" type="number" min="1" max="10" required></label>
      <p v-if="selected">{{ place(selected.supplier) }} · {{ pct(selected.supplierShare) }} {{ tx('of imports','dovozu') }}
        <span v-if="physical"> · {{ tx('Stocks','Zásoby') }} {{ decimal(selected.days) }} {{ tx('days','dní') }}</span></p>
      <label>{{ tx('Measure','Opatření') }}
        <select v-model="measure"><option v-for="k in choices" :key="k" :value="k">{{ label(k) }}</option></select>
      </label>
      <label v-if="physical">{{ tx('Reserve in days','Cíl zásob ve dnech') }}<input v-model.number="days" type="number" min="0" max="365" required></label>
      <label v-if="['quota','export'].includes(measure)">{{ tx('Permitted share, %','Povolený podíl v %') }}
        <input v-model.number="percent" type="number" min="0" max="100" required></label>
      <label>{{ measure==='control'?tx('Restricted market','Omezený trh'):tx('Seek a two-year contract','Jednat o dvouleté smlouvě') }}
        <select v-model="partner"><option value="">{{ measure==='control'?tx('All countries','Všechny země'):tx('No preferred partner','Bez preference') }}</option>
          <option v-for="id in sorted" :key="id" :value="id">{{ place(id) }}</option></select>
      </label>
      <p v-if="measure==='emergency'">{{ tx('Exports stop below 45% of the reserve target.','Vývoz se zastaví pod 45 % cíle zásob.') }}</p>
      <p v-if="measure==='subsidy'">{{ tx('The government pays 4% of export invoices for this product.','Stát hradí 4 % hodnoty vývozu vybraného zboží nebo služby.') }}</p>
      <p v-if="measure==='industry'">{{ tx('Monthly cost is 0.035% of monthly output.','Měsíční náklad činí 0,035 % měsíčního výkonu ekonomiky.') }}</p>
      <p>{{ tx('Replaces the current instruction for this mandate. Reviewed automatically each month.','Nahrazuje dosavadní pokyn po dobu mandátu. Vláda jej každý měsíc automaticky uplatní.') }}</p>
      <button type="submit" :disabled="busy||unchanged">{{ tx('Apply policy · 1 political point','Zavést politiku · 1 bod politického kapitálu') }}</button>
    </form>
  </details>
</template>
<style scoped>
.commercial-policy form{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(195px,100%),1fr));gap:12px;padding:12px 0}
.commercial-policy label{display:grid;align-content:end;gap:6px;min-width:0}
.commercial-policy :is(input,select){box-sizing:border-box;width:100%;min-height:38px;min-width:0}
.commercial-policy :is(p,button){grid-column:1/-1;margin:0}
.commercial-policy p{color:var(--muted);font-size:.92em;line-height:1.55}
</style>
