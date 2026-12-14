import { language } from '../format'
import { regionCodes } from './region-codes'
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
  language: 'en', theme: 'dark', density: 'comfortable', scale: 100, currency: 'USD',
  saver: constrained, reduced: false, contrast: false, panel: 40, collapsed: window.matchMedia('(max-width: 760px), (max-height: 580px)').matches, ticker: true, alerts: true,
  stars: [] as string[], tourDone: false,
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
  if (/constitutional_change|territorial_cession_effective|war_declared|war_opened|war_started|peace_signed|peace_agreement|state_collapse/.test(e.type)) return 4
  if (/crisis|coup|default|debt_distress|ceasefire|invasion|revolution|disaster/.test(e.type)) return 3
  if (/election|government|cabinet|treaty|tariff|reform|milestone|political_change/.test(e.type)) return 2
  return e.regionId ? 1 : 0
}
export function concerns(e: WorldEvent, ids: string[]) {
  return ids.includes(e.countryId) || !!e.partnerCountryId && ids.includes(e.partnerCountryId)
}
const cs = new Intl.DisplayNames(['cs'], { type: 'region' })
const historicalNames: Record<string,string> = {
  CSK:'Československo', USE:'Spojené státy evropské', CAT:'Katalánsko', TIB:'Tibet', QUE:'Québec',
  BAS:'Baskicko', COR:'Korsika', FLA:'Vlámsko', ACE:'Aceh', KRD:'Irácký Kurdistán', SCO:'Skotsko', WLS:'Wales', CRN:'Cornwall',
  XGL:'Grónsko', XFO:'Faerské ostrovy', XAL:'Alandy', GAL:'Galicie', CNY:'Kanárské ostrovy', BLX:'Baleáry', BRT:'Bretaň',
  WAL:'Valonsko', BRU:'Brusel', BAV:'Bavorsko', VNT:'Benátsko', SRD:'Sardinie', SIC:'Sicílie', AZO:'Azory', MAD:'Madeira',
  VOJ:'Vojvodina', ABK:'Abcházie', CHC:'Čečensko', TAT:'Tatarstán', BSH:'Baškortostán', SAK:'Jakutsko', KLG:'Kaliningrad',
  XIN:'Sin-ťiang', XHK:'Hongkong', WPA:'Západní Papua', SBH:'Sabah', SRW:'Sarawak', BAL:'Balúčistán', SND:'Sindh',
  NAG:'Nágáland', ASS:'Ásám', XSH:'Šanský stát', KAC:'Kačjinský stát', BOU:'Bougainville', XNC:'Nová Kaledonie',
  XPF:'Francouzská Polynésie', WAU:'Západní Austrálie', SML:'Somaliland', ZAN:'Zanzibar', CAB:'Cabinda', KAT:'Katanga',
  BIA:'Biafra', AMB:'Ambazonie', XPR:'Portoriko', HAW:'Havaj', ABT:'Alberta', SBR:'Jižní Brazílie', UIR:'Sjednocené Irsko',
  ROM:'Rumunsko a Moldavsko', UKO:'Sjednocená Korea', ALK:'Albánie a Kosovo', NDF:'Severská federace', BNX:'Federace Beneluxu',
  BTF:'Baltská federace', IBF:'Pyrenejská federace', EAF:'Východoafrická federace', SGB:'Senegambie',
  CAM:'Středoamerická federace', GCO:'Velká Kolumbie', ANZ:'Australasijská federace', MSG:'Malajsie a Singapur',
  ECF:'Východokaribská federace',
  TLS:'Východní Timor', SRB:'Svazová republika Jugoslávie', KOS:'Kosovo',
  MKD:'Republika Makedonie', SWZ:'Svazijsko', PSX:'Palestina',
}
export function displayCountry(c:{id:string;name:string;flag?:string|null}) {
  return prefs.language==='cs' ? czechName(c.id) ?? c.name : c.name
}
export function czechName(id?:string) {
  if (id && Object.hasOwn(historicalNames,id)) return historicalNames[id]
  const code = id && regionCodes[id]
  return code ? cs.of(code) : undefined
}
export const compact = (value: number) => new Intl.NumberFormat(prefs.language, { notation: 'compact', maximumFractionDigits: 2 }).format(value)
export function currency(usd: number, rates: { currency: string; unitsPerDollar: number }[]) {
  const code = prefs.currency
  const factor = code === 'USD' ? 1 : rates.find(r => r.currency === code)?.unitsPerDollar
  return compact(usd * (factor ?? 1)) + ' ' + (factor ? code : 'USD')
}
export const fold = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase().trim()
