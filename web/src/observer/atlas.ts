import { communityTheme, groupName } from '../communities'
import { faithTheme, type FaithLayer } from '../faith'
import { pressureLabel } from './pressure'
import { computed, type InjectionKey, shallowRef, watch, type Ref } from 'vue'
import { request, type World, type SecurityProfile } from '../api'
import { formatValue, type Indicator, type RankedCountry, indicators } from '../rankings'
import type { Metric } from '../map-metrics'
export type AtlasSummary = { severe?:number|null; wars:number|null; unemployment:number|null; recessions:number|null; directory:{ id:string; names:string[] }[] }
type Alignment = { countryId: string; economy: string[]; defense: string[]; talks: string[]; frozen?: string[] }
export type Lens = Indicator | 'nationality' | 'language' | 'faith' | 'relations' | 'borders' | 'blocs'
export type Mode = keyof typeof modes
export const modes = {
  atlas: 'Political atlas', political: 'Country borders', economy: 'Economy', people: 'Demography', nationality:'Nationalities', language:'Mother tongues', faith: 'Religion', relations: 'Diplomacy', blocs: 'Trade and defense partners',
  conflicts: 'Conflicts', crises: 'Crisis pressure', energy: 'Energy', government: 'Political regimes', science: 'Technology',
  trade: 'Transport hubs', climate: 'Environment', borders: 'Territorial changes',
}
export const presets: Partial<Record<Mode, Metric>> = { economy: 'gdp', people: 'density', government: 'regime', science: 'industryTechnology' }
export const themes: Partial<Record<Mode, Lens>> = { nationality:'nationality', language:'language', faith: 'faith', crises: 'crisisPressure', relations: 'relations', blocs: 'blocs', energy: 'energy', climate: 'pollution', borders: 'borders' }
export type Theme = {
  label: string; legend: string[]; bounds: number[]; values: Map<string, number>; display: Map<string, string>
  observer?: string; actual?: boolean; colors?: string[]
  regional?: { values: Map<string, number>; display: Map<string, string> }
}
export interface RankingSnapshot { date: string; branchId?: string; rows: RankedCountry[]; summary: AtlasSummary }
export interface Pulse {
  date: string; branchId: string; territory: string; row: RankedCountry | null
  comparisons: Partial<Record<Indicator, { higher: number; lower: number; count: number }>>
}
export type MapRow = Pick<RankedCountry, 'id' | 'gdp' | 'growth' | 'stability' | 'members'>
interface MapSnapshot { wars?:number|null; severe?:number|null; date: string; branchId?: string; rows: MapRow[]; published?: string }
export const rankingKey: InjectionKey<{
  data: Ref<RankingSnapshot | undefined>; failed: Ref<boolean>; refresh: (staleOnly?: boolean) => void
  compareOpen: Ref<boolean>; tableOpen: Ref<boolean>; deskOpen: Ref<boolean>
}> = Symbol('rankings')

export function useAtlas(world: Ref<World | undefined>, scenario: Ref<string | undefined>, date: Ref<string>,
  selected: Ref<string | undefined>, lens: Ref<Lens>, thematic: Ref<boolean> = shallowRef(true),
  translate = (text: string) => text, countryName = (country: { id: string; name: string }) => country.name, contrast: Ref<boolean> = shallowRef(false),
  regionName = (region: { id: string; name: string }) => region.name) {
  const snapshot = shallowRef<RankingSnapshot>()
  const overview = shallowRef<MapSnapshot>()
  const pulse = shallowRef<Pulse>()
  const tableOpen = shallowRef(false)
  const deskOpen = shallowRef(false)
  const compareOpen=shallowRef(false)
  const details = computed(() => compareOpen.value || tableOpen.value || deskOpen.value || thematic.value)
  const alignment = shallowRef<Alignment>()
  const ties = shallowRef<SecurityProfile['relationships']>()
  const failed = shallowRef(false)
  const retry = shallowRef(0)
  // Each simulated day consumes one revision. Extra revisions invalidate both
  // projections, including purchases from other sessions and missed push messages.
  const period = computed(() => {
    const w = world.value
    if (!w) return ''
    const extra = w.revision - Date.parse(w.date) / 86400000
    return [w.branchId, w.date.slice(0, 7), extra, w.constitution?.states.length,
      w.constitution?.federations.length, w.constitution?.order?.governments.map(g => g.id + g.status).join(','),
      w.administration?.length].join('/')
  })
  watch([scenario, date, period, retry, details], async (current, previous, clean) => {
    const changed = current.slice(0, 4).some((value, i) => value !== previous[i])
    if (changed) {
      snapshot.value = undefined
      overview.value = undefined
    }
    failed.value = false
    if (scenario.value !== 'world-2000' || !world.value || snapshot.value || (!details.value && overview.value)) return
    const controller = new AbortController()
    clean(() => controller.abort())
    const query = date.value ? '?date=' + date.value : ''
    const { signal } = controller
    try {
      if (!details.value) {
        const data = await request<MapSnapshot>('/world-2000/atlas' + query, { signal })
        if (!signal.aborted) overview.value = data
      } else {
        const data = await request<RankingSnapshot>('/world-2000/rankings' + query, { signal })
        if (!signal.aborted) snapshot.value = data
      }
    } catch { if (!signal.aborted) failed.value = true }
  }, { immediate: true })
  watch([scenario, date, period, selected, details, retry], async (_, __, clean) => {
    if (details.value && pulse.value?.territory === selected.value && current(pulse.value)) return
    pulse.value = undefined
    if (scenario.value !== 'world-2000' || !world.value || !selected.value || details.value || snapshot.value) return
    const controller = new AbortController()
    clean(() => controller.abort())
    const { signal } = controller
    const query = new URLSearchParams({ territory: selected.value })
    if (date.value) query.set('date', date.value)
    try {
      const data = await request<Pulse>('/world-2000/pulse?' + query, { signal })
      if (!signal.aborted) pulse.value = data
    } catch {
      if (signal.aborted) return
      // During a rolling upgrade the server may only have full rankings.
      try {
        const data = await request<RankingSnapshot>('/world-2000/rankings' + (date.value ? '?date=' + date.value : ''), { signal })
        if (!signal.aborted) snapshot.value = data
      } catch { if (!signal.aborted) failed.value = true }
    }
  }, { immediate: true })
  watch([scenario, date, period, selected, lens, retry], async (_,__,clean) => {
    ties.value = undefined
    alignment.value = undefined
    const blocs = lens.value === 'blocs'
    if ((!blocs && lens.value !== 'relations') || !selected.value || scenario.value !== 'world-2000') return
    const controller = new AbortController()
    clean(() => controller.abort())
    const query = new URLSearchParams({ territory: selected.value, view: blocs ? 'blocs' : 'relationships' })
    if (date.value) query.set('date', date.value)
    try {
      const url = '/world-2000/security?' + query
      if (blocs) {
        const data = await request<Alignment>(url, { signal: controller.signal })
        if (!controller.signal.aborted && data.countryId === selected.value && data.economy && data.defense && data.talks)
          alignment.value = data
      } else {
        const data = await request<Pick<SecurityProfile, 'relationships'>>(url, { signal: controller.signal })
        if (!controller.signal.aborted) ties.value = data.relationships
      }
    } catch { if (!controller.signal.aborted) failed.value = true }
  }, { immediate: true })
  function current(data: MapSnapshot | RankingSnapshot | Pulse | undefined) {
    const w = world.value
    return !!(w && data && (!data.branchId || data.branchId === w.branchId) && data.date <= w.date &&
      (!date.value || w.date === date.value) && !!date.value === w.historical)
  }
  const rows = computed(() => current(snapshot.value) ? snapshot.value!.rows : [])
  const activePulse = computed(() => !rows.value.length && pulse.value?.territory === selected.value && current(pulse.value)
    ? pulse.value : undefined)
  const detailRows = computed(() => activePulse.value?.row ? [activePulse.value.row] : rows.value)
  const comparisons = computed(() => activePulse.value?.comparisons)
  const mapRows = computed(() => rows.value.length ? rows.value : current(overview.value) ? overview.value!.rows : [])
  const published = computed(() => rows.value.length ? rows.value.find(r => r.history.length)?.history.at(-1)?.published :
    current(overview.value) ? overview.value?.published : undefined)
  const rankings = {
    tableOpen, deskOpen, compareOpen,
    data: computed(() => rows.value.length ? snapshot.value : undefined),
    failed,
    refresh(staleOnly = false) {
      if (!staleOnly || failed.value || (snapshot.value && snapshot.value.date !== world.value?.date)) retry.value++
    },
  }
  const affiliation = shallowRef('')
  const layer = shallowRef<FaithLayer>()
  const populationNames = shallowRef<string[]>([])
  watch(lens, () => { affiliation.value = ''; populationNames.value = [] }, {flush:'sync'})
  watch([scenario, date, period, retry, thematic, lens, affiliation], async (_, __, clean) => {
    layer.value = undefined
    if (!thematic.value || scenario.value !== 'world-2000' || !['language','nationality','faith'].includes(lens.value) || !world.value) return
    const controller = new AbortController()
    clean(() => controller.abort())
    const query = new URLSearchParams()
    if (affiliation.value) query.set('group', affiliation.value)
    if (date.value) query.set('date', date.value)
    try {
      const population = lens.value !== 'faith'
      if (population) query.set('kind',lens.value)
      const route = population ? 'community-map' : 'faith-map'
      const result = await request<FaithLayer>('/world-2000/' + route + '?' + query, {signal:controller.signal})
      if (!controller.signal.aborted) {
        layer.value = result
        if (population) populationNames.value = result.names
      }
    } catch { if (!controller.signal.aborted) failed.value = true }
  }, { immediate:true })
  const locked = shallowRef<{key:Lens; bounds:number[]; floor:number} | undefined>()
  watch([scenario, lens], () => { locked.value = undefined })
  function lockScale(enabled:boolean) {
    const first = Math.min(...theme.value.values.values())
    locked.value = enabled && Number.isFinite(first) ? {key:lens.value, bounds:[...theme.value.bounds], floor:first} : undefined
  }
  const theme = computed<Theme>(() => {
    const key = lens.value
    const values = new Map<string, number>()
    const display = new Map<string, string>()
    if (key==='language' || key==='nationality') return communityTheme(layer.value, affiliation.value, key==='language', translate)
    if (key === 'faith') return faithTheme(layer.value, affiliation.value, translate)
    if (key === 'blocs') {
      const legend = ['No shared treaty', 'Treaty negotiations', 'Economic bloc', 'Defense pact', 'Both treaties', 'Selected country', 'Cooperation suspended']
      const data = alignment.value
      const country = world.value?.countries.find(c => c.id === selected.value)
      if (country && data?.countryId === country.id) {
        const economy = new Set(data.economy)
        const defense = new Set(data.defense)
        const talks = new Set(data.talks)
        const frozen = new Set(data.frozen)
        for (const { id } of world.value?.countries ?? []) {
          const value = id === country.id ? 5 : frozen.has(id) ? 6 : defense.has(id) ? (economy.has(id) ? 4 : 3)
            : economy.has(id) ? 2 : talks.has(id) ? 1 : 0
          values.set(id, value)
          display.set(id, translate(legend[value]!) + (value === 6 && economy.has(id) ? ' · ' + translate('Economic bloc') : '') +
            (value > 1 && talks.has(id) ? ' · ' + translate('Treaty negotiations') : ''))
        }
      }
      const colors = contrast.value
        ? ['#445469', '#f0933f', '#3cc6be', '#86acff', '#be80d4', '#fff099', '#ff526e']
        : ['#486269', '#dfa062', '#4bb28e', '#79a7da', '#ba91c8', '#f4df91', '#d46965']
      return { values, display, colors, label: country ? translate('Trade and defense partners') + ' · ' + countryName(country)
        : 'Select a country', bounds: [.5, 1.5, 2.5, 3.5, 4.5, 5.5], legend }
    }
    if (key === 'relations') {
      for (const r of ties.value ?? []) {
        values.set(r.countryId,r.towardPartner)
        display.set(r.countryId,String(r.towardPartner))
      }
      const country = world.value?.countries.find(c => c.id === selected.value)
      return { values, display, label: country ? translate('Relations') + ' · ' + countryName(country) : 'Select a country', bounds:[-50,-10,10,50], legend:['Hostile','Cool','Neutral','Friendly','Close relations'] }
    }
    if (key === 'borders') {
      // Distant view shows the most important live process per state. Close up,
      // only a region affected by the proposal should get the corresponding tint.
      const regional = { values: new Map<string, number>(), display: new Map<string, string>() }
      const legend = ['Monitoring', 'Settled', 'Negotiations', 'Regional ballot', 'Certified vote', 'Ratified', 'Process suspended']
      const stage = new Map([
        ['Monitoring', 0], ['Independent', 1], ['Federation', 1], ['Reunified', 1], ['Enacted', 1],
        ['Declared', 1], ['Transferred', 1], ['Renewed talks', 2], ['Peace agreement', 2], ['Consultation', 4],
        ['Negotiations', 2], ['Petition', 2], ['Authorized', 3], ['Recount', 3],
        ['Certified', 4], ['Recognition', 5], ['Ratified', 5], ['Suspended', 6],
      ])
      const sovereigns = new Set(world.value?.countries.map(c => c.id))
      function add(ids: string[], regions: string[], state: string, label: string) {
        const value = stage.get(state)
        if (value == null) return
        for (const id of ids) {
          if (!sovereigns.has(id) || value <= (values.get(id) ?? -1)) continue
          values.set(id, value)
          display.set(id, label)
        }
        for (const id of regions.length ? regions : ids) {
          if (value <= (regional.values.get(id) ?? -1)) continue
          regional.values.set(id, value)
          regional.display.set(id, label)
        }
      }
      const constitution = world.value?.constitution
      for (const p of constitution?.processes ?? [])
        add([...p.members, p.id], p.regions, p.stage, countryName(p) + ' · ' + translate(p.stage))
      for (const b of constitution?.order?.ballots ?? []) {
        const ids = b.recipient ? [b.parent, b.recipient] : b.stage === 'Enacted' ? [b.parent, b.movement] : [b.parent]
        add(ids, [b.region], b.interrupted ? 'Suspended' : b.stage,
          regionName({ id: b.region, name: b.name }) + ' · ' + translate(b.reason || b.stage))
      }
      const colors = contrast.value
        ? ['#668296', '#3cc6be', '#f0933f', '#fff099', '#86acff', '#be80d4', '#ff526e']
        : ['#6c838d', '#4bb28e', '#dfa062', '#f4df91', '#79a7da', '#ba91c8', '#d46965']
      return { values, display, regional, colors, label: 'Territorial changes', bounds: [.5, 1.5, 2.5, 3.5, 4.5, 5.5], legend }
    }
    const numbers: number[] = []
    for (const r of rows.value) {
      const v = r[key]
      if (v == null) continue
      numbers.push(v)
      for (const id of r.members ?? [r.id]) {
        values.set(id, v)
        const category = key === 'crisisPressure' && r.pressureKind ? translate(pressureLabel(r.pressureKind)) + ' · ' : ''
        display.set(id,category + formatValue(r,key))
      }
    }
    if (key === 'monthlyBalance' || key === 'fiscalBalance') {
      return { values, display, label: indicators[key][0], bounds: [-.08, -.03, 0, .03],
        legend: ['< −8 %', '−8 – −3 %', '−3 – 0 %', '0 – 3 %', '≥ 3 %'] }
    }
    if (key === 'overdueBills') {
      return { values, display, label: indicators[key][0], bounds: [1e-10, .01, .05, .2],
        legend: ['0 %', '< 1 %', '1 – 5 %', '5 – 20 %', '≥ 20 %'] }
    }
    if (key === 'warCount' || key === 'borderPressure') {
      const colors = ['#d4dfdc', '#f4d18c', '#df9156', '#bd4d37', '#782b45']
      const bounds = key === 'warCount' ? [1, 2, 3, 5] : [.01, 10, 30, 60]
      const legend = key === 'warCount' ? ['0', '1', '2', '3–4', '≥ 5'] : ['0', '< 10', '10–30', '30–60', '60–100']
      return { values, display, label: indicators[key][0], colors, bounds, legend }
    }
    if (key === 'crisisPressure') {
      return { values, display, label: indicators[key][0], bounds: [10, 25, 45, 70],
        legend: ['< 10', '10–25', '25–45', '45–70', '70–100'] }
    }
    numbers.sort((a,b) => a-b)
    const frozen = locked.value?.key === key ? locked.value : undefined
    const bounds = frozen?.bounds ?? [...new Set([.2,.4,.6,.8].map(p => numbers[Math.floor(numbers.length*p)]!))].filter(v => v > numbers[0]!)
    const legend = numbers.length ? [frozen?.floor ?? numbers[0]!, ...bounds].map((n,i) =>
      i===0 && frozen && bounds.length ? '< ' + formatValue({[key]:bounds[0]},key) : '≥ ' + formatValue({ [key]: n },key)) : []
    return { label:indicators[key][0], legend, bounds, values, display }
  })
  const worldCounts=computed(()=>rows.value.length?snapshot.value?.summary:current(overview.value)?overview.value:undefined)
  const communityChoices = computed(()=>populationNames.value.map(id=>({id,label:groupName(id)}))
    .sort((a,b)=>a.label.localeCompare(b.label)))
  return { communityChoices, affiliation, worldCounts, rows, detailRows, comparisons, mapRows, published, rankings, theme, locked, lockScale, period, failed, retry, summary:computed(()=>rows.value.length ? snapshot.value?.summary : undefined) }
}
