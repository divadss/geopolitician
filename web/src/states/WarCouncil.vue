<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../observer/locale'
import { amount, dated, decimal, place, tx } from './catalog'
import { topic } from './actions'
import { nationalOption } from './national'
import type { Council, Legal } from './model'

const props = defineProps<{ council: Council; powers: Legal[]; busy: boolean }>()
const emit = defineEmits<{ decide: [id: string] }>()
const c = computed(() => props.council)
const chain = computed(() => {
  const title: Record<string, string> = {
    presidency: tx('President', 'Prezident republiky'), executive: tx('Head of state', 'Hlava státu'),
    cabinet: tx('Government', 'Vláda'), military: tx('Military leadership', 'Vojenské vedení'),
    party: tx('Party leadership', 'Vedení strany'), crown: tx('Monarch', 'Panovník'), council: tx('Council', 'Rada'),
  }
  return title[c.value.commander]
})
const approvals = computed(() => {
  const houses = c.value.chambers === 'Both' ? tx('Both houses', 'Obě komory') :
    c.value.chambers === 'Upper' ? tx('Upper house', 'Horní komora') : tx('Legislature', 'Parlament')
  return c.value.deployment === 'Prior' ? houses + tx(' before deployment', ' před nasazením') :
    c.value.deployment === 'Review' ? houses + tx(' after deployment', ' dodatečně') :
      c.value.deployment === 'Council' ? tx('Council vote', 'Hlasování rady') : tx('Executive', 'Výkonná moc')
})
const metrics = computed(() => [
  [tx('Planning', 'Plánování'), c.value.planning], [tx('Professionalism', 'Profesionalita'), c.value.professionalism],
  [tx('Loyalty', 'Loajalita'), c.value.loyalty], [tx('Tension', 'Napětí ve velení'), c.value.tension],
] as const)
const directions = computed(() => {
  const o = c.value.orders
  const option = nationalOption
  const list = [
    ['posture', option(o.posture)], ['tempo', option(o.tempo)], ['riskPolicy', option(o.risk)],
    ['protection', option(o.protection)], ['strikePolicy', option(o.bombing)], ['serviceFocus', option(o.branch)],
    ['operationalReserve', o.reserve != null ? o.reserve + ' %' : option('automatic')],
    ['theatre', c.value.priority ? place(c.value.priority) : option('automatic')],
    ['warDelegation', option(o.delegation)], ['staff', option(c.value.appointment)],
    ['lossBrake', o.lossLimit ? amount(o.lossLimit) : '—'],
    ['operationPause', o.pauseUntil ? dated(o.pauseUntil) : '—'],
  ] as const
  return list.filter(([id]) => props.powers.some(p => p.id === id))
})
const advice = computed(() => {
  const a = c.value.advice
  return a ? [[tx('Defence', 'Obrana'), a.defence], [tx('Diplomacy', 'Diplomacie'), a.foreign],
    [tx('Finance', 'Finance'), a.treasury], [tx('Intelligence', 'Rozvědka'), a.intelligence]] as const : []
})
function decision(id: string) {
  if (id === 'warState') return tx('State of war', 'Válečný stav')
  if (id === 'meeting') return tx('Council meeting', 'Zasedání rady')
  if (id === 'objection') return tx('Staff warning', 'Výhrada štábu')
  if (id === 'refusal') return tx('Order refused', 'Rozkaz odmítnut')
  return topic(id)
}
</script>

<template>
  <section class="war-council" data-testid="war-council">
    <div class="state-row">
      <h3>{{ tx('War council', 'Válečná rada') }}</h3>
      <time v-if="c.met" :datetime="c.met">{{ tx('Last meeting', 'Poslední jednání') }} · {{ dated(c.met) }}</time>
    </div>
    <p v-if="!c.canOrder" class="state-negative">{{ tx('New orders suspended', 'Vydávání nových rozkazů pozastaveno') }}</p>
    <p v-if="c.limitReached" class="state-negative">{{ tx('Loss threshold reached. The army has switched to defence.', 'Hranice ztrát dosažena. Armáda přešla do obrany.') }}</p>
    <ol class="chain">
      <li><small>{{ tx('Supreme command', 'Vrchní velení') }}</small><b>{{ chain }}</b><span v-if="c.presidentialParty && c.countersign">{{ t(c.presidentialParty) }}</span></li>
      <li><small>{{ tx('Political approval', 'Politický souhlas') }}</small><b>{{ approvals }}</b></li>
      <li><small>{{ tx('Operations', 'Vedení operací') }}</small><b>{{ tx('General staff', 'Generální štáb') }}</b></li>
    </ol>
    <p v-if="c.countersign">{{ tx('Mobilization and staff appointments require a government proposal and presidential signature.', 'Mobilizace a jmenování vedení štábu vyžadují návrh vlády a podpis prezidenta.') }}</p>
    <p v-if="c.defensiveOnly">{{ tx('The constitution permits self-defence and collective defence only.', 'Ústava umožňuje vlastní a společnou obranu. Útočnou válku nepřipouští.') }}</p>
    <article v-if="c.emergency" class="state-file">
      <strong>{{ decision('warState') }} · {{ t(c.emergency.status) }}</strong>
      <span v-if="c.emergency.seats"> · {{ c.emergency.votes }}/{{ c.emergency.seats }}</span>
      <span v-if="c.emergency.upperSeats"> · {{ c.emergency.upperVotes }}/{{ c.emergency.upperSeats }}</span>
      <p>{{ tx('Territorial defence begins immediately. Approval permits faster reserve intake.', 'Obrana území začíná okamžitě. Souhlas umožňuje rychleji povolávat zálohy.') }}</p>
      <small v-if="c.emergency.reviewOn">{{ tx('Next review', 'Další přezkum') }} · {{ dated(c.emergency.reviewOn) }}</small>
    </article>
    <p v-if="c.orders.lossLimit">{{ tx('Reported deaths since the order', 'Hlášení o padlých od vydání pokynu') }} · {{ amount(c.reportedLosses) }} / {{ amount(c.orders.lossLimit) }}</p>
    <div class="metrics">
      <label v-for="[name, value] in metrics" :key="name">
        <span>{{ name }}</span><b>{{ decimal(value) }}</b><meter min="0" max="100" :value="value" />
      </label>
    </div>
    <div v-if="c.response" class="state-note">
      <b>{{ tx('Staff decision', 'Rozhodnutí štábu') }} · {{ nationalOption(c.response) }}</b>
      <dl class="lines">
        <template v-for="[name, value] in advice" :key="name">
          <dt>{{ name }}</dt><dd>{{ nationalOption(value) }}</dd>
        </template>
      </dl>
    </div>
    <template v-if="directions.length">
      <h4 class="office-rule">{{ tx('Standing orders', 'Platné pokyny') }}</h4>
      <p>{{ tx('Set the priorities. The staff chooses forces and routes.', 'Stanovte priority. Jednotky a trasy vybírá štáb.') }}</p>
      <div class="directions">
        <button v-for="[id, value] in directions" :key="id" type="button" class="state-text" :disabled="busy" @click="emit('decide', id)">
          <span>{{ topic(id) }}</span><b>{{ value }}</b><span aria-hidden="true">›</span>
        </button>
      </div>
    </template>
    <article v-for="(r, index) in c.review" :key="index" class="state-file">
      <strong>{{ t(r.goal) }}</strong>
      <p v-if="r.consent">
        {{ t(r.consent.mission) }} · {{ t(r.consent.status) }}
        <span v-if="r.consent.seats"> · {{ r.consent.votes }}/{{ r.consent.seats }}</span>
        <span v-if="r.consent.upperSeats"> · {{ r.consent.upperVotes }}/{{ r.consent.upperSeats }}</span>
      </p>
      <small v-if="r.consent?.reviewOn">{{ tx('Next review', 'Další přezkum') }} · {{ dated(r.consent.reviewOn) }}</small>
      <p v-if="r.losses != null">{{ tx('Reported deaths', 'Hlášení padlí') }} · {{ amount(r.losses) }}</p>
    </article>
    <details v-if="c.minutes?.length" class="state-file">
      <summary>{{ tx('Decision log', 'Zápisy z jednání') }}</summary>
      <p v-for="(m,i) in [...c.minutes].reverse()" :key="i">{{ dated(m.on) }} · {{ decision(m.decision) }} · {{ nationalOption(m.basis) }}</p>
    </details>
  </section>
</template>

<style scoped>
.war-council { container-type:inline-size; line-height:1.45; overflow-wrap:anywhere }
.war-council p { margin:.6em 0 }
.chain { display:flex; flex-wrap:wrap; gap:1rem; margin:.8em 0; padding:1em 0; border-block:1px solid var(--line); list-style:none }
.chain li { display:grid; flex:1 1 9rem; align-content:start; padding-inline-start:.85em; border-left:2px solid var(--mint) }
.chain small, .chain span, dt { color:var(--muted) }
.metrics { display:grid; grid-template-columns:repeat(auto-fit,minmax(130px,1fr)); gap:1em; margin:1.4em 0 }
.metrics label { display:grid; grid-template-columns:1fr auto; gap:.3em; font-size:.9em }
.metrics meter { width:100%; grid-column:1/-1 }
.lines { display:grid; grid-template-columns:minmax(5em,1fr) 2fr; gap:.5em; margin:.7em 0 0 }
dd { margin:0 }
.directions { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); column-gap:1.8em; margin-bottom:1em }
.directions button { display:grid; grid-template-columns:1fr 1fr auto; align-items:center; gap:.6em; padding:.75em 0; border-bottom:1px solid var(--line); text-align:left }
.directions b { color:var(--text); font-weight:500; text-align:right }
@container (width < 620px) { .directions { grid-template-columns:1fr } }
</style>
