<script setup lang="ts">
import { computed, ref } from 'vue'
import { dated, decimal, tx } from './catalog'
import { topic, term } from './actions'
import { officeName } from './offices'
import { label } from './standing'
import type { Cabinet, Decision, InstructionEdit } from './model'

const props = defineProps<{cabinet:Cabinet; active:boolean}>()
const emit = defineEmits<{ submit:[decision:Decision] }>()
const office = computed(() => props.cabinet.office)
const politics = computed(() => office.value.continuity?.politics)
const choices = ['approval','food','power','debt','cash']
const selected = ref(choices.slice(0,3))
const today = props.cabinet.today
const monthly = props.cabinet.choices?.monthlyOutput ?? today.output
const targets = ref<Record<string,number>>({approval:Math.min(100,Math.ceil(today.approval+3)),food:100,power:100,
  debt:Math.max(0, Math.floor(100*today.debt/Math.max(.001,12*monthly))),cash:Math.max(5,Math.min(100,Math.ceil(100*today.cash/Math.max(.001,monthly))))})
const duration = ref(730)
const main=ref('')
const bills = computed(() => office.value.agenda.filter(m => m.stage === 'filed' && m.authority === 'chamber' && ['budget','tax','plan','levy'].includes(m.action)))
const first = ref('')
const second = ref('')
const faction = ref('')
const portfolio = ref('')
const send = (cabinet:InstructionEdit) => emit('submit',{action:'standing',confirm:true,cabinet})
function publish() {
  send({kind:'manifesto',key:selected.value.includes(main.value)?main.value:undefined,days:duration.value,message:selected.value.map(m => m+'='+targets.value[m]).join(',')})
}
</script>
<template>
  <div v-if="!active" class="office-links">
    <button v-for="k in ['oversight','outreach']" :key="k" type="button" @click="send({kind:'opposition',key:k})">{{ label(k) }} · 5</button>
  </div>
  <details v-else class="platform">
    <summary>{{ tx('Government pledges and parliamentary support','Vládní sliby a podpora v parlamentu') }}</summary>
    <p v-if="politics">{{ tx('Internal opposition','Vnitřní opozice') }} · {{ decimal(politics.dissent) }} / 100 · {{ tx('Linked cases','Související kauzy') }} · {{ politics.cases }}</p>
    <p v-if="politics?.challenge" class="state-negative">{{ tx('Leadership challenged','Zpochybněné vedení strany') }} · {{ dated(politics.challenge) }}</p>
    <details v-if="cabinet.wings?.length">
      <summary>{{ tx('Party wings', 'Křídla strany') }}</summary>
      <p v-for="wing in cabinet.wings" :key="wing.name">{{ wing.name }} · {{ decimal(wing.share) }} % · {{ tx('Loyalty', 'Loajalita') }} {{ decimal(wing.loyalty) }} / 100</p>
    </details>
    <details v-if="politics?.trust.length">
      <summary>{{ tx('Ministerial trust','Důvěra v resorty') }}</summary>
      <p v-for="t in politics.trust" :key="t.area">{{ officeName(t.area,cabinet.model.id,cabinet.model.role) }} <meter min="0" max="100" :value="t.trust" /> {{ decimal(t.trust) }}</p>
    </details>
    <p v-for="p in politics?.promises" :key="p.metric">{{ label(p.metric) }} · {{ decimal(p.initial) }} → {{ p.target }} % · {{ dated(p.due) }} <b v-if="p.closing != null">{{ decimal(p.closing) }} %</b></p>
    <form v-if="!politics?.promises.some(p => !p.judged)" @submit.prevent="publish">
      <h4>{{ tx('Make three to five public commitments','Zveřejnit tři až pět závazků') }}</h4>
      <p>{{ tx('Missing a target costs public trust and credibility. Debt is a ceiling. Cash is measured against monthly output.', 'Nesplnění slibu snižuje důvěru obyvatel i investorů. Dluh je horní hranice vůči HDP. Hotovost je podíl na měsíčním produktu.') }}</p>
      <label v-for="k in choices" :key="k"><input v-model="selected" type="checkbox" :value="k">{{ label(k) }}
        <input v-if="selected.includes(k)" v-model.number="targets[k]" type="number" min="0" :max="['cash','debt'].includes(k)?500:100" required> %
      </label>
      <label>{{ tx('Key pledge · double political impact','Hlavní slib · dvojnásobný politický dopad') }}
        <select v-model="main"><option value="">{{ tx('Equal weight','Stejná váha') }}</option><option v-for="k in selected" :key="k" :value="k">{{ label(k) }}</option></select>
      </label>
      <select v-model.number="duration" :aria-label="tx('Deadline','Termín')"><option v-for="y in [1,2,3]" :key="y" :value="365*y">{{ y*365 }} d</option></select>
      <button type="submit" :disabled="selected.length<3 || office.leader.capital<8">{{ tx('Publish','Zveřejnit') }} · 8</button>
    </form>
    <p v-for="d in politics?.deals" :key="d.party">{{ cabinet.people.parties?.find(p=>p.id===d.party)?.name }} · {{ d.area ? officeName(d.area,cabinet.model.id,cabinet.model.role) : term('support') }} · {{ dated(d.until) }}</p>
    <form v-if="bills.length>=2" @submit.prevent="send({kind:'bargain',item:first,key:second,partner:faction,area:portfolio||undefined})">
      <h4>{{ tx('Negotiate support for two bills','Vyjednat podporu dvou návrhů') }}</h4>
      <label>{{ tx('First bill','První návrh') }}<select v-model="first" required><option v-for="b in bills" :key="b.id" :value="b.id">{{ topic(b.action) }} · {{ dated(b.review) }}</option></select></label>
      <label>{{ tx('Second bill','Druhý návrh') }}<select v-model="second" required><option v-for="b in bills" :key="b.id" :value="b.id" :disabled="b.id===first">{{ topic(b.action) }} · {{ dated(b.review) }}</option></select></label>
      <label>{{ tx('Party','Strana') }}<select v-model="faction" required><option v-for="p in cabinet.people.parties?.filter(p=>p.seats>0 && p.name!==cabinet.people.party)" :key="p.id" :value="p.id">{{ p.name }}</option></select></label>
      <label>{{ tx('Transfer portfolio','Předat resort') }}<select v-model="portfolio"><option value="">—</option><option v-for="m in cabinet.people.ministries?.filter(m=>!m.occupied && m.name===cabinet.people.party)" :key="m.office" :value="m.office">{{ officeName(m.office,cabinet.model.id,cabinet.model.role) }}</option></select></label>
      <button type="submit" :disabled="first===second || office.leader.capital<8">{{ tx('Negotiate','Vyjednat') }} · 8</button>
    </form>
  </details>
</template>
<style scoped>
.platform { font-size:13px; margin-bottom:12px }
summary { color: var(--office-blue); cursor:pointer; padding-block:6px }
label { display:flex; flex-wrap:wrap; gap:8px; align-items:center; margin-bottom:6px }
select,input[type=number] { max-width:100%; min-width:0 }
input[type=number] { width:6em }
</style>
