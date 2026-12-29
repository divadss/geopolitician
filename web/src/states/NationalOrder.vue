<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import CountryField from '../CountryField.vue'
import { amount, decimal, place, tx } from './catalog'
import { nationalOption } from './national'
import type { Decision, DecisionChoice, Defence, Legal } from './model'

const props = defineProps<{ law: Legal; defence?: Defence; busy: boolean; capital?: number }>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const selected = ref('')
const confirmed = ref(false)
const lobby = ref(false)
const value = ref(0)
const region = ref('')
const source = ref('Unallocated')
const quality = ref(50)
const action = computed(() => props.law.id)
const key = (o: DecisionChoice) => JSON.stringify([o.option, o.target, o.region, o.partner])
const label = (o: DecisionChoice) => [o.partner && place(o.partner), o.region && place(o.region), nationalOption(o.option)]
  .filter(Boolean).join(' · ')
const options = computed(() => props.law.choices?.map(row => ({ row, id: key(row), title: label(row) })) ?? [])
// A country can have multiple instructions. Picking it only narrows the list.
const partner = ref('')
const partners = computed(() => [...new Set(options.value.flatMap(o => o.row.partner ? [o.row.partner] : []))]
  .map(id => ({ id, name: place(id) })).sort((a, b) => a.name.localeCompare(b.name)))
const visible = computed(() => partner.value ? options.value.filter(o => o.row.partner === partner.value) : options.value)
const choice = computed(() => visible.value.find(o => o.id === selected.value)?.row)
watch(partners, items => {
  if (items.length < 2 || !items.some(p => p.id === partner.value)) partner.value = ''
})
watch(partner, () => { if (!choice.value) selected.value = '' })
const strike = computed(() => action.value === 'nuclear' && choice.value && choice.value.option !== 'restraint')
const weapons = computed(() => action.value === 'procurement' ? props.defence?.offers.find(e => e.type === choice.value?.option) : null)
const sites = computed(() => props.defence?.sites?.filter(s => weapons.value && s.branches.includes(weapons.value.branch)) ?? [])
const crew = computed(() => {
  const site = sites.value.find(s => s.region === region.value)
  return (source.value === 'Infantry' ? site?.infantry : site?.unallocated) ?? 0
})
const cost = computed(() => (weapons.value?.price ?? 0) * (0.5 + quality.value / 100) * value.value)
const incomplete = computed(() => {
  const c = choice.value
  if (!c || props.busy || !confirmed.value || props.law.obstacle) return true
  if (c.max != null && (!Number.isInteger(value.value) || value.value < c.min || value.value > c.max)) return true
  if (action.value === 'procurement') return !weapons.value || !region.value || !Number.isInteger(quality.value) ||
    quality.value < 0 || quality.value > 100 || value.value * weapons.value.crewPerUnit > crew.value || cost.value > (props.defence?.budget ?? 0)
  return false
})
watch(selected, () => {
  const c = choice.value
  value.value = c?.max != null ? Math.min(c.max, Math.max(c.min, c.current ?? c.min)) : 0
  region.value = ''
  source.value = 'Unallocated'
  quality.value = 50
})
watch([partner, selected, region, source, quality, value, lobby], () => { confirmed.value = false })
function submit() {
  const c = choice.value
  if (!c || incomplete.value) return
  const procurement = !!weapons.value
  emit('submit', { action: action.value, option: c.option, target: procurement ? source.value : c.target,
    region: procurement ? region.value : c.region, value: value.value, quality: procurement ? quality.value : undefined,
    lobby: lobby.value, confirm: true })
  confirmed.value = false
}
</script>

<template>
  <fieldset class="national-order" :disabled="busy">
    <div v-if="defence && ['mobilization', 'service', 'recruitment', 'doctrine'].includes(action)" class="state-note">
      {{ tx('Active personnel', 'V činné službě') }} · {{ amount(defence.activePersonnel) }}
      <small>{{ tx('Reserves', 'Zálohy') }} · {{ amount(defence.reserves ?? 0) }} · {{ tx('Mobilized', 'Mobilizováno') }} {{ amount(defence.mobilizedPersonnel) }}</small>
      <small v-if="action === 'mobilization'">{{ tx('Last month', 'Poslední měsíc') }} · +{{ amount(defence.lastCallups) }} / −{{ amount(defence.lastReleases) }}</small>
      <small v-if="defence.serviceSystem">{{ nationalOption(defence.serviceSystem) }} · {{ defence.doctrine && nationalOption(defence.doctrine) }}</small>
      <small v-if="defence.orders?.reservePercent != null">{{ tx('Reserve target', 'Cílový podíl záloh') }} · {{ defence.orders.reservePercent }} %</small>
    </div>
    <div v-if="defence?.nuclear && ['alert','nuclear','nuclearPolicy'].includes(action)" class="state-note">
      {{ tx('Available stock', 'Dostupné zásoby') }} · {{ amount(defence.nuclear.available) }} · {{ tx('Readiness', 'Pohotovost') }} {{ defence.nuclear.alert }}/3
      <small>{{ defence.nuclear.pledged ? tx('No first use pledged', 'Platí závazek nepoužít jaderné zbraně jako první') : tx('No first use pledge absent', 'Bez závazku nepoužít jaderné zbraně jako první') }}</small>
    </div>
    <label v-if="partners.length > 1">{{ tx('Country', 'Stát') }}
      <CountryField>
        <select v-model="partner" data-testid="national-country">
          <option value="">{{ tx('All countries', 'Všechny státy') }}</option>
          <option v-for="p in partners" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </CountryField>
    </label>
    <label>{{ tx('Instruction', 'Pokyn') }}
      <select v-model="selected" data-testid="national-option" required>
        <option value="" disabled>{{ tx('Choose an instruction', 'Vyber pokyn') }}</option>
        <option v-for="o in visible" :key="o.id" :data-option="o.row.option" :value="o.id">{{ o.title }}</option>
      </select>
    </label>
    <small v-if="action === 'mobilization'">{{ tx('Monthly call-ups and releases depend on funding, training, civilian labour needs and existing commitments.',
                                                  'Povolávání a propouštění probíhá měsíčně podle dostupných peněz, výcviku, potřeb civilní ekonomiky a závazků vojáků.') }}</small>
    <small v-if="action === 'doctrine'">{{ tx('A change requires retraining and suitable forces.', 'Změna vyžaduje přeškolení a odpovídající síly.') }}</small>
    <small v-if="action === 'warEconomy'">{{ tx('A national target across active wars. Conversion is gradual and depends on supply, finances and public support.',
                                                'Cíl platí pro celou zemi během probíhajících válek. Výroba se přizpůsobuje postupně podle zásobování, financí a podpory veřejnosti.') }}</small>
    <small v-if="action === 'messaging'">{{ tx('Applies to all active wars. The effect on support depends on the fighting and casualties.',
                                               'Platí pro všechny probíhající války. Účinek na podporu veřejnosti závisí na intenzitě bojů a ztrátách.') }}</small>
    <small v-if="action === 'emergencyRule'">{{ tx('Reviewed monthly. A declaration requires an invasion, civil conflict, food shortage or severe unrest.',
                                                   'Vyhodnocuje se měsíčně. Podmínkou vyhlášení je invaze, občanský konflikt, nedostatek jídla nebo vážné nepokoje.') }}</small>
    <small v-if="action === 'front'">{{ tx('Staff direct available forces to the selected front subject to supply and access.',
                                           'Štáb upřednostní vybraný úsek při rozdělování dostupných sil. Zohlední dostupnost cest a zásobování.') }}</small>
    <template v-if="weapons && defence">
      <label>{{ tx('Station', 'Umístění') }}
        <select v-model="region" required>
          <option value="" disabled>{{ tx('Choose a region', 'Vyber region') }}</option>
          <option v-for="s in sites" :key="s.region" :value="s.region">{{ place(s.region) }}</option>
        </select>
      </label>
      <label>{{ tx('Crew source', 'Zdroj posádky') }}
        <select v-model="source">
          <option value="Unallocated">{{ tx('Unassigned personnel', 'Nepřidělení vojáci') }}</option>
          <option value="Infantry">{{ tx('Local infantry', 'Místní pěchota') }}</option>
        </select>
      </label>
      <label>{{ tx('Technology level', 'Technologická úroveň') }} (0–100)
        <input v-model.number="quality" type="number" min="0" max="100">
      </label>
      <small>{{ tx('Crew needed / available', 'Posádka / dostupní vojáci') }} · {{ amount(weapons.crewPerUnit * value) }} / {{ amount(crew) }}</small>
      <small>{{ tx('Cost / investment budget', 'Cena / investiční rozpočet') }} · {{ decimal(cost) }} / {{ decimal(defence.budget) }} mil. {{ defence.currency }}</small>
    </template>
    <label v-if="choice?.max != null">
      {{ weapons ? tx('Quantity', 'Počet kusů') : action === 'alert' ? tx('Level', 'Stupeň') :
        action === 'mobilization' ? tx('Reserve target', 'Cílový podíl záloh') : tx('Share', 'Podíl') }}
      ({{ choice.min }}–{{ choice.max }}{{ weapons || action === 'alert' ? '' : ' %' }})
      <input v-model.number="value" data-testid="national-value" type="number" :min="choice.min" :max="choice.max" required>
    </label>
    <label v-if="law.approval && capital != null" class="state-check">
      <input v-model="lobby" type="checkbox" :disabled="capital < 10">
      {{ tx('Negotiate with undecided members', 'Vyjednávat s nerozhodnutými') }} · −10
    </label>
    <p v-if="strike" class="state-error" role="alert">
      {{ tx('Irreversible decision. Civilian casualties, retaliation and international disruption are possible.',
            'Nevratné rozhodnutí. Hrozí civilní oběti, odveta i narušení světového obchodu.') }}
    </p>
    <label v-if="choice" class="state-check">
      <input v-model="confirmed" data-testid="national-confirm" type="checkbox">
      {{ tx('I confirm', 'Potvrzuji') }} · {{ label(choice) }}
    </label>
    <button class="primary" data-testid="national-submit" type="button" :disabled="incomplete" @click="submit">
      {{ strike ? tx('Submit nuclear order', 'Vydat jaderný rozkaz') : tx('Submit decision', 'Předložit rozhodnutí') }}
    </button>
    <template v-if="action === 'procurement'">
      <small v-for="(p,i) in defence?.purchases" :key="i">{{ place(p.regionId) }} · {{ p.quantity }} × {{ nationalOption(p.type) }} · {{ nationalOption(p.status) }}</small>
    </template>
  </fieldset>
</template>

<style scoped>
.national-order { display: grid; gap: 12px; min-width: 0; border: 0; margin: 0; padding: 0 }
.national-order label, .national-order select { min-width: 0; max-width: 100% }
.national-order small { display: block; line-height: 1.55 }
</style>
