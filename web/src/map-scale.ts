import type { CivilTerminal, HistoricalTransportSite } from './api'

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
