import type { DeployedUnit, FrontDeployment, FrontFrame, FrontReview } from './api'

// Keep the geometry and the roster atomic during playback. Today's marker
// can have a different width, more lanes or no longer exist.
export function frontFrame(review: FrontReview, day: string, rows: FrontDeployment[]): FrontFrame | undefined {
  if (day < review.openedOn || day > review.through) return
  const deployment = rows.find(row => row.id === review.id && row.on === day)
  if (!deployment?.sectors.length || !deployment.left.units.length && !deployment.right.units.length) return
  const { id, status, on, phase, bearing, widthKm, intensity, sectors, left, right } = deployment
  const line = {
    countryA: deployment.countryA, countryB: deployment.countryB,
    on, phase, bearing, widthKm, intensity: Math.round(intensity * 100), hasPositions: true,
    lanes: sectors.map(s => (1 + s.a - s.b) / 2), hours: sectors.map(s => s.hours ?? 0),
    control: deployment.control, gaps: sectors.map(s => Math.max(0, 1 - s.a - s.b)),
    routeA: left.supplyRoute, routeB: right.supplyRoute,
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

const turns = [0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6, -6, 7, -7, 8]

// Anchor points never move to solve a label collision. Search first on the
// formation's own side of the front. At maximum density, stack only friendly
// counters of the same battle and retain every member for inspection.
export function placeCounters<T extends Anchor>(items: T[], width: number, height: number, blocked: Box[]) {
  const placed: Counter<T>[] = []
  if (!items.length) return placed
  const { width: w, height: h } = counterSize
  const left = w / 2 + 5, right = width - left, top = h / 2 + 5, bottom = height - top
  // In a dense view, reserve only grid cells entirely covered by the
  // exclusion rectangle of a placed counter. The border cells always
  // use the exact test, so rounding cannot change grouping or priority.
  const cell = 8, dx = w + 4, dy = h + 4
  const stride = Math.ceil(width / cell), rows = Math.ceil(height / cell)
  const busy = items.length >= 48 && stride > 0 && rows > 0 && stride * rows <= 262144
    ? new Uint8Array(stride * rows) : undefined
  function mark(mask: Uint8Array, x: number, y: number) {
    const a = Math.max(0, Math.floor((x - dx) / cell) + 1), b = Math.min(stride, Math.floor((x + dx) / cell))
    const start = Math.max(0, Math.floor((y - dy) / cell) + 1), end = Math.min(rows, Math.floor((y + dy) / cell))
    for (let i = start; i < end; i++) mask.fill(1, i * stride + a, i * stride + b)
  }
  // Test candidate centres directly. A crowded stack can reject dozens of
  // slots per member before one bounding box needs to be allocated.
  function free(x: number, y: number, respectAnchors: boolean) {
    if (busy && busy[Math.floor(y / cell) * stride + Math.floor(x / cell)]) return false
    for (const p of placed) if (Math.abs(x - p.x) < dx && Math.abs(y - p.y) < dy) return false
    for (const b of blocked)
      if (Math.abs(x - b.x) < (w + b.width) / 2 + 4 && Math.abs(y - b.y) < (h + b.height) / 2 + 4) return false
    if (respectAnchors) {
      for (const p of items)
        if (Math.abs(x - p.x) < (w + 5) / 2 + 4 && Math.abs(y - p.y) < (h + 5) / 2 + 4) return false
    }
    return true
  }
  // Give each side a chance to place its first counter before filling in
  // friendly neighbours. A narrow viewport must not conceal the opposition.
  const teams = new Map<string, Counter<T>[]>()
  const directions = new Map<number, Spot[]>()
  const priority: T[] = [], rest: T[] = []
  for (const item of items) {
    const key = item.battle + '/' + item.side
    if (teams.has(key)) rest.push(item)
    else { teams.set(key, []); priority.push(item) }
  }
  for (const item of [...priority, ...rest]) {
    const { x, y, normal: n } = item
    const angle = Math.atan2(n.y, n.x)
    const friendly = teams.get(item.battle + '/' + item.side)!
    const vectors = directions.get(angle) ?? []
    if (!vectors.length) directions.set(angle, vectors)
    const find = (distance: number, respectAnchors: boolean) => {
      for (let ring = 0; ring < distance; ring++) {
        for (let i = 0; i < turns.length; i++) {
          if (!vectors[i]) {
            const a = angle + turns[i]! * Math.PI / 8
            vectors[i] = { x: Math.cos(a), y: Math.sin(a) }
          }
          const v = vectors[i]!
          const px = x + v.x * (w * .72 + 25 * ring)
          const py = y + v.y * (h * .9 + 20 * ring)
          if (px < left || px > right || py < top || py > bottom) continue
          const cx = Math.round(px), cy = Math.round(py)
          if (free(cx, cy, respectAnchors)) return { width: w, height: h, x: cx, y: cy }
        }
      }
    }
    let choice = find(5, true)
    if (!choice && friendly.length) {
      let nearest = friendly[0]!
      let distance = Infinity
      for (const candidate of friendly) {
        const d = (candidate.x - x) ** 2 + (candidate.y - y) ** 2
        if (d < distance) { nearest = candidate; distance = d }
      }
      nearest.members.push(item)
      continue
    }
    choice ??= find(12, false)
    if (!choice) {
      // The radial search can miss a slot along a screen edge. Only do a
      // full search for an otherwise entirely unrepresented side.
      let nearest = Infinity
      for (let py = top; py <= bottom; py += 8) {
        for (let px = left; px <= right; px += 8) {
          const d = (px - x) ** 2 + (py - y) ** 2
          if (d >= nearest) continue
          if (free(px, py, false)) { choice = { width: w, height: h, x: px, y: py }; nearest = d }
        }
      }
    }
    if (choice) {
      const box = { ...choice, members: [item] }
      if (busy) mark(busy, box.x, box.y)
      placed.push(box)
      friendly.push(box)
    }
  }
  return placed
}
