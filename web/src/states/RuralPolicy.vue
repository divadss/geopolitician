<script setup lang="ts">
import {computed,ref,watch} from 'vue'
import {percentLabel as pct} from '../format'
import {decimal,tx} from './catalog'
import {label} from './standing'
import type {Cabinet,Decision} from './model'

const props=defineProps<{cabinet:Cabinet;busy:boolean}>()
const emit=defineEmits<{submit:[decision:Decision]}>()
const brief=computed(()=>props.cabinet.briefing?.rural)
const policy=computed(()=>brief.value?.policy)
const settings=computed(()=>[
  {key:'reserve',value:policy.value?.days??30,max:365,cost:1},
  {key:'foodExport',value:policy.value?.export??100,max:100,cost:3},
  {key:'logging',value:policy.value?.logging??100,max:120,cost:1},
  {key:'protected',value:policy.value?.protected??10,max:100,cost:2},
  ...(brief.value?.hasLicences?[{key:'licences',value:policy.value?.licences??100,max:100,cost:1}]:[])
])
const rule=ref('reserve')
const selected=computed(()=>settings.value.find(item=>item.key===rule.value)??settings.value[0]!)
const value=ref(30)
watch([rule,()=>selected.value.value],()=>{value.value=selected.value.value},{immediate:true})
const projects=['storage','irrigation','seeds','machinery','subsidy','diesel','plant','mills']
const project=ref('storage')
const level=ref(1)
const paid=computed(()=>policy.value?.grants?.find(g=>g.name===project.value))
function decide(key:string,amount:number){
  if(props.busy||!Number.isInteger(amount))return
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'rural',key,amount}})
}
</script>

<template>
  <details v-if="brief" class="land-policy">
    <summary>{{ tx('Food security and forests','Potravinová bezpečnost a lesy') }} · {{ Math.round(brief.stock*30) }} {{ tx('days in stock','dní zásob') }}</summary>
    <div class="sheet">
      <dl>
        <div><dt>{{ tx('Self-sufficiency','Soběstačnost') }}</dt><dd>{{ pct(brief.balance) }}</dd></div>
        <div><dt>{{ tx('Farm protests','Protesty farmářů') }}</dt><dd>{{ pct(brief.protests) }}</dd></div>
      </dl>
      <p>{{ tx('Import dependence','Závislost na dovozu') }} · {{ tx('food','potraviny') }} {{ pct(brief.foodImportShare) }} · {{ tx('nitrogen','dusík') }} {{ pct(brief.fertiliserImportShare) }} · {{ tx('wood','dřevo') }} {{ pct(brief.timberImportShare) }}</p>
      <p v-if="brief.emergency" role="status">{{ tx('Emergency supply measures are in force.','Platí krizová opatření pro zásobování.') }}</p>
      <form @submit.prevent="decide(selected.key,value)">
        <label>{{ tx('Standing policy','Trvalé opatření') }}
          <select v-model="rule"><option v-for="s in settings" :key="s.key" :value="s.key">{{ label(s.key) }} · {{ s.value }} {{ s.key==='reserve'?tx('days','dní'):'%' }}</option></select>
        </label>
        <label>{{ selected.key==='reserve'?tx('Days of food','Dní zásob potravin'):tx('Share (%)','Podíl (%)') }}
          <input v-model.number="value" type="number" min="0" :max="selected.max" required>
        </label>
        <button type="submit" :disabled="busy||value===selected.value">{{ tx('Apply','Uplatnit') }} · {{ selected.cost }} {{ tx('political capital','politického kapitálu') }}</button>
      </form>
      <small>{{ tx('In a shortage, the cabinet may limit exports to 25% and aim for at least 60 days of food.','Při nedostatku může vláda omezit vývoz na 25 % a usilovat o zásoby alespoň na 60 dní.') }}</small>
      <button type="button" class="state-text" :aria-pressed="!!policy?.emergency" :disabled="busy" @click="decide('emergency',policy?.emergency?0:1)">
        {{ policy?.emergency?tx('Revoke food mandate','Odvolat potravinový mandát'):tx('Authorise emergency food measures','Povolit krizová opatření pro potraviny') }}
      </button>
      <form @submit.prevent="decide(project,level)">
        <label>{{ tx('One-time investment','Jednorázová investice') }}
          <select v-model="project"><option v-for="key in projects" :key="key" :value="key">{{ label(key) }}</option></select>
        </label>
        <label>{{ tx('Share of monthly output','Podíl měsíčního výkonu') }}
          <select v-model="level"><option v-for="n in 5" :key="n" :value="n">{{ pct(n/1000) }} · {{ decimal(n*(cabinet.choices?.monthlyOutput??0)/1000) }} {{ cabinet.currency }}</option></select>
        </label>
        <button type="submit" :disabled="busy||!!paid">{{ paid?tx('Funded','Zaplaceno'):tx('Fund project','Financovat opatření') }}</button>
      </form>
      <small v-if="paid">{{ decimal(paid.paid) }} {{ cabinet.currency }} · {{ tx('Committed this month','Schváleno tento měsíc') }}</small>
    </div>
  </details>
</template>
<style scoped>
.land-policy{border-top:1px solid var(--line);margin-top:.7rem;padding:.65rem 0}
summary{font-weight:600;cursor:pointer;color:var(--office-blue)}
.sheet{display:grid;gap:.65rem;min-width:0;padding-top:.7rem}
dl,form{display:flex;flex-wrap:wrap;gap:.55rem;align-items:end}
dl,dd,p{margin:0}
form{border-top:1px solid var(--line);padding-top:.6rem}
label,dl div{display:grid;min-width:0;gap:.25rem;flex:1 1 9rem}
label,dt{font-size:.87em}
select,input{min-width:0;width:100%}
dd{font-weight:650;font-size:1.16em;font-variant-numeric:tabular-nums}
</style>
