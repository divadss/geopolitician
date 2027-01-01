<script setup lang="ts">
import { computed, onDeactivated, ref, watch } from 'vue'
import CountryField from '../CountryField.vue'
import { passageName } from '../passage-name'
import { durationLabel } from '../format'
import ProtestReport from './ProtestReport.vue'
import DecisionValue from './DecisionValue.vue'
import EquipmentIcon from '../EquipmentIcon.vue'
import { isEquipmentSymbol } from '../equipment-icons'
import { amount, dated, decimal, place, tx } from './catalog'
import { nationalOption, instructionHelp } from './national'
import type { Decision, DecisionChoice, Defence, Legal, PublicOrder } from './model'

const props = defineProps<{ law: Legal; publicOrder?: PublicOrder; initialOption?: string; defence?: Defence; busy: boolean; capital?: number }>()
const emit = defineEmits<{ submit: [decision: Decision] }>()
const selected = ref('')
const confirmed = ref(false)
const lobby = ref(false)
onDeactivated(() => { confirmed.value = false; lobby.value = false })
const value = ref(0)
const region = ref('')
const source = ref('Unallocated')
const quality = ref(50)
const action = computed(() => props.law.id)
const key = (o: DecisionChoice) => JSON.stringify([o.option, o.target, o.region, o.partner])
const label = (o: DecisionChoice) => [o.partner && place(o.partner), o.passage ? passageName(o.passage) : o.region && place(o.region), nationalOption(o.option)]
  .filter(Boolean).join(' · ')
const options = computed(() => props.law.choices?.map(row => {
  const branch = action.value === 'procurement' ? props.defence?.offers.find(o => o.type === row.option)?.branch : undefined
  const unavailable = branch && !props.defence?.sites?.some(s => s.branches.includes(branch))
  return { row, id: key(row), unavailable, title: label(row) + (unavailable ? tx(' — no base', ' — chybí základna') : '') }
}) ?? [])
// A country can have multiple instructions. Picking it only narrows the list.
const partner = ref('')
const partners = computed(() => [...new Set(options.value.flatMap(o => o.row.partner ? [o.row.partner] : []))]
  .map(id => ({ id, name: place(id) })).sort((a, b) => a.name.localeCompare(b.name)))
const visible = computed(() => action.value === 'seaPassage'
  ? options.value.filter(o => (o.row.partner ?? '') === partner.value)
  : partner.value ? options.value.filter(o => o.row.partner === partner.value) : options.value)
const choice = computed(() => visible.value.find(o => o.id === selected.value)?.row)
const active = computed(() => options.value.find(o => o.row.active)?.row)
const standing = computed(() => options.value.find(o => o.row.standing &&
  (!choice.value?.passage || o.row.passage === choice.value.passage))?.row)
const unchanged = computed(() => {
  const c = choice.value
  return !!c && (c.standing || c.instruction === value.value || (action.value === 'levy' && c.observed === value.value))
})
watch(partners, items => {
  if (items.length < 2 || !items.some(p => p.id === partner.value)) partner.value = ''
})
watch(partner, () => { if (!choice.value) selected.value = '' })
const strike = computed(() => action.value === 'nuclear' && choice.value && choice.value.option !== 'restraint')
const weapons = computed(() => action.value === 'procurement' ? props.defence?.offers.find(e => e.type === choice.value?.option) : null)
const sites = computed(() => props.defence?.sites?.filter(s => weapons.value && s.branches.includes(weapons.value.branch)) ?? [])
const site = computed(() => sites.value.find(s => s.region === region.value))
const crew = computed(() => (source.value === 'Infantry' ? site.value?.infantry : site.value?.unallocated) ?? 0)
const unitCost = computed(() => (weapons.value?.price ?? 0) * (0.5 + quality.value / 100))
const cost = computed(() => unitCost.value * value.value)
const production = computed(() => weapons.value?.lines?.find(l => l.grade >= quality.value))
const months = computed(() => Math.max(weapons.value?.instalments ?? 1,
  production.value ? Math.ceil(cost.value / production.value.capacity) : 1) + (production.value?.foreign ? 1 : 0))
const qualityLimit = computed(() => Math.min(weapons.value?.qualityLimit ?? 100,
  weapons.value?.lines?.at(-1)?.grade ?? 100))
const payment = computed(() => cost.value / months.value)
const capacity = computed(() => {
  if (!weapons.value || !props.defence || !site.value || unitCost.value <= 0) return 0
  if (weapons.value.lines && !production.value) return 0
  const limit = production.value ? Math.floor(180 * production.value.capacity / unitCost.value) : Infinity
  const minTerm = weapons.value.instalments + (production.value?.foreign ? 1 : 0)
  const funds = production.value && props.defence.budget >= production.value.capacity
    ? limit : Math.floor((props.defence.budget + 1e-9) * minTerm / unitCost.value)
  return Math.min(choice.value?.max ?? 0, Math.floor(crew.value / weapons.value.crewPerUnit), funds, limit)
})
const guidance = computed(() => instructionHelp(action.value, choice.value?.option))
const numberLabel = computed(() => {
  if (!choice.value || choice.value.max == null) return ''
  if (action.value === 'operationPause') return durationLabel(value.value, 'day')
  if (action.value === 'lossBrake') return amount(value.value)
  return weapons.value ? amount(value.value) + tx(' units', ' ks') :
    value.value + (action.value === 'alert' ? '/3' : ' %')
})
const incomplete = computed(() => {
  const c = choice.value
  if (!c || props.busy || !confirmed.value || props.law.obstacle || unchanged.value) return true
  if (c.max != null && (!Number.isInteger(value.value) || value.value < c.min || value.value > c.max)) return true
  if (action.value === 'procurement') return !weapons.value || !region.value || !Number.isInteger(quality.value) ||
    quality.value < 0 || quality.value > qualityLimit.value || value.value > capacity.value
  return false
})
watch(selected, () => {
  const c = choice.value
  value.value = c?.max != null ? Math.min(c.max, Math.max(c.min, c.instruction ?? c.current ?? c.min)) : 0
  region.value = ''
  source.value = 'Unallocated'
  quality.value = Math.min(50, qualityLimit.value)
})
watch(() => props.initialOption, preselect => {
  if (preselect && action.value === 'levy')
    selected.value = options.value.find(o => o.row.option === preselect)?.id ?? ''
}, { immediate: true })
watch(region, () => {
  if (site.value && weapons.value && site.value.unallocated < weapons.value.crewPerUnit && site.value.infantry >= weapons.value.crewPerUnit)
    source.value = 'Infantry'
  else source.value = 'Unallocated'
})
watch(() => props.capital, points => { if (points == null || points < 10) lobby.value = false })
watch(() => choice.value && JSON.stringify(choice.value), (_, previous) => {
  if (!choice.value && previous) selected.value = ''
  confirmed.value = false
})
watch([partner, selected, region, source, quality, value, lobby, cost, capacity, qualityLimit, unchanged], () => { confirmed.value = false })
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
      <small>{{ tx('Reserves', 'Zálohy') }} · {{ defence.reserves == null ? '—' : amount(defence.reserves) }} · {{ tx('Mobilized', 'Mobilizováno') }} {{ amount(defence.mobilizedPersonnel) }}</small>
      <small v-if="action === 'mobilization'">{{ tx('Last month', 'Poslední měsíc') }} · +{{ amount(defence.lastCallups) }} / −{{ amount(defence.lastReleases) }}</small>
      <small v-if="defence.serviceSystem">{{ nationalOption(defence.serviceSystem) }}</small>
      <small v-if="defence.doctrine">{{ tx('Doctrine in use', 'Uplatňovaná doktrína') }} · {{ nationalOption(defence.doctrine) }}</small>
      <small v-if="action === 'doctrine' && defence.orders?.doctrine && defence.orders.doctrine !== defence.doctrine">
        {{ tx('Ordered doctrine', 'Nařízená doktrína') }} · {{ nationalOption(defence.orders.doctrine) }}
        <template v-if="defence.orders.doctrineOrderedOn"> · {{ dated(defence.orders.doctrineOrderedOn) }}</template>
      </small>
      <small v-if="defence.orders?.reservePercent != null">{{ tx('Reserve target', 'Cílový podíl záloh') }} · {{ defence.orders.reservePercent }} %</small>
    </div>
    <div v-if="defence?.nuclear && ['alert','nuclear','nuclearPolicy'].includes(action)" class="state-note">
      {{ tx('Available stock', 'Dostupné zásoby') }} · {{ amount(defence.nuclear.available) }} · {{ tx('Readiness', 'Pohotovost') }} {{ defence.nuclear.alert }}/3
      <small>{{ defence.nuclear.pledged ? tx('No first use pledged', 'Platí závazek nepoužít jaderné zbraně jako první') : tx('No first use pledge absent', 'Bez závazku nepoužít jaderné zbraně jako první') }}</small>
    </div>
    <label v-if="partners.length > 1">{{ tx('Country', 'Stát') }}
      <CountryField>
        <select v-model="partner" :aria-label="tx('Country', 'Stát')" data-testid="national-country">
          <option value="">{{ action === 'seaPassage' ? tx('General policy', 'Obecné pokyny') : tx('All countries', 'Všechny státy') }}</option>
          <option v-for="p in partners" :key="p.id" :value="p.id">{{ p.name }}</option>
        </select>
      </CountryField>
    </label>
    <small v-if="action === 'seaPassage'">
      {{ tx('Select a country for a targeted ban. Staff apply the policy monthly until changed or this government leaves office.',
            'Pro cílený zákaz vyberte stát. Správa uplatňuje pokyn měsíčně i ve vaší nepřítomnosti do změny nebo konce mandátu.') }}
    </small>
    <ProtestReport v-if="publicOrder && ['unrestStrategy', 'unrestOnce', 'curfew'].includes(action)" :order="publicOrder" />
    <small v-if="action === 'unrestStrategy'">{{ tx('Applies while you are away until changed or this government leaves office.',
                                                    'Platí i ve vaší nepřítomnosti do změny pokynu nebo konce mandátu vlády.') }}</small>
    <small v-if="action === 'unrestOnce'">{{ tx('Overrides the standing policy at the next monthly review only. Expires even if calm.',
                                                'Má přednost před trvalou strategií jen při nejbližším měsíčním vyhodnocení. Vyprší i v případě klidu.') }}</small>
    <div v-if="standing || active" class="instruction-status">
      <small v-if="active && action === 'strategy'">
        {{ tx('Current priority', 'Současná priorita') }} · <b>{{ nationalOption(active.option) }}</b>
      </small>
      <small v-if="standing">
        {{ tx('Standing instruction', 'Platný pokyn') }} · <b>{{ standing.option === 'automatic' ? tx('Automatic', 'Automatické řízení') : label(standing) }}</b>
      </small>
    </div>
    <label>{{ tx('Instruction', 'Pokyn') }}
      <select v-model="selected" data-testid="national-option" required>
        <option value="" disabled>{{ tx('Choose an instruction', 'Vyberte pokyn') }}</option>
        <option v-for="o in visible" :key="o.id" :data-option="o.row.option" :disabled="!!o.unavailable" :value="o.id">{{ o.title }}</option>
      </select>
    </label>
    <small v-if="guidance" class="instruction-help">{{ guidance }}</small>
    <small v-if="action === 'mobilization'">{{ tx('Monthly call-ups and releases depend on funding, training, civilian labour needs and existing commitments.',
                                                  'Povolávání a propouštění probíhá měsíčně podle dostupných peněz, výcviku, potřeb civilní ekonomiky a závazků vojáků.') }}</small>
    <small v-if="action === 'doctrine'">{{ tx('Retraining starts when the order takes effect. Adoption also depends on command readiness and battlefield conditions.', 'Výcvik začíná účinností pokynu. Zavedení doktríny závisí i na připravenosti velení a situaci na frontě.') }}</small>
    <small v-if="action === 'warEconomy'">{{ tx('For all active wars. Production shifts in stages after combat begins, subject to supply, financing and public support.',
                                                'Pro všechny probíhající války. Po začátku bojů se výroba mění po etapách podle zásobování, financí a podpory veřejnosti.') }}</small>
    <small v-if="action === 'messaging'">{{ tx('Applies to all active wars. The effect on support depends on the fighting and casualties.',
                                               'Platí pro všechny probíhající války. Účinek na podporu veřejnosti závisí na intenzitě bojů a ztrátách.') }}</small>
    <small v-if="action === 'prevention'">{{ tx('Prioritise one type of protection in public investment. Funding depends on cash reserves.',
                                                'Vyberte prioritu veřejných investic. Financování závisí na hotovostních rezervách.') }}</small>
    <small v-if="action === 'disasterResponse'">{{ tx('Standing instructions apply while you are away. Automatic response draws on reserves when needed. A constitutional emergency is reviewed separately.',
                                                      'Pokyn platí i ve vaší nepřítomnosti. Automatická reakce podle potřeby čerpá rezervy. O nouzovém stavu se rozhoduje samostatně.') }}</small>
    <small v-if="action === 'emergencyRule'">{{ tx('Reviewed monthly. A declaration requires an invasion, civil conflict, food shortage, major disaster or severe unrest.',
                                                   'Vyhodnocuje se měsíčně. Podmínkou vyhlášení je invaze, občanský konflikt, nedostatek jídla, rozsáhlá pohroma nebo vážné nepokoje.') }}</small>
    <small v-if="action === 'front'">{{ tx('Staff direct available forces to the selected front subject to supply and access.',
                                           'Štáb upřednostní vybraný úsek při rozdělování dostupných sil. Zohlední dostupnost cest a zásobování.') }}</small>
    <template v-if="weapons && defence">
      <div class="equipment-terms">
        <EquipmentIcon v-if="isEquipmentSymbol(weapons.type)" :kind="weapons.type" />
        <span>{{ nationalOption(weapons.branch) }}
          <small>{{ tx('Crew per unit', 'Posádka na kus') }} · {{ amount(weapons.crewPerUnit) }}</small>
        </span>
        <span>{{ decimal(unitCost) }} {{ tx('m', 'mil.') }} {{ defence.currency }}
          <small>{{ tx('Unit price', 'Cena za kus') }}</small>
        </span>
      </div>
      <label>{{ tx('Station', 'Umístění') }}
        <select v-model="region" required>
          <option value="" disabled>{{ tx('Choose a region', 'Vyberte region') }}</option>
          <option v-for="s in sites" :key="s.region" :value="s.region">{{ place(s.region) }}</option>
        </select>
      </label>
      <label>{{ tx('Crew source', 'Zdroj posádky') }}
        <select v-model="source">
          <option value="Unallocated">{{ tx('Unassigned personnel', 'Nepřidělení vojáci') }}{{ site ? ' · ' + amount(site.unallocated) : '' }}</option>
          <option value="Infantry">{{ tx('Local infantry', 'Místní pěchota') }}{{ site ? ' · ' + amount(site.infantry) : '' }}</option>
        </select>
      </label>
      <DecisionValue v-model="quality" :min="0" :max="qualityLimit" level :label="tx('Technology level', 'Technologická úroveň')" />
      <small class="instruction-help">{{ tx('The available level depends on domestic capabilities and current suppliers.',
                                            'Dostupnou úroveň určuje domácí průmysl a přístup k zahraničním dodavatelům.') }}</small>
    </template>
    <label v-if="weapons && choice?.max != null">
      {{ tx('Quantity', 'Počet kusů') }} <template v-if="site">· {{ tx('Available', 'Lze objednat') }} {{ amount(capacity) }}</template>
      <input v-model.number="value" data-testid="national-value" type="number" :min="choice.min" :max="site ? capacity : choice.max" required>
    </label>
    <label v-else-if="choice?.max != null && ['operationPause', 'lossBrake'].includes(action)">
      {{ nationalOption(choice.option) }}
      <input v-model.number="value" data-testid="national-value" type="number" :min="choice.min" :max="choice.max" required>
    </label>
    <DecisionValue
      v-else-if="choice?.max != null" v-model="value" test-id="national-value" :min="choice.min" :max="choice.max"
      :current="choice.observed ?? (action === 'alert' ? choice.current : undefined)" :standing="choice.instruction"
      :level="action === 'alert'" :label="action === 'alert' ? tx('Level', 'Stupeň') :
        action === 'mobilization' ? tx('Reserve target', 'Cílový podíl záloh') : nationalOption(choice.option)"
    />
    <template v-if="weapons && defence && value > 0 && quality >= 0 && quality <= qualityLimit">
      <p v-if="weapons.lines && !production" role="status">{{ tx('No suitable production line available.', 'Žádný dostupný výrobce nemá vhodný provoz.') }}</p>
      <dl class="office-ledger">
        <div v-if="production">
          <dt>{{ production.foreign ? tx('Import', 'Dovoz') : tx('Domestic production','Domácí výroba') }}</dt>
          <dd>{{ place(production.supplier) }} · {{ place(production.plant) }}</dd>
        </div>
        <div v-if="site">
          <dt>{{ tx('Crew needed / available', 'Posádka / dostupní vojáci') }}</dt>
          <dd :class="{ 'state-negative': weapons.crewPerUnit * value > crew }">{{ amount(weapons.crewPerUnit * value) }} / {{ amount(crew) }}</dd>
        </div>
        <div>
          <dt>{{ tx('Monthly payment / budget', 'Měsíční splátka / rozpočet') }}</dt>
          <dd :class="{ 'state-negative': payment > defence.budget }">{{ decimal(payment) }} / {{ decimal(defence.budget) }} mil. {{ defence.currency }}</dd>
        </div>
        <div>
          <dt>{{ tx('Total price', 'Cena celkem') }} · {{ durationLabel(months, 'month') }}</dt>
          <dd>{{ decimal(cost) }} mil. {{ defence.currency }}</dd>
        </div>
      </dl>
      <small v-if="months > 1">
        {{ tx('Delivery follows the last payment. Loss of funding, crew or base cancels the order. Earlier payments are not refunded.',
              'K převzetí dojde po poslední splátce. Při ztrátě financování, posádky či základny zakázka končí. Uhrazené splátky se nevracejí.') }}
      </small>
    </template>
    <p v-if="unchanged" class="state-note" role="status">
      {{ tx('Already in force. Choose a different instruction or value.', 'Toto už platí. Vyberte jiný pokyn nebo hodnotu.') }}
    </p>
    <label v-else-if="law.approval && capital != null" class="state-check">
      <input v-model="lobby" type="checkbox" :disabled="capital < 10">
      <span>{{ tx('Negotiate with undecided members', 'Jednat s nerozhodnutými členy') }} · {{ tx('Political capital', 'Politický kapitál') }} −10</span>
    </label>
    <p v-if="strike" class="state-error" role="alert">
      {{ tx('Irreversible decision. Civilian casualties, retaliation and international disruption are possible.',
            'Nevratné rozhodnutí. Hrozí civilní oběti, odveta i narušení světového obchodu.') }}
    </p>
    <label v-if="choice && !unchanged" class="state-check">
      <input v-model="confirmed" data-testid="national-confirm" type="checkbox">
      <span>
        {{ tx('I confirm', 'Potvrzuji') }} · {{ label(choice) }}<b v-if="numberLabel"> · {{ numberLabel }}</b>
        <template v-if="weapons && site"> · {{ place(site.region) }} · {{ source === 'Infantry' ? tx('Local infantry', 'Místní pěchota') : tx('Unassigned personnel', 'Nepřidělení vojáci') }}</template>
      </span>
    </label>
    <button class="primary" data-testid="national-submit" type="button" :disabled="incomplete" @click="submit">
      {{ strike ? tx('Submit nuclear order', 'Vydat jaderný rozkaz') : tx('Submit decision', 'Předložit rozhodnutí') }}
    </button>
    <template v-if="action === 'procurement'">
      <small v-for="(p,i) in defence?.purchases" :key="i">{{ place(p.regionId) }} · {{ p.quantity }} × {{ nationalOption(p.type) }} · {{ nationalOption(p.status) }}
        · {{ p.paid }}/{{ p.instalments }} <template v-if="p.held"> · {{ tx('On hold','Pozastaveno') }}</template></small>
    </template>
  </fieldset>
</template>

<style scoped>
.national-order { display: grid; gap: 12px; min-width: 0; border: 0; margin: 0; padding: 0 }
.national-order label, .national-order select { min-width: 0; max-width: 100% }
.equipment-terms { display: flex; flex-wrap: wrap; align-items: center; gap: .75em; padding-block: .4em; border-bottom: 1px solid var(--line); font-variant-numeric: tabular-nums }
.equipment-terms > span:last-child { margin-left: auto; text-align: right }
.equipment-terms .equipment-icon { background: #19333c }
.instruction-status { display: flex; flex-wrap: wrap; gap: .3em 1.3em }
.instruction-status b { color: var(--text) }
.national-order small { display: block; line-height: 1.55 }
.national-order .instruction-help { border-left: 2px solid var(--gold); padding-left: .85em; line-height: 1.55 }
</style>
