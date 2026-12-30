<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import CouncilAgenda from './CouncilAgenda.vue'
import AccordDesk from './AccordDesk.vue'
import { dated, decimal, place, tx } from './catalog'
import { term, topic } from './actions'
import { addDays, label, timeLeft } from './standing'
import type { Cabinet, InstructionEdit } from './model'

const props = defineProps<{ cabinet: Cabinet; page: string }>()
const emit = defineEmits<{ submit: [value: InstructionEdit]; decide: [id: string, context?: string]; locate: [id: string] }>()
const office = computed(() => props.cabinet.office)
const records = computed(() => office.value.continuity)
const interest = ref('')
const programme = ref('relief')
const packages = computed(() => [
  { id: 'relief', name: tx('Supply emergency', 'Výpadky zásobování'), steps: [
    ['emergency', props.cabinet.today.power < props.cabinet.today.food ? 'power' : 'food'],
    ['budget','Emergency'], ['rationing',''], ['strategy',''],
  ] },
  { id: 'industry', name: tx('Investment incentives', 'Podpora investic'), steps: [
    ['levy','company'], ['budget','Research'], ['plan',''], ['audit',''],
  ] },
  { id: 'welfare', name: tx('Pension and social reform', 'Důchodová a sociální reforma'), steps: [
    ['levy','pensionIndex'], ['levy','social'], ['budget','Benefits'], ['pledge','approval'],
  ] },
  { id: 'defence', name: tx('Defensive preparations', 'Příprava obrany'), steps: [
    ['intelligence',''], ['doctrine',''], ['mobilization',''], ['budget','Defence'], ['procurement',''],
  ] },
  { id: 'repair', name: tx('Return to peace', 'Návrat k míru'), steps: [
    ['peace',props.cabinet.wars[0]?.id ?? ''], ['mobilization',''], ['budget','Construction'], ['plan',''],
  ] },
])
const steps = computed(() => packages.value.find(p => p.id === programme.value)!.steps.map(([action, goal]) => {
  const match = (n: { action: string; option?: string | null; target?: string | null }) =>
    n.action === action && (!goal || n.option === goal || n.target === goal)
  const pending = office.value.agenda.find(match)
  const note = [...office.value.minutes].reverse().find(match)
  const power = props.cabinet.powers.find(a => a.id === action)
  return { action: action!, goal, pending, note, power }
}))
const bill = ref('')
const partner = ref('')
const change = ref(1)
const project = ref('grid')
const region = ref('')
const days = ref(365)
const source = ref('Administration')
const share = ref(2)
const letter = ref('')
const recipient = ref('')
const subject = ref('note')
const secret = ref(false)
const proposal = computed(() => props.cabinet.projects.find(p => p.key === project.value)!)
const bills = computed(() => office.value.agenda.filter(m => m.stage === 'filed' && ['tax','budget','levy','plan'].includes(m.action)))
const selected = computed(() => bills.value.find(b => b.id === bill.value))
const groups = computed(() => office.value.interests)
const bloc = ref('')
const funding = ref('cash')
const rescue = ref(1)
const metric = ref('power')
const chapter = ref('Healthcare')
const topics = ['note','energy','investment','aid','summit','mediation','protest','alliance','ultimatum']
const transitionParty = ref('')
const transition = computed(() => [...records.value?.assignments ?? []].reverse().find(a => a.key === 'handover'))
const windowEnd = computed(() => transition.value && addDays(transition.value.review, records.value?.scheme.responses ?? 138))
const costs: Record<string, number> = { handover: 8, recapitalize: 7, analysis: 3, speech: 5, hearing: 3, referendum: 12, election: 15, inquiry: 6,
  campaignFocus: 8, purge: 16, concessions: 8, liberalize: 8, privileges: 8, fast: 8, negotiate: 6, amend: 3, confidence: 10 }
const sessions = computed(() => {
  const c = props.cabinet
  const suggestions: { action: string; reason: string; alternative: string }[] = []
  if (c.today.food < .9 || c.today.power < .85)
    suggestions.push({ action:'emergency', reason: tx('Supply shortages', 'Výpadky zásobování'), alternative:'rationing' })
  if (c.today.fronts > 0) suggestions.push({ action:'mobilization', reason: tx('Active fighting', 'Probíhající boje'), alternative:'peace' })
  if (c.today.approval < 40) suggestions.push({ action:'minister', reason: tx('Low support', 'Nízká podpora'), alternative:'coalition' })
  if (c.today.cash < 0 || (c.balance?.debtRatio ?? 0) > .9)
    suggestions.push({ action:'budget', reason: tx('Public finances', 'Napětí ve veřejných financích'), alternative:'levy' })
  if ((c.corruption ?? 0) > 60 || c.office.procurementCases)
    suggestions.push({ action:'audit', reason: tx('Procurement risk', 'Riziko při zadávání zakázek'), alternative:'minister' })
  return suggestions
})
const available = (action: string) => props.cabinet.powers.some(p => p.id === action && !p.obstacle)
const ready = (key: string) => office.value.leader.capital >= costs[key]! && !records.value?.assignments.some(x => !x.status && x.key === key)
const session = (key: string, target?: string, item?: string) =>
  emit('submit', { kind:'session', key, partner: target, item, amount: key === 'amend' ? change.value : 0 })
watch(() => groups.value[0]?.id, v => { interest.value = v ?? '' }, { immediate: true })
watch(() => props.cabinet.blocs?.[0]?.name, v => { bloc.value = v ?? '' }, { immediate: true })
watch(() => bills.value[0]?.id, v => { bill.value = v ?? '' }, { immediate: true })
watch(() => selected.value?.id, () => { change.value = selected.value?.value ?? 1 }, { immediate: true })
watch(project, () => { region.value = ''; if (proposal.value.chapter === source.value) source.value = project.value === 'civilService' ? 'Defence' : 'Administration' })
</script>

<template>
  <AccordDesk v-if="page === 'letters'" :cabinet="cabinet" @submit="emit('submit', $event)" />
  <CouncilAgenda v-else :key="page" :cabinet="cabinet" :politics="page === 'session'" @submit="emit('submit', $event)" @locate="emit('locate',$event)" />
  <div v-if="page === 'session'" class="standing-columns">
    <section>
      <h4>{{ tx('Cabinet meeting', 'Jednání vlády') }}</h4>
      <p>{{ tx('Political capital', 'Politický kapitál') }} · <b>{{ office.leader.capital }}</b></p>
      <article v-for="s in sessions" :key="s.action">
        <b>{{ s.reason }}</b>
        <div class="standing-line">
          <button v-for="a in [s.action, s.alternative]" :key="a" type="button" :disabled="!available(a)" @click="emit('decide', a)">{{ topic(a) }}</button>
        </div>
      </article>
      <label>{{ tx('Report in 10 days', 'Rozbor za 10 dní') }}
        <select v-model="metric"><option v-for="m in ['power','food','approval','debt','cash','corruption','loyalty','stability','fronts']" :key="m" :value="m">{{ label(m) }}</option></select>
      </label>
      <button type="button" :disabled="!ready('analysis')" @click="session('analysis', metric)">{{ label('analysis') }} · 3</button>
      <template v-if="groups.length">
        <h4>{{ tx('Public debate', 'Veřejná debata') }}</h4>
        <label>{{ tx('Group and trust', 'Skupina a důvěra') }}
          <select v-model="interest"><option v-for="g in groups" :key="g.id" :value="g.id">{{ term(g.id) }} · {{ decimal(g.trust) }}</option></select>
        </label>
        <p>{{ tx('An address can backfire when trust is low.', 'Při nízké důvěře může projev vyvolat odpor.') }}</p>
        <div class="standing-line">
          <button v-for="a in ['hearing','speech', ...(office.party && cabinet.poll ? ['campaignFocus'] : [])]" :key="a" type="button" :disabled="!ready(a)" @click="session(a, interest)">{{ label(a) }} · {{ costs[a] }}</button>
        </div>
      </template>
      <template v-if="cabinet.blocs?.length">
        <h4>{{ tx('Balance of power', 'Rozložení moci') }}</h4>
        <label>{{ tx('Group and loyalty', 'Skupina a loajalita') }}
          <select v-model="bloc"><option v-for="g in cabinet.blocs" :key="g.name" :value="g.name">{{ term(g.name) }} · {{ decimal(g.loyalty) }}</option></select>
        </label>
        <p v-if="cabinet.blocs.some(g => g.influence > 25 && g.ambition > g.loyalty && g.loyalty < 40)" class="state-negative">
          {{ tx('Low loyalty in an influential group. Internal opposition is possible.', 'Nízká loajalita vlivné skupiny. Hrozí odpor uvnitř režimu.') }}
        </p>
        <div class="standing-line">
          <button v-for="a in ['concessions','liberalize', ...(cabinet.state.charter.chambers === 0 ? ['privileges','purge'] : [])]" :key="a" type="button" :disabled="!ready(a)" @click="session(a, bloc)">{{ label(a) }} · {{ costs[a] }}</button>
        </div>
      </template>
    </section>
    <section>
      <h4>{{ tx('Policy packages', 'Balíčky opatření') }}</h4>
      <select v-model="programme" :aria-label="tx('Policy package', 'Balíček opatření')"><option v-for="p in packages" :key="p.id" :value="p.id">{{ p.name }}</option></select>
      <p>{{ tx('Each measure requires separate approval. Dates refer to the current proposal or the last recorded decision.', 'Každý krok vyžaduje samostatné schválení. Datum patří otevřenému návrhu nebo poslednímu zaznamenanému rozhodnutí.') }}</p>
      <article v-for="s in steps" :key="s.action + s.goal">
        <button type="button" class="state-text" :disabled="!s.power" @click="emit('decide', s.action, s.goal)">
          {{ topic(s.action) }} <template v-if="s.goal && s.action !== 'peace'">· {{ term(s.goal) }}</template> →
        </button>
        <small v-if="s.pending">{{ term(s.pending.stage) }} · {{ dated(s.pending.review) }}</small>
        <small v-else-if="s.note">{{ term(s.note.result) }} · {{ dated(s.note.on) }}</small>
        <small v-else-if="!s.power">{{ tx('Outside this mandate', 'Mimo pravomoc vlády') }}</small>
      </article>
      <template v-if="available('resign') && cabinet.people.parties?.some(p => p.eligible) && !cabinet.model.crown">
        <h4>{{ label('handover') }}</h4>
        <p>{{ tx('An agreement supports a peaceful transition. Resignation always requires a separate decision.',
                 'Dohoda usnadní předání moci. O demisi vždy rozhodnete samostatně.') }}</p>
        <template v-if="transition && windowEnd && windowEnd > cabinet.today.on">
          <p>{{ cabinet.people.parties?.find(p => p.id === transition?.target)?.name }} · {{ transition.status ? label(transition.status) : dated(transition.review) }}</p>
          <button v-if="transition.status === 'agreed'" type="button" class="state-text" @click="emit('decide','resign')">
            {{ topic('resign') }} · {{ timeLeft(cabinet, windowEnd) }} →
          </button>
        </template>
        <template v-else>
          <label>{{ tx('Opposition party', 'Opoziční strana') }}
            <select v-model="transitionParty"><option value="">—</option>
              <option v-for="p in cabinet.people.parties.filter(p => p.eligible)" :key="p.id" :value="p.id">{{ p.name }}</option>
            </select>
          </label>
          <button type="button" :disabled="!transitionParty || !ready('handover')" @click="session('handover',transitionParty)">{{ tx('Open talks', 'Zahájit jednání') }} · 8</button>
        </template>
      </template>
      <h4>{{ tx('Legislative agenda', 'Legislativní program') }}</h4>
      <p v-if="!bills.length">{{ tx('Filed tax and budget bills can be amended here before a vote.', 'Před hlasováním zde můžete upravit podané daňové a rozpočtové návrhy.') }}</p>
      <template v-else>
        <select v-model="bill" :aria-label="tx('Bill', 'Zákon')"><option v-for="b in bills" :key="b.id" :value="b.id">{{ topic(b.action) }} · {{ dated(b.review) }}</option></select>
        <template v-if="selected">
          <div v-if="selected.action !== 'plan'" class="standing-line">
            <input v-model.number="change" type="number" :aria-label="tx('New value', 'Nová hodnota')" min="0" max="100">
            <button type="button" :disabled="!ready('amend') || change === selected.value" @click="session('amend', undefined, bill)">{{ label('amend') }} · 3</button>
          </div>
          <button type="button" :disabled="!ready('fast')" @click="session('fast', undefined, bill)">{{ label('fast') }} · 8</button>
          <template v-if="selected.authority === 'chamber'">
            <label>{{ tx('Partner', 'Partner') }}<select v-model="partner"><option value="">—</option><option v-for="p in cabinet.people.parties?.filter(p => p.id !== office.party)" :key="p.id" :value="p.id">{{ p.name }} · {{ p.seats }}</option></select></label>
            <button type="button" :disabled="!partner || !ready('negotiate')" @click="session('negotiate', partner, bill)">{{ label('negotiate') }} · 6</button>
            <p>{{ tx('Tying a vote to confidence risks a caretaker government if the bill fails.', 'Pokud spojíte hlasování s důvěrou, po zamítnutí může vláda přejít do demise.') }}</p>
            <button type="button" :disabled="!ready('confidence')" @click="session('confidence', undefined, bill)">{{ label('confidence') }} · 10</button>
          </template>
        </template>
      </template>
      <template v-if="cabinet.people.seats">
        <label>{{ tx('Proposed spending priority', 'Navrhovaná priorita výdajů') }}
          <select v-model="chapter"><option v-for="c in ['Healthcare','Education','Benefits','Defence','Economy','Maintenance']" :key="c" :value="c">{{ term(c) }}</option></select>
        </label>
        <div class="standing-line">
          <button v-if="cabinet.briefing?.referendum" type="button" :disabled="!ready('referendum')" @click="session('referendum', chapter)">{{ label('referendum') }} · 12</button>
          <button type="button" :disabled="!ready('inquiry')" @click="session('inquiry')">{{ label('inquiry') }} · 6</button>
          <button v-if="cabinet.poll && cabinet.briefing?.dissolution" type="button" :disabled="!ready('election')" @click="session('election')">{{ label('election') }} · 15</button>
        </div>
      </template>
    </section>
  </div>
  <div v-else-if="page === 'projects'" class="standing-columns">
    <form @submit.prevent="emit('submit', {kind:'project', key:project, area:source, days, amount:share, partner:region || undefined})">
      <h4>{{ tx('Investment proposal', 'Investiční návrh') }}</h4>
      <label>{{ label('project') }}<select v-model="project"><option v-for="p in cabinet.projects" :key="p.key" :value="p.key">{{ label(p.key) }}</option></select></label>
      <label>{{ tx('Transfer from', 'Převést z kapitoly') }}
        <select v-model="source"><option v-for="c in ['Administration','Economy','Construction','Defence','Benefits','Maintenance'].filter(c => c !== proposal.chapter)" :key="c" :value="c">{{ term(c) }}</option></select>
      </label>
      <label>{{ tx('Share of original chapter (%)', 'Podíl původní kapitoly (%)') }} <input v-model.number="share" type="number" min="1" max="10" required></label>
      <label>{{ tx('Review after', 'Vyhodnotit za') }}<select v-model.number="days"><option v-for="d in [180,365,730,1825]" :key="d" :value="d">{{ d }} d</option></select></label>
      <label v-if="['services','power','jobs','output'].includes(proposal.metric)">{{ tx('Monitor region', 'Sledovat region') }}
        <select v-model="region"><option value="">{{ tx('Whole country', 'Celá země') }}</option><option v-for="d in cabinet.frontier?.districts.filter(d => d.administrator === cabinet.state.id)" :key="d.region" :value="d.region">{{ place(d.region) }}</option></select>
      </label>
      <button type="submit" :disabled="!available('budget')">{{ tx('Submit transfer', 'Předložit přesun výdajů') }}</button>
    </form>
    <section>
      <h4>{{ term(source) }} → {{ term(proposal.chapter) }}</h4>
      <template v-if="cabinet.bankShortfall">
        <h4>{{ label('recapitalize') }}</h4>
        <p>{{ tx('The bank lacks capital. A one-month rescue needs budget approval and draws only the outstanding shortfall.', 'Bankám chybí kapitál. Pomoc na jednu měsíční uzávěrku vyžaduje rozpočtový souhlas. Čerpá se jen nezbytná částka.') }}</p>
        <label>{{ tx('Maximum (% of monthly GDP)', 'Strop (% měsíčního HDP)') }}
          <input v-model.number="rescue" type="number" min="1" max="5">
        </label>
        <label>{{ tx('Funding', 'Financování') }}
          <select v-model="funding"><option v-for="k in ['cash','bonds','mixed']" :key="k" :value="k">{{ label(k === 'cash' ? 'cashOnly' : k) }}</option></select>
        </label>
        <button type="button" :disabled="!ready('recapitalize') || !available('budget')" @click="emit('submit', {kind:'session', key:'recapitalize', mode:funding, amount:rescue})">{{ label('recapitalize') }} · 7</button>
      </template>
      <p>{{ tx('A one-off budget transfer subject to normal approval. The review tracks the indicator in the selected area. The transfer applies nationwide.', 'Jednorázový přesun v rozpočtu podléhá běžnému schvalování. Sleduje se vývoj ukazatele ve vybrané oblasti. Přesun platí pro celou zemi.') }}</p>
      <b>{{ label(proposal.metric) }}</b>
      <div v-if="project === 'pensions'" class="standing-line">
        <button type="button" :disabled="!available('levy')" @click="emit('decide', 'levy', 'pensionIndex')">{{ tx('Review pension indexation', 'Upravit valorizaci důchodů') }}</button>
      </div>
      <button v-if="region" type="button" class="state-text" @click="emit('locate', region)">{{ place(region) }}</button>
      <p>{{ tx('For multi-year commitments with a target and earmarked funding use the government programme.', 'Pro víceleté závazky s cílem a vyčleněným financováním použijte program vlády.') }}</p>
      <button type="button" :disabled="!available('plan')" @click="emit('decide', 'plan')">{{ topic('plan') }}</button>
    </section>
  </div>
  <div v-else-if="page === 'letters'" class="standing-columns">
    <form @submit.prevent="emit('submit', {kind:'letter', key:subject, partner:recipient, message:letter, mode:secret ? 'secret' : undefined})">
      <h4>{{ tx('Government correspondence', 'Vládní korespondence') }}</h4>
      <p>{{ tx('Requires an embassy and another player government. A reply is non-binding. Agreements still require ratification.', 'Vyžaduje ambasádu a další hráčskou vládu. Odpověď je nezávazná. Smlouvy nadále vyžadují ratifikaci.') }}</p>
      <label>{{ tx('Recipient', 'Příjemce') }}<select v-model="recipient" required><option value="">—</option><option v-for="p in cabinet.counterparts" :key="p" :value="p">{{ place(p) }}</option></select></label>
      <label>{{ tx('Subject', 'Předmět') }}<select v-model="subject"><option v-for="s in topics" :key="s" :value="s">{{ label(s) }}</option></select></label>
      <label>{{ tx('Letter', 'Zpráva') }}<textarea v-model.trim="letter" rows="5" required maxlength="500" /></label>
      <label class="standing-check"><input v-model="secret" type="checkbox">{{ tx('Mark confidential', 'Označit jako důvěrné') }}</label>
      <button type="submit" :disabled="!recipient || !letter">{{ tx('Send letter', 'Odeslat zprávu') }}</button>
    </form>
    <section>
      <h4>{{ tx('Correspondence', 'Korespondence') }}</h4>
      <article v-for="n in [...records?.letters ?? []].reverse()" :id="n.id" :key="n.id">
        <small>{{ dated(n.on) }} · {{ place(n.sender) }} → {{ place(n.recipient) }}</small>
        <b>{{ label(n.topic) }} {{ n.confidential ? tx('· Confidential', '· Důvěrné') : '' }}</b>
        <p>{{ n.body }}</p><small>{{ n.reply ? label(n.reply) : timeLeft(cabinet, n.expires) }}</small>
        <div v-if="!n.reply && n.recipient === cabinet.state.id" class="standing-line">
          <button v-for="mode in ['accept','counter','decline']" :key="mode" type="button" @click="emit('submit', {kind:'reply', item:n.id, mode})">{{ term(mode) }}</button>
        </div>
      </article>
    </section>
  </div>
  <section v-if="page === 'projects' && records?.outcomes?.length">
    <h4>{{ tx('Annual review', 'Roční vyhodnocení') }}</h4>
    <article v-for="(r,i) in records.outcomes" :key="i">
      <b>{{ label(r.key) }} · {{ dated(r.on) }}</b>
      <span>{{ decimal(r.initial) }} → {{ r.closing != null ? decimal(r.closing) : dated(r.due) }}</span>
      <small v-if="r.nextService">{{ label('maintenance') }} · {{ decimal(r.annualService) }} {{ cabinet.currency }} · {{ dated(r.nextService) }}</small>
    </article>
  </section>
  <section v-if="page !== 'letters' && records?.assignments.length">
    <h4>{{ tx('Recent business', 'Poslední jednání') }}</h4>
    <article v-for="x in [...records.assignments].reverse().slice(0,12)" :key="x.id">
      <b>{{ label(x.key) }} · {{ x.status ? label(x.status) : dated(x.review) }}</b>
      <small v-if="!x.status">{{ timeLeft(cabinet, x.review) }}</small>
      <small v-if="x.stages > 1">{{ x.completed }} / {{ x.stages }} · {{ label(x.hold) }} <progress :value="x.completed" :max="x.stages" /></small>
      <small v-if="x.paid > 0">{{ decimal(x.paid) }} {{ cabinet.currency }}</small>
    </article>
  </section>
</template>
