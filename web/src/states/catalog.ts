import { dateFormat, language, numberFormat } from '../format'
import { localTerritory } from '../observer/place-names'
import { t } from '../observer/locale'
import type { Form, Government, Offer, Route } from './model'

export const amount = numberFormat({ maximumFractionDigits: 0 }).format
export const decimal = numberFormat({ maximumFractionDigits: 2 }).format
export const change = numberFormat({ maximumFractionDigits: 2, signDisplay: 'exceptZero' }).format
export const ratio = numberFormat({ style: 'percent', maximumFractionDigits: 2 }).format
export const day = dateFormat({ day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' })
export function dated(value?: string | null) { return value ? day.format(new Date(value + 'T00:00:00Z')) : '—' }
export function days(from: string, to: string) { return Math.floor((Date.parse(to) - Date.parse(from)) / 86400000) }
export const place = (id?: string | null) => id ? localTerritory(id) : '—'
export const tx = (english: string, czech: string) => language.value === 'cs' ? czech : english
export const risk = (level: number) => t(['Low', 'Moderate', 'Elevated', 'High', 'Very high'][level] ?? 'Unknown')
export const chapter = (key: string) => key === 'Defence' ? tx('Defence', 'Obrana') : t(({ PublicOrder: 'Public order', Benefits: 'Social benefits', Emergency: 'Emergency relief', Interest: 'Debt service' } as Record<string, string>)[key] ?? key)

const governments: Record<string, [string, string, string, string, string]> = {
  parliament: ['Parliamentary republic', 'Prime minister', 'Set cabinet policy and negotiate support for bills.', 'Parliament controls supply and confidence. Coalition partners can block a budget.', 'Losing a majority can end your term. You can seek a new coalition.'],
  president: ['Presidential republic', 'President', 'Lead the executive and represent the country abroad.', 'Legislation and appropriations require a vote. Congress can refuse an appointment.', 'Elections, term limits and removal proceedings govern tenure.'],
  dual: ['Semi-presidential republic', 'Prime minister', 'Lead the government and set its domestic programme.', 'The president shares foreign and defence powers. Parliament can withdraw confidence.', 'A change of majority can force a new cabinet.'],
  assembly: ['Assembly-elected presidency', 'Executive president', 'Combine executive leadership and the head of state.', 'The legislature elects the president and must approve laws and spending.', 'Remaining in office depends on parliamentary backing.'],
  directory: ['Collective republic', 'Chair of the executive council', 'Chair the council, submit motions and coordinate departments.', 'Each member has a vote. The chair cannot impose a majority.', 'The council and legislature determine continuity.'],
  parliamentCrown: ['Parliamentary monarchy', 'Prime minister', 'Chair the cabinet under a constitutional crown.', 'Parliament holds the budget and can dismiss the cabinet.', 'A new sovereign does not by itself end your mandate.'],
  dualCrown: ['Dual monarchy', 'Ruling monarch', 'Appoint the cabinet and share powers with an elected legislature.', 'Expenditure and constitutional changes can require a parliamentary majority.', 'Succession follows the royal statute.'],
  absolute: ['Absolute monarchy', 'Sovereign', 'Issue decrees, select ministers and command the armed forces.', 'Implementation depends on the court, administration and military.', 'The dynasty succeeds under the law of the crown.'],
  elective: ['Elective monarchy', 'Elected monarch', 'Appoint the cabinet and exercise royal powers.', 'Electors can withhold consent on reserved matters.', 'The college elects a successor when the throne falls vacant.'],
  councilCrown: ['Dynastic monarchy with a family council', 'Monarch chosen by the dynasty', 'Lead the cabinet and negotiate support within the dynasty.', 'The family council has a voice in succession and major changes.', 'The dynasty can select a different branch.'],
  rotating: ['Federal monarchy with a rotating crown', 'Federal prime minister', 'Coordinate federal ministers and member governments.', 'Member states retain their own powers. The crown rotates.', 'Crown rotation is separate from the mandate of the cabinet.'],
  electoral: ['Electoral autocracy', 'President', 'Control the executive and use a dominant party to advance legislation.', 'Election results and elite support still affect the ability to govern.', 'An electoral defeat or a split in the governing group can remove the president.'],
  party: ['One-party state', 'General secretary', 'Set the party line and allocate ministerial priorities.', 'Committee members can resist a change in policy or leadership.', 'Power depends on the governing party and its factions.'],
  junta: ['Military junta', 'Chair of the military council', 'Lead the general staff and submit orders to the council.', 'Service commanders hold decisive votes. A split can trigger a coup.', 'The council can replace its chair.'],
  personal: ['Personal dictatorship', 'Dictator', 'Direct taxes, investment, appointments, diplomacy and military objectives.', 'Available funds, loyalty and administrative capacity limit execution.', 'There is no scheduled confidence vote. A coup can end your rule.'],
  clerics: ['Theocracy with a religious council', 'Chair of the religious council', 'Lead the council and oversee the cabinet.', 'The council interprets binding rules and can reject a reform.', 'Leadership depends on the religious authorities.'],
}

const routes: Record<string, [string, string, string, string]> = {
  vote: ['Referendum', 'A popular mandate without guaranteed recognition.', 'At least 55% support with 50% turnout.', 'A vote supports legitimacy. Recognition and trade require separate negotiations.'],
  unilateral: ['Unilateral declaration', 'Take office without central consent.', 'Local authorities must be able to administer the territory.', 'The former government can dispute the border, restrict trade or intervene.'],
  treaty: ['Negotiated separation', 'Recognised borders and transit rights.', 'The central government must agree to the division.', 'The signed settlement governs access and the transfer of public property.'],
  federation: ['Dissolution of a federation', 'Existing institutions leave a shared budget.', 'A federation member must ratify its withdrawal.', 'The regional administration takes responsibility for its share of obligations.'],
  buyout: ['Financial settlement', 'Compensation in exchange for consent.', 'The parent government must agree and the first instalment must be affordable.', 'Instalments reduce available cash. Arrears can damage relations.'],
  decolonization: ['Decolonisation', 'Transfer of a dependent territory.', 'Requires an agreed handover of a dependent territory.', 'The new government takes over civil administration. Foreign forces keep their own command.'],
  mediation: ['International mediation', 'A neutral party oversees the handover.', 'A neutral mediator and an approved settlement are required.', 'The mediator helps supervise the transfer. Each country decides recognition separately.'],
  guarantee: ['Foreign guarantee', 'External protection with political obligations.', 'A willing guarantor and majority support are required.', 'A guarantee depends on the sponsor retaining the means and willingness to act.'],
  peace: ['Peace conference', 'Independence as part of a peace treaty.', 'Requires a ratified peace agreement on independence.', 'The new administration inherits reconstruction and the effects of conflict.'],
  coup: ['Military coup', 'Part of the garrison joins the new state.', 'At least 50 local troops must be willing to defect.', 'Loyal local units provide more troops. The former government has strong grounds to intervene.'],
  uprising: ['Regional uprising', 'Local resistance with divided command.', 'Rebels need local majority support and control of the seat of government.', 'Local fighters add strength but command and international recognition are disputed.'],
  convention: ['Constituent assembly', 'Delegates agree on a transitional government.', 'Local representatives and associations send delegates to agree on a provisional administration. Their agreement binds participants in the assembly.', 'Broad participation strengthens the first government. Without central consent, borders and transit remain open to negotiation.'],
  civicStrike: ['Civic strike', 'Strike committees force a change of government.', 'Civic committees make a return to work conditional on accountable local government.', 'Committees hand over to civilian rule. The abrupt separation weakens the new government in negotiations with its predecessor.'],
  royalCharter: ['Constitutional pact with the crown', 'The assembly offers the crown in return for constitutional limits.', 'Local delegates offer the throne to a founding house on condition that it respects the powers of the assembly.', 'The written pact builds support for the dynasty. The charter defines royal powers. Recognition of borders still requires negotiation.'],
  dynasty: ['Founding a dynasty', 'Local leaders entrust the crown to one house.', 'Representatives of influential families choose a ruling house and agree on succession.', 'Agreement helps establish a court. Excluded groups may challenge the dynasty and the government.'],
  fealty: ['Oath of allegiance', 'Local administrators pledge loyalty to a new court.', 'A group of administrators breaks with the central government and pledges loyalty to a royal house.', 'A narrow base of support sustains the court. The former government may respond to officials breaking their oaths.'],
  electors: ['College of electors', 'Delegates elect the first monarch.', 'Local associations and municipalities form a college to elect a monarch whenever the throne falls vacant.', 'The monarch receives a mandate from the college. Other groups can contest the choice of electors and the parent state retains its claim.'],
  crownUnion: ['Pact of royal houses', 'The houses agree to take turns holding the crown.', 'A partner monarchy must agree to a federation and a rotating crown.', 'The agreement eases succession to the federal crown. Relations with the parent state are still unsettled.'],
  federalDiet: ['Joint federal assembly', 'Delegates of the member states establish a federal government.', 'A second monarchy must consent to federation. Delegates of both members agree on the division of powers.', 'The assembly gives the cabinet a mandate from both members. Taking office without the parent government’s agreement increases the risk of intervention.'],
  emergency: ['Emergency powers', 'A crisis committee concentrates power in its chair.', 'A local committee hands control of public offices to its chair. A narrow group of supporters decides the extent of those powers.', 'The government starts with limited trust. Both the opposition and the former government may resist the transfer.'],
  movement: ['Takeover by the independence movement', 'The movement takes control of key offices.', 'The movement organises a parallel administration and excludes other groups from the transitional government.', 'Local organisers provide a base of support, but the mandate is narrow. The parent government can challenge the takeover.'],
  congress: ['Party merger congress', 'Local organisations form a single ruling party.', 'The main factions of the independence movement merge and hand executive power to a central committee.', 'The committee can draw on the party organisation. Excluding competitors undermines acceptance of the government and recognition abroad.'],
  officers: ['Officers’ revolt', 'Officers from the region form a separate command.', 'Officers from the region break with the central command and create an independent council.', 'The council has little public backing and faces a high risk of intervention. Dissident officers do not bring extra units with them.'],
  militaryMandate: ['Civilian handover to officers', 'A civilian committee invites officers to govern.', 'The local committee resigns in favour of a council of officers charged with taking over public offices.', 'An orderly handover gives the council some civilian backing. The army is divided under normal rules, with no extra local units.'],
  synod: ['Religious assembly', 'Religious authorities assume control of the state.', 'A religious assembly decides to unite public authority with an established religion.', 'The council relies on religious institutions. Exclusion of secular groups limits acceptance of the new government.'],
  communities: ['Pact of religious communities', 'Local communities entrust oversight to a religious council.', 'Religious communities and local administrators agree on the constitutional role of a religious council and a state religion.', 'Cooperation with local officials helps the handover. The protection of residents of other faiths remains disputed.'],
  collapse: ['Collapse of central authority', 'Local institutions take over public services.', 'Central authority must have failed while local authorities still collect taxes.', 'The local administration must restore essential services and public finances.'],
}
export const formName = (id: string, fallback?: string) => language.value === 'cs' && fallback ? fallback : t(governments[id]?.[0] ?? fallback ?? id)
export const role = (model: Pick<Form, 'id' | 'role'>) => tx(governments[model.id]?.[1] ?? model.role, model.role)
export const powersOf = (model: Pick<Form, 'id' | 'authority' | 'limit' | 'mandate'>) => [model.authority, model.limit, model.mandate].map((s, i) => tx(governments[model.id]?.[i + 2] ?? s, s))
export const routeName = (id: string) => t(routes[id]?.[0] ?? id)
export function routeText(route: Route, detail: 'summary' | 'requirement' | 'effect') {
  const part = { summary: 1, requirement: 2, effect: 3 }[detail]
  return tx(routes[route.id]?.[part] ?? route[detail], route[detail])
}
export const powerName = (key: string) => t(({ taxes: 'Taxation', budget: 'Budget', cabinet: 'Appointments', treaty: 'Treaties',
  war: 'War', constitution: 'Constitution', succession: 'Succession', Decide: 'Decide', Consent: 'Seek consent',
  Propose: 'Propose', Negotiate: 'Negotiate', Excluded: 'Outside mandate' } as Record<string, string>)[key] ?? key)
export function difficulty(o: Offer, path: Route, government: Government) {
  function dependency(value: number | null) { return value === null || value >= .9 ? 0 : value >= .5 ? 1 : 2 }
  const p = o.price
  return [
    ['Economy', dependency(p.harvestCover) + dependency(p.energyCover) + Number(['buyout', 'collapse', 'peace'].includes(path.id))],
    ['Defence', Math.max(0, path.risk - 1) + Number(!o.garrison)],
    ['Politics', (government.distance >= 50 ? 2 : Number(government.distance >= 25)) +
      Number(path.seizure || ['unilateral', 'collapse'].includes(path.id)) + Number(o.capital)],
    ['Geography', Number(!['ocean', 'landing', 'inland'].includes(p.port)) + Number(!p.externalNeighbours) + Number(!p.airport)],
  ].map(([label, points]) => ({ label: t(String(label)), score: Number(points),
    level: [tx('Low', 'Nízká'), tx('Moderate', 'Střední'), tx('High', 'Vysoká'), tx('Very high', 'Velmi vysoká')][Math.min(3, Number(points))]! }))
}
