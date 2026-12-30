<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { term } from './actions'
import { chapter, decimal, place, tx } from './catalog'
import { chapters, type Cabinet, type ProgrammeProposal } from './model'
import RegionInset from './RegionInset.vue'

const props = defineProps<{ cabinet: Cabinet }>()
const proposal = defineModel<ProgrammeProposal | null>({ required: true })
const observed = computed(() => props.cabinet.balance)
const rail = computed(() => observed.value?.rail.filter(r => r.quality < .95) ?? [])
const metrics = computed(() => {
  const debt = observed.value?.debtRatio
  const jobs = observed.value?.employment
  const candidates = [
    debt != null && debt > 0 && 'debtRatio',
    jobs != null && jobs < 1 && 'jobs',
    rail.value.length > 0 && 'rail',
  ]
  return candidates.filter((k): k is string => !!k && !props.cabinet.office.goals.some(g =>
    g.metric === k && (g.status === 'open' || g.deadline > props.cabinet.state.date)))
})
const target = ref('')
const region = ref('')
const source = ref('')
const share = ref(5)
const months = ref(12)
const value = ref(0)
const track = computed(() => rail.value.find(r => r.region === region.value))
const sheet = computed(() => props.cabinet.sheets?.[region.value])
const debt = computed(() => target.value === 'debtRatio')
const railway = computed(() => target.value === 'rail')
const current = computed(() => 100 * ((debt.value ? observed.value?.debtRatio :
  railway.value ? track.value?.quality : observed.value?.employment) ?? 0))
const floor = computed(() => debt.value ? 0 : Math.floor(current.value) + 1)
const ceiling = computed(() => debt.value ? Math.min(500, Math.ceil(current.value) - 1) :
  railway.value ? Math.min(100, Math.floor(current.value + 9 + 1e-8)) : 100)
const destination = computed(() => railway.value ? 'Construction' : 'Economy')
const periods = computed(() => railway.value ? [36, 48, 60] : [6, 12, 24, 36, 48, 60])
const sources = computed(() => props.cabinet.finances.chapters?.filter(l => l.total > 0 && chapters.includes(l.id) &&
  (debt.value ? !['Defence','Maintenance','Emergency'].includes(l.id) : l.id !== destination.value)) ?? [])
const amount = computed(() => (sources.value.find(l => l.id === source.value)?.total ?? 0) * share.value / 100)
watch(metrics, list => { if (!list.includes(target.value)) target.value = list[0] ?? '' }, { immediate: true })
watch(rail, list => { if (!track.value) region.value = list[0]?.region ?? '' }, { immediate: true })
watch(sources, list => {
  if (!list.some(l => l.id === source.value)) source.value = list.find(l => l.id === 'Administration')?.id ?? list[0]?.id ?? ''
}, { immediate: true })
watch([target, region], () => {
  value.value = debt.value ? Math.max(floor.value, ceiling.value) : Math.min(ceiling.value, floor.value + (railway.value ? 4 : 0))
  months.value = railway.value ? 48 : 12
}, { immediate: true })
watch([target, region, source, share, months, value, floor, ceiling, amount], () => {
  proposal.value = !target.value || amount.value <= 0 || !Number.isInteger(share.value) || share.value < 1 || share.value > 20 ||
    !Number.isInteger(value.value) || value.value < floor.value || value.value > ceiling.value || railway.value && !track.value ? null : {
      target: target.value, option: source.value, region: railway.value ? region.value : undefined,
      value: value.value, plan: { months: months.value, share: share.value },
    }
}, { immediate: true })
</script>

<template>
  <div data-testid="programme-editor">
    <p v-if="!metrics.length">All measurable priorities are already covered or unavailable.</p>
    <template v-else>
      <label>Commitment
        <select v-model="target" required>
          <option v-for="k in metrics" :key="k" :value="k">{{ term(k) }}</option>
        </select>
      </label>
      <template v-if="railway">
        <label>Region
          <select v-model="region" required>
            <option v-for="r in rail" :key="r.region" :value="r.region">{{ place(r.region) }}</option>
          </select>
        </label>
        <RegionInset
          v-if="sheet" :region="region" :country="sheet" :caption="cabinet.state.id"
          :available="new Set(rail.map(r => r.region))" @pick="id => region = id"
        />
        <small v-if="track?.inProgress">{{ 'Construction in progress' }} · {{ decimal(track.paidUsd) }} / {{ decimal(track.costUsd ?? 0) }} {{ 'million USD' }}</small>
      </template>
      <div class="state-row">
        <small>{{ 'Actual' }} · {{ decimal(current) }} %</small>
        <b>{{ debt ? 'Maximum' : 'Minimum' }} {{ value }} %</b>
      </div>
      <div class="state-fields">
        <label>Target (%)
          <input v-model.number="value" type="number" :min="floor" :max="ceiling" step="1" required>
        </label>
        <label>Months from enactment
          <select v-model.number="months" required>
            <option v-for="n in periods" :key="n" :value="n">{{ n }}</option>
          </select>
        </label>
        <label>From chapter
          <select v-model="source" required>
            <option v-for="s in sources" :key="s.id" :value="s.id">{{ chapter(s.id) }}</option>
          </select>
        </label>
        <label>Share of source chapter (%)
          <input v-model.number="share" type="number" min="1" max="20" required>
        </label>
      </div>
      <div class="state-row">
        <small>{{ debt ? 'Spending cut' : chapter(destination) }}</small>
        <b>{{ decimal(amount) }} {{ 'million' }} {{ cabinet.currency ?? cabinet.state.monetary?.code ?? cabinet.state.partition?.currency }}</b>
      </div>
      <small v-if="debt">The cut applies to the current budget. The target uses debt relative to annual GDP in the budget.</small>
      <small v-else-if="railway">The renewal enters the construction queue. Existing works and road grants take precedence. Only completed repairs count.</small>
      <small v-else>
        {{ tx('This budget pays for retraining for advertised jobs. Graduates can apply the following month. Only people actually hired count towards employment.',
              'Z letošního rozpočtu se hradí rekvalifikace na volná místa. Absolventi se o ně mohou ucházet příští měsíc. Započtou se až při skutečném nástupu.') }}
      </small>
    </template>
  </div>
</template>
