export const politicalAxes = [
  ['competition', 'Political competition', 'Leadership cannot change through open competition', 'Open competition can replace the leadership'],
  ['executiveChecks', 'Executive checks', 'No effective review', 'Independent, enforceable limits'],
  ['civilLiberties', 'Civil liberties', 'Expression, association and privacy are suppressed', 'These rights are protected and enforceable'],
  ['economicFreedom', 'Economic freedom', 'Business, contracts and trade are heavily restricted', 'Entry, choice and exchange are predictable and open'],
  ['socialProgress', 'Social progressivism', 'Strong preference for established norms', 'Broad acceptance of changes in norms and personal choices'],
  ['decentralization', 'Decentralization', 'A single centre makes key decisions', 'Local institutions control most decisions and resources'],
  ['directParticipation', 'Direct participation', 'Decisions are mediated by representatives or inaccessible', 'Direct binding participation is routine'],
  ['secularity', 'Institutional secularity', 'Religious authorities have final decision-making power', 'Public authority is independent of religion'],
  ['marketCoordination', 'Market coordination', 'Production and distribution follow a shared plan', 'Exchange and prices coordinate most production and distribution'],
  ['redistribution', 'Redistribution', 'Little redistribution through shared funds', 'Taxes, transfers or shared funds shift substantial resources'],
  ['civilianControl', 'Civilian control', 'Military leadership has final authority in civilian affairs', 'Civilian institutions control the military mandate and budget'],
  ['internationalOpenness', 'International openness', 'Foreign exchange and cooperation are tightly restricted', 'Trade, cooperation and movements across borders are open'],
] as const

export type PoliticalAxis = typeof politicalAxes[number][0]
