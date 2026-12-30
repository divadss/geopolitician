<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { dated, decimal, place, tx } from './catalog'
import { label, timeLeft } from './standing'
import type { Cabinet, CabinetAccord, InstructionEdit } from './model'

const props = defineProps<{ cabinet: Cabinet }>()
const emit = defineEmits<{ submit: [value: InstructionEdit] }>()
const plan = computed(() => props.cabinet.office.continuity)
const topic = ref('investment')
const peer = ref('')
const third = ref('')
const duration = ref(6)
const minimum = ref(75)
const penalty = ref(5)
const arbitration = ref(true)
const link = ref('')
const clauses:Record<string,string[]> = { tradeBloc:['goods','mobility'], defenceBloc:['closed','open'], liftSanctions:['peace','relations'], package:['equal','production','relief'] }
const clause = ref('')
const bloc = computed(() => ['tradeBloc','defenceBloc'].includes(topic.value))
const supply = computed(() => ['energy','oil','gas','electricity'].includes(topic.value))
const routes = computed(() => props.cabinet.frontier?.crossings?.filter(c=>c.country===peer.value && !c.obstacle) ?? [])
watch(topic, k => { clause.value = clauses[k]?.[0] ?? ''; link.value = ''; secret.value=false
  if(k==='protection' && duration.value===1) duration.value=6
})
const amount = ref(2)
const secret = ref(false)
const counters = ref<Record<string, number>>({})
const split = ref<Record<string, string>>({})
const minima = ref<Record<string, number>>({})
function counterTerms(a: CabinetAccord) {
  if (a.kind === 'package' && split.value[a.id]) return { ...a.terms, clause: split.value[a.id] }
  if (a.volume && minima.value[a.id] != null) return { ...a.terms, minimum: minima.value[a.id] }
  return undefined
}
function changed(a: CabinetAccord) {
  const terms = counterTerms(a)
  return (counters.value[a.id] ?? a.scale) !== a.scale ||
    (terms?.clause ?? a.terms?.clause ?? 'equal') !== (a.terms?.clause ?? 'equal') ||
    (terms?.minimum ?? a.terms?.minimum ?? 0) !== (a.terms?.minimum ?? 0)
}
const cancelId = ref('')
const choices = computed(() => props.cabinet.choices)
const participants = computed(() => choices.value?.partners ?? [])
const partners = computed(() => (topic.value === 'energy' ? choices.value?.suppliers ?? [] :
  topic.value === 'liftSanctions' ? choices.value?.restricted ?? [] :
    topic.value === 'corridor' ? participants.value.filter(p=>props.cabinet.frontier?.crossings?.some(c=>!c.obstacle && c.country===p)) :
      choices.value?.energy?.[topic.value] ?? participants.value)
  .filter(id => !plan.value?.accords?.some(a => [a.from,a.to].includes(id) && active(a))))
const others = computed(() => participants.value.filter(p => p !== peer.value && !props.cabinet.counterparts?.includes(p)))
const nonfinancial = ['summit','mediation','protest','ultimatum','tradeBloc','defenceBloc','liftSanctions']
const pay = computed(() => !nonfinancial.includes(topic.value))
const extra = computed(() => bloc.value || ['summit','mediation'].includes(topic.value))
const accords = computed(() => [...plan.value?.accords ?? []].reverse().sort((a,b) => Number(active(b)) - Number(active(a))))
function active(a: CabinetAccord) { return ['pending','ratifying','active'].includes(a.status) }
function send() {
  emit('submit', { kind:'accord', key:topic.value, partner:peer.value,
    mode:pay.value && secret.value ? 'secret' : undefined, amount:pay.value ? amount.value : 1,
    days:pay.value ? duration.value : 1, area:extra.value && !bloc.value ? third.value : undefined,
    terms: { member:bloc.value ? third.value : undefined, clause:clause.value || undefined,
      arbitration:pay.value && arbitration.value, penalty:pay.value ? penalty.value : 0, minimum:supply.value ? minimum.value : 0,
      region:topic.value==='corridor' ? routes.value[Number(link.value)]?.to : undefined,
      across:topic.value==='corridor' ? routes.value[Number(link.value)]?.from : undefined } })
}
function reply(a: CabinetAccord, mode: string) {
  emit('submit', { kind:'answer', mode, item:a.id, amount:mode === 'counter' ? counters.value[a.id] ?? a.scale : undefined,
    terms: mode === 'counter' ? counterTerms(a) : undefined })
}
watch(partners, all => { if (!all.includes(peer.value)) peer.value = '' })
watch(others, all => { if (!all.includes(third.value)) third.value = '' })
</script>

<template>
  <div class="standing-columns council-order">
    <form @submit.prevent="send">
      <h4>{{ tx('Offer an agreement', 'Navrhnout dohodu') }}</h4>
      <label>{{ tx('Subject', 'Předmět') }}
        <select v-model="topic">
          <option
            v-for="k in ['investment','package','aid','requestAid','defenceAid','energy','oil','gas','electricity','corridor','protection',...nonfinancial]"
            :key="k" :value="k" :disabled="k === 'energy' && !choices?.suppliers.length"
          >{{ label(k) }}</option>
        </select>
      </label>
      <label>{{ tx('Partner', 'Protistrana') }}
        <select v-model="peer" required><option value="">—</option><option v-for="p in partners" :key="p" :value="p">{{ place(p) }}</option></select>
      </label>
      <label v-if="extra">{{ tx('Third government', 'Třetí vláda') }}
        <select v-model="third" required><option value="">—</option><option v-for="p in others" :key="p" :value="p">{{ place(p) }}</option></select>
      </label>
      <label v-if="clauses[topic]">{{ tx('Terms','Podmínky') }}
        <select v-model="clause" required><option v-for="k in clauses[topic]" :key="k" :value="k">{{ label(k==='relief'?'reliefShare':k) }}</option></select>
      </label>
      <label v-if="topic==='corridor'">{{ tx('Border crossing','Hraniční přechod') }}
        <select v-model="link" required><option value="">—</option><option v-for="(r,i) in routes" :key="i" :value="String(i)">{{ place(r.from) }} ↔ {{ place(r.to) }}</option></select>
      </label>
      <p v-if="bloc">{{ tx('All three governments must ratify. The third government must be autonomous.', 'Souhlasit musí všechny tři vlády. Třetí vládu vybírejte mezi státy bez hráče.') }}</p>
      <template v-if="pay">
        <label v-if="supply">{{ tx('Minimum delivery, % of initial volume','Minimální odběr v % výchozí dodávky') }}<input v-model.number="minimum" required type="number" min="0" max="100"></label>
        <label>{{ tx('Breach penalty, % of one instalment','Pokuta za porušení v % jedné splátky') }}<input v-model.number="penalty" required type="number" min="0" max="25"></label>
        <label><input v-model="arbitration" type="checkbox">{{ tx('Arbitration for shared responsibility','Arbitráž při spoluzavinění') }}</label>
        <p>{{ tx('The monthly output of the smaller economy at signature fixes the instalment. Each treasury retains its protected reserves.',
                 'Výši splátky určí měsíční produkt menší ekonomiky při podpisu. Chráněná rezerva obou vlád zůstává zachována.') }}</p>
        <p v-if="topic === 'investment' || topic === 'package'">{{ topic === 'investment'
          ? tx('Both sides contribute equally to industrial investment in the partner country.', 'Obě strany přispívají stejnou částkou na investici do průmyslu v partnerské zemi.')
          : tx('The partner matches the investment share. The balance is a grant.', 'Partner dorovná investiční část převodu. Zbytek je přímá pomoc.') }}</p>
        <p v-else-if="supply">{{ tx('The premium follows metered imports, up to the agreed volume.', 'Prémie odpovídá skutečnému dovozu do výše sjednaného objemu.') }}</p>
        <p v-else-if="topic === 'protection'">{{ tx('The partner provides a defence guarantee while payments are in force.', 'Po dobu plateb poskytuje protistrana obrannou záruku.') }}</p>
        <p v-else-if="topic === 'corridor'">{{ tx('Joint investment upgrades road and rail on both sides of the border.', 'Společná investice do silnic a železnic na obou stranách hranice.') }}</p>
        <p v-else-if="topic === 'defenceAid'">{{ tx('Paid to the partner treasury only during a war.', 'Výplata státní pokladně partnera jen po dobu války.') }}</p>
        <p v-else>{{ tx('Relief stops when the supply, fiscal or military emergency ends.', 'Pomoc končí s odezněním zásobovací, rozpočtové či vojenské krize.') }}</p>
        <div class="standing-columns">
          <label>{{ tx('Instalment (‰)', 'Splátka (‰)') }}<input v-model.number="amount" type="number" min="1" max="10" required></label>
          <label>{{ tx('Instalments', 'Počet splátek') }}<select v-model="duration"><option v-for="m in topic==='protection' ? [6,12,36] : [1,6,12,36]" :key="m" :value="m">{{ m }}</option></select></label>
        </div>
        <label v-if="topic!=='protection'" class="standing-check"><input v-model="secret" type="checkbox">{{ tx('Confidential, with risk of disclosure', 'Utajit s rizikem prozrazení') }}</label>
      </template>
      <p v-else-if="topic === 'ultimatum'">{{ tx('Refusal or silence worsens relations. This cannot start a war.', 'Odmítnutí i mlčení zhorší vztahy. Ultimátum samo nevyhlásí válku.') }}</p>
      <p v-else-if="topic === 'mediation'">{{ tx('Select two belligerents to offer mediation.', 'Vyberte dvě válčící strany, kterým nabídnete zprostředkování míru.') }}</p>
      <button type="submit" :disabled="!peer || (extra && !third)">{{ tx('Submit', 'Předložit') }}</button>
    </form>
    <section>
      <h4>{{ tx('Negotiations and deliveries', 'Vyjednávání a plnění') }}</h4>
      <label class="standing-check"><input
                                      type="checkbox" :checked="plan?.receiveRelief"
                                      @change="emit('submit', { kind:'reliefPolicy', mode: plan?.receiveRelief ? 'off' : 'on' })"
                                    >
        {{ tx('Accept public crisis aid in automatic foreign affairs mode', 'V automatickém režimu diplomacie přijímat veřejnou krizovou pomoc') }}</label>
      <details v-if="cabinet.reliability?.length">
        <summary>{{ tx('Diplomatic reliability','Diplomatická spolehlivost') }}</summary>
        <p v-for="(entry,i) in cabinet.reliability" :key="i">{{ dated(entry.on) }} · {{ place(entry.peer) }} · {{ label(entry.kind) }} · {{ label(entry.outcome) }} · {{ entry.change }}</p>
      </details>
      <p v-if="!accords.length">{{ tx('No agreements yet.', 'Zatím žádné dohody.') }}</p>
      <article v-for="a in accords" :id="a.id" :key="a.id">
        <b>{{ label(a.kind) }} · {{ label(a.status) }}</b>
        <p>{{ place(a.from) }} → {{ place(a.to) }} <span v-if="a.third">· {{ place(a.third) }}</span>
          <span v-if="a.secret"> · {{ tx('Confidential', 'Utajeno') }}</span></p>
        <p v-if="!nonfinancial.includes(a.kind)">{{ a.scale }} ‰ · {{ a.delivered }}/{{ a.months }} · {{ decimal(a.paidUsd) }} mil. USD
          <span v-if="a.missed"> · {{ tx('Missed', 'Vynecháno') }} {{ a.missed }}</span></p>
        <p v-if="a.terms?.member">{{ place(a.terms.member) }} · {{ label(a.terms.clause) }}</p>
        <p v-if="a.region">{{ place(a.region) }} <span v-if="a.terms?.across">↔ {{ place(a.terms.across) }}</span></p>
        <p v-if="a.terms?.clause && !a.terms.member">{{ label(a.terms.clause==='relief'?'reliefShare':a.terms.clause) }}</p>
        <p v-if="a.volume">{{ tx('Delivered','Dodáno') }} · {{ decimal(a.supplied) }} · {{ tx('Monthly minimum','Měsíční minimum') }} {{ decimal(a.volume*(a.terms?.minimum ?? 0)/100) }}</p>
        <p v-if="a.terms?.penalty">{{ tx('Penalty','Pokuta') }} {{ a.terms.penalty }} % · {{ decimal(a.penaltyPaid) }} mil. USD <span v-if="a.terms.arbitration">· {{ label('arbitration') }}</span></p>
        <p v-if="a.fault">{{ tx('Responsibility','Odpovědnost') }} · {{ a.fault==='both'?tx('Both parties','Obě strany'):place(a.fault) }}</p>
        <small v-if="active(a)">{{ dated(a.due) }} · {{ timeLeft(cabinet,a.due) }}</small>
        <div v-if="a.status === 'active' || a.status === 'pending' && a.proposer === cabinet.state.id" class="council-buttons">
          <button v-if="a.status === 'pending'" type="button" class="state-text" @click="reply(a,'withdraw')">{{ tx('Withdraw offer', 'Stáhnout návrh') }}</button>
          <button v-else-if="cancelId !== a.id" type="button" class="state-text" @click="cancelId = a.id">{{ tx('End agreement', 'Ukončit dohodu') }}</button>
          <template v-else>
            <p>{{ tx('Breaking a commitment damages relations and your standing.', 'Porušení závazku zhorší vztahy i vaši autoritu.') }}</p>
            <button type="button" @click="reply(a,'withdraw')">{{ tx('Confirm withdrawal', 'Potvrdit odstoupení') }}</button>
            <button type="button" @click="cancelId = ''">{{ tx('Back', 'Zpět') }}</button>
          </template>
        </div>
        <template v-if="a.status === 'pending' && a.proposer !== cabinet.state.id">
          <div class="council-buttons">
            <button type="button" @click="reply(a,'accept')">{{ tx('Submit for ratification', 'Předat k ratifikaci') }}</button>
            <button type="button" @click="reply(a,'decline')">{{ tx('Decline', 'Odmítnout') }}</button>
          </div>
          <form v-if="!nonfinancial.includes(a.kind) && a.round < 6" @submit.prevent="reply(a,'counter')">
            <label>{{ tx('Counteroffer (‰)', 'Protinávrh (‰)') }}<input :value="counters[a.id] ?? a.scale" type="number" min="1" max="10" required @input="counters[a.id] = ($event.target as HTMLInputElement).valueAsNumber"></label>
            <label v-if="a.kind === 'package'">{{ tx('Use of funds','Využití prostředků') }}
              <select :value="split[a.id] ?? a.terms?.clause ?? 'equal'" @change="split[a.id] = ($event.target as HTMLSelectElement).value">
                <option v-for="k in clauses.package" :key="k" :value="k">{{ label(k==='relief'?'reliefShare':k) }}</option>
              </select>
            </label>
            <label v-if="a.volume">{{ tx('Minimum delivery (%)', 'Minimální dodávka (%)') }}
              <input :value="minima[a.id] ?? a.terms?.minimum ?? 0" type="number" min="0" max="100" required @input="minima[a.id] = ($event.target as HTMLInputElement).valueAsNumber">
            </label>
            <button type="submit" :disabled="!changed(a)">{{ tx('Counter', 'Navrhnout změnu') }}</button>
          </form>
        </template>
      </article>
    </section>
  </div>
</template>
