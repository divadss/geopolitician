<script setup lang="ts">
import BargainingPanel from './BargainingPanel.vue'
import RemitPanel from './RemitPanel.vue'
import { computed, onMounted, ref, watch } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import { term } from './actions'
import { agenda, measure } from './desk'
import { addDays, comparisons, label, secondsLeft, timeLeft, trigger } from './standing'
import type { Cabinet, Checkpoint, Decision, InstructionEdit } from './model'
import CabinetSession from './CabinetSession.vue'
import './standing.css'

const props = defineProps<{ cabinet: Cabinet; active: boolean; busy: boolean; focus?: {page:string;id:string} }>()
const emit = defineEmits<{ submit: [decision: Decision]; locate: [id: string]; decide: [action: string, context?: string] }>()
const plan = computed(() => props.cabinet.office.continuity)
const scheme = computed(() => plan.value?.scheme)
const requests = computed(() => plan.value?.scheme.rules.filter(r => r.asked) ?? [])
const letters = computed(() => plan.value?.letters.filter(n => n.recipient === props.cabinet.state.id && !n.reply) ?? [])
const proposals = computed(() => plan.value?.accords?.filter(a => a.proposer !== props.cabinet.state.id && a.status === 'pending') ?? [])
const council = computed(() => plan.value?.dilemmas?.filter(i => !i.choice && !i.result) ?? [])
onMounted(() => {
  if (props.focus) document.getElementById(props.focus.id)?.scrollIntoView({block:'center'})
})
const page = ref(props.focus?.page ?? (requests.value.length ? 'build' : letters.value.length || proposals.value.length ? 'letters' : council.value.length ? 'session' : 'rules'))
const review = computed(() => agenda(props.cabinet))
const deadlines = computed(() => [
  ...review.value.required.map(e => e.on),
  ...letters.value.map(l => l.expires),
  ...proposals.value.map(a => a.due),
  ...council.value.map(i => i.due),
  ...(plan.value?.civic?.matters?.filter(x=>x.kind==='demand'&&!x.result).map(x=>x.due)??[]),
  ...(props.cabinet.meetings?.filter(m=>m.status==='pending'&&!m.votes.includes(props.cabinet.state.id)).map(m=>m.due)??[]),
  ...(plan.value?.remit ? [plan.value.remit.until] : []),
  ...requests.value.map(r => r.replyBy ?? addDays(r.asked!, scheme.value!.responses)),
  ...(plan.value?.until ? [plan.value.until] : []),
].sort())
const urgent = computed(() => deadlines.value.filter(d => secondsLeft(props.cabinet, d) < 86400))
const away = ref(24)
const join = ref('')
const additional = ref('approval')
const operator = ref('lt')
const level = ref(40)
const after = ref('')
const group = ref('')
const groups = computed<Record<string,string>>(() => ({ ally: tx('Allies','Spojenci'), rival: tx('Rivals','Soupeři'), neutral: tx('Neutral countries','Neutrální země') }))
const issues = computed(() => deadlines.value.filter(d => secondsLeft(props.cabinet,d) <= away.value * 3600))
const preset = ref('weekend')
const area = ref('economy')
const actions = computed(() => props.cabinet.standingActions.filter(a => a.area === area.value))
const key = ref('food')
const spec = computed(() => actions.value.find(a => a.key === key.value) ?? actions.value[0]!)
const amount = ref(1)
const metric = ref('food')
const comparison = ref('lt')
const threshold = ref(85)
const priority = ref(5)
const valid = ref(0)
const partner = ref('')
const slot = ref('A')
const budget = ref(2)
const responses = ref(138)
const deputy = ref('')
const deputyDays = ref(184)
const compensation = ref(0)
const observers = ref(false)
watch(() => props.cabinet.peaceLimits?.reparations, v => { compensation.value = v ?? 0 }, { immediate: true })
watch(() => props.cabinet.peaceLimits?.observers, v => { observers.value = !!v }, { immediate: true })
const forbidden = ref('mobilize')
const logFilter = ref('')
const report = ref('today')
const indicators = ['cash', 'debt', 'output', 'approval', 'food', 'power', 'residents', 'personnel', 'losses', 'fronts'] as const
const baseline = computed(() => plan.value?.opening ?? props.cabinet.office.checkpoint)
const total = computed<Checkpoint>(() => report.value === 'hundred' && plan.value?.hundred || report.value === 'annual' && plan.value?.annual || props.cabinet.today)
const defenceId = computed(() => plan.value?.peace ? scheme.value?.rules[0]?.id : undefined)
const rules = computed(() => [...scheme.value?.rules ?? []].sort((a, b) => Number(!!b.asked) - Number(!!a.asked) || b.priority - a.priority))
const log = computed(() => [...plan.value?.log ?? []].reverse().filter(e => !logFilter.value || logFilter.value === e.result))
const modes = ['manual', 'ask', 'rules', 'auto']
const presets = ['peace', 'war', 'recession', 'weekend', 'vacation', 'manual']
const details = computed<Record<string, string>>(() => ({
  peace: tx('Industry in peacetime, emergency relief and defence if attacked.', 'Podpora průmyslu v míru, při krizi pomoc a obranná doktrína.'),
  war: tx('Call up 25% of reserves, convert production, request a truce at high exhaustion and stand down after war.', 'Povolat 25 % záloh, převést výrobu, při vysokém vyčerpání nabídnout příměří a po válce uvolnit zálohy.'),
  recession: tx('Focus on recovery or solvency above 95% debt to GDP.', 'Obnova hospodářství, při dluhu nad 95 % HDP oddlužení.'),
  weekend: tx('276 days of relief, defence, election and embassy instructions.', 'Na 276 dní zajistí pomoc při výpadcích, obranu, kandidaturu ve volbách a běžnou diplomacii.'),
  vacation: tx('Weekend rules for 730 game days. Answers still due after 276 days.', 'Víkendové pokyny na 730 herních dní. Lhůta na odpověď zůstává 276 dní.'),
  manual: tx('Suspend automatic submissions and clear current rules.', 'Zastavit automatická podání a smazat současná pravidla.'),
}))
watch(() => scheme.value?.responses, v => { responses.value = v ?? 138 }, { immediate: true })
watch(() => scheme.value?.budget, v => { budget.value = v ?? 2 }, { immediate: true })
watch(() => plan.value?.deputy, v => { deputy.value = v ?? '' }, { immediate: true })
watch(area, () => { key.value = actions.value[0]!.key; partner.value = '' })
watch(() => spec.value.key, () => { amount.value = spec.value.min })
function problems(r: typeof rules.value[number]) {
  const action = props.cabinet.standingActions.find(a => a.key === r.key)!
  const warnings = []
  const impossible = (m: string, c: string, v: number) => (v === 0 && c === 'lt') ||
    (['approval','food','power','loyalty','corruption','stability','support','exhaustion','warning'].includes(m) &&
      (v > 100 && ['gt','ge','eq'].includes(c) || v === 100 && c === 'gt')) ||
    (['confidence','offers','renewal'].includes(m) && (v > 1 && ['gt','ge','eq'].includes(c) || v === 1 && c === 'gt'))
  const a = impossible(r.metric,r.comparison,r.threshold)
  const b = r.condition && impossible(r.condition.metric,r.condition.comparison,r.condition.threshold)
  if (r.condition?.join === 'or' ? a && b : a || b) warnings.push(tx('Threshold cannot be reached', 'Nedosažitelná hranice'))
  if (r.after && !rules.value.some(x => x.id === r.after) && !plan.value?.executions?.some(x=>x.rule===r.after && x.completed && x.motion!==r.consumed)) warnings.push(tx('Previous rule expired','Předchozí pokyn vypršel'))
  if (currentMode(action.area) === 'manual') warnings.push(label('personal'))
  if (rules.value.some(x => x.id !== r.id && x.priority >= r.priority && !x.after && !r.after &&
    props.cabinet.standingActions.some(s => s.key === x.key && s.action === action.action && (s.action !== 'emergency' || s.key === action.key)) &&
    (x.metric === 'always' || trigger(x) === trigger(r)) && (!x.partner || x.partner === r.partner))) warnings.push(label('conflict'))
  if (action.action === 'emergency' && r.amount > Math.min(scheme.value!.budget,
    scheme.value!.ministries.find(m => m.area === action.area)?.ceiling ?? 10)) warnings.push(tx('Over spending limit','Nad výdajovým limitem'))
  return warnings
}
const send = (cabinet: InstructionEdit) => emit('submit', { action: 'standing', cabinet, confirm: true })
const currentMode = (a: string) => scheme.value?.ministries.find(m => m.area === a)?.mode ?? 'manual'
function add() {
  send({ kind: 'add', key: spec.value.key, metric: metric.value,
    comparison: metric.value === 'always' ? 'eq' : comparison.value, threshold: metric.value === 'always' ? 1 : threshold.value,
    condition: join.value ? { join: join.value, metric: additional.value, comparison: operator.value, threshold: level.value } : undefined,
    after: after.value || undefined, group: area.value === 'foreign' && !partner.value ? group.value || undefined : undefined,
    amount: amount.value, days: valid.value, priority: priority.value, partner: partner.value || undefined })
}
function switchMode(a: string, event: Event) {
  send({ kind: 'ministry', area: a, mode: (event.target as HTMLSelectElement).value })
}
function actionLabel(id: string) {
  return ['food', 'power', 'services'].includes(id) ? tx('Relief · ', 'Pomoc · ') + label(id) : label(id)
}
</script>

<template>
  <div class="standing">
    <div class="standing-title">
      <div>
        <h3>{{ tx('Standing orders', 'Stálé pokyny') }}</h3>
        <p>{{ tx('Applies while you are here and away.', 'Pokyny platí i během vaší přítomnosti.') }}</p>
      </div>
      <strong v-if="plan">{{ label(plan.scheme.name) }} <template v-if="plan.until">· {{ dated(plan.until) }}</template></strong>
    </div>
    <div class="standing-pages">
      <button
        v-for="[id, name] in [['rules', tx('Policy', 'Řízení')], ['build', tx('Rules', 'Pravidla')], ['session', tx('Meeting', 'Jednání')], ['projects', tx('Investment', 'Investice')], ['letters', tx('Embassy', 'Ambasáda')], ['report', tx('Briefing', 'Hlášení')]]"
        :key="id" type="button" :aria-pressed="page === id" @click="page = id!"
      >{{ name }}</button>
    </div>
    <p v-if="!active" class="state-note">{{ tx('Only a serving executive can issue instructions.', 'Pokyny lze měnit jen ve funkci.') }}</p>
    <fieldset v-else :disabled="busy">
      <RemitPanel v-if="page==='rules'" :cabinet="cabinet" @edit="send" />
      <BargainingPanel v-if="page==='rules'" :cabinet="cabinet" @edit="send" />
      <div v-if="page === 'rules'" class="standing-columns">
        <section>
          <h4>{{ tx('Before leaving', 'Před odchodem') }}</h4>
          <div class="standing-line">
            <button v-for="hours in [24,48,72,168]" :key="hours" type="button" :aria-pressed="away === hours" @click="away = hours">{{ hours === 168 ? tx('Week','Týden') : hours + ' h' }}</button>
          </div>
          <p :class="{ 'state-negative': issues.length }">{{ issues.length ? tx('Deadlines before return','Lhůty před návratem') + ' · ' + issues.length + ' · ' + dated(issues[0]!) : tx('No open deadlines before return','Před návratem nevyprší žádná otevřená lhůta') }}</p>
          <p v-if="secondsLeft(cabinet,addDays(cabinet.today.on,scheme?.responses ?? 138)) < away * 3600" class="state-negative">{{ tx('New requests can expire while away.', 'Nové žádosti mohou propadnout během nepřítomnosti.') }}</p>
          <p v-if="scheme && rules.some(r => problems(r).length)" class="state-negative"><button type="button" @click="page='build'">{{ tx('Check rules','Prověřit pravidla') }} · {{ rules.filter(r => problems(r).length).length }}</button></p>
          <details v-if="plan?.history?.length">
            <summary>{{ tx('Change history','Historie nastavení') }}</summary>
            <p v-for="(v,i) in [...plan.history].reverse()" :key="i">{{ dated(v.on) }} · {{ label(v.scheme.name) }} · {{ v.scheme.rules.length }} · {{ v.scheme.budget }} %</p>
            <button type="button" @click="send({kind:'undo'})">{{ tx('Restore previous settings','Obnovit předchozí nastavení') }}</button>
          </details>
          <p v-if="cabinet.clock?.speed !== -4" class="state-negative">{{ tx('The administrator has selected a different speed. Check remaining time.', 'Správce nastavil jiné tempo. Zkontrolujte zbývající čas.') }}</p>
          <p>{{ tx('Response period', 'Lhůta na odpověď') }} · <b>{{ timeLeft(cabinet, addDays(cabinet.today.on, scheme?.responses ?? 138)) }}</b></p>
          <p>{{ tx('Waiting for you', 'Čeká na vás') }} · {{ review.count }} <span v-if="deadlines[0]"> · {{ timeLeft(cabinet, deadlines[0]) }}</span></p>
          <p v-if="urgent.length" class="state-negative">{{ tx('Deadlines or orders expiring within 24 hours', 'Lhůty a pokyny končící do 24 hodin') }} · {{ urgent.length }}</p>
          <p v-else-if="cabinet.clock && !cabinet.clock.paused">{{ tx('No recorded deadline expires within 24 hours. Events and elections continue.', 'Do 24 hodin nevyprší žádná evidovaná lhůta. Události a volby probíhají dál.') }}</p>
          <div v-if="requests.length || letters.length || council.length || proposals.length" class="standing-line">
            <button v-if="council.length" type="button" @click="page = 'session'">{{ label('council') }} · {{ council.length }}</button>
            <button v-if="requests.length" type="button" @click="page = 'build'">{{ tx('Reply to rules', 'Žádosti resortů') }} · {{ requests.length }}</button>
            <button v-if="letters.length || proposals.length" type="button" @click="page = 'letters'">{{ label('letter') }} · {{ letters.length + proposals.length }}</button>
          </div>
          <p v-if="!scheme || scheme.name === 'legacy'">{{ tx('Existing cabinet delegation is in force. Starting a plan replaces its automatic petition handling.', 'Platí dosavadní pověření vlády. První plán nahradí automatické vyřizování žádostí jeho pravidly.') }}</p>
          <label>{{ tx('Choose a preset', 'Předvolba') }}<select v-model="preset"><option v-for="name in presets" :key="name" :value="name">{{ label(name) }}</option></select></label>
          <p>{{ details[preset] }}</p>
          <p v-if="preset === 'vacation' || preset === 'weekend'">{{ tx('Campaign meetings can use 8 points of political capital each. Existing bans and stricter limits stay in force.', 'Každé předvolební jednání může stát 8 bodů politického kapitálu. Výslovné zákazy a přísnější limity zůstávají v platnosti.') }}</p>
          <button type="button" data-testid="apply-preset" @click="send({ kind: 'preset', key: preset })">{{ tx('Replace current rules', 'Nahradit současná pravidla') }}</button>
          <div class="standing-line">
            <select v-model="slot" :aria-label="tx('Template slot', 'Pozice předvolby')"><option v-for="s in ['A','B','C','D']" :key="s">{{ s }}</option></select>
            <button type="button" :disabled="!scheme" @click="send({kind: 'save', key: slot})">{{ label('save') }}</button>
            <button type="button" :disabled="!plan?.templates.some(t => t.name === slot)" @click="send({kind: 'load', key: slot})">{{ label('load') }}</button>
          </div>
          <h4>{{ tx('Safeguards', 'Pojistky') }}</h4>
          <p>{{ tx('No automatic attack, nuclear use, territorial concession, change to the constitution, resignation or withdrawal from alliances.', 'Kabinet sám nevyhlásí útočnou válku, nepoužije jaderné zbraně, nepostoupí území, nezmění ústavu, neodstoupí ani neopustí alianci.') }}</p>
          <label>{{ tx('New personal deadlines', 'Nové lhůty k vyjádření') }}
            <select v-model.number="responses"><option v-for="n in [138,184,276]" :key="n" :value="n">{{ n }} d · {{ timeLeft(cabinet, addDays(cabinet.today.on, n)) }}</option></select>
          </label>
          <button type="button" @click="emit('decide','delegation')">{{ tx('Protected treasury reserve', 'Chráněná rezerva pokladny') }} · {{ cabinet.office.policy.reserve }} %</button>
          <template v-if="scheme">
            <label class="standing-check"><input type="checkbox" :checked="scheme.guard" @change="send({kind:'guard',mode:scheme.guard?'off':'on'})">{{ tx('Switch to defence if attacked and restore policy after peace','Při napadení přejít na obranu a po válce obnovit původní politiku') }}</label>
            <label class="standing-check"><input type="checkbox" :checked="scheme.pauseWorks" @change="send({kind:'hold',mode:scheme.pauseWorks?'off':'on'})">{{ tx('Hold investment during fiscal crises', 'Při rozpočtové krizi odložit investice') }}</label>
            <details>
              <summary>{{ tx('Department limits, % of monthly spending', 'Limity resortů v % měsíčních výdajů') }}</summary>
              <label v-for="m in scheme.ministries" :key="m.area">{{ term(m.area) }}
                <select :value="m.ceiling" @change="send({kind:'ceiling',key:m.area,amount:Number(($event.target as HTMLSelectElement).value)})"><option v-for="n in 11" :key="n" :value="n-1">{{ n-1 }} %</option></select>
              </label>
            </details>
          </template>
          <label>{{ tx('Monthly limit on new discretionary orders (% of spending)', 'Měsíční limit nových výdajových pokynů (% výdajů)') }}
            <input v-model.number="budget" type="number" min="0" max="10">
          </label>
          <button type="button" @click="send({kind: 'limits', days: responses, amount: budget})">{{ tx('Set limits', 'Nastavit limity') }}</button>
        </section>
        <section>
          <h4>{{ tx('Departments', 'Resorty') }}</h4>
          <div v-for="a in cabinet.departments" :key="a" class="standing-line">
            <b>{{ term(a) }}</b>
            <select :aria-label="term(a)" :value="currentMode(a)" @change="switchMode(a, $event)">
              <option v-for="m in modes" :key="m" :value="m">{{ label(m) }}</option>
            </select>
          </div>
          <p>{{ tx('Ask first runs the rule after the deadline if you do not decline. Exceptions above the limit always lapse. Automatic adds standard rules to your own.', 'Při dotazu se pravidlo po lhůtě provede, pokud ho nezamítnete. Výjimky nad limitem vždy vyžadují souhlas. Automatický režim doplní běžná pravidla resortu.') }}</p>
          <button type="button" @click="page = 'build'">{{ tx('Manage rules', 'Spravovat pravidla') }} ({{ rules.length }})</button>
          <h4>{{ tx('Forbidden actions', 'Zakázané kroky') }}</h4>
          <div class="standing-line">
            <select v-model="forbidden" :aria-label="tx('Action', 'Krok')"><option v-for="a in cabinet.standingActions" :key="a.key" :value="a.key">{{ actionLabel(a.key) }}</option></select>
            <button type="button" :disabled="scheme?.forbidden.includes(forbidden)" @click="send({kind: 'forbid', key: forbidden})">{{ tx('Block', 'Zakázat') }}</button>
          </div>
          <div v-for="ban in scheme?.forbidden" :key="ban" class="standing-line">{{ actionLabel(ban) }}<button type="button" @click="send({kind:'permit', key: ban})">{{ tx('Allow', 'Povolit') }}</button></div>
          <template v-if="cabinet.powers.some(p => p.id === 'peace' && !p.obstacle)">
            <h4>{{ label('settlement') }}</h4>
            <p>{{ tx('For negotiated peace. Does not prevent defeat or surrender. A manual war still needs your consent.', 'Pro vyjednaný mír. Nezabrání porážce ani kapitulaci. Při ručním ukončení války je nadále nutný váš souhlas.') }}</p>
            <label>{{ tx('Maximum reparations (% of pre-war GDP)', 'Nejvýše na reparace (% předválečného HDP)') }}
              <input v-model.number="compensation" type="number" min="0" max="25">
            </label>
            <label class="standing-check"><input v-model="observers" type="checkbox">{{ tx('Require observers', 'Vyžadovat pozorovatele') }}</label>
            <div class="standing-line">
              <button type="button" @click="send({kind:'settlement', amount: compensation, mode: observers ? 'observe' : 'limit'})">{{ tx('Set terms', 'Stanovit podmínky') }}</button>
              <button v-if="cabinet.peaceLimits" type="button" @click="send({kind:'settlement', mode:'none'})">{{ tx('Revoke', 'Odvolat') }}</button>
            </div>
          </template>
          <template v-if="cabinet.deputies?.length">
            <h4>{{ label('deputy') }}</h4>
            <p>{{ tx('Only non-spending priorities, strategy and doctrine in automatic departments. The minister keeps their existing powers.', 'Jen bezvýdajové priority, strategie a doktrína v automatickém resortu v mezích funkce ministra.') }}</p>
            <label>{{ tx('Portfolio', 'Funkce') }}<select v-model="deputy"><option value="">—</option><option v-for="s in cabinet.deputies" :key="s.id" :value="s.id">{{ term(s.role) }}</option></select></label>
            <label>{{ tx('Days', 'Dní') }} <input v-model.number="deputyDays" type="number" min="1" max="730"></label>
            <button type="button" @click="send({kind:'deputy', item: deputy || undefined, days: deputyDays})">{{ tx('Confirm', 'Potvrdit') }}</button>
            <small v-if="plan?.deputyUntil">{{ dated(plan.deputyUntil) }}</small>
          </template>
        </section>
      </div>
      <div v-else-if="page === 'build'" class="standing-columns">
        <form @submit.prevent="add">
          <h4>{{ tx('New rule', 'Nové pravidlo') }}</h4>
          <label>{{ label('ministry') }}<select v-model="area"><option v-for="a in cabinet.departments" :key="a" :value="a">{{ term(a) }}</option></select></label>
          <label>{{ tx('When', 'Pokud') }}<select v-model="metric"><option v-for="m in cabinet.indicators" :key="m" :value="m">{{ label(m) }}</option></select></label>
          <div v-if="metric !== 'always'" class="standing-line">
            <select v-model="comparison" :aria-label="tx('Comparison', 'Porovnání')"><option v-for="(symbol, id) in comparisons" :key="id" :value="id">{{ symbol }}</option></select>
            <input v-model.number="threshold" required type="number" min="0" max="100000000" :aria-label="tx('Threshold', 'Hranice')">
          </div>
          <label>{{ tx('Then', 'Provést') }}<select v-model="key"><option v-for="a in actions" :key="a.key" :value="a.key">{{ actionLabel(a.key) }}</option></select></label>
          <label v-if="spec.max">{{ decimal(spec.min) }} – {{ decimal(spec.max) }} {{ key === 'readiness' ? '' : '%' }}
            <select v-if="key === 'intelligence'" v-model.number="amount"><option>10</option><option>25</option></select>
            <input v-else v-model.number="amount" required type="number" :min="spec.min" :max="spec.max">
          </label>
          <label>{{ tx('Additional condition','Další podmínka') }}
            <select v-model="join"><option value="">—</option><option value="and">{{ tx('And','A zároveň') }}</option><option value="or">{{ tx('Or','Nebo') }}</option></select>
          </label>
          <template v-if="join">
            <label>{{ tx('Indicator','Ukazatel') }}<select v-model="additional"><option v-for="m in cabinet.indicators.filter(m => m !== 'always')" :key="m" :value="m">{{ label(m) }}</option></select></label>
            <div class="standing-line"><select v-model="operator" :aria-label="tx('Comparison','Porovnání')"><option v-for="(symbol,id) in comparisons" :key="id" :value="id">{{ symbol }}</option></select><input v-model.number="level" required type="number" min="0" max="100000000" :aria-label="tx('Threshold','Hranice')"></div>
          </template>
          <label>{{ tx('After successful execution of','Po úspěšném provedení') }}
            <select v-model="after"><option value="">—</option><option v-for="r in rules.filter(x => x.id !== defenceId)" :key="r.id" :value="r.id">{{ label(r.key) }} · {{ trigger(r) }}</option></select>
          </label>
          <label v-if="area === 'foreign' && !partner">{{ tx('Countries','Země') }}<select v-model="group"><option value="">—</option><option v-for="(name,id) in groups" :key="id" :value="id">{{ name }}</option></select></label>
          <label v-if="area === 'foreign'">{{ tx('Partner', 'Protistrana') }}
            <select v-model="partner"><option value="">{{ tx('Any applicable offer', 'Kterákoli vhodná nabídka') }}</option><option v-for="p in cabinet.state.diplomacy?.positions" :key="p.country" :value="p.country">{{ place(p.country) }}</option></select>
          </label>
          <label>{{ tx('Priority, 10 first', 'Priorita, 10 je nejvyšší') }}<input v-model.number="priority" required type="number" min="1" max="10"></label>
          <label>{{ tx('Valid days, 0 until revoked', 'Platnost ve dnech, 0 do odvolání') }}<input v-model.number="valid" required type="number" min="0" max="3650"></label>
          <p v-if="currentMode(area) === 'manual' || scheme?.forbidden.includes(key)" class="state-negative">{{ tx('This rule will be inactive. Check the department and blocked actions.', 'Pravidlo zůstane neaktivní. Zkontrolujte režim resortu a zakázané kroky.') }}</p>
          <button type="submit" :disabled="rules.length >= (defenceId ? 33 : 32)">{{ tx('Add rule', 'Přidat pravidlo') }}</button>
        </form>
        <section>
          <h4>{{ tx('Order of execution', 'Pořadí vyřízení') }}</h4>
          <p>{{ tx('Every three days. When orders clash, the highest priority wins. A rule repeats at most once in 30 days.', 'Každé tři dny. Při střetu pokynů rozhoduje priorita. Každé pravidlo se provede nejvýš jednou za 30 dní.') }}</p>
          <article v-for="r in rules" :id="r.id" :key="r.id">
            <small>{{ r.priority }} · {{ trigger(r) }} · {{ label(currentMode(cabinet.standingActions.find(s => s.key === r.key)!.area)) }}</small>
            <b>{{ actionLabel(r.key) }} {{ r.amount || '' }} {{ r.partner ? place(r.partner) : '' }}</b>
            <small v-if="r.after">↳ {{ label(rules.find(x => x.id === r.after)?.key) }}</small>
            <small v-if="r.group">{{ groups[r.group] }}</small>
            <small v-for="warning in problems(r)" :key="warning" class="state-negative">{{ warning }}</small>
            <small v-if="r.asked && r.subject">{{ tx('Subject', 'Předmět') }} · {{ cabinet.proposals?.find(p => p.id === r.subject)?.sender.country ?? cabinet.office.agenda.find(m => m.id === r.subject)?.action ?? r.subject }}</small>
            <strong v-if="scheme?.forbidden.includes(r.key)" class="state-negative">{{ label('forbid') }}</strong>
            <small v-if="r.until">{{ tx('Until', 'Do') }} {{ dated(r.until) }}</small>
            <div v-if="r.asked && scheme" class="standing-line">
              <strong>{{ timeLeft(cabinet, r.replyBy ?? addDays(r.asked, scheme.responses)) }}</strong>
              <button type="button" @click="send({kind:'authorize', item:r.id})">{{ tx('Approve once', 'Jednou povolit') }}</button>
              <button type="button" @click="send({kind:'decline', item:r.id})">{{ tx('Decline', 'Odmítnout') }}</button>
            </div>
            <small v-if="r.id === defenceId">{{ tx('Active while under attack', 'Po dobu napadení') }}</small>
            <button v-else type="button" class="state-text" :disabled="rules.some(x => x.after === r.id)" @click="send({kind:'remove', item:r.id})">{{ tx('Remove', 'Odstranit') }}</button>
          </article>
        </section>
      </div>
      <template v-else-if="page === 'report'">
        <div class="standing-line">
          <h4>{{ tx('Since instructions began', 'Od zavedení pokynů') }} · {{ dated(baseline.on) }}</h4>
          <select v-model="report" :aria-label="tx('Report', 'Hlášení')">
            <option value="today">{{ dated(cabinet.today.on) }}</option><option v-if="plan?.hundred" value="hundred">{{ tx('100 days', '100 dní') }}</option><option v-if="plan?.annual" value="annual">{{ tx('Annual', 'Výroční') }}</option>
          </select>
        </div>
        <div class="standing-metrics">
          <div v-for="k in indicators" :key="k"><small>{{ label(k) }}</small><b>{{ measure(k, total[k]) }}</b> {{ measure(k, total[k] - baseline[k], true) }}</div>
        </div>
        <div class="standing-line">
          <h4>{{ tx('Cabinet record', 'Záznam činnosti') }}</h4>
          <select v-model="logFilter" :aria-label="tx('Filter', 'Filtr')"><option value="">{{ tx('All', 'Vše') }}</option><option v-for="r in new Set(plan?.log.map(e => e.result))" :key="r" :value="r">{{ label(r) }}</option></select>
        </div>
        <article v-for="(entry, i) in log" :key="i">
          <small>{{ dated(entry.on) }} · {{ label(entry.reason) }}</small>
          <b>{{ label(entry.key) }} · {{ label(entry.result) }}</b>
          <span v-if="entry.reason === 'accord' && entry.subject">{{ place(entry.subject) }}</span>
          <span v-if="entry.observed != null && entry.reason !== 'measure'">{{ label(entry.metric) }} {{ decimal(entry.observed) }}</span>
          <span v-if="entry.reason === 'measure' && entry.observed">{{ decimal(entry.observed) }} {{ cabinet.currency }}</span>
          <span v-if="entry.motion && cabinet.office.minutes.some(n => n.motionId === entry.motion)"> → {{ term([...cabinet.office.minutes].reverse().find(n => n.motionId === entry.motion)?.result) }}</span>
        </article>
      </template>
      <CabinetSession v-else :cabinet="cabinet" :page="page" @submit="send" @decide="(action, context) => emit('decide', action, context)" @locate="emit('locate', $event)" />
    </fieldset>
  </div>
</template>
