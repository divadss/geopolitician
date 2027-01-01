import { t } from '../observer/locale'
import { equipmentTypeNames } from '../equipment'
import { amount, place, tx } from './catalog'
import type { Note } from './model'
import { incidentName } from './transitions'

const actions: Record<string, [string, string]> = {
  posture: ['War strategy', 'Strategie války'], riskPolicy: ['Acceptable risk', 'Přijatelné riziko'],
  protection: ['Defence priority', 'Priorita ochrany'], serviceFocus: ['Service priority', 'Priorita složek armády'],
  strikePolicy: ['Strike restrictions', 'Pravidla bombardování'], tempo: ['Operational tempo', 'Tempo operací'],
  operationalReserve: ['Operational reserve', 'Operační záloha'], theatre: ['Priority war', 'Prioritní válka'],
  staff: ['Chief of staff', 'Náčelník generálního štábu'], warDelegation: ['Standing instructions', 'Pokyny pro nepřítomnost'],
  lossBrake: ['Loss threshold', 'Hranice ztrát'], operationPause: ['Operational pause', 'Operační přestávka'],
  levy: ['Taxes and contributions', 'Daně a odvody'],
  strategy: ['National priorities', 'Směřování země'],
  prevention: ['Disaster prevention', 'Prevence pohrom'],
  disasterResponse: ['Disaster response', 'Zásah při pohromě'],
  seaPassage: ['Straits & canals', 'Průlivy a průplavy'],
  unrestStrategy: ['Standing protest policy', 'Trvalá strategie při nepokojích'],
  unrestOnce: ['Next protest review', 'Jednorázová reakce na nepokoje'],
  curfew: ['Local curfews', 'Zákaz vycházení v regionech'],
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
  guardPassage: ['Exclude enemy warships', 'Zakázat průjezd nepřátelským válečným lodím'],
  escortPassage: ['Escort convoys & clear mines', 'Doprovázet konvoje a odminovat cestu'],
  closePassage: ['Restrict all passage', 'Omezit veškerý průjezd'],
  denyFleet: ['Deny naval passage', 'Odepřít průjezd válečným lodím'],
  denyPassage: ['Deny all passage', 'Odepřít průjezd všem lodím státu'],
  minePassage: ['Mine in wartime', 'Za války zaminovat'],
  expandPassage: ['Expand canal', 'Rozšířit průplav'],
  passageFee: ['Toll relative to base rate', 'Mýtné vůči základní sazbě'],
  offensive: ['Rapid offensive', 'Rychlá ofenziva'], attrition: ['War of attrition', 'Opotřebovací válka'],
  elastic: ['Defence with withdrawal', 'Obrana s ústupem'], preserve: ['Preserve forces', 'Šetřit síly'],
  hold: ['Hold positions', 'Držet pozice'], cautious: ['Avoid risky operations', 'Omezit riziko'],
  bold: ['Accept greater risk', 'Přijmout vyšší riziko'], population: ['Population centres', 'Obydlené oblasti'],
  infrastructure: ['Economic centres and infrastructure', 'Hospodářská centra a infrastruktura'],
  land: ['Land forces', 'Pozemní síly'], air: ['Air force', 'Letectvo'], navy: ['Navy', 'Námořnictvo'],
  restrict: ['Immediate threats at home only', 'Pouze přímé hrozby na vlastním území'],
  militaryOnly: ['Exclude transport facilities', 'Vynechat dopravní infrastrukturu'], suspendStrikes: ['Suspend strikes', 'Zastavit údery'],
  economize: ['Reduce intensity', 'Snížit intenzitu'], accelerate: ['Increase intensity', 'Zvýšit intenzitu'],
  containment: ['Defend during crises', 'V krizi přejít do obrany'], initiative: ['Exploit favourable conditions', 'Využít výhodné situace'],
  consult: ['Await political direction', 'Vyčkat na politické rozhodnutí'], professional: ['Appoint a professional', 'Jmenovat odborníka'],
  loyalist: ['Appoint a loyalist', 'Jmenovat loajální vedení'], dismiss: ['Dismiss the chief', 'Odvolat náčelníka'],
  concentrate: ['Allocate more resources', 'Přidělit více prostředků'], withhold: ['Keep in reserve', 'Ponechat v záloze'],
  ceiling: ['Reported military deaths', 'Hlášení padlí'], regroup: ['Days to regroup', 'Dny na přeskupení'], resume: ['Resume operations', 'Obnovit operace'],
  fallback: ['Reinforce threatened fronts', 'Posílit ohroženou obranu'], resupply: ['Replenish supplies', 'Doplnit zásoby'],
  sustain: ['Maintain spending', 'Zachovat výdaje'], talks: ['Seek negotiations', 'Zahájit jednání'],
  recon: ['Continue reconnaissance', 'Pokračovat v průzkumu'], monitor: ['Continue current operations', 'Pokračovat v operacích'],
  exploit: ['Increase offensive pressure', 'Zvýšit tlak'], lossBrake: ['Loss threshold reached', 'Dosažena hranice ztrát'],
  unfeasible: ['Resources or conditions are inadequate', 'Nedostatek sil nebo nevhodné podmínky'],
  provisional: ['Provisional approval', 'Dočasný souhlas'],
  commandDispute: ['Constitutional dispute', 'Spor o pravomoci'],
  approved: ['Approved', 'Schváleno'], denied: ['Denied', 'Zamítnuto'], ended: ['Ended', 'Ukončeno'],
  unlawful: ['Outside the mandate', 'Mimo platný mandát'],
  automatic: ['Delegate to simulation', 'Ponechat na simulaci'],
  dialogue: ['Negotiate', 'Vyjednávat'],
  concessions: ['Make concessions', 'Nabídnout ústupky'],
  policing: ['Police intervention', 'Policejní zásah'],
  militaryAid: ['Military intervention', 'Nasazení armády'],
  allowCurfew: ['Allow a temporary curfew', 'Povolit dočasný zákaz'],
  noCurfew: ['Rule out curfews', 'Vyloučit zákaz vycházení'],
  noArmy: ['No army available', 'Armáda není k dispozici'],
  refusal: ['Army refused', 'Armáda odmítla zasáhnout'],
  noMandate: ['Conditions for military intervention were not met', 'Nebyly splněny podmínky pro zásah armády'],
  noPolice: ['Police unavailable', 'Policie není k dispozici'],
  lawful: ['Declare only for a verified threat and respect renewal limits', 'Vyhlásit při doložené hrozbě a respektovat lhůty pro prodloužení'],
  standards: ['Strengthen building standards', 'Zpřísnit stavební normy'],
  barriers: ['Invest in flood protection', 'Investovat do ochrany před povodněmi'],
  warning: ['Improve alerts and evacuation', 'Zlepšit varování a evakuaci'],
  local: ['Leave response to local services', 'Ponechat zásah místním složkám'],
  emergency: ['Deploy national rescue teams', 'Zapojit celostátní záchranné složky'],
  reserves: ['Release emergency funds', 'Uvolnit finanční rezervy'],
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
  'Reserve call-up': ['Reserve call-up', 'Povolávání záloh'],
  'Historical reserve framework (estimated game ceiling)': ['Reserve call-up', 'Povolávání záloh'],
  Pending: ['In progress', 'Probíhá'], Cancelled: ['Cancelled', 'Zrušeno'], Delivered: ['Delivered', 'Dodáno'],
  Joint: ['Joint services', 'Společné složky'], Unallocated: ['Unassigned', 'Bez zařazení'], Strategic: ['Strategic forces', 'Strategické síly'],
  Land: ['Land forces', 'Pozemní síly'], Navy: ['Navy', 'Námořnictvo'], Air: ['Air force', 'Letectvo'],
  Conscription: ['Conscription', 'Povinná služba'], Volunteer: ['Voluntary service', 'Dobrovolná služba'],
  Industry: ['Industry', 'Průmysl'], Households: ['Households', 'Domácnosti'], Solvency: ['Solvency', 'Platební schopnost'],
  Recovery: ['Reconstruction', 'Obnova'], Resilience: ['Resilience', 'Odolnost země'], Security: ['Security', 'Bezpečnost'],
  'trade-request': ['Request consultations', 'Požádat o konzultace'], 'trade-reply': ['Reply', 'Odpovědět'],
  'trade-talk': ['Start talks', 'Zahájit jednání'], 'trade-agree': ['Accept settlement', 'Přijmout dohodu'],
  'trade-panel': ['Request a panel', 'Požádat o rozhodčí panel'], 'trade-appeal': ['Appeal', 'Odvolat se'],
  'trade-review': ['Request review', 'Požádat o přezkum'], 'trade-implement': ['Implement decision', 'Provést rozhodnutí'],
  priority: ['Prioritize', 'Posílit úsek'], pledge: ['Pledge no first use', 'Zavázat se nepoužít jaderné zbraně jako první'],
  strategic: ['Fund strategic programme', 'Financovat strategický program'],
  freeze: ['Suspend programme', 'Pozastavit program'], reduce: ['Reduce reserve', 'Snižovat zásoby'],
  withdraw: ['Withdraw the pledge', 'Odvolat závazek nepoužít jaderné zbraně jako první'],
  readiness: ['Readiness level', 'Stupeň pohotovosti'], restraint: ['Decline retaliation', 'Odmítnout odvetu'],
  authorize: ['Authorize nuclear strike', 'Nařídit jaderný úder'], respond: ['Authorize nuclear response', 'Nařídit jadernou odvetu'],
  'Capability unavailable': ['Capability unavailable', 'Chybí potřebné kapacity'],
  'National survival': ['National survival', 'Přežití země'], 'Defend territory': ['Defend territory', 'Bránit území'],
  'Regime change': ['Regime change', 'Změnit režim protivníka'], 'Resource access': ['Resource access', 'Získat přístup ke zdrojům'],
  'Limited action': ['Limited action', 'Omezená operace'], 'Maritime dominance': ['Maritime dominance', 'Námořní převaha'],
  'Regional influence': ['Regional influence', 'Regionální vliv'], 'Weaken opponent': ['Weaken opponent', 'Oslabit protivníka'],
  'Reduce threat': ['Reduce threat', 'Omezit hrozbu'], 'Protect ally': ['Protect ally', 'Ochránit spojence'],
  'Control passage': ['Control passage', 'Ovládnout námořní průjezd'],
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
  if (Object.hasOwn(equipmentTypeNames, id)) return t(equipmentTypeNames[id as keyof typeof equipmentTypeNames])
  if (['armySplit', 'generalStrike', 'protests'].includes(id)) return incidentName(id)
  const name = names[id]
  return name ? tx(...name) : t(id.replace(/([a-z])([A-Z])/g, '$1 $2'))
}
export function nationalDetail(m: Pick<Note, 'action' | 'region' | 'target' | 'value' | 'quality'> & { option?: string | null }) {
  if (!m.option || !nationalAction(m.action)) return ''
  const parts = [nationalOption(m.option)]
  if (m.region) parts.push(place(m.region))
  if (m.action === 'seaPassage' && m.target) parts.push(place(m.target))
  if (m.option === 'passageFee') parts.push(m.value + ' %')
  if (m.action === 'procurement') {
    if (m.value != null) parts.push(amount(m.value) + tx(' units', ' ks'))
    if (m.quality != null) parts.push(tx('Technology', 'Technologie') + ' ' + m.quality + '/100')
    parts.push(m.target === 'Infantry' ? tx('Local infantry', 'Místní pěchota') : tx('Unassigned personnel', 'Nepřidělení vojáci'))
  } else if (m.value != null && !['automatic', 'release'].includes(m.option)) {
    if (m.action === 'operationPause' && m.option === 'regroup') parts.push(m.value + tx(' days', ' dní'))
    if (m.action === 'lossBrake') parts.push(amount(m.value))
    if (m.action === 'alert') parts.push(m.value + '/3')
    if (['levy', 'border', 'press', 'rationing', 'mobilization', 'recruitment', 'warEconomy', 'messaging', 'operationalReserve'].includes(m.action)) parts.push(m.value + ' %')
  }
  return parts.join(' · ')
}

export function instructionHelp(action: string, option?: string) {
  switch (action) {
    case 'seaPassage':
      if (option === 'passageFee') return tx('100% restores the standard toll. Higher fees encourage detours.',
        '100 % obnoví základní sazbu. Vyšší poplatky motivují dopravce k objížďce.')
      if (option === 'expandPassage') return tx('Invest a quarter of toll receipts in additional capacity and larger ships.',
        'Čtvrtina vybraného mýtného půjde na vyšší kapacitu a průjezd větších lodí.')
      if (option === 'minePassage') return tx('Mines also impede neutral traffic and raise insurance costs after the war.',
        'Miny omezí i neutrální lodě a zdraží pojištění i po válce.')
      if (option === 'closePassage') return tx('One bank can only restrict shared waters. Closures cost tolls and strain diplomatic ties.',
        'Jeden břeh sdílený průliv uzavře jen částečně. Uzávěra omezuje příjmy z mýtného a zhoršuje vztahy.')
      if (option === 'denyFleet' || option === 'denyPassage') return tx('Selective restrictions strain relations with the selected state.',
        'Zákaz průjezdu zhorší vztahy s vybraným státem.')
      return tx('Automatic protection responds to conflict and piracy. Existing transit agreements remain in effect.',
        'Automatická ochrana reaguje na konflikty a pirátství. Platné dohody o průjezdu zůstávají v účinnosti.')
    case 'unrestStrategy':
    case 'unrestOnce':
      if (option === 'militaryAid') return tx('Requires severe unrest, authority and army consent. Police may step in if the army cannot.',
        'Nutné jsou vážné nepokoje, oprávnění a souhlas armády. Pokud armáda nezasáhne, může ji zastoupit policie.')
      if (option === 'policing') return tx('An intervention can cause injuries, arrests and lasting resentment.',
        'Při zásahu hrozí zranění, zatýkání a dlouhodobý odpor.')
      if (option === 'concessions') return tx('Compromise can ease tensions at the cost of government support.',
        'Ústupky mohou snížit napětí za cenu ztráty podpory vlády.')
      return ''
    case 'curfew': return tx('Only during a serious crisis with legal authority. Reviewed monthly in each affected region. Restrictions reduce working hours.',
      'Jen při vážné krizi s příslušným oprávněním. Platnost se posuzuje každý měsíc pro každý region zvlášť. Omezení snižují počet odpracovaných hodin.')
    case 'warDelegation': return tx('Standing instructions apply while you are away. They cannot start another war or sign a treaty.',
      'Pokyny platí i ve vaší nepřítomnosti. Neumožní rozpoutat další válku ani podepsat smlouvu.')
    case 'lossBrake': return tx('Once new reported deaths reach this number, the staff switches to defence.',
      'Jakmile počet nově hlášených padlých dosáhne hranice, štáb přejde do obrany.')
    case 'operationPause': return tx('Defence continues. The staff resumes operations when the pause ends.', 'Obrana pokračuje. Po přestávce štáb obnoví operace.')
    case 'staff': return tx('Expertise improves planning. Political loyalty can come at the cost of professional command.',
      'Odbornost zlepšuje plánování. Politická loajalita může snížit profesionalitu velení.')
    case 'operationalReserve': return tx('Share held back for unexpected developments.', 'Podíl sil ponechaný pro nenadálý vývoj.')
    case 'procurement':
      return tx('The order reserves a crew and monthly investment. Production needs a suitable plant. Imports also depend on export access.',
        'Zakázka rezervuje posádku a měsíční splátku z investic. Výroba vyžaduje vhodný závod. U dovozu záleží také na povolení vývozu.')
    case 'nuclearPolicy':
      switch (option) {
        case 'freeze': return tx('Pause the programme. Existing reserves still require upkeep.',
          'Program se pozastaví. Péči o stávající zásoby stát financuje dál.')
        case 'strategic': return tx('Commit part of the operating budget to a long-term programme. Treaties and international pressure can limit it.',
          'Část provozního rozpočtu půjde na dlouhodobý program. Omezit ho mohou smlouvy a mezinárodní tlak.')
        case 'reduce': return tx('Prioritise phased retirement of available reserves under existing commitments.',
          'Přednost dostane postupné snižování dostupných zásob v mezích platných závazků.')
        case 'automatic': return tx('The government reviews the programme each month against security risks, treaties and public support.',
          'Vláda každý měsíc posoudí bezpečnostní rizika, smlouvy i podporu veřejnosti.')
      }
      break
    case 'strategy':
      switch (option) {
        case 'Industry': return tx('Industry takes priority in investment and trade. Firms still need capital, skilled labour and orders.',
          'Průmysl dostane přednost při investicích a obchodu. Firmy potřebují také kapitál, kvalifikované lidi a zakázky.')
        case 'Security': return tx('Security favours resupply and access to strategic imports. The defence budget is voted separately.',
          'Bezpečnost upřednostní zásobování armády a strategické dovozy. O rozpočtu obrany se rozhoduje zvlášť.')
        case 'Resilience': return tx('The authorities give priority to foreign reserves and protection from supply shocks.',
          'Úřady se soustředí na devizové rezervy a ochranu před výpadky dodávek.')
        case 'Households': return tx('Give priority to benefits and employment. Arrears or a caretaker cabinet can restrict new spending.',
          'Přednost mají sociální dávky a zaměstnanost. Nedoplatky nebo vláda v demisi mohou omezit nové výdaje.')
        case 'Solvency': return tx('Rein in deficits and borrowing. Support for households competes for the same funds.',
          'Prioritou je omezení schodku a zadlužení. Prostor pro podporu domácností se tím zmenšuje.')
        case 'Recovery': return tx('Prioritise reconstruction. Damage, available workers and supplies determine the pace of repairs.',
          'Přednost má obnova. Rychlost oprav závisí na škodách, pracovní síle a zásobování.')
        default: return tx('Priorities are reviewed monthly. Existing investment and long-term commitments continue.',
          'Směřování se vyhodnocuje měsíčně. Rozběhnuté investice a dlouhodobé závazky pokračují.')
      }
    case 'border':
      return option === 'automatic'
        ? tx('Return entry, exit and residence to normal administration. Existing checks ease gradually.',
          'Vstup, vycestování i pobyt znovu převezme běžná správa. Kontroly se mění postupně.')
        : tx('Higher values mean stricter controls. Implementation is reviewed monthly. Travel rights under treaties still apply.',
          'Vyšší hodnota znamená přísnější kontroly. Úřady je zavádějí postupně při měsíční uzávěrce. Účinek ovlivňují i smlouvy o pohybu osob.')
    case 'press':
      return tx('Censorship grows gradually. It affects access to knowledge and public support, especially where civil liberties are strong.',
        'Cenzura se zavádí postupně. Ovlivňuje přístup ke znalostem i podporu vlády, zvlášť v zemích se silnými občanskými svobodami.')
    case 'rationing':
      return tx('Rationing changes prices and distribution within available supplies. It faces more opposition when food is plentiful.',
        'Příděly mění cenu a rozdělení dostupného jídla. Když je jídla dost, lidé omezení snášejí hůř.')
    case 'service':
      return tx('Service rules affect recruitment and the use of reserves. Call-ups require a separate decision.',
        'Systém služby ovlivňuje nábor a využití záloh. Povolání záložníků je samostatný krok.')
    case 'recruitment':
      return tx('This limits the intake of new recruits. Trainees join the paid roster after two months if places are available.',
        'Strop omezuje příjem nových rekrutů. Po dvou měsících výcviku mohou nastoupit na volná placená místa.')
    case 'alert':
      return tx('Readiness changes by one level per day. A ceasefire can require a stand-down.',
        'Pohotovost se mění o jeden stupeň denně. Příměří může vyžadovat její snížení.')
    case 'levy':
      if (option === 'pensionIndex') return tx('This is the weight of inflation in the next annual pension adjustment. Wage growth accounts for the rest.',
        'Určujete váhu inflace při příští roční valorizaci důchodů. Zbytek připadá na růst mezd.')
      if (option === 'enforcement') return tx('Enforcement affects collection of current taxes and outstanding claims. Administrative capacity limits the result.',
        'Důslednost výběru ovlivňuje běžné daně i vymáhání nedoplatků. Záleží také na kapacitě úřadů.')
      if (option === 'standard' || option === 'reduced' || option === 'excise')
        return tx('Households pay the tax at purchase. The next monthly accounts reflect changes to prices, purchasing power and receipts.',
          'Domácnosti platí daň při nákupu. Změny cen, kupní síly a výběru daně se projeví v měsíční uzávěrce.')
      return tx('The new rate applies after approval and enactment. Receipts appear in the next monthly accounts.',
        'Nová sazba platí po schválení a nabytí účinnosti. Výběr se projeví v následující měsíční uzávěrce.')
    default: return ''
  }
}
