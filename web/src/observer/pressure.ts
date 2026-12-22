const labels: Record<string, string> = {
  security: 'Security',
  finance: 'Financial distress',
  food: 'Food shortages',
  supply: 'Supply chains',
  cohesion: 'Regional tensions',
  tension: 'Conflict pressure',
  damage: 'Damage',
  credit: 'Credit stress',
  arrears: 'Arrears',
  maturity: 'Debt coming due',
  housing: 'Property correction',
  inputs: 'Input shortages',
  energy: 'Energy shortages',
  closures: 'Business failures',
  shortfall: 'Unmet demand',
  households: 'Household pressure',
  regions: 'Regional differences',
  control: 'Loss of authority',
  unrest: 'Organized protests',
}

export const pressureLabel = (key: string) => labels[key] ?? key
