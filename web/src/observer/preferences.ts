import { language, numberFormat } from '../format'
import { czechName, regionCodes } from './region-codes'
export { czechName } from './region-codes'
import { reactive, watch, watchEffect } from 'vue'
import type { WorldEvent } from '../api'

const device = navigator as Navigator & { deviceMemory?: number; connection?: { saveData?: boolean; effectiveType?: string } }
export function slowConnection() {
  const net = device.connection
  return !!net?.saveData || ['slow-2g', '2g'].includes(net?.effectiveType ?? '')
}
// Use device hints only as the initial setting. A saved manual choice always wins.
const constrained = slowConnection() || (device.deviceMemory ?? Infinity) <= 2 ||
  (device.hardwareConcurrency > 0 && device.hardwareConcurrency <= 2)
export const defaults = {
  language: 'en', theme: 'light', density: 'comfortable', scale: 100, currency: 'USD',
  saver: constrained, reduced: false, contrast: false, panel: 40, collapsed: false, ticker: true, alerts: true,
  singleKeys:true, quick:true, retract:false, scaleBar:true, readout:true, stars: [] as string[], tourDone: false, briefOverview: false,
}
export const prefs = reactive({ ...defaults })
try {
  const saved = JSON.parse(localStorage.getItem('geo.atlas.v1') || '{}')
  for (const [k,v] of Object.entries(defaults))
    if (typeof saved[k] === typeof v && (!Array.isArray(v) || Array.isArray(saved[k])))
      Object.assign(prefs, { [k]: saved[k] })
} catch { /* The atlas also works without storage. */ }
watch(prefs, () => {
  try { localStorage.setItem('geo.atlas.v1', JSON.stringify(prefs)) } catch { /* private browsing */ }
})
watchEffect(() => {
  const root = document.documentElement
  language.value = prefs.language
  root.classList.toggle('contrast', prefs.contrast)
  root.lang = prefs.language
  root.dataset.theme = prefs.theme
  root.dataset.density = prefs.density
  root.classList.toggle('still', prefs.reduced || prefs.saver)
  root.style.setProperty('--reading-scale', String(prefs.scale / 100))
})
export function star(id: string) {
  prefs.stars = prefs.stars.includes(id) ? prefs.stars.filter(i => i !== id) : [...prefs.stars, id]
}
export const importance = ['Routine', 'Regional', 'National', 'Major', 'Breaking']
export function priority(e: WorldEvent) {
  if (e.priority != null) return e.priority
  if (/^nuclear_(use|interception|breach)$|fictional_nuclear_use|constitutional_change|territorial_cession_effective|war_declared|war_opened|war_renewed|war_started|peace_signed|peace_agreement|state_collapse/.test(e.type)) return 4
  if (/nuclear_(policy|council|custody|accord|treaty_changed)|crisis|coup|default|debt_distress|ceasefire|invasion|revolution|disaster/.test(e.type)) return 3
  if (/election|government|cabinet|treaty|tariff|reform|milestone|political_change/.test(e.type)) return 2
  return e.regionId ? 1 : 0
}
export function concerns(e: WorldEvent, ids: string[]) {
  return ids.includes(e.countryId) || !!e.partnerCountryId && ids.includes(e.partnerCountryId) ||
    !!e.reports?.some(r => ids.includes(r.countryId) || !!r.partnerCountryId && ids.includes(r.partnerCountryId))
}
export function displayCountry(c:{id:string;name:string;flag?:string|null}) {
  if (prefs.language !== 'cs') return c.name
  if (c.flag === 'sim-regional') return c.name
  if (c.id === 'SRB' && c.name === 'Serbia') return 'Srbsko'
  if (c.id === 'SRB' && c.name === 'Serbia and Montenegro') return 'Srbsko a Černá Hora'
  return czechName(c.id) ?? c.name
}
export function countrySearchKey(country: {id:string; name:string; flag?:string|null}) {
  return fold([country.name, country.id, regionCodes[country.id], czechName(country.id), displayCountry(country)].join(' '))
}
export const compact = numberFormat({ notation: 'compact', maximumFractionDigits: 2 }).format
export function currency(usd: number, rates: { currency: string; unitsPerDollar: number }[]) {
  const code = prefs.currency
  const factor = code === 'USD' ? 1 : rates.find(r => r.currency === code)?.unitsPerDollar
  return compact(usd * (factor ?? 1)) + ' ' + (factor ? code : 'USD')
}
export const fold = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()
