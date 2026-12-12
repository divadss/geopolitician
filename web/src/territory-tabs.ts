export const territoryTabLabels = {
  overview: 'Overview',
  profile: 'Profile',
  politics: 'Politics',
  diplomacy: 'Diplomacy',
  military: 'Military',
  economy: 'Economy',
  energy: 'Energy',
  food: 'Food',
  tourism: 'Tourism',
  services: 'Services',
  development: 'Development',
  transport: 'Transport',
  terminals: 'Terminals',
  safety: 'Public safety',
  tax: 'Tax',
  battle: 'Battle',
} as const

export type TerritoryTab = keyof typeof territoryTabLabels
