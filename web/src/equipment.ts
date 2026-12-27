import type { ArmyEquipment, EquipmentCategory, EquipmentType, RegionalAirDefense } from './api'

const auxiliary: Record<string, string> = { Engineers: 'Engineering vehicles', Recovery: 'Recovery vehicles',
  MobileDefence: 'Mobile air defence', Trucks: 'Supply trucks' }
export function fieldEquipmentName(key: string) {
  return auxiliary[key] ?? equipmentTypeNames[key as EquipmentType] ?? key
}

export function visibleEquipment(items: ArmyEquipment[]) {
  // A null quantity can still carry a known technology rating.
  return items.filter(item => item.count !== 0)
    .map(item => item.groups ? { ...item, groups: item.groups.filter(group => group.count > 0) } : item)
}

export function hasAirDefense(item: RegionalAirDefense) {
  return item.systems > 0 || item.missileDefenseSystems > 0
}

export const equipmentNames: Record<EquipmentCategory, string> = {
  Tanks: 'Tanks',
  ArmoredVehicles: 'Armored vehicles',
  Aircraft: 'Aircraft',
  SurfaceShips: 'Other surface ships',
  AircraftCarriers: 'Aircraft carriers',
  Submarines: 'Submarines',
  Artillery: 'Artillery',
}

export const equipmentTypeNames: Record<EquipmentType, string> = {
  MainBattleTanks: 'Main battle tanks',
  LightTanks: 'Light tanks',
  InfantryFightingVehicles: 'Infantry fighting vehicles',
  ArmoredPersonnelCarriers: 'Armored personnel carriers',
  ArmoredReconnaissanceVehicles: 'Armored reconnaissance vehicles',
  TowedArtillery: 'Towed artillery',
  SelfPropelledArtillery: 'Self-propelled artillery',
  RocketArtillery: 'Rocket artillery',
  Bombers: 'Bombers',
  Fighters: 'Fighters',
  TransportAircraft: 'Transport aircraft',
  LightTransport: 'Light transport aircraft',
  TacticalTransport: 'Tactical transport aircraft',
  HeavyTransport: 'Heavy transport aircraft',
  OutsizeTransport: 'Outsize cargo aircraft',
  TankerAircraft: 'Tanker aircraft',
  EarlyWarningAircraft: 'Airborne early warning aircraft',
  UtilityAircraft: 'Utility aircraft',
  SupportHelicopters: 'Support helicopters',
  TrainerAircraft: 'Trainer aircraft',
  ReconnaissanceAircraft: 'Reconnaissance aircraft',
  AttackHelicopters: 'Attack helicopters',
  SurfaceCombatants: 'Surface combatants',
  PatrolAndSupportShips: 'Patrol and support ships',
  AircraftCarriers: 'Aircraft carriers',
  Submarines: 'Submarines',
}
