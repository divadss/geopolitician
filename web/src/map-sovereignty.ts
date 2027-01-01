import type { AtlasCountry, AtlasRegion, Constitution, Country, RegionalAdministration, World } from './api'

type State = Pick<Constitution['states'][number], 'id' | 'regions'>

// A region stays in its original data sheet after a peace settlement.
// Follow the current title for the profile, the treasury for payments and
// all parties in control for the same exclusions as PlayerProtection.
export function territoryAuthority(world: Pick<World, 'date' | 'administration' | 'occupations' | 'contestedControl'>,
  players: ReadonlySet<string>, sheet: Pick<Country, 'id' | 'flag'>, region?: string) {
  const administration = region ? world.administration.find(a => a.regionId === region && a.effectiveOn <= world.date) : undefined
  const occupation = region ? world.occupations.find(a => a.regionId === region && a.since <= world.date) : undefined
  const sovereign = administration?.sovereign ?? sheet.id
  const treasury = administration?.accountingAuthority ?? sheet.id
  const original = players.has(sheet.id) || !!sheet.flag?.startsWith('civic-1-')
  const player = (id: string) => id === sheet.id ? original : players.has(id)
  const protectedArea = player(sovereign) || player(treasury) ||
    !!administration && player(administration.administrator) ||
    !!occupation && (player(occupation.sovereign) || player(occupation.controller)) ||
    !!region && world.contestedControl.some(c => c.regionId === region && c.since <= world.date && c.claimants.some(player))
  return {
    administration, occupation, sovereign, treasury, protectedArea,
    profile: player(sovereign) ? sovereign : undefined,
    predecessor: sovereign !== sheet.id && original ? sheet.id : undefined,
  }
}

export const mandateTitles = {
  International: 'UN administration',
  Interim: 'Interim self-government',
  Disputed: 'Disputed territory',
  Autonomy: 'Autonomy',
} as const

// A local ledger is not proof of sovereignty. A treaty overrides the title
// while an occupation changes military control only.
export function mandateView(world: Pick<World, 'date' | 'administration' | 'occupations' | 'constitution'>,
  sheet: Pick<Country, 'id' | 'mandate' | 'regions'>, selected?: string) {
  const mandate = sheet.mandate
  if (!mandate || world.constitution?.order?.governments.some(g => g.id === sheet.id && g.status === 'Dissolved')) return
  const areas = selected ? [selected] : sheet.regions.map(r => r.id)
  const controls = areas.flatMap(id => {
    const treaty = world.administration.find(a => a.regionId === id && a.effectiveOn <= world.date)
    if (treaty?.sovereign && treaty.sovereign !== sheet.id) return []
    const occupant = world.occupations.find(o => o.regionId === id && o.since <= world.date)
    const zone = world.constitution?.order?.zones.find(z => z.region === id && z.since <= world.date && z.share > 0)
    const military = occupant?.controller ?? zone?.controller
    return [{
      civil: treaty?.administrator ?? zone?.civilAuthority ?? mandate.civil,
      military: military && zone && zone.share < 1 && !occupant ? [mandate.military, military] : [military ?? mandate.military],
    }]
  })
  if (!controls.length && areas.length) return
  return {
    title: mandateTitles[mandate.kind],
    sovereign: mandate.sovereign,
    civil: [...new Set(controls.length ? controls.map(c => c.civil) : [mandate.civil])],
    military: [...new Set(controls.length ? controls.flatMap(c => c.military) : [mandate.military])],
  }
}

// Project legal titles only. Administration and occupation may change without
// a cession. Group the incoming regions once for the whole atlas directory.
export function atlasTransfers(opening: AtlasCountry[], states: State[],
  transfers: Pick<RegionalAdministration, 'regionId' | 'sovereign'>[]) {
  const owners = new Map(states.flatMap(s => s.regions.map(r => [r, s.id] as const)))
  for (const item of transfers) if (item.sovereign) owners.set(item.regionId, item.sovereign)
  const incoming = new Map<string, AtlasRegion[]>()
  const affected = new Set<string>()
  for (const country of opening) for (const area of country.regions) {
    const owner = owners.get(area.id)
    if (!owner || owner === country.id) continue
    affected.add(country.id)
    const areas = incoming.get(owner)
    if (areas) areas.push(area)
    else incoming.set(owner, [area])
  }
  function regions(country: AtlasCountry) {
    const retained = affected.has(country.id)
      ? country.regions.filter(r => (owners.get(r.id) ?? country.id) === country.id)
      : country.regions
    const gained = incoming.get(country.id)
    return gained ? retained.concat(gained) : retained
  }
  function anchor(state: State) {
    const owned = incoming.get(state.id)
    return owned?.find(r => r.id === state.regions[0]) ?? owned?.[0]
  }
  return { regions, anchor }
}
