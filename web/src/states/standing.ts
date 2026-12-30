import type { Cabinet, StandingRule } from './model'
import { term } from './actions'
import { days, tx } from './catalog'

const dictionary: Record<string, [string, string]> = {
  mineral:['Strategic minerals','Strategické suroviny'], stock:['Reserve target','Cíl rezerv'], quota:['Export quota','Vývozní kvóta'],
  embargo:['Embargo','Embargo'], emergency:['Emergency mandate','Nouzový mandát'], nationalise:['Nationalisation','Znárodnění'],
  explore:['Geological survey','Geologický průzkum'], expand:['Mine investment','Investice do těžby'],
  bargaining: ['Negotiating mandate','Vyjednávací mandát'], screen: ['Investment review','Prověření investice'],
  backchannel: ['Private agreement','Neveřejná dohoda'], qualified: ['Within mandate','Splňuje podmínky'],
  games: ['Olympic Games','Olympijské hry'], championship: ['World championship','Mistrovství světa'],
  expo: ['World expo','Světová výstava'], techPark: ['Technology park','Technologický park'],
  scienceCentre: ['Research centre','Vědecké centrum'], bid: ['Bid submitted','Podaná kandidatura'],
  building: ['In preparation','Probíhá příprava'], exposed: ['Disclosed','Únik informací'],
  livingCosts: ['Cost of living','Životní náklady'], localServices: ['Local services','Místní služby'],
  remit: ['Cabinet strategy','Strategie vlády'],
  civic: ['Political negotiation','Politické jednání'],
  concession: ['Concession','Ústupek'],
  refile: ['New submission','Opětovné podání'],
  contest: ['Leadership vote','Volba vedení strany'],
  leaveParty: ['Leave party','Vystoupit ze strany'],
  patron: ['Patronage','Přízeň'],
  local: ['Regional talks','Jednání s regionem'],
  successor: ['Nominate successor faction','Podpořit nástupnickou frakci'],
  opening: ['Begin liberalisation','Zahájit liberalizaci'],
  safeExit: ['Negotiate safe departure','Vyjednat bezpečný odchod'],
  factionTalks: ['Talks with faction','Jednání s frakcí'],
  demand: ['Citizen initiative','Občanská iniciativa'],
  resolution: ['Joint resolution','Společné usnesení'],
  sanctions: ['Sanctions package','Balík sankcí'],
  lift: ['Lift sanctions','Zrušení sankcí'],
  works: ['Joint infrastructure','Společná infrastruktura'],
  contributions: ['Defence contributions','Příspěvky na obranu'],
  peaceConference: ['Joint ceasefire · 30 days','Společné příměří · 30 dní'],
  amended: ['Amended','Změněno dodatkem'],
  unfunded: ['Insufficient funds for the first payment','Chybí peníze na první platbu'],
  declined: ['Declined by a participant','Odmítnuto účastníkem'],
  withdrawal: ['Withdrawal from occupied territories','Stažení z okupovaných území'],
  lost: ['Defeated','Prohra'],
  military: ['Military','Armáda'],
  business: ['Business','Podnikatelé'],
  loan: ['Loan','Úvěr'],
  personal: ['Personal decision', 'Osobní rozhodnutí'], forbidden: ['Prohibited action', 'Zakázaný krok'],
  predecessor: ['Waiting for an earlier decision', 'Čeká na provedení předchozího kroku'],
  conflict: ['Higher priority rule applied', 'Přednost má jiné pravidlo'], ceiling: ['Department limit', 'Limit resortu'],
  guard: ['Defensive policy', 'Obranná politika'], attacked: ['Defensive war', 'Napadení země'],
  restored: ['Prior policy restored', 'Obnovena původní politika'], undo: ['Undo edit', 'Vrácení změny'],
  manifesto: ['Public programme','Vládní prohlášení'], bargain: ['Parliamentary support','Parlamentní podpora'],
  wages: ['Wage settlement','Mzdová dohoda'], oversight: ['Scrutinise the government','Prověřit vládu'], outreach: ['Mobilise supporters','Oslovit voliče'],
  linked: ['Related investigation','Související vyšetřování'], leak: ['Cabinet leak','Únik informací z vlády'],
  resistance: ['Administrative delay','Průtahy úřadů'], reversal: ['Policy reversal','Obrat v politice'],
  unfinished: ['Unfinished','Nedokončeno'], stage: ['Stage completed','Etapa dokončena'], fiscalHold: ['Funding suspended','Financování pozastaveno'],
  oil: ['Crude oil','Ropa'], gas: ['Natural gas','Zemní plyn'], electricity: ['Electricity','Elektřina'],
  protection: ['Paid protection','Ochrana za platbu'], corridor: ['Cross-border corridor','Přeshraniční koridor'],
  tradeBloc: ['Economic bloc','Hospodářský blok'], defenceBloc: ['Defence pact','Obranná koalice'],
  arbitration: ['Arbitration','Arbitráž'], liftSanctions: ['Conditional sanctions relief','Podmíněné zrušení sankcí'],
  mobility: ['Goods and labour mobility','Zboží a volný pohyb pracovníků'], goods: ['Lower tariffs','Nižší cla'],
  closed: ['Fixed membership','Uzavřené členství'], open: ['Open membership','Otevřené členství'],
  relations: ['Non-negative relations','Nezáporné vztahy'], equal: ['50% investment','50 % investic'],
  production: ['75% investment','75 % investic'], reliefShare: ['25% investment','25 % investic'],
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
  handover: ['Negotiate a transition', 'Dohoda o předání moci'], agreed: ['Agreed', 'Dohodnuto'],
  accord: ['Agreement', 'Dohoda'], ratifying: ['Ratification', 'Ratifikace'], fulfilled: ['Fulfilled', 'Splněno'],
  breached: ['Breach', 'Porušeno'], pending: ['Awaiting reply', 'Čeká na odpověď'], active: ['In force', 'V platnosti'],
  package: ['Aid and investment', 'Pomoc a investice'], defenceAid: ['Wartime grant', 'Pomoc za války'],
  requestAid: ['Request relief', 'Požádat o pomoc'], reliefPolicy: ['Accept relief', 'Přijetí pomoci'],
  ministerCrisis: ['Minister under scrutiny', 'Podezření v resortu'], inquiryVote: ['Follow-up inquiry', 'Následné vyšetřování'],
  shortage: ['Supply crisis', 'Zásobovací krize'], disaster: ['Damaged services', 'Poškozené služby'],
  warCouncil: ['Wartime priorities', 'Priority za války'], petition: ['Regional petition', 'Žádost regionu'],
  strike: ['Labour dispute', 'Spor se zaměstnanci'], faction: ['Party split', 'Rozkol ve straně'],
  coupRisk: ['Warning of a possible coup', 'Varování před možným převratem'], opposition: ['Opposition demands', 'Požadavky opozice'],
  concede: ['Compromise', 'Kompromis'], hold: ['Stand firm', 'Trvat na svém'], defer: ['No change', 'Beze změny'],
  council: ['Crisis council', 'Krizová rada'], measure: ['Measure', 'Opatření'],
  industry: ['Regional investment incentive', 'Regionální investiční pobídka'], rescue: ['Rescue local industry', 'Záchrana místního průmyslu'],
  innovation: ['Technology upgrade', 'Modernizace technologií'], rail: ['Rail modernisation', 'Modernizace železnice'],
  road: ['Road repairs', 'Oprava dálnic'], port: ['Cargo port upgrade', 'Modernizace přístavu'],
  foodReserve: ['Protect food reserves', 'Chránit zásoby potravin'], powerReserve: ['Protect electricity reserves', 'Chránit zásoby elektřiny'],
  priceCap: ['Subsidise staple prices', 'Dotovat cenu potravin'], exchange: ['Support currency', 'Podpořit kurz měny'],
  creditors: ['Renegotiate maturities', 'Prodloužit splatnost dluhu'], warBonds: ['Issue war bonds', 'Vydat válečné dluhopisy'],
  privatize: ['Privatise public industry', 'Privatizovat podíl v průmyslu'], nationalize: ['Buy industrial stake', 'Odkoupit podíl v průmyslu'],
  media: ['Tighten media control', 'Zpřísnit kontrolu médií'], electionBias: ['Interfere in elections', 'Zasáhnout do voleb'],
  platformSocial: ['Welfare programme', 'Sociální program'], platformMarket: ['Market reforms', 'Tržní reformy'],
  platformSecurity: ['Defence programme', 'Obranný program'], evacuate: ['Organise evacuation', 'Organizovat evakuaci'],
  integrity: ['Integrity', 'Integrita'], jobs: ['Employment', 'Zaměstnanost'], review: ['Review', 'Vyhodnocení'],
}
export function label(id?: string | null) {
  const pair = dictionary[id ?? '']
  return pair ? tx(...pair) : term(id)
}
export const comparisons: Record<string, string> = { lt: '<', le: '≤', eq: '=', ge: '≥', gt: '>' }
export function trigger(r: StandingRule) {
  const first = r.metric === 'always' ? label('always') : [label(r.metric), comparisons[r.comparison], r.threshold].join(' ')
  const extra = r.condition
  return !extra ? first : [first, extra.join === 'and' ? tx('and', 'a') : tx('or', 'nebo'),
    label(extra.metric), comparisons[extra.comparison], extra.threshold].join(' ')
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
