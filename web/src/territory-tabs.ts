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
  services: 'Education and healthcare',
  development: 'Development',
  transport: 'Transport',
  terminals: 'Terminals',
  safety: 'Public safety',
  tax: 'Tax',
  battle: 'Battle',
} as const

export type TerritoryTab = keyof typeof territoryTabLabels

export const primary: TerritoryTab[] = ['overview','economy','politics','diplomacy','military']
export const groups: { name: string; tabs: TerritoryTab[] }[] = [
  { name: 'People and places', tabs: ['development','services','safety'] },
  { name: 'Economy and resources', tabs: ['energy','food'] },
  { name: 'Transport and travel', tabs: ['transport','tourism'] },
]
export const parentTab: Partial<Record<TerritoryTab,TerritoryTab>> = {
  profile:'overview', tax:'economy', terminals:'transport',
}
export function mainTab(tab: TerritoryTab, origin?: TerritoryTab) {
  return tab === 'battle' ? origin ?? 'diplomacy' : parentTab[tab] ?? tab
}
export function adjacentTab(tab: TerritoryTab, available: TerritoryTab[], direction: number) {
  if (tab === 'battle') return
  const active = mainTab(tab)
  const section = primary.includes(active) ? primary : groups.flatMap(group => group.tabs)
  const visible = section.filter(item => available.includes(item))
  return visible[visible.indexOf(active) + direction]
}
