import type { FeatureCollection, Geometry, Position } from 'geojson'
import type { BattleMarker, MilitaryMarker } from './api'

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
type Shape = { properties: { id?: string }; geometry: Geometry }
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

// Preserve the same local axis when the viewport clips a region into tiles.
// Clip each segment against all rings together, excluding water and polygon holes.
export type FrontLayer = 'current' | 'week' | 'month' | 'operations' | 'supply' | 'civil'
export function sectorLines(areas: Shape[], battles: BattleMarker[], layer: FrontLayer = 'current'): FeatureCollection {
  const regions = new Map(battles.map(b => [b.territory.id, b]))
  const features: FeatureCollection['features'] = []
  for (const shape of areas) {
    const battle = regions.get(shape.properties.id ?? '')
    if (!battle) continue
    const { longitude, latitude } = battle.territory
    const geometry = shape.geometry
    const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] :
      geometry.type === 'MultiPolygon' ? geometry.coordinates : []
    if (layer === 'civil' && polygons.length) {
      const exposure = Math.max(0, ...battle.battles.map(b => b.line?.exposure ?? 0))
      if (exposure) features.push({ type: 'Feature', properties: { exposure }, geometry })
    }
    for (const { line: report } of battle.battles) {
      if (!report) continue
      const past = layer === 'week' ? report.weekLine : layer === 'month' ? report.monthLine : report
      const line = past && { ...past, bearing: report.bearing, intensity: past === report ? report.intensity : 0 }
      if (!line?.lanes.length || line.lanes.every(v => v === 0) || line.lanes.every(v => v === 1)) continue
      const angle = line.bearing * Math.PI / 180
      const cos = Math.cos(angle), sin = Math.sin(angle)
      const lonScale = 111 * Math.max(.05, Math.cos(latitude * Math.PI / 180))
      const points = [line.lanes[0]!, ...line.lanes, line.lanes.at(-1)!].map((v, i) => {
        const x = (v - .5) * line.widthKm
        const y = Math.max(-.5, Math.min(.5, (i - .5) / line.lanes.length - .5)) * line.widthKm
        return [longitude + (cos * x - sin * y) / lonScale, latitude + (sin * x + cos * y) / 111] as const
      })
      const segments: Position[][] = []
      for (const polygon of polygons) {
        for (let i = 1; i < points.length; i++) {
          const [x, y] = points[i - 1]!, [toX, toY] = points[i]!
          const dx = toX - x, dy = toY - y
          const cuts: number[] = []
          for (const ring of polygon) {
            for (let j = 1; j < ring.length; j++) {
              const p = ring[j - 1]!, q = ring[j]!
              const px = p[0]! - x, py = p[1]! - y, qx = q[0]! - x, qy = q[1]! - y
              const u = dx * py - dy * px, v = dx * qy - dy * qx
              if ((u > 0) !== (v > 0)) cuts.push((px * qy - py * qx) / (v - u))
            }
          }
          cuts.sort((a, b) => a - b)
          for (let j = 1; j < cuts.length; j += 2) {
            const start = Math.max(0, cuts[j - 1]!), end = Math.min(1, cuts[j]!)
            if (end > start) segments.push([[x + start * dx, y + start * dy], [x + end * dx, y + end * dy]])
          }
        }
      }
      if (segments.length) features.push({ type: 'Feature', properties: { intensity: line.intensity, past: past !== report },
        geometry: { type: 'MultiLineString', coordinates: segments } })
    }
  }
  return { type: 'FeatureCollection', features }
}

// The arrows link two observations on the same axis. They never project beyond
// today's contact line. Supply routes show the main dispatched column per side.
export function fieldPaths(battles: BattleMarker[], layer: FrontLayer,
  locate: (id: string) => { longitude: number; latitude: number } | undefined): FeatureCollection['features'] {
  const paths: FeatureCollection['features'] = []
  if (layer !== 'supply' && layer !== 'operations') return paths
  for (const { territory, battles: entries } of battles) {
    const { longitude, latitude } = territory
    for (const { line } of entries) {
      if (!line) continue
      if (layer === 'supply') {
        for (const route of [line.routeA, line.routeB]) {
          if (!route?.length || route[0] === territory.id) continue
          const points: Position[] = []
          for (const id of [...route, territory.id]) {
            const point = id === territory.id ? territory : locate(id)
            if (!point) break
            const prior = points.at(-1)?.[0] ?? point.longitude
            points.push([point.longitude + 360 * Math.round((prior - point.longitude) / 360), point.latitude])
          }
          if (points.length === route.length + 1) paths.push({ type: 'Feature', properties: { path: 'supply' },
            geometry: { type: 'LineString', coordinates: points } })
        }
      } else if (line.weekLine && line.lanes.length === line.weekLine.lanes.length) {
        const axis = line.bearing * Math.PI / 180
        const c = Math.cos(axis), s = Math.sin(axis)
        const scale = 111 * Math.max(.05, Math.cos(latitude * Math.PI / 180))
        const point = (x: number, y: number) => [longitude + (c * x - s * y) / scale, latitude + (s * x + c * y) / 111]
        const width = Math.min(line.widthKm, line.weekLine.widthKm)
        for (const [i, value] of line.lanes.entries()) {
          const prior = line.weekLine.lanes[i]!
          if (Math.abs(value - prior) < .02) continue
          const y = ((i + .5) / line.lanes.length - .5) * width
          const a = (prior - .5) * width, b = (value - .5) * width
          const head = Math.sign(b - a) * Math.min(width * .025, Math.abs(b - a) * .35)
          paths.push({ type: 'Feature', properties: { path: 'operations' },
            geometry: { type: 'MultiLineString', coordinates: [[point(a, y), point(b, y)],
              [point(b - head, y - head * .6), point(b, y), point(b - head, y + head * .6)]] } })
        }
      }
    }
  }
  return paths
}
