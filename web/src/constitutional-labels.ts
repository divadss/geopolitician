// The same legal vocabulary is used on the live and archived political desks.
// Keep identical wire values with different meanings in their own context.
export const assent: Record<string, string> = {
  Formal: 'Formal assent', Return: 'Return for reconsideration', Majority: 'Override by absolute majority',
  ThreeFifths: 'Override by three fifths', TwoThirds: 'Override by two thirds',
  Absolute: 'Absolute veto', Judicial: 'Constitutional review',
}
export const investiture: Record<string, string> = {
  Absolute: 'Majority of all members', Present: 'Majority of members present',
  Cast: 'More votes for than against', NoMajorityAgainst: 'No opposing majority',
  NoInitialVote: 'No mandatory vote on appointment',
  Convention: 'Appointment by convention, confidence tested in parliament',
  SecondBallot: 'Absolute majority, then a simple majority in a second ballot',
  TwoFifths: 'Majority present and at least two fifths of all members',
}
export const censure: Record<string, string> = {
  None: 'No parliamentary dismissal', Majority: 'Majority of all members',
  Minister: 'Majority to remove one minister', TwoThirds: 'Two thirds of all members',
  ConstructiveTwoThirds: 'Two thirds and a named successor party',
  Repeat: 'Second majority within three months', Referral: 'Reconsideration and possible referendum',
}
export const censureOutcome: Record<string, string> = {
  Defeated: 'Motion rejected', Referred: 'Referred back to parliament', Dismissed: 'Cabinet dismissed',
  Replacement: 'Successor approved', Dissolved: 'Early elections called', MinisterRemoved: 'Minister removed',
}
export const dissolution: Record<string, string> = {
  Fixed: 'Fixed parliamentary term', FailedConfidence: 'Only after loss of confidence',
  Discretionary: 'At the discretion of the head of state',
  CabinetAdvice: 'On the advice of the government',
  FailedFormation: 'After failed government formation',
}
export const earlyVote: Record<string, string> = {
  Cast: 'Majority of votes cast, one third of members present',
  Present: 'Majority present, over half of members in attendance',
  Absolute: 'Majority of all members',
  ThreeFifths: 'Three fifths of all members',
  TwoThirds: 'Two thirds of all members',
}
export const succession: Record<string, string> = {
  Equal: 'Equal primogeniture', MalePreference: 'Male preference', MaleLine: 'Male line',
  FamilyCouncil: 'Family council', Elective: 'Elective succession', ExOfficio: 'By virtue of another office',
}
export const regency: Record<string, string> = {
  Minority: 'Underage sovereign', Incapacity: 'Incapacity', Disputed: 'Disputed succession', Interregnum: 'Interregnum',
}
export const leadership: Record<string, string> = {
  Collective: 'Collective leadership', Personal: 'Personal rule', Family: 'Dynastic rule',
}
export const motion: Record<string, string> = {
  Reform: 'Reform', Continuity: 'Policy continuity', Removal: 'Removal from office', Successor: 'Successor',
  StateOffice: 'State appointment', Family: 'Dynastic succession', Purge: 'Purge',
}
export const approval: Record<string, string> = {
  Executive: 'Executive decision', Review: 'Retrospective approval', Prior: 'Prior authorization',
  Council: 'Council decision',
}
export const warChamber: Record<string, string> = {
  Assembly: 'Assembly', Upper: 'Upper chamber', Both: 'Both chambers',
}
export const mission: Record<string, string> = {
  Expedition: 'Overseas or offensive operation', CollectiveDefence: 'Collective defence', Defence: 'National defence',
}
export const basis: Record<string, string> = {
  SelfDefence: 'Self-defence', Executive: 'Executive decision', Chamber: 'Assembly', Upper: 'Upper chamber',
  Joint: 'Both chambers', Committee: 'Governing council', MilitaryCouncil: 'Military council',
  Caretaker: 'Caretaker cabinet', Vacancy: 'Vacancy', NoAuthority: 'No authority to approve',
  TerritorialLimit: 'Territorial restriction', Scenario: 'Initial mandate',
}
export const emergency: Record<string, string> = {
  CivilConflict: 'Civil conflict', FoodShortage: 'Food shortage', Disaster: 'Natural disaster', PublicOrder: 'Public order',
  Declared: 'State of emergency declared', Renewed: 'Emergency mandate renewed', Refused: 'Emergency renewal rejected',
  Overridden: 'Emergency powers extended without consent', TermLimit: 'Renewal limit reached',
}
