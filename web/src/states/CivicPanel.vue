<script setup lang="ts">
import { computed,ref } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import { label } from './standing'
import { topic } from './actions'
import type { Cabinet, Decision, InstructionEdit } from './model'
const props=defineProps<{cabinet:Cabinet;busy:boolean}>()
const emit=defineEmits<{submit:[d:Decision];decide:[id:string]}>()
const office=computed(()=>props.cabinet.office)
const civic=computed(()=>office.value.continuity?.civic)
const brief=computed(()=>props.cabinet.briefing)
const factions=computed(()=>props.cabinet.people.parties?.filter(p=>p.seats && p.id!==office.value.party)??[])
const bills=computed(()=>office.value.agenda.filter(m=>m.stage==='filed' && m.authority==='chamber'))
const promised=computed(()=>office.value.continuity?.sideAgreements?.some(d=>d.bill===bill.value&&d.party===party.value)||
  civic.value?.compromises.some(d=>d.bill===bill.value&&d.party===party.value))
const denied=computed(()=>office.value.minutes.filter(m=>m.result==='rejected' && m.bill && m.motionId && ['budget','tax'].includes(m.action) && m.on>=office.value.leader.since).reverse())
const party=ref('')
const chapter=ref('Healthcare')
const bill=ref('')
const rejected=ref('')
const value=ref(1)
const bloc=ref('')
const district=ref('')
const leaving=ref(false)
const balance=computed(()=>office.value.interests.filter(g=>['military','business','security'].includes(g.id)))
const demands=computed(()=>civic.value?.matters?.filter(x=>x.kind==='demand'&&!x.result)??[])
function send(key:string, options:Partial<InstructionEdit>={}) {
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'civic',key,...options}})
}
const price=(cost:number)=>props.busy||office.value.leader.capital<cost
const partyName=(id:string)=>props.cabinet.people.parties?.find(p=>p.id===id)?.name??label(id)
</script>
<template>
  <section v-if="brief" class="civic">
    <article v-for="d in demands" :id="d.id" :key="d.id">
      <b>{{ tx('Citizen initiative','Občanská iniciativa') }} · {{ label(d.target) }}</b>
      <p>{{ decimal(d.value??0) }} {{ tx('signatures','podpisů') }} · {{ dated(d.due) }}</p>
      <button :disabled="busy" @click="send('petition',{item:d.id,mode:'accept'})">{{ tx('Adopt priority','Přijmout prioritu') }}</button>
      <button :disabled="busy" @click="send('petition',{item:d.id,mode:'decline'})">{{ tx('Reject','Odmítnout') }}</button>
    </article>
    <details>
      <summary>{{ tx('Political negotiations','Politická jednání') }} · {{ office.leader.capital }} {{ tx('capital','politického kapitálu') }}</summary>
      <p>{{ tx('Administrative control','Kontrola úřadů') }} {{ decimal(civic?.control??100) }} / 100 · {{ tx('Risk of distorted reports','Riziko zkreslení hlášení') }} {{ civic?.distortion??0 }} / 100</p>
      <fieldset :disabled="busy||cabinet.people.caretaker">
        <div v-if="bills.length && factions.length">
          <b>{{ tx('Support for one vote','Podpora pro jedno hlasování') }}</b>
          <select v-model="bill" :aria-label="tx('Bill','Návrh')"><option value="">—</option><option v-for="m in bills" :key="m.id" :value="m.id">{{ topic(m.action) }} · {{ label(m.target) }} · {{ dated(m.review) }}</option></select>
          <select v-model="party" :aria-label="tx('Party','Strana')"><option value="">—</option><option v-for="p in factions" :key="p.id" :value="p.id">{{ p.name }}</option></select>
          <select v-model="chapter" :aria-label="tx('Concession','Ústupek')"><option v-for="k in ['Healthcare','Education','PublicOrder','Administration','Research']" :key="k" :value="k">{{ label(k) }}</option></select>
          <button :disabled="price(6)||!bill||!party||promised" @click="send('concession',{partner:party,item:bill,area:chapter})">{{ tx('Promise priority','Slíbit prioritu') }} · 6</button>
          <button :disabled="price(8)||!bill||!party||promised" @click="send('backchannel',{kind:'backchannel',partner:party,item:bill,area:chapter})">{{ label('backchannel') }} · 8</button>
          <small>{{ tx('After passage, make this chapter a priority. A leak costs public trust and ends the agreement.', 'Po přijetí zákona nastavte slíbenou prioritu. Únik informací ukončí dohodu a sníží důvěru veřejnosti.') }}</small>
        </div>
        <p v-for="d in office.continuity?.sideAgreements" :key="'private'+d.bill+d.party">{{ label('backchannel') }} · {{ partyName(d.party) }} · {{ label(d.chapter) }} · {{ d.result ? label(d.result) : dated(d.until) }}</p>
        <p v-for="d in civic?.compromises" :key="d.bill+d.party">{{ partyName(d.party) }} · {{ label(d.chapter) }} · {{ dated(d.until) }}</p>
        <div v-if="denied.length">
          <b>{{ tx('Revise rejected bill','Upravit zamítnutý návrh') }}</b>
          <select v-model="rejected" :aria-label="tx('Rejected bill','Zamítnutý návrh')"><option value="">—</option><option v-for="m in denied" :key="m.motionId" :value="m.motionId">{{ topic(m.action) }} · {{ label(m.target) }} · {{ m.bill?.value }} · {{ dated(m.on) }}</option></select>
          <input v-model.number="value" type="number" :aria-label="tx('New value','Nová hodnota')">
          <button :disabled="!rejected||value===denied.find(m=>m.motionId===rejected)?.bill?.value" @click="send('refile',{item:rejected,amount:value})">{{ tx('Resubmit','Znovu předložit') }}</button>
        </div>
        <div v-if="office.party">
          <b>{{ cabinet.people.party }}</b>
          <button :disabled="price(6)" @click="send('contest')">{{ label('contest') }} · 6</button>
          <button v-if="!office.movement && !office.agreement" :disabled="price(6)" @click="leaving=true">{{ label('leaveParty') }} · 6</button>
          <template v-if="leaving"><button @click="send('leaveParty'); leaving=false">{{ tx('Confirm departure','Potvrdit odchod') }}</button><button @click="leaving=false">{{ tx('Cancel','Zrušit') }}</button></template>
        </div>
        <div v-if="brief.districts.length">
          <b>{{ tx('Regional support','Podpora v regionech') }}</b>
          <select v-model="district" :aria-label="tx('Region','Region')"><option value="">—</option><option v-for="r in brief.districts" :key="r.id" :value="r.id">{{ place(r.id) }} · {{ decimal(r.support) }}</option></select>
          <button :disabled="!district||price(6)" @click="send('local',{partner:district})">{{ tx('Negotiate','Vyjednávat') }} · 6</button>
        </div>
        <template v-if="brief.guarded">
          <div><b>{{ tx('Power centres','Mocenská centra') }}</b>
            <button v-for="g in balance" :key="g.id" :disabled="price(6)" @click="send('patron',{partner:g.id})">{{ label(g.id) }} · {{ decimal(g.trust) }} / 100 · + {{ label('patron') }} (6)</button>
          </div>
          <p>{{ tx('Favouring one group weakens others and increases corruption.','Zvýhodnění jedné skupiny oslabí ostatní a zvýší korupci.') }}</p>
          <div v-if="brief.groups.length">
            <select v-model="bloc" :aria-label="tx('Faction','Frakce')"><option value="">—</option><option v-for="g in brief.groups" :key="g.id" :value="g.id">{{ label(g.id) }} · {{ decimal(g.loyalty) }} / 100</option></select>
            <button v-for="k in ['factionTalks','successor','safeExit']" :key="k" :disabled="!bloc||price(k==='factionTalks'?6:12)" @click="send(k,{partner:bloc})">{{ label(k) }} · {{ k==='factionTalks'?6:12 }}</button>
          </div>
          <p v-if="civic?.rival">{{ tx('Rival','Soupeř') }} · {{ label(civic.rival) }} · {{ label('successor') }} · {{ label(civic.successor) }}</p>
          <p v-if="civic?.safePassage">{{ label('safeExit') }} · {{ dated(civic.safePassage) }}</p>
          <button :disabled="price(15)||!!civic?.liberalisation" @click="send('opening')">{{ label('opening') }} · 15</button>
          <p v-if="civic?.liberalisation">{{ tx('Remaining months','Zbývá měsíců') }} · {{ civic.liberalisation }}</p>
          <button v-if="cabinet.powers.some(p=>p.id==='reform'&&!p.obstacle)" class="state-text" type="button" @click="emit('decide','reform')">{{ topic('reform') }} →</button>
          <p>{{ tx('Twelve months of opening. Constitutional reform requires a separate decision.','Uvolňování potrvá dvanáct měsíců. O změně ústavy se rozhoduje samostatně.') }}</p>
        </template>
      </fieldset>
      <p v-for="m in civic?.matters.slice(-8).reverse()" :key="m.id">{{ label(m.kind) }} · {{ m.kind==='local' && m.target?place(m.target):m.target?partyName(m.target):'' }} · {{ m.result?label(m.result):dated(m.due) }}</p>
    </details>
  </section>
</template>
<style scoped>
.civic{margin-block:.65rem;overflow-wrap:anywhere}
fieldset{padding:0;border:0;min-width:0}
fieldset>div,article{display:flex;flex-wrap:wrap;gap:.45rem;align-items:center;padding-block:.7rem;border-top:1px solid #74879b45}
b{flex-basis:100%}
select,button,input{max-width:100%;min-width:0}
input{width:7rem}
</style>
