import type { Cabinet, StandingRule } from './model'
import { term } from './actions'
import { days, tx } from './catalog'

const dictionary: Record<string, [string, string]> = {
  legacy: ['Existing delegation', 'Původní pověření'], warning: ['Intelligence warning confidence', 'Spolehlivost varování rozvědky'],
  coalitionSupport: ['Seek outside parliamentary support', 'Vyjednat podporu vlády'], settlement: ['Peace terms', 'Mírové podmínky'],
  recapitalize: ['Bank recapitalisation', 'Rekapitalizace bank'], cashOnly: ['Treasury', 'Státní pokladna'],
  mixed: ['Treasury and debt', 'Pokladna a dluh'], bonds: ['Bonds', 'Dluhopisy'],
  manual: ['Manual', 'Ručně'], ask: ['Ask first', 'Nejdřív se zeptat'], rules: ['Rules only', 'Podle pravidel'],
  auto: ['Automatic', 'Automaticky'], weekend: ['Weekend', 'Víkend'], vacation: ['Vacation', 'Dovolená'],
  peace: ['Peace', 'Mír'], war: ['Wars', 'Války'], recession: ['Recession', 'Recese'], custom: ['Custom', 'Vlastní'],
  growth: ['Industrial growth', 'Růst průmyslu'], recovery: ['Recovery', 'Obnova'], social: ['Households', 'Domácnosti'],
  solvency: ['Debt stabilisation', 'Stabilizace dluhu'], resilience: ['Resilience', 'Odolnost hospodářství'],
  security: ['Defence', 'Obrana'], neutral: ['Return to normal policy', 'Běžná hospodářská politika'],
  normalSupply: ['End rationing order', 'Zrušit pokyn k přídělům'], relief: ['Prioritise relief', 'Přednost krizové pomoci'],
  maintenance: ['Prioritise maintenance', 'Přednost údržbě'], health: ['Prioritise health', 'Přednost zdravotnictví'],
  mobilize: ['Call up reserves', 'Povolat zálohy'], release: ['Release reserves', 'Propustit zálohy'],
  defend: ['Defence in depth', 'Hloubková obrana'], readiness: ['Protective alert', 'Obranná pohotovost'],
  standDown: ['Lift alert order', 'Zrušit pokyn k pohotovosti'], conversion: ['War production', 'Válečná výroba'],
  stopConversion: ['End conversion order', 'Zrušit pokyn k válečné výrobě'], recruit: ['Recruitment', 'Nábor'],
  talks: ['Seek early peace', 'Usilovat o rychlý mír'], truce: ['Offer a ceasefire', 'Navrhnout příměří'],
  sign: ['Sign approved bills', 'Podepisovat schválené zákony'], campaign: ['Campaign meeting · 8 capital', 'Předvolební jednání · 8 bodů kapitálu'],
  intelligence: ['Intelligence service', 'Zpravodajská služba'], audit: ['Inspect contracts', 'Prověřit zakázky'],
  always: ['Always', 'Vždy'], cash: ['Cash / monthly GDP (%)', 'Hotovost / měsíční HDP (%)'],
  debt: ['Debt / GDP (%)', 'Dluh / HDP (%)'], killed: ['Military deaths', 'Padlí vojáci'],
  cost: ['War cost / entry GDP (%)', 'Náklady války / výchozí HDP (%)'], duration: ['Days at war', 'Délka války ve dnech'],
  exhaustion: ['War exhaustion', 'Válečné vyčerpání'], support: ['War support', 'Podpora války'],
  offers: ['Matching offer', 'Odpovídající nabídka'], renewal: ['Lapsed treaty', 'Smlouva k obnovení'],
  confidence: ['Confidence vote', 'Hlasování o důvěře'], loyalty: ['Loyalty', 'Loajalita'], stability: ['Stability', 'Stabilita'],
  approval: ['Public support', 'Podpora vlády'], corruption: ['Corruption', 'Korupce'], fronts: ['Active fronts', 'Aktivní fronty'],
  food: ['Food', 'Potraviny'], power: ['Electricity', 'Elektřina'], services: ['Public services', 'Veřejné služby'],
  analysis: ['Commission a report', 'Vyžádat rozbor'], speech: ['Public address', 'Veřejný projev'],
  hearing: ['Consult a group', 'Jednat se skupinou'], campaignFocus: ['Target a campaign', 'Zaměřit kampaň'],
  referendum: ['Consultative referendum', 'Poradní referendum'], election: ['Early election vote', 'Hlasovat o předčasných volbách'],
  inquiry: ['Parliamentary inquiry', 'Parlamentní vyšetřování'], fast: ['Expedite vote', 'Urychlit hlasování'],
  amend: ['Amend bill', 'Pozměnit návrh'], negotiate: ['Negotiate support', 'Vyjednat podporu'],
  purge: ['Remove loyalists of a rival', 'Oslabit mocenskou skupinu'], privileges: ['Grant privileges', 'Udělit výsady'],
  liberalize: ['Open up competition', 'Uvolnit politickou soutěž'], concessions: ['Offer concessions', 'Nabídnout ústupky'],
  inquiryResult: ['Report', 'Zpráva'], grid: ['Power grid', 'Elektrická síť'], infrastructure: ['Construction', 'Infrastruktura'],
  research: ['Research', 'Výzkum'], enterprise: ['Business support', 'Podpora podniků'],
  agriculture: ['Agriculture', 'Zemědělství'], pensions: ['Pensions', 'Důchody'], safetyNet: ['Social protection', 'Sociální ochrana'],
  evacuation: ['Emergency response', 'Krizová pomoc'], rebuild: ['Reconstruction', 'Poválečná obnova'],
  publicHealth: ['Health care', 'Zdravotnictví'], civilService: ['Public administration', 'Státní správa'],
  note: ['Letter', 'Dopis'], investment: ['Joint investment', 'Společná investice'], energy: ['Energy', 'Energie'],
  aid: ['Conditional aid', 'Podmíněná pomoc'], summit: ['Summit', 'Summit'], ultimatum: ['Ultimatum', 'Ultimátum'],
  mediation: ['Mediation', 'Zprostředkování míru'], protest: ['Diplomatic protest', 'Diplomatický protest'],
  alliance: ['Alliance', 'Aliance'], waiting: ['Waiting', 'Čeká'], condition: ['Condition met', 'Splněna podmínka'],
  sunset: ['End of validity', 'Konec platnosti'], limit: ['Over budget', 'Nad limitem'], fallback: ['Default response', 'Náhradní postup'],
  authorized: ['Authorised', 'Povoleno'], unavailable: ['Unavailable or already in effect', 'Nedostupné nebo již platí'],
  skipped: ['Skipped', 'Vynecháno'], improved: ['Improved', 'Zlepšení'], unchanged: ['No improvement', 'Bez zlepšení'],
  backlash: ['Negative response', 'Negativní reakce'], scandal: ['Misconduct found', 'Zjištěno pochybení'],
  ministry: ['Department', 'Resort'], limits: ['Limits', 'Limity'], session: ['Meeting', 'Jednání'],
  preset: ['Preset', 'Předvolba'], permit: ['Permitted', 'Povoleno'], forbid: ['Forbidden', 'Zakázáno'],
  add: ['Rule added', 'Přidáno pravidlo'], remove: ['Rule removed', 'Odebráno pravidlo'],
  letter: ['Embassy', 'Ambasáda'], project: ['Project', 'Projekt'], received: ['Received', 'Přijato'],
  appropriation: ['Appropriation', 'Schválení výdajů'], deputy: ['Deputy', 'Zástupce'],
  save: ['Save', 'Uložit'], load: ['Load', 'Načíst'], output: ['Real output', 'Reálný produkt'],
  integrity: ['Integrity', 'Integrita'], jobs: ['Employment', 'Zaměstnanost'], review: ['Review', 'Vyhodnocení'],
}
export function label(id?: string | null) {
  const pair = dictionary[id ?? '']
  return pair ? tx(...pair) : term(id)
}
export const comparisons: Record<string, string> = { lt: '<', le: '≤', eq: '=', ge: '≥', gt: '>' }
export function trigger(r: StandingRule) {
  return r.metric === 'always' ? label('always') : [label(r.metric), comparisons[r.comparison], r.threshold].join(' ')
}
export function addDays(date: string, count: number) {
  return new Date(Date.parse(date) + count * 86400000).toISOString().slice(0, 10)
}
export function secondsLeft(c: Cabinet, until: string) {
  const clock = c.clock
  if (!clock || clock.paused) return Number.POSITIVE_INFINITY
  const rate = clock.speed === -4 ? 365 / 5760 : clock.speed
  return Math.max(0, Math.floor(60 * (days(c.today.on, until) - clock.phase) / rate))
}
export function timeLeft(c: Cabinet, until: string) {
  const seconds = secondsLeft(c, until)
  if (!Number.isFinite(seconds)) return tx('Paused', 'Čas stojí')
  if (seconds < 60) return seconds + ' s'
  if (seconds < 3600) return Math.floor(seconds / 60) + ' min'
  return Math.floor(seconds / 3600) + ' h ' + Math.floor(seconds % 3600 / 60) + ' min'
}
