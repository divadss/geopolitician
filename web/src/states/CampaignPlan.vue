<script setup lang="ts">
import { computed } from 'vue'
import { tx } from './catalog'
import { conditions, maximum, newDirective, newRule, reactions } from './campaign'
import type { CampaignDirective, PeaceMode } from './model'

const plan = defineModel<CampaignDirective | null>()
defineProps<{mode: PeaceMode}>()
const rules = ['first', 'second'] as const
const numeric = computed(() => [
  ['days', tx('Days from entry to limit', 'Dnů od vstupu do války'), 3650],
  ['debt', tx('Debt ceiling (% GDP)', 'Strop dluhu v % HDP'), 1000],
  ['home', tx('Keep at home (%)', 'Ponechat doma (%)'), 100],
  ['overseas', tx('Max. abroad (%)', 'Nejvýše v zahraničí (%)'), 100],
  ['callup', tx('Max. reserves called (%)', 'Nejvýše povolat ze záloh (%)'), 100],
  ['acceptable', tx('Seek talks at progress (%)', 'Pokrok pro zahájení jednání (%)'), 100],
  ['reparations', tx('Max. reparations (% monthly GDP)', 'Strop reparací v % měsíčního HDP'), 100]
] as const)
const choices = computed(() => [
  ['aim', tx('Next strategic review', 'Příští strategický přezkum'), { retain: tx('Keep current aim', 'Zachovat cíl'), limit: tx('Reduce to limited action', 'Omezit cíl operace'), defence: tx('Renounce gains and defend', 'Vzdát se zisků a bránit se') }],
  ['priority', tx('Priority', 'Přednost'), { primary: tx('Main objective', 'Hlavní cíl'), secondary: tx('Secondary objective', 'Vedlejší cíl'), home: tx('Home defence', 'Domácí obrana') }],
  ['boundary', tx('Area of operations', 'Prostor operací'), { open: tx('Unrestricted', 'Bez omezení'), targets: tx('Objective regions only', 'Jen cílové regiony'), original: tx('First front region', 'Region první fronty') }],
  ['reinforce', tx('Reinforcements', 'Posily'), { balanced: tx('Balanced', 'Vyváženě'), replace: tx('Replace losses', 'Nahrazovat ztráty'), expand: tx('New fronts', 'Nové fronty') }],
  ['spending', tx('Resources', 'Přidělení zdrojů'), { balanced: tx('Balanced', 'Vyváženě'), civil: tx('Civil needs', 'Civilní potřeby'), transport: tx('Transport', 'Doprava'), repair: tx('Repairs', 'Opravy') }],
  ['aid', tx('Field support', 'Podpora jednotek'), { accept: tx('Accept assistance', 'Přijmout pomoc'), domestic: tx('Decline new assistance', 'Odmítnout novou pomoc') }],
  ['settlement', tx('Negotiating priority', 'Priorita jednání'), { negotiate: tx('By agreement', 'Dle dohody'), borders: tx('Status quo', 'Původní stav'), exchange: tx('Prisoner exchange', 'Výměna zajatců'), supervised: tx('Supervised peace', 'Mír pod dohledem') }],
  ['recovery', tx('Occupied territory', 'Obsazená území'), { balanced: tx('Balanced', 'Vyváženě'), services: tx('Public services', 'Veřejné služby'), security: tx('Security', 'Bezpečnost') }],
  ['withdrawal', tx('Demobilisation', 'Demobilizace'), { normal: tx('Normal', 'Obvyklá'), early: tx('Early', 'Urychlená'), phased: tx('Gradual', 'Postupná') }],
  ['relations', tx('After peace', 'Po uzavření míru'), { normal: tx('Normal relations', 'Běžné vztahy'), dialogue: tx('Dialogue', 'Dialog'), guard: tx('Keep distance', 'Držet odstup') }]
] as const)
function toggleRule(key: typeof rules[number]) {
  if (plan.value) plan.value[key] = plan.value[key] ? null : newRule()
}
</script>

<template>
  <div class="campaign-plan">
    <label class="tick"><input type="checkbox" :checked="!!plan" @change="plan = plan ? undefined : newDirective()">
      {{ tx('Detailed mandate and automatic responses', 'Podrobný mandát a automatické reakce') }}</label>
    <template v-if="plan">
      <details>
        <summary>{{ tx('Authority and resources', 'Pravomoci a zdroje') }}</summary>
        <small>{{ tx('Zero disables the day, debt and progress thresholds. Personnel limits apply across wars. The stricter limit wins.',
                     'Nula vypíná hranici dnů, dluhu a pokroku. Personální limity platí napříč válkami. Rozhoduje přísnější mez.') }}</small>
        <div class="pairs">
          <label v-for="[key, label, max] in numeric" :key="key">{{ label }}
            <input v-model.number="plan[key]" type="number" min="0" :max="max" required>
          </label>
        </div>
      </details>
      <details>
        <summary>{{ tx('Military and diplomatic priorities', 'Vojenské a diplomatické priority') }}</summary>
        <div class="pairs">
          <label v-for="[key, label, values] in choices" :key="key">{{ label }}
            <select v-model="plan[key]">
              <option v-for="(value, id) in values" :key="id" :value="id">{{ value }}</option>
            </select>
          </label>
        </div>
        <label class="tick"><input v-model="plan.preserve" type="checkbox">{{ tx('Rotate veteran units earlier', 'Střídat zkušené jednotky dříve') }}</label>
        <label class="tick"><input v-model="plan.audit" type="checkbox">{{ tx('Independent casualty checks', 'Nezávislá kontrola ztrát') }}</label>
        <label class="tick"><input v-model="plan.observers" type="checkbox">{{ tx('Require observers', 'Vyžadovat pozorovatele') }}</label>
      </details>
      <details open>
        <summary>{{ tx('During your absence', 'V době nepřítomnosti') }}</summary>
        <small>{{ tx('Limits take precedence, then the first matching rule. When delegation ends, switch to defence. Zero keeps it in effect.',
                     'Přednost mají meze, pak první splněné pravidlo. Po vypršení platnosti přejde štáb do obrany. Nula ponechá pokyn v platnosti.') }}</small>
        <label>{{ tx('Delegation in game days', 'Platnost v herních dnech') }}
          <input v-model.number="plan.delegatedDays" type="number" min="0" max="3650" required>
        </label>
        <div class="presets">
          <button
            v-for="days in [91,183,274]" :key="days" type="button" class="state-text"
            :aria-pressed="plan.delegatedDays === days" @click="plan.delegatedDays = days"
          >{{ days }} {{ tx('days', 'dní') }}</button>
        </div>
        <small v-if="mode !== 'automatic'">{{ tx('Your peace instruction overrides automatic requests for talks.', 'Váš způsob ukončení války má přednost před automatickým návrhem jednání.') }}</small>
        <div v-for="(key,i) in rules" :key="key" class="rule">
          <label class="tick"><input type="checkbox" :checked="!!plan[key]" @change="toggleRule(key)">
            {{ tx('Rule', 'Pravidlo') }} {{ i+1 }}</label>
          <div v-if="plan[key]" class="pairs">
            <label>{{ tx('If', 'Pokud') }}
              <select v-model="plan[key]!.metric"><option v-for="(label,id) in conditions()" :key="id" :value="id">{{ label }}</option></select>
            </label>
            <label>{{ tx('Threshold', 'Hranice') }}<input v-model.number="plan[key]!.value" type="number" min="0" :max="maximum(plan[key]!.metric)" required></label>
            <label class="tick"><input
              type="checkbox" :checked="!!plan[key]!.also"
              @change="plan[key]!.also = plan[key]!.also ? null : 'support'; plan[key]!.threshold = 0"
            >{{ tx('Second condition', 'Druhá podmínka') }}</label>
            <template v-if="plan[key]!.also">
              <label>{{ tx('Join', 'Spojení') }}<select v-model="plan[key]!.either">
                <option :value="false">{{ tx('And', 'Zároveň') }}</option><option :value="true">{{ tx('Or', 'Nebo') }}</option>
              </select></label>
              <label>{{ tx('If', 'Pokud') }}
                <select v-model="plan[key]!.also"><option v-for="(label,id) in conditions()" :key="id" :value="id">{{ label }}</option></select>
              </label>
              <label>{{ tx('Threshold', 'Hranice') }}<input v-model.number="plan[key]!.threshold" type="number" min="0" :max="maximum(plan[key]!.also!)" required></label>
            </template>
            <label>{{ tx('Response', 'Reakce') }}<select v-model="plan[key]!.action">
              <option v-for="(label,id) in reactions()" :key="id" :disabled="id === 'normal'" :value="id">{{ label }}</option>
            </select></label>
            <label>{{ tx('Days clear before resuming', 'Dnů bez příčiny před obnovením') }}
              <input v-model.number="plan[key]!.resumeDays" type="number" min="1" max="180" required>
            </label>
          </div>
        </div>
      </details>
    </template>
  </div>
</template>

<style scoped>
.campaign-plan, details, .rule { min-width: 0; }
details, .rule { border-top: 1px solid #87978b60; margin-top: .5rem; padding: .5rem 0; }
summary { cursor: pointer; font-weight: 600; }
.pairs { display: grid; grid-template-columns: repeat(auto-fit,minmax(min(100%, 12rem),1fr)); gap: .55rem; margin-block: .6rem; }
.campaign-plan label { display: grid; gap: .25rem; align-content: end; min-width: 0; }
.campaign-plan .tick { display: flex; align-items: center; gap: .5rem; padding: .3rem 0; }
.campaign-plan input[type=checkbox] { width: auto; margin: 0; }
.campaign-plan select, .campaign-plan input { width: 100%; min-width: 0; }
small { display: block; margin: .45rem 0; }
.presets { margin-block: .45rem; display: flex; flex-wrap: wrap; gap: .5rem; }
.presets [aria-pressed=true] { text-decoration: underline; font-weight: bold; }
</style>
