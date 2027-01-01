<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import type { Cabinet, Decision, Directorate, IntelligencePolicy } from './model'

const props = defineProps<{ cabinet: Cabinet; data: Directorate; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const policy = () => ({
  foreign: 35, counter: 30, military: 25, guard: 10, risk: 'low', focus: 'observe',
  share: true, harden: false, oversight: true, ...props.data.policy,
  priorities: [...(props.data.policy?.priorities ?? [])],
} satisfies IntelligencePolicy)
const plan = ref(policy())
const allocation = ref(props.data.allocation || 10)
const fields = ['foreign','counter','military','guard'] as const
const skills = [...fields, 'human', 'signals', 'satellite', 'analysis', 'loyalty', 'training']
const total = computed(() => fields.reduce((sum,k) => sum + Number(plan.value[k]), 0))
const invalid = computed(() => total.value !== 100 || fields.some(k =>
  !Number.isInteger(plan.value[k]) || plan.value[k] < 0 || plan.value[k] > 100))
const candidates = computed(() => props.cabinet.state.diplomacy.positions
  .filter(p => p.country !== props.cabinet.state.id)
  .map(p => ({ id: p.country, name: place(p.country) })).sort((a,b) => a.name.localeCompare(b.name)))
const power = computed(() => props.cabinet.powers.find(a => a.id === 'intelligence'))
const blocked = computed(() => props.busy || !power.value || !!power.value.obstacle)
const activeCase = ref('')
const response = ref('')
const confirmed = ref(false)
const options = ['observe','defence','research','influence','pressure','disruption']
const labels: Record<string,[string,string]> = {
  foreign: ['Foreign intelligence','Zahraniční rozvědka'], counter: ['Counterintelligence','Kontrarozvědka'],
  military: ['Military intelligence','Vojenská rozvědka'], guard: ['Protective service','Ochranná služba'],
  human: ['Human sources','Lidské zdroje'], signals: ['Signals','Elektronický průzkum'],
  satellite: ['Satellite imagery','Družicový průzkum'], analysis: ['Analysis','Analýza'],
  loyalty: ['Loyalty','Loajalita'], training: ['Experience','Zkušenosti'],
  observe: ['Observation','Sledování situace'], research: ['Technology and industry','Technologie a průmysl'],
  defence: ['Internal security','Vnitřní bezpečnost'], influence: ['Political influence','Politický vliv'],
  pressure: ['Hybrid pressure','Hybridní nátlak'], disruption: ['Disruption','Narušení provozu'],
  low: ['Low','Nízké'], balanced: ['Moderate','Střední'], high: ['High','Vysoké'],
  publish: ['Publish findings','Zveřejnit závěry'], seal: ['Keep classified','Ponechat v utajení'],
  protest: ['Protest','Protest'], expel: ['Expel diplomats','Vyhostit diplomaty'],
  briefing: ['Monthly briefing','Měsíční souhrn'], network: ['Foreign network detected','Odhalena cizí síť'], lost: ['Contact lost','Ztráta kontaktu'],
  abuse: ['Abuse of authority','Zneužití pravomocí'], inquiry: ['Final report','Uzavření vyšetřování'],
  accord: ['Confidential agreement','Utajená dohoda'], failed: ['Unsuccessful operation','Neúspěšná operace'],
  industry: ['Industrial knowledge','Průmyslové poznatky'], technology: ['Military research','Vojenský výzkum'],
  communications: ['Communications outage','Výpadek spojení'], payments: ['Payments outage','Výpadek plateb'],
  power: ['Power outage','Výpadek elektřiny'], transport: ['Transport disruption','Omezení dopravy'],
  factory: ['Armaments production','Zbrojní výroba'], supply: ['Military supply','Vojenské zásobování'],
  protestAction: ['Protest movement','Protestní hnutí'], party: ['Party financing','Financování strany'], opposition: ['Support for opposition','Podpora opozice'],
  election: ['Election interference','Ovlivňování voleb'], disinformation: ['Disinformation','Dezinformace'],
  coup: ['Backing a coup','Podpora převratu'], violence: ['Political violence','Politické násilí'],
  extremism: ['Suspected extremism','Podezření na extremismus'],
}
const label = (id: string) => labels[id] ? tx(...labels[id]) : id
watch([plan, allocation], () => { confirmed.value = false }, { deep: true })
watch(() => props.data.allocation, value => { allocation.value = value; confirmed.value = false })
function save() {
  if (!confirmed.value || invalid.value || blocked.value) return
  emit('submit', { action: 'intelligence', confirm: true, value: allocation.value,
    service: { policy: { ...plan.value, priorities: [...plan.value.priorities] } } })
  confirmed.value = false
}
function respond() {
  if (!activeCase.value || !response.value || blocked.value) return
  emit('submit', { action: 'intelligence', value: 0, confirm: true,
    service: { case: activeCase.value, response: response.value } })
  activeCase.value = ''
}
</script>

<template>
  <section class="service" data-testid="secret-service">
    <h3 class="office-rule">{{ tx('Intelligence services','Tajné služby') }}</h3>
    <div v-if="data.skills" class="skills">
      <label v-for="k in skills" :key="k">{{ label(k) }} <b>{{ data.skills[k] }}</b>
        <meter min="0" max="100" :value="data.skills[k]" />
      </label>
    </div>
    <details>
      <summary>{{ tx('Standing mandate and staffing','Dlouhodobý mandát a financování') }}</summary>
      <form @submit.prevent="save">
        <div class="grid">
          <label>{{ tx('Monthly spending share','Podíl měsíčních výdajů') }}
            <select v-model.number="allocation" data-testid="service-funding">
              <option v-for="v in [0,10,25,30,50]" :key="v" :value="v">{{ decimal(v / 100) }} %</option>
            </select>
          </label>
          <label>{{ tx('Priority task','Hlavní úkol') }}
            <select v-model="plan.focus"><option v-for="v in options" :key="v" :value="v">{{ label(v) }}</option></select>
          </label>
          <label>{{ tx('Political risk','Politické riziko') }}
            <select v-model="plan.risk"><option v-for="v in ['low','balanced','high']" :key="v" :value="v">{{ label(v) }}</option></select>
          </label>
        </div>
        <p v-if="!allocation" class="state-negative">{{ tx('Zero funding suspends all services.','Nulový příděl zastaví všechny služby.') }}</p>
        <p v-else-if="plan.risk === 'low' && options.slice(3).includes(plan.focus)" class="state-help">
          {{ tx('Low risk permits observation only for this task.', 'Nízké riziko dovoluje u tohoto úkolu pouze pozorování.') }}
        </p>
        <p v-else-if="plan.focus === 'pressure' && plan.risk === 'high'" class="state-negative">
          {{ tx('The mandate permits backing a coup. Exposure may lead to a diplomatic crisis.',
                'Mandát připouští podporu převratu. Odhalení může vyvolat diplomatickou krizi.') }}
        </p>
        <fieldset><legend :class="{ 'state-negative': invalid }">{{ tx('Allocation','Rozdělení') }} · {{ total }} / 100 %</legend>
          <div class="grid">
            <label v-for="k in fields" :key="k">{{ label(k) }}
              <input v-model.number="plan[k]" type="number" min="0" max="100" required>
            </label>
          </div>
        </fieldset>
        <fieldset><legend>{{ tx('Countries to monitor','Sledované země') }}</legend>
          <div class="grid">
            <label v-for="i in [0,1,2]" :key="i">{{ tx('Priority','Priorita') }} {{ i+1 }}
              <select
                :value="plan.priorities[i] ?? ''" :disabled="i > plan.priorities.length"
                @change="plan.priorities.splice(i, 1, ...[($event.target as HTMLSelectElement).value].filter(Boolean))"
              >
                <option value="">{{ tx('Automatic','Automaticky') }}</option>
                <option
                  v-for="p in candidates" :key="p.id" :value="p.id"
                  :disabled="plan.priorities.includes(p.id) && plan.priorities[i] !== p.id"
                >{{ p.name }}</option>
              </select>
            </label>
          </div>
        </fieldset>
        <label><input v-model="plan.share" type="checkbox"> {{ tx('Share reports with allies','Sdílet zprávy se spojenci') }}</label>
        <label><input v-model="plan.harden" type="checkbox"> {{ tx('Prioritise infrastructure protection','Posílit ochranu infrastruktury') }}</label>
        <label><input v-model="plan.oversight" type="checkbox"> {{ tx('Parliamentary oversight','Parlamentní dohled') }}</label>
        <label><input v-model="confirmed" type="checkbox"> {{ tx('Keep this mandate in force until replaced or the government changes.',
                                                                 'Ponechat mandát v platnosti do jeho změny nebo do konce vlády.') }}</label>
        <button type="submit" :disabled="blocked || invalid || !confirmed">{{ tx('Submit mandate','Předložit mandát') }}</button>
      </form>
    </details>
    <p v-if="power?.obstacle" class="state-help">{{ power.obstacle }}</p>
    <details v-if="data.networks.length">
      <summary>{{ tx('Foreign networks','Zahraniční sítě') }} · {{ data.networks.length }}</summary>
      <div v-for="n in data.networks" :key="n.country" class="state-row">
        <b>{{ place(n.country) }}</b>
        <small v-if="n.closedUntil">{{ tx('Contact suspended until','Spojení přerušeno do') }} {{ dated(n.closedUntil) }}</small>
        <small v-else>{{ tx('Reach','Dosah') }} {{ n.reach }} · {{ tx('Exposure','Riziko odhalení') }} {{ n.exposure }}</small>
      </div>
    </details>
    <details v-if="data.digest.length">
      <summary>{{ tx('Monthly briefings','Měsíční souhrny') }}</summary>
      <div v-for="(n,i) in data.digest" :key="i" class="state-row">
        <span>{{ label(n.kind === 'protest' ? 'protestAction' : n.kind) }}<template v-if="n.country"> · {{ place(n.country) }}</template>
          <template v-if="n.kind === 'briefing'"> · {{ tx('Warnings','Varování') }} {{ n.warnings }}
            · {{ tx('Active networks','Aktivní sítě') }} {{ n.activeNetworks }}</template>
          <template v-if="n.partner"> · {{ place(n.partner) }} · {{ n.treaty }}</template>
          <template v-if="n.region"> · {{ place(n.region) }}</template>
          <template v-if="n.confidence != null"> · {{ n.confidence }} %</template>
        </span><time>{{ dated(n.on) }}</time>
      </div>
    </details>
    <section v-if="data.cases.length">
      <h4>{{ tx('Investigations','Vyšetřování') }}</h4>
      <article v-for="f in data.cases" :key="f.id" class="state-file">
        <div class="state-row"><b>{{ label(f.kind) }}<template v-if="f.region"> · {{ place(f.region) }}</template></b>
          <time>{{ dated(f.on) }}</time></div>
        <p>{{ f.parliamentary ? tx('Parliamentary inquiry','Parlamentní komise') : tx('Evidence','Důkazy') }} · {{ f.evidence }} / 100</p>
        <p v-if="f.closed">{{ f.domestic ? tx('Domestic origin confirmed','Potvrzen domácí původ') : f.finding ? tx('Suspected involvement','Podezření na zapojení') + ' · ' + place(f.finding)
          : tx('No attribution','Původce nezjištěn') }} · {{ dated(f.closed) }}</p>
        <p v-if="f.response">{{ label(f.response) }}</p>
        <template v-else-if="f.closed">
          <button
            v-for="v in (f.finding ? ['seal','publish','protest','expel'] : ['seal','publish'])" :key="v"
            type="button" class="state-text" :disabled="blocked" @click="activeCase=f.id; response=v"
          >{{ label(v) }}</button>
          <div v-if="activeCase === f.id" class="state-row">
            <span>{{ tx('Findings may be wrong.','Závěry mohou být chybné.') }}</span>
            <button type="button" :disabled="blocked" @click="respond">{{ tx('Confirm','Potvrdit') }} · {{ label(response) }}</button>
          </div>
        </template>
      </article>
    </section>
  </section>
</template>

<style scoped>
.service { margin:1.2rem 0; font-variant-numeric:tabular-nums; overflow-wrap:anywhere }
.skills,.grid { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(100%,10rem),1fr)); gap:.8rem }
.skills label { display:grid; grid-template-columns:1fr auto; gap:.3rem; font-size:.86em }
.skills meter { width:100%; grid-column:1/-1 }
details { border-bottom:1px solid var(--line); padding:.75rem 0 }
summary { cursor:pointer; font-weight:600 }
form { display:grid; gap:.8rem; margin-top:1rem }
fieldset { margin:0; border:1px solid var(--line); min-width:0; padding:.7rem }
legend { padding:0 .4rem }
.grid label { display:grid; gap:.3rem; min-width:0; align-content:end }
select,input[type=number] { width:100%; min-width:0 }
.state-text { margin-right:.8rem }
</style>
