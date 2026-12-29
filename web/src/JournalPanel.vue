<script setup lang="ts">
import CountryField from './CountryField.vue'
import { reportText } from './observer/reports'
import { t } from './observer/locale'
import { durationLabel, numberFormat } from './format'
import { chartMetric, federalMetric, metrics, type Metric } from './observer/trend-metrics'
import { displayCountry, prefs, priority, importance } from './observer/preferences'
import MigrationReports from './observer/MigrationReports.vue'
import Spark from './observer/AtlasSpark.vue'
import { rankingKey } from './observer/atlas'
import { computed, inject, defineAsyncComponent, nextTick, onUnmounted, ref, shallowRef, watch } from 'vue'
import { request, type Country, type WorldRecord, type WorldEvent } from './api'

import type { Indicator } from './rankings'
import type { Society } from './SocietyPanel.vue'
const loadRankings = () => import('./CountryRankings.vue')
const CountryRankings = defineAsyncComponent(loadRankings)
const WorldChronicle = defineAsyncComponent(() => import('./WorldChronicle.vue'))
const SocietyPanel = defineAsyncComponent(() => import('./SocietyPanel.vue'))
const { data: rankings, failed: rankingError, refresh, tableOpen: rankingsOpen } = inject(rankingKey)!

const props = defineProps<{ worldId: string; selected?: string; countries: Country[]; snapshot: string; period: string; records?: WorldRecord[] | null }>()
const emit = defineEmits<{ open: [entry: WorldEvent]; inspect: [id: string]; map:[key:Indicator] }>()
type Observation = Record<Exclude<Metric, 'gdp' | 'realGdp' | 'populationGrowth' | 'perCapita' | 'annualGdp' | 'growth' | 'inflation'>, number> & { published: string; parties?: {id:string; name:string; support:number}[] }
interface Profile {
  id: string
  name?: string
  history: Observation[]
  report: null | {
    society?: Society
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
  sections: { name: string; lead: WorldEvent; count: number }[]
  items: WorldEvent[]; primary: Profile; comparison?: Profile
}
const dialog = ref<HTMLDialogElement>()
const active = ref(false)
watch(() => active.value && tab.value === 'ranks', open => {
  rankingsOpen.value = open
  if (open) refresh(true)
})
onUnmounted(() => { rankingsOpen.value = false })
type Tab = 'news' | 'compare' | 'ranks' | 'chronicle' | 'society'
const primary = ref('')
const partner = ref('')
const tab = ref<Tab>('news')
const traceId = ref('')
const chain = shallowRef<{ links: WorldEvent[]; complete: boolean }>()
const traceError = ref(false)
const cursor = ref<number>()
function comparePair(first: string, second: string, indicator: Indicator) {
  const selectedMetric = chartMetric(indicator)
  if (!selectedMetric) return
  metric.value = selectedMetric
  indexed.value = false
  primary.value = first
  partner.value = second
  tab.value = 'compare'
}
function trace(id: string) {
  traceId.value = id
  dialog.value?.scrollTo(0, 0)
}
watch([tab, primary, active, () => props.snapshot], () => { traceId.value = '' })
watch(traceId, async (id, _, cleanup) => {
  chain.value = undefined
  traceError.value = false
  if (!id) return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  const params = new URLSearchParams({ eventId: id })
  if (props.snapshot) params.set('date', props.snapshot)
  try {
    const data = await request<{ links: WorldEvent[]; complete: boolean }>(
      '/' + encodeURIComponent(props.worldId) + '/causes?' + params, { signal: controller.signal })
    if (!controller.signal.aborted) chain.value = data
  } catch {
    if (!controller.signal.aborted) traceError.value = true
  }
})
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
const sorted = computed(() => [...props.countries].sort((a, b) => displayCountry(a).localeCompare(displayCountry(b), prefs.language)))
const federations = computed(() => [edition.value?.primary, edition.value?.comparison]
  .flatMap(p => p?.name ? [{ id: p.id, name: p.name }] : []))
function name(id: string) {
  const country = props.countries.find(c => c.id === id) ?? federations.value.find(f => f.id === id)
  return country ? displayCountry(country) : (id || 'World')
}
const organization = ref('')
const rankingToolsOpen = ref(false)
function ranks(org:string) { show('ranks'); organization.value=org }
function trend(key: Indicator) { show('compare'); comparePair(props.selected || primary.value,'',key) }
async function chainOf(id:string) { show('news'); await nextTick(); trace(id) }
defineExpose({ show, ranks, trend, chainOf })
const mounted = ref(false)
function show(start: Tab) {
  mounted.value = true
  organization.value=''
  tab.value = start
  if (!primary.value || start !== 'ranks' && !partner.value) primary.value = props.selected || props.countries.find(c => c.id === 'CZE')?.id || sorted.value[0]?.id || ''
  if (primary.value === partner.value) partner.value = ''
  if (start === 'compare' && !partner.value) through.value = ''
  active.value = true
  dialog.value?.showModal()
  dialog.value?.scrollTo(0, 0)
}
watch(tab, () => dialog.value?.scrollTo(0, 0))
watch(primary, () => { if (partner.value === primary.value) partner.value = '' })
watch([primary, days, through, local], () => { page.value = 0 })
watch([active, () => props.period, () => tab.value === 'ranks', () => months.value === Infinity, primary, partner, days, through, local, page, revision], async (_, __, cleanup) => {
  if (!active.value || tab.value === 'ranks') return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  if (tab.value !== 'chronicle' && (edition.value?.primary.id !== primary.value ||
    edition.value?.comparison?.id !== (partner.value || undefined))) edition.value = undefined
  const params = new URLSearchParams({ country: primary.value, days: String(days.value), local: String(local.value), page: String(page.value) })
  if (months.value === Infinity) params.set('fullHistory', 'true')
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
const number = numberFormat({ maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const profiles = computed(() => [edition.value?.primary, edition.value?.comparison].filter((x): x is Profile => !!x))
const partyLines = computed(()=>{
  const rows=edition.value?.primary.history.slice(-months.value) ?? []
  return (rows.at(-1)?.parties ?? []).map(p=>({...p, values:rows.flatMap(h=>h.parties?.filter(a=>a.id===p.id).map(a=>a.support) ?? [])}))
})
function chartX(index: number, count: number) {
  return count < 2 ? 320 : 8 + 624 * index / (count - 1)
}
const chart = computed(() => {
  const dates = [...new Set(profiles.value.flatMap(p => p.history.map(row => row.published)))].sort().slice(-months.value)
  const series = profiles.value.map(p => {
    const data = new Map<string, number | undefined>()
    const byDate = new Map(p.history.map(row => [row.published, row]))
    for (const [i, row] of p.history.entries()) {
      const prior = byDate.get((Number(row.published.slice(0, 4)) - 1) + row.published.slice(4))
      const change = (a: number, b?: number) => b && b > 0 ? a / b - 1 : undefined
      const key = metric.value
      let value: number | undefined
      if (key === 'gdp') value = row.nominalOutputUsd * 12
      else if (key === 'realGdp') value = row.realOutputUsd * 12
      else if (key === 'populationGrowth') value = change(row.population, prior?.population)
      else if (key === 'growth') value = change(row.realOutputUsd, prior?.realOutputUsd)
      else if (key === 'inflation') value = change(row.priceIndex, prior?.priceIndex)
      else if (key === 'perCapita') value = row.population > 0 ? row.nominalOutputUsd * 12e6 / row.population : undefined
      else if (key === 'annualGdp') {
        const window = p.history.slice(Math.max(0, i - 11), i + 1)
        const first = new Date(window[0]!.published)
        first.setUTCMonth(first.getUTCMonth() + 11)
        if (window.length === 12 && first.toISOString().slice(0, 10) === row.published) {
          value = window.reduce((sum, item) => sum + item.nominalOutputUsd, 0)
        }
      } else value = row[key]
      data.set(row.published, value)
    }
    const base = dates.map(d => data.get(d)).find(n => n !== undefined)
    return { name: name(p.id), values: dates.map(date => {
      const value = data.get(date)
      if (!indexed.value || value === undefined) return value
      return base && base > 0 ? 100 * value / base : undefined
    }) }
  })
  const values = series.flatMap(s => s.values.filter((n): n is number => n !== undefined))
  const low = values.length ? Math.min(...values) : 0
  const high = values.length ? Math.max(...values) : 0
  return { dates, low, high, available: values.length > 0, lines: series.map(s => {
    let next = 'M'
    const path = s.values.map((n, i) => {
      if (n === undefined) { next = 'M'; return '' }
      const x = chartX(i, dates.length)
      const y = high === low ? 90 : 170 - 160 * (n - low) / (high - low)
      const point = next + x + ',' + y + 'l0.01,0'
      next = 'L'
      return point
    }).join(' ')
    return { ...s, path }
  }) }
})
watch(chart, () => { cursor.value = undefined })
const point = computed(() => cursor.value ?? chart.value.dates.length - 1)
const cursorX = computed(() => chartX(point.value, chart.value.dates.length))
function choosePoint(event: MouseEvent) {
  const { left, width } = (event.currentTarget as SVGSVGElement).getBoundingClientRect()
  const fraction = ((event.clientX - left) * 640 / width - 8) / 624
  cursor.value = Math.round(Math.max(0, Math.min(1, fraction)) * (chart.value.dates.length - 1))
}
const playerEvents = shallowRef<WorldEvent[]>([])
watch([active, tab, primary, () => props.snapshot, revision], async (_, __, cleanup) => {
  playerEvents.value = []
  if (!active.value || tab.value !== 'compare' || !primary.value || props.worldId !== 'world-2000') return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  const params = new URLSearchParams({ country: primary.value })
  if (props.snapshot) params.set('date', props.snapshot)
  const data = await request<WorldEvent[]>('/' + props.worldId + '/interventions/history?' + params,
    { signal: controller.signal }).catch(() => [])
  if (!controller.signal.aborted) playerEvents.value = data
})
const monthPositions = computed(() => {
  const dates = chart.value.dates
  return new Map(dates.map((date, i) => [date.slice(0,7), chartX(i, dates.length)]))
})
function plot(events: WorldEvent[]) {
  return events.flatMap(e => {
    const x = monthPositions.value.get(e.date.slice(0,7))
    return x === undefined ? [] : [{ ...e, x }]
  })
}
const markers = computed(() => plot(playerEvents.value))
const stories = computed(() => plot(edition.value?.items.filter(e =>
  e.countryId === primary.value && e.type !== 'player_intervention') ?? []))

const tableOpen = ref(false)
const scrollTop = ref(0)
const rowHeight = 36
const monthly = computed(() => {
  const dates = chart.value.dates
  const start = dates.length <= 120 ? 0 : Math.min(dates.length - 24, Math.max(0, Math.floor(scrollTop.value / rowHeight) - 8))
  const end = dates.length <= 120 ? dates.length : Math.min(dates.length, start + 24)
  return { start, before: start * rowHeight, after: (dates.length - end) * rowHeight, dates: dates.slice(start, end) }
})
function toggleTable(event: Event) {
  tableOpen.value = (event.target as HTMLDetailsElement).open
  scrollTop.value = 0
}
function format(n?: number) {
  if (n === undefined) return '—'
  if (indexed.value) return number.format(n)
  if (metric.value === 'support') return percent.format(n/100)
  if (['shortfall', 'energyCoverage', 'employment', 'growth', 'populationGrowth', 'inflation'].includes(metric.value)) return percent.format(n)
  return number.format(n)
}
</script>

<template>
  <Teleport to="body">
    <dialog ref="dialog" class="journal" :data-section="tab" :class="{ wide: tab === 'ranks' }" aria-labelledby="journal-title" @close="active = !!dialog?.open">
      <template v-if="mounted">
        <header>
          <div class="mast"><h2 id="journal-title">World journal</h2><small>WORLD 2000 · {{ tab === 'ranks' ? 'RANKINGS' : edition?.date ?? '…' }}</small></div>
          <button aria-label="Close journal" @click="dialog?.close()">Close</button>
        </header>
        <div class="journal-bar">
          <nav aria-labelledby="journal-title">
            <button :aria-pressed="tab === 'news'" @click="tab = 'news'">Newspaper</button>
            <button :aria-pressed="tab === 'compare'" @click="tab = 'compare'">Compare &amp; trends</button>
            <button :aria-pressed="tab === 'ranks'" @click="tab = 'ranks'">Rankings</button>
            <button :aria-pressed="tab === 'society'" @click="tab = 'society'">Society</button>
            <button :aria-pressed="tab === 'chronicle'" @click="tab = 'chronicle'">Chronicle</button>
          </nav>
          <div class="journal-tools">
            <CountryField v-if="tab !== 'ranks'">
              <select v-model="primary" aria-label="Main country">
                <option v-for="c in [...federations, ...sorted]" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
              </select>
            </CountryField>
            <button v-else class="ranking-tools-toggle" :aria-expanded="rankingToolsOpen" @click="rankingToolsOpen = !rankingToolsOpen">
              {{ rankingToolsOpen ? 'Close tools' : 'Ranking tools' }}
            </button>
            <button v-if="!snapshot" @click="through = ''; tab === 'ranks' ? refresh() : revision++">Refresh</button>
          </div>
        </div>
        <section v-if="traceId" aria-label="Chain of events">
          <button @click="traceId = ''">← Back</button>
          <p v-if="traceError" role="alert">This record is unavailable.</p>
          <p v-else-if="!chain">Loading linked events…</p>
          <template v-else>
            <p v-if="!chain.complete">Earlier links are unavailable or outside this view.</p>
            <p v-if="chain.links.length>1">Follow the arrows to earlier causes</p>
            <article v-for="(link, i) of chain.links" :key="link.id" class="cause-step">
              <small>{{ i + 1 }} / {{ chain.links.length }} · {{ link.date }} · {{ name(link.countryId) }}</small>
              <h3><button @click="openEntry(link)">{{ link.title }}</button></h3>
              <p>{{ reportText(link.explanation) }}</p>
            </article>
          </template>
        </section>
        <KeepAlive>
          <CountryRankings
            v-if="active && tab === 'ranks'" :selected="selected" :data="rankings" :failed="rankingError" :tools-open="rankingToolsOpen"
            :records="records" :organization="organization" @map="dialog?.close();emit('map',$event)" @refresh="refresh()" @inspect="dialog?.close(); emit('inspect', $event)" @compare="comparePair"
          />
        </KeepAlive>
        <template v-if="active && tab !== 'ranks'">
          <div v-if="failed" role="alert">Could not load this edition. <button @click="through = ''; revision++">Retry</button></div>
          <div v-else-if="!edition" role="status">Loading the journal…</div>
          <WorldChronicle
            v-else-if="tab === 'chronicle' && active" v-show="!traceId" :world-id="worldId" :selected="primary" :countries="countries"
            :opening="edition.opening" :date="edition.date" :snapshot="snapshot" :revision="revision" @trace="trace" @open="openEntry"
          />
          <section v-else-if="tab === 'society'" v-show="!traceId">
            <SocietyPanel v-if="edition.primary.report?.society" :report="edition.primary.report.society" :name="name" @trace="trace" />
            <p v-else>No society report is available for this date.</p>
          </section>
          <section v-else-if="tab === 'news'" v-show="!traceId" :aria-busy="busy">
            <div class="controls edition-date">
              <select v-model="days" aria-label="Edition length">
                <option :value="1">Daily</option><option :value="7">Weekly</option><option :value="31">31 days</option>
              </select>
              <label>Edition ending <input
                type="date" :value="through || edition.date" :min="edition.opening" :max="edition.date"
                @change="through = ($event.target as HTMLInputElement).value"
              ></label>
              <label><input v-model="local" type="checkbox"> Only {{ name(primary) }}</label>
              <span>{{ edition.from }} – {{ edition.through }} · {{ edition.total }} stories · {{ edition.countries }} countries</span>
            </div>
            <p v-if="!edition.total">No reports in this edition. Try a longer interval or a different day.</p>
            <div v-if="!page && edition.sections.length" class="headlines">
              <button v-for="s of edition.sections" :key="s.name" @click="trace(s.lead.id)">
                <small>{{ s.name }} · {{ s.count }} · {{ name(s.lead.countryId) }}</small>{{ s.lead.title }}
              </button>
            </div>
            <div class="edition-stories">
              <article v-for="story in edition.items" :key="story.id" class="report" :data-priority="priority(story)">
                <small><b v-if="priority(story) >= 3">{{ importance[priority(story)] }} · </b>{{ name(story.countryId) }} · {{ story.date }}</small>
                <MigrationReports v-if="story.reports" :location-name="id=>countries.flatMap(c=>c.regions).find(r=>r.id===id)?.name ?? name(id)" :reports="story.reports" @story="openEntry" @trace="trace" />
                <template v-else>
                  <h3><button @click="openEntry(story)">{{ story.title }}</button></h3>
                  <p>{{ reportText(story.explanation) }}</p>
                  <button v-if="story.causeId" @click="trace(story.id)">Trace causes</button>
                </template>
              </article>
            </div>
            <div v-if="edition.total > edition.pageSize" class="controls">
              <button :disabled="page === 0" @click="page--; dialog?.scrollTo(0, 0)">Previous</button>
              {{ page + 1 }} / {{ Math.ceil(edition.total / edition.pageSize) }}
              <button :disabled="(page + 1) * edition.pageSize >= edition.total" @click="page++; dialog?.scrollTo(0, 0)">Next</button>
            </div>
          </section>
          <section v-else :aria-busy="busy">
            <div class="controls chart-controls">
              <CountryField>
                <select v-model="partner" :aria-label="prefs.language === 'cs' ? t('Comparison country') : 'Compare with'">
                  <option value="">Compare with…</option>
                  <option v-for="c in [...federations, ...sorted]" :key="c.id" :value="c.id" :disabled="c.id === primary">{{ displayCountry(c) }}</option>
                </select>
              </CountryField>
              <select v-model="metric" aria-label="Chart metric">
                <option v-for="(label, key) in metrics" :key="key" :value="key" :disabled="!!federations.length && !federalMetric(key)">{{ label }}</option>
              </select>
              <select v-model="months" aria-label="Chart period">
                <option :value="12">1 year</option><option :value="60">5 years</option><option :value="120">10 years</option><option :value="600">50 years</option><option :value="Infinity">All history</option>
              </select>
              <label><input v-model="indexed" type="checkbox"> First value = 100</label>
            </div>
            <details v-if="edition.items.some(e=>e.countryId===primary || e.partnerCountryId===primary)">
              <summary>Events in this edition</summary>
              <button v-for="e in edition.items.filter(e=>e.countryId===primary || e.partnerCountryId===primary)" :key="e.id" @click="trace(e.id)">{{ e.date }} · {{ e.title }}</button>
            </details>
            <details v-if="edition.primary.report">
              <summary>Age structure and party support</summary>
              <div class="pyramid">
                <div v-for="k of (['seniors','workingAge','children'] as const)" :key="k">
                  <i :style="{width:100*edition.primary.report[k]/Math.max(1,edition.primary.report.seniors+edition.primary.report.workingAge+edition.primary.report.children)+'%'}" />
                  <span>{{ k==='seniors'?'65+':k==='workingAge'?'15–64':'0–14' }} · {{ number.format(edition.primary.report[k]) }}</span>
                </div>
              </div>
              <div v-for="p in partyLines" :key="p.id" class="party-line">{{ p.name }}<Spark :values="p.values" :label="p.name" /><b>{{ percent.format(p.support/100) }}</b></div>
            </details>
            <p v-if="!chart.dates.length">Monthly figures appear after the first month closes.</p>
            <p v-else-if="!chart.available">No comparable values yet. Annual comparisons require a full year of history and indexing requires a positive starting value.</p>
            <template v-else>
              <div class="chart">
                <div class="series-key">
                  <strong v-for="(line, i) in chart.lines" :key="line.name" :class="{ secondary: i === 1 }">{{ line.name }} · {{ format(line.values[point]) }}</strong>
                  <time :datetime="chart.dates[point]">{{ chart.dates[point] }}</time>
                </div>
                <template v-if="chart.dates.length > 1">
                  <small>{{ format(chart.high) }}</small>
                  <svg viewBox="0 0 640 180" role="img" :aria-label="t(metrics[metric]) + ' · ' + t('By publication date')" @click="choosePoint">
                    <path d="M8 10H632M8 90H632M8 170H632" stroke="var(--line)" />
                    <circle v-for="e in stories" :key="e.id" :cx="e.x" r="4" fill="var(--gold)" cy="170" @click.stop="trace(e.id)">
                      <title>{{ e.title }}</title>
                    </circle>
                    <circle v-for="e in markers" :key="e.id" :cx="e.x" cy="158" r="5" fill="var(--ok)" @click.stop="trace(e.id)">
                      <title>{{ e.date }} · {{ e.title }}</title>
                    </circle>
                    <path
                      v-for="(line, i) in chart.lines" :key="line.name" :class="{ secondary: i === 1 }" :d="line.path" fill="none" stroke="currentColor"
                      stroke-linecap="round" stroke-width="3" vector-effect="non-scaling-stroke"
                    />
                    <line
                      :x1="cursorX" :x2="cursorX"
                      y1="8" y2="172" stroke="var(--muted)" stroke-dasharray="4 4"
                    />
                  </svg>
                  <small>{{ format(chart.low) }}</small>
                  <input
                    type="range" min="0" :max="chart.dates.length - 1" :value="point"
                    aria-label="Chart date" :aria-valuetext="chart.dates[point]" @input="cursor = Number(($event.target as HTMLInputElement).value)"
                  >
                  <div class="date-range">{{ chart.dates[0] }} <span>{{ chart.dates.at(-1) }}</span></div>
                </template>
              </div>
              <details v-if="markers.length">
                <summary>● Player interventions in the selected months (latest 50)</summary>
                <p v-for="e in markers" :key="e.id">
                  <button class="text-button" @click="trace(e.id)">{{ e.date }} · {{ e.title }}</button>
                </p>
              </details>
              <p v-if="indexed">A positive starting value is required for each indexed series.</p>
              <details @toggle="toggleTable">
                <summary>Monthly data by publication date</summary>
                <div
                  v-if="tableOpen" class="table-wrap" tabindex="0"
                  @scroll="scrollTop = ($event.target as HTMLElement).scrollTop"
                >
                  <table :aria-rowcount="chart.dates.length + 1" :style="{ '--row-height': rowHeight + 'px' }">
                    <thead><tr><th>Published</th><th v-for="line in chart.lines" :key="line.name">{{ line.name }}</th></tr></thead>
                    <tbody>
                      <tr v-if="monthly.before" aria-hidden="true" :style="{ height: monthly.before + 'px' }" />
                      <tr v-for="(day, i) in monthly.dates" :key="day" :aria-rowindex="monthly.start + i + 2">
                        <td>{{ day }}</td><td v-for="line in chart.lines" :key="line.name">{{ format(line.values[monthly.start + i]) }}</td>
                      </tr>
                      <tr v-if="monthly.after" aria-hidden="true" :style="{ height: monthly.after + 'px' }" />
                    </tbody>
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
                  <p v-if="p.report.pressure" class="pressure">{{ p.report.pressure.stage }} · {{ durationLabel(p.report.pressure.months, 'month') }}</p>
                  <p v-if="p.report.interest">{{ p.report.interest.goal }} · {{ name(p.report.interest.partner) }}
                    <span v-if="p.report.interest.dependence"> · {{ percent.format(p.report.interest.dependence) }} of imports at review</span>
                  </p>
                  <dl>
                    <dt>Under 15</dt><dd>{{ number.format(p.report.children) }}</dd>
                    <dt>15–64</dt><dd>{{ number.format(p.report.workingAge) }}</dd>
                    <dt>65+</dt><dd>{{ number.format(p.report.seniors) }}</dd>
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
        </template>
      </template>
    </dialog>
  </Teleport>
</template>

<style scoped>
dialog { width: min(1020px, 96vw); max-width: 96vw; max-height: 95dvh; line-height: 1.5; overflow-wrap: anywhere; overscroll-behavior: contain; scroll-padding-top: 70px; }
dialog.wide, dialog[data-section=news] { width: min(1240px, 96vw); }
.headlines { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(200px,100%),1fr)); margin: 10px 0; }
.headlines button { text-align: left; padding: 10px; white-space: normal; }
.headlines small { color: var(--mint); display: block; margin-bottom: 4px; }
header, .journal-bar, .date-range { display: flex; align-items: center; justify-content: space-between; gap: 8px; }
header { position: sticky; top: 0; z-index: 3; }
header > button { flex: none; white-space: nowrap; }
.mast { display: flex; min-width: 0; align-items: baseline; flex-wrap: wrap; column-gap: 16px; }
.journal-bar { border-bottom: 1px solid var(--line); margin-bottom: 8px; }
nav { display: flex; overflow-x: auto; scrollbar-width: thin; }
nav button { flex: none; min-height: 42px; }
.journal-tools, .controls, .series-key { display: flex; align-items: center; gap: 8px; }
.journal-tools { min-width: 0; }
.ranking-tools-toggle { display: none; }
.journal-tools .country-field { width: 220px; }
.controls, .series-key { flex-wrap: wrap; }
.controls { margin: 8px 0; }
.controls label { display: flex; align-items: center; gap: 5px; }
.edition-date span { color: var(--muted); font-size: 13px; margin-left: auto; }
.chart-controls > :is(select,.country-field) { flex: 1 1 150px; }
.chart-controls select:nth-child(2) { flex: 2 1 240px; }
select, input { max-width: 100%; }
select { min-width: 0; }
input[type=date] { background: var(--raised); padding: 5px; border: 1px solid var(--line); }
section[aria-busy=true] { opacity: .65; }
article { border-top: 1px solid var(--line); padding: 14px 0; }
p { margin: 4px 0 8px; }
h3 { font-size: 18px; }
article:first-of-type h3 { font-size: 22px; }
h3 button { color: var(--text); text-align: left; padding: 0; font-weight: 650; border: none; background: none; }
h3 button:hover { color: var(--mint); text-decoration: underline; }
.chart { background: var(--raised); padding: 10px 12px; border-block: 1px solid var(--line); }
.chart input { width: 100%; margin: 0; cursor: pointer; }
.series-key { gap: 4px 20px; margin-bottom: 4px; }
.series-key time { margin-left: auto; color: var(--muted); }
.series-key strong::before { content: ''; display: inline-block; vertical-align: middle; width: 24px; border-top: 3px solid; margin-right: 6px; }
.series-key .secondary::before { border-top-style: dashed; }
.date-range { color: var(--muted); font-size: 12px; }
.chart svg { display: block; width: 100%; cursor: crosshair; }
.chart svg :is(path,line) { pointer-events: none; }
.chart circle { cursor: pointer; }
strong, .chart svg { color: var(--mint); }
.chart .secondary { color: var(--ok); stroke-dasharray: 8 4; }
.pressure { color: var(--gold); }
.profiles { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(290px, 100%), 1fr)); gap: 20px; }
.profiles article h3 { font-size: 18px; }
dl { display: grid; grid-template-columns: 1fr auto; gap: 5px; }
dd { margin: 0; text-align: right; }
summary { cursor: pointer; margin: 10px 0; }
.table-wrap { max-height: 260px; overflow: auto; }
article { content-visibility: auto; contain-intrinsic-block-size: auto 96px; }
tbody tr { height: var(--row-height); white-space: nowrap; }
table { border-collapse: collapse; width: 100%; text-align: right; font-variant-numeric: tabular-nums; }
th, td { padding: 5px; }
@media (max-width: 860px) {
  .journal-bar { flex-wrap: wrap; gap: 0; }
  .journal-tools { flex: 1 1 220px; justify-content: flex-end; padding-block: 4px; }
  .journal-tools .country-field { flex: 1; }
  .edition-date span { margin-left: 0; }
  .chart-controls > :is(select,.country-field) { flex: 1 1 40%; }
}
@media (max-width: 680px) {
  .ranking-tools-toggle { display: block; margin-right: auto; }
  .chart { padding: 8px; }
  .chart-controls > :is(select,.country-field), .controls label { flex: 1 1 auto; }
  .chart-controls select { width: 100%; }
  .chart-controls > select:last-of-type { width: 40%; }
  .headlines { grid-auto-flow: column; grid-template-columns: none; grid-auto-columns: min(78%, 245px); overflow-x: auto; scroll-snap-type: x proximity; }
  .headlines button { scroll-snap-align: start; }
  .journal-tools button, select, header button, .controls label, input[type=date] { min-height: 42px; }
}
</style>
