<script setup lang="ts">
import {dashes,inks,night,lineSample,savePlot} from './chart-print'
import {followedWars} from './conflict-watch'
import InsetAtlas from './InsetAtlas.vue'
import {atlasContext} from './atlas-context'
import {copy,localList} from './folio'
import CountryField from './CountryField.vue'
import Glyph from './observer/AtlasGlyph.vue'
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

import type { Indicator, RankingTarget } from './rankings'
import type { Society } from './SocietyPanel.vue'
const loadRankings = () => import('./CountryRankings.vue')
const CountryRankings = defineAsyncComponent(loadRankings)
const WorldChronicle = defineAsyncComponent(() => import('./WorldChronicle.vue'))
const SocietyPanel = defineAsyncComponent(() => import('./SocietyPanel.vue'))
const { data: rankings, failed: rankingError, refresh, tableOpen: rankingsOpen } = inject(rankingKey)!

const props = defineProps<{ worldId: string; dates?:string[]; selected?: string; countries: Country[]; snapshot: string; period: string; records?: WorldRecord[] | null }>()
const emit = defineEmits<{ snapshot:[date:string]; open: [entry: WorldEvent]; inspect: [id: string]; map:[key:Indicator] }>()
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
  peers?:Profile[]; milestones?:WorldEvent[]; items: WorldEvent[]; primary: Profile; comparison?: Profile
}
const dialog = ref<HTMLDialogElement>()
const active = ref(false)
watch(() => active.value && tab.value === 'ranks', open => {
  rankingsOpen.value = open
  if (open) refresh(true)
})
onUnmounted(() => { rankingsOpen.value = false })
const sections = {
  news: ['Newspaper','news'], compare: ['Compare & trends','economy'], ranks: ['Rankings','rankings'],
  society: ['Society','people'], chronicle: ['Chronicle','timeline'],
} as const
type Tab = keyof typeof sections
const primary = ref('')
const extra=ref<string[]>([])
const annotations=ref(false)
const partner = ref('')
const tab = ref<Tab>('news')
const traceId = ref('')
const chain = shallowRef<{ links: WorldEvent[]; complete: boolean }>()
const traceError = ref(false)
const cursor = ref<number>()
function comparePair(first: string, otherCountry: string, indicator: Indicator) {
  const selectedMetric = chartMetric(indicator)
  if (!selectedMetric) return
  metric.value = selectedMetric
  indexed.value = false
  primary.value = first
  second.value = ''
  partner.value = otherCountry
  tab.value = 'compare'
}
function trace(id: string) {
  wideChart.value = false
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
const through = ref('')
const page = ref(0)
const revision = ref(0)
const edition = shallowRef<Edition>()
const failed = ref(false)
const busy = ref(false)
const metric = ref<Metric>('population')
const second=ref<Metric|''>('')
const wideChart=ref(false)
const indexed = ref(false)
watch(metric,()=>{if(metric.value===second.value)second.value=''})
watch([primary,partner],()=>{extra.value=partner.value?extra.value.filter(id=>id!==primary.value&&id!==partner.value):[]})
watch(partner,()=>{second.value=''})
watch(second,key=>{if(key)indexed.value=true})
const months = ref(60)
const sorted = computed(() => [...props.countries].sort((a, b) => displayCountry(a).localeCompare(displayCountry(b), prefs.language)))
const federations = computed(() => [edition.value?.primary, edition.value?.comparison]
  .flatMap(p => p?.name ? [{ id: p.id, name: p.name }] : []))
function name(id: string) {
  const country = props.countries.find(c => c.id === id) ?? federations.value.find(f => f.id === id)
  return country ? displayCountry(country) : (id || 'World')
}
const rankingTarget = shallowRef<RankingTarget>()
const rankingToolsOpen = ref(false)
function ranks(target:RankingTarget) { show('ranks'); rankingTarget.value=target }
function trend(key: Indicator) { show('compare'); comparePair(props.selected || primary.value,'',key) }
async function chainOf(id:string) { show('news'); await nextTick(); trace(id) }
defineExpose({ show, ranks, trend, chainOf })
const mounted = ref(false)
function show(start: Tab) {
  wideChart.value = false
  mounted.value = true
  rankingTarget.value = undefined
  tab.value = start
  if (!primary.value || start !== 'ranks' && !partner.value) primary.value = props.selected || props.countries.find(c => c.id === 'CZE')?.id || sorted.value[0]?.id || ''
  if (primary.value === partner.value) partner.value = ''
  if (start === 'compare' && !partner.value) through.value = ''
  active.value = true
  dialog.value?.showModal()
  dialog.value?.scrollTo(0, 0)
}
watch(tab, () => { wideChart.value = false; dialog.value?.scrollTo(0, 0) })
watch(primary, () => { if (partner.value === primary.value) partner.value = '' })
const geo=inject(atlasContext)
const tracked=computed(()=>followedWars.value.filter(w=>w.branch===geo?.world.value?.branchId&&(!w.start||w.start<=(edition.value?.date??''))))
const war=ref('')
const lastReads=localList<{branch:string;date:string}>('last-news')
const subscriptions=localList<{type:string;title:string;branch:string;on:string}>('topics')
const branch=computed(()=>geo?.world.value?.branchId)
watch(branch,()=>{topic.value='';previous.value=''})
const topics=computed(()=>subscriptions.value.filter(t=>t.branch===branch.value&&(!props.snapshot||t.on<=props.snapshot)))
const topic=ref('')
const previous=ref('')
const reportDates=computed(()=>(props.dates??[]).filter(day=>day<=(edition.value?.date??'')).sort())
watch(active,open=>{
  if(open)previous.value=lastReads.value.find(r=>r.branch===branch.value)?.date??''
})
watch([active,tab,edition],()=>{
  const current=edition.value
  if(active.value&&tab.value==='news'&&current&&!props.snapshot&&branch.value&&!through.value&&current.date===geo?.world.value?.date)
    lastReads.value=[{branch:branch.value,date:current.date},...lastReads.value.filter(v=>v.branch!==branch.value)].slice(0,20)
})
function subscribe(e:WorldEvent){
  if(!branch.value)return
  if(topics.value.some(t=>t.type===e.type)){
    subscriptions.value=subscriptions.value.filter(t=>t.branch!==branch.value||t.type!==e.type)
    if(topic.value===e.type)topic.value=''
  }else subscriptions.value=[{type:e.type,title:e.title,branch:branch.value,on:e.date},...subscriptions.value].slice(0,60)
}
function bookmarksAround(day:string){
  const before=reportDates.value.filter(d=>d<day).at(-1)
  const after=reportDates.value.find(d=>d>day)
  return [before,after].flatMap((date,i)=>date?[{date,title:i?copy('After','Po'):copy('Before','Před')}]:[])
}
function storyGraph(e:WorldEvent){
  const key:Metric=/inflation|price/.test(e.type)?'priceIndex':/food|famine/.test(e.type)?'shortfall':/energy|power/.test(e.type)?'energyCoverage':/debt|fiscal|budget/.test(e.type)?'debtUsd':/migr|population|birth/.test(e.type)?'population':/government|poll|regime|election/.test(e.type)?'support':'realGdp'
  primary.value=e.countryId
  partner.value=second.value=''
  metric.value=key
  indexed.value=false
  tab.value='compare'
}
const scope=ref<'all'|'return'|'foreign'|'watched'|'local'|'saved'|'major'|'conflicts'>('all')
const editionFilter = computed(() => {
  const params = new URLSearchParams()
  if(tab.value==='compare'&&annotations.value)params.set('milestones','true')
  if(extra.value.length&&tab.value==='compare')params.set('extra',extra.value.join(','))
  if(scope.value==='return'&&previous.value && previous.value<=(through.value||geo?.world.value?.date||''))params.set('since',previous.value)
  if(scope.value==='foreign')params.set('abroad','true')
  if(topic.value)params.set('topic',topic.value)
  if(scope.value==='local') params.set('local','true')
  if(scope.value==='major') params.set('major','true')
  if(scope.value==='watched') params.set('watched',prefs.stars.join(',')||'-')
  if(scope.value==='conflicts') params.set('conflicts',war.value||tracked.value.map(w=>w.id).join(',')||'-')
  return params.toString()
})
watch(tracked, list=>{
  if(war.value && !list.some(w=>w.id===war.value))war.value=''
  if(!list.length && scope.value==='conflicts')scope.value='all'
})
watch([primary, days, through, editionFilter], () => { page.value = 0 })
watch([active, () => props.period, () => tab.value === 'ranks', () => months.value === Infinity, primary, partner, days, through, editionFilter, page, revision], async (_, __, cleanup) => {
  if (!active.value || tab.value === 'ranks') return
  const controller = new AbortController()
  cleanup(() => controller.abort())
  if (tab.value !== 'chronicle' && (edition.value?.primary.id !== primary.value ||
    edition.value?.comparison?.id !== (partner.value || undefined))) edition.value = undefined
  const params = new URLSearchParams({ country: primary.value, days: String(days.value), page: String(page.value) })
  for (const [key,value] of new URLSearchParams(editionFilter.value)) params.set(key,value)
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
const saved=localList<{branch:string;entry:WorldEvent}>('clippings')
const seen=localList<string>('read')
const newsKey=(id:string)=>[geo?.world.value?.branchId,id].join('/')
const bookmarks=computed(()=>saved.value.filter(x=>x.branch===geo?.world.value?.branchId && x.entry.date<=(edition.value?.date??'')).map(x=>x.entry))
function clip(entry:WorldEvent){
  const branch=geo?.world.value?.branchId
  if(!branch)return
  if(bookmarks.value.some(e=>e.id===entry.id))saved.value=saved.value.filter(x=>x.branch!==branch||x.entry.id!==entry.id)
  else saved.value=[{branch,entry},...saved.value].slice(0,200)
}
const reports=computed(()=>{
  const list=scope.value==='saved'?bookmarks.value:(edition.value?.items??[])
  // Join only explicit causal chains. Two different conflicts in one country can share a headline.
  const byId=new Map(list.map(e=>[e.id,e]))
  const groups=new Map<string,WorldEvent[]>()
  for(const story of list){
    let root=story
    const visited=new Set<string>()
    while(root.causeId && byId.has(root.causeId)&& !visited.has(root.id)){
      visited.add(root.id)
      root=byId.get(root.causeId)!
    }
    const key=root.causeId||root.id
    if(!groups.has(key))groups.set(key,[])
    groups.get(key)!.push(story)
  }
  return [...groups.values()].map(group=>({story:group[0]!,related:group.slice(1)}))
})
function openEntry(entry: WorldEvent) {
  seen.value=[newsKey(entry.id),...seen.value.filter(id=>id!==newsKey(entry.id))].slice(0,500)
  dialog.value?.close()
  emit('open', entry)
}
const number = numberFormat({ maximumFractionDigits: 2 })
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const profiles = computed(() => [edition.value?.primary, edition.value?.comparison,...edition.value?.peers??[]].filter((x): x is Profile => !!x))
const partyLines = computed(()=>{
  const rows=edition.value?.primary.history.slice(-months.value) ?? []
  return (rows.at(-1)?.parties ?? []).map(p=>({...p, values:rows.flatMap(h=>h.parties?.filter(a=>a.id===p.id).map(a=>a.support) ?? [])}))
})
function chartX(index: number, count: number) {
  return count < 2 ? 320 : 8 + 624 * index / (count - 1)
}
const chart = computed(() => {
  const dates = [...new Set(profiles.value.flatMap(p => p.history.map(row => row.published)))].sort().slice(-months.value)
  const withSecond=second.value && !partner.value && profiles.value[0]
  const series = (withSecond?[withSecond,withSecond]:profiles.value).map((p,iProfile) => {
    const key = withSecond && iProfile===1 && second.value ? second.value : metric.value
    const data = new Map<string, number | undefined>()
    const byDate = new Map(p.history.map(row => [row.published, row]))
    for (const [i, row] of p.history.entries()) {
      const prior = byDate.get((Number(row.published.slice(0, 4)) - 1) + row.published.slice(4))
      const change = (a: number, b?: number) => b && b > 0 ? a / b - 1 : undefined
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
    return { name: withSecond?t(metrics[key]):name(p.id), values: dates.map(date => {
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
const colors=computed(()=>prefs.theme==='dark'?night:inks)
const turning=computed(()=>plot(edition.value?.milestones??[]).map(e=>({...e,military:/war_|peace_|armistice/.test(e.type)})))
const declines=computed(()=>{
  const h=edition.value?.primary.history??[]
  const dates=new Set(h.filter((v,i)=>i>0&&v.realOutputUsd<h[i-1]!.realOutputUsd).map(v=>v.published))
  return chart.value.dates.flatMap((d,i)=>i>0&&dates.has(d)?[chartX(i,chart.value.dates.length)]:[])
})
const extremes=computed(()=>chart.value.lines.map(line=>{
  const values=line.values.filter((n):n is number=>n!=null)
  return [Math.min(...values),Math.max(...values)].map(n=>line.values.indexOf(n))
}))
const markers = computed(() => plot(playerEvents.value))
const stories = computed(() => plot(edition.value?.items.filter(e =>
  (e.countryId === primary.value||e.partnerCountryId===primary.value) && e.type !== 'player_intervention') ?? []))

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
  if (n == null) return '—'
  if (indexed.value) return number.format(n)
  if (metric.value === 'support') return percent.format(n/100)
  if (['shortfall', 'energyCoverage', 'employment', 'growth', 'populationGrowth', 'inflation'].includes(metric.value)) return percent.format(n)
  return number.format(n)
}
</script>

<template>
  <Teleport to="body">
    <dialog ref="dialog" class="journal" :data-section="tab" :class="{ wide: tab === 'ranks' }" aria-labelledby="journal-title" @cancel="wideChart && ($event.preventDefault(), wideChart=false)" @close="active = !!dialog?.open">
      <template v-if="mounted">
        <header role="none">
          <div class="mast"><h2 id="journal-title">World journal</h2><small>WORLD 2000 · {{ tab === 'ranks' ? 'RANKINGS' : edition?.date ?? '…' }}</small></div>
          <div class="journal-actions">
            <template v-if="tab === 'ranks'">
              <button
                class="ranking-tools-toggle" :aria-expanded="rankingToolsOpen"
                :aria-label="t(rankingToolsOpen ? 'Close tools' : 'Ranking tools')" :title="t('Ranking tools')"
                @click="rankingToolsOpen = !rankingToolsOpen"
              >
                <Glyph name="settings" />
                <span>{{ rankingToolsOpen ? 'Close tools' : 'Ranking tools' }}</span>
              </button>
              <button v-if="!snapshot" class="journal-reload" aria-label="Refresh" title="Refresh" @click="through = ''; refresh()">
                <Glyph name="refresh" /><span>Refresh</span>
              </button>
            </template>
            <button aria-label="Close journal" @click="dialog?.close()">Close</button>
          </div>
        </header>
        <div class="journal-bar">
          <nav class="journal-sections" aria-labelledby="journal-title">
            <button
              v-for="([title, icon], key) in sections" :key="key"
              :aria-label="t(title)" :aria-pressed="tab === key" @click="tab = key"
            >
              <Glyph :name="icon" />
              <span :class="{ 'full-title':key === 'compare' }">{{ t(title) }}</span>
              <span v-if="key==='compare'" class="short-title">{{ copy('Trends','Vývoj') }}</span>
            </button>
          </nav>
          <div v-if="tab !== 'ranks'" class="journal-tools">
            <CountryField>
              <select v-model="primary" aria-label="Main country">
                <option v-for="c in [...federations, ...sorted]" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
              </select>
            </CountryField>
            <button v-if="!snapshot" @click="through = ''; revision++">Refresh</button>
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
              <button v-for="e of edition?.items.filter(item=>item.causeId===link.id&&!chain?.links.some(s=>s.id===item.id))" :key="e.id" @click="trace(e.id)">{{ copy('Consequence','Následek') }} → {{ e.title }}</button>
            </article>
          </template>
        </section>
        <KeepAlive>
          <CountryRankings
            v-if="active && tab === 'ranks'" :selected="selected" :data="rankings" :failed="rankingError" :tools-open="rankingToolsOpen"
            :records="records" :target="rankingTarget" @map="dialog?.close();emit('map',$event)" @refresh="refresh()" @inspect="dialog?.close(); emit('inspect', $event)" @compare="comparePair"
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
            <div v-if="scope!=='saved'" class="controls edition-date">
              <select v-model="days" aria-label="Edition length">
                <option :value="1">Daily</option><option :value="7">Weekly</option><option :value="31">31 days</option>
              </select>
              <label>Edition ending <input
                type="date" :value="through || edition.date" :min="edition.opening" :max="edition.date"
                @change="through = ($event.target as HTMLInputElement).value"
              ></label>
              <span>{{ edition.from }} – {{ edition.through }} · {{ edition.total }} stories · {{ edition.countries }} countries</span>
            </div>
            <p v-if="!edition.total && scope==='all'">No reports in this edition. Try a longer interval or a different day.</p>
            <p v-if="scope==='return' && previous<edition.from">{{ copy('Showing the most recent 366 days.','Zobrazeno posledních 366 dní.') }}</p>
            <nav class="controls reading">
              <button v-for="k in (['all','local','foreign','watched','major','saved'] as const)" :key="k" :aria-pressed="scope===k" @click="scope=k">{{ ({all:copy('Edition','Vydání'),local:name(primary),foreign:copy('Abroad','Zahraničí'),watched:t('Watchlist'),major:copy('Major','Významné'),saved:copy('Saved','Uložené')+' · '+bookmarks.length})[k] }}</button>
              <button v-if="!snapshot && previous && previous<edition.date" :aria-pressed="scope==='return'" @click="through='';scope='return'">{{ copy('Since your visit','Od poslední návštěvy') }} · {{ previous }}</button>
              <select v-if="topics.length" v-model="topic" :aria-label="copy('Followed topics','Sledovaná témata')">
                <option value="">{{ copy('All topics','Všechna témata') }}</option>
                <option v-for="s of topics" :key="s.type" :value="s.type">{{ s.title }}</option>
              </select>
              <button v-if="tracked.length" :aria-pressed="scope==='conflicts'" @click="scope='conflicts'">{{ copy('Followed wars','Sledované války') }}</button>
              <select v-if="scope==='conflicts'" v-model="war" :aria-label="t('Conflict filter')">
                <option value="">{{ t('World conflicts') }}</option><option v-for="w in tracked" :key="w.id" :value="w.id">{{ w.title }}</option>
              </select>
            </nav>
            <p v-if="!reports.length && scope!=='all'">{{ copy('No stories in this selection.','Pro tento výběr nejsou k dispozici žádné zprávy.') }}</p>
            <div v-if="scope==='all'&&!page && edition.sections.length" class="headlines">
              <button v-for="s of edition.sections" :key="s.name" @click="trace(s.lead.id)">
                <small>{{ s.name }} · {{ s.count }} · {{ name(s.lead.countryId) }}</small>{{ s.lead.title }}
              </button>
            </div>
            <div v-if="!busy || scope==='saved'" class="edition-stories">
              <article v-for="{story,related} in reports" :key="story.id" class="report" :class="{unread:priority(story)>=3&&!seen.includes(newsKey(story.id))}" :data-priority="priority(story)">
                <small><b v-if="priority(story) >= 3">{{ importance[priority(story)] }} · </b>{{ name(story.countryId) }} · {{ story.date }}</small>
                <button class="clip" :aria-label="copy('Save story','Uložit zprávu')+' · '+story.title" :aria-pressed="bookmarks.some(s=>s.id===story.id)" @click="clip(story)">{{ bookmarks.some(s=>s.id===story.id)?'★':'☆' }}</button>
                <InsetAtlas v-if="priority(story)>=3" :label="name(story.countryId)" :ids="[story.regionId??story.countryId,...(story.partnerCountryId?[story.partnerCountryId]:[])]" />
                <MigrationReports v-if="story.reports" :location-name="id=>countries.flatMap(c=>c.regions).find(r=>r.id===id)?.name ?? name(id)" :reports="story.reports" @story="openEntry" @trace="trace" />
                <template v-else>
                  <h3><button @click="openEntry(story)">{{ story.title }}</button></h3>
                  <p>{{ reportText(story.explanation) }}</p>
                  <button v-if="story.causeId" @click="trace(story.id)">Trace causes</button>
                </template>
                <div class="report-tools">
                  <button :aria-pressed="topics.some(t=>t.type===story.type)" @click="subscribe(story)">{{ topics.some(t=>t.type===story.type)?copy('Unfollow topic','Přestat sledovat téma'):copy('Follow topic','Sledovat téma') }}</button>
                  <button v-if="countries.some(c=>c.id===story.countryId)" @click="storyGraph(story)">{{ copy('Country trend','Vývoj ukazatele') }}</button>
                  <button v-for="b in bookmarksAround(story.date)" :key="b.date" @click="dialog?.close();emit('snapshot',b.date)">{{ b.title }} · {{ b.date }}</button>
                </div>
                <details v-if="related.length">
                  <summary>{{ copy('Related developments','Související vývoj') }} · {{ related.length }}</summary>
                  <button v-for="e in related" :key="e.id" @click="openEntry(e)">{{ e.date }} · {{ e.title }}</button>
                </details>
              </article>
            </div>
            <div v-if="scope!=='saved' && edition.total > edition.pageSize" class="controls">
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
              <select v-if="partner&&extra.length<3" value="" :aria-label="copy('Add country','Přidat stát')" @change="extra.push(($event.target as HTMLSelectElement).value);($event.target as HTMLSelectElement).value=''">
                <option value="" disabled>{{ copy('Add country','Přidat stát') }} · {{ 2+extra.length }}/5</option>
                <option v-for="c in sorted.filter(c=>![primary,partner,...extra].includes(c.id))" :key="c.id" :value="c.id">{{ displayCountry(c) }}</option>
              </select>
              <button v-for="id of extra" :key="id" @click="extra=extra.filter(i=>i!==id)">{{ name(id) }} ×</button>
              <select v-model="metric" aria-label="Chart metric">
                <option v-for="(label, key) in metrics" :key="key" :value="key" :disabled="!!federations.length && !federalMetric(key)">{{ label }}</option>
              </select>
              <select v-model="months" aria-label="Chart period">
                <option :value="12">1 year</option><option :value="60">5 years</option><option :value="120">10 years</option><option :value="600">50 years</option><option :value="Infinity">All history</option>
              </select>
              <select v-if="!partner" v-model="second" :aria-label="copy('Overlay indicator','Překrýt ukazatel')">
                <option value="">{{ copy('Overlay indicator…','Překrýt ukazatel…') }}</option>
                <option v-for="(label,key) in metrics" :key="key" :value="key" :disabled="metric===key||!!federations.length&&!federalMetric(key)">{{ label }}</option>
              </select>
              <label><input v-model="annotations" type="checkbox">{{ copy('Wars, government and output declines','Války, vlády a poklesy výroby') }}</label>
              <label><input v-model="indexed" :disabled="!!second" type="checkbox"> First value = 100</label>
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
              <div class="chart" :class="{'chart-wide':wideChart}">
                <button type="button" class="text-button" @click="wideChart=!wideChart">{{ wideChart?copy('Restore','Zmenšit'):copy('Full screen','Celá obrazovka') }}</button>
                <button v-if="chart.dates.length>1" type="button" class="text-button" @click="savePlot(chart,(second?name(primary):t(metrics[metric]))+(indexed?' · '+t('First value = 100'):''),format)">↓ PNG</button>
                <h3 v-if="wideChart">{{ second ? name(primary) : t(metrics[metric]) }}<small v-if="indexed"> · {{ t('First value = 100') }}</small></h3>
                <div class="series-key">
                  <strong v-for="(line, i) in chart.lines" :key="i" :style="{color:colors[i],'--sample':lineSample(i)}">{{ line.name }} · {{ format(line.values[point]) }}</strong>
                  <time :datetime="chart.dates[point]">{{ chart.dates[point] }}</time>
                </div>
                <template v-if="chart.dates.length > 1">
                  <small>{{ format(chart.high) }}</small>
                  <svg viewBox="0 0 640 180" preserveAspectRatio="none" role="img" :aria-label="t(metrics[metric]) + ' · ' + t('By publication date')" @pointermove="choosePoint" @click="choosePoint">
                    <path d="M8 10H632M8 90H632M8 170H632" stroke="var(--line)" />
                    <g v-if="annotations">
                      <rect v-for="x of declines" :key="x" :x="Math.max(8,x-624/(chart.dates.length-1))" y="10" :width="624/(chart.dates.length-1)" height="160" fill="var(--bad)" opacity=".15" />
                      <line v-for="e of turning" :key="e.id" :x1="e.x" :x2="e.x" y1="8" y2="170" :stroke="e.military?'var(--bad)':'var(--blue-ink)'" stroke-dasharray="3 4"><title>{{ e.date }} · {{ e.title }}</title></line>
                    </g>
                    <circle v-for="e in stories" :key="e.id" :cx="e.x" r="4" fill="var(--gold)" cy="170" @click.stop="trace(e.id)">
                      <title>{{ e.title }}</title>
                    </circle>
                    <circle v-for="e in markers" :key="e.id" :cx="e.x" cy="158" r="5" fill="var(--ok)" @click.stop="trace(e.id)">
                      <title>{{ e.date }} · {{ e.title }}</title>
                    </circle>
                    <path
                      v-for="(line, i) in chart.lines" :key="line.name" :style="{color:colors[i]}" :stroke-dasharray="dashes[i]||undefined" :d="line.path" fill="none" stroke="currentColor"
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
              <div v-if="annotations" class="chart-block">
                <small>{{ name(primary) }} · {{ copy('Shaded periods show a monthly decline in real GDP.','Podbarvené měsíce označují meziměsíční pokles reálného HDP.') }}</small>
                <button v-for="e in turning" :key="e.id" class="text-button" :style="{color:e.military?'var(--bad)':'var(--blue-ink)'}" @click="trace(e.id)">{{ e.date }} · {{ e.title }}</button>
              </div>
              <details>
                <summary>{{ copy('Highs and lows','Nejnižší a nejvyšší hodnoty') }}</summary>
                <div v-for="(line,i) in chart.lines" :key="i" class="panel-line">
                  <b>{{ line.name }}</b>
                  <button v-for="(n,j) in extremes[i]" :key="j" :disabled="n<0" @click="cursor=n">{{ j?'↑':'↓' }} {{ format(line.values[n]) }} · {{ chart.dates[n] }}</button>
                </div>
              </details>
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
header, .journal-bar { flex:none }
.journal-actions { display:flex; flex:none; gap:5px; align-items:center; white-space:nowrap }
.journal-reload, .ranking-tools-toggle { display:inline-flex; align-items:center; justify-content:center; gap:5px }
.journal-actions svg { width:17px }
dialog.wide[open] { display:flex; flex-direction:column; height:95dvh }
dialog.wide .journal-sections { min-width:0 }
@media (max-width:560px) {
  .journal-actions span { display:none }
  .journal-actions :is(.ranking-tools-toggle,.journal-reload) { width:40px; padding:0 }
  .journal-actions button { padding-inline:8px }
  :root .journal.wide .mast small { display:none }
  :root .journal.wide .mast h2 { font-size:clamp(18px,5.7vw,23px) }
}
.mast { display: flex; min-width: 0; align-items: baseline; flex-wrap: wrap; column-gap: 16px; }
.journal-bar { border-bottom: 1px solid var(--line); margin-bottom: 8px; }
nav { display: flex; overflow-x: auto; scrollbar-width: thin; }
nav button { flex: none; min-height: 42px; }
.journal-tools, .controls, .series-key { display: flex; align-items: center; gap: 8px; }
.journal-tools { min-width: 0; }
.journal-sections button { display:flex; align-items:center; gap:6px; justify-content:center }
.journal-sections svg { width:17px; height:17px }
.journal-sections .short-title { display:none }
@media (min-width:861px) and (max-width:1060px) {
  .journal-sections svg { display:none }
}
@media (max-width:860px) {
  .journal-sections { flex:1 0 100%; justify-content:space-between }
  .journal-sections button { flex:auto; padding-inline:4px }
}
@media (max-width:620px) {
  :root .journal .journal-bar .journal-sections button {
    flex-direction:column; gap:3px; flex:1 0 auto; padding:6px 2px; min-height:48px;
    line-height:1.2; font-size:clamp(11.5px,3.35vw,14px)
  }
  .journal-sections .full-title { display:none }
  .journal-sections .short-title { display:inline }
}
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
.series-key strong::before { content: ''; display: inline-block; vertical-align: middle; width: 38px; height: 3px; background: var(--sample); margin-right: 6px; }
.date-range { color: var(--muted); font-size: 12px; }
.chart svg { display: block; width: 100%; cursor: crosshair; }
.chart svg :is(path,line) { pointer-events: none; }
.chart circle { cursor: pointer; }
strong, .chart svg { color: var(--mint); }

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
  .ranking-tools-toggle { display:inline-flex }
  .journal-actions { gap:3px }
  .chart { padding: 8px; }
  .chart-controls > :is(select,.country-field), .controls label { flex: 1 1 auto; }
  .chart-controls > select { width: 100%; min-width: 0; }
  .headlines { grid-auto-flow: column; grid-template-columns: none; grid-auto-columns: min(78%, 245px); overflow-x: auto; scroll-snap-type: x proximity; }
  .headlines button { scroll-snap-align: start; }
  .journal-tools button, select, header button, .controls label, input[type=date] { min-height: 42px; }
}
.chart.chart-wide{position:fixed;inset:0;display:block;z-index:20;background:var(--panel);overflow:auto;padding:16px}
.chart.chart-wide svg{width:100%;height:clamp(150px,calc(100dvh - 260px),70dvh);touch-action:pan-y}
.chart.chart-wide h3{margin:8px 0 16px}
.chart.chart-wide input[type=range]{min-height:44px}
@media (max-width:680px){
  .chart-controls label{min-height:40px}
  .chart:not(.chart-wide) svg{min-height:140px}
  .chart input[type=range]{min-height:40px}
}
@media (min-width:681px) {
  .headlines{grid-template-columns:repeat(auto-fit,minmax(min(176px,100%),1fr))}
}
:root .journal .edition-stories .report.unread{padding-inline-start:12px}
:root .journal .edition-stories .report .clip{min-width:36px;min-height:36px}
@media (max-width:680px){
  :root .journal .edition-stories .report .clip{min-width:44px;min-height:44px}
}
.reading{border-block-end:1px solid var(--text);padding:10px 0}
.edition-stories .report{display:flow-root;padding:14px 10px;border-bottom:1px solid var(--line)}
.report.unread{border-left:3px solid var(--mint)}
.report.unread h3 button{font: bold 1.2em var(--serif);text-align:left}
.report .clip{float:right;padding:6px;border:0;font-size:18px}
.report p{line-height:1.55;max-width:76ch}
.headlines button:first-child{font:bold var(--heading) var(--serif)}
.headlines button:first-child small{font:var(--caption) Arial,sans-serif}
</style>
