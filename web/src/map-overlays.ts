import type { FeatureCollection, Geometry, Position } from 'geojson'
import type { BattleMarker, ContactView, FieldPoint, Journey, MilitaryMarker, RouteEndpoint } from './api'
import { frontSurface } from './front-surface.ts'

type Coordinate = { x: number; y: number }
type Group = Coordinate & { members: MilitaryMarker[] }

// Keep the anchor of the largest formation. An average may put the badge
// offshore or on the other side of a border. Do not mix totals and units.
export function groupArmies(rows: MilitaryMarker[], project: (row: MilitaryMarker) => Coordinate, distance: number) {
  const groups: Group[] = []
  for (const row of rows) {
    const { x, y } = project(row)
    const group = groups.find(p => Math.abs(p.x - x) <= distance && Math.abs(p.y - y) <= distance * .7)
    if (group) group.members.push(row)
    else groups.push({ x, y, members: [row] })
  }
  return groups
}

export function intensity(volume: number, highest: number) {
  if (!(volume > 0) || !(highest > 0)) return 0
  return Math.sqrt(Math.min(1, volume / highest))
}

// Use actual shared segments in the visible vector tiles. A coastline,
// tile cut or boundary between two holdings of one side is not a front.
type Zone = { regionId: string; sovereign: string; controller: string }
export type Shape = {
  properties: { id?: string }; geometry: Geometry; water?: Position[][][]
  border?: (id: string, depth: number, widthKm: number) => ((p: FieldPoint) => LngLat | undefined) | undefined
}
export type MapExtent = { west: number; east: number; south: number; north: number }
export function contactLines(areas: Shape[], zones: Zone[], owner: (id: string) => string | undefined): FeatureCollection {
  const held = new Map(zones.map(z => [z.regionId, z]))
  const borders = new Map<string, { zone: Zone; line: Position[] }>()
  const lines: Position[][] = []
  function scan(area: Shape, add: boolean) {
    const id = area.properties.id
    if (!id) return
    const zone = held.get(id)
    if (add && !zone) return
    const ruler = zone?.controller ?? owner(id)
    if (!ruler) return
    const geometry = area.geometry
    const rings = geometry.type === 'Polygon' ? geometry.coordinates :
      geometry.type === 'MultiPolygon' ? geometry.coordinates.flat() : []
    for (const ring of rings) {
      let a = ''
      for (let i = 0; i < ring.length; i++) {
        const p = ring[i]!
        const b = Math.round(p[0]! * 1e6) + ',' + Math.round(p[1]! * 1e6)
        if (a && a !== b) {
          const key = a < b ? a + '/' + b : b + '/' + a
          if (add && zone) borders.set(key, { zone, line: [ring[i - 1]!, p] })
          else {
            const edge = borders.get(key)
            if (edge && edge.zone.regionId !== id && edge.zone.sovereign === ruler && edge.zone.controller !== ruler) {
              lines.push(edge.line)
              borders.delete(key)
            }
          }
        }
        a = b
      }
    }
  }
  for (const area of areas) scan(area, true)
  if (borders.size) for (const area of areas) scan(area, false)
  return { type: 'FeatureCollection', features: lines.length
    ? [{ type: 'Feature', properties: {}, geometry: { type: 'MultiLineString', coordinates: lines } }] : [] }
}

// Keep the reference frame independent of the visible tile cuts. Bearings
// follow the simulation (east = 0, positive towards north).
export type FrontLayer = 'current' | 'week' | 'month' | 'quarter' | 'intensity' | 'operations' | 'supply' | 'civil'
export type LngLat = [number, number]
export const unitZoom = 7

export function frontAxis(territory: Pick<RouteEndpoint, 'longitude' | 'latitude'>,
  line: Pick<ContactView, 'bearing' | 'widthKm'>) {
  const { longitude, latitude } = territory
  const angle = line.bearing * Math.PI / 180, c = Math.cos(angle), s = Math.sin(angle)
  const scale = 111 * Math.max(.05, Math.cos(latitude * Math.PI / 180))
  return (depth: number, along: number): LngLat => {
    const x = (depth - .5) * line.widthKm, y = (along - .5) * line.widthKm
    return [longitude + (c * x - s * y) / scale, latitude + (s * x + c * y) / 111]
  }
}

export function polygons(geometry: Geometry): Position[][][] {
  return geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.type === 'MultiPolygon' ? geometry.coordinates : []
}

function polygonBounds(rings: Position[][]) {
  let west = Infinity, south = Infinity, east = -Infinity, north = -Infinity
  for (const point of rings[0] ?? []) {
    west = Math.min(west, point[0]!)
    east = Math.max(east, point[0]!)
    south = Math.min(south, point[1]!)
    north = Math.max(north, point[1]!)
  }
  return { rings, west, south, east, north }
}

// A narrow front can meet the far edge of a long region. Use the actual
// region extents when available, keeping islands and world copies separate.
const extents = new WeakMap<Shape, MapExtent[]>()
export function regionInView(area: Shape, view: MapExtent) {
  let boxes = extents.get(area)
  if (!boxes) {
    boxes = polygons(area.geometry).map(polygonBounds)
    if (area.water) extents.set(area, boxes)
  }
  return boxes.some(box => {
    if (view.south > box.north || view.north < box.south) return false
    const shift = 360 * Math.round((view.west + view.east - box.west - box.east) / 720)
    return box.west + shift <= view.east && box.east + shift >= view.west
  })
}

function wrap(rings: Position[][], centre: number) {
  return rings.map(ring => ring.map(([x, y]) => [x! + 360 * Math.round((centre - x!) / 360), y!]))
}

export function lakeIndex(lakes: Shape[]) {
  return lakes.flatMap(row => polygons(row.geometry).map(rings => {
    const box = polygonBounds(rings)
    if (box.east - box.west <= 180) return box
    // A lake straddling 180° must have a narrow box before the spatial
    // filter, including when its island and its shore use different wraps.
    return polygonBounds(wrap(rings, 180))
  }))
}

// Work on one copy of the world, including islands inside lake polygons.
// Keep the full outline and its holes together when shifting across 180°.
export function frontRegion(region: Shape, longitude: number, lakes: ReturnType<typeof lakeIndex>, regions?: ReadonlyMap<string, Shape>): Shape {
  const land = polygons(region.geometry).map(poly => polygonBounds(wrap(poly, longitude)))
  const geometry: Geometry = { type: 'MultiPolygon', coordinates: land.map(p => p.rings) }
  const nearby: Position[][][] = []
  for (const lake of lakes) {
    const shift = 360 * Math.round((longitude - (lake.west + lake.east) / 2) / 360)
    if (land.some(p => p.west <= lake.east + shift && lake.west + shift <= p.east &&
        p.south <= lake.north && lake.south <= p.north))
      nearby.push(shift ? wrap(lake.rings, longitude) : lake.rings)
  }
  const area: Shape = { properties: region.properties, geometry, water: nearby }
  if (regions) area.border = (id, depth, width) => {
    const neighbour = regions.get(id)
    if (neighbour && neighbour !== region) return borderPlacement(area, neighbour, longitude, depth, width)
  }
  extents.set(area, land)
  return area
}

type Interval = [number, number]
function intervals(polygon: Position[][], a: LngLat, b: LngLat) {
  const dx = b[0] - a[0], dy = b[1] - a[1]
  const cuts: number[] = []
  for (const ring of polygon) {
    for (let j = 1; j < ring.length; j++) {
      const p = ring[j - 1]!, q = ring[j]!
      const px = p[0]! - a[0], py = p[1]! - a[1], qx = q[0]! - a[0], qy = q[1]! - a[1]
      const u = dx * py - dy * px, v = dx * qy - dy * qx
      if ((u > 0) !== (v > 0)) cuts.push((px * qy - py * qx) / (v - u))
    }
  }
  cuts.sort((x, y) => x - y)
  const ranges: Interval[] = []
  for (let i = 1; i < cuts.length; i += 2) {
    if (cuts[i]! > cuts[i - 1]!) ranges.push([cuts[i - 1]!, cuts[i]!])
  }
  return ranges
}

// All rings of a polygon use even/odd parity. Lakes may also be separate
// features, so subtract them from the land intervals, including nested holes.
function landIntervals(area: Shape, a: LngLat, b: LngLat) {
  let spans = polygons(area.geometry).flatMap(poly => intervals(poly, a, b))
  for (const lake of area.water ?? []) {
    if (!spans.length) break
    for (const [from, to] of intervals(lake, a, b)) {
      const next: Interval[] = []
      for (const [lo, hi] of spans) {
        if (hi <= from || lo >= to) next.push([lo, hi])
        else {
          if (lo < from) next.push([lo, from])
          if (hi > to) next.push([to, hi])
        }
      }
      spans = next
    }
  }
  return spans
}
const between = (a: LngLat, b: LngLat, t: number): LngLat => [a[0] + t * (b[0] - a[0]), a[1] + t * (b[1] - a[1])]

// A force pushed to the edge of a region still has a land approach.
// Spread its sectors by distance along the shared border. Measure setbacks
// perpendicular to that border, stopping at the first shore or hole.
function borderPlacement(area: Shape, neighbour: Shape, longitude: number, depth: number, widthKm: number) {
  const key = (a: Position, b: Position) => [a.join(','), b.join(',')].sort().join('/')
  const edges = new Set<string>()
  for (const poly of polygons(neighbour.geometry)) for (const ring of wrap(poly, longitude))
    for (let i = 1; i < ring.length; i++) edges.add(key(ring[i - 1]!, ring[i]!))
  const shared: { a: LngLat; b: LngLat; length: number; scale: number }[] = []
  let total = 0
  for (const poly of polygons(area.geometry)) for (const ring of poly) {
    for (let i = 1; i < ring.length; i++) {
      const a = ring[i - 1]! as LngLat, b = ring[i]! as LngLat
      if (!edges.has(key(a, b))) continue
      const scale = 111 * Math.max(.05, Math.cos((a[1] + b[1]) * Math.PI / 360))
      const length = Math.hypot((b[0] - a[0]) * scale, (b[1] - a[1]) * 111)
      if (!length) continue
      shared.push({ a, b, length, scale })
      total += length
    }
  }
  if (!total) return
  const width = Math.min(total, widthKm)
  return (p: FieldPoint): LngLat | undefined => {
    let offset = total / 2 + (p.along - .5) * width
    for (const { a, b, length, scale } of shared) {
      if (offset > length + 1e-8) { offset -= length; continue }
      const start = between(a, b, Math.min(1 - 1e-6, Math.max(1e-6, offset / length)))
      const dx = (a[1] - b[1]) * 111 / scale * widthKm / length
      const dy = (b[0] - a[0]) * scale / 111 * widthKm / length
      for (const direction of [1, -1]) {
        const end: LngLat = [start[0] + direction * dx, start[1] + direction * dy]
        const span = landIntervals(area, start, end).find(([lo, hi]) => lo <= 1e-8 && hi > 1e-8)
        if (span) return between(start, end, Math.min(1, span[1]) * Math.abs(depth - p.depth))
      }
    }
  }
}

export function clipFront(area: Shape, a: LngLat, b: LngLat) {
  const segments: [LngLat, LngLat][] = []
  for (const [lo, hi] of landIntervals(area, a, b)) {
    const start = Math.max(0, lo), end = Math.min(1, hi)
    if (end > start) segments.push([between(a, b, start), between(a, b, end)])
  }
  return segments
}

// A rectangular simulation front may extend into a lake or beyond a narrow
// border. Stay on the same cross-section if possible. Use a nearby land slice
// when it misses the region entirely, never the centre of a clipped map tile.
export function onLand(area: Shape, point: ReturnType<typeof frontAxis>, location: FieldPoint): LngLat | undefined {
  const { along, depth } = location
  let best: LngLat | undefined
  let distance = Infinity
  function scan(y: number) {
    const a = point(0, y), b = point(1, y)
    for (const [lo, hi] of landIntervals(area, a, b)) {
      const margin = Math.min(.003, (hi - lo) / 4)
      const x = Math.max(lo + margin, Math.min(hi - margin, depth))
      const d = Math.hypot(x - depth, y - along)
      if (d < distance) {
        best = between(a, b, x)
        distance = d
      }
    }
  }
  scan(along)
  if (!best) {
    for (let i = 1; i <= 40 && i / 40 < distance; i++) {
      scan(along - i / 40)
      scan(along + i / 40)
    }
  }
  // An island can be narrower than the sampling interval. Project its
  // outer ring onto the along axis and try an interior slice of that
  // particular island. The usual holes and lake exclusions still apply.
  if (!best) {
    const origin = point(0, 0), end = point(1, 0)
    const offset = (p: Position) => (end[0] - origin[0]) * (p[1]! - origin[1]) -
      (end[1] - origin[1]) * (p[0]! - origin[0])
    const scale = offset(point(0, 1))
    if (!scale) return
    for (const [outer] of polygons(area.geometry)) {
      let low = Infinity, high = -Infinity
      for (const p of outer ?? []) {
        const at = offset(p) / scale
        low = Math.min(low, at)
        high = Math.max(high, at)
      }
      if (high > low) scan((low + high) / 2)
    }
  }
  return best
}

export function atRegionEdge(lanes: number[]) {
  return lanes.length > 0 && (lanes.every(v => v === 0) || lanes.every(v => v === 1))
}

// A marching formation has a battle assignment, but no lane until it deploys.
// Aim the final leg at the nearest sector pin on that battle's current line.
export function deploymentEnd(item: Journey, marker?: BattleMarker, area?: Shape) {
  if (!item.battleId || item.purpose !== 'Deployment' || item.branch !== 'Land' ||
      !marker || marker.territory.id !== item.destination.id || item.path.at(-1)?.id !== item.destination.id) return
  const approach = item.path.at(-2)
  const line = marker.battles.find(b => b.id === item.battleId)?.line
  if (!approach || !line?.lanes.length) return
  const point = frontAxis(marker.territory, line)
  const surface = area && frontSurface(area, point, line)
  const scale = Math.cos(approach.latitude * Math.PI / 180)
  let best = Infinity, target: RouteEndpoint | undefined
  for (const [i, depth] of line.lanes.entries()) {
    const along = (i + .5) / line.lanes.length
    const pin = area ? surface?.at({ depth, along }) ?? onLand(area, point, { depth, along }) : point(depth, along)
    if (!pin) continue
    const longitude = Math.abs(pin[0]) <= 180 ? pin[0] : ((pin[0] + 540) % 360) - 180
    const dx = (longitude - approach.longitude + 540) % 360 - 180
    const distance = (dx * scale) ** 2 + (pin[1] - approach.latitude) ** 2
    if (distance < best) {
      best = distance
      target = { ...item.destination, longitude, latitude: pin[1] }
    }
  }
  return target
}

export function sectorLines(areas: Shape[], battles: BattleMarker[], layer: FrontLayer = 'current'): FeatureCollection {
  const regions = new Map(battles.map(b => [b.territory.id, b]))
  const features: FeatureCollection['features'] = []
  for (const shape of areas) {
    const battle = regions.get(shape.properties.id ?? '')
    if (!battle) continue
    if ((layer === 'intensity' || layer === 'supply') && polygons(shape.geometry).length) {
      const levels = battle.battles.flatMap(({ line }) => !line ? [] :
        layer === 'intensity' ? [line.intensity] :
          [100 - Math.min(line.supplyA, line.supplyB), line.loadA ?? 0, line.loadB ?? 0])
      if (levels.length) features.push({ type: 'Feature', properties: { heat: Math.max(...levels) }, geometry: shape.geometry })
    }
    if (layer === 'civil' && polygons(shape.geometry).length) {
      const exposure = Math.max(0, ...battle.battles.map(b => b.line?.exposure ?? 0))
      if (exposure) features.push({ type: 'Feature', properties: { exposure }, geometry: shape.geometry })
    }
    for (const { line: report } of battle.battles) {
      if (!report) continue
      const line = layer === 'week' ? report.weekLine : layer === 'month' ? report.monthLine : layer === 'quarter' ? report.quarterLine : report
      if (!line?.lanes.length) continue
      const point = frontAxis(battle.territory, { bearing: report.bearing, widthKm: line.widthKm })
      const past = line !== report
      const terrain = frontSurface(shape, point, report, line)
      // Separate control reports for concurrent battles cannot establish
      // a single occupier. The history view selects one battle explicitly.
      if (terrain && !past && layer !== 'civil' && battle.battles.length === 1) features.push(...terrain.zones)
      if (atRegionEdge(line.lanes)) continue
      const groups = new Map<number, Position[][]>()
      const { lanes } = line
      for (const [i, depth] of lanes.entries()) {
        const hours = !past && report.hours?.[i]
        const intensity = past ? 0 : hours === false || hours == null ? report.intensity : Math.min(100, hours * 6)
        const segments = groups.get(intensity) ?? []
        groups.set(intensity, segments)
        if (terrain) {
          segments.push(...terrain.lines[i]!)
          continue
        }
        const centre = point(depth, (i + .5) / lanes.length)
        const from = point(((lanes[i - 1] ?? depth) + depth) / 2, i / lanes.length)
        const to = point(((lanes[i + 1] ?? depth) + depth) / 2, (i + 1) / lanes.length)
        segments.push(...clipFront(shape, from, centre), ...clipFront(shape, centre, to))
      }
      for (const [intensity, segments] of groups) {
        if (segments.length) features.push({ type: 'Feature', properties: { intensity, past },
          geometry: { type: 'MultiLineString', coordinates: segments } })
      }
    }
  }
  return { type: 'FeatureCollection', features }
}

// Refinement splits every sector into equal children. Compare to the same
// ground in the older report, without inventing motion from a width change.
export function fieldPaths(battles: BattleMarker[], layer: FrontLayer,
  locate: (id: string) => { longitude: number; latitude: number } | undefined, areas?: Shape[]): FeatureCollection['features'] {
  const paths: FeatureCollection['features'] = []
  if (layer !== 'supply' && layer !== 'operations') return paths
  for (const { territory, battles: entries } of battles) {
    const local = areas?.filter(a => a.properties.id === territory.id)
    for (const { line } of entries) {
      if (!line) continue
      if (layer === 'supply') {
        for (const [index, route] of [line.routeA, line.routeB].entries()) {
          if (!route?.length || route[0] === territory.id) continue
          const points: Position[] = []
          for (const id of [...route, territory.id]) {
            const point = id === territory.id ? territory : locate(id)
            if (!point) break
            const prior = points.at(-1)?.[0] ?? point.longitude
            points.push([point.longitude + 360 * Math.round((prior - point.longitude) / 360), point.latitude])
          }
          if (points.length === route.length + 1) paths.push({ type: 'Feature', properties: { path: 'supply', side: index ? 'B' : 'A',
            load: (index ? line.loadB : line.loadA) ?? 0 },
            geometry: { type: 'LineString', coordinates: points } })
        }
      } else if (line.weekLine?.lanes.length && line.lanes.length % line.weekLine.lanes.length === 0) {
        const axis = frontAxis(territory, line)
        const area = local?.find(s => s.water)
        const terrain = area && frontSurface(area, axis, line)
        const point = (depth: number, along: number) => terrain?.at({ depth, along }) ?? axis(depth, along)
        const ratio = line.lanes.length / line.weekLine.lanes.length
        for (const [i, value] of line.lanes.entries()) {
          const prior = line.weekLine.lanes[Math.floor(i / ratio)]!
          if (Math.abs(value - prior) < .02) continue
          const y = (i + .5) / line.lanes.length
          const head = Math.sign(value - prior) * Math.min(.025, Math.abs(value - prior) * .35)
          const end = point(value, y)
          const segments: [LngLat, LngLat][] = [[point(prior, y), end], [point(value - head, y - head * .6), end],
            [point(value - head, y + head * .6), end]]
          const coordinates = local ? local.flatMap(a => segments.flatMap(([p, q]) => clipFront(a, p, q))) : segments
          if (coordinates.length) paths.push({ type: 'Feature', properties: { path: 'operations', side: value > prior ? 'A' : 'B',
            country: value > prior ? line.countryA : line.countryB },
            geometry: { type: 'MultiLineString', coordinates } })
        }
      }
    }
  }
  return paths
}
