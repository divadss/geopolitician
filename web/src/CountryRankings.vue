<script setup lang="ts">
import { numberFormat } from './format'
import { t } from './observer/locale'
import { chartMetric } from './observer/trend-metrics'
import { continents, organizations } from './observer/geography'
import { copy } from './folio'
import { countrySearchKey, displayCountry, fold, prefs } from './observer/preferences'
import { computed, nextTick, onDeactivated, onUnmounted, ref, toRef, watch } from 'vue'
import type { RankingSnapshot } from './observer/atlas'
import type { WorldRecord } from './api'
import { flagAsset } from './map-assets'
import { formatValue, indicators, rankCountries, type RankedCountry, type Indicator, type RankingTarget } from './rankings'

const props = defineProps<{ data?: RankingSnapshot; failed: boolean; selected?: string; target?: RankingTarget; records?:WorldRecord[] | null; toolsOpen: boolean }>()
const emit = defineEmits<{ compare: [first: string, second: string, indicator: Indicator]; inspect: [id: string]; refresh: []; map: [key:Indicator] }>()
const data = toRef(props, 'data')
const busy = computed(() => !props.failed && !data.value)
const metric = ref<Indicator>('gdp')
const ascending = ref(false)
const search = ref('')
const regime = ref('')
const pins = ref<string[]>([])
const table = ref<HTMLElement>()
const compareOpen = ref(false)
const keys = Object.keys(indicators) as Indicator[]
const groups = [
  { title: ['Economy and prices','Ekonomika a ceny'], fields: ['gdp','annualGdp','perCapita','realGdp','growth','inflation','businessConfidence','investment','exports'] },
  { title: ['Public finances','Veřejné finance'], fields: ['debt','debtRatio','monthlyBalance','fiscalBalance','publicRevenue','overdueBills'] },
  { title: ['Population and land','Obyvatelstvo a území'], fields: ['population','statisticalPopulation','populationGrowth','area','density','urban','births','deaths','migration'] },
  { title: ['Culture and sport','Kultura a sport'], fields: ['cultureAccess','sportStrength','sportParticipation','softPower'] },
  { title: ['Quality of life','Životní úroveň'], fields: ['livingStandard','inequality','satisfaction','employment','education','drinkingWater','health','foodShortfall'] },
  { title: ['Government and stability','Vláda a stabilita'], fields: ['support','stability','administration','corruption','crisisPressure'] },
  { title: ['Military and conflicts','Armáda a konflikty'], fields: ['warCount','borderPressure','aircraft','airPersonnel','airSpending'] },
  { title: ['Power and energy','Energetika'], fields: ['generation','powerImports','powerExports','powerUse','powerPrice','electricityAccess','independence','efficiency','cleanPower','unserved','energyPoverty','energy'] },
  { title: ['Resources and environment','Suroviny a prostředí'], fields: ['oilProduction','gasProduction','coalProduction','waterStress','pollution'] },
] as const satisfies readonly { title: [string, string]; fields: Indicator[] }[]
const recordNumber = numberFormat({ maximumFractionDigits: 0 })
const recordPercent = numberFormat({ style: 'percent', maximumFractionDigits: 3 })
function recordValue(row: WorldRecord) {
  const count = ['Growth streak', 'Population'].includes(row.metric)
  return (count ? recordNumber : recordPercent).format(row.value)
}
const extraFilters = ref(false)
const amount = numberFormat({ maximumFractionDigits: 2 })
function columnUnit(key: Indicator) {
  switch (indicators[key][2]) {
    case 'money': return prefs.language === 'cs' ? 'mil. USD' : 'USD million'
    case 'usd': return 'USD'
    default: return ''
  }
}
function cell(row: RankedCountry, key: Indicator) {
  const value = row[key]
  return value == null || !columnUnit(key) ? formatValue(row, key) : amount.format(value)
}
const all = computed(()=>data.value?.rows ?? [])
const continent = ref('')
const org = ref('')
function clearFilters() {
  search.value = ''
  regime.value = ''
  org.value = ''
  continent.value = ''
  extraFilters.value = false
}
const starred = computed(() => all.value.filter(c=>prefs.stars.includes(c.id) || c.members?.some(id=>prefs.stars.includes(id))))
function pinWatched() {
  pins.value = [...new Set([...pins.value, ...starred.value.map(c=>c.id)])].slice(0,5)
}
const replay = ref('')
const comparing = computed(() => compareOpen.value && !replay.value)
const visibleRecords = computed(() => (props.records ?? []).filter(r => r.achieved <= (data.value?.date ?? '')))
const playing = ref(false)
let timer: number | undefined
const dates = computed(()=>[...new Set(all.value.flatMap(r=>r.history.map(h=>h.published)))].sort())
const historicalKeys: Indicator[] = ['gdp','perCapita','realGdp','population']
const historical = computed(()=>historicalKeys.includes(metric.value))
function at(date:string) {
  return all.value.flatMap(r=>{
    const item=r.history.find(h=>h.published===date)
    if(!item) return []
    return [{ ...r, population:item.population, gdp:item.nominalOutputUsd*12, perCapita:item.population?item.nominalOutputUsd*12e6/item.population:null,
      realGdp:item.realOutputUsd*12, history:r.history.filter(h=>h.published<=date) }]
  })
}
const countries = computed(()=>replay.value ? at(replay.value) : all.value)
const lastYear = computed(()=>{
  const d=dates.value.at(-1)
  if (!historical.value || !d || replay.value) return new Map<string, number|null>()
  return new Map(rankCountries(at((Number(d.slice(0,4))-1)+d.slice(4)),metric.value,ascending.value).map(r=>[r.row.id,r.rank]))
})
const stats = computed(()=>{
  const v=countries.value.map(r=>r[metric.value]).filter((n):n is number=>n!=null).sort((a,b)=>a-b)
  const fmt=(n:number)=>formatValue({[metric.value]:n},metric.value)
  return v.length ? [fmt(v.reduce((a,b)=>a+b)/v.length),fmt((v[Math.floor(v.length/2)]!+v[Math.floor((v.length-1)/2)]!)/2)] : []
})
function stop() { clearInterval(timer); playing.value=false }
function reset() { stop();replay.value='' }
function play(){
  if(playing.value) return stop()
  let i=0
  playing.value=true
  replay.value=dates.value[0]!
  timer=window.setInterval(()=>{
    if(++i>=dates.value.length) reset()
    else replay.value=dates.value[i]!
  },prefs.reduced ? 1800:950)
}
watch([metric, data],reset)
onDeactivated(reset)
onUnmounted(stop)
function included(ids: string[], group?:string) {
  return !group || ids.some(id=>group.split(' ').includes(id))
}
// These secessions are on a different continent from their opening government.
const overseas: Record<string, string> = {
  XGL: 'North America', HAW: 'Oceania', XNC: 'Oceania', XPF: 'Oceania',
  WPA: 'Oceania', CNY: 'Africa', MAD: 'Africa', SAK: 'Asia',
}
function inContinent(row: RankedCountry) {
  if (!continent.value) return true
  if (overseas[row.id]) return overseas[row.id] === continent.value
  return included(row.openingTerritories ?? row.members ?? [row.id], continents[continent.value])
}
const regimes = computed(() => [...new Set(countries.value.map(r => r.regime))].sort())
const ordered = computed(() => rankCountries(countries.value, metric.value, ascending.value))
const indexedNames = computed(() => new Map(all.value.map(row => [
  row.id, countrySearchKey(row),
])))
const searchWords = computed(() => fold(search.value).split(/\s+/).filter(Boolean))
const visible = computed(() => ordered.value.filter(({ row }) =>
  inContinent(row) &&
  included(row.members ?? [row.id],organizations[org.value]) &&
  (!!replay.value || !regime.value || row.regime === regime.value) &&
  searchWords.value.every(word => indexedNames.value.get(row.id)?.includes(word))))
// Reserve the full scroll range and keep a few extra rows for keyboard navigation.
const showAll = ref(false)
const offset = ref(0)
const height = ref(600)
const rowHeight = 48
watch(table, (grid, _, cleanup) => {
  offset.value = grid?.scrollTop ?? 0
  if (!grid) return
  const observer = new ResizeObserver(([entry]) => {
    if (entry) height.value = entry.contentRect.height
  })
  observer.observe(grid)
  cleanup(() => observer.disconnect())
})
const start = computed(() => showAll.value ? 0 : Math.max(0,
  Math.min(Math.floor(offset.value / rowHeight), visible.value.length - Math.ceil(height.value / rowHeight)) - 6))
const windowRows = computed(() => showAll.value ? visible.value :
  visible.value.slice(start.value, start.value + Math.ceil(height.value / rowHeight) + 13))
const remaining = computed(() => visible.value.length - start.value - windowRows.value.length)
const columns = computed(() => [...new Set<Indicator>([metric.value, 'population', 'gdp', 'perCapita', replay.value?'realGdp':'growth'])].slice(0, 4))
// A new edition can replace several old countries with a federation.
watch(all, rows => {
  if (!data.value) return
  const kept = pins.value.filter(id => rows.some(row => row.id === id))
  if (kept.length !== pins.value.length) pins.value = kept
  if (kept.length < 2) compareOpen.value = false
})
const pinned = computed(() => pins.value.flatMap(id => countries.value.filter(c => c.id === id)))
const compareQuery = ref('')
const valuesOnly = ref(false)
function clearComparisonFilter() {
  compareQuery.value = ''
  valuesOnly.value = false
}
const comparisonKeys = computed(() => {
  const words = fold(compareQuery.value).split(/\s+/).filter(Boolean)
  const orderedKeys = [metric.value, ...keys.filter(k => k !== metric.value)]
  return orderedKeys.filter(key => {
    if (valuesOnly.value && !pinned.value.some(country => country[key] != null)) return false
    if (!words.length) return true
    const [label, unit] = indicators[key]
    const value = fold([label, t(label), unit, t(unit)].join(' '))
    return words.every(word => value.includes(word))
  })
})
watch(compareOpen, clearComparisonFilter)

const hasSeries = computed(() => !!chartMetric(metric.value, pinned.value.some(c => !!c.members)))
const globalRanks = computed(() => new Map(keys.map(key => [
  key, new Map(rankCountries(countries.value, key, ascending.value).map(({ row, rank }) => [row.id, rank])),
])))
const maximum = computed(() => Math.max(.000001, ...countries.value.map(c => Math.abs(c[metric.value] ?? 0))))
const rankedCount = computed(() => ordered.value.filter(r => r.rank != null).length)
const focused = computed(() => ordered.value.find(item => item.row.id === props.selected || item.row.members?.includes(props.selected ?? '')))
async function locateFocused() {
  const index = focused.value ? visible.value.indexOf(focused.value) : -1
  const grid = table.value
  if (index < 0 || !grid) return
  // Materialize the row in the virtual window before focusing it.
  grid.scrollTop = Math.max(0, index * rowHeight - height.value / 2 + rowHeight)
  offset.value = grid.scrollTop
  await nextTick()
  const button = grid.querySelector<HTMLButtonElement>('tr[aria-rowindex="' + (index + 2) + '"] .country button')
  button?.focus({ preventScroll:true })
  button?.scrollIntoView({ block:'nearest' })
}
const sortState = (key: Indicator) => metric.value === key ? ascending.value ? 'ascending' : 'descending' : 'none'
function sort(key: Indicator) {
  ascending.value = key === metric.value && !ascending.value
  metric.value = key
}
watch([metric, ascending, search, regime, continent, org], () => {
  if (offset.value) table.value?.scrollTo(0, 0)
})
function toggle(id: string) {
  pins.value = pins.value.includes(id) ? pins.value.filter(v => v !== id) : [...pins.value, id].slice(0, 5)
  if (pins.value.length < 2) compareOpen.value = false
}
// A new link into the journal takes precedence over a previously cached table.
watch(() => props.target, target => {
  if (!target) return
  reset()
  clearFilters()
  clearComparisonFilter()
  org.value = target.organization || ''
  extraFilters.value = !!org.value
  metric.value = target.metric ?? 'gdp'
  ascending.value = false
  if (target.compare) pins.value = [...new Set(target.compare)].slice(0, 5)
  compareOpen.value = !!target.compare && pins.value.length >= 2
  table.value?.scrollTo(0,0)
}, { immediate:true })
function download() {
  const escape = (v: string) => '"' + v.replaceAll('"', '""') + '"'
  const exported = comparing.value ? comparisonKeys.value : replay.value ? historicalKeys : keys
  const rows = comparing.value ? pins.value.flatMap(id => ordered.value.filter(entry => entry.row.id === id)) : visible.value
  const date = replay.value || data.value?.date
  const headers = ['Rank', 'Country ID', 'Country', 'Date'].map(t).concat(exported.map(k => t(indicators[k][0]) + ' (' + t(indicators[k][1]) + ')'))
  const csv = [headers.map(escape).join(','), ...rows.map(({ rank, row }) =>
    [rank, row.id, escape(displayCountry(row)), date, ...exported.map(k => {
      const value = row[k]
      if (value == null) return ''
      const unit = indicators[k][2]
      return unit === 'share' || unit === 'change' ? (value * 100).toFixed(5) + '%' : value
    })].join(','))].join('\r\n')
  const link = document.createElement('a')
  link.href = URL.createObjectURL(new Blob(['\ufeff', csv], { type: 'text/csv;charset=utf-8' }))
  link.download = (comparing.value ? 'comparison-' : 'world-') + metric.value + '-' + date + '.csv'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 5000)
}

function spark(row: RankedCountry) {
  const history = row.history
  const values = history.map(item => metric.value === 'population' || metric.value === 'populationGrowth'
    ? item.population : metric.value === 'realGdp' || metric.value === 'growth' ? item.realOutputUsd
      : metric.value === 'perCapita' ? item.nominalOutputUsd / Math.max(1, item.population) : item.nominalOutputUsd)
  const low = Math.min(...values)
  const range = Math.max(...values) - low
  return values.map((n, i) => (2 + 72 * i / Math.max(1, values.length - 1)) + ',' + (range ? 23 - 20 * (n - low) / range : 13)).join(' ')
}
</script>

<template>
  <section class="ranking" :class="{ 'tools-open': toolsOpen, comparing }" aria-label="World rankings" :aria-busy="busy">
    <p v-if="failed" role="alert">Could not load country data. <button @click="emit('refresh')">Retry</button></p>
    <p v-else-if="!data" role="status">Loading country data…</p>
    <template v-else>
      <div class="topline">
        <div v-if="comparing"><h3>{{ t('Comparison') }}</h3><span>{{ data.date }}</span></div>
        <div v-else><h3>{{ indicators[metric][0] }}</h3><span>{{ indicators[metric][1] }} · {{ replay || data.date }}</span></div>
        <label v-if="!comparing"><input v-model="showAll" type="checkbox"> Show all rows</label>
        <button :disabled="comparing ? !comparisonKeys.length : !visible.length" @click="download">
          {{ comparing ? copy('Export comparison','Exportovat porovnání') : t('Export CSV') }}
        </button>
        <details v-if="!comparing && !replay && visibleRecords.length" class="records">
          <summary>World records</summary>
          <div v-for="r in visibleRecords" :key="r.metric">
            <span>{{ r.metric }} <small>{{ r.achieved }}</small></span>
            <button @click="emit('inspect',r.holder)">{{ r.holder }} · {{ recordValue(r) }}</button>
          </div>
        </details>
      </div>
      <div v-if="!comparing" class="filters">
        <label><span>Rank by</span>
          <select v-model="metric" aria-label="Rank by" @change="ascending = false">
            <optgroup v-for="group in groups" :key="group.title[0]" :label="copy(group.title[0],group.title[1])">
              <option v-for="key in group.fields" :key="key" :value="key">{{ indicators[key][0] }}</option>
            </optgroup>
          </select>
        </label>
        <button :aria-label="t(ascending ? 'Sort descending' : 'Sort ascending')" @click="ascending = !ascending">
          {{ ascending ? copy('↑ Low first','↑ Vzestupně') : copy('↓ High first','↓ Sestupně') }}
        </button>
        <label><span>Country</span><input v-model="search" aria-label="Find a ranked country" :placeholder="copy('Country or code','Stát / kód')" type="search" autocomplete="off" spellcheck="false"></label>
        <button :aria-expanded="extraFilters" @click="extraFilters = !extraFilters">
          {{ extraFilters ? 'Fewer filters' : 'More filters' }}<span v-if="regime || continent || org"> ({{ [regime, continent, org].filter(Boolean).length }})</span>
        </button>
      </div>
      <div v-if="!comparing && extraFilters" class="row-tools additional">
        <label>Government
          <select v-model="regime" :disabled="!!replay" aria-label="Filter by government">
            <option value="">All systems</option><option v-for="item in regimes" :key="item">{{ item }}</option>
          </select>
        </label>
        <select v-model="continent" aria-label="Continent"><option value="">All continents</option><option v-for="(_,k) in continents" :key="k" :value="k">{{ k }}</option></select>
        <select v-model="org" aria-label="Opening membership"><option value="">Opening membership</option><option v-for="(_,k) in organizations" :key="k" :value="k">{{ k }}</option></select>
        <button @click="clearFilters">Reset filters</button>
      </div>
      <div v-if="!comparing" class="row-tools" :class="{ replaying: replay }">
        <button :disabled="!!replay" @click="emit('map',metric)">Map this indicator</button>
        <template v-if="historical && dates.length>1">
          <button @click="play">{{ playing?'Stop replay':'Replay ranks' }}</button>
          <span>Table only</span><select :value="replay" aria-label="Ranking date" @change="stop();replay=($event.target as HTMLSelectElement).value">
            <option value="">Current edition</option><option v-for="d in dates" :key="d">{{ d }}</option>
          </select>
        </template>
        <small v-if="stats.length">World mean · {{ stats[0] }} &nbsp; / &nbsp; Median · {{ stats[1] }}</small>
      </div>
      <div v-if="!comparing" class="context" role="status">
        <span>{{ visible.length }} of {{ countries.length }} countries · {{ rankedCount }} ranked</span>
        <button
          v-if="focused?.rank && visible.includes(focused)" class="rank-locate" type="button"
          :title="copy('Jump to the selected country','Přejít na vybraný stát')" @click="locateFocused"
        ><b>#{{ focused.rank }}</b> {{ displayCountry(focused.row) }} · {{ formatValue(focused.row, metric) }} ↓</button>
      </div>
      <div class="pinned" :class="{ picking:pins.length > 0 }">
        <button v-if="starred.length && !comparing" :disabled="pins.length>=5 || starred.every(c=>pins.includes(c.id))" @click="pinWatched">Add watched countries</button>
        <button v-for="c in pinned" :key="c.id" :aria-label="t('Remove') + ' · ' + displayCountry(c)" @click="toggle(c.id)">{{ displayCountry(c) }} ×</button>
        <span v-if="pinned.length < 2">Select 2–5 countries to compare.</span>
        <template v-else>
          <button class="compare-toggle" :disabled="!!replay" :aria-expanded="compareOpen" @click="compareOpen = !compareOpen">{{ compareOpen ? 'Back to list' : 'Compare selected' }}</button>
          <template v-if="pinned.length === 2 && !replay">
            <button v-if="hasSeries" @click="emit('compare', pins[0]!, pins[1]!, metric)">Compare trends</button>
            <details v-else class="alternative-trends">
              <summary>{{ copy('GDP and population trends','Vývoj HDP a populace') }}</summary>
              <small>This indicator has no comparable time series. Choose a trend instead.</small>
              <button @click="emit('compare', pins[0]!, pins[1]!, 'gdp')">GDP trend</button>
              <button @click="emit('compare', pins[0]!, pins[1]!, 'population')">Population trend</button>
            </details>
          </template>
          <button @click="pins = []; compareOpen = false">Clear</button>
        </template>
      </div>
      <div v-if="comparing" class="comparison-find">
        <input
          v-model="compareQuery" type="search" :aria-label="copy('Find an indicator','Najít ukazatel')"
          :placeholder="copy('Find an indicator…','Najít ukazatel…')" autocomplete="off"
        >
        <label>
          <input v-model="valuesOnly" type="checkbox">
          {{ copy('With data','S údaji') }}
        </label>
        <span role="status">{{ comparisonKeys.length }} / {{ keys.length }}</span>
      </div>
      <div v-if="comparing" class="grid comparison-grid" tabindex="0" :aria-label="t('Selected countries')">
        <table class="comparison-table" :class="{ pair: pinned.length === 2 }" aria-label="Selected countries">
          <thead><tr>
            <th scope="col">Indicator</th>
            <th v-for="c in pinned" :key="c.id" scope="col">
              <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(c.flag)" width="100%" height="100%" /></svg>
              {{ displayCountry(c) }}
            </th>
          </tr></thead>
          <tbody>
            <tr v-if="!comparisonKeys.length">
              <td :colspan="pinned.length+1" class="empty-ranks">
                {{ copy('No matching indicators.','Žádný ukazatel neodpovídá hledání.') }}
                <button @click="clearComparisonFilter">{{ copy('Show all','Zobrazit vše') }}</button>
              </td>
            </tr>
            <tr v-for="key in comparisonKeys" :key="key">
              <th scope="row">{{ indicators[key][0] }}<small>{{ indicators[key][1] }}</small></th>
              <td v-for="c in pinned" :key="c.id">
                <div v-if="c[key]!=null" class="track"><i :class="{ negative: c[key]! < 0 }" :style="{width:Math.abs(c[key]!)/Math.max(.0001,...pinned.map(p=>Math.abs(p[key] ?? 0)))*100+'%'}" /></div>
                {{ cell(c, key) }}
                <small v-if="globalRanks.get(key)?.get(c.id)" class="rank-position">
                  {{ copy('World #','Pořadí · ') }}{{ globalRanks.get(key)?.get(c.id) }}
                </small>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
      <div v-else-if="visible.length" ref="table" class="grid" tabindex="0" @scroll="offset = table?.scrollTop ?? 0">
        <table class="ranking-table" aria-label="Country rankings" :aria-rowcount="visible.length + 1">
          <thead><tr>
            <th scope="col">Rank</th><th scope="col">Country</th>
            <th v-for="key in columns" :key="key" scope="col" :aria-sort="sortState(key)">
              <button @click="sort(key)">{{ indicators[key][0] }} {{ metric === key ? ascending ? '↑' : '↓' : '' }}<small v-if="columnUnit(key)">{{ columnUnit(key) }}</small></button>
            </th>
          </tr></thead>
          <tbody>
            <tr v-if="start" aria-hidden="true"><td class="gap" :colspan="columns.length + 2" :style="{ height: start * rowHeight + 'px' }" /></tr>
            <tr
              v-for="({ row, rank }, index) in windowRows" :key="row.id" v-memo="[row, rank, start + index, columns, lastYear, maximum, selected === row.id, pins.includes(row.id), pins.length >= 5, prefs.language, prefs.currency]"
              :aria-rowindex="start + index + 2"
              :style="{ height: rowHeight + 'px' }"
              :class="{ pinnedRow: pins.includes(row.id), focusRow: selected === row.id }"
            >
              <td>{{ rank == null ? '—' : rank }}<small v-if="rank && lastYear.get(row.id)" title="Change in rank over one year">{{ lastYear.get(row.id)! > rank ? '↑' : lastYear.get(row.id)! < rank ? '↓' : '–' }}{{ Math.abs(lastYear.get(row.id)!-rank) || '' }}</small></td>
              <th scope="row">
                <div class="country">
                  <input
                    type="checkbox" :aria-label="t('Compare') + ' ' + displayCountry(row)" :checked="pins.includes(row.id)"
                    :disabled="pins.length >= 5 && !pins.includes(row.id)" @change="toggle(row.id)"
                  >
                  <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(row.flag)" width="100%" height="100%" /></svg>
                  <button :title="t('Show on map') + ' · ' + displayCountry(row)" @click="emit('inspect', row.chair ?? row.id)">{{ displayCountry(row) }}</button>
                </div>
              </th>
              <td v-for="key in columns" :key="key" :class="{ activeMetric: key === metric }">
                <div class="measure">
                  <span :title="formatValue(row, key)">{{ cell(row, key) }}</span>
                  <svg
                    v-if="key === metric && ['gdp','perCapita','realGdp','population'].includes(key) && row.history.length > 1"
                    class="spark" viewBox="0 0 76 26" role="img" :aria-label="displayCountry(row) + ' · ' + t('Monthly trend')"
                  >
                    <polyline :points="spark(row)" fill="none" stroke="currentColor" stroke-width="2" />
                  </svg>
                </div>
                <div v-if="key === metric && row[key] != null" class="track">
                  <i :class="{ negative: row[key]! < 0 }" :style="{ width: Math.abs(row[key]!) / maximum * 100 + '%' }" />
                </div>
              </td>
            </tr>
            <tr v-if="remaining" aria-hidden="true"><td class="gap" :colspan="columns.length + 2" :style="{ height: remaining * rowHeight + 'px' }" /></tr>
          </tbody>
        </table>
      </div>
      <p v-else class="empty-ranks" role="status">No countries match. <button v-if="!extraFilters" @click="clearFilters">Reset filters</button></p>
      <small v-if="!comparing">Ranks stay global when filtering and follow the selected sort direction. A dash means no published figure. Bars show magnitude, lines show up to 13 monthly observations per country. GDP is annualized unless marked as a 12-month total.</small>
    </template>
  </section>
</template>

<style scoped>
.records { padding: 6px 0; }
.records[open] { flex-basis: 100%; padding-bottom: 10px; border-bottom: 1px solid var(--line); }
.records summary {cursor:pointer;color:var(--gold)}
.records div {display:flex;align-items:center;justify-content:space-between;gap:6px;flex-wrap:wrap;margin-top:6px}
.records small {color:var(--muted)}

.ranking { flex:auto; display:flex; flex-direction:column; min-height:0; font-size: 13px; font-variant-numeric: tabular-nums; min-width: 0; }
.ranking > :not(.grid) { flex-shrink:0 }
.topline, .context, .pinned, .country { display: flex; align-items: center; gap: 7px; }
.topline, .context, .pinned { flex-wrap: wrap; }
.topline > div { margin-right: auto; }
.topline label { display: flex; align-items: center; gap: 4px; }
small { display: block; font-size: 12px; margin-top: 6px; font-weight: 400; }
.filters { display: grid; grid-template-columns: 1.3fr auto 1fr auto; gap: 8px; align-items: end; }
.filters label { display: grid; gap: 4px; min-width: 0; font-size: 12px; }
.filters select, input[type=search] { width: 100%; min-width: 0; height: 36px; font-size: 14px; }
input[type=search] { background: var(--raised); color: var(--text); border: 1px solid var(--line); padding: 6px 9px; }
button[aria-expanded=true] { border-color: var(--mint); color: var(--mint); background: var(--hover); }
.grid { overflow: auto; overflow-anchor: none; border-bottom: 1px solid var(--line); }
table { width: 100%; margin-top: 0; border-collapse: separate; border-spacing: 0; }
th, td { padding: 5px 8px; text-align: right; border-bottom: 1px solid var(--line); }
thead th { position: sticky; top: 0; z-index: 1; }
thead button, .country button { min-height: 30px; border: none; background: transparent; padding: 3px; font-weight: 600; }
.ranking-table td.gap { padding: 0; border: 0; }
.ranking-table tbody :is(th,td) { padding-block: 2px; }
.ranking-table tbody small { margin: 0; }
.country button { text-align: left; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
.country input { width: 16px; height: 16px; margin: 0; flex: none; accent-color: var(--mint); }
.country svg { width: 23px; flex: none; }
tbody th, thead th:nth-child(2) { text-align: left; }
tbody th { min-width: 160px; max-width: 225px; }
tbody td { white-space: nowrap; }
tr:nth-child(even) { background: #ffffff04; }
.focusRow td:first-child { border-left: 3px solid var(--gold); }
.activeMetric, b, [aria-sort=ascending] button, [aria-sort=descending] button { color: var(--mint); }
.track { width: 100%; height: 2px; margin-top: 3px; background: var(--line); }
.track i { display: block; background: var(--mint); height: 100%; }
.track .negative { background: var(--bad); }
.spark { width: 64px; height: 16px; display: block; margin-left: auto; }
@media (min-width: 980px) {
  .measure { display: flex; align-items: center; justify-content: flex-end; gap: 8px; }
  .spark { order: -1; margin: 0 auto 0 0; width: 56px; }
  .filters label { display: flex; align-items: center; gap: 8px; white-space: nowrap; }
}
@media (max-width: 680px) {
  .ranking:not(.tools-open) .topline > :is(button, label, details),
  .ranking:not(.tools-open) .row-tools:not(.additional, .replaying) { display: none; }
  .filters { grid-template-columns: minmax(0,1fr) minmax(104px,auto); gap:5px; margin-bottom:5px }
  .filters label > span, .ranking:not(.tools-open) > small { display:none }
  .filters > button { padding-inline:6px; font-size:13px }
  .filters select { font-size:16px }
  .country svg { display: none; }
  th, td { padding: 7px 4px; }
  tbody th { min-width: 110px; }
  .filters button, .filters select, .filters input[type=search], .row-tools :is(button,select), .topline :is(button,label,summary) { min-height: 42px; }
  .records summary { line-height: 42px; }
  .records { padding: 0; }
  table.ranking-table :is(td, th):nth-child(n+4) { display: none; }
  .country button { font-size: 12px; }

}
/* Keep country names and units attached to the numbers as the reader pans. */
.comparison-find { display:flex; align-items:center; gap:10px; min-width:0; margin:4px 0 8px; color:var(--muted) }
.alternative-trends { min-width:0 }
.alternative-trends[open] { flex:1 0 100% }
.alternative-trends summary { cursor:pointer; padding:7px; color:var(--mint) }
.alternative-trends small { margin:2px 0 7px }
.comparison-find label { display:flex; align-items:center; gap:4px; cursor:pointer; white-space:nowrap; min-height:34px }
.comparison-find label input { margin:0; width:17px; height:17px }
.comparison-find > input { flex:1; max-width:450px; font-size:16px }
.comparison-grid { scroll-padding:58px 0 0 min(34vw,220px) }
.comparison-table thead th { text-align:right; min-width:132px; max-width:200px; vertical-align:bottom }
.comparison-table thead svg { width:21px; vertical-align:middle; margin-right:4px }
.comparison-table th:first-child { position:sticky; left:0; background:var(--raised); text-align:left; min-width:145px; width:24%; max-width:220px; border-right:1px solid var(--line) }
.comparison-table thead th:first-child { z-index:2 }
.comparison-table td { min-width:126px; padding:8px 10px }
.comparison-table small { margin-top:3px; line-height:1.35 }
.comparison-table td + td { border-left:1px solid var(--ruling) }
.comparison-table .track { margin:2px 0 5px }
.comparison-table tbody th { color:var(--text); font-weight:600 }
.comparison-table td small.rank-position { font-size:12px; line-height:1.35 }
.comparison-table .empty-ranks, .empty-ranks { padding:18px 0; white-space:normal; text-align:left; line-height:1.5 }
.rank-locate { text-align:left; overflow-wrap:anywhere; font-size:inherit; line-height:1.3 }
:root .journal .ranking .pinned.picking { display:flex; margin:0 0 8px; gap:5px }
.picking button { font-size:inherit }
.picking button[aria-expanded] { font-weight:600; color:var(--mint); border-color:currentColor }
.grid:not(.comparison-grid) { scroll-padding-top:62px }
.filters select { text-overflow:ellipsis }
@media (max-width:680px) {
  input[type=search] { font-size:16px; min-height:42px }
  .picking button { padding:5px 8px; min-height:40px }
  .context { line-height:1.3 }
  .comparison-find { gap:6px; font-size:12px }
  .comparison-find input::placeholder { font-size:14px }
  .comparison-find label { min-height:42px }
  .alternative-trends summary { padding:10px 6px }
  .comparison-table th:first-child { min-width:96px; max-width:125px; width:30vw }
  .comparison-table thead th:not(:first-child) { min-width:90px; max-width:142px }
  .comparison-table thead svg { display:block; margin:0 0 4px auto; width:20px }
  .comparison-table td { min-width:92px; padding:6px 5px }
  .comparison-table.pair { table-layout:fixed }
  .comparison-table.pair :is(td,th,th:first-child) { padding-inline:3px; word-break:normal; overflow-wrap:anywhere; white-space:normal; min-width:0 }
  .comparison-table.pair th:first-child { width:34% }
  .comparison-table td small { white-space:normal }
  .comparison-table small { font-size:11.5px }
  .country input { width:20px; height:20px }
  .country { gap:3px }
  .ranking-table .country button { min-width:0; padding:0 2px; overflow-wrap:anywhere;
    display:-webkit-box; -webkit-line-clamp:3; -webkit-box-orient:vertical; max-height:42px }
  .row-tools.additional > label { flex:1 0 100%; min-width:0 }
  .row-tools.additional > label select { width:100% }
  .row-tools.additional > select { flex:1 1 36%; min-width:0; text-overflow:ellipsis }
}
</style>
