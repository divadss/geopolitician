<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import { label } from './standing'
import { fiscalSpace } from './transfers'
import type { Cabinet, Decision, InstructionEdit, Meeting } from './model'
const props=defineProps<{cabinet:Cabinet;busy:boolean}>()
const emit=defineEmits<{submit:[d:Decision]}>()
const self=computed(()=>props.cabinet.state.id)
const guests=computed(()=>props.cabinet.counterparts??[])
const options=['resolution','sanctions','lift','loan','aid','defenceAid','works','research','rebuild','alliance','contributions','peace']
const kind=ref('resolution')
const amount=ref(1)
const months=ref(6)
const rate=ref(4)
const guestsPicked=ref<string[]>([])
const target=ref('')
const region=ref('')
const agreement=ref('')
const conditional=ref(false)
const source=ref<Meeting>()
const form=ref<HTMLDetailsElement>()
const title=(key:string)=>label(key==='peace'?'peaceConference':key)
const meetings=computed(()=>[...(props.cabinet.meetings??[])].reverse())
const pending=computed(()=>meetings.value.filter(m=>['pending','ratifying','active'].includes(m.status)))
const history=computed(()=>meetings.value.filter(m=>!pending.value.includes(m)))
const list=(ids:string[])=>ids.map(id=>place(id)).join(', ')
const alliance=computed(()=>['alliance','contributions'].includes(kind.value))
const pacts=computed(()=>props.cabinet.briefing?.pacts.filter(p=>p.members.every(id=>id===self.value||guests.value.includes(id)))??[])
const members=computed(()=>alliance.value?pacts.value.find(p=>p.id===agreement.value)?.members.filter(x=>x!==self.value)??[]:guestsPicked.value)
const money=(key:string)=>['loan','aid','works','research','rebuild','defenceAid','contributions'].includes(key)
const recipients=computed(()=>kind.value==='sanctions'?(props.cabinet.choices?.partners??[]).filter(id=>id!==self.value&&!members.value.includes(id)):
  kind.value==='loan'?members.value:[self.value,...members.value])
const available=computed(()=>{
  const {finances,office}=props.cabinet
  return finances.status==='Shutdown'?0:fiscalSpace(finances,office.policy).cash
})
function contribution(key:string,recipient:string|null|undefined,share:number,amendment=false){
  if(!money(key)||!recipient||recipient===self.value||!share||(key==='loan'&&amendment))return ''
  const monthly=props.cabinet.finances.output
  const cash=available.value
  if(monthly==null||cash==null)return tx('Payment capacity unavailable','Dostupnou částku nelze určit')
  const cost=monthly*share/1000
  const unit=props.cabinet.currency??''
  const shortfall=cost>cash?tx(' · Not covered',' · Nedostatečné krytí'):''
  return tx(`Our payment ${decimal(cost)} · Available now ${decimal(cash)} million ${unit}`,
    `Naše platba ${decimal(cost)} · Nyní k dispozici ${decimal(cash)} mil. ${unit}`)+shortfall
}
const quote=computed(()=>contribution(kind.value,target.value,amount.value,!!source.value))
const needsTarget=computed(()=>money(kind.value)||['sanctions','lift'].includes(kind.value))
const possible=computed(()=>members.value.length>0&&members.value.length<=19&&
  (kind.value!=='loan'||members.value.length===1)&&(!needsTarget.value||recipients.value.includes(target.value))&&
  (!(alliance.value||kind.value==='peace')||!!agreement.value))
const send=(cabinet:InstructionEdit)=>emit('submit',{action:'standing',confirm:true,cabinet})
function amend(m:Meeting) {
  source.value=m
  kind.value=m.kind
  target.value=m.target??''
  region.value=m.region??''
  months.value=m.months
  rate.value=m.rate/100
  amount.value=m.amount
  guestsPicked.value=m.members.filter(x=>x!==self.value)
  agreement.value=m.treaty??''
  if(form.value){form.value.open=true;form.value.scrollIntoView({block:'nearest'})}
}
watch(kind,()=>{if(!source.value){target.value='';region.value='';agreement.value=''}})
function propose(){
  if(!possible.value)return
  send({kind:'conference',key:kind.value,partner:needsTarget.value?target.value:undefined,
    message:members.value.join(','),days:money(kind.value)||kind.value==='sanctions'?months.value:0,
    amount:money(kind.value)?amount.value:0,threshold:kind.value==='loan'?Math.round(rate.value*100):0,
    mode:kind.value==='rebuild'?'peace':kind.value==='lift'&&conditional.value?'withdrawal':undefined,
    group:agreement.value||undefined,item:source.value?.id,area:['works','research'].includes(kind.value)&&target.value===self.value&&region.value?region.value:undefined})
  source.value=undefined
}
</script>
<template>
  <section class="talks">
    <article v-for="m in pending" :id="m.id" :key="m.id">
      <header><b>{{ title(m.kind) }} · {{ place(m.sponsor) }}</b><time>{{ dated(m.due) }}</time></header>
      <p>{{ label(m.status) }} · {{ m.votes.length }} / {{ m.members.length }} · {{ list(m.members) }}</p>
      <p v-if="m.parent">{{ tx('Amendment','Dodatek') }}</p>
      <p v-if="m.target">→ {{ place(m.target) }} {{ m.region?place(m.region):'' }} · {{ m.condition==='peace'?tx('After peace','Po uzavření míru'):m.condition?label(m.condition):'' }}</p>
      <p v-if="m.treaty">{{ cabinet.wars.find(w=>w.id===m.treaty)?.id??m.treaty }}</p>
      <p v-if="m.amount">{{ m.amount }} ‰ {{ tx('of each payer’s monthly output','měsíční produkce každého plátce') }}
        <template v-if="m.kind==='loan'"> · {{ decimal(m.rate/100) }} % {{ tx('per year','ročně') }} · {{ tx('Principal','Jistina') }} {{ decimal(m.principal) }}</template>
        <template v-else> · {{ tx('Instalments','Splátky') }} {{ m.stage }}/{{ m.months }}</template>
      </p>
      <p v-if="m.months">{{ m.months }} {{ tx('months','měsíců') }} <template v-if="m.paid"> · {{ tx('Paid','Uhrazeno') }} {{ decimal(m.paid) }} {{ m.kind==='loan'?tx('in borrower currency','v měně dlužníka'):'mil. USD' }}</template></p>
      <p v-if="money(m.kind)&&m.target!==self&&!(m.kind==='loan'&&(m.parent||m.stage))" class="funds">{{ contribution(m.kind,m.target,m.amount) }}</p>
      <template v-if="m.status==='pending'&&!m.votes.includes(self)">
        <button :disabled="busy" @click="send({kind:'ballot',item:m.id,mode:'yes'})">{{ tx('Vote in favour','Hlasovat pro') }}</button>
        <button :disabled="busy" @click="send({kind:'ballot',item:m.id,mode:'no'})">{{ tx('Reject','Odmítnout') }}</button>
      </template>
      <button v-if="m.status==='active'&&m.sponsor===self&&money(m.kind)" :disabled="busy" @click="amend(m)">{{ tx('Propose amendment','Navrhnout dodatek') }}</button>
    </article>
    <details ref="form">
      <summary>{{ tx('Conference of governments','Konference vlád') }} · {{ guests.length }} {{ tx('partners','partnerů') }}</summary>
      <p v-if="!guests.length">{{ tx('A second government with a player in office is needed.','K jednání je potřeba další vláda vedená hráčem.') }}</p>
      <form v-else @submit.prevent="propose">
        <p>{{ tx('All participating governments vote. Domestic approval follows.','Hlasují všechny zúčastněné vlády. Poté následuje schvalování v jednotlivých státech.') }}</p>
        <label>{{ tx('Subject','Předmět') }}<select v-model="kind" :disabled="!!source"><option v-for="k in options" :key="k" :value="k">{{ title(k) }}</option></select></label>
        <label v-if="alliance">{{ tx('Alliance','Aliance') }}<select v-model="agreement" required :disabled="!!source"><option value="">—</option><option v-for="p in pacts" :key="p.id" :value="p.id">{{ list(p.members) }}</option></select></label>
        <label v-if="kind==='peace'">{{ tx('Include all belligerents','Přizvěte všechny válčící strany') }}<select v-model="agreement" required><option value="">—</option><option v-for="w in cabinet.wars" :key="w.id" :value="w.id">{{ place(w.sideA) }} × {{ place(w.sideB) }}</option></select></label>
        <fieldset v-if="!alliance" :disabled="!!source"><legend>{{ tx('Participants','Účastníci') }}</legend>
          <label v-for="id in guests" :key="id"><input v-model="guestsPicked" type="checkbox" :value="id">{{ place(id) }}</label>
        </fieldset>
        <label v-if="needsTarget">{{ tx('Target country','Cílový stát') }}<select v-model="target" required :disabled="!!source"><option value="">—</option><option v-for="x in recipients" :key="x" :value="x">{{ place(x) }}</option></select></label>
        <label v-if="['works','research'].includes(kind)&&target===self">{{ tx('Region','Region') }}<select v-model="region"><option value="">—</option><option v-for="x in cabinet.briefing?.districts" :key="x.id" :value="x.id">{{ place(x.id) }}</option></select></label>
        <label v-if="kind==='lift'"><input v-model="conditional" type="checkbox">{{ label('withdrawal') }}</label>
        <label v-if="money(kind)">{{ tx('Per payer · ‰ of monthly output','Na plátce · ‰ měsíční produkce') }}<input v-model.number="amount" type="number" min="1" max="20" required :disabled="kind==='loan'&&!!source"></label>
        <label v-if="kind==='loan'">{{ tx('Annual interest (%)','Roční úrok (%)') }}<input v-model.number="rate" type="number" min="0" max="25" step=".01" required></label>
        <label v-if="money(kind)||kind==='sanctions'">{{ tx('Months','Měsíce') }}<input v-model.number="months" type="number" min="1" max="12" required></label>
        <output v-if="quote" class="funds">{{ quote }}</output>
        <button type="submit" :disabled="busy||!possible">{{ source?tx('Submit amendment','Předložit dodatek'):tx('Open vote','Zahájit hlasování') }}</button>
        <button v-if="source" type="button" @click="source=undefined">{{ tx('Cancel','Zrušit') }}</button>
      </form>
    </details>
    <details v-if="history.length"><summary>{{ tx('Closed conferences','Uzavřená jednání') }} · {{ history.length }}</summary>
      <p v-for="m in history" :key="m.id">{{ dated(m.on) }} · {{ title(m.kind) }} · {{ label(m.status) }} · {{ list(m.members) }}</p>
    </details>
  </section>
</template>
<style scoped>
.talks{margin-block:1rem;overflow-wrap:anywhere}
article{padding:.75rem 0;border-top:1px solid #8794a544;scroll-margin-block:4rem}
form,fieldset,header{display:flex;flex-wrap:wrap;gap:.55rem;align-items:end}
header{justify-content:space-between}
details{margin:.65rem 0}
fieldset{width:100%;min-width:0}
.funds{flex-basis:100%;font-weight:600;font-variant-numeric:tabular-nums}
form>label{display:grid;min-width:0;gap:.2rem}
input[type=number]{width:7rem}
select,input,button{max-width:100%}
</style>
