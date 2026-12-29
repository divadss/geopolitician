import type { AtlasCountry, AtlasRegion, Constitution, RegionalAdministration } from './api'

type State = Pick<Constitution['states'][number], 'id' | 'regions'>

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
