<script setup lang="ts">
import { computed,ref } from 'vue'
import { dated, decimal, tx } from './catalog'
import { label } from './standing'
import type { Cabinet, InstructionEdit } from './model'
const props=defineProps<{cabinet:Cabinet}>()
const emit=defineEmits<{edit:[c:InstructionEdit]}>()
const plan=computed(()=>props.cabinet.office.continuity)
const live=computed(()=>plan.value?.remit)
const names=[tx('Economy','Ekonomika'),tx('Security','Bezpečnost'),tx('Living standards','Životní úroveň'),tx('Stability','Stabilita'),tx('Diplomacy','Diplomacie')]
const r=live.value
const weights=ref(r?[r.economy,r.defence,r.households,r.stability,r.diplomacy]:[25,20,25,20,10])
const total=computed(()=>weights.value.reduce((sum,n)=>sum+Number(n),0))
const risk=ref(r?.risk??25)
const debt=ref(r?.debtLimit??85)
const term=ref(365)
const allow=ref([...(r?.delegated??[])])
const areas:Record<string,string[]>={shortage:['economy'],recession:['finance','economy'],warCouncil:['defence'],ministerCrisis:['finance','interior'],strike:['economy','interior'],faction:['cabinet'],diplomacy:['foreign']}
const missing=computed(()=>Object.keys(areas).filter(k=>!allow.value.includes(k) || areas[k]?.some(a=>!plan.value?.scheme.ministries.some(m=>m.area===a && ['rules','auto'].includes(m.mode)))))
const name=(k:string)=>k==='diplomacy'?names[4]:label(k)
function authorize(){emit('edit',{kind:'remit',message:weights.value.join(',')+'|'+allow.value.join(','),amount:risk.value,threshold:debt.value,days:term.value})}
</script>
<template>
  <details class="remit">
    <summary>{{ tx('Cabinet strategy','Strategie vlády') }} · {{ live ? dated(live.until) : tx('Not delegated','Bez pověření') }}</summary>
    <p>{{ tx('Allocate 100 points. Your own rules apply first. A ministry must be in Rules or Automatic mode to act independently.','Rozdělte 100 bodů. Vlastní pokyny mají přednost. Pro samostatné jednání vyberte u resortu režim Podle pravidel nebo Automaticky.') }}</p>
    <form @submit.prevent="authorize">
      <div class="weights"><label v-for="(n,i) in names" :key="n">{{ n }}<input v-model.number="weights[i]" type="number" min="0" max="100" required></label></div>
      <strong :class="{ 'state-negative':total!==100 }">{{ total }} / 100</strong>
      <div class="weights">
        <label>{{ tx('Risk tolerance','Ochota riskovat') }}<input v-model.number="risk" type="number" min="0" max="100" required></label>
        <label>{{ tx('Debt ceiling, % GDP','Strop dluhu, % HDP') }}<input v-model.number="debt" type="number" min="1" max="500" required></label>
        <label>{{ tx('Days','Počet dní') }}<select v-model.number="term"><option v-for="d in [92,184,276,365,730,1095,1825]" :key="d">{{ d }}</option></select></label>
      </div>
      <div class="weights"><label v-for="(_,k) in areas" :key="k" class="standing-check"><input v-model="allow" type="checkbox" :value="k">{{ name(String(k)) }}</label></div>
      <p>{{ tx('The cabinet can answer delegated cases and use political capital. Wage concessions must fit both spending limits.', 'Vláda může ve svěřených případech odpovědět za vás a použít politický kapitál. Mzdové ústupky musí splnit oba výdajové limity.') }}</p>
      <p v-if="missing.length">{{ tx('Not fully covered','Bez plného pokrytí') }} · {{ missing.map(name).join(' · ') }}</p>
      <p v-if="live">{{ tx('Current risk after ministerial review','Riziko po posouzení ministry') }} {{ live.effectiveRisk }}/100 · {{ live.crisis?name(live.crisis):'—' }}</p>
      <button type="submit" :disabled="total!==100">{{ tx('Authorize strategy','Schválit strategii') }}</button>
      <button v-if="live" type="button" class="state-text" @click="emit('edit',{kind:'remit',mode:'off'})">{{ tx('Revoke','Odvolat pověření') }}</button>
    </form>
    <details v-if="plan?.executions?.length"><summary>{{ tx('Effect after 60 days','Vývoj po 60 dnech') }}</summary>
      <p v-for="e in plan.executions.filter(x=>x.closing!=null).slice(-12).reverse()" :key="e.motion">{{ dated(e.filed) }} · {{ label(e.key) }} · {{ label(['power','food'].includes(e.key)?e.key:['recovery','growth'].includes(e.key)?'output':e.key==='solvency'?'debt':['security','mobilize','readiness'].includes(e.key)?'personnel':'approval') }} {{ decimal(e.opening) }} → {{ decimal(e.closing!) }}</p>
    </details>
  </details>
</template>
<style scoped>
.remit{border-block:1px solid var(--line);padding:.6rem 0;margin:.6rem 0}.remit summary{cursor:pointer;color:var(--office-blue);font-weight:600}.weights{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr));gap:.5rem;margin-block:.6rem}.weights label{display:grid;gap:.2rem}.weights .standing-check{display:flex;align-items:center}.remit input:not([type=checkbox]){width:100%}
</style>
