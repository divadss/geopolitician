import type { CivilTerminal, HistoricalTransportSite, MilitaryMarker } from './api'

// Keep the full longitude range while reserving less of the opening view for polar ice.
export const worldFrame = { west: -179.999, east: 179.999, south: -70, north: 80, padding: 18 }

// Sum before ranking so the first badge to claim space represents the largest total.
export function armyBadges(markers: readonly MilitaryMarker[], scale: 'country' | 'region' | 'detail') {
  const groups = new Map<string, { anchor: MilitaryMarker; personnel: number }>()
  for (const item of markers) {
    if (item.national || item.approximateSite || item.personnel <= 0) continue
    if (scale !== 'country') {
      // Fleets at sea have their own markers.
      if (item.service === 'Summary' || (item.service === 'Navy' && item.territory.id.startsWith('sea-'))) continue
    }
    const key = scale === 'country' ? item.countryId : JSON.stringify([item.countryId, item.territory.id])
    const group = groups.get(key)
    // A server total already includes this country's regional rows.
    if (!group || item.service === 'Summary') {
      groups.set(key, { anchor: item, personnel: item.personnel })
    } else if (group.anchor.service !== 'Summary') {
      group.personnel += item.personnel
      if (item.personnel > group.anchor.personnel) group.anchor = item
    }
  }
  const ranked = [...groups.values()].map(({ anchor, personnel }) =>
    anchor.personnel === personnel ? anchor : { ...anchor, personnel })
    .sort((a, b) => b.personnel - a.personnel || a.countryId.localeCompare(b.countryId) ||
      a.territory.id.localeCompare(b.territory.id))
  if (scale !== 'region') return ranked
  const seen = new Set<string>()
  return ranked.filter(({ territory }) => {
    if (seen.has(territory.id)) return false
    seen.add(territory.id)
    return true
  })
}

// Keep ranks global so a small facility cannot replace a major one on a pan.
// Rank different units separately and use the best rank for multi-use ports.
function ranks<T extends { id: string }>(items: T[], measures: ((item: T) => number | null | undefined)[]) {
  const best = new Map<string, number>()
  for (const measure of measures) {
    const ordered = items.map(item => ({ id: item.id, amount: measure(item) ?? 0 }))
      .filter(row => row.amount > 0)
      .sort((a, b) => b.amount - a.amount || a.id.localeCompare(b.id))
    ordered.forEach(({ id }, index) => best.set(id, Math.min(index, best.get(id) ?? Infinity)))
  }
  return best
}

export function terminalRanks(items: CivilTerminal[]) {
  return ranks(items, [
    t => t.mode === 'airport' ? t.monthlyCapacity.passengers : 0,
    t => t.mode === 'port' ? t.monthlyCapacity.passengers : 0,
    t => t.monthlyCapacity.food,
    t => t.monthlyCapacity.energy,
  ])
}

export function siteRanks(items: HistoricalTransportSite[]) {
  return ranks(items, [
    s => s.traffic?.passengers,
    s => s.containerThroughput?.containerTeu,
    s => s.cargoThroughput?.cargoTonnes,
  ])
}

export function hubLimit(zoom: number) {
  return zoom < 1 ? 1 : zoom < 2 ? 3 : zoom < 3 ? 8 : zoom < 4 ? 24 : 64
}

export function activitySize(zoom: number) {
  return Math.max(14, Math.min(28, 12 + 2.5 * zoom))
}
