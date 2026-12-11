<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { request, type Country, type WorldEvent } from './api'

const props = defineProps<{ worldId: string; selected?: string; countries: Country[]; snapshot: string }>()
const emit = defineEmits<{ open: [entry: WorldEvent] }>()
const metrics = {
  population: 'Population', realOutputUsd: 'Monthly real GDP · million opening USD',
  nominalOutputUsd: 'Monthly GDP · million current USD', priceIndex: 'Consumer prices · opening = 1', employment: 'Employment', support: 'Government support',
  debtUsd: 'Public debt · million current USD', shortfall: 'Food shortfall', energyCoverage: 'Industrial energy coverage',
  births: 'Births', deaths: 'Ordinary deaths', netMigration: 'Net migration',
}
type Metric = keyof typeof metrics
type Observation = Record<Metric, number> & { published: string }
interface Profile {
  id: string
  history: Observation[]
  report: null | {
    children: number; workingAge: number; seniors: number
    priority: string; reason: string; since: string
    pressure?: { stage: string; months: number }
    interest?: { goal: string; partner: string; dependence: number; since: string }
    inputCoverage: number; inputReserve: number; investmentShare: number; education: number; health: number
    milestones: { name: string; adopted: string }[]
  }
}
interface Edition {
  date: string; opening: string; from: string; through: string; total: number; pageSize: number; countries: number
  items: WorldEvent[]; primary: Profile; comparison?: Profile
}
const dialog = ref<HTMLDialogElement>()
const active = ref(false)
const tab = ref<'news' | 'compare'>('news')
const primary = ref('')
const partner = ref('')
const days = ref(7)
const local = ref(false)
const through = ref('')
const page = ref(0)
const revision = ref(0)
const edition = shallowRef<Edition>()
const failed = ref(false)
const busy = ref(false)
const metric = ref<Metric>('population')
const indexed = ref(false)
const months = ref(60)
const sorted = computed(() => [...props.countries].sort((a, b) => a.name.localeCompare(b.name, 'en')))
function name(id: string) { return props.countries.find(c => c.id === id)?.name ?? id }
function show() {
  primary.value = props.selected || props.countries.find(c => c.id === 'CZE')?.id || sorted.value[0]?.id || ''
  if (primary.value === partner.value) partner.value = ''
  through.value = ''
  page.value = 0
  edition.value = undefined
  active.value = true
  dialog.value?.showModal()
}
watch(primary, () => { if (partner.value === primary.value) partner.value = '' })
watch([primary, days, through, local], () => { page.value = 0 })
watch([active, primary, partner, days, through, local, page, revision], async (_, __, cleanup) => {
  if (!active.value) return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  const params = new URLSearchParams({ country: primary.value, days: String(days.value), local: String(local.value), page: String(page.value) })
  if (partner.value) params.set('partner', partner.value)
  if (props.snapshot) params.set('date', props.snapshot)
  if (through.value) params.set('through', through.value)
  failed.value = false
  busy.value = true
  try {
    const data = await request<Edition>('/' + encodeURIComponent(props.worldId) + '/journal?' + params, { signal: controller.signal })
    if (!controller.signal.aborted) edition.value = data
  } catch {
    if (!controller.signal.aborted) failed.value = true
  } finally {
    if (!controller.signal.aborted) busy.value = false
  }
})
function openEntry(entry: WorldEvent) {
  dialog.value?.close()
  emit('open', entry)
}
const number = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const percent = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 1 })
const profiles = computed(() => [edition.value?.primary, edition.value?.comparison].filter((x): x is Profile => !!x))
const chart = computed(() => {
  const dates = [...new Set(profiles.value.flatMap(p => p.history.map(row => row.published)))].sort().slice(-months.value)
  const series = profiles.value.map(p => {
    const data = new Map(p.history.map(row => [row.published, row[metric.value]]))
    const base = data.get(dates[0] ?? '')
    return { name: name(p.id), values: dates.map(date => {
      const value = data.get(date)
      if (!indexed.value || value === undefined) return value
      return base && base > 0 ? 100 * value / base : undefined
    }) }
  })
  const values = series.flatMap(s => s.values.filter((n): n is number => n !== undefined))
  const low = values.length ? Math.min(...values) : 0
  const high = values.length ? Math.max(...values) : 0
  return { dates, low, high, lines: series.map(s => {
    let next = 'M'
    const path = s.values.map((n, i) => {
      if (n === undefined) { next = 'M'; return '' }
      const x = dates.length === 1 ? 320 : 8 + 624 * i / (dates.length - 1)
      const y = high === low ? 90 : 170 - 160 * (n - low) / (high - low)
      const point = next + x + ',' + y + 'l0.01,0'
      next = 'L'
      return point
    }).join(' ')
    return { ...s, path }
  }) }
})
function format(n?: number) {
  if (n === undefined) return '—'
  if (indexed.value) return number.format(n)
  if (metric.value === 'support') return number.format(n) + '%'
  if (['shortfall', 'energyCoverage', 'employment'].includes(metric.value)) return percent.format(n)
  return number.format(n)
}
</script>

<template>
  <button aria-haspopup="dialog" @click="show">Journal</button>
  <Teleport to="body">
    <dialog ref="dialog" aria-labelledby="journal-title" @close="active = false">
      <header>
        <div><small>WORLD 2000 · {{ edition?.date ?? '…' }}</small><h2 id="journal-title">World journal</h2></div>
        <button aria-label="Close journal" @click="dialog?.close()">Close</button>
      </header>
      <div class="controls">
        <button :aria-pressed="tab === 'news'" @click="tab = 'news'">Newspaper</button>
        <button :aria-pressed="tab === 'compare'" @click="tab = 'compare'">Compare &amp; trends</button>
        <select v-model="primary" aria-label="Main country">
          <option v-for="c in sorted" :key="c.id" :value="c.id">{{ c.name }}</option>
        </select>
        <button v-if="!snapshot" @click="through = ''; revision++">Refresh</button>
      </div>
      <div v-if="failed" role="alert">Could not load this edition. <button @click="through = ''; revision++">Retry</button></div>
      <div v-else-if="!edition" role="status">Loading the journal…</div>
      <section v-else-if="tab === 'news'" :aria-busy="busy">
        <div class="controls">
          <select v-model="days" aria-label="Edition length">
            <option :value="1">Daily</option><option :value="7">Weekly</option><option :value="31">31 days</option>
          </select>
          <label>Ending <input
            type="date" :value="through || edition.date" :min="edition.opening" :max="edition.date"
            @change="through = ($event.target as HTMLInputElement).value"
          ></label>
          <label><input v-model="local" type="checkbox"> Only {{ name(primary) }}</label>
        </div>
        <p>{{ edition.from }} – {{ edition.through }} · {{ edition.total }} stories · {{ edition.countries }} countries</p>
        <p v-if="!edition.total">No reports in this edition. Try a longer interval or a different day.</p>
        <article v-for="story in edition.items" :key="story.id">
          <small>{{ name(story.countryId) }} · {{ story.date }}</small>
          <h3><button @click="openEntry(story)">{{ story.title }}</button></h3>
          <p>{{ story.explanation }}</p>
        </article>
        <div v-if="edition.total > edition.pageSize" class="controls">
          <button :disabled="page === 0" @click="page--; dialog?.scrollTo(0, 0)">Previous</button>
          {{ page + 1 }} / {{ Math.ceil(edition.total / edition.pageSize) }}
          <button :disabled="(page + 1) * edition.pageSize >= edition.total" @click="page++; dialog?.scrollTo(0, 0)">Next</button>
        </div>
      </section>
      <section v-else :aria-busy="busy">
        <div class="controls">
          <select v-model="partner" aria-label="Compare with">
            <option value="">Compare with…</option>
            <option v-for="c in sorted" :key="c.id" :value="c.id" :disabled="c.id === primary">{{ c.name }}</option>
          </select>
          <select v-model="metric" aria-label="Chart metric">
            <option v-for="(label, key) in metrics" :key="key" :value="key">{{ label }}</option>
          </select>
          <select v-model="months" aria-label="Chart period">
            <option :value="12">1 year</option><option :value="60">5 years</option><option :value="600">50 years</option>
          </select>
          <label><input v-model="indexed" type="checkbox"> First value = 100</label>
        </div>
        <p v-if="!chart.dates.length">Monthly figures appear after the first month closes.</p>
        <template v-else>
          <div class="chart">
            <div class="legend">
              <strong v-for="line in chart.lines" :key="line.name">{{ line.name }} · {{ format(line.values.at(-1)) }}</strong>
            </div>
            <small>{{ format(chart.high) }}</small>
            <svg viewBox="0 0 640 180" role="img" :aria-label="metrics[metric] + ' by publication date'">
              <path d="M8 10H632M8 90H632M8 170H632" stroke="#394a54" />
              <path
                v-for="line in chart.lines" :key="line.name" :d="line.path" fill="none" stroke="currentColor"
                stroke-linecap="round" stroke-width="3" vector-effect="non-scaling-stroke"
              />
            </svg>
            <small>{{ format(chart.low) }}</small>
            <div class="legend">{{ chart.dates[0] }} <span>{{ chart.dates.at(-1) }}</span></div>
          </div>
          <p v-if="indexed">A positive starting value is required for each indexed series.</p>
          <details>
            <summary>Monthly data by publication date</summary>
            <div class="table-wrap">
              <table>
                <thead><tr><th>Published</th><th v-for="line in chart.lines" :key="line.name">{{ line.name }}</th></tr></thead>
                <tbody><tr v-for="(day, i) in chart.dates" :key="day">
                  <td>{{ day }}</td><td v-for="line in chart.lines" :key="line.name">{{ format(line.values[i]) }}</td>
                </tr></tbody>
              </table>
            </div>
          </details>
        </template>
        <div class="profiles">
          <article v-for="p in profiles" :key="p.id">
            <h3>{{ name(p.id) }}</h3>
            <template v-if="p.report">
              <strong>{{ p.report.priority }}</strong> · since {{ p.report.since }}
              <p>{{ p.report.reason }}</p>
              <p v-if="p.report.pressure" class="pressure">{{ p.report.pressure.stage }} · {{ p.report.pressure.months }} months</p>
              <p v-if="p.report.interest">{{ p.report.interest.goal }} · {{ name(p.report.interest.partner) }}
                <span v-if="p.report.interest.dependence"> · {{ percent.format(p.report.interest.dependence) }} of imports at review</span>
              </p>
              <dl>
                <dt>Under 15 · est.</dt><dd>{{ number.format(p.report.children) }}</dd>
                <dt>15–64 · est.</dt><dd>{{ number.format(p.report.workingAge) }}</dd>
                <dt>65+ · est.</dt><dd>{{ number.format(p.report.seniors) }}</dd>
                <dt>Education coverage</dt><dd>{{ percent.format(p.report.education) }}</dd>
                <dt>Health coverage</dt><dd>{{ percent.format(p.report.health) }}</dd>
                <dt>Investment / GDP</dt><dd>{{ percent.format(p.report.investmentShare) }}</dd>
                <dt>Industrial inputs covered</dt><dd>{{ percent.format(p.report.inputCoverage) }}</dd>
                <dt>Input buffer</dt><dd>{{ number.format(p.report.inputReserve) }} mo.</dd>
              </dl>
              <strong>Technology milestones</strong>
              <p v-if="!p.report.milestones.length">None recorded yet.</p>
              <p v-for="m in p.report.milestones" :key="m.name">{{ m.adopted }} · {{ m.name }}</p>
            </template>
          </article>
        </div>
      </section>
    </dialog>
  </Teleport>
</template>

<style scoped>
dialog { width: min(840px, 96vw); max-width: 96vw; max-height: 92dvh; padding: 0 20px 20px; border: 1px solid #526775; border-radius: 12px; background: var(--panel); color: var(--text); font-size: 14px; line-height: 1.5; overflow-wrap: anywhere; }
dialog::backdrop { background: #041019bc; }
header, .controls, .legend { display: flex; align-items: center; flex-wrap: wrap; gap: 8px; }
header, .legend { justify-content: space-between; }
header { position: sticky; top: 0; background: var(--panel); padding: 16px 0; border-bottom: 1px solid var(--line); z-index: 1; }
.controls { margin: 12px 0; }
select, input { max-width: 100%; }
select { min-width: 0; }
input[type=date] { background: var(--raised); padding: 6px; border: 1px solid var(--line); border-radius: 5px; }
button[aria-pressed=true] { background: #28443e; border-color: #609c8c; color: var(--mint); }
section[aria-busy=true] { opacity: .65; }
article { border-top: 1px solid var(--line); padding: 14px 0; }
small, p, dt { color: #b6c6d0; }
p { margin: 4px 0 8px; }
h3 { font-size: 18px; }
article:first-of-type h3 { font-size: 22px; }
h3 button { color: var(--text); text-align: left; padding: 0; font-weight: 650; border: none; background: none; }
h3 button:hover { color: var(--mint); text-decoration: underline; }
.chart { background: #101c25; padding: 12px 16px; border-radius: 8px; font-variant-numeric: tabular-nums; }
svg { display: block; width: 100%; max-height: 200px; }
strong, path:nth-child(2) { color: var(--mint); }
strong:nth-child(2), path:nth-child(3), .pressure { color: var(--gold); }
.profiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(290px, 100%), 1fr)); gap: 20px; }
.profiles article h3 { font-size: 18px; }
dl { display: grid; grid-template-columns: 1fr auto; gap: 5px; }
dd { margin: 0; text-align: right; }
summary { cursor: pointer; margin: 10px 0; }
.table-wrap { max-height: 260px; overflow: auto; }
table { width: 100%; text-align: right; font-variant-numeric: tabular-nums; }
th, td { padding: 5px; }
@media (max-width: 540px) { dialog { padding: 0 12px 12px; font-size: 13px; } .controls select { flex: 1 1 140px; } }
</style>
