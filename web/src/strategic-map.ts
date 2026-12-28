import type { AtlasCountry, AtlasRegion, DepotReport, LogisticsDepot, LogisticsTransfer, StrategicSituation } from './api'
import { depotStatus, routineReport, warehouseVisible } from './logistics'
import { routePosition } from './map-routes'
import { overlaps, type Box, type Spot } from './front-layout'

type Atlas = ReadonlyMap<string, { country: AtlasCountry; region?: AtlasRegion }>
type Report = StrategicSituation['reports'][number]
type Loss = StrategicSituation['losses'][number]
type Store = NonNullable<StrategicSituation['stores']>[number]
export const storageZoom = 5
export type StrategicLocation = { kind: 'status' | 'loss' | 'report' | 'store' | 'depot' | 'warehouse'; id: string }
export type SituationPoint = {
  key: string; countryId: string; position: [number, number]; region?: AtlasRegion
  status?: StrategicSituation['countries'][number]; area?: StrategicSituation['areas'][number]
  reports: Report[]; losses: Loss[]; stores: Store[]; depots: DepotReport[]; warehouses: LogisticsDepot[]; links: LogisticsTransfer[]; sea: boolean
}

export function warheadReport(report: DepotReport) {
  return report.moved > 0 || report.disabled > 0 || report.blocked > 0
}

export function hasAmmunitionReports(data?: StrategicSituation | null) {
  return !!data?.losses.length || !!data?.depotReports?.some(r => !warheadReport(r) && !routineReport(r))
}

export function storeOnly(p: SituationPoint) {
  return p.stores.length > 0 && !hasReports(p)
}

export function hasReports(p: SituationPoint) {
  return !!(p.status || p.area || p.reports.length || p.losses.length || p.depots.length)
}

export function situationPoints(data: StrategicSituation, atlas: Atlas, nuclear: boolean, ammunition: boolean, logistics = false) {
  const anchors = new Map<string, SituationPoint>()
  function point(countryId: string, regionId?: string | null, sea?: Loss['atSea']) {
    const key = sea ? JSON.stringify([countryId, sea.from, sea.to, sea.progress]) : regionId ?? countryId
    const saved = anchors.get(key)
    if (saved) return saved
    const region = regionId ? atlas.get(regionId)?.region : undefined
    const centre = region ?? atlas.get(countryId)?.country
    let position: [number, number]
    if (sea) {
      const first = atlas.get(sea.from)?.region
      const last = atlas.get(sea.to)?.region
      if (!first || !last) return
      position = routePosition(first, last, sea.progress)
    } else {
      if (!centre || (regionId && !region)) return
      position = [centre.longitude, centre.latitude]
    }
    const created: SituationPoint = { key, countryId, position, region, reports: [], losses: [], stores: [], depots: [], warehouses: [], links: [], sea: !!sea }
    anchors.set(key, created)
    return created
  }
  if (nuclear) {
    for (const country of data.countries) {
      const entry = point(country.countryId)
      if (entry) entry.status = country
    }
    for (const area of data.areas) {
      const entry = point(area.countryId, area.regionId)
      if (entry) entry.area = area
    }
    for (const report of data.reports) {
      // A complete interception is reported at national scale. It has no impact site.
      if (!report.intercepted && !report.regionId) continue
      point(report.other, report.intercepted ? null : report.regionId)?.reports.push(report)
    }
  }
  if (ammunition) for (const loss of data.losses) {
    if (!loss.regionId && !loss.atSea) continue
    point(loss.countryId, loss.regionId, loss.atSea)?.losses.push(loss)
  }
  // A transfer is reported once at the departing depot. Never mistake its
  // destination for the site of a loss or show the other layer's inventory.
  for (const report of data.depotReports ?? []) {
    if (!report.regionId || routineReport(report) || !(warheadReport(report) ? nuclear : ammunition)) continue
    point(report.owner, report.regionId)?.depots.push(report)
  }
  for (const entry of anchors.values()) if (entry.depots.length > 1)
    entry.depots.sort((a, b) => b.on.localeCompare(a.on) || Number(!!a.destination) - Number(!!b.destination))
  // Storage is a fictional allocation to whole regions. Reuse an existing
  // regional anchor without replacing the country named in the incident.
  if (nuclear) for (const store of data.stores ?? []) {
    if (!store.regionId || !(store.available || store.sealed || store.destroyed || store.lastHit)) continue
    point(store.countryId, store.regionId)?.stores.push(store)
  }
  if (logistics) for (const depot of data.logistics?.depots ?? []) {
    if (!depot.regionId && depot.role !== 'National') continue
    const node = point(depot.owner, depot.role === 'National' ? undefined : depot.regionId)
    if (!node) continue
    node.warehouses.push(depot)
    if (node.warehouses.length > 1)
      node.warehouses.sort((a, b) => depotStatus[b.status].rank - depotStatus[a.status].rank || a.owner.localeCompare(b.owner))
  }
  if (logistics) for (const move of data.logistics?.transfers ?? []) {
    if (move.from) point(move.owner, move.from)?.links.push(move)
    if (move.to && move.to !== move.from) point(move.owner, move.to)?.links.push(move)
  }
  const rank = (p: SituationPoint) => p.warehouses[0] ? depotStatus[p.warehouses[0].status].rank : -1
  const priority = (p: SituationPoint) => p.reports.length ? 5 : p.area ? 4 : p.status?.inSession ? 3 :
    p.losses.length || p.depots.length || rank(p) >= 3 ? 2 : p.status?.alert ? 1 : p.status ? 0 : -1
  return [...anchors.values()].sort((a, b) => priority(b) - priority(a) || rank(b) - rank(a) || a.key.localeCompare(b.key))
}

export function locateReport(points: SituationPoint[], { kind, id }: StrategicLocation) {
  if (kind === 'status') return points.find(p => p.status?.countryId === id)
  if (kind === 'report') return points.find(p => p.area?.eventId === id || p.reports.some(r => r.eventId === id))
  if (kind === 'store') return points.find(p => p.region?.id === id && (p.stores.length || p.depots.some(warheadReport)))
  if (kind === 'depot') return points.find(p => p.depots.some(r => r.eventId === id))
  if (kind === 'warehouse') return points.find(p => p.key === id && (p.warehouses.length || p.links.length))
  // Several countries may have lost supplies in one region. Match the owner
  // of the cargo, independently of the current owner of the reporting area.
  let latest: Loss | undefined, target: SituationPoint | undefined
  for (const point of points) for (const loss of point.losses)
    if (loss.countryId === id && (!latest || loss.on > latest.on || loss.on === latest.on && loss.tons > latest.tons)) {
      latest = loss
      target = point
    }
  return target
}

const offsets = [[0, -29], [0, 29], [0, -43], [0, 43], [45, 0], [-45, 0], [42, -32], [-42, -32], [42, 32],
  [-42, 32], [0, -60], [0, 60], [85, 0], [-85, 0], [85, -33], [-85, -33], [85, 33], [-85, 33]] as const
export type SituationBadge = Box & {
  entry: SituationPoint; origin: Spot; compact: boolean; leader: boolean; order: number; storage: boolean
  depot?: LogisticsDepot
}
export type LabelCollision = (x: number, y: number, halfWidth: number, halfHeight: number) => boolean

// Avoid drawing a leader or a dot through another label, especially army
// strengths anchored at the same national centre. Check only the short
// segment between the edge of the badge and its anchor.
function clearLeader(origin: Spot, box: Box, blocked: Box[]) {
  const width = Math.max(0, Math.abs(box.x - origin.x) - box.width / 2)
  const height = Math.max(0, Math.abs(box.y - origin.y) - box.height / 2)
  const stem = { x: origin.x + Math.sign(box.x - origin.x) * width / 2,
    y: origin.y + Math.sign(box.y - origin.y) * height / 2, width, height }
  return !blocked.some(b => b !== box && overlaps(b, stem, 3))
}

// All badges have the same height. Index each obstacle by the horizontal
// strips in which a badge centre can collide, then check exact bounds.
const badgeHeight = 26
const gap = 4
const stripHeight = 32
function badgeRows(blocked: Box[], height: number) {
  const rows: Box[][] = []
  function add(box: Box) {
    const radius = (box.height + badgeHeight) / 2 + gap
    const end = Math.floor(Math.min(height, box.y + radius) / stripHeight)
    for (let i = Math.max(0, Math.floor((box.y - radius) / stripHeight)); i <= end; i++)
      (rows[i] ??= []).push(box)
  }
  for (const box of blocked) add(box)
  function occupied(box: Box) {
    const row = rows[Math.floor(box.y / stripHeight)]
    if (row) for (const other of row) if (overlaps(other, box, gap)) return true
    return false
  }
  return { add, occupied }
}

// Keep the reporting point fixed. When labels compete for space, move the
// label and draw a leader. The index remains available for crowded areas.
export function positionBadges(points: SituationPoint[], project: (p: [number, number]) => Spot,
  width: number, height: number, blocked: Box[], zoom: number, selection?: string, coversName?: LabelCollision) {
  const badges: SituationBadge[] = []
  const rows = badgeRows(blocked, height)
  const active = selection ? points.findIndex(p => p.key === selection) : -1
  for (let i = active < 0 ? 0 : -1; i < points.length; i++) {
    if (i === active) continue
    const order = i < 0 ? active : i
    const entry = points[order]!
    const storage = zoom >= storageZoom && entry.stores.length > 0
    const main = entry.warehouses[0]
    const depot = main && (i < 0 || warehouseVisible(main, zoom)) ? main : undefined
    const reports = hasReports(entry)
    const shipment = !storage && !reports && !depot && entry.links.length > 0 && zoom >= storageZoom
    if (!storage && !reports && !depot && !shipment) continue
    const origin = project(entry.position)
    if (origin.x < 0 || origin.y < 0 || origin.x > width || origin.y > height) continue
    const compact = reports ? zoom < 4 && !!(entry.losses.length || entry.depots.length) && !entry.area && !entry.reports.length :
      zoom < storageZoom
    // At a shared anchor, keep the warhead count beside its own icon so a
    // simultaneous loss in tonnes cannot be read as a warhead count.
    const simple = entry.status && !entry.reports.length
    const primary = !reports ? (storage || shipment ? 61 : 0) : compact ? 28 : simple ? 61 : storage ? 136 : 78
    const box: Box = { x: 0, y: 0, width: primary + (depot ? primary ? 24 : compact ? 27 : 84 : 0), height: badgeHeight }
    let place: Box | undefined
    for (const [dx, dy] of offsets) {
      box.x = Math.round(origin.x + dx)
      box.y = Math.round(origin.y + dy)
      if (box.x < box.width / 2 + 3 || box.x > width - box.width / 2 - 3 || box.y < 16 || box.y > height - 16 ||
        rows.occupied(box)) continue
      // Share the map's label index with the military overlay. In dense
      // city views fall back to the closest free slot before hiding a report.
      if (coversName?.(box.x, box.y, box.width / 2, box.height / 2)) {
        place ??= { ...box }
        continue
      }
      place = box
      break
    }
    if (place) {
      rows.add(place)
      badges.push({ ...place, origin, entry, compact, leader: false, order, storage, depot })
    }
    if (badges.length >= 100) break
  }
  for (const badge of badges)
    badge.leader = !coversName?.(badge.origin.x, badge.origin.y, 3, 3) &&
      clearLeader(badge.origin, badge, blocked) && clearLeader(badge.origin, badge, badges)
  return badges
}
