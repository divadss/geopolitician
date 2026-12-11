import type { EquipmentCategory, EquipmentType } from './api'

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
  TrainerAircraft: 'Trainer aircraft',
  ReconnaissanceAircraft: 'Reconnaissance aircraft',
  AttackHelicopters: 'Attack helicopters',
  SurfaceCombatants: 'Surface combatants',
  PatrolAndSupportShips: 'Patrol and support ships',
  AircraftCarriers: 'Aircraft carriers',
  Submarines: 'Submarines',
}
