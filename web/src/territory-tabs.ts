export const territoryTabLabels = {
  overview: 'Overview',
  profile: 'Land and population',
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
  tax: 'Public finances and taxes',
  battle: 'Battle',
} as const

export type TerritoryTab = keyof typeof territoryTabLabels

export type TerritorySection = Exclude<TerritoryTab, 'battle'>
export const primary: TerritorySection[] = ['overview','economy','politics','diplomacy','military']
export const groups: { name: string; tabs: TerritorySection[] }[] = [
  { name: 'People and places', tabs: ['profile','development','services','safety'] },
  { name: 'Economy and resources', tabs: ['tax','energy','food'] },
  { name: 'Transport and travel', tabs: ['transport','terminals','tourism'] },
]
export function mainTab(tab: TerritoryTab, origin?: TerritoryTab) {
  return tab === 'battle' ? origin ?? 'diplomacy' : tab
}
export function adjacentTab(tab: TerritoryTab, available: TerritoryTab[], direction: number) {
  if (tab === 'battle') return
  const visible = [...primary, ...groups.flatMap(group => group.tabs)].filter(item => available.includes(item))
  return visible[visible.indexOf(tab) + direction]
}
