import type { FreightLane, FreightView, OverlandJourney, PipeKind, PipelineDelivery, RegionalFoodDelivery } from './api'
import type { FreightFilter } from './freight-summary'

export function isPipeline(kind: FreightFilter): kind is PipeKind {
  return kind === 'gasLine' || kind === 'oilLine'
}

export type DisplayLane = FreightLane & { direct?: boolean; slowed?: boolean; pipe?: PipelineDelivery; journey?: OverlandJourney; regional?: RegionalFoodDelivery }

export function stressed(lane: DisplayLane) {
  return !!lane.pipe?.busySections.length
}

// Merge shared sections in each direction. The selected delivery keeps
// its own line and hit target even if a larger sale uses the same pipe.
export function pipeSections(lanes: DisplayLane[], selected: string) {
  const sections = new Map<string, { from: string; to: string; id: string; amount: number; busy: boolean }>()
  for (const lane of lanes) {
    if (!lane.pipe) continue
    const id = laneId(lane)
    const stops = [lane.seller, ...lane.via, lane.buyer]
    for (let i = 1; i < stops.length; i++) {
      const from = stops[i - 1]!, to = stops[i]!
      const key = from + '|' + to + (id === selected ? '|active' : '')
      const shared = sections.get(key)
      if (shared) shared.amount += lane.pipe.volume
      else sections.set(key, { from, to, id, amount: lane.pipe.volume, busy: lane.pipe.busySections.includes(i - 1) })
    }
  }
  return [...sections.values()].sort((a, b) => b.amount - a.amount)
}

export function neighbors(report: FreightView, mode: FreightFilter = 'direct'): DisplayLane[] {
  if (mode === 'foodLand') return (report.foodLand?.deliveries ?? []).map(regional => ({
    from: regional.from, to: regional.to, seller: regional.seller, buyer: regional.buyer, via: [],
    traffic: 'food', direct: true, regional, sent: 0, arrived: 0, afloat: 0,
  }))
  if (isPipeline(mode)) return (report.pipelines?.[mode]?.deliveries ?? []).map(pipe => ({
    from: pipe.seller, to: pipe.buyer, seller: pipe.seller, buyer: pipe.buyer, via: pipe.via,
    traffic: mode === 'oilLine' ? 'oil' : 'lng', direct: true, pipe,
    sent: pipe.valueUsd, arrived: pipe.valueUsd, afloat: 0,
  }))
  return report.direct.deliveries.map(({ seller, buyer, valueUsd, via, journey }) => ({
    from: seller, to: buyer, seller, buyer, via: via ? [via] : [], journey, traffic: 'industry', direct: true,
    sent: valueUsd, arrived: valueUsd, afloat: 0,
  }))
}

export function laneId(l: DisplayLane) {
  const id = [l.pipe ? 'pipe-' + l.traffic : l.regional ? 'foodLand' : l.direct ? 'direct' : l.traffic, l.from, l.to, l.seller, l.buyer, ...l.via].join('|')
  return l.turn ? id + '|' + [l.turn.passed, l.turn.longitude, l.turn.latitude].join(',') : id
}
export const delayed = (l: DisplayLane) => !!(l.held || l.waiting || l.slowed)
export const volume = (l: DisplayLane) => l.regional?.units ?? l.pipe?.volume ?? Math.max(l.sent, l.arrived, l.afloat) + (l.held ?? 0)
export function ranked(lanes: DisplayLane[], kind: FreightFilter, alerts: boolean): DisplayLane[] {
  return lanes.filter(l => (kind === 'all' || l.traffic === kind) && (!alerts || delayed(l) || l.diverted))
    .sort((a, b) => volume(b) - volume(a))
}

// Keep a mix of ordinary deliveries and disruptions at low zoom. Give
// regional traffic priority once the camera settles. Avoid drawing several
// cargoes on the same line, leaving all of them available in the route list.
export function sampleLanes(rows: DisplayLane[], limit: number, nearby?: (lane: DisplayLane) => boolean) {
  const local = nearby ? rows.filter(nearby) : []
  const result: DisplayLane[] = []
  const seen = new Set<string>()
  function add(lane?: DisplayLane) {
    if (!lane || result.length >= limit) return
    const key = lane.direct ? laneId(lane) : lane.from < lane.to
      ? [lane.from, lane.to, ...lane.via].join('|')
      : [lane.to, lane.from, ...[...lane.via].reverse()].join('|')
    if (seen.has(key)) return
    seen.add(key)
    result.push(lane)
  }
  function include(group: DisplayLane[], size: number) {
    if (!group.length) return
    add(group[0])
    add(group.find(l => l.waiting || l.held || stressed(l)))
    add(group.find(l => l.diverted))
    const types = new Set<string>()
    for (const lane of group) {
      if (types.has(lane.traffic)) continue
      add(lane)
      types.add(lane.traffic)
    }
    const regular = group.filter(l => !l.diverted && !delayed(l))
    for (const lane of regular.slice(0, Math.ceil(size / 3))) add(lane)
    for (const lane of group) {
      if (result.length >= size) break
      add(lane)
    }
  }
  include(local, Math.ceil(limit * .7))
  include(rows, limit)
  return result.sort((a, b) => volume(b) - volume(a))
}
