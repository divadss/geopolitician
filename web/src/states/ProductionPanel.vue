<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { dated, decimal, ratio, tx } from './catalog'
import type { Cabinet, Decision } from './model'
import type { ProductionPolicy } from './production'

const props = defineProps<{ cabinet: Cabinet; busy: boolean }>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const affairs = computed(() => props.cabinet.briefing?.affairs)
const report = computed(() => affairs.value?.production)
const policy = computed(() => affairs.value?.economicPolicy)
const initial: ProductionPolicy = { strategy: 'auto', sector: 'all', priority: 'balanced', method: 'gradual',
  rescue: 'strategic', planning: 0, priceControl: 0, foreignLimit: 100, years: 4, antitrust: false }
const edit = ref({ ...initial })
const automatic = computed(() => edit.value.strategy === 'auto')
const cost = computed(() => edit.value.method === 'seize' && !automatic.value ? 9 : 3)
const changed = computed(() => automatic.value ? !!policy.value : !policy.value ||
  (Object.keys(initial) as (keyof ProductionPolicy)[]).some(k => policy.value?.[k] !== edit.value[k]))
watch([() => props.cabinet.office.leader.mandate, () => JSON.stringify(policy.value)], () => {
  edit.value = policy.value ? { ...policy.value } : { ...initial,
    planning: Math.round(100 * (report.value?.planning ?? 0)),
    priceControl: Math.round(100 * (report.value?.prices ?? 0)) }
}, { immediate: true })
watch(() => edit.value.strategy, value => {
  if (value !== 'public' && ['seize', 'bonds'].includes(edit.value.method)) edit.value.method = 'gradual'
})
const strategies = computed(() => [
  ['auto', tx('Cabinet discretion', 'Podle vlády')], ['mixed', tx('Keep current ownership', 'Zachovat vlastnictví')],
  ['public', tx('Nationalise', 'Znárodňovat')], ['market', tx('Privatise', 'Privatizovat')],
  ['workers', tx('Employee cooperatives', 'Převádět na zaměstnanecká družstva')],
  ['restore', tx('Restore confiscated property', 'Vrátit vyvlastněný majetek')],
] as const)
const series = computed(() => report.value?.history ?? [])
const points = (key: 'public' | 'cooperative' | 'planning') => series.value.map((x, i) =>
  (i * 300 / Math.max(1, series.value.length - 1)) + ',' + (100 - x[key] * 100)).join(' ')
function submit() {
  const d = edit.value
  emit('submit', { action: 'standing', confirm: true, cabinet: automatic.value ? { kind: 'production', mode: 'auto' } :
    { kind: 'production', mode: d.strategy, area: d.sector, key: d.priority, metric: d.method, group: d.rescue,
      comparison: d.antitrust ? 'on' : 'off', amount: d.planning, threshold: d.priceControl,
      priority: d.foreignLimit, days: d.years } })
}
</script>

<template>
  <details class="production">
    <summary>{{ tx('Ownership and production', 'Vlastnictví a výroba') }}
      <small>{{ strategies.find(x => x[0] === (policy?.strategy ?? 'auto'))?.[1] }}</small>
    </summary>
    <template v-if="report">
      <p v-if="report.reversed" role="status">{{ tx('The government withdrew the reform.', 'Vláda od reformy ustoupila.') }}</p>
      <p>{{ tx('Last settlement', 'Poslední uzávěrka') }} · {{ dated(report.month) }}</p>
      <dl>
        <dt>{{ tx('State share in strategic sectors', 'Podíl státu ve strategických odvětvích') }}</dt><dd>{{ ratio(report.strategicControl) }}</dd>
        <dt>{{ tx('Planning / price controls', 'Plánování / regulace cen') }}</dt><dd>{{ ratio(report.planning) }} / {{ ratio(report.prices) }}</dd>
        <dt>{{ tx('Target met / surplus', 'Plnění cíle / přebytky') }}</dt><dd>{{ ratio(report.fulfilment) }} / {{ ratio(report.excess) }}</dd>
        <dt>{{ tx('Time in queues per month', 'Čas ve frontách za měsíc') }}</dt><dd>{{ decimal(report.queueHours) }} h</dd>
        <dt>{{ tx('Hidden unemployment', 'Skrytá nezaměstnanost') }}</dt><dd>{{ ratio(report.hiddenUnemployment) }}</dd>
        <dt>{{ tx('Rescue payments, millions', 'Pomoc podnikům v milionech') }}</dt><dd>{{ decimal(report.rescue) }}</dd>
        <dt>{{ tx('Labour share', 'Podíl práce na příjmech') }}</dt><dd>{{ ratio(report.labourShare) }}</dd>
        <dt>{{ tx('Opposition to reforms', 'Odpor proti reformám') }}</dt><dd>{{ ratio(report.opposition) }}</dd>
      </dl>
      <details>
        <summary>{{ tx('Sectors and shortfalls', 'Odvětví a nedostatky') }}</summary>
        <p>{{ tx('Foreign stakes are included in private ownership. Output and targets in millions of local currency.',
                 'Zahraniční podíly jsou součástí soukromého vlastnictví. Výroba a cíle jsou v milionech místní měny.') }}</p>
        <div class="scroll" tabindex="0">
          <table>
            <thead><tr><th>{{ tx('Sector', 'Odvětví') }}</th><th>{{ tx('State', 'Stát') }}</th><th>{{ tx('Private', 'Soukromé') }}</th>
              <th>{{ tx('Foreign', 'Zahraniční') }}</th><th>{{ tx('Co-op', 'Družstva') }}</th><th>{{ tx('Common', 'Společné') }}</th>
              <th>{{ tx('Output / target', 'Výroba / cíl') }}</th><th>{{ tx('Reported', 'Hlášeno') }}</th></tr></thead>
            <tbody><tr v-for="row in report.sectors" :key="row.sector">
              <th scope="row">{{ t(row.sector) }}</th><td>{{ ratio(row.equity.public) }}</td><td>{{ ratio(row.equity.private) }}</td>
              <td>{{ ratio(row.foreign) }}</td><td>{{ ratio(row.equity.cooperative) }}</td><td>{{ ratio(row.equity.common) }}</td>
              <td>{{ row.output < row.quota * .95 ? '↓ ' : '' }}{{ decimal(row.output) }} / {{ decimal(row.quota) }}</td>
              <td>{{ decimal(row.reported) }}</td>
            </tr></tbody>
          </table>
        </div>
      </details>
      <figure v-if="series.length > 1">
        <figcaption>{{ tx('Industry over time', 'Vývoj průmyslu') }} · {{ series[0]?.month.slice(0,4) }}–{{ series.at(-1)?.month.slice(0,4) }}</figcaption>
        <svg viewBox="-2 -3 304 106" role="img" :aria-label="tx('Ownership shares and planning, 0 to 100%', 'Podíly vlastníků a plánování od 0 do 100 %')">
          <path d="M0 0H300M0 50H300M0 100H300" stroke="currentColor" opacity=".2" />
          <polyline :points="points('public')" stroke="#3988cb" />
          <polyline :points="points('cooperative')" stroke="#21917e" stroke-dasharray="6 2" />
          <polyline :points="points('planning')" stroke="#c88936" stroke-dasharray="2 2" />
        </svg>
        <small><b style="color:#3988cb">━</b> {{ tx('State', 'Stát') }} · <b style="color:#21917e">┅</b> {{ tx('Co-ops', 'Družstva') }} · <b style="color:#c88936">···</b> {{ tx('Planning', 'Plánování') }}</small>
      </figure>
    </template>
    <form @submit.prevent="submit">
      <label>{{ tx('Long-term strategy', 'Dlouhodobá strategie') }}
        <select v-model="edit.strategy"><option v-for="[key, title] in strategies" :key="key" :value="key">{{ title }}</option></select>
      </label>
      <template v-if="!automatic">
        <label v-if="edit.strategy !== 'mixed'">{{ tx('Ownership changes in', 'Změnit vlastnictví v odvětví') }}
          <select v-model="edit.sector"><option value="all">{{ tx('All sectors', 'Všechna odvětví') }}</option>
            <option v-for="row in report?.sectors" :key="row.sector" :value="row.sector">{{ t(row.sector) }}</option></select>
        </label>
        <label>{{ tx('Implementation', 'Provedení') }}
          <select v-model="edit.method"><option value="gradual">{{ tx('Gradual', 'Postupné') }}</option><option value="rapid">{{ tx('Rapid', 'Rychlé') }}</option>
            <option v-if="edit.strategy === 'public'" value="bonds">{{ tx('Cash and five-year bonds', 'Hotovost a pětileté dluhopisy') }}</option>
            <option v-if="edit.strategy === 'public'" value="seize">{{ tx('Without compensation', 'Bez náhrady') }}</option></select>
        </label>
        <small v-if="edit.method === 'seize'">{{ tx('Strong checks on executive power prevent seizure. Confiscation creates restitution claims.',
                                                    'Při silné kontrole výkonné moci nelze vyvlastnit bez náhrady. Vznikají restituční nároky.') }}</small>
        <label>{{ tx('Planning', 'Míra plánování') }} · {{ edit.planning }} %<input v-model.number="edit.planning" type="range" min="0" max="100"></label>
        <label>{{ tx('Price controls', 'Regulace cen') }} · {{ edit.priceControl }} %<input v-model.number="edit.priceControl" type="range" min="0" max="100"></label>
        <label>{{ tx('Foreign ownership ceiling', 'Strop zahraniční účasti') }} · {{ edit.foreignLimit }} %<input v-model.number="edit.foreignLimit" type="range" min="0" max="100"></label>
        <label>{{ tx('Plan duration in years', 'Délka plánu v letech') }}<select v-model.number="edit.years"><option v-for="n in 5" :key="n" :value="n">{{ n }}</option></select></label>
        <label>{{ tx('Investment priority', 'Investiční priorita') }}
          <select v-model="edit.priority"><option value="balanced">{{ tx('Balanced', 'Vyvážená') }}</option><option value="industry">{{ tx('Industry', 'Průmysl') }}</option>
            <option value="services">{{ tx('Services', 'Služby') }}</option><option value="essentials">{{ tx('Essential supplies', 'Základní zásobování') }}</option></select>
        </label>
        <label>{{ tx('Support for loss-making public firms', 'Pomoc ztrátovým státním podnikům') }}
          <select v-model="edit.rescue"><option value="none">{{ tx('None', 'Žádná') }}</option><option value="strategic">{{ tx('Strategic sectors', 'Strategická odvětví') }}</option>
            <option value="jobs">{{ tx('Protect jobs', 'Chránit pracovní místa') }}</option></select>
        </label>
        <label><input v-model="edit.antitrust" type="checkbox"> {{ tx('Enforce competition rules', 'Posílit ochranu hospodářské soutěže') }}</label>
        <small>{{ tx('The plan renews automatically. Purchases use available funds. Returning to cabinet discretion keeps transfers already made.',
                     'Plán se automaticky obnovuje. Nákupy čerpají dostupné peníze. Návrat k rozhodování vlády zachová provedené převody.') }}</small>
      </template>
      <button type="submit" :disabled="busy || !changed || cabinet.people.caretaker || cabinet.office.leader.capital < cost">{{ tx('Save strategy', 'Uložit strategii') }} · {{ cost }}</button>
    </form>
  </details>
</template>

<style scoped>
.production{border-block:1px solid var(--line);margin-block:.75rem;padding-block:.65rem;overflow-wrap:anywhere;min-width:0}
summary{cursor:pointer;font-weight:650}summary small{display:block;font-weight:400}
dl{display:grid;grid-template-columns:1fr auto;gap:.45rem;font-variant-numeric:tabular-nums}dd{margin:0;text-align:right}
.scroll{overflow:auto;max-height:22rem}table{white-space:nowrap;border-collapse:collapse;font-variant-numeric:tabular-nums}
td,th{text-align:right;padding:.45rem;border-bottom:1px solid var(--line)}th:first-child{text-align:left}
figure{margin:.85rem 0}svg{display:block;width:100%;max-height:9rem;margin:.5rem 0}polyline{stroke-width:2;fill:none}
form{display:grid;gap:.7rem;margin-top:.85rem}label{min-width:0}select,input[type=range]{display:block;width:100%;min-width:0;margin-top:.25rem}
</style>
