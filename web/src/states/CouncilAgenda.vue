<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { dated, place, tx } from './catalog'
import { label, timeLeft } from './standing'
import { sector, settlement } from './workplaces'
import { term } from './actions'
import type { Cabinet, InstructionEdit } from './model'

const props = defineProps<{ cabinet: Cabinet; politics: boolean }>()
const emit = defineEmits<{ submit: [value: InstructionEdit]; locate: [id: string] }>()
const office = computed(() => props.cabinet.office)
const issues = computed(() => office.value.continuity?.dilemmas?.filter(i => !i.result).sort((a,b)=>(b.urgency??0)-(a.urgency??0)) ?? [])
const advice = computed<Record<string, string[]>>(() => ({
  warCouncil: [tx('Prioritise civilian relief', 'Upřednostnit civilní pomoc'), tx('Prioritise defence', 'Upřednostnit obranu')],
  shortage: [tx('Fund emergency relief', 'Upřednostnit krizovou pomoc'), tx('Prioritise repairs', 'Upřednostnit opravy')],
  recession: [tx('Prioritise benefits', 'Upřednostnit dávky'), tx('Prioritise business', 'Upřednostnit hospodářství')],
  strike: [tx('Seek a compromise with unions', 'Dohodnout se s odbory'), tx('Reject demands', 'Odmítnout požadavky')],
  ministerCrisis: [tx('Replace the minister', 'Vyměnit vedení resortu'), tx('Defend the minister and face an inquiry', 'Hájit vedení a čelit vyšetřování')],
  inquiryVote: [tx('Cooperate', 'Spolupracovat'), tx('Decline cooperation', 'Odmítnout spolupráci')],
  coupRisk: [tx('Bring the group into talks', 'Přizvat skupinu k jednání'), tx('Curb its influence', 'Omezit její vliv')],
  faction: [tx('Reconcile the party factions', 'Usmířit frakce'), tx('Keep the leadership line', 'Podržet linii vedení')],
  opposition: [tx('Invite opposition to talks', 'Přizvat opozici k jednání'), tx('Reject talks', 'Odmítnout jednání')],
  petition: [tx('Prioritise maintenance', 'Upřednostnit údržbu'), tx('Keep current priority', 'Ponechat prioritu')],
}))
function subject(issue: string, value: string) {
  if (issue === 'strike') return sector(value)
  if (['petition','disaster'].includes(issue)) return place(value)
  return props.cabinet.people.parties?.find(p => p.id === value)?.name ?? term(value)
}
const actions = computed(() => Object.keys(props.cabinet.choices?.measures ?? {}).filter(k =>
  (k.startsWith('platform') || k === 'media' || k === 'electionBias') === props.politics))
const key = ref('')
const area = ref('')
const amount = ref(2)
const mode = ref('cash')
const areas = computed(() => props.cabinet.choices?.measures[key.value] ?? [])
const scale = computed(() => !props.politics && !['foodReserve','powerReserve','exchange'].includes(key.value))
const funded = computed(() => scale.value && !['creditors','privatize','warBonds'].includes(key.value))
const price = computed(() => ['privatize','nationalize','electionBias','media'].includes(key.value) ? 15 : 6)
const details = computed<Record<string, string>>(() => ({
  foodReserve: tx('Protect two months of demand from exports for 184 days.', 'Po 184 dní se při vývozu chrání zásoba na dva měsíce spotřeby.'),
  powerReserve: tx('Keep a domestic electricity buffer for 184 days.', 'Při vývozu po 184 dní ponechat rezervu pro domácnosti.'),
  priceCap: tx('Pay the difference above the local price index for one settlement, up to the appropriation.', 'Dorovnat cenu nad místní cenový index do výše schválené dotace na jednu uzávěrku.'),
  exchange: tx('Authorise support for 184 days, subject to central bank autonomy and liquid reserves.', 'Podpora na 184 dní podle nezávislosti centrální banky a dostupných rezerv.'),
  creditors: tx('Offer a five-year extension on notes due at the next close.', 'Nabídnout pětileté prodloužení splatnosti nejbližší splátky krátkodobého dluhu.'),
  warBonds: tx('Raise cash by issuing five-year domestic debt within the borrowing limit.', 'Získat peníze vydáním pětiletých domácích dluhopisů v mezích úvěrového limitu.'),
  evacuate: tx('Support evacuation for 92 days within available shelter capacity.', 'Podpořit evakuaci na 92 dní do naplnění kapacity přístřeší.'),
  nationalize: tx('Compensate private owners at book value.', 'Vyplatit soukromé vlastníky podle účetní hodnoty.'),
  privatize: tx('Sell at book value within available domestic savings.', 'Prodat za účetní hodnotu do výše dostupných domácích úspor.'),
  electionBias: tx('Interference undermines trust and can trigger a disputed election.', 'Zásah podkopává důvěru a může vést ke zpochybnění voleb.'),
  media: tx('Increase government control at the expense of public trust.', 'Posílit kontrolu vlády za cenu důvěry veřejnosti.'),
}))
watch(actions, a => { if (!a.includes(key.value)) key.value = a[0] ?? '' }, { immediate: true })
watch(areas, a => { if (!a.includes(area.value)) area.value = a[0] ?? '' }, { immediate: true })
const stages = ref(0)
const offers = ref<Record<string,{mode:string;amount:number;days:number}>>({})
function proposal(id:string, demand?:number) {
  return offers.value[id] ??= {mode:'raise',amount:demand || 1,days:1}
}
function valid(id:string) {
  const x = proposal(id)
  return Number.isInteger(x.amount) && x.amount>=1 && x.amount<=(x.mode==='levy'?3:10)
}
const works = computed(() => ['industry','road','rail','port','innovation'].includes(key.value))
function submit() {
  emit('submit', { kind:'measure', key:key.value, amount:scale.value ? amount.value : 1,
    days: works.value ? stages.value : 0, mode:funded.value ? mode.value : 'cash', partner:area.value || undefined })
}
</script>

<template>
  <section v-if="politics && issues.length" class="council-issues">
    <h4>{{ label('council') }}</h4>
    <article v-for="i in issues" :id="i.id" :key="i.id">
      <small v-if="i.urgency" :class="{ 'state-negative':i.urgency>=75 }">{{ tx('Urgency','Naléhavost') }} {{ i.urgency }}/100</small>
      <div class="standing-line">
        <b>{{ label(i.issue) }} <span v-if="i.subject">· {{ subject(i.issue, i.subject) }}</span></b>
        <small>{{ dated(i.due) }} · {{ timeLeft(cabinet,i.due) }}</small>
      </div>
      <p v-if="i.rival">{{ tx('Competing regional request','Konkurenční žádost regionu') }} · {{ place(i.rival) }}</p>
      <template v-if="i.issue==='strike'">
        <p>{{ tx('Wage demand','Mzdový požadavek') }} · {{ i.level }} % · {{ tx('The employer and the union must both agree.', 'Souhlasit musí zaměstnavatel i odbory.') }}</p>
        <div v-if="!i.choice" class="offer-terms">
          <label>{{ tx('Offer','Nabídka') }}
            <select v-model="proposal(i.id,i.level).mode"><option v-for="k in ['raise','hours','leave','levy']" :key="k" :value="k">{{ settlement(k) }}</option></select>
          </label>
          <label>{{ tx('Amount','Hodnota') }}<input v-model.number="proposal(i.id).amount" type="number" min="1" :max="proposal(i.id).mode==='levy'?3:10"></label>
          <label>{{ tx('Years','Roky') }}<select v-model.number="proposal(i.id).days"><option v-for="n in 3" :key="n">{{ n }}</option></select></label>
        </div>
        <small v-else-if="i.choice==='concede'">{{ settlement(i.approach??'raise') }} · {{ i.offer }} · {{ tx('Years','Roky') }} {{ i.years }}</small>
      </template>
      <p v-else-if="i.demand && i.demand !== i.issue">{{ tx('Demand','Požadavek') }} · {{ label(i.demand) }}</p>
      <p v-if="i.choice">{{ label(i.choice) }}</p>
      <template v-else>
        <p>{{ tx('Without a reply the current policy remains in place.', 'Bez odpovědi zůstane současná politika v platnosti.') }}</p>
        <div class="council-buttons">
          <button
            v-for="(answer,n) in ['concede','hold','defer']" :key="answer" type="button"
            :disabled="office.leader.capital < [6,3,0][n]! || (n===0 && i.issue==='strike' && !valid(i.id))"
            @click="emit('submit', { kind:'council', key:answer, item:i.id, ...(n===0 && i.issue==='strike'?proposal(i.id):{}) })"
          >
            {{ advice[i.issue === 'disaster' ? 'petition' : i.issue]?.[n] ?? label(answer) }} · {{ [6,3,0][n] }}
          </button>
        </div>
      </template>
    </article>
  </section>
  <form v-if="actions.length" class="council-order" @submit.prevent="submit">
    <h4>{{ politics ? tx('Party programme and power', 'Program strany a výkon moci') : tx('Economic measures and regional investment', 'Hospodářská opatření a investice v regionech') }}</h4>
    <div class="standing-columns">
      <section>
        <label>{{ label('measure') }}<select v-model="key" required><option v-for="a in actions" :key="a" :value="a">{{ label(a) }}</option></select></label>
        <label v-if="areas.length">{{ tx('District', 'Region') }}<select v-model="area" required><option v-for="a in areas" :key="a" :value="a">{{ place(a) }}</option></select></label>
        <button v-if="area" type="button" class="state-text" @click="emit('locate',area)">{{ tx('Show on map', 'Ukázat na mapě') }}</button>
        <p>{{ details[key] ?? (politics ? tx('Changing the programme tests party unity.', 'Změna programu prověří soudržnost strany.') :
          tx('Local capacity and available funds apply.', 'Záleží na místní kapacitě a dostupných prostředcích.')) }}</p>
      </section>
      <section>
        <p v-if="cabinet.choices">{{ tx('Administrative capacity','Kapacita správy') }} · {{ cabinet.choices.capacity }} {{ tx('projects','projektů') }} · {{ Math.round(cabinet.choices.effectiveness * 100) }} %</p>
        <template v-if="works">
          <label>{{ tx('Construction stages','Etapy výstavby') }}<select v-model.number="stages"><option :value="0">{{ tx('Single payment','Jednorázově') }}</option><option v-for="n in [4,8,12]" :key="n" :value="n">{{ n }} × {{ tx('quarter','čtvrtletí') }}</option></select></label>
          <p>{{ tx('Shortages, delays and corruption can increase costs. Annual upkeep is 2.5% of the investment.', 'Nedostatek pracovníků a materiálu, zpoždění i korupce mohou zvýšit náklady. Roční údržba stojí 2,5 % investice.') }}</p>
        </template>
        <label v-if="scale">{{ tx('Base amount in ‰ of monthly output', 'Základní částka v ‰ měsíčního produktu') }}<input v-model.number="amount" type="number" min="1" max="10" required></label>
        <label v-if="funded">{{ tx('Funding', 'Financování') }}<select v-model="mode">
          <option value="cash">{{ tx('Treasury', 'Státní pokladna') }}</option><option value="mixed">{{ tx('Cash first, then bonds', 'Nejdřív hotovost, pak dluhopisy') }}</option>
          <option value="bonds">{{ tx('Domestic bonds', 'Domácí dluhopisy') }}</option></select></label>
        <p>{{ tx('Political capital', 'Politický kapitál') }} · {{ office.leader.capital }}</p>
        <button type="submit" :disabled="office.leader.capital < price">{{ tx('Submit', 'Předložit') }} · {{ price }}</button>
      </section>
    </div>
  </form>
  <div v-if="!politics && cabinet.safeguards">
    <template v-for="(until, name) in cabinet.safeguards" :key="name">
      <p v-if="name !== 'district' && until && until > cabinet.today.on">{{ label(name) }} · {{ tx('Until', 'Do') }} {{ dated(until) }}</p>
    </template>
  </div>
</template>

<style scoped>
.offer-terms{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,8.6rem),1fr));gap:.5rem}
.offer-terms label{display:grid;gap:.2rem;min-width:0}
.offer-terms :is(select,input){width:100%;min-width:0}
</style>
