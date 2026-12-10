import type { EquipmentCategory } from './api'

export const equipmentNames: Record<EquipmentCategory, string> = {
  Tanks: 'Tanks',
  ArmoredVehicles: 'Armored vehicles',
  Aircraft: 'Aircraft',
  SurfaceShips: 'Other surface ships',
  AircraftCarriers: 'Aircraft carriers',
  Submarines: 'Submarines',
}
