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
const amount = ref(2)
const secret = ref(false)
const counters = ref<Record<string, number>>({})
const cancelId = ref('')
const choices = computed(() => props.cabinet.choices)
const participants = computed(() => choices.value?.partners ?? [])
const partners = computed(() => (topic.value === 'energy' ? choices.value?.suppliers ?? [] : participants.value)
  .filter(id => !plan.value?.accords?.some(a => [a.from,a.to].includes(id) && active(a))))
const others = computed(() => participants.value.filter(p => p !== peer.value && !props.cabinet.counterparts?.includes(p)))
const nonfinancial = ['summit','mediation','protest','ultimatum']
const pay = computed(() => !nonfinancial.includes(topic.value))
const extra = computed(() => ['summit','mediation'].includes(topic.value))
const accords = computed(() => [...plan.value?.accords ?? []].reverse().sort((a,b) => Number(active(b)) - Number(active(a))))
function active(a: CabinetAccord) { return ['pending','ratifying','active'].includes(a.status) }
function send() {
  emit('submit', { kind:'accord', key:topic.value, partner:peer.value,
    mode:pay.value && secret.value ? 'secret' : undefined, amount:pay.value ? amount.value : 1,
    days:pay.value ? duration.value : 1, area:extra.value ? third.value : undefined })
}
function reply(a: CabinetAccord, mode: string) {
  emit('submit', { kind:'answer', mode, item:a.id, amount:mode === 'counter' ? counters.value[a.id] : undefined })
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
            v-for="k in ['investment','package','aid','requestAid','defenceAid','energy',...nonfinancial]"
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
      <template v-if="pay">
        <p>{{ tx('Each instalment uses the smaller economy’s current monthly output as its base. Each treasury retains its protected reserves.',
                 'Základem každé splátky je aktuální měsíční produkt menší ekonomiky. Chráněná rezerva obou vlád zůstává zachována.') }}</p>
        <p v-if="topic === 'investment' || topic === 'package'">{{ topic === 'investment'
          ? tx('Both sides contribute equally to industrial investment in the partner country.', 'Obě strany přispívají stejnou částkou na investici do průmyslu v partnerské zemi.')
          : tx('The partner matches half the transfer. The balance is a grant.', 'Partner dorovná polovinu převodu na investici. Zbytek je přímá pomoc.') }}</p>
        <p v-else-if="topic === 'energy'">{{ tx('A supply premium is paid only for metered electricity imports.', 'Prémie se platí pouze při skutečném dovozu elektřiny.') }}</p>
        <p v-else-if="topic === 'defenceAid'">{{ tx('Paid to the partner treasury only during a war.', 'Výplata státní pokladně partnera jen po dobu války.') }}</p>
        <p v-else>{{ tx('Relief stops when the supply, fiscal or military emergency ends.', 'Pomoc končí s odezněním zásobovací, rozpočtové či vojenské krize.') }}</p>
        <div class="standing-columns">
          <label>{{ tx('Instalment (‰)', 'Splátka (‰)') }}<input v-model.number="amount" type="number" min="1" max="10" required></label>
          <label>{{ tx('Instalments', 'Počet splátek') }}<select v-model="duration"><option v-for="m in [1,6,12,36]" :key="m" :value="m">{{ m }}</option></select></label>
        </div>
        <label class="standing-check"><input v-model="secret" type="checkbox">{{ tx('Confidential, with risk of disclosure', 'Utajit s rizikem prozrazení') }}</label>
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
      <p v-if="!accords.length">{{ tx('No agreements yet.', 'Zatím žádné dohody.') }}</p>
      <article v-for="a in accords" :key="a.id">
        <b>{{ label(a.kind) }} · {{ label(a.status) }}</b>
        <p>{{ place(a.from) }} → {{ place(a.to) }} <span v-if="a.third">· {{ place(a.third) }}</span>
          <span v-if="a.secret"> · {{ tx('Confidential', 'Utajeno') }}</span></p>
        <p v-if="!nonfinancial.includes(a.kind)">{{ a.scale }} ‰ · {{ a.delivered }}/{{ a.months }} · {{ decimal(a.paidUsd) }} mil. USD
          <span v-if="a.missed"> · {{ tx('Missed', 'Vynecháno') }} {{ a.missed }}</span></p>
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
            <label>{{ tx('Counteroffer (‰)', 'Protinávrh (‰)') }}<input v-model.number="counters[a.id]" type="number" min="1" max="10" required></label>
            <button type="submit" :disabled="!counters[a.id] || counters[a.id] === a.scale">{{ tx('Counter', 'Navrhnout změnu') }}</button>
          </form>
        </template>
      </article>
    </section>
  </div>
</template>
