import type { EquipmentCategory, EquipmentType } from './api'

type FieldSupport = 'Engineers' | 'Recovery' | 'Trucks' | 'MobileDefence'
type ShipClass = 'corvettes' | 'frigates' | 'destroyers' | 'cruisers' | 'patrol' | 'landing' | 'auxiliary'
  | 'replenishment' | 'sweepers' | 'coastalSubs' | 'diesel' | 'nuclearAttack' | 'strategic'
  | 'LightCarrier' | 'MediumCarrier' | 'HeavyCarrier'
export type EquipmentSymbol = EquipmentCategory | EquipmentType | FieldSupport | ShipClass
  | 'AirDefense' | 'MissileDefense' | 'fpv' | 'attackDrones'

// 40 × 32 atlas plates. Vehicles face right, fixed-wing aircraft face north.
// The brass layer picks out running gear, decks, wings and specialist equipment.
interface Plate {
  body: string
  brass: string
  ink?: string
}

function discs(y: number, r: number, ...centres: number[]) {
  return centres.map(x => `M${x - r} ${y}a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0`).join('')
}

const tracks = 'M3 21H36L32 27H8Z'
const rollers = discs(24, 1.65, 10, 15, 20, 25, 30)
const shortTracks = 'M4 21H33L29 27H9Z'
const shortRollers = discs(24, 1.65, 11, 16, 21, 26)
const truck = 'M2 18H25V11H33L38 18V23H2Z'
const cab = 'M28 13H32L35 18H28Z'
const tyres = discs(24, 4, 8, 18, 32)
const hubs = discs(24, 1.6, 8, 18, 32)
const water = 'M3 27H29V29H3ZM32 27H37V29H32Z'

const tankModels: Record<string, Plate> = {
  'Cairn A1': {
    body: 'M3 16H27L35 19H3ZM9 14Q10 7 16 7H19Q23 7 24 10H37V13H24V14Z',
    brass: shortTracks + 'M13 4H18V6H13Z',
    ink: shortRollers,
  },
  'Rook M2': {
    body: 'M2 15H30L37 19H2ZM7 13L10 7H21L25 9H38V12H25L23 13Z',
    brass: tracks + 'M12 4H18V6H12ZM36 8H39V13H36Z',
    ink: rollers + 'M6 16H13V18H6Z',
  },
  'Bastion C3': {
    body: 'M1 14H30L39 19H1ZM4 12V6H23L28 8H39V11H28L25 12Z',
    brass: 'M2 21H38L34 28H7ZM10 3H17V5H10ZM20 2H23V5H20Z',
    ink: discs(24.5, 1.8, 8, 14, 20, 26, 32) + 'M8 15H10V19H8ZM15 15H17V19H15ZM22 15H24V19H22ZM6 8H13V10H6Z',
  },
}

const plates: Record<EquipmentSymbol, Plate> = {
  Tanks: {
    body: 'M2 15H29L38 19H2ZM8 13L11 7H21L25 9H39V12H25L23 13Z',
    brass: tracks + 'M13 4H19V6H13Z',
    ink: rollers,
  },
  MainBattleTanks: {
    body: 'M1 14H29L39 19H1ZM4 6H21L27 8H39V11H26L24 12H6Z',
    brass: tracks + 'M9 3H15V5H9ZM35 7H39V12H35Z',
    ink: rollers + 'M9 16H11V19H9ZM16 16H18V19H16ZM23 16H25V19H23Z',
  },
  LightTanks: {
    body: 'M4 15H24L33 19H4ZM12 13L14 8H21L24 10L37 7V9L24 12L23 13Z',
    brass: shortTracks + 'M14 4H16V9H14Z',
    ink: shortRollers,
  },
  ArmoredVehicles: {
    body: 'M2 10H26L38 17L35 22H4L2 19Z',
    brass: tyres + 'M10 6H18L21 8H10Z',
    ink: hubs + 'M23 12H26L31 15H23ZM6 13H10V15H6ZM13 13H17V15H13Z',
  },
  InfantryFightingVehicles: {
    body: 'M2 12H24L38 19H2ZM13 10L15 5H22L25 7L38 5V7L24 10Z',
    brass: tracks + 'M5 8H11V10H5Z',
    ink: rollers + 'M6 14H9V16H6ZM12 14H15V16H12ZM18 14H21V16H18Z',
  },
  ArmoredPersonnelCarriers: {
    body: 'M2 10H24L32 13L39 18L36 22H4L1 17Z',
    brass: discs(24, 3.8, 6.5, 15.5, 24.5, 33.5) + 'M8 6H16V8H8Z',
    ink: discs(24, 1.4, 6.5, 15.5, 24.5, 33.5) + 'M5 13H9V16H5ZM12 13H16V16H12ZM19 13H23V16H19ZM26 14L33 17H26Z',
  },
  ArmoredReconnaissanceVehicles: {
    body: 'M4 15H10L14 9H25L30 15L37 17V23H4ZM11 2H13V14H11Z',
    brass: discs(23, 5, 11, 30) + 'M16 5H22V8H16ZM22 5H30V7H22Z',
    ink: discs(23, 2, 11, 30) + 'M16 11H19V15H14ZM21 11H24L27 15H21Z',
  },
  Artillery: {
    body: 'M4 18L12 12L16 13L36 3L38 7L18 17V20H4Z',
    brass: tracks + 'M33 3L38 1L40 6L35 8Z',
    ink: rollers,
  },
  TowedArtillery: {
    body: 'M2 25L14 17L12 13L18 10L20 12L36 3L38 6L22 15L24 20H15L7 27H2Z',
    brass: discs(22, 6, 19) + 'M33 3L37 1L40 6L36 8Z',
    ink: discs(22, 2.5, 19),
  },
  SelfPropelledArtillery: {
    body: 'M2 15H6V7H20L23 10L37 2L39 5L24 14V15H30L37 19H2Z',
    brass: tracks + 'M10 3H16V5H10Z',
    ink: rollers + 'M9 10H15V12H9Z',
  },
  RocketArtillery: {
    body: truck + 'M8 17L20 11L23 17H8Z',
    brass: tyres + 'M1 10L20 1L21 4L2 13ZM3 15L22 6L23 9L4 18Z',
    ink: cab + hubs,
  },
  Engineers: {
    body: 'M3 14H9V6H21L24 14H28V19H3ZM26 16H30L34 22H29Z',
    brass: 'M4 21H29L25 27H8ZM31 12H35Q33 21 39 27H32Q29 19 31 12Z',
    ink: 'M12 9H19L21 14H12Z' + discs(24, 1.6, 10, 16, 22),
  },
  Recovery: {
    body: truck + 'M21 18L5 6L7 3L25 13V18ZM4 5H6V12Q4 14 9 13Q7 18 2 14V11H4Z',
    brass: tyres + 'M14 17L20 10L23 13L20 17Z',
    ink: cab + hubs,
  },
  Trucks: {
    body: truck + 'M2 16V9L5 6H21L23 9V16Z',
    brass: tyres,
    ink: cab + hubs + 'M8 8H10V16H8ZM15 8H17V16H15Z',
  },
  MobileDefence: {
    body: 'M2 15H11L14 10H24L27 15H32L37 19H2Z',
    brass: tracks + 'M17 10L26 1L28 3L20 11ZM23 11L32 2L34 4L25 13Z',
    ink: rollers,
  },
  AirDefense: {
    body: truck + 'M7 17L16 11L22 17Z',
    brass: tyres + 'M1 14L14 3L20 1L17 6L4 17ZM10 15L22 5L28 3L25 8L13 18Z',
    ink: cab + hubs,
  },
  MissileDefense: {
    body: 'M20 1Q24 6 24 11V17L28 22V26L22 23H18L12 26V22L16 17V11Q16 6 20 1Z',
    brass: 'M2 18Q3 6 14 3V6Q6 9 5 18ZM38 18Q37 6 26 3V6Q34 9 35 18ZM17 25H23L20 31Z',
    ink: 'M16 12H24V15H16Z',
  },
  Aircraft: {
    body: 'M20 1Q23 3 23 10V11L38 19V22L23 18L22 25L27 28V31L20 29L13 31V28L18 25L17 18L2 22V19L17 11V10Q17 3 20 1Z',
    brass: 'M9 10H12V15L9 17ZM28 10H31V17L28 15Z',
    ink: 'M18 7Q20 5 22 7V9H18Z',
  },
  Fighters: {
    body: 'M20 1L23 10L26 8V13L36 22V24L25 20V25L29 29V31L20 28L11 31V29L15 25V20L4 24V22L14 13V8L17 10Z',
    brass: 'M13 18L17 14V25L13 28ZM27 18L23 14V25L27 28Z',
    ink: 'M20 8Q24 14 20 17Q16 14 20 8Z',
  },
  Bombers: {
    body: 'M20 3L39 23V26L27 21L24 25L20 22L16 25L13 21L1 26V23Z',
    brass: 'M20 8L24 15L20 19L16 15Z',
    ink: 'M10 17L15 12V16L10 20ZM30 17L25 12V16L30 20Z',
  },
  TransportAircraft: {
    body: 'M20 1Q24 3 24 11L39 14V19L24 17L22 25L30 27V30H10V27L18 25L16 17L1 19V14L16 11Q16 3 20 1Z',
    brass: 'M9 8H13V19L11 22L9 19ZM27 8H31V19L29 22L27 19Z',
    ink: 'M17 7Q20 4 23 7V9H17Z',
  },
  LightTransport: {
    body: 'M20 3Q23 5 23 10L36 11V16H23L22 25L28 26V29H12V26L18 25L17 16H4V11L17 10Q17 5 20 3Z',
    brass: 'M7 6H14V8H12V17L10 19L9 17V8H7ZM26 6H33V8H31V17L30 19L28 17V8H26Z',
    ink: 'M18 8H22V10H18Z',
  },
  TacticalTransport: {
    body: 'M20 1Q24 2 24 10L39 12V17H24L22 24L30 26V30H10V26L18 24L16 17H1V12L16 10Q16 2 20 1Z',
    brass: 'M4 8H7V19H4ZM10 7H13V19H10ZM27 7H30V19H27ZM33 8H36V19H33Z',
    ink: 'M17 6Q20 4 23 6V8H17Z',
  },
  HeavyTransport: {
    body: 'M20 1Q24 2 24 9L39 17V21L24 16L22 24L31 28V31L20 29L9 31V28L18 24L16 16L1 21V17L16 9Q16 2 20 1Z',
    brass: 'M4 12H7V19H4ZM10 9H14V17H10ZM26 9H30V17H26ZM33 12H36V19H33Z',
    ink: 'M17 6Q20 4 23 6V8H17Z',
  },
  OutsizeTransport: {
    body: 'M20 1Q25 1 25 10L39 15V20L25 17L22 25L32 26V30H8V26L18 25L15 17L1 20V15L15 10Q15 1 20 1Z',
    brass: 'M2 12H5V20H2ZM7 10H10V19H7ZM12 8H15V18H12ZM25 8H28V18H25ZM30 10H33V19H30ZM35 12H38V20H35ZM7 23H10V31H7ZM30 23H33V31H30Z',
    ink: 'M16 6Q20 3 24 6V8H16Z',
  },
  TankerAircraft: {
    body: 'M20 1Q23 2 23 9L38 16V19L23 15L22 21L29 24V26L20 24L11 26V24L18 21L17 15L2 19V16L17 9Q17 2 20 1Z',
    brass: 'M5 13H8V21H5ZM32 13H35V21H32ZM18.5 19H21.5V27L25 29V31L20 30L15 31V29L18.5 27Z',
    ink: 'M18 5H22V7H18Z',
  },
  EarlyWarningAircraft: {
    body: 'M20 1Q23 2 23 10L38 16V20L23 17L22 25L28 28V30H12V28L18 25L17 17L2 20V16L17 10Q17 2 20 1Z',
    ink: discs(16, 10, 20) + discs(16, 8, 20) + 'M13 15H27V17H13Z',
    brass: discs(16, 8, 20),
  },
  UtilityAircraft: {
    body: 'M17 6H23V10L36 11L37 15L23 16L21.5 25L27 27V29H13V27L18.5 25L17 16L3 15L4 11L17 10Z',
    brass: 'M12 2H28V4H12Z',
    ink: 'M18 9H22V13H18Z',
  },
  TrainerAircraft: {
    body: 'M20 2Q23 5 23 12L33 17V20L23 18L22 25L27 28V30L20 29L13 30V28L18 25L17 18L7 20V17L17 12Q17 5 20 2Z',
    brass: 'M5 14H8V22H5ZM32 14H35V22H32Z',
    ink: 'M20 7Q23 11 20 17Q17 11 20 7Z',
  },
  ReconnaissanceAircraft: {
    body: 'M20 1Q23 5 22 12L39 14V17L22 16L21 25L27 28V30H13V28L19 25L18 16L1 17V14L18 12Q17 5 20 1Z',
    brass: discs(12, 3.5, 20) + 'M2 12H5V19H2ZM35 12H38V19H35Z',
    ink: discs(12, 1.7, 20),
  },
  SupportHelicopters: {
    body: 'M2 8H5L8 13L16 14L18 10H30Q37 11 39 19Q39 23 32 23H19L15 18L5 16Z',
    brass: 'M8 5H39V7H26V10H23V7H8ZM17 26H35L38 23V26L35 28H17ZM21 22H23V26H21ZM31 22H33V26H31Z' + discs(12, 3, 5),
    ink: 'M28 12H31Q34 13 36 17H28ZM19 13H25V21H19Z' + discs(12, 1.3, 5),
  },
  AttackHelicopters: {
    body: 'M1 7H4L8 13L16 12L19 9H28L30 13H33L39 19V21H27L17 17L5 16ZM20 19H22V25H20ZM29 20H31V25H29Z',
    brass: 'M8 4H39V6H25V9H22V6H8ZM18 15H27L23 21H13ZM34 21H39V23H34Z' + discs(25, 2.5, 21, 30),
    ink: 'M23 11H27L29 15H23ZM29 15H32L35 18H29Z',
  },
  SurfaceShips: {
    body: 'M1 17H28L39 14L34 24H7ZM9 15V11H14V7H24V15Z',
    brass: water + 'M17 2H19V7H17ZM26 11H31V14H26Z',
    ink: 'M16 9H22V11H16ZM6 19H23V21H6Z',
  },
  SurfaceCombatants: {
    body: 'M1 18H22L39 15L34 24H6ZM6 16L4 10H9L12 16ZM13 16L15 8H24L26 14L22 16Z',
    brass: water + 'M18 1H20V8H18ZM14 3H24V5H14ZM28 14V11H32L38 8V10L33 13V14Z',
    ink: 'M17 10H23V12H17Z',
  },
  PatrolAndSupportShips: {
    body: 'M2 16H24L39 12L31 23H7ZM9 14V8H20L25 14Z',
    brass: water + 'M13 3H15V8H13ZM2 24H12V26H2Z',
    ink: 'M12 10H15V13H12ZM17 10H20L22 13H17ZM6 18H17V20H6Z',
  },
  AircraftCarriers: {
    body: 'M2 16H38L32 24H9ZM23 11V6H32V11Z',
    brass: water + 'M1 12H39V15H1ZM26 2H28V6H26ZM3 6H5L7 8H11L9 5H12L16 8L20 9V10H4Z',
    ink: 'M25 7H30V9H25ZM9 18H31V20H9Z',
  },
  Submarines: {
    body: 'M2 11H4L8 16Q12 13 27 14C42 14 42 24 27 24Q13 25 8 21L4 25H2ZM14 12L17 7H24V12Z',
    brass: 'M19 3H25V5H21V8H19ZM11 27H30V29H11Z' + discs(9, 1.5, 30) + discs(5, 2, 34),
    ink: 'M12 17H25V19H12Z',
  },
  corvettes: {
    body: 'M4 17H24L37 14L31 24H9ZM12 15L15 9H21L25 15Z',
    brass: water + 'M16 4H18V9H16ZM27 11H34V13H27Z',
    ink: 'M16 11H21V13H16Z',
  },
  frigates: {
    body: 'M2 17H25L39 15L32 24H8ZM7 15V11H14L17 7H23L26 15Z',
    brass: water + 'M17 2H21V7H17ZM28 14V11H32L37 9V11L33 13V14Z',
    ink: 'M17 10H23V12H17Z',
  },
  destroyers: {
    body: 'M1 17H25L39 14L34 24H5ZM5 15V10H11L14 15ZM15 15L18 5H23L27 15Z',
    brass: water + 'M19 1H21V5H19ZM28 14V10H32L38 7V9L33 12V14ZM3 4H10V6H8V10H6V6H3Z',
    ink: 'M18 10H24V12H18ZM10 19H22V21H10Z',
  },
  cruisers: {
    body: 'M1 16H27L39 14L34 24H6ZM9 14V8H14L16 11H18V6H25L28 14Z',
    brass: water + 'M19 1H24V5H19ZM2 9H7V14H3ZM29 9H34L39 6V9L34 12H29Z',
    ink: 'M20 8H24V10H20ZM8 18H32V20H8Z',
  },
  patrol: {
    body: 'M4 17H19L37 13L29 23H9ZM11 15V9H19L24 14Z',
    brass: 'M1 25H16V27H1ZM20 26H34V28H20ZM13 4H15V9H13ZM26 14V10L34 8V10L29 12V14Z',
    ink: 'M14 12H18L20 14H14Z',
  },
  landing: {
    body: 'M2 15H31L36 10H38V24H6ZM5 13V7H14V13Z',
    brass: water + 'M17 13V9H20V6H25V8H31V10H27V13Z',
    ink: 'M8 9H12V11H8ZM32 16H35V22H32Z',
  },
  auxiliary: {
    body: 'M2 16H29L38 13L34 24H7ZM5 14V6H14V14ZM24 14V9H30V14Z',
    brass: water + 'M16 14V3H28V8H26V5H19V14Z',
    ink: 'M7 8H12V10H7ZM9 19H19V21H9Z',
  },
  replenishment: {
    body: 'M1 16H39L34 24H5ZM3 14V6H11V14ZM28 14V9H35V14Z',
    brass: water + 'M14 14V5H12V3H26V5H24V14H21V6H17V14Z',
    ink: 'M5 8H9V10H5ZM9 18H12V22H9ZM16 18H19V22H16ZM23 18H26V22H23Z',
  },
  sweepers: {
    body: 'M2 15H18L26 13L21 23H6ZM7 13V7H16L19 13ZM9 3H11V7H9Z',
    brass: water + discs(17, 4, 33) + 'M32 10H34V24H32ZM27 16H39V18H27Z',
    ink: 'M10 9H15V11H10Z',
  },
  coastalSubs: {
    body: 'M5 12L11 16Q17 14 26 15C38 16 38 24 26 24H12L5 26ZM16 15V8H22V15Z',
    brass: 'M9 27H30V29H9ZM18 4H24V6H20V9H18Z',
    ink: discs(19, 1.4, 17, 22, 27),
  },
  diesel: {
    body: 'M2 13L8 16L29 14C42 14 42 23 29 24H12L2 26ZM14 13V8H24V12Z',
    brass: water + 'M15 3H17V9H15ZM20 1H22V9H20Z',
    ink: 'M10 18H30V20H10Z',
  },
  nuclearAttack: {
    body: 'M1 11L9 16Q13 13 30 13C42 13 42 24 30 24Q13 24 9 21L1 26ZM19 12L23 5H28V12Z',
    brass: 'M7 27H33V29H7ZM1 6H14V8H1ZM4 10H17V12H4Z',
    ink: 'M22 16H34V18H22Z',
  },
  strategic: {
    body: 'M1 12L7 15L11 12H30C42 12 42 24 30 24H9L1 26ZM25 10V4H31V10Z',
    brass: water + 'M8 10V5L10 2L12 5V10ZM14 10V5L16 2L18 5V10ZM20 10V5L22 2L24 5V10Z',
    ink: 'M10 16H23V18H10Z',
  },
  LightCarrier: {
    body: 'M6 17H34L29 24H11ZM18 12V7H25V12Z',
    brass: water + 'M4 13H29L35 10L37 13L30 16H4ZM20 3H22V8H20Z',
  },
  MediumCarrier: {
    body: 'M4 16H36L31 24H8ZM21 11V5H29V11Z',
    brass: water + 'M2 12H38V15H2ZM5 7H8L10 9H16V11H5ZM24 2H26V6H24Z',
    ink: 'M10 18H22V20H10Z',
  },
  HeavyCarrier: {
    body: 'M1 15H39L33 24H7ZM25 10V4H33V10Z',
    brass: water + 'M1 11H39V14H1ZM1 5H4L6 7H11V9H2ZM13 5H16L18 7H23V9H14ZM27 1H30V5H27Z',
    ink: 'M7 17H15V20H7ZM18 17H26V20H18ZM29 17H34V20H29Z',
  },
  fpv: {
    body: 'M7 8L10 6L20 13L30 6L33 8L25 16L33 24L30 26L20 19L10 26L7 24L15 16Z',
    brass: discs(7, 5, 8, 32) + discs(25, 5, 8, 32) + discs(16, 5, 20),
    ink: discs(7, 2, 8, 32) + discs(25, 2, 8, 32) + discs(16, 2.5, 20),
  },
  attackDrones: {
    body: 'M20 2Q23 3 22 12L39 15V18L22 16V24H18V16L1 18V15L18 12Q17 3 20 2Z',
    brass: 'M11 22L20 26L29 22V26L20 30L11 26ZM8 12H11V21H8ZM29 12H32V21H29Z',
    ink: discs(8, 1.5, 20),
  },
}

export function isEquipmentSymbol(value: string): value is EquipmentSymbol {
  return Object.hasOwn(plates, value)
}

export function equipmentPlate(kind: EquipmentSymbol, model?: string | null) {
  if ((kind === 'Tanks' || kind === 'MainBattleTanks') && model && Object.hasOwn(tankModels, model)) {
    return tankModels[model]!
  }
  return plates[kind]
}
