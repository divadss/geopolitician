<script setup lang="ts">
import { computed, ref } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import { label } from './standing'
import { sector, settlement } from './workplaces'
import type { Cabinet, Decision } from './model'

const props = defineProps<{cabinet:Cabinet;busy:boolean;projects:boolean}>()
const emit = defineEmits<{submit:[d:Decision];locate:[id:string]}>()
const life = computed(()=>props.cabinet.briefing?.affairs)
const movement = computed(()=>life.value?.campaign)
const current = computed(()=>life.value?.initiative)
const unions = computed(()=>life.value?.unions??[])
const strikes = computed(()=>unions.value.filter(x=>x.months>0))
const general = computed(()=>strikes.value.length>=2&&strikes.value.reduce((n,x)=>n+x.absent,0)>=.18)
const region = ref('')
const kind = ref('games')
const scale = ref(2)
const stages:Record<string,number> = {games:36,championship:18,expo:24,summit:6,scienceCentre:24,techPark:18}
const research = computed(()=>['scienceCentre','techPark'].includes(kind.value))
function propose(){
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'initiative',key:kind.value,partner:region.value,amount:scale.value}})
}
</script>
<template>
  <details v-if="projects" class="affairs">
    <summary>{{ tx('Hosting and science','Pořadatelství a věda') }} · {{ tx('Prestige','Prestiž') }} {{ life?.reviewed?decimal(life.prestige):'—' }}</summary>
    <div v-if="current" class="project">
      <b>{{ label(current.kind) }} · {{ label(current.status) }}</b>
      <button type="button" class="state-text" @click="emit('locate', current.region)">{{ place(current.region) }}</button>
      <p v-if="current.status==='bid'">{{ tx('Selection round','Výběr pořadatele') }} · {{ dated(current.due) }}</p>
      <template v-else>
        <progress :max="current.stages" :value="current.completed" :aria-label="tx('Completed stages','Dokončené etapy')" />
        <p>{{ current.completed }} / {{ current.stages }} · {{ tx('Paid','Uhrazeno') }} {{ decimal(current.paid) }} {{ cabinet.currency }} · {{ tx('Delays','Odklady') }} {{ current.delays }}</p>
      </template>
      <small>{{ tx('Per stage','Za etapu') }} · {{ decimal(current.instalment) }} {{ cabinet.currency }}</small>
    </div>
    <form v-else @submit.prevent="propose">
      <p>{{ tx('One project at a time. Events require winning a bid. Research starts directly. Six unfunded stages end the project.', 'Současně lze připravovat jeden projekt. O pořadatelství se soutěží, výzkum začíná přímo. Po šesti nezaplacených etapách projekt končí.') }}</p>
      <fieldset :disabled="busy||cabinet.people.caretaker">
        <label>{{ tx('Project','Projekt') }}<select v-model="kind"><option v-for="k in Object.keys(stages)" :key="k" :value="k">{{ label(k) }}</option></select></label>
        <label>{{ tx('Location','Místo') }}<select v-model="region" required><option disabled value="">—</option><option v-for="r in cabinet.briefing?.districts" :key="r.id" :value="r.id">{{ place(r.id) }}</option></select></label>
        <label>{{ tx('Per stage, ‰ of monthly output','Za etapu, ‰ měsíční produkce') }}<select v-model.number="scale"><option v-for="n in 5" :key="n">{{ n }}</option></select></label>
      </fieldset>
      <p>{{ tx('Monthly stages','Měsíční etapy') }} · {{ stages[kind] }} × {{ scale }} ‰</p>
      <button type="submit" :disabled="busy||cabinet.people.caretaker||!region||cabinet.office.leader.capital<6">{{ research?tx('Launch project','Zahájit projekt'):tx('Submit bid','Podat kandidaturu') }} · 6</button>
    </form>
    <p v-if="life?.research">{{ tx('Research capacity','Výzkumná kapacita') }} · {{ decimal(life.research) }} / 20</p>
    <p v-for="a in life?.archive.slice().reverse()" :key="a.started">{{ dated(a.closed) }} · {{ label(a.kind) }} · {{ place(a.region) }} · {{ a.status==='lost'?tx('Not selected','Nevybráno'):label(a.status) }} · {{ decimal(a.paid) }} {{ cabinet.currency }}</p>
  </details>
  <details v-else-if="life" class="affairs" :open="general">
    <summary>{{ tx('Unions and civic movements','Odbory a občanská hnutí') }} · {{ general?tx('General strike','Generální stávka'):tx('Strikes','Stávky')+' '+strikes.length }}</summary>
    <p v-if="unions.some(x=>x.opened)">{{ tx('Make offers in the cabinet session. Set limits for your absence in standing orders.', 'Nabídky podejte při jednání vlády. V pokynech můžete nastavit limity pro dobu nepřítomnosti.') }}</p>
    <article v-for="b in unions" :key="b.sector">
      <div><b>{{ sector(b.sector) }}</b>
        <strong v-if="b.months" class="state-negative">{{ tx('Strike','Stávka') }} · {{ tx('Lost time','Výpadek') }} {{ decimal(100*b.absent) }} %</strong>
        <span v-else-if="b.opened">{{ tx('Wage demand','Mzdový požadavek') }} +{{ b.demand }} %</span>
      </div>
      <div><span>{{ decimal(b.members) }} {{ tx('members','členů') }} · {{ decimal(100*b.density) }} %</span><span>{{ tx('Strike fund in days','Rezerva ve dnech') }} {{ decimal(b.fundDays) }}</span></div>
      <label>{{ tx('Pressure','Tlak') }} <meter min="0" max="100" low="44" high="70" optimum="0" :value="b.pressure" /> {{ decimal(b.pressure) }}</label>
      <p v-if="b.contract">{{ settlement(b.contract.kind) }} · {{ b.contract.amount }} · {{ tx('Until','Do') }} {{ dated(b.contract.until) }}
        <strong v-if="b.contract.missed" class="state-negative">{{ tx('Missed payments','Vynechané platby') }} {{ b.contract.missed }}</strong></p>
    </article>
    <p>{{ tx('Civil service resistance','Odpor státní správy') }} · {{ decimal(life.resistance) }} / 100</p>
    <article v-if="movement">
      <b>{{ movement.coordinated?tx('Coordinated protests','Koordinované protesty'):movement.organized?tx('Civic movement','Občanské hnutí'):tx('Local grievance','Místní nespokojenost') }} · {{ label(movement.cause) }}</b>
      <p>{{ tx('Months','Měsíce') }} {{ movement.months }} · {{ tx('Support','Podpora') }} {{ decimal(movement.support) }} / 100</p>
      <button v-for="r in movement.districts" :key="r" type="button" class="state-text" @click="emit('locate',r)">{{ place(r) }}</button>
    </article>
    <details v-if="life.memory.length">
      <summary>{{ tx('Relations with interest groups','Vztahy se zájmovými skupinami') }}</summary>
      <p v-for="m in life.memory" :key="m.group">{{ label(m.group) }} · {{ decimal(m.balance) }} · {{ tx('Positive / negative','Kladné / záporné') }} {{ m.kept }} / {{ m.broken }} · {{ dated(m.last) }}</p>
    </details>
  </details>
</template>
<style scoped>
.affairs{border-block:1px solid var(--line);margin-block:.65rem;padding-block:.6rem;overflow-wrap:anywhere}
summary{cursor:pointer;color:var(--office-blue);font-weight:600}
article,.project{padding-block:.6rem;border-bottom:1px solid var(--line);font-variant-numeric:tabular-nums}
article>div{display:flex;flex-wrap:wrap;justify-content:space-between;gap:.3rem}
fieldset{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr));border:0;gap:.6rem;min-width:0;padding:0;margin:0}
fieldset label{display:grid;align-content:end;gap:.25rem;min-width:0}
select,progress{width:100%;min-width:0}
meter{width:min(42%,12rem);vertical-align:middle}
</style>
