import type { AtlasRegion, DepotReport, LogisticsDepot, LogisticsTransfer } from './api'
import type { Spot } from './front-layout'
import { routePosition } from './map-routes'

// The map, its key and the accessible index use the same symbols. Ranks
// resolve crowded areas and depots held by several forces in one region.
export const depotStatus = {
  Operational: { rank: 0, label: 'Operational', color: '#13735b', path: 'M2 17V7l8-5 8 5v10ZM6 17V9h8v8M6 13h8' },
  Shortage: { rank: 1, label: 'Shortage', color: '#f5cb40', path: 'M2 10a8 8 0 1 1 16 0 8 8 0 1 1-16 0M6 10h8' },
  Threatened: { rank: 4, label: 'Threatened', color: '#d95805', path: 'M10 2 1 18h18ZM10 7v4m0 3v.4' },
  Evacuating: { rank: 5, label: 'Evacuating', color: '#185caa', path: 'M3 4l6 6-6 6M10 4l6 6-6 6' },
  CutOff: { rank: 6, label: 'Cut off', color: '#b41c2b', path: 'M2 10a8 8 0 1 1 16 0 8 8 0 1 1-16 0M4 16 16 4' },
  Occupied: { rank: 3, label: 'Occupied depot', color: '#a41530', path: 'M4 18V2M4 3c5-3 8 3 14 0v8c-6 3-9-3-14 0' },
  Ruined: { rank: 2, label: 'Ruined', color: '#58626c', path: 'M2 17V6l6-3 1 5 4-5 5 3v11ZM6 11l8 6m-8 0 8-6' },
} as const
export const depotRoles = { National: 'National reserve', Regional: 'Regional depot', Field: 'Field depot' } as const
export const transitStates = { Moving: 'In transit', Waiting: 'Awaiting passage', Diverted: 'Diverted', Returning: 'Returning' } as const
const stages = {
  Evacuation: 'Evacuation started', Overrun: 'Depot overrun', Delivered: 'Delivered', Diverted: 'Diverted',
  Returned: 'Shipment returned', Released: 'Cleared for use', Recovered: 'Stock recovered', Expired: 'Obsolete stock retired',
  Supply: 'Resupply dispatched', Supplied: 'Resupply received', Waiting: 'Awaiting passage',
} as const
export function depotStage(event: DepotReport) {
  return event.stage ? stages[event.stage] : event.destination ? 'Depot evacuation' : 'Depot overrun'
}
export function depotDispatch(event: DepotReport) {
  return event.stage == null || event.stage === 'Evacuation' || event.stage === 'Supply'
}
export function routineReport(event: DepotReport) {
  return event.stage === 'Supply' || event.stage === 'Supplied' || event.stage === 'Expired'
}
export function shipmentLabel(event: DepotReport) {
  if (!event.stage) return 'Ammunition evacuated'
  return event.stage === 'Evacuation' ? 'Sent for evacuation' : depotStage(event)
}

export function depotFields(event: DepotReport) {
  return [
    [shipmentLabel(event), event.evacuated],
    ['Sent for inspection', event.pending],
    [event.stage === 'Released' ? 'Cleared for use' : 'Captured ammunition', event.captured],
    [event.stage === 'Expired' ? 'Obsolete stock retired' : 'Destroyed by defenders', event.destroyed],
    ['Abandoned', event.abandoned], ['Stock recovered', event.recovered],
  ] as const
}

export function warehouseVisible(depot: LogisticsDepot, zoom: number) {
  return zoom >= 5 || depot.role === 'National' || depotStatus[depot.status].rank >= 3 ||
    zoom >= 3.5 && (depot.role !== 'Field' || depot.status !== 'Operational')
}

type Route = { transfer: LogisticsTransfer; from: Spot; to: Spot; at: Spot; angle: number }
export const transferZoom = 5
// One arrow per direction. Group once per snapshot rather than projecting
// dozens of overlapping shipments at every frame while panning the map.
export function leadingTransfers(transfers: LogisticsTransfer[], selected?: string) {
  const chosen = new Map<string, LogisticsTransfer>()
  const rank = (t: LogisticsTransfer) => (t.id === selected ? 8 : 0) + (t.kind === 'Evacuation' ? 4 : 0) +
    (t.status === 'Waiting' ? 0 : 2) + t.progress
  for (const t of transfers) {
    if (!t.from || !t.to || t.from === t.to || !(t.progress >= 0 && t.progress <= 1)) continue
    const key = t.from + '\0' + t.to
    const prior = chosen.get(key)
    if (!prior || rank(t) > rank(prior)) chosen.set(key, t)
  }
  return [...chosen.values()].sort((a, b) => rank(b) - rank(a))
}
export function transferRoutes(transfers: LogisticsTransfer[], atlas: ReadonlyMap<string, { region?: AtlasRegion }>,
  project: (coordinates: [number, number]) => Spot, centre: number, width: number, height: number, selected?: string) {
  const routes: Route[] = []
  for (const transfer of transfers) {
    // National balances have no physical anchor. A missing endpoint must
    // never turn into a shipment departing the capital.
    const from = atlas.get(transfer.from)?.region
    const to = atlas.get(transfer.to)?.region
    if (!from || !to || from === to || !(transfer.progress >= 0 && transfer.progress <= 1)) continue
    const [lon] = routePosition(from, to, .5)
    const shift = 360 * Math.round((centre - lon) / 360)
    function spot(position: [number, number]) {
      return project([position[0] + shift, position[1]])
    }
    const a = spot(routePosition(from, to, 0)), b = spot(routePosition(from, to, 1))
    if (Math.max(a.x, b.x) < 0 || Math.min(a.x, b.x) > width ||
        Math.max(a.y, b.y) < 0 || Math.min(a.y, b.y) > height || Math.hypot(b.x - a.x, b.y - a.y) < 20) continue
    // A small right-hand offset separates simultaneous opposite flows.
    const radians = Math.atan2(b.y - a.y, b.x - a.x)
    const offset = (p: Spot) => ({ x: p.x - 6 * Math.sin(radians), y: p.y + 6 * Math.cos(radians) })
    const route = { transfer, from: offset(a), to: offset(b), at: offset(spot(routePosition(from, to, transfer.progress))),
      angle: radians * 180 / Math.PI }
    if (selected && (transfer.from === selected || transfer.to === selected)) routes.unshift(route)
    else if (routes.length < 48) routes.push(route)
  }
  return routes.slice(0, 48)
}
