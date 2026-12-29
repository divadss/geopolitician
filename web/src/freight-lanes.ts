import type { FreightLane, FreightView } from './api'
import type { FreightFilter } from './freight-summary'

export type DisplayLane = FreightLane & { direct?: boolean; slowed?: boolean }

export function neighbors(report: FreightView): DisplayLane[] {
  return report.direct.deliveries.map(({ seller, buyer, valueUsd }) => ({
    from: seller, to: buyer, seller, buyer, via: [], traffic: 'industry', direct: true,
    sent: valueUsd, arrived: valueUsd, afloat: 0,
  }))
}

export const laneId = (l: DisplayLane) => [l.direct ? 'direct' : l.traffic, l.from, l.to, l.seller, l.buyer, ...l.via].join('|')
export const delayed = (l: DisplayLane) => !!(l.held || l.waiting || l.slowed)
export const volume = (l: FreightLane) => Math.max(l.sent, l.arrived, l.afloat) + (l.held ?? 0)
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
    add(group.find(l => l.waiting || l.held))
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
