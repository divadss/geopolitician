import type { DeployedUnit, FrontDeployment, FrontFrame, FrontReview } from './api'

// Keep the geometry and the roster atomic during playback. Today's marker
// can have a different width, more lanes or no longer exist.
export function frontFrame(review: FrontReview, day: string, rows: FrontDeployment[]): FrontFrame | undefined {
  if (day < review.openedOn || day > review.through) return
  const deployment = rows.find(row => row.id === review.id && row.on === day)
  if (!deployment?.sectors.length || !deployment.left.units.length && !deployment.right.units.length) return
  const { id, status, on, phase, bearing, widthKm, intensity, sectors, left, right } = deployment
  const line = {
    on, phase, bearing, widthKm, intensity: Math.round(intensity * 100), hasPositions: true,
    lanes: sectors.map(s => (1 + s.a - s.b) / 2), hours: sectors.map(s => s.hours ?? 0),
    supplyA: Math.round(100 * left.delivery), supplyB: Math.round(100 * right.delivery), week: null, month: null,
  }
  const marker = { id, status, territory: review.region, count: 1, battles: [{ id, status, war: '', line }] }
  return { marker, deployment }
}

export type Flank = 'left' | 'right'
export type Spot = { x: number; y: number }
export type Box = Spot & { width: number; height: number }
export const counterSize = { width: 76, height: 42 }
export const symbolNames = { infantry: 'Infantry', artillery: 'Artillery', armour: 'Armour',
  mechanized: 'Mechanized infantry', aggregate: 'Combined strength' } as const
export const indicators = {
  fighting: 'Share in direct combat', readiness: 'Unit readiness', fatigue: 'Unit fatigue', supply: 'Supply coverage for this side',
} as const
export type Indicator = keyof typeof indicators

// Use an explicit abbreviation from the report when one is available.
const shortForce = (name: string) => name.match(/\(([A-Z][A-Z0-9.-]{1,6})\)$/)?.[1] ?? name

export function describeUnit(unit: DeployedUnit, side: Flank, report: FrontDeployment) {
  const { position: p } = unit
  let forward = 0, fighting = 0, trapped = 0, days = 0
  for (const [i, n] of p.strength.entries()) {
    const sector = report.sectors[p.first + i]
    if (!n || !sector) continue
    forward += n
    if (sector.hours) fighting += n
    const pocket = (side === 'left' ? sector.pocketA : sector.pocketB) ?? 0
    if (pocket) {
      days = Math.max(days, pocket)
      trapped += n
    }
  }
  const echelon = !forward ? 'In reserve' : forward * 2 < unit.present ? 'Second line' : 'Front line troops'
  const gear = unit.equipment ?? {}
  const armour = (gear.MainBattleTanks ?? 0) + (gear.LightTanks ?? 0)
  const carriers = (gear.InfantryFightingVehicles ?? 0) + (gear.ArmoredPersonnelCarriers ?? 0)
  const guns = (gear.TowedArtillery ?? 0) + (gear.SelfPropelledArtillery ?? 0) + (gear.RocketArtillery ?? 0)
  // Symbols describe the reported mix, without assigning an invented service
  // or arm to a force for which only a total is known.
  // A few support vehicles in a large infantry unit do not change its symbol.
  const substantial = (count: number) => count * 100 >= unit.present
  const symbol = !unit.formation ? 'aggregate' :
    guns > armour + carriers && substantial(guns) ? 'artillery' :
    armour > carriers && substantial(armour) ? 'armour' :
    unit.mobility === 'Mechanized' || substantial(carriers) ? 'mechanized' : 'infantry'
  const name = shortForce(report[side].name)
  const code = unit.country ? unit.country + ' ' + String(p.number ?? 1).padStart(2, '0') :
    name.length <= 8 ? name : side === 'left' ? 'Σ A' : 'Σ B'
  const id = JSON.stringify([report.id, side, unit.country, unit.formation])
  return { id, side, unit, code, forward, fighting, trapped, days, echelon, symbol, delivery: report[side].delivery } as const
}

export type UnitDescription = ReturnType<typeof describeUnit>

// Coalition totals belong to the formations actually present today. The
// political leader may have no troops on this front, or only part of them.
export function sideTotals(units: UnitDescription[], flank: Flank, name: (country: string | null) => string) {
  const actors = new Map<string | null, { name: string; present: number; forward: number; fighting: number }>()
  let present = 0, forward = 0, fighting = 0
  for (const row of units) {
    if (row.side !== flank) continue
    const id = row.unit.country ?? null
    const actor = actors.get(id) ?? { name: name(id), present: 0, forward: 0, fighting: 0 }
    actors.set(id, actor)
    actor.present += row.unit.present
    actor.forward += row.forward
    actor.fighting += row.fighting
    present += row.unit.present
    forward += row.forward
    fighting += row.fighting
  }
  const members = [...actors.values()]
  const label = members.map(actor => actor.name).join(' + ') || name(null)
  const codes = Array.from(actors.keys(), id => id ?? (actors.size === 1 ? shortForce(label) : 'Σ'))
  const compact = codes.length > 2 ? codes[0] + '+' + (codes.length - 1) : codes.join('+') || label
  return { label, compact, members, present, forward, fighting }
}
export type SideTotals = ReturnType<typeof sideTotals>

// A stack belongs to a single side. Average unit values by actual strength
// and leave missing information blank. Supplies belong to the side as a whole.
export function counterReading(members: UnitDescription[], indicator: Indicator) {
  if (indicator === 'supply') return members[0]?.delivery
  let total = 0, amount = 0
  for (const { unit, fighting } of members) {
    total += unit.present
    if (indicator === 'fighting') amount += fighting
    else if (indicator === 'fatigue') amount += unit.position.strain * unit.present
    else if (unit.readiness != null) amount += unit.readiness * unit.present
    else return
  }
  return total ? amount / total : undefined
}

export type Anchor = Spot & { id: string; side: Flank; battle: string; normal: Spot }
export type Counter<T extends Anchor> = Box & { members: T[] }

export function overlaps(a: Box, b: Box, gap = 4) {
  return Math.abs(a.x - b.x) < (a.width + b.width) / 2 + gap && Math.abs(a.y - b.y) < (a.height + b.height) / 2 + gap
}

// Anchor points never move to solve a label collision. Search first on the
// formation's own side of the front. At maximum density, stack only friendly
// counters of the same battle and retain every member for inspection.
export function placeCounters<T extends Anchor>(items: T[], width: number, height: number, blocked: Box[]) {
  const placed: Counter<T>[] = []
  const { width: w, height: h } = counterSize
  const keep = [...blocked, ...items.map(p => ({ x: p.x, y: p.y, width: 5, height: 5 }))]
  // Give each side a chance to place its first counter before filling in
  // friendly neighbours. A narrow viewport must not conceal the opposition.
  const leaders = new Set<string>()
  const priority: T[] = [], rest: T[] = []
  for (const item of items) {
    const key = item.battle + '/' + item.side
    if (leaders.has(key)) rest.push(item)
    else { leaders.add(key); priority.push(item) }
  }
  for (const item of [...priority, ...rest]) {
    const { x, y, normal: n } = item
    const angle = Math.atan2(n.y, n.x)
    const friendly = placed.filter(p => p.members[0]!.battle === item.battle && p.members[0]!.side === item.side)
    const free = (b: Box, obstacles: Box[]) => !placed.some(p => overlaps(p, b)) && !obstacles.some(p => overlaps(p, b))
    const find = (distance: number, respectAnchors: boolean) => {
      for (let ring = 0; ring < distance; ring++) {
        for (const turn of [0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6, -6, 7, -7, 8]) {
          const a = angle + turn * Math.PI / 8
          const px = x + Math.cos(a) * (w * .72 + 25 * ring)
          const py = y + Math.sin(a) * (h * .9 + 20 * ring)
          const box = { width: w, height: h, x: Math.round(px), y: Math.round(py) }
          if (px < w / 2 + 5 || px > width - w / 2 - 5 || py < h / 2 + 5 || py > height - h / 2 - 5) continue
          if (free(box, respectAnchors ? keep : blocked)) return box
        }
      }
    }
    let choice = find(5, true)
    if (!choice && friendly.length) {
      let nearest = friendly[0]!
      for (const candidate of friendly) {
        if (Math.hypot(candidate.x - x, candidate.y - y) < Math.hypot(nearest.x - x, nearest.y - y)) nearest = candidate
      }
      nearest.members.push(item)
      continue
    }
    choice ??= find(12, false)
    if (!choice) {
      // The radial search can miss a slot along a screen edge. Only do a
      // full search for an otherwise entirely unrepresented side.
      let nearest = Infinity
      for (let py = h / 2 + 5; py <= height - h / 2 - 5; py += 8) {
        for (let px = w / 2 + 5; px <= width - w / 2 - 5; px += 8) {
          const d = (px - x) ** 2 + (py - y) ** 2
          if (d >= nearest) continue
          const box = { width: w, height: h, x: px, y: py }
          if (free(box, blocked)) { choice = box; nearest = d }
        }
      }
    }
    if (choice) placed.push({ ...choice, members: [item] })
  }
  return placed
}
