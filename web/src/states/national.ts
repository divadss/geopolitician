import { t } from '../observer/locale'
import { amount, place, tx } from './catalog'
import type { Note } from './model'
import { incidentName } from './transitions'

const actions: Record<string, [string, string]> = {
  levy: ['Taxes and contributions', 'Daně a odvody'],
  strategy: ['National priorities', 'Směřování země'],
  emergencyRule: ['State of emergency', 'Nouzový stav'],
  warEconomy: ['War economy', 'Válečné hospodářství'],
  messaging: ['Wartime communications', 'Válečná komunikace'],
  tradeCase: ['Trade disputes', 'Obchodní spory'],
  border: ['Entry, exit and residence', 'Vstup, vycestování a pobyt'],
  press: ['Media restrictions', 'Omezení médií'],
  rationing: ['Food rationing', 'Příděly jídla'],
  service: ['Military service', 'Vojenská služba'],
  mobilization: ['Call up reserves', 'Mobilizace a demobilizace'],
  recruitment: ['Military recruitment', 'Nábor do armády'],
  doctrine: ['Military doctrine', 'Vojenská doktrína'],
  procurement: ['Order equipment', 'Nákup výzbroje'],
  objective: ['War aims', 'Cíle probíhající války'],
  front: ['Priority front', 'Prioritní úsek fronty'],
  nuclearPolicy: ['Nuclear doctrine', 'Jaderná doktrína'],
  alert: ['Nuclear readiness', 'Jaderná pohotovost'],
  nuclear: ['Nuclear decision', 'Rozhodnutí o jaderném úderu'],
}
const names: Record<string, [string, string]> = {
  automatic: ['Delegate to simulation', 'Ponechat na simulaci'],
  lawful: ['Declare only for a verified threat and respect renewal limits', 'Vyhlásit při doložené hrozbě a respektovat lhůty pro prodloužení'],
  noEmergency: ['Lift or decline emergency powers', 'Ukončit nouzový stav a další nevyhlašovat'],
  conversion: ['Target level of conversion', 'Cílová míra převodu výroby na válečné potřeby'],
  propaganda: ['Intensity of wartime propaganda', 'Intenzita válečné propagandy'],
  standard: ['Standard VAT rate', 'Základní sazba DPH'], reduced: ['Reduced VAT rate', 'Snížená sazba DPH'],
  company: ['Corporate tax', 'Daň z příjmů firem'], property: ['Property tax', 'Majetková daň'],
  dividend: ['Dividend tax', 'Zdanění dividend'], social: ['Social contributions', 'Sociální pojištění'],
  health: ['Health contributions', 'Zdravotní pojištění'], excise: ['Excise duty', 'Spotřební daň'],
  enforcement: ['Tax enforcement', 'Důslednost výběru daní'], pensionIndex: ['Pension indexation', 'Valorizace důchodů'],
  entry: ['Entry restrictions', 'Omezení vstupu'], exit: ['Exit restrictions', 'Omezení vycestování'],
  residence: ['Residence restrictions', 'Omezení pobytu'], ration: ['Rationing', 'Rozsah přídělů'],
  censorship: ['Censorship', 'Míra cenzury'], intake: ['Recruitment ceiling', 'Strop náboru'],
  call: ['Mobilize reserves', 'Vyhlásit mobilizaci'], release: ['Demobilize', 'Vyhlásit demobilizaci'],
  Conscription: ['Conscription', 'Povinná služba'], Volunteer: ['Voluntary service', 'Dobrovolná služba'],
  Industry: ['Industry', 'Průmysl'], Households: ['Households', 'Domácnosti'], Solvency: ['Solvency', 'Platební schopnost'],
  Recovery: ['Reconstruction', 'Obnova'], Resilience: ['Resilience', 'Odolnost země'], Security: ['Security', 'Bezpečnost'],
  'trade-request': ['Request consultations', 'Požádat o konzultace'], 'trade-reply': ['Reply', 'Odpovědět'],
  'trade-talk': ['Start talks', 'Zahájit jednání'], 'trade-agree': ['Accept settlement', 'Přijmout dohodu'],
  'trade-panel': ['Request a panel', 'Požádat o rozhodčí panel'], 'trade-appeal': ['Appeal', 'Odvolat se'],
  'trade-review': ['Request review', 'Požádat o přezkum'], 'trade-implement': ['Implement decision', 'Provést rozhodnutí'],
  priority: ['Prioritize', 'Posílit úsek'], pledge: ['Pledge no first use', 'Zavázat se nepoužít jaderné zbraně jako první'],
  withdraw: ['Withdraw the pledge', 'Odvolat závazek nepoužít jaderné zbraně jako první'],
  readiness: ['Readiness level', 'Stupeň pohotovosti'], restraint: ['Decline retaliation', 'Odmítnout odvetu'],
  authorize: ['Authorize nuclear strike', 'Nařídit jaderný úder'], respond: ['Authorize nuclear response', 'Nařídit jadernou odvetu'],
  'Capability unavailable': ['Capability unavailable', 'Chybí potřebné kapacity'],
  'National survival': ['National survival', 'Přežití země'], 'Defend territory': ['Defend territory', 'Bránit území'],
  'Regime change': ['Regime change', 'Změnit režim protivníka'], 'Resource access': ['Resource access', 'Získat přístup ke zdrojům'],
  'Limited action': ['Limited action', 'Omezená operace'], 'Maritime dominance': ['Maritime dominance', 'Námořní převaha'],
  'Regional influence': ['Regional influence', 'Regionální vliv'], 'Weaken opponent': ['Weaken opponent', 'Oslabit protivníka'],
  'Reduce threat': ['Reduce threat', 'Omezit hrozbu'], 'Protect ally': ['Protect ally', 'Ochránit spojence'],
  'Restore borders': ['Restore borders', 'Obnovit hranice'], 'Territorial control': ['Territorial control', 'Ovládnout území'],
  'Economic concessions': ['Economic concessions', 'Vynutit hospodářské ústupky'], Capitulation: ['Capitulation', 'Vynutit kapitulaci'],
  'Defence in depth': ['Defence in depth', 'Hloubková obrana'], 'Light infantry': ['Light infantry', 'Lehká pěchota'],
  'Combined arms': ['Combined arms', 'Součinnost druhů vojsk'], 'Artillery support': ['Artillery support', 'Dělostřelecká podpora'],
  'Mobile warfare': ['Mobile warfare', 'Manévrová válka'],
}
export function nationalAction(id: string) {
  const name = actions[id]
  return name ? tx(...name) : ''
}
export function nationalOption(id: string) {
  if (['armySplit', 'generalStrike', 'protests'].includes(id)) return incidentName(id)
  const name = names[id]
  return name ? tx(...name) : t(id.replace(/([a-z])([A-Z])/g, '$1 $2'))
}
export function nationalDetail(m: Pick<Note, 'action' | 'region' | 'target' | 'value' | 'quality'> & { option?: string | null }) {
  if (!m.option || !nationalAction(m.action)) return ''
  const parts = [nationalOption(m.option)]
  if (m.region) parts.push(place(m.region))
  if (m.action === 'procurement') {
    if (m.value != null) parts.push(amount(m.value) + tx(' units', ' ks'))
    if (m.quality != null) parts.push(tx('Technology', 'Technologie') + ' ' + m.quality + '/100')
    parts.push(m.target === 'Infantry' ? tx('Local infantry', 'Místní pěchota') : tx('Unassigned personnel', 'Nepřidělení vojáci'))
  } else if (m.value != null && !['automatic', 'release'].includes(m.option)) {
    if (m.action === 'alert') parts.push(m.value + '/3')
    if (['levy', 'border', 'press', 'rationing', 'mobilization', 'recruitment', 'warEconomy', 'messaging'].includes(m.action)) parts.push(m.value + ' %')
  }
  return parts.join(' · ')
}
